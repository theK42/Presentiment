using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Presentiment
{
    public enum ParticleMode
    {
        Unity,  // a ParticleSystem, drawn by its own renderer
        Canvas, // quads in a UI Graphic, drawn by the canvas
    }

    // A Unity particle system on a Screen Space - Camera canvas of its own, above the others,
    // that trails the mouse, or a finger while it is down, and bursts when pressed.
    // Particles are emitted by hand, so the canvas's scale never has to be known in advance.
    public class PointerParticles : MonoBehaviour
    {
        private const float Depth = -150f; // canvas units toward the camera, in front of the models
        private const int SortingOrder = 5;

        [SerializeField] private Camera _camera;
        [SerializeField] private Material _material;
        [SerializeField] private Material _uiMaterial;

        public static PointerParticles Instance { get; private set; }

        public bool Showing => _canvas != null;
        public float Density { get; private set; } = 20f; // particles per 100 canvas units travelled
        public float Idle { get; private set; } = 30f;    // particles per second while still
        public float Size { get; private set; } = 40f;    // canvas units
        public float Lifetime { get; private set; } = 0.9f;
        public int Burst { get; private set; } = 40;
        public ParticleMode Mode { get; private set; }
        public bool Demo { get; private set; }            // a virtual pointer, for when there is no real one
        public int Alive => _graphic != null ? _graphic.Count : _system != null ? _system.particleCount : 0;

        private Canvas _canvas;
        private RectTransform _rect;
        private ParticleSystem _system;
        private CanvasParticles _graphic;
        private Material _uiMaterialInstance;
        private Material _materialInstance;
        private Texture2D _dot;
        private Vector2 _last;
        private bool _hasLast;
        private float _idleCarry;
        private float _nextDemoBurst;

        private void Awake() => Instance = this;

        public void Configure(bool enabled, float density, float idle, float size, float lifetime, int burst,
            bool demo, ParticleMode mode = ParticleMode.Unity)
        {
            Density = Mathf.Max(0f, density);
            Idle = Mathf.Max(0f, idle);
            Size = Mathf.Max(1f, size);
            Lifetime = Mathf.Max(0.05f, lifetime);
            Burst = Mathf.Max(0, burst);
            Demo = demo;
            _hasLast = false;

            if (!enabled || mode != Mode) Clear();
            Mode = mode;
            if (enabled && _canvas == null) Build();
        }

        public void Clear()
        {
            if (_canvas == null) return;
            _canvas.gameObject.SetActive(false);
            Destroy(_canvas.gameObject);
            _canvas = null;
            _system = null;
            _graphic = null;
            if (_materialInstance != null) Destroy(_materialInstance);
            if (_uiMaterialInstance != null) Destroy(_uiMaterialInstance);
            if (_dot != null) Destroy(_dot);
        }

        // Emits a burst at a viewport position (0,0 bottom left to 1,1 top right).
        public void BurstAtViewport(Vector2 viewport)
        {
            if (_canvas == null) return;
            var screen = new Vector2(viewport.x * Screen.width, viewport.y * Screen.height);
            if (ToCanvas(screen, out var local)) EmitBurst(local);
        }

        private void Build()
        {
            var go = new GameObject("ParticleCanvas");
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceCamera;
            _canvas.worldCamera = WorldRunner.CanvasCamera(_camera);
            // UI quads sit on the plane and models stand in front of it, so a canvas of quads has to
            // be nearer than they are, where particles that are placed in front can just be placed.
            _canvas.planeDistance = WorldRunner.UiPlane - (Mode == ParticleMode.Canvas ? 3f : 0f);
            _canvas.sortingOrder = SortingOrder;
            Heartwood.Game.ConfigureDefaultCanvasScaler(go.AddComponent<CanvasScaler>());
            _rect = (RectTransform)_canvas.transform;

            _dot = new Texture2D(64, 64, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[64 * 64];
            for (var y = 0; y < 64; y++)
            for (var x = 0; x < 64; x++)
            {
                var d = Mathf.Clamp01(new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f);
                var a = Mathf.Pow(1f - d, 2f);
                pixels[y * 64 + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            _dot.SetPixels32(pixels);
            _dot.Apply();

            if (Mode == ParticleMode.Canvas)
            {
                var quads = new GameObject("Particles", typeof(RectTransform), typeof(CanvasRenderer), typeof(CanvasParticles));
                var rect = (RectTransform)quads.transform;
                rect.SetParent(go.transform, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                _graphic = quads.GetComponent<CanvasParticles>();
                _graphic.raycastTarget = false;
                _graphic.Texture = _dot;
                _uiMaterialInstance = new Material(_uiMaterial);
                _graphic.material = _uiMaterialInstance;
                Canvas.ForceUpdateCanvases();
                return;
            }

            _materialInstance = new Material(_material);
            _materialInstance.SetTexture("_BaseMap", _dot);

            var child = new GameObject("Particles", typeof(ParticleSystem));
            child.transform.SetParent(go.transform, false);
            _system = child.GetComponent<ParticleSystem>();
            _system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = _system.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 6000;
            main.startLifetime = Lifetime;

            var emission = _system.emission;
            emission.enabled = false;
            var shape = _system.shape;
            shape.enabled = false;

            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.3f), new GradientAlphaKey(0f, 1f) });
            var color = _system.colorOverLifetime;
            color.enabled = true;
            color.color = fade;

            var size = _system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            var particleRenderer = child.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = _materialInstance;
            particleRenderer.sortingOrder = SortingOrder;
            particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;

            _system.Play();
            Canvas.ForceUpdateCanvases();
        }

        private void Update()
        {
            if (_canvas == null) return;
            _canvas.worldCamera = WorldRunner.CanvasCamera(_camera);

            var have = Read(out var local, out var began);
            if (!have)
            {
                _hasLast = false;
                return;
            }

            if (began) EmitBurst(local);

            if (_hasLast)
            {
                var distance = Vector2.Distance(_last, local);
                var count = Mathf.Min(400, Mathf.FloorToInt(distance / 100f * Density));
                for (var i = 1; i <= count; i++) EmitOne(Vector2.Lerp(_last, local, i / (float)count), 1f);
            }

            _idleCarry += Idle * Time.deltaTime;
            for (; _idleCarry >= 1f; _idleCarry -= 1f) EmitOne(local, 1f);

            _last = local;
            _hasLast = true;
        }

        // The pointer in canvas units, if there is one to follow right now.
        private bool Read(out Vector2 local, out bool began)
        {
            began = false;
            local = default;

            if (Demo)
            {
                var r = _rect.rect;
                var t = Time.time;
                local = new Vector2(Mathf.Sin(t * 1.3f) * 0.38f * r.width, Mathf.Sin(t * 1.9f + 1f) * 0.32f * r.height);
                if (t >= _nextDemoBurst)
                {
                    _nextDemoBurst = t + 2f;
                    began = true;
                }
                return true;
            }

            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.isPressed)
            {
                began = touch.primaryTouch.press.wasPressedThisFrame;
                return ToCanvas(touch.primaryTouch.position.ReadValue(), out local);
            }

            var mouse = Mouse.current;
            if (mouse == null) return false;
            began = mouse.leftButton.wasPressedThisFrame;
            return ToCanvas(mouse.position.ReadValue(), out local);
        }

        private bool ToCanvas(Vector2 screen, out Vector2 local) =>
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, screen, _canvas.worldCamera, out local);

        private void EmitBurst(Vector2 local)
        {
            for (var i = 0; i < Burst; i++) EmitOne(local, 6f);
        }

        // speed multiplies the particle's drift: a trail drifts, a burst flies.
        private void EmitOne(Vector2 local, float speed)
        {
            if (_graphic != null)
            {
                var d = Random.insideUnitCircle.normalized;
                var jitter = Random.insideUnitCircle * (Size * 0.3f);
                _graphic.Add(local + jitter, d * Random.Range(20f, 70f) * speed, Size * Random.Range(0.5f, 1.2f),
                    Lifetime * Random.Range(0.7f, 1.1f),
                    Color.HSVToRGB((Time.time * 0.25f + Random.value * 0.12f) % 1f, 0.65f, 1f));
                return;
            }

            var scale = _rect.lossyScale.x;
            var spread = Random.insideUnitCircle;
            var direction = Random.insideUnitCircle.normalized;
            var emit = new ParticleSystem.EmitParams
            {
                position = _rect.TransformPoint(new Vector3(local.x + spread.x * Size * 0.3f,
                    local.y + spread.y * Size * 0.3f, Depth)),
                velocity = (Vector3)(direction * Random.Range(20f, 70f) * speed * scale),
                startSize = Size * scale * Random.Range(0.5f, 1.2f),
                startLifetime = Lifetime * Random.Range(0.7f, 1.1f),
                startColor = Color.HSVToRGB((Time.time * 0.25f + Random.value * 0.12f) % 1f, 0.65f, 1f),
            };
            _system.Emit(emit, 1);
        }

        private void OnDestroy() => Clear();
    }
}
