using System;
using System.Collections.Generic;
using UnityEngine;

namespace Presentiment
{
    // The teapot as a model for the other demos: in each look, and with an outline: a hull, which is
    // only another draw of the mesh, or lines or a sketch (ModelLines).
    public static class Teapots
    {
        public const int Looks = 3; // the first of them; not Plain
        private const string Folder = "Teapot/";
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int ColorMaskId = Shader.PropertyToID("_ColorMask");

        // For models loaded by address (TeapotModel), which nobody gets to configure. In heights of the picture
        // they are drawn to; see InPicture.
        public static Outline LoadedOutline { get; set; }
        public static float LoadedWidth { get; set; }

        private static Mesh _mesh;
        private static readonly Dictionary<(float, bool), Material> Hulls = new();

        public static string Address(int look) => "teapot-" + ((Look)look).ToString().ToLowerInvariant();

        // The simple model in a ball of radius 1 around the origin.
        public static Mesh Mesh
        {
            get
            {
                if (_mesh != null) return _mesh;
                var source = Load<Mesh>("Low");
                _mesh = UnityEngine.Object.Instantiate(source);
                _mesh.name = "Teapot, radius 1";
                _mesh.hideFlags = HideFlags.DontSave;
                var center = source.bounds.center;
                var vertices = source.vertices;
                var furthest = 0f;
                foreach (var v in vertices) furthest = Mathf.Max(furthest, (v - center).sqrMagnitude);
                var scale = 1f / Mathf.Sqrt(furthest);
                for (var i = 0; i < vertices.Length; i++) vertices[i] = (vertices[i] - center) * scale;
                _mesh.vertices = vertices;
                _mesh.RecalculateBounds();
                return _mesh;
            }
        }

        public static Material Material(int look) => Load<Material>(((Look)look).ToString());

        // hull: its width in heights of the picture, or 0 for none. Both go on the same renderer.
        public static Material[] Materials(int look, float hull) =>
            hull > 0f ? new[] { Material(look), Hull(hull) } : new[] { Material(look) };

        // The outline alone. onlyDepth: to draw before both, where they are blended by a mask, as ModelMaskedDepth is
        // for the model.
        public static Material Hull(float width, bool onlyDepth = false)
        {
            if (Hulls.TryGetValue((width, onlyDepth), out var hull) && hull != null) return hull;
            var source = Load<Material>("Hull");
            hull = new Material(source) { name = onlyDepth ? "Hull depth" : "Hull", hideFlags = HideFlags.DontSave };
            hull.SetFloat(WidthId, width);
            if (onlyDepth)
            {
                hull.SetFloat(ColorMaskId, 0f);
                hull.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry - 1;
            }

            return Hulls[(width, onlyDepth)] = hull;
        }

        // Gives a renderer of the mesh above a look and an outline. mask: turns each material into a mask's copy of it.
        public static void Dress(MeshRenderer renderer, int look, Outline outline, float width, Func<Material, Material> mask = null,
            Action<Renderer> added = null)
        {
            mask ??= m => m;
            renderer.sharedMaterials = Array.ConvertAll(Materials(look, outline == Outline.Hull ? width : 0f), m => mask(m));
            Draw(renderer, outline, width, mask, added);
        }

        // Only the lines or the sketch, if it is one of those. added: gets their renderer if it is new.
        public static void Draw(MeshRenderer renderer, Outline outline, float width, Func<Material, Material> mask, Action<Renderer> added = null)
        {
            if (outline is not (Outline.Lines or Outline.Sketch) || width <= 0f) return;
            var isNew = !renderer.TryGetComponent(out ModelLines _);
            var lines = ModelLines.Add(renderer, Load<Material>("Lines"), mask(Lines(width, outline == Outline.Sketch)));
            if (isNew) added?.Invoke(lines.Rectangle);
        }

        private static readonly Dictionary<(float, bool), Material> Drawn = new();

        public static Material Lines(float width, bool byHand)
        {
            if (Drawn.TryGetValue((width, byHand), out var lines) && lines != null) return lines;
            lines = new Material(Load<Material>("ModelLines")) { hideFlags = HideFlags.DontSave };
            lines.SetFloat(WidthId, width);
            lines.SetFloat("_Hand", byHand ? 1f : 0f);
            lines.SetFloat("_Teeth", 1080f / Screen.height);
            return Drawn[(width, byHand)] = lines;
        }

        // A width in screen heights, for a model drawn to a picture of its own this many pixels high.
        public static float InPicture(float width, float pixels) => width * Screen.height / Mathf.Max(1f, pixels);

        private static T Load<T>(string name) where T : UnityEngine.Object
        {
            var asset = Resources.Load<T>(Folder + name);
            return asset != null ? asset : throw new InvalidOperationException("Run Presentiment > Rebuild Teapot Assets first.");
        }
    }
}
