using System;
using System.Collections.Generic;
using System.IO;
using Heartwood.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Presentiment
{
    public enum Look
    {
        Realistic, // glazed pottery in a studio
        Toon,      // flat colours
        Painted,   // brush strokes, from a repainted normal map
        Plain,     // Heartwood/Model, the shader for ordinary models, with all its maps, on the floor too
    }

    public enum LookShape
    {
        Baked, // the simple model with the detailed one's normals in a texture
        Low,   // the simple model by itself
        High,  // the detailed model
    }

    public enum Outline
    {
        None,
        Hull,   // the model again, inside out and larger
        Lines,  // found in the picture
        Sketch, // the same, drawn by hand
    }

    public class LookSettings
    {
        public Look Look;
        public LookShape Shape = LookShape.Baked;
        public Outline Outline;
        public float Width;           // of the outline, in screen heights
        public float Taper = 0.6f;    // Lines and Sketch: how much thinner towards the light
        public float Wobble = 0.006f; // Sketch: how far lines stray, in screen heights
        public float Redraw = 6f;     // Sketch: new drawings a second; 0 for one that stays
        public float Speed = 20f;     // of the turntable, in degrees a second
        public float Angle = 25f;     // where it starts
        public float Hold = -1f;      // from 0: everything as it is at this many seconds
        public int Msaa = 4;

        // Each look with the outline that suits it.
        public static LookSettings For(Look look) => new()
        {
            Look = look,
            Outline = look switch { Look.Toon => Outline.Lines, Look.Painted => Outline.Sketch, _ => Outline.None },
            Width = look == Look.Painted ? 0.0055f : 0.006f,
        };

        public LookSettings Clone() => (LookSettings)MemberwiseClone();
    }

    // The Utah teapot on a turntable, as a photograph, a cartoon or a painting. Each look has a material of its
    // own; the meshes and textures come from TeapotAssets, in the Editor.
    public class LookRunner : MonoBehaviour
    {
        public const float GroundExtent = 6f; // half the side of the square Ground.png covers
        private const string Folder = "Teapot/";

        private static readonly int DetailId = Shader.PropertyToID("_Detail");
        private static readonly int LookId = Shader.PropertyToID("_Look");
        private static readonly int StageTurnId = Shader.PropertyToID("_StageTurn");
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int LineColorId = Shader.PropertyToID("_LineColor");
        private static readonly int LineShapeId = Shader.PropertyToID("_LineShape");
        private static readonly int LineLightId = Shader.PropertyToID("_LineLight");
        private static readonly int SketchId = Shader.PropertyToID("_Sketch");

        public static LookRunner Instance { get; private set; }

        public bool Showing { get; private set; }
        public LookSettings Settings { get; private set; } = LookSettings.For(Look.Realistic);
        public int Triangles { get; private set; }

        private readonly List<Material> _materials = new();
        private readonly OutlinePass _lines = new();
        private GameObject _root;
        private Transform _pot;
        private Camera _camera, _screenCamera;
        private Light _light;
        private Mesh _sweep;
        private Material _stage, _linesMaterial;
        private RenderTexture _source;
        private RawImage _image;
        private GameObject _canvasGo;
        private Light _sunBefore;
        private bool _sceneCameraWasOn;
        private float _started;

        public static LookRunner Ensure() =>
            Instance != null ? Instance : StressRunner.Instance.gameObject.AddComponent<LookRunner>();

        private void Awake() => Instance = this;
        private void OnDestroy() => Clear();

        public void Apply(LookSettings settings)
        {
            settings.Width = Mathf.Clamp(settings.Width, 0f, 0.03f);
            settings.Taper = Mathf.Clamp01(settings.Taper);
            settings.Wobble = Mathf.Clamp(settings.Wobble, 0f, 0.05f);
            settings.Redraw = Mathf.Clamp(settings.Redraw, 0f, 60f);
            settings.Msaa = settings.Msaa >= 4 ? 4 : settings.Msaa >= 2 ? 2 : 1;

            var mesh = Load<Mesh>(settings.Shape == LookShape.High ? "High" : "Low");
            float? turn = Showing && Settings.Hold < 0f ? Turn : null;

            // Also takes down whatever is showing, this included.
            StressRunner.Instance.Configure(Approach.None, 0, true);
            // Changing the look doesn't turn the pot.
            _started = turn is { } t && settings.Hold < 0f && settings.Speed > 0f ? Time.time - (t - settings.Angle) / settings.Speed : Time.time;
            Settings = settings;
            Triangles = mesh.triangles.Length / 3;

            var scene = StressRunner.Instance.SceneCamera;
            _sceneCameraWasOn = scene != null && scene.enabled;
            if (scene != null) scene.enabled = false;

            _root = new GameObject("Look");
            _root.transform.position = new Vector3(0f, 0f, 0f);
            var pot = Add("Teapot", mesh, Copy(settings.Look.ToString()));
            if (settings.Look != Look.Plain) pot.sharedMaterial.SetFloat(DetailId, settings.Shape == LookShape.Baked ? 1f : 0f);
            else if (settings.Shape != LookShape.Baked)
                foreach (var map in new[] { "_NormalMap", "_OcclusionMap" }) pot.sharedMaterial.SetTexture(map, null);
            _pot = pot.transform;

            _stage = Copy(settings.Look == Look.Plain ? "PlainStage" : "Stage");
            _stage.SetFloat(LookId, (float)settings.Look);
            var (ground, shade, far) = settings.Look switch
            {
                Look.Toon => (new Color(0.98f, 0.86f, 0.62f), new Color(0.90f, 0.66f, 0.48f), Color.white),
                Look.Painted => (new Color(0.88f, 0.74f, 0.55f), new Color(0.36f, 0.27f, 0.42f), new Color(0.62f, 0.66f, 0.68f)),
                _ => (new Color(0.72f, 0.70f, 0.68f), Color.black, Color.white),
            };
            _stage.SetColor("_Color", ground);
            _stage.SetColor("_ShadeColor", shade);
            _stage.SetColor("_GroundColor", far);
            var sweep = Add("Stage", _sweep = Sweep(), _stage);
            sweep.shadowCastingMode = ShadowCastingMode.Off;

            _light = new GameObject("Key light").AddComponent<Light>();
            _light.transform.SetParent(_root.transform, false);
            _light.transform.rotation = Quaternion.LookRotation(-new Vector3(-0.62f, 0.80f, -0.55f));
            _light.type = LightType.Directional;
            _light.shadows = LightShadows.Soft;
            // Only far sides cast (LookShadow.hlsl), so there is nothing to push the shadow away from.
            _light.GetUniversalAdditionalLightData().usePipelineSettings = false;
            _light.shadowBias = 0.02f;
            _light.shadowNormalBias = 0f;
            _sunBefore = RenderSettings.sun;
            RenderSettings.sun = _light; // the one URP calls the main light

            _camera = new GameObject("Look camera").AddComponent<Camera>();
            _camera.transform.SetParent(_root.transform, false);
            _camera.fieldOfView = 24f;
            _camera.nearClipPlane = 1f;
            _camera.farClipPlane = 60f;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = ground;
            LeanCamera.Apply(_camera);
            _camera.GetUniversalAdditionalCameraData().renderShadows = true;
            _camera.allowMSAA = settings.Msaa > 1;
            _camera.gameObject.AddComponent<CameraLighting>().SceneLight = true;

            if (settings.Outline == Outline.Hull)
            {
                var hull = Copy("Hull");
                hull.SetFloat(WidthId, settings.Width);
                var shell = Add("Outline", mesh, hull);
                shell.shadowCastingMode = ShadowCastingMode.Off;
                shell.transform.SetParent(_pot, false);
            }
            else if (settings.Outline != Outline.None)
            {
                _linesMaterial = Copy("Lines");
                _linesMaterial.SetFloat(DetailId, settings.Shape == LookShape.Baked ? 1f : 0f);
                if (settings.Look == Look.Painted) _linesMaterial.SetColor(LineColorId, new Color(0.10f, 0.06f, 0.14f, 0.95f));
                _lines.Mesh = mesh;
                _lines.Place = _pot;
                _lines.Material = _linesMaterial;
                RenderPipelineManager.beginCameraRendering += Enqueue;
            }

            _canvasGo = new GameObject("LookCanvas");
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -2; // under the demo's own buttons
            _image = new GameObject("Picture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            _image.transform.SetParent(_canvasGo.transform, false);
            _image.rectTransform.anchorMin = Vector2.zero;
            _image.rectTransform.anchorMax = Vector2.one;
            _image.rectTransform.offsetMin = _image.rectTransform.offsetMax = Vector2.zero;
            _image.raycastTarget = false;

            // Only so the Editor's Game view doesn't say that no cameras are rendering.
            if (Application.isEditor)
            {
                _screenCamera = new GameObject("Look screen camera").AddComponent<Camera>();
                _screenCamera.transform.SetParent(_root.transform, false);
                _screenCamera.clearFlags = CameraClearFlags.SolidColor;
                _screenCamera.backgroundColor = Color.black;
                _screenCamera.cullingMask = 0;
                LeanCamera.Apply(_screenCamera);
            }

            Showing = true;
            Update();
        }

        public void Clear()
        {
            if (!Showing) return;
            Showing = false;
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            ReleaseSource();
            RenderSettings.sun = _sunBefore;
            _root.SetActive(false); // destroying waits for the end of the frame, and Compare draws several in one
            Destroy(_root);
            Destroy(_canvasGo);
            Destroy(_sweep);
            foreach (var material in _materials) Destroy(material);
            _materials.Clear();
            _linesMaterial = null;
            var scene = StressRunner.Instance != null ? StressRunner.Instance.SceneCamera : null;
            if (scene != null) scene.enabled = _sceneCameraWasOn;
        }

        // Where the turntable is, in degrees.
        public float Turn => Settings.Angle + Settings.Speed * (Settings.Hold >= 0f ? Settings.Hold : Time.time - _started);

        private void Update()
        {
            if (!Showing) return;
            Pose(Screen.width, Screen.height);
            if (_source != null && _source.width == Screen.width && _source.height == Screen.height) return;
            ReleaseSource();
            _source = CreateSource(Screen.width, Screen.height);
            _camera.targetTexture = _source;
            _image.texture = _source;
        }

        private void Pose(int width, int height)
        {
            var turn = Turn;
            _pot.localRotation = Quaternion.Euler(0f, turn, 0f);
            // The ground's occlusion turns with it.
            _stage.SetVector(StageTurnId, new Vector4(Mathf.Cos(turn * Mathf.Deg2Rad), Mathf.Sin(turn * Mathf.Deg2Rad), GroundExtent, 0f));

            // Far enough away for the whole pot, however the screen is shaped.
            var half = Mathf.Tan(0.5f * _camera.fieldOfView * Mathf.Deg2Rad);
            var distance = Mathf.Max(2.6f / half, 4.1f / (half * width / height));
            var middle = _root.transform.position + new Vector3(0f, 1.45f, 0f);
            _camera.transform.position = middle + Quaternion.Euler(17f, 0f, 0f) * Vector3.back * distance;
            _camera.transform.LookAt(middle);
            _camera.farClipPlane = distance + 40f;

            if (_linesMaterial == null) return;
            var s = Settings;
            var light = _camera.worldToCameraMatrix.MultiplyVector(-_light.transform.forward);
            // The picture is upside down where textures start at the top, as the shader works in pixels.
            var toLight = new Vector2(light.x, SystemInfo.graphicsUVStartsAtTop ? -light.y : light.y).normalized;
            _linesMaterial.SetVector(LineShapeId, new Vector4(Mathf.Max(0.75f, s.Width * height), 0.5f, 0.55f, 0.35f));
            _linesMaterial.SetVector(LineLightId, new Vector4(toLight.x, toLight.y, s.Taper, 0f));
            var time = s.Hold >= 0f ? s.Hold : Time.time;
            _linesMaterial.SetVector(SketchId, new Vector4(s.Outline == Outline.Sketch ? 1f : 0f, s.Wobble,
                Mathf.Floor(time * s.Redraw) % 64f * 7.3f, 0.6f));
        }

        private void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera == _camera) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_lines);
        }

        // Saves the picture without the buttons over it.
        public void Capture(string path, int width, int height)
        {
            var texture = Render(width, height);
            var previous = RenderTexture.active;
            var flat = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(texture, flat);
            RenderTexture.active = flat;
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            RenderTexture.active = previous;
            File.WriteAllBytes(path, image.EncodeToPNG());
            Destroy(image);
            RenderTexture.ReleaseTemporary(flat);
            RenderTexture.ReleaseTemporary(texture);
        }

        // How far the simple model's picture is from the detailed one's, with and without the baked maps, in this
        // look and at a few angles.
        public List<Dictionary<string, object>> Compare()
        {
            if (!Showing) Apply(Settings.Clone());
            var before = Settings.Clone();
            var turn = Turn;
            var rows = new List<Dictionary<string, object>>();
            var shapes = new[] { LookShape.High, LookShape.Low, LookShape.Baked };
            var pictures = new float[shapes.Length][][];
            var angles = new[] { 25f, 115f, 205f, 295f };
            try
            {
                for (var i = 0; i < shapes.Length; i++)
                {
                    pictures[i] = new float[angles.Length][];
                    for (var a = 0; a < angles.Length; a++)
                    {
                        var settings = before.Clone();
                        settings.Shape = shapes[i];
                        settings.Outline = Outline.None;
                        settings.Hold = 0f;
                        settings.Angle = angles[a];
                        Apply(settings);
                        var texture = Render(Screen.width, Screen.height);
                        pictures[i][a] = TextureCompare.Read(texture);
                        RenderTexture.ReleaseTemporary(texture);
                    }

                    if (i == 0) continue;
                    double sum = 0, worst = 0;
                    for (var a = 0; a < angles.Length; a++)
                    {
                        var (rms, most) = TextureCompare.Difference(pictures[i][a], pictures[0][a]);
                        sum += Convert.ToDouble(rms);
                        worst = Math.Max(worst, Convert.ToDouble(most));
                    }

                    rows.Add(new Dictionary<string, object>
                    {
                        ["look"] = before.Look.ToString(),
                        ["shape"] = shapes[i].ToString(),
                        ["triangles"] = Triangles,
                        ["rms_of_255"] = Math.Round(sum / angles.Length, 3),
                        ["worst_of_255"] = worst,
                    });
                }
            }
            finally
            {
                Apply(before);
                _started = Time.time - (turn - before.Angle) / Mathf.Max(before.Speed, 0.001f);
            }

            return rows;
        }

        private RenderTexture Render(int width, int height)
        {
            var texture = CreateSource(width, height);
            var target = _camera.targetTexture;
            _camera.targetTexture = texture;
            Pose(width, height);
            _camera.Render();
            _camera.targetTexture = target;
            Pose(Screen.width, Screen.height);
            return texture;
        }

        private RenderTexture CreateSource(int width, int height)
        {
            var source = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, Settings.Msaa);
            source.filterMode = FilterMode.Bilinear;
            source.wrapMode = TextureWrapMode.Clamp;
            return source;
        }

        private void ReleaseSource()
        {
            if (_source == null) return;
            if (_camera != null) _camera.targetTexture = null; // gone already when the scene is closing
            RenderTexture.ReleaseTemporary(_source);
            _source = null;
        }

        private static T Load<T>(string name) where T : UnityEngine.Object
        {
            var asset = Resources.Load<T>(Folder + name);
            return asset != null ? asset : throw new InvalidOperationException("Run Presentiment > Rebuild Teapot Assets first.");
        }

        private Material Copy(string name)
        {
            var source = Load<Material>(name);
            if (!source.shader.isSupported) throw new InvalidOperationException($"{source.shader.name} doesn't compile here.");
            var copy = new Material(source);
            _materials.Add(copy);
            return copy;
        }

        private MeshRenderer Add(string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(_root.transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        // Floor that curves up into a wall. UVs are distances, across and along it.
        private static Mesh Sweep()
        {
            const float side = 60f, front = -30f, back = 9f, radius = 7f, top = 40f;
            const int steps = 24;
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            void Row(float y, float z, Vector3 normal, float along)
            {
                foreach (var x in new[] { -side, side })
                {
                    positions.Add(new Vector3(x, y, z));
                    normals.Add(normal);
                    uvs.Add(new Vector2(x, along));
                }
            }

            Row(0f, front, Vector3.up, front);
            for (var i = 0; i <= steps; i++)
            {
                var a = i / (float)steps * Mathf.PI * 0.5f;
                Row(radius - radius * Mathf.Cos(a), back + radius * Mathf.Sin(a), new Vector3(0f, Mathf.Cos(a), -Mathf.Sin(a)), back + radius * a);
            }

            Row(top, back + radius, Vector3.back, back + radius * Mathf.PI * 0.5f + top - radius);
            for (var i = 0; i + 3 < positions.Count; i += 2) triangles.AddRange(new[] { i, i + 2, i + 1, i + 1, i + 2, i + 3 });
            var mesh = new Mesh { name = "Sweep" };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }
    }
}
