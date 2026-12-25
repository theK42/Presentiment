using System.Collections.Generic;
using Heartwood.Rendering;
using Heartwood.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Presentiment
{
    public enum Approach
    {
        None,
        RenderTexture,  // Heartwood's View.SetModel, the baseline
        CameraCanvas,   // MeshRenderers inside a Screen Space - Camera canvas
        CanvasRenderer, // the mesh drawn by the UI itself, in an overlay canvas
    }

    public enum GridContent
    {
        Knot,
        Teapot, // in each look in turn. CanvasRenderer still draws knots: without a depth buffer a teapot falls apart
    }

    // Fills the screen with a grid of the same spinning model, built one of several ways.
    public class StressRunner : MonoBehaviour
    {
        public const string ModelAddress = "stress-model";

        [SerializeField] private Camera _camera;
        [SerializeField] private View _rttCell;
        [SerializeField] private GameObject _model;
        [SerializeField] private Mesh _mesh;
        [SerializeField] private Material _uiMaterial;
        [SerializeField] private float _meshRadius = 1f;

        public static StressRunner Instance { get; private set; }

        // These take effect at the next Configure.
        public GridContent Content { get; set; }
        public Outline Outline { get; set; } // the teapots'
        public float OutlineWidth { get; set; } = 0.003f; // in screen heights

        public Approach Approach { get; private set; }
        public int Count { get; private set; }
        public bool Animate { get; private set; } = true;
        public bool Active { get; private set; } // a demo is showing, rather than the main menu
        public FrameStats Stats { get; private set; }
        public Camera SceneCamera => _camera;

        private GameObject _canvasGo;
        private readonly List<View> _views = new();

        private void Awake()
        {
            Instance = this;
            Stats = gameObject.AddComponent<FrameStats>();
            _camera.gameObject.AddComponent<CameraLighting>(); // or models would have the scene's light

            // Uncapped, and still running when the window isn't focused.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Application.runInBackground = true;
        }

        // Takes whichever demo is showing down again.
        public void Stop()
        {
            Configure(Approach.None, 0, Animate);
            Active = false;
        }

        // How many models are actually on screen; render-texture ones load asynchronously.
        public int Loaded
        {
            get
            {
                if (Approach != Approach.RenderTexture) return Approach == Approach.None ? 0 : Count;
                var loaded = 0;
                foreach (var view in _views)
                    if (view.GetReference("Model").GetComponent<RawImage>().texture != null)
                        loaded++;
                return loaded;
            }
        }

        public void Configure(Approach approach, int count, bool animate)
        {
            if (TryGetComponent(out TableRunner table)) table.Clear();
            if (TryGetComponent(out TransitionRunner transitions)) transitions.Clear();
            if (TryGetComponent(out BlurRunner blur)) blur.Clear();
            if (TryGetComponent(out LensRunner lens)) lens.Clear();
            if (TryGetComponent(out LookRunner look)) look.Clear();
            if (_canvasGo != null) Destroy(_canvasGo);
            _views.Clear();

            Active = true;
            Approach = approach;
            Count = Mathf.Max(0, count);
            Animate = animate;
            Spin.Animate = animate;
            Stats.ResetStats();

            if (approach == Approach.None || Count == 0) return;

            var canvas = BuildCanvas(approach);
            var size = ((RectTransform)canvas.transform).rect.size;
            var columns = Mathf.CeilToInt(Mathf.Sqrt(Count * size.x / size.y));
            var rows = Mathf.CeilToInt(Count / (float)columns);
            var cell = Mathf.Min(size.x / columns, size.y / rows);

            for (var i = 0; i < Count; i++)
            {
                var position = new Vector2(
                    (i % columns - (columns - 1) * 0.5f) * cell,
                    ((rows - 1) * 0.5f - i / columns) * cell);
                BuildCell(approach, canvas.transform, position, cell, i);
            }
        }

        private Canvas BuildCanvas(Approach approach)
        {
            _canvasGo = new GameObject("StressCanvas");
            var canvas = _canvasGo.AddComponent<Canvas>();
            if (approach == Approach.CameraCanvas)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = WorldRunner.CanvasCamera(_camera);
                canvas.planeDistance = 100f;
            }
            else
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = -1; // under the demo's own buttons
                canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.Normal;
            }

            Heartwood.Game.ConfigureDefaultCanvasScaler(_canvasGo.AddComponent<CanvasScaler>());
            Canvas.ForceUpdateCanvases();
            return canvas;
        }

        private void BuildCell(Approach approach, Transform parent, Vector2 position, float size, int index)
        {
            RectTransform rect;
            if (approach == Approach.RenderTexture)
            {
                var view = Instantiate(_rttCell, parent, false);
                _views.Add(view);
                rect = (RectTransform)view.transform;
            }
            else
            {
                rect = (RectTransform)new GameObject("Cell", typeof(RectTransform)).transform;
                rect.SetParent(parent, false);
            }

            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(size, size);

            var teapot = Content == GridContent.Teapot;
            var look = index % Teapots.Looks;
            var scale = size / (2f * _meshRadius);
            switch (approach)
            {
                case Approach.RenderTexture:
                    if (teapot)
                    {
                        Teapots.LoadedOutline = Outline;
                        Teapots.LoadedWidth = Teapots.InPicture(OutlineWidth, size * parent.GetComponent<Canvas>().scaleFactor);
                    }

                    _views[_views.Count - 1].SetModel("Model", teapot ? Teapots.Address(look) : ModelAddress, new ModelOptions
                    {
                        Orthographic = true,
                        BoundingBox = new Bounds(Vector3.zero, Vector3.one * (teapot ? 2f : 2f * _meshRadius)),
                        BoundingBoxScale = 1f,
                        Rotation = Quaternion.identity,
                        RenderEveryFrame = Animate,
                    });
                    break;

                case Approach.CameraCanvas:
                    var model = Instantiate(_model, rect, false);
                    model.transform.localScale = Vector3.one * scale;
                    // Toward the camera, so the model sits wholly in front of the canvas plane.
                    model.transform.localPosition = new Vector3(0f, 0f, -size * 0.5f);
                    if (teapot)
                    {
                        var filter = model.GetComponentInChildren<MeshFilter>();
                        filter.sharedMesh = Teapots.Mesh;
                        filter.transform.localScale = Vector3.one * _meshRadius;
                        Teapots.Dress(filter.GetComponent<MeshRenderer>(), look, Outline, OutlineWidth);
                        filter.GetComponent<Spin>().Tilt = Spin.TeapotTilt;
                    }

                    break;

                case Approach.CanvasRenderer:
                    var go = new GameObject("Mesh", typeof(RectTransform));
                    go.transform.SetParent(rect, false);
                    go.transform.localScale = Vector3.one * scale;
                    var graphic = go.AddComponent<CanvasMeshGraphic>();
                    graphic.material = _uiMaterial;
                    graphic.raycastTarget = false;
                    graphic.SetMesh(_mesh);
                    go.AddComponent<Spin>();
                    break;
            }
        }
    }
}
