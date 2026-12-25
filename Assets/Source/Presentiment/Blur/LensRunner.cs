using System;
using System.Collections.Generic;
using Heartwood.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Presentiment
{
    // What decides how blurred each pixel is.
    public enum LensEffect
    {
        FakeTiltShift, // only where it is on screen: a sharp band
        DepthOfField,  // how far it is from a focus plane that faces the camera
        TiltShift,     // the same, with the focus plane tilted
    }

    // How a blur that varies across the screen is made.
    public enum LensMethod
    {
        None,        // the camera draws straight to the screen
        OneLevel,    // blend the sharp picture with one blurred copy
        TwoLevels,   // and with a copy half as blurred
        ThreeLevels, // and a quarter as blurred
        Variable,    // one blurred copy, whose radius already varies
        Layered,     // a blurred background and foreground, kept apart: for blurs that follow depth
    }

    public class LensSettings
    {
        public LensEffect Effect;
        public LensMethod Method = LensMethod.Variable;
        public float Radius = 0.012f;    // the largest standard deviation, in screen heights
        public int Taps = 48;            // per pixel of the small copy, for Layered

        // For fake tilt shift.
        public Vector2 Center = new(0.5f, 0.45f); // a point on the focus line, in screen UV
        public float Angle;              // of the focus line, in degrees
        public float Band = 0.12f;       // sharp, in screen heights
        public float Falloff = 0.35f;    // from there to the largest blur, in screen heights

        // For a real lens.
        public float Aperture;           // its radius, as a standard deviation, in world units
        public float Focus;              // distance to the focus plane; 0 for the middle of the world
        public float Tilt;               // of the focus plane, in degrees; positive leans its top closer

        public float Saturation = 1.35f; // toys are more colourful than landscapes
        public bool ShowRadius;          // tint by the blur's radius
        public bool Miniature = true;    // look down through a long lens, as at a model
        public int Msaa = 4;             // samples per pixel of the world's picture: 1, 2 or 4. With depth, 1:
                                        // more would average near and far at an edge to in focus
        public int World;                // 0 meadow, 1 night
        public int Objects = 80;
        public bool Teapots;             // one in each look
        public float Hull;               // width of their outline in screen heights; 0 for none
        public int Glass;                // panes and balls of it
        public int Particles;
        public LensTransparency Transparency = LensTransparency.Nearest; // Nearest and Layer need Layered; the others do Behind

        // Small bright lights, drawn as the lens's shape by LensLights. Any method but None shows them.
        public int Lights;
        public int Blades;               // of the lens: 0 for a round one, or 3 and up
        public float BladeAngle;         // in degrees
        public float Brightness = 12f;   // of a light in focus, where 1 is white
        public int Looks = 4;            // for what hides a light; see LensLights
        public bool FocusPull;           // the focus goes slowly back and forth

        public float Hold = -1f;         // keeps the world as it is at this time, in seconds; negative to let it move

        // Lights at night, most of them well out of focus.
        public static LensSettings Bokeh => new()
        {
            Effect = LensEffect.DepthOfField, Method = LensMethod.Layered, Msaa = 1, Radius = 0.02f, Aperture = 0.25f, Focus = 9f,
            Saturation = 1f, Miniature = false, World = 1, Objects = 40, Lights = 150, FocusPull = true,
        };

        // Each effect with a view and a lens that show it off.
        public static LensSettings For(LensEffect effect) => effect switch
        {
            LensEffect.DepthOfField => new LensSettings
            {
                Effect = effect, Method = LensMethod.Layered, Msaa = 1, Radius = 0.02f, Aperture = 0.25f, Saturation = 1f, Miniature = false,
            },
            LensEffect.TiltShift => new LensSettings
            {
                Effect = effect, Method = LensMethod.Layered, Msaa = 1, Radius = 0.02f, Aperture = 0.8f, Tilt = 45f,
            },
            _ => new LensSettings(),
        };

        public LensSettings Clone() => (LensSettings)MemberwiseClone();
    }

    // Makes the blurred copies Lens.shader blends between, and tells its material about them.
    public sealed class LensBlur : IDisposable
    {
        private static readonly int PlaneId = Shader.PropertyToID("_LensPlane");
        private static readonly int ShapeId = Shader.PropertyToID("_LensShape");
        private static readonly int SigmasId = Shader.PropertyToID("_LensSigmas");
        private static readonly int[] LevelIds =
        {
            Shader.PropertyToID("_Level1"), Shader.PropertyToID("_Level2"), Shader.PropertyToID("_Level3"),
        };
        private static readonly int[] RectIds =
        {
            Shader.PropertyToID("_LevelRect1"), Shader.PropertyToID("_LevelRect2"), Shader.PropertyToID("_LevelRect3"),
        };

        public BlurCost Cost { get; private set; } // of the copies; see CompositeSamples for the rest

        private static readonly int LayerOnId = Shader.PropertyToID("_LayerOn");
        private static readonly int LayerId = Shader.PropertyToID("_Layer");
        private static readonly int LayerDepthId = Shader.PropertyToID("_LayerDepth");
        private static readonly int LayerBlurId = Shader.PropertyToID("_LayerBlur");
        private static readonly int LayerHiddenId = Shader.PropertyToID("_LayerHidden");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int GlowOnId = Shader.PropertyToID("_GlowOn");

        private readonly BlurChain[] _chains = new BlurChain[3];
        private bool _glass, _particles; // apart
        private Vector4 _sigmas;

        public LensBlur(Material blur)
        {
            for (var i = 0; i < _chains.Length; i++) _chains[i] = new BlurChain(blur);
        }

        public void Record(CommandBuffer cmd, Texture source, LensMethod method, LensPlane lens, int taps, Material material,
            LensLayer layer = null)
        {
            var whole = new Rect(0f, 0f, source.width, source.height);
            var count = method switch
            {
                LensMethod.OneLevel => 1, LensMethod.TwoLevels => 2, LensMethod.ThreeLevels => 3,
                LensMethod.Variable => 1, LensMethod.Layered => 1, _ => 0,
            };
            var cost = new BlurCost();
            _sigmas = new Vector4(1f, 1f, 1f, count);
            for (var i = 0; i < count; i++)
            {
                var chain = _chains[i];
                if (method == LensMethod.Layered)
                {
                    _sigmas[i] = chain.RecordLayers(cmd, source, lens, taps);
                    _sigmas.w = -1f;
                }
                else if (method == LensMethod.Variable)
                {
                    // It can't be sharper than its own pixels allow; below that, blend.
                    _sigmas[i] = chain.RecordVariable(cmd, source, lens);
                }
                else
                {
                    var sigma = Mathf.Max(0.5f, lens.Largest / (1 << (count - 1 - i)));
                    _sigmas[i] = sigma;
                    // Starting from a quarter-size copy is cheapest, but Kawase is poor close to
                    // that copy's own softness, and nothing can be sharper than it.
                    chain.Algorithm = sigma >= 8f ? BlurAlgorithm.DualKawase : BlurAlgorithm.Gaussian;
                    chain.Downsample = sigma >= 3f ? 4 : sigma >= 1.5f ? 2 : 1;
                    chain.Record(cmd, source, whole, sigma);
                }

                cost.Passes += chain.Cost.Passes;
                cost.Pixels += chain.Cost.Pixels;
                cost.Samples += chain.Cost.Samples;
                material.SetTexture(LevelIds[i], chain.Output);
                var uv = chain.UVs(whole);
                material.SetVector(RectIds[i], new Vector4(uv.width, uv.height, uv.x, uv.y));
                if (method != LensMethod.Layered) continue;
                material.SetTexture(LevelIds[1], chain.Front);
                material.SetVector(RectIds[1], new Vector4(uv.width, uv.height, uv.x, uv.y));
            }

            _glass = method == LensMethod.Layered && layer != null && layer.GlassApart;
            _particles = layer != null && layer.ParticlesApart;
            if (_particles) material.SetTexture(GlowId, layer.Glow);
            if (_glass)
            {
                _chains[1].RecordTransparent(cmd, source, layer, lens, taps);
                cost.Passes += _chains[1].Cost.Passes;
                cost.Pixels += _chains[1].Cost.Pixels;
                cost.Samples += _chains[1].Cost.Samples;
                material.SetTexture(LayerId, layer.Color);
                material.SetTexture(LayerDepthId, layer.Depth);
                material.SetTexture(LayerBlurId, _chains[1].Output);
                material.SetTexture(LayerHiddenId, _chains[1].Hidden);
            }

            material.SetFloat(LayerOnId, _glass ? 1f : 0f);
            material.SetFloat(GlowOnId, _particles ? 1f : 0f);
            Cost = cost;
            material.SetVector(PlaneId, lens.Plane);
            material.SetVector(SigmasId, _sigmas);
        }

        public static void Shape(Material material, LensPlane lens, float saturation, bool showRadius) =>
            material.SetVector(ShapeId, new Vector4(lens.Sharp, lens.Largest, saturation, showRadius ? 1f : 0f));

        // Its alpha is above 0.02 where drawing it takes EdgeSamples more; null if it never does.
        public RenderTexture Edges => _sigmas.w < -0.5f ? _chains[0].Output : null;
        public const int EdgeSamples = 9;

        // Texture samples per pixel when it is drawn, less those at edges in focus, by the same rules as Lens.shader; showing the
        // picture with no effect takes one. When it follows depth this is the most it can be.
        public float CompositeSamples(LensPlane lens)
        {
            var glow = _particles ? 1f : 0f;
            if (_sigmas.w < -0.5f) return 3f + (_glass ? 4f : 0f) + glow;
            if (lens.D != 0f) return glow + (_sigmas.w < 0.5f ? 1f : _sigmas.w < 1.5f ? 2f : 3f);
            const int steps = 64;
            var last = _sigmas.w < 0.5f ? 0f : _sigmas[(int)_sigmas.w - 1];
            var samples = 0;
            for (var y = 0; y < steps; y++)
            for (var x = 0; x < steps; x++)
            {
                var sigma = lens.Sigma(new Vector2((x + 0.5f) / steps, (y + 0.5f) / steps));
                samples += sigma * sigma < 0.01f || sigma >= last ? 1 : 2;
            }

            return samples / (float)(steps * steps) + glow;
        }

        public void Dispose()
        {
            foreach (var chain in _chains) chain.Dispose();
        }
    }

    // Depth of field, tilt shift or a fake of it over a 3D world: its camera draws to a texture, and one
    // full-screen RawImage shows that with its blur.
    public partial class LensRunner : MonoBehaviour
    {
        private static readonly int ModelLensPlaneId = Shader.PropertyToID("_ModelLensPlane");
        private static readonly int ModelLensShapeId = Shader.PropertyToID("_ModelLensShape");

        public static LensRunner Instance { get; private set; }

        public bool Showing { get; private set; }
        public LensSettings Settings { get; private set; } = new();
        public BlurCost Cost => Showing && Settings.Method != LensMethod.None ? _blur.Cost : default;
        public float CompositeSamples { get; private set; } // per pixel

        private TransitionWorld _world;
        private LensBlur _blur;
        private Material _blurMaterial, _lensMaterial;
        private RenderTexture _source;
        private CommandBuffer _cmd;
        private ProfilingSampler _sampler;
        private GameObject _canvasGo;
        private RawImage _image;
        private Camera _screenCamera;
        private bool _sceneCameraWasOn;
        private LensLayer _layer;
        private Material[] _transparent;
        private LensLights _lights;
        private float _time; // the world's

        public static LensRunner Ensure() =>
            Instance != null ? Instance : StressRunner.Instance.gameObject.AddComponent<LensRunner>();

        private void Awake()
        {
            Instance = this;
            _cmd = new CommandBuffer { name = "Lens" };
            _sampler = new ProfilingSampler("Presentiment lens") { enableRecording = true };
        }

        private void OnDestroy()
        {
            Clear();
            _cmd.Release();
        }

        public void Apply(LensSettings settings)
        {
            settings.Radius = Mathf.Clamp(settings.Radius, 0f, 0.1f);
            settings.Band = Mathf.Max(0f, settings.Band);
            settings.World = Mathf.Clamp(settings.World, 0, 1);
            settings.Msaa = settings.Msaa >= 4 ? 4 : settings.Msaa >= 2 ? 2 : 1;
            settings.Aperture = Mathf.Max(0f, settings.Aperture);
            settings.Focus = Mathf.Max(0f, settings.Focus);
            settings.Tilt = Mathf.Clamp(settings.Tilt, -85f, 85f);
            settings.Lights = Mathf.Clamp(settings.Lights, 0, 5000);
            settings.Blades = settings.Blades < 3 ? 0 : Mathf.Min(settings.Blades, 12);
            settings.Brightness = Mathf.Max(0f, settings.Brightness);
            settings.Looks = Mathf.Clamp(settings.Looks, 0, 16);
            settings.Taps = Mathf.Clamp(settings.Taps, 4, BlurChain.MaxGather);

            var worldMaterial = Resources.Load<Material>("Transitions/World");
            _blurMaterial = Resources.Load<Material>("Transitions/Blur");
            var lens = Resources.Load<Material>("Transitions/Lens");
            var transparent = Resources.Load<Material>("Transitions/LensTransparent");
            var light = Resources.Load<Material>("Transitions/LensLight");
            if (worldMaterial == null || _blurMaterial == null || lens == null || transparent == null || light == null)
                throw new InvalidOperationException("Run Presentiment > Rebuild Transition Assets first.");
            if (!_blurMaterial.shader.isSupported || !lens.shader.isSupported)
                throw new InvalidOperationException("Blur.shader or Lens.shader doesn't compile here.");

            // Also takes down whatever is showing, this included.
            StressRunner.Instance.Configure(Approach.None, 0, true);
            Settings = settings;

            var scene = StressRunner.Instance.SceneCamera;
            _sceneCameraWasOn = scene != null && scene.enabled;
            if (scene != null) scene.enabled = false;

            _lensMaterial = new Material(lens);
            _blur = new LensBlur(_blurMaterial);
            _world = TransitionWorld.Build(settings.World, worldMaterial, settings.Objects, 0, null);
            if (settings.Miniature) _world.View(30f, 24f, 32f);
            if (settings.Teapots) _world.AddTeapots(settings.Hull);
            LeanCamera.Apply(_world.Camera);
            _world.Camera.allowMSAA = settings.Msaa > 1;
            _transparent = settings.Glass > 0 || settings.Particles > 0
                ? _world.AddTransparent(transparent, settings.Glass, settings.Particles, settings.World)
                : null;
            _lights = settings.Lights > 0 ? _world.AddLights(light, settings.Lights, settings.World) : null;
            if (_lights != null)
            {
                _lights.Blades = settings.Blades;
                _lights.Angle = settings.BladeAngle;
                _lights.Brightness = settings.Brightness;
                _lights.Looks = settings.Looks;
            }

            if (settings.Hold >= 0f)
                foreach (var spin in _world.Root.GetComponentsInChildren<Spin>()) spin.enabled = false; // Move poses them

            _layer = new LensLayer(_world.Camera);
            Use(Transparency(settings.Method));
            Move(settings);

            _canvasGo = new GameObject("LensCanvas");
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -2; // under the demo's own buttons
            _image = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _image.transform.SetParent(_canvasGo.transform, false);
            _image.rectTransform.anchorMin = Vector2.zero;
            _image.rectTransform.anchorMax = Vector2.one;
            _image.rectTransform.offsetMin = _image.rectTransform.offsetMax = Vector2.zero;
            _image.material = _lensMaterial;
            _image.raycastTarget = false;
            _canvasGo.SetActive(settings.Method != LensMethod.None);

            // Only so the Editor's Game view doesn't say that no cameras are rendering.
            if (Application.isEditor && settings.Method != LensMethod.None)
            {
                _screenCamera = new GameObject("Lens screen camera").AddComponent<Camera>();
                _screenCamera.clearFlags = CameraClearFlags.SolidColor;
                _screenCamera.backgroundColor = Color.black;
                _screenCamera.cullingMask = 0;
                LeanCamera.Apply(_screenCamera);
            }

            _world.Camera.enabled = true;
            Showing = true;
            RenderPipelineManager.endContextRendering += AfterCameras;
            Update();
        }

        public void Clear()
        {
            if (!Showing) return;
            Showing = false;
            RenderPipelineManager.endContextRendering -= AfterCameras;
            ReleaseSource();
            _layer.Dispose();
            _lights?.Dispose();
            _lights = null;
            _world.Destroy();
            _world = null;
            _blur.Dispose();
            Destroy(_lensMaterial);
            Destroy(_canvasGo);
            if (_screenCamera != null) Destroy(_screenCamera.gameObject);
            var scene = StressRunner.Instance != null ? StressRunner.Instance.SceneCamera : null;
            if (scene != null) scene.enabled = _sceneCameraWasOn;
        }

        private LensPlane Lens(int width, int height)
        {
            var s = Settings;
            var aspect = width / (float)height;
            if (s.Effect == LensEffect.FakeTiltShift)
            {
                var band = LensPlane.Band(s.Center, s.Angle, s.Band, s.Falloff, aspect, s.Radius * height);
                // The blur ignores depth, but what hides a light is found by it.
                if (_lights != null) band.Encode = LensPlane.EncodeBeyond(_world.Camera, 0.25f * _world.Distance);
                return band;
            }

            return LensPlane.Focus(_world.Camera, aspect, FocusDistance, Tilt, s.Angle, s.Aperture, height, s.Radius * height, _lights != null);
        }

        // A pull goes from the middle of the world to a quarter as far, evenly in how blurred things get.
        public float FocusDistance
        {
            get
            {
                var distance = Settings.Focus > 0f || _world == null ? Mathf.Max(0.5f, Settings.Focus) : _world.Distance;
                return Settings.FocusPull ? distance / Mathf.Lerp(1f, 4f, 0.5f - 0.5f * Mathf.Cos(_time * 0.8f)) : distance;
            }
        }

        private float Tilt => Settings.Effect == LensEffect.TiltShift ? Settings.Tilt : 0f;

        private LensTransparency Transparency(LensMethod method) =>
            method != LensMethod.Layered ? LensTransparency.Behind : Settings.Transparency;

        private bool _apart; // particles blur themselves

        private void Use(LensTransparency transparency)
        {
            _layer.GlassApart = Settings.Glass > 0 && transparency == LensTransparency.Layer;
            _apart = Settings.Particles > 0 && transparency != LensTransparency.Behind;
            _layer.ParticlesApart = _apart || _lights != null; // lights go to the same picture
            if (_transparent == null) return;
            foreach (var material in _transparent) LensLayer.Apply(material, transparency);
        }

        private void Move(LensSettings settings)
        {
            _time = settings.Hold >= 0f ? settings.Hold : Time.time;
            if (settings.Hold >= 0f) _world.Pose(_time, settings.World);
            else _world.Update(_time, settings.World);
        }

        // Has the world write the depth this lens needs into its picture's alpha.
        private void Encode(LensPlane lens, int height)
        {
            var lighting = _world.Camera.GetComponent<CameraLighting>();
            lighting.LensDepth = lens.Encode;
            // For LensTransparent.shader, which says what they are. Only this world has any.
            Shader.SetGlobalVector(ModelLensPlaneId, lens.Plane);
            Shader.SetGlobalVector(ModelLensShapeId, new Vector4(lens.Largest, lens.Sharp,
                0.5f * height / Mathf.Tan(0.5f * _world.Camera.fieldOfView * Mathf.Deg2Rad), _apart ? 1f : 0f));
            var background = _world.Camera.backgroundColor;
            background.a = 0f; // as far as can be
            _world.Camera.backgroundColor = background;
        }

        private void Update()
        {
            if (!Showing) return;
            var stats = StressRunner.Instance.Stats;
            if (Settings.Method != LensMethod.None)
            {
                stats.Record("blurGpuMs", _sampler.gpuElapsedTime);
                stats.Record("blurCpuMs", _sampler.inlineCpuElapsedTime);
            }

            Move(Settings);
            Encode(Lens(Screen.width, Screen.height), Screen.height);
            if (Settings.Method == LensMethod.None) return;
            _layer.Resize(Screen.width, Screen.height, Settings.Msaa);
            if (_source != null && _source.width == Screen.width && _source.height == Screen.height) return;
            ReleaseSource();
            _source = CreateSource(Screen.width, Screen.height);
            _world.Camera.targetTexture = _source;
            _image.texture = _source;
        }

        // The world was drawn this frame: blur it before the UI shows it.
        private void AfterCameras(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (_comparing || _source == null || !cameras.Contains(_world.Camera)) return;
            var lens = Lens(_source.width, _source.height);
            _cmd.Clear();
            using (new ProfilingScope(_cmd, _sampler))
            {
                _blur.Record(_cmd, _source, Settings.Method, lens, Settings.Taps, _lensMaterial, _layer.Enabled ? _layer : null);
                DrawLights(_cmd, _source, lens);
            }

            LensBlur.Shape(_lensMaterial, lens, Settings.Saturation, Settings.ShowRadius);
            if (CompositeSamples == 0f || Time.frameCount % 30 == 0) CompositeSamples = _blur.CompositeSamples(lens);
            context.ExecuteCommandBuffer(_cmd);
            context.Submit();
        }

        private void DrawLights(CommandBuffer cmd, RenderTexture source, LensPlane lens)
        {
            if (_lights != null) _lights.Draw(cmd, _world.Camera, source, _layer.Glow, lens);
        }

        // What drawing the lights takes now, which is not in Cost.
        public BlurCost LightCost => Showing && _lights != null && Settings.Method != LensMethod.None
            ? _lights.Measure(_world.Camera, Lens(Screen.width, Screen.height), Screen.width, Screen.height)
            : default;

        private RenderTexture CreateSource(int width, int height)
        {
            var source = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.sRGB, Settings.Msaa);
            source.filterMode = FilterMode.Bilinear;
            source.wrapMode = TextureWrapMode.Clamp;
            return source;
        }

        private void ReleaseSource()
        {
            CompositeSamples = 0f;
            if (_source == null) return;
            if (_world.Camera != null) _world.Camera.targetTexture = null; // gone already when the scene is closing
            RenderTexture.ReleaseTemporary(_source);
            _source = null;
        }
    }
}
