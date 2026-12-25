using System;
using System.Collections.Generic;
using Heartwood.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Presentiment
{
    public enum BlurView
    {
        Backdrop, // the whole world blurred behind a popup
        Panel,    // a frosted panel over a sharp world
    }

    public class BlurSettings
    {
        public BlurAlgorithm Algorithm = BlurAlgorithm.DualKawase;
        public BlurView View = BlurView.Backdrop;
        public float Radius = 0.015f;   // standard deviation, in screen heights
        public int Downsample = 4;      // blur a copy shrunk by 1, 2 or 4
        public bool Frozen;             // blur one frame, keep it, and stop drawing the world
        public int Interval = 1;        // frames between blurs; a backdrop's world waits too
        public float SceneScale = 1f;   // Backdrop only: resolution the world is drawn at
        public float PanelSize = 0.5f;  // Panel only: of the screen's width and height
        public bool Drift = true;       // Panel only: it moves around
        public bool Crop = true;        // Panel only: blur just what is behind it
        public int World;               // 0 meadow, 1 night
        public int Objects = 80;
        public bool Teapots;            // one in each look
        public float Hull;              // width of their outline in screen heights; 0 for none

        public BlurSettings Clone() => (BlurSettings)MemberwiseClone();
    }

    // Blurs a 3D world behind UI. The world's camera draws to a texture, BlurChain blurs that, and
    // plain RawImages show both: a frosted panel needs no shader of its own, only the right UVs.
    // With no algorithm the camera draws straight to the screen, as the baseline.
    public class BlurRunner : MonoBehaviour
    {
        private const float OpenSeconds = 0.35f;

        public static BlurRunner Instance { get; private set; }

        public bool Showing { get; private set; }
        public BlurSettings Settings { get; private set; } = new();
        public BlurCost Cost => Settings.Algorithm == BlurAlgorithm.None || _chain == null ? default : _chain.Cost;
        public bool WorldDrawing => Showing && _world.Camera.enabled;
        public bool Captured { get; private set; } // at least one frame has been blurred since the last change
        public float Amount { get; private set; } = 1f; // of the radius, while a popup opens
        public Material BlurMaterial { get; private set; }

        private TransitionWorld _world;
        private BlurChain _chain;
        private RenderTexture _source;
        private CommandBuffer _cmd;
        private ProfilingSampler _sampler;
        private GameObject _canvasGo;
        private RawImage _sharp, _blurred;
        private Image _tint;
        private GameObject _card;
        private Camera _screenCamera;
        private bool _sceneCameraWasOn;
        private bool _blurDue;
        private int _frame;

        public static BlurRunner Ensure() =>
            Instance != null ? Instance : StressRunner.Instance.gameObject.AddComponent<BlurRunner>();

        private void Awake()
        {
            Instance = this;
            _cmd = new CommandBuffer { name = "Blur" };
            _sampler = new ProfilingSampler("Presentiment blur") { enableRecording = true };
        }

        private void OnDestroy()
        {
            Clear();
            _cmd.Release();
        }

        public void Apply(BlurSettings settings)
        {
            if (settings.Downsample is not (1 or 2 or 4)) throw new ArgumentException("downsample is 1, 2 or 4.");
            settings.Radius = Mathf.Clamp(settings.Radius, 0f, 0.25f);
            settings.Interval = Mathf.Max(1, settings.Interval);
            settings.SceneScale = settings.View == BlurView.Backdrop ? Mathf.Clamp(settings.SceneScale, 0.1f, 1f) : 1f;
            settings.PanelSize = Mathf.Clamp(settings.PanelSize, 0.05f, 1f);
            settings.World = Mathf.Clamp(settings.World, 0, 1);

            var worldMaterial = Resources.Load<Material>("Transitions/World");
            BlurMaterial = Resources.Load<Material>("Transitions/Blur");
            if (worldMaterial == null || BlurMaterial == null)
                throw new InvalidOperationException("Run Presentiment > Rebuild Transition Assets first.");

            if (!BlurMaterial.shader.isSupported) throw new InvalidOperationException("Blur.shader doesn't compile here.");

            // Also takes down whatever is showing, this included.
            StressRunner.Instance.Configure(Approach.None, 0, true);
            Settings = settings;

            var scene = StressRunner.Instance.SceneCamera;
            _sceneCameraWasOn = scene != null && scene.enabled;
            if (scene != null) scene.enabled = false;

            _world = TransitionWorld.Build(settings.World, worldMaterial, settings.Objects, 0, null);
            if (settings.Teapots) _world.AddTeapots(settings.Hull);
            LeanCamera.Apply(_world.Camera);
            _chain = new BlurChain(BlurMaterial) { Algorithm = settings.Algorithm, Downsample = settings.Downsample };
            BuildUI();

            // Only so the Editor's Game view doesn't say that no cameras are rendering.
            if (Application.isEditor)
            {
                _screenCamera = new GameObject("Blur screen camera").AddComponent<Camera>();
                _screenCamera.clearFlags = CameraClearFlags.SolidColor;
                _screenCamera.backgroundColor = Color.black;
                _screenCamera.cullingMask = 0;
                LeanCamera.Apply(_screenCamera);
            }

            Amount = 1f;
            Captured = false;
            _frame = 0;
            Showing = true;
            RenderPipelineManager.endContextRendering += AfterCameras;
            Step();
        }

        public void Clear()
        {
            if (!Showing) return;
            Showing = false;
            RenderPipelineManager.endContextRendering -= AfterCameras;
            _world.Camera.targetTexture = null;
            _world.Destroy();
            _world = null;
            _chain.Dispose();
            _chain = null;
            ReleaseSource();
            Destroy(_canvasGo);
            if (_screenCamera != null) Destroy(_screenCamera.gameObject);
            var scene = StressRunner.Instance != null ? StressRunner.Instance.SceneCamera : null;
            if (scene != null) scene.enabled = _sceneCameraWasOn;
        }

        // The popup opens: the blur grows from nothing. Frozen, the world stops at once and only
        // the blur is redone while it grows.
        public void Open()
        {
            if (!Showing) Apply(Settings.Clone());
            Amount = 0f;
            Captured = false;
        }

        // How far each algorithm is from a full-resolution Gaussian of the same radius, on the
        // world as it looks now. Slow: it reads textures back.
        public List<Dictionary<string, object>> Compare(float radius)
        {
            var width = Screen.width;
            var height = Screen.height;
            var sigma = radius * height;
            if (3f * sigma > 2 * BlurChain.MaxTaps)
                throw new ArgumentException($"The reference reaches {2f * BlurChain.MaxTaps / 3f / height:0.000} at this resolution.");
            if (!Showing) Apply(Settings.Clone());

            var source = RenderTexture.GetTemporary(width, height, 24);
            var camera = _world.Camera;
            var target = camera.targetTexture;
            camera.targetTexture = source;
            camera.Render();
            camera.targetTexture = target;

            var reference = Pixels(source, sigma, BlurAlgorithm.Gaussian, 1, out _);
            var rows = new List<Dictionary<string, object>>();
            // No blur at all goes first, to show what a large difference is on this picture.
            foreach (var (algorithm, downsample) in new[]
                     {
                         (BlurAlgorithm.None, 1), (BlurAlgorithm.Gaussian, 2), (BlurAlgorithm.Gaussian, 4),
                         (BlurAlgorithm.DualKawase, 1), (BlurAlgorithm.DualKawase, 2), (BlurAlgorithm.DualKawase, 4),
                     })
            {
                var pixels = Pixels(source, sigma, algorithm, downsample, out var cost);
                var (rms, worst) = TextureCompare.Difference(pixels, reference);
                rows.Add(new Dictionary<string, object>
                {
                    ["algorithm"] = algorithm.ToString(),
                    ["downsample"] = downsample,
                    ["sigma_px"] = Math.Round(sigma, 2),
                    ["rms_of_255"] = rms,
                    ["worst_of_255"] = worst,
                    ["passes"] = cost.Passes,
                    ["megasamples"] = Math.Round(cost.Samples / 1e6, 2),
                });
            }

            RenderTexture.ReleaseTemporary(source);
            return rows;
        }

        private float[] Pixels(RenderTexture source, float sigma, BlurAlgorithm algorithm, int downsample, out BlurCost cost)
        {
            using var chain = new BlurChain(BlurMaterial) { Algorithm = algorithm, Downsample = downsample };
            var whole = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGBFloat);
            var cmd = new CommandBuffer { name = "Blur comparison" };
            if (algorithm == BlurAlgorithm.None)
            {
                cmd.Blit(source, whole);
            }
            else
            {
                chain.Record(cmd, source, new Rect(0f, 0f, source.width, source.height), sigma);
                chain.Resolve(cmd, whole);
            }

            cost = chain.Cost;
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();

            var pixels = TextureCompare.Read(whole);
            RenderTexture.ReleaseTemporary(whole);
            return pixels;
        }

        private void Update()
        {
            if (!Showing) return;
            var stats = StressRunner.Instance.Stats;
            stats.Record("blurGpuMs", _sampler.gpuElapsedTime);
            stats.Record("blurCpuMs", _sampler.inlineCpuElapsedTime);
            _world.Update(Time.time, Settings.World);
            if (Amount < 1f) Amount = Mathf.Min(1f, Amount + Time.unscaledDeltaTime / OpenSeconds);
            Step();
        }

        // Decides what is drawn this frame.
        private void Step()
        {
            var s = Settings;
            var camera = _world.Camera;
            if (s.Algorithm == BlurAlgorithm.None)
            {
                camera.targetTexture = null;
                camera.enabled = true;
                _blurDue = false;
                Show();
                return;
            }

            var width = Mathf.Max(1, Mathf.RoundToInt(Screen.width * s.SceneScale));
            var height = Mathf.Max(1, Mathf.RoundToInt(Screen.height * s.SceneScale));
            var settled = s.Frozen && Captured && Amount >= 1f && !_blurDue;
            var resized = _shownWidth != Screen.width || _shownHeight != Screen.height;
            if (resized) Captured = false;
            if (settled && !resized)
            {
                // Nothing left to do but show it, so keep only what is shown.
                camera.enabled = false;
                _chain.Trim();
                if (s.View == BlurView.Backdrop) ReleaseSource();
                Show();
                return;
            }

            if (_source == null || _source.width != width || _source.height != height)
            {
                camera.targetTexture = null;
                ReleaseSource();
                _source = RenderTexture.GetTemporary(width, height, 24);
                _source.filterMode = FilterMode.Bilinear;
                camera.targetTexture = _source;
                Captured = false;
            }

            _shownWidth = Screen.width;
            _shownHeight = Screen.height;
            var turn = _frame++ % s.Interval == 0;
            var redraw = !Captured || (!s.Frozen && (turn || s.View == BlurView.Panel));
            camera.enabled = redraw;
            _blurDue = !Captured || (!s.Frozen && turn) || (s.Frozen && _drawnAmount < 1f);
            Show();
        }

        private int _shownWidth, _shownHeight;
        private float _drawnAmount;

        private float Sigma => Settings.Radius * Amount * _source.height;

        private Rect PanelRect
        {
            get
            {
                var size = Settings.PanelSize;
                var center = new Vector2(0.5f, 0.5f);
                if (Settings.Drift && !Settings.Frozen)
                    center += (1f - size) * 0.45f * new Vector2(Mathf.Sin(Time.time * 0.7f), Mathf.Sin(Time.time * 0.45f));
                return new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size);
            }
        }

        private Rect _panel;

        private void Record()
        {
            _cmd.Clear();
            using (new ProfilingScope(_cmd, _sampler))
            {
                var whole = new Rect(0f, 0f, _source.width, _source.height);
                var wanted = Settings.View == BlurView.Panel && Settings.Crop
                    ? new Rect(_panel.x * _source.width, _panel.y * _source.height, _panel.width * _source.width, _panel.height * _source.height)
                    : whole;
                _chain.Record(_cmd, _source, wanted, Sigma);
            }

            _blurDue = false;
            _drawnAmount = Amount;
            Captured = true;
            ShowBlur();
        }

        // The world was drawn this frame: blur it before the UI shows it.
        private void AfterCameras(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!_blurDue || !_world.Camera.enabled || !cameras.Contains(_world.Camera)) return;
            Record();
            context.ExecuteCommandBuffer(_cmd);
            context.Submit();
        }

        // It wasn't, so there may be no camera at all to wait for.
        private void LateUpdate()
        {
            if (!Showing || !_blurDue || _world.Camera.enabled) return;
            Record();
            Graphics.ExecuteCommandBuffer(_cmd);
        }

        private void Show()
        {
            _panel = Settings.View == BlurView.Panel ? PanelRect : new Rect(0f, 0f, 1f, 1f);
            var on = Settings.Algorithm != BlurAlgorithm.None;
            _sharp.texture = _source;
            _blurred.gameObject.SetActive(on);
            Place(_tint.rectTransform, _panel);
            Place(_blurred.rectTransform, _panel);

            // The shrunk result can't be sharper than about its own pixels: fade into it.
            var fade = !on || _source == null ? 1f : Mathf.Clamp01(Sigma / Mathf.Max(2f, Settings.Downsample));
            _blurred.color = new Color(1f, 1f, 1f, fade);
            _sharp.gameObject.SetActive(on && _source != null && (Settings.View == BlurView.Panel || fade < 1f));
            var tint = Settings.View == BlurView.Panel ? new Color(1f, 1f, 1f, 0.06f) : new Color(0f, 0f, 0f, 0.25f);
            tint.a *= Amount;
            _tint.color = tint;
            _card.SetActive(Settings.View == BlurView.Backdrop);
            _card.transform.localScale = Vector3.one * Mathf.SmoothStep(0.8f, 1f, Amount);
            if (on) ShowBlur();
        }

        private void ShowBlur()
        {
            if (_chain.Output == null) return;
            // Off the settled backdrop the source is gone, but the area was measured in its pixels.
            var width = Mathf.RoundToInt(Screen.width * Settings.SceneScale);
            var height = Mathf.RoundToInt(Screen.height * Settings.SceneScale);
            _blurred.texture = _chain.Output;
            _blurred.uvRect = _chain.UVs(new Rect(_panel.x * width, _panel.y * height, _panel.width * width, _panel.height * height));
        }

        private void ReleaseSource()
        {
            if (_source == null) return;
            if (_world != null) _world.Camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(_source);
            _source = null;
        }

        private void BuildUI()
        {
            _canvasGo = new GameObject("BlurCanvas");
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -2; // under the demo's own buttons
            Heartwood.Game.ConfigureDefaultCanvasScaler(_canvasGo.AddComponent<CanvasScaler>());

            T Add<T>(string name) where T : Graphic
            {
                var graphic = new GameObject(name, typeof(RectTransform), typeof(T)).GetComponent<T>();
                graphic.transform.SetParent(_canvasGo.transform, false);
                graphic.raycastTarget = false;
                Place(graphic.rectTransform, new Rect(0f, 0f, 1f, 1f));
                return graphic;
            }

            _sharp = Add<RawImage>("World");
            _blurred = Add<RawImage>("Blurred");
            _tint = Add<Image>("Tint");
            var card = Add<Image>("Popup");
            card.color = new Color(0.94f, 0.94f, 0.97f);
            Place(card.rectTransform, new Rect(0.32f, 0.3f, 0.36f, 0.4f));
            _card = card.gameObject;
            DemoUI.Text(_card.transform, "Title", 64f, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600f, 200f)).text = "Popup";
            _card.GetComponentInChildren<TMPro.TMP_Text>().color = new Color(0.15f, 0.17f, 0.25f);
        }

        private static void Place(RectTransform rect, Rect area)
        {
            rect.anchorMin = area.min;
            rect.anchorMax = area.max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
