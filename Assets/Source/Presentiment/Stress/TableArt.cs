using UnityEngine;

namespace Presentiment
{
    // The little bits of art the table's cells need, drawn at run time so there is nothing to
    // import: a round cell, its frame, a badge.
    public static class TableArt
    {
        private const int Size = 128;

        private static Sprite _circle, _ring, _border, _badge;

        public static Sprite Circle => _circle != null ? _circle : _circle = Make(Size, (x, y) =>
            new Color(1f, 1f, 1f, Disc(x, y, 1f)));

        // A ring just inside the cell's edge, as thick as 7% of its radius.
        public static Sprite Ring => _ring != null ? _ring : _ring = Make(Size, (x, y) =>
            new Color(1f, 1f, 1f, Disc(x, y, 1f) * (1f - Disc(x, y, 0.93f))));

        // A straight border, for a nine-slice, so it keeps its width at any size.
        public static Sprite Border
        {
            get
            {
                if (_border != null) return _border;
                const int n = 32, edge = 3;
                _border = Make(n, (x, y) => new Color(1f, 1f, 1f,
                    x < edge || y < edge || x >= n - edge || y >= n - edge ? 1f : 0f), edge);
                return _border;
            }
        }

        // A red disc with a white rim.
        public static Sprite Badge => _badge != null ? _badge : _badge = Make(Size, (x, y) =>
        {
            var inner = Disc(x, y, 0.78f);
            var color = Color.Lerp(Color.white, new Color(0.85f, 0.15f, 0.2f), inner);
            color.a = Disc(x, y, 1f);
            return color;
        });

        // How much of the pixel at (x, y), in -1..1 across the sprite, is inside a disc of this radius.
        private static float Disc(float x, float y, float radius) =>
            Mathf.Clamp01((radius - Mathf.Sqrt(x * x + y * y)) * (Size * 0.5f) / 1.5f + 0.5f);

        private static Sprite Make(int size, System.Func<float, float, Color> pixel, float border = 0f)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                // Rect pixels are given by index, disc pixels by position in -1..1.
                var c = border > 0f ? pixel(x, y) : pixel((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                pixels[y * size + x] = c;
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }
    }
}
