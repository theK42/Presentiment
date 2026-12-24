using System.Collections.Generic;
using UnityEngine;

namespace Presentiment
{
    // Keeps 3D models inside this RectTransform on a Screen Space - Camera canvas, whatever
    // their size or how they move. It costs no extra materials, variants or draw setup: each
    // renderer carries its cell's slot (its shader user value), and the cells' screen rects
    // go to the shaders in one array. Works on any material that uses CellClip.hlsl.
    // Assumes the rect is upright on screen.
    [RequireComponent(typeof(RectTransform))]
    public class CellClip : MonoBehaviour
    {
        private const int Slots = 128; // matches CellClip.hlsl
        private static readonly int RectsId = Shader.PropertyToID("_CellRects");
        private static readonly int ShapeId = Shader.PropertyToID("_CellShape");
        private static readonly Vector4[] Rects = new Vector4[Slots];
        private static readonly CellClip[] Owners = new CellClip[Slots];
        private static int _count;

        // The alpha of every cell's shape, over its rect. Null for plain rectangles.
        public static Texture2D Shape { get; set; }

        private readonly List<Renderer> _renderers = new();
        private readonly Vector3[] _corners = new Vector3[4];
        private int _slot = -1;

        // Every renderer of a model, if it has several.
        public void Add(Renderer model)
        {
            _renderers.Add(model);
            Tag(model, _slot + 1);
        }

        private void OnEnable()
        {
            _slot = System.Array.IndexOf(Owners, null);
            if (_slot < 0)
            {
                Debug.LogWarning($"More than {Slots} clipped cells at once; this one is not clipped.", this);
                return;
            }

            Owners[_slot] = this;
            if (_count++ == 0) Canvas.willRenderCanvases += UpdateRects;
            foreach (var model in _renderers) Tag(model, _slot + 1);
        }

        private void OnDisable()
        {
            if (_slot < 0) return;
            foreach (var model in _renderers) Tag(model, 0);
            Owners[_slot] = null;
            _slot = -1;
            if (--_count == 0) Canvas.willRenderCanvases -= UpdateRects;
        }

        private static void Tag(Renderer model, int value)
        {
            if (model is MeshRenderer mesh) mesh.SetShaderUserValue((uint)value);
            else if (model is SkinnedMeshRenderer skinned) skinned.SetShaderUserValue((uint)value);
        }

        private static void UpdateRects()
        {
            foreach (var cell in Owners)
                if (cell != null) cell.UpdateRect();
            Shader.SetGlobalVectorArray(RectsId, Rects);
            Shader.SetGlobalTexture(ShapeId, Shape != null ? Shape : Texture2D.whiteTexture);
        }

        private void UpdateRect()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null || canvas.rootCanvas.worldCamera == null) return;

            var camera = canvas.rootCanvas.worldCamera;
            ((RectTransform)transform).GetWorldCorners(_corners);
            Vector2 min = camera.WorldToViewportPoint(_corners[0]);
            Vector2 max = camera.WorldToViewportPoint(_corners[2]);
            Rects[_slot] = new Vector4(min.x, min.y, max.x, max.y);
        }
    }
}
