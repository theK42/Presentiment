using Heartwood.Rendering;
using Heartwood.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Presentiment
{
    // One row of the table: a plate and a model per column, the models taking turns.
    [RequireComponent(typeof(View))]
    public class TableRow : MonoBehaviour
    {
        public const int Columns = 3;

        private class Cell
        {
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public View View;
            public CellClip Clip;
            public int Variant = -1;
        }

        private Cell[] _cells;

        public void Bind(TableRunner table, int row)
        {
            _cells ??= Build(table);
            for (var column = 0; column < Columns; column++)
            {
                var cell = _cells[column];
                var variant = (row * Columns + column) % table.Variants;
                if (cell.Variant == variant) continue;
                cell.Variant = variant;
                table.Show(variant, cell.Filter, cell.Renderer, cell.View, cell.Clip);
            }
        }

        // How many of this row's models are on screen; render-texture ones load late.
        public int Loaded
        {
            get
            {
                if (_cells == null) return 0;
                var loaded = 0;
                foreach (var cell in _cells)
                    if (cell.View == null || cell.View.GetComponent<RawImage>().texture != null)
                        loaded++;
                return loaded;
            }
        }

        private Cell[] Build(TableRunner table)
        {
            // The layout group hasn't sized this row yet when it is first bound.
            var size = new Vector2(table.RowWidth, ((RectTransform)transform).rect.height);
            var width = size.x / Columns;
            var side = Mathf.Min(width, size.y) * 0.92f;
            var bust = table.Content == TableContent.Bust && table.Approach == Approach.CameraCanvas;
            var cells = new Cell[Columns];
            var round = table.Shape == CellShape.Circle;
            RectTransform overlay = null;
            if (table.Frames && table.Approach == Approach.CameraCanvas)
            {
                // Its own canvas, sorted above the models, which are above the plates.
                var go = new GameObject("Overlay", typeof(RectTransform), typeof(Canvas));
                overlay = (RectTransform)go.transform;
                overlay.SetParent(transform, false);
                overlay.anchorMin = Vector2.zero;
                overlay.anchorMax = Vector2.one;
                overlay.offsetMin = overlay.offsetMax = Vector2.zero;
                var canvas = go.GetComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = 2;
            }

            for (var column = 0; column < Columns; column++)
            {
                var x = (column - (Columns - 1) * 0.5f) * width;
                var plate = new GameObject("Plate", typeof(RectTransform), typeof(Image));
                // A bust's cell is square, as a portrait's would be.
                Place(plate, x, bust ? new Vector2(side, side) : new Vector2(width - 16f, size.y - 8f));
                var image = plate.GetComponent<Image>();
                image.color = new Color(0.86f, 0.88f, 0.92f);
                image.material = table.PlateMaterial;
                image.raycastTarget = false;
                if (round) image.sprite = TableArt.Circle;

                var cell = cells[column] = new Cell();
                if (table.Approach == Approach.RenderTexture)
                {
                    cell.View = Instantiate(table.RttCell, transform, false);
                    Place(cell.View.gameObject, x, new Vector2(side, side));
                    cell.View.GetComponent<RawImage>().material = table.PlateMaterial;
                }
                else if (bust)
                {
                    // The head sits in the cell; the body hangs far below it.
                    var pivot = new GameObject("Bust", typeof(Rock));
                    pivot.transform.SetParent(transform, false);
                    pivot.transform.localPosition = new Vector3(x, 0f, -side * 0.5f);
                    var model = new GameObject("Model", typeof(MeshFilter), typeof(MeshRenderer));
                    model.transform.SetParent(pivot.transform, false);
                    model.transform.localScale = new Vector3(0.7f, 1.1f, 0.7f) * side; // a capsule is 1 by 2
                    model.transform.localPosition = new Vector3(0f, -0.75f * side, 0f);
                    cell.Filter = model.GetComponent<MeshFilter>();
                    cell.Renderer = model.GetComponent<MeshRenderer>();
                }
                else
                {
                    var model = new GameObject("Model", typeof(MeshFilter), typeof(MeshRenderer), typeof(Spin));
                    model.transform.SetParent(transform, false);
                    if (table.Content == TableContent.Teapot) model.GetComponent<Spin>().Tilt = Spin.TeapotTilt;
                    model.transform.localScale = Vector3.one * (side / (2f * table.MeshRadius));
                    // Toward the camera, so the model sits wholly in front of the canvas plane.
                    model.transform.localPosition = new Vector3(x, 0f, -side * 0.5f);
                    cell.Filter = model.GetComponent<MeshFilter>();
                    cell.Renderer = model.GetComponent<MeshRenderer>();
                }

                if (overlay != null)
                {
                    var frame = Overlay(overlay, round ? TableArt.Ring : TableArt.Border, x, 0f,
                        new Vector2(side, side), table.OverlayMaterial, new Color(0.95f, 0.75f, 0.25f));
                    frame.type = round ? UnityEngine.UI.Image.Type.Simple : UnityEngine.UI.Image.Type.Sliced;
                    // On the rim at the lower right.
                    var corner = side * (round ? 0.5f * 0.7071f : 0.5f - 0.14f);
                    Overlay(overlay, TableArt.Badge, x + corner, -corner, Vector2.one * side * 0.28f,
                        table.OverlayMaterial, Color.white);
                }

                if (table.ClipCells && cell.Renderer != null) (cell.Clip = plate.AddComponent<CellClip>()).Add(cell.Renderer);
            }

            return cells;
        }

        private static Image Overlay(RectTransform parent, Sprite sprite, float x, float y, Vector2 size,
            Material material, Color color)
        {
            var go = new GameObject(sprite.name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = size;
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.material = material;
            image.raycastTarget = false;
            return image;
        }

        private void Place(GameObject go, float x, Vector2 size)
        {
            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.anchoredPosition = new Vector2(x, 0f);
            rect.sizeDelta = size;
        }
    }
}
