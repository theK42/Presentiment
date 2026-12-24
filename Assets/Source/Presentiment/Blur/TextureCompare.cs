using System;
using System.IO;
using UnityEngine;

namespace Presentiment
{
    // For checking a cheap blur against an expensive one. Slow: it reads textures back.
    internal static class TextureCompare
    {
        // Red, green and blue of every pixel, 0 to 255 in steps that look about even, but not rounded:
        // jitter from frame to frame is smaller than that.
        public static float[] Read(RenderTexture source)
        {
            var texture = Load(source, TextureFormat.RGBAFloat);
            var pixels = texture.GetPixelData<Color>(0);
            var values = new float[3 * pixels.Length];
            for (var i = 0; i < pixels.Length; i++)
            {
                var pixel = pixels[i];
                values[3 * i] = Encode(pixel.r);
                values[3 * i + 1] = Encode(pixel.g);
                values[3 * i + 2] = Encode(pixel.b);
            }

            UnityEngine.Object.Destroy(texture);
            return values;
        }

        public static float[] ReadAlpha(RenderTexture source)
        {
            var texture = Load(source, TextureFormat.RGBA32);
            var pixels = texture.GetPixelData<Color32>(0);
            var values = new float[pixels.Length];
            for (var i = 0; i < pixels.Length; i++) values[i] = pixels[i].a / 255f;
            UnityEngine.Object.Destroy(texture);
            return values;
        }

        private static Texture2D Load(RenderTexture source, TextureFormat format)
        {
            var active = RenderTexture.active;
            RenderTexture.active = source;
            var texture = new Texture2D(source.width, source.height, format, false);
            texture.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0, false);
            RenderTexture.active = active;
            return texture;
        }

        // Close to sRGB, and much faster.
        private static float Encode(float linear) => 255f * Mathf.Sqrt(Mathf.Clamp01(linear));

        public static void Save(float[] values, int width, int height, string path)
        {
            var bytes = new Color32[values.Length / 3];
            byte Byte(float value) => (byte)Mathf.Clamp(Mathf.RoundToInt(value), 0, 255);
            for (var i = 0; i < bytes.Length; i++)
                bytes[i] = new Color32(Byte(values[3 * i]), Byte(values[3 * i + 1]), Byte(values[3 * i + 2]), 255);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.SetPixels32(bytes);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.Destroy(texture);
        }

        // Where two pictures differ, four times as bright.
        public static float[] Error(float[] a, float[] b)
        {
            var error = new float[a.Length];
            for (var i = 0; i < a.Length; i++) error[i] = 4f * Mathf.Abs(a[i] - b[i]);
            return error;
        }

        // Out of 255.
        public static (double Rms, int Worst) Difference(float[] a, float[] b)
        {
            double sum = 0;
            var worst = 0f;
            for (var i = 0; i < a.Length; i++)
            {
                var difference = Mathf.Abs(a[i] - b[i]);
                sum += difference * difference;
                worst = Mathf.Max(worst, difference);
            }

            return (Math.Round(Math.Sqrt(sum / a.Length), 3), Mathf.RoundToInt(worst));
        }
    }
}
