using System;
using System.Collections.Generic;
using UnityEngine;

namespace Presentiment
{
    // The teapot as a model for the other demos: in each look, and with the simple hull outline, which unlike the
    // others is only another draw of the mesh, so it works wherever the model does.
    public static class Teapots
    {
        public const int Looks = 3;
        private const string Folder = "Teapot/";
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int ColorMaskId = Shader.PropertyToID("_ColorMask");

        // For models loaded by address (TeapotModel), which nobody gets to configure. In heights of the picture
        // they are drawn to; see InPicture.
        public static float LoadedHull { get; set; }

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

        // A width in screen heights, for a model drawn to a picture of its own this many pixels high.
        public static float InPicture(float width, float pixels) => width * Screen.height / Mathf.Max(1f, pixels);

        private static T Load<T>(string name) where T : UnityEngine.Object
        {
            var asset = Resources.Load<T>(Folder + name);
            return asset != null ? asset : throw new InvalidOperationException("Run Presentiment > Rebuild Teapot Assets first.");
        }
    }
}
