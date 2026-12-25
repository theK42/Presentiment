using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Presentiment
{
    public enum MaskMode
    {
        None,
        Hard,  // the rect, cut sharply
        Soft,  // the rect, fading over its top and bottom edges
        Shape, // a texture's alpha, stretched over the rect
    }

    // Masks models and UI to this RectTransform on a Screen Space - Camera canvas. Masking
    // happens in their shaders, so give each of them a material from Material(), one that
    // uses ViewportMask.hlsl (3D ones through ModelFeatures.hlsl). Assumes the rect is upright on screen.
    [RequireComponent(typeof(RectTransform))]
    public class ViewportMask : MonoBehaviour
    {
        private static readonly int RectId = Shader.PropertyToID("_MaskRect");
        private static readonly int SizeId = Shader.PropertyToID("_MaskSize");
        private static readonly int TexId = Shader.PropertyToID("_MaskTex");

        [SerializeField] private Texture2D _shape;

        public MaskMode Mode { get; set; } = MaskMode.Hard;
        public float Softness { get; set; } = 80f;
        public bool Dither { get; set; } // fade by noise, so stacked elements fade as one

        // Partly transparent mask edges need models to lay down depth first.
        public bool Fades => Mode is MaskMode.Soft or MaskMode.Shape;

        private readonly Dictionary<Material, Material> _materials = new();
        private readonly Vector3[] _corners = new Vector3[4];

        // This mask's copy of a material. Everything sharing the source shares the copy.
        public Material Material(Material source)
        {
            if (!_materials.TryGetValue(source, out var copy))
            {
                _materials[source] = copy = new Material(source);
                if (copy.shader.keywordSpace.FindKeyword("_MASKED").isValid) MakeMasked(copy);
                Apply();
            }

            return copy;
        }

        // An authored model material is opaque and unmasked; its masked copy blends over the UI,
        // so it has to be drawn after the canvas. Those meant to come before or after others still do.
        private static void MakeMasked(Material material)
        {
            material.EnableKeyword("_MASKED");
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (material.renderQueue < (int)RenderQueue.Transparent)
                material.renderQueue = (int)RenderQueue.Transparent + 2 + material.renderQueue - (int)RenderQueue.Geometry;
        }

        private void OnEnable() => Canvas.willRenderCanvases += Apply;
        private void OnDisable() => Canvas.willRenderCanvases -= Apply;

        private void OnDestroy()
        {
            foreach (var material in _materials.Values) Destroy(material);
        }

        private void Apply()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null || canvas.rootCanvas.worldCamera == null) return;

            var camera = canvas.rootCanvas.worldCamera;
            var rectTransform = (RectTransform)transform;
            rectTransform.GetWorldCorners(_corners);
            Vector2 min = camera.WorldToViewportPoint(_corners[0]);
            Vector2 max = camera.WorldToViewportPoint(_corners[2]);

            var rect = new Vector4(min.x, min.y, 1f / (max.x - min.x), 1f / (max.y - min.y));
            var size = Mode == MaskMode.None
                ? Vector4.zero
                : new Vector4(rectTransform.rect.width, rectTransform.rect.height,
                    Dither ? 1f : 0f, Mode == MaskMode.Soft ? Softness : 0f);
            var shape = Mode == MaskMode.Shape ? _shape : Texture2D.whiteTexture;

            foreach (var material in _materials.Values)
            {
                material.SetVector(RectId, rect);
                material.SetVector(SizeId, size);
                material.SetTexture(TexId, shape);
            }
        }
    }
}
