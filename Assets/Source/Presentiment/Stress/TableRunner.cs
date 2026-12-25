using System;
using System.Collections.Generic;
using Heartwood.Rendering;
using Heartwood.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Presentiment
{
    public enum TableContent
    {
        Knot, // spins inside its cell
        Bust, // a capsule far taller than its square cell, rocking: stands in for a character
        Teapot, // in each look, a column of each
    }

    public enum CellShape
    {
        Rect,
        Circle, // round portraits: the clip, the plate and the frame
    }

    // A scrolling, masked table of spinning models, on a Screen Space - Camera canvas.
    public class TableRunner : MonoBehaviour
    {
        public const string RowAddress = "stress-row";
        public static readonly string[] ModelAddresses = { StressRunner.ModelAddress, "stress-model-b" };

        [SerializeField] private Camera _camera;
        [SerializeField] private View _table;
        [SerializeField] private View _rttCell;
        [SerializeField] private Mesh[] _meshes;
        [SerializeField] private Material[] _materials;
        [SerializeField] private Material _depthMaterial;
        [SerializeField] private Material _plateMaterial;
        [SerializeField] private float _meshRadius = 1f;

        public static TableRunner Instance { get; private set; }

        // These take effect at the next Configure. Camera-canvas tables only.
        public TableContent Content { get; set; }
        public Outline Outline { get; set; } // the teapots'
        public float OutlineWidth { get; set; } = 0.003f; // in screen heights
        public bool ClipCells { get; set; } // keep each model inside its own cell
        public CellShape Shape { get; set; } // of the cell's plate, and of the clip if there is one
        public bool Dither { get; set; }     // fade by noise, so a frame and a badge fade with their cell
        public bool Frames { get; set; }     // a frame and a badge, drawn over each model


        public Approach Approach { get; private set; }
        public int Rows { get; private set; }
        public bool Animate { get; private set; } = true;
        public float AutoScroll { get; set; } // canvas units per second, back and forth
        public MaskMode Mask => _mask != null ? _mask.Mode : MaskMode.None;
        public float Softness => _mask != null ? _mask.Softness : 80f;
        public bool Showing => _canvasGo != null;
        public View RttCell => _rttCell;
        public float MeshRadius => Content == TableContent.Teapot ? 1f : _meshRadius;
        public int Variants => Content == TableContent.Teapot ? Teapots.Looks : _meshes.Length;
        public float RowWidth => _scroll.viewport.rect.width;
        public Material PlateMaterial => _mask.Material(_plateMaterial);

        // For UI that has to show over the models in front of the canvas: it ignores depth.
        public Material OverlayMaterial
        {
            get
            {
                if (_overlayMaterial == null)
                {
                    _overlayMaterial = new Material(_plateMaterial);
                    _overlayMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
                }

                return _mask.Material(_overlayMaterial);
            }
        }

        private Material _overlayMaterial;
        private GameObject _canvasGo;
        private ScrollRect _scroll;
        private ViewportMask _mask;
        private Texture2D _backdrop;
        private GameObject _backdropGo;
        private float _direction = -1f;

        private void Awake() => Instance = this;

        public float Position
        {
            get => _scroll != null ? _scroll.verticalNormalizedPosition : 1f;
            set
            {
                if (_scroll == null) return;
                _scroll.StopMovement();
                _scroll.verticalNormalizedPosition = Mathf.Clamp01(value);
            }
        }

        // Models bound to rows right now, and how many of them have something to show.
        public (int bound, int loaded) Models
        {
            get
            {
                if (_canvasGo == null) return (0, 0);
                var rows = _canvasGo.GetComponentsInChildren<TableRow>(false);
                var loaded = 0;
                foreach (var row in rows) loaded += row.Loaded;
                return (rows.Length * TableRow.Columns, loaded);
            }
        }

        public void Clear()
        {
            if (_canvasGo == null) return;
            // Deactivated first, so nothing on it is found while it waits to be destroyed.
            _canvasGo.SetActive(false);
            Destroy(_canvasGo);
            _canvasGo = null;
            _scroll = null;
            _mask = null;
            _backdropGo = null;
            if (_overlayMaterial != null) Destroy(_overlayMaterial);
            _overlayMaterial = null;
        }

        public void Configure(Approach approach, MaskMode mask, int rows, bool animate, float autoScroll, float softness)
        {
            if (approach is not (Approach.CameraCanvas or Approach.RenderTexture))
                throw new ArgumentException("The table supports CameraCanvas and RenderTexture.");

            // Takes the grid and any previous table down, and restarts the statistics.
            StressRunner.Instance.Configure(Approach.None, 0, animate);

            Approach = approach;
            Rows = Mathf.Max(1, rows);
            Animate = animate;
            AutoScroll = autoScroll;
            _direction = -1f;
            CellClip.Shape = Shape == CellShape.Circle ? TableArt.Circle.texture : null;

            _canvasGo = new GameObject("TableCanvas");
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = WorldRunner.CanvasCamera(_camera);
            canvas.planeDistance = 100f;
            Heartwood.Game.ConfigureDefaultCanvasScaler(_canvasGo.AddComponent<CanvasScaler>());
            _canvasGo.AddComponent<GraphicRaycaster>();
            EnsureEventSystem();
            BuildBackdrop();
            Canvas.ForceUpdateCanvases();

            var table = Instantiate(_table, canvas.transform, false);
            _scroll = table.GetReference("Scroll").GetComponent<ScrollRect>();
            _mask = _scroll.viewport.GetComponent<ViewportMask>();
            _mask.Mode = mask;
            _mask.Softness = softness;
            _mask.Dither = Dither;
            Canvas.ForceUpdateCanvases();

            table.SetTable("Scroll", RowAddress, Rows, new TableAdapter
            {
                OnAttach = (view, index, _) => view.GetComponent<TableRow>().Bind(this, index),
            });
        }

        private Mesh _capsule;

        private Mesh Capsule
        {
            get
            {
                if (_capsule != null) return _capsule;
                var primitive = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                _capsule = primitive.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(primitive);
                return _capsule;
            }
        }

        public Mesh ModelMesh(int variant) => _meshes[variant];
        public Material ModelMaterial(int variant) => _materials[variant];

        // Puts one of the models in a cell.
        public void Show(int variant, MeshFilter filter, MeshRenderer meshRenderer, View rttCell, CellClip clip)
        {
            if (rttCell != null)
            {
                var teapot = Content == TableContent.Teapot;
                if (teapot)
                {
                    Teapots.LoadedOutline = Outline;
                    Teapots.LoadedWidth = Teapots.InPicture(OutlineWidth,
                        ((RectTransform)rttCell.transform).rect.height * _canvasGo.GetComponent<Canvas>().scaleFactor);
                }

                rttCell.SetModel("Model", teapot ? Teapots.Address(variant) : ModelAddresses[variant], new ModelOptions
                {
                    Orthographic = true,
                    BoundingBox = new Bounds(Vector3.zero, Vector3.one * (2f * MeshRadius)),
                    BoundingBoxScale = 1f,
                    Rotation = Quaternion.identity,
                    RenderEveryFrame = Animate,
                });
                return;
            }

            // Drawn after the plates (the canvas, order 0) and before the frames (order 2).
            meshRenderer.sortingOrder = 1;
            if (Content == TableContent.Teapot)
            {
                filter.sharedMesh = Teapots.Mesh;
                DressTeapot(meshRenderer, variant, clip);
                return;
            }

            filter.sharedMesh = Content == TableContent.Bust ? Capsule : _meshes[variant];
            // Unmasked, a cell draws the authored material itself, the same object the world can use.
            // Masked, it needs a copy: the copy carries the mask's screen rect, and only the
            // masked variant clips to cells.
            var color = _mask.Mode == MaskMode.None && !ClipCells
                ? _materials[variant]
                : _mask.Material(_materials[variant]);
            meshRenderer.sharedMaterials = _mask.Fades
                ? new[] { _mask.Material(_depthMaterial), color }
                : new[] { color };
        }

        // As for the knots, and an outline too: its depth and the model's first, so that where they fade
        // neither shows through the other.
        private void DressTeapot(MeshRenderer renderer, int look, CellClip clip)
        {
            if (_mask.Mode == MaskMode.None && !ClipCells)
            {
                Teapots.Dress(renderer, look, Outline, OutlineWidth);
                return;
            }

            var hull = Outline == Outline.Hull ? OutlineWidth : 0f;
            var materials = new List<Material>();
            if (_mask.Fades)
            {
                materials.Add(_mask.Material(_depthMaterial));
                if (hull > 0f) materials.Add(_mask.Material(Teapots.Hull(hull, true)));
            }

            foreach (var material in Teapots.Materials(look, hull)) materials.Add(_mask.Material(material));
            renderer.sharedMaterials = materials.ToArray();
            // Lines are one draw over the model, so nothing needs their depth. The cell has to clip them too.
            Teapots.Draw(renderer, Outline, OutlineWidth, _mask.Material, lines => { if (clip != null) clip.Add(lines); });
        }

        private void Update()
        {
            if (_scroll == null || AutoScroll <= 0f) return;
            var travel = _scroll.content.rect.height - _scroll.viewport.rect.height;
            if (travel <= 0f) return;

            var next = _scroll.verticalNormalizedPosition + _direction * AutoScroll * Time.deltaTime / travel;
            if (next <= 0f) _direction = 1f;
            else if (next >= 1f) _direction = -1f;
            _scroll.verticalNormalizedPosition = Mathf.Clamp01(next);
        }

        // Stripes behind the table, so a soft edge is visibly fading and not painting over.
        private void BuildBackdrop()
        {
            if (_backdrop == null)
            {
                _backdrop = new Texture2D(8, 8, TextureFormat.RGBA32, false)
                    { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
                var pixels = new List<Color32>();
                for (var y = 0; y < 8; y++)
                for (var x = 0; x < 8; x++)
                    pixels.Add((x + y) % 8 < 4 ? new Color32(46, 58, 92, 255) : new Color32(30, 36, 58, 255));
                _backdrop.SetPixels32(pixels.ToArray());
                _backdrop.Apply();
            }

            var go = _backdropGo = new GameObject("Backdrop", typeof(RectTransform), typeof(RawImage));
            var rect = (RectTransform)go.transform;
            rect.SetParent(_canvasGo.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = go.GetComponent<RawImage>();
            image.texture = _backdrop;
            image.uvRect = new Rect(0f, 0f, 24f, 14f);
            image.raycastTarget = false;
            UpdateBackdrop();
        }

        // The 3D world, when there is one, is the backdrop.
        public void UpdateBackdrop()
        {
            if (_backdropGo != null)
                _backdropGo.SetActive(WorldRunner.Instance == null || !WorldRunner.Instance.Showing);
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule))
                .transform.SetParent(transform, false);
        }

        private void OnDestroy()
        {
            if (_backdrop != null) Destroy(_backdrop);
        }
    }
}
