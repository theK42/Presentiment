using System.Collections.Generic;
using Heartwood.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Presentiment
{
    public enum TransitionKind
    {
        Crossfade,   // straight from one to the other
        FadeToBlack, // old down to black, new up from black
        IrisToBlack, // a circle closes on the old one, then opens on the new one
        IrisReveal,  // the new one grows from a point over the old one, no black
        Wipe,        // a line crosses the screen at an angle; --gap sets the black between
    }

    public enum TransitionState { Rest, Playing, Held }

    // How a letterboxed picture at rest is kept off the bars.
    public enum LetterboxMode
    {
        Viewport, // the camera draws into a smaller viewport; URP gives it an intermediate target
        Bars,     // UI bars drawn over a full-screen picture
        Mask,     // full-screen camera that draws the bars first, into depth, so nothing behind is shaded
    }

    // Goes between two 3D worlds. At rest, the shown world's camera draws straight to the
    // screen. During a transition the cameras draw to render textures instead, and one shader
    // blends them; a kind that goes through black only ever needs one world drawn at a time.
    public class TransitionRunner : MonoBehaviour
    {
        private const int Worlds = 2;

        private static readonly int TexBId = Shader.PropertyToID("_TexB");
        private static readonly int ProgressId = Shader.PropertyToID("_Progress");
        private static readonly int ModeId = Shader.PropertyToID("_Mode");
        private static readonly int ParamsId = Shader.PropertyToID("_Params");
        private static readonly int CenterId = Shader.PropertyToID("_Center");

        public static TransitionRunner Instance { get; private set; }

        public bool Showing { get; private set; }
        public int Current { get; private set; } // the world shown at rest
        public TransitionState State { get; private set; }
        public float Progress { get; private set; }

        public TransitionKind Kind { get; set; } = TransitionKind.Crossfade;
        public float Duration { get; set; } = 1.2f;   // seconds
        public float Softness { get; set; } = 0.05f;  // soft edges, in screen heights
        public float Gap { get; set; }                // black between the two in a wipe, in screen heights
        public float Angle { get; set; } = 45f;       // of the wipe, in degrees
        public Vector2 Center { get; set; } = new(0.5f, 0.5f); // of the iris, in screen UV
        public bool Smooth { get; set; } = true;      // ease in and out
        public bool Loop { get; set; }                // keep going back and forth
        public float Pause { get; set; } = 1f;        // at rest between loops, in seconds
        public int Objects { get; set; } = 80;        // in each world
        // A black-clear camera that keeps something drawing to the screen during a transition,
        // only so the Editor's Game view doesn't say "No cameras rendering". Only the Editor
        // says that, so a player has no use for it (see Application.isEditor). It is not what
        // clears the letterbox: that is a command at the start of the frame (ClearBars), which
        // costs no camera. Un-stripped the camera cost about 0.8 ms a frame, so keep it Lean.
        public bool ScreenCamera { get; set; } = Application.isEditor;

        // A synthetic fill-rate load in each world: this many full-screen layers, each running a
        // loop of FillCost iterations per pixel. For telling whether a smaller viewport pays off.
        public int Fill { get; set; }
        public int FillCost { get; set; } = 64;

        // For a screen taller or wider than the game is designed for: the content keeps this
        // aspect ratio (width / height), 0 for none, and the rest of the screen is black.
        // See LetterboxMode for how the bars are made. During a transition, Viewport and Mask are
        // the same: the worlds draw to viewport-sized textures, and ClearBars clears around them.
        public float Letterbox { get; set; }
        public LetterboxMode LetterboxMode { get; set; } = LetterboxMode.Mask;

        // Strip every camera here down (see LeanCamera): the screen camera, and the world cameras too.
        public bool Lean { get; set; } = true;

        public int CamerasDrawing
        {
            get
            {
                var count = 0;
                if (_worlds != null)
                    foreach (var world in _worlds)
                        if (world.Camera.enabled) count++;
                return count;
            }
        }

        private readonly TransitionWorld[] _worlds = new TransitionWorld[Worlds];
        private readonly RenderTexture[] _textures = new RenderTexture[Worlds];
        private GameObject _canvasGo;
        private GameObject _barsGo;
        private CommandBuffer _clear;
        private Camera _screenCamera;
        private RawImage _composite;
        private Material _compositeMaterial;
        private Material _worldMaterial;
        private Material _fillMaterial;
        private Material _maskMaterial;
        private int _from, _to;
        private float _time, _wait;
        private bool _sceneCameraWasOn;

        private static readonly Rect Full = new(0f, 0f, 1f, 1f);

        // The part of the screen the content has, in 0..1.
        private Rect Viewport
        {
            get
            {
                if (Letterbox <= 0f) return Full;
                var screen = Screen.width / (float)Screen.height;
                if (screen > Letterbox)
                {
                    var width = Letterbox / screen;
                    return new Rect((1f - width) * 0.5f, 0f, width, 1f);
                }

                var height = screen / Letterbox;
                return new Rect(0f, (1f - height) * 0.5f, 1f, height);
            }
        }

        // The part of the screen a world camera covers at rest, and a transition draws over.
        private Rect RestRect => Letterbox > 0f && LetterboxMode == LetterboxMode.Viewport ? Viewport : Full;
        private Rect TransitionRect => Letterbox > 0f && LetterboxMode != LetterboxMode.Bars ? Viewport : Full;

        // Created on first use, beside the stress runner it shares its demo flow with.
        public static TransitionRunner Ensure() =>
            Instance != null ? Instance : StressRunner.Instance.gameObject.AddComponent<TransitionRunner>();

        private void Awake() => Instance = this;

        private void OnDestroy() => RenderPipelineManager.beginContextRendering -= ClearBars;

        // Shows the first world at rest, taking any other demo down.
        public void Begin()
        {
            Clear();
            StressRunner.Instance.Configure(Approach.None, 0, true);

            var scene = StressRunner.Instance.SceneCamera;
            _sceneCameraWasOn = scene != null && scene.enabled;
            if (scene != null) scene.enabled = false;

            _worldMaterial = Resources.Load<Material>("Transitions/World");
            var composite = Resources.Load<Material>("Transitions/Composite");
            if (_worldMaterial == null || composite == null)
                throw new System.InvalidOperationException("Run Presentiment > Rebuild Transition Assets first.");
            _compositeMaterial = new Material(composite);

            _canvasGo = new GameObject("TransitionCanvas");
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -2; // under the bars, which are under the demo's own buttons
            var rect = (RectTransform)new GameObject("Composite", typeof(RectTransform), typeof(RawImage)).transform;
            rect.SetParent(_canvasGo.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            _composite = rect.GetComponent<RawImage>();
            _composite.material = _compositeMaterial;
            _composite.raycastTarget = false;
            // During a transition no camera draws to the screen, and the Editor then ignores the
            // frame clear (ClearBars), so the bars are drawn too: a few quads, only while it runs.
            if (Letterbox > 0f && LetterboxMode != LetterboxMode.Bars) BuildBars(_canvasGo.transform);

            // While the world cameras draw to textures, nothing draws to the screen itself, and
            // Unity says so on the Game view. This camera draws nothing but a black clear, so
            // there is always one; it is off at rest, when a world camera is the one.
            _screenCamera = new GameObject("Transition screen camera").AddComponent<Camera>();
            _screenCamera.transform.SetParent(transform, false);
            _screenCamera.clearFlags = CameraClearFlags.SolidColor;
            _screenCamera.backgroundColor = Color.black;
            _screenCamera.cullingMask = 0;
            _screenCamera.depth = 0f;
            _screenCamera.enabled = false;

            if (Letterbox > 0f && LetterboxMode == LetterboxMode.Bars)
            {
                _barsGo = new GameObject("LetterboxBars");
                var bars = _barsGo.AddComponent<Canvas>();
                bars.renderMode = RenderMode.ScreenSpaceOverlay;
                bars.sortingOrder = -1; // over the picture, under the demo's own buttons
                BuildBars(_barsGo.transform);
            }
            if (Letterbox > 0f && LetterboxMode != LetterboxMode.Bars) RenderPipelineManager.beginContextRendering += ClearBars;

            if (Fill > 0)
            {
                var fill = Resources.Load<Material>("Transitions/Fill");
                if (fill == null) throw new System.InvalidOperationException("Run Presentiment > Rebuild Transition Assets first.");
                _fillMaterial = new Material(fill);
                _fillMaterial.SetFloat("_Iterations", FillCost);
            }

            for (var i = 0; i < Worlds; i++) _worlds[i] = TransitionWorld.Build(i, _worldMaterial, Objects, Fill, _fillMaterial);
            if (Lean)
            {
                LeanCamera.Apply(_screenCamera);
                foreach (var world in _worlds) LeanCamera.Apply(world.Camera);
            }

            if (Letterbox > 0f && LetterboxMode == LetterboxMode.Mask)
            {
                _maskMaterial = Resources.Load<Material>("Transitions/Mask");
                if (_maskMaterial == null) throw new System.InvalidOperationException("Run Presentiment > Rebuild Transition Assets first.");
                foreach (var world in _worlds) world.AddMask(Viewport, _maskMaterial);
            }

            Showing = true;
            Current = 0;
            ToRest();
        }

        public void Clear()
        {
            if (!Showing) return;
            Showing = false;
            RenderPipelineManager.beginContextRendering -= ClearBars;
            ReleaseTextures();
            for (var i = 0; i < Worlds; i++)
            {
                _worlds[i]?.Destroy();
                _worlds[i] = null;
            }

            if (_canvasGo != null) Destroy(_canvasGo);
            if (_barsGo != null) Destroy(_barsGo);
            _barsGo = null;
            if (_screenCamera != null) Destroy(_screenCamera.gameObject);
            _screenCamera = null;
            if (_compositeMaterial != null) Destroy(_compositeMaterial);
            if (_fillMaterial != null) Destroy(_fillMaterial);
            _fillMaterial = null;
            _canvasGo = null;
            _compositeMaterial = null;

            var scene = StressRunner.Instance != null ? StressRunner.Instance.SceneCamera : null;
            if (scene != null) scene.enabled = _sceneCameraWasOn;
        }

        // Back to showing one world at rest.
        public void Show(int world)
        {
            if (!Showing) Begin();
            Current = Mathf.Clamp(world, 0, Worlds - 1);
            ToRest();
        }

        // Goes to the other world, from wherever it is now.
        public void Play()
        {
            if (!Showing) Begin();
            if (State == TransitionState.Playing) Finish();
            _from = Current;
            _to = 1 - Current;
            _time = 0f;
            EnsureTextures();
            State = TransitionState.Playing;
            Apply(0f);
        }

        // Holds still part-way, to look at or measure.
        public void Scrub(float progress)
        {
            if (!Showing) Begin();
            if (State == TransitionState.Playing) Finish();
            _from = Current;
            _to = 1 - Current;
            EnsureTextures();
            State = TransitionState.Held;
            Apply(Mathf.Clamp01(progress));
        }

        public void NextKind()
        {
            var kinds = (TransitionKind[])System.Enum.GetValues(typeof(TransitionKind));
            Kind = kinds[((int)Kind + 1) % kinds.Length];
            Play();
        }

        private void Update()
        {
            if (!Showing) return;
            var time = Time.time;
            for (var i = 0; i < Worlds; i++) _worlds[i].Update(time, i);

            switch (State)
            {
                case TransitionState.Playing:
                    _time += Time.unscaledDeltaTime;
                    var raw = Mathf.Clamp01(_time / Mathf.Max(Duration, 0.05f));
                    Apply(Smooth ? raw * raw * (3f - 2f * raw) : raw);
                    if (raw >= 1f) Finish();
                    break;

                case TransitionState.Rest:
                    _wait += Time.unscaledDeltaTime;
                    if (Loop && _wait >= Pause) Play();
                    break;
            }
        }

        private void Finish()
        {
            Current = _to;
            ToRest();
        }

        private void ToRest()
        {
            State = TransitionState.Rest;
            Progress = 0f;
            _wait = 0f;
            for (var i = 0; i < Worlds; i++)
            {
                _worlds[i].Camera.targetTexture = null;
                _worlds[i].Camera.rect = RestRect;
                _worlds[i].SetMasked(true);
                _worlds[i].Camera.enabled = i == Current;
            }

            ReleaseTextures();
            _canvasGo.SetActive(false);
            _screenCamera.enabled = false;
        }

        private void Apply(float p)
        {
            Progress = p;
            var dip = Kind is TransitionKind.FadeToBlack or TransitionKind.IrisToBlack;
            var needFrom = p <= 0f || (p < 1f && (!dip || p < 0.5f));
            var needTo = p >= 1f || (p > 0f && (!dip || p >= 0.5f));
            _screenCamera.enabled = ScreenCamera;
            _worlds[_from].Camera.enabled = needFrom;
            _worlds[_to].Camera.enabled = needTo;

            _composite.texture = _textures[_from];
            var material = _compositeMaterial;
            material.SetTexture(TexBId, _textures[_to]);
            material.SetFloat(ProgressId, p);
            material.SetFloat(ModeId, (float)Kind);
            var port = TransitionRect;
            material.SetVector(ParamsId, new Vector4(Softness, Gap, Angle,
                Screen.width * port.width / (Screen.height * port.height)));
            var place = (RectTransform)_composite.transform;
            place.anchorMin = port.position;
            place.anchorMax = port.position + port.size;
            material.SetVector(CenterId, new Vector4(Center.x, Center.y, 0f, 0f));
        }

        private void EnsureTextures()
        {
            var port = TransitionRect;
            var width = Mathf.Max(1, Mathf.RoundToInt(Screen.width * port.width));
            var height = Mathf.Max(1, Mathf.RoundToInt(Screen.height * port.height));
            for (var i = 0; i < Worlds; i++)
            {
                // A camera's rect is within its target, so a texture is drawn whole.
                _worlds[i].Camera.rect = Full;
                _worlds[i].SetMasked(false); // the texture is already the viewport's shape
                var texture = _textures[i];
                if (texture != null && texture.width == width && texture.height == height) continue;
                _worlds[i].Camera.targetTexture = null;
                if (texture != null) RenderTexture.ReleaseTemporary(texture);
                _textures[i] = RenderTexture.GetTemporary(width, height, 24);
                _worlds[i].Camera.targetTexture = _textures[i];
            }

            _canvasGo.SetActive(true);
            _screenCamera.enabled = ScreenCamera;
        }

        // Before any camera draws this frame, clear the whole screen. A camera with a smaller
        // viewport only clears that viewport, and a render texture transition draws the
        // viewport with UI, so this is what keeps the bars black. One command: no camera, no
        // culling, no render graph.
        private void ClearBars(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!Showing) return;
            var ours = false;
            foreach (var camera in cameras)
                if (camera == _worlds[0].Camera || camera == _worlds[1].Camera)
                {
                    ours = true;
                    break;
                }

            // Masked at rest, the camera covers the whole screen and clears it itself.
            if (!ours || (State == TransitionState.Rest && LetterboxMode == LetterboxMode.Mask)) return;
            _clear ??= new CommandBuffer { name = "Letterbox clear" };
            _clear.Clear();
            _clear.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            _clear.ClearRenderTarget(true, true, Color.black);
            context.ExecuteCommandBuffer(_clear);
        }

        // Black UI over the edges of a full-screen picture.
        private void BuildBars(Transform parent)
        {
            var port = Viewport;
            Bar(parent, new Rect(0f, 0f, port.xMin, 1f));
            Bar(parent, new Rect(port.xMax, 0f, 1f - port.xMax, 1f));
            Bar(parent, new Rect(0f, 0f, 1f, port.yMin));
            Bar(parent, new Rect(0f, port.yMax, 1f, 1f - port.yMax));
        }

        private static void Bar(Transform parent, Rect area)
        {
            if (area.width <= 0.0001f || area.height <= 0.0001f) return;
            var rect = (RectTransform)new GameObject("Bar", typeof(RectTransform), typeof(Image)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = area.position;
            rect.anchorMax = area.position + area.size;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = rect.GetComponent<Image>();
            image.color = Color.black;
            image.raycastTarget = false;
        }

        private void ReleaseTextures()
        {
            for (var i = 0; i < Worlds; i++)
            {
                if (_worlds[i] != null && _worlds[i].Camera != null) _worlds[i].Camera.targetTexture = null;
                if (_textures[i] != null) RenderTexture.ReleaseTemporary(_textures[i]);
                _textures[i] = null;
            }
        }
    }
}
