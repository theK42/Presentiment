using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Presentiment.EditorTools
{
    public class PaintSettings
    {
        public float Width = 0.5f;      // of the largest strokes, in the model's units (the teapot is 6.4 across)
        public float Length = 2.6f;     // of a stroke, in widths
        public int Layers = 3;          // each with strokes 0.55 times as wide
        public float Detail = 14f;      // finer strokes go only where the coarser ones are this wrong, in degrees
        public float Softness = 0.3f;   // of the edges, in half widths
        public float Ragged = 0.45f;    // how uneven the edges are
        public float Flatness = 0.92f;  // 1: one normal per stroke
        public float Wander = 40f;      // how far strokes turn from going around the model, in degrees
        public float Bristles = 0.05f;  // grooves along a stroke, as a slope
        public int Seed = 1;
    }

    // Repaints a model's normals the way a person blocks in a form with a soft brush: large strokes of one
    // direction each, then smaller ones where those got the shape wrong. Works on the surface in object space, so
    // strokes run across the seams of the texture.
    public class NormalPainter
    {
        private struct Stroke
        {
            public Vector3 At, Normal, Along, Across;
            public int Shell;
            public float HalfWidth, Seed, Tone, Hue, Occlusion;
        }

        private class Layer
        {
            public float Cell;
            public readonly List<Stroke> Strokes = new();
            public readonly Dictionary<long, List<int>> Grid = new(LongKeys.Same);
        }

        public struct Painted
        {
            public Vector3 Normal;
            public float Tone, Hue, Height, Occlusion; // 0 to 1; the first two are random, one value a stroke
        }

        private readonly PaintSettings _settings;
        private readonly List<Layer> _layers = new();

        public int StrokeCount { get; private set; }

        public NormalPainter(SurfaceBake surface, PaintSettings settings)
        {
            _settings = settings;
            var random = new System.Random(settings.Seed);
            var samples = surface.Samples;
            // Texels stand for unequal areas, but the spacing below evens that out.
            var order = new int[samples.Length];
            for (var i = 0; i < order.Length; i++) order[i] = i;
            var width = settings.Width;
            for (var l = 0; l < settings.Layers; l++, width *= 0.55f)
            {
                var layer = new Layer { Cell = width * settings.Length };
                var spacing = width * 0.6f;
                var taken = new Dictionary<long, List<(Vector3, int)>>(LongKeys.Same);
                var refused = 0;
                // Until it's as good as full: many places in a row that are too close to others.
                for (var n = 0; n < order.Length && refused < 3000 + 2 * taken.Count; n++)
                {
                    // Shuffled as it goes.
                    var pick = random.Next(n, order.Length);
                    (order[n], order[pick]) = (order[pick], order[n]);
                    ref var s = ref samples[order[n]];
                    if (!Free(taken, s.Position, s.Shell, spacing))
                    {
                        refused++;
                        continue;
                    }

                    refused = 0;
                    if (l > 0 && Vector3.Angle(Evaluate(s).Normal, s.Normal) < settings.Detail) continue;
                    Add(layer, Make(s, width, random));
                }

                // Only now, so that a layer's strokes are chosen by what is under all of them.
                _layers.Add(layer);
                StrokeCount += layer.Strokes.Count;
            }
        }

        private static bool Free(Dictionary<long, List<(Vector3, int)>> taken, Vector3 at, int shell, float spacing)
        {
            var cell = Vector3Int.FloorToInt(at / spacing);
            for (var n = 0; n < 27; n++)
                if (taken.TryGetValue(BakeMesh.Cell(cell + new Vector3Int(n % 3 - 1, n / 3 % 3 - 1, n / 9 - 1)), out var near))
                    foreach (var (position, other) in near)
                        if (other == shell && (position - at).sqrMagnitude < spacing * spacing) return false;
            if (!taken.TryGetValue(BakeMesh.Cell(cell), out var list)) taken[BakeMesh.Cell(cell)] = list = new List<(Vector3, int)>();
            list.Add((at, shell));
            return true;
        }

        private Stroke Make(in SurfaceBake.Sample s, float width, System.Random random)
        {
            float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);
            // Around the model, turned by an angle that changes slowly over it, and a little by chance.
            var along = BakeMesh.Safe(Vector3.Cross(s.Normal, Vector3.up + 0.05f * Vector3.right), Vector3.right);
            var turn = (2f * Noise(s.Position.x * 0.6f + s.Position.y * 0.5f, s.Position.z * 0.6f - s.Position.y * 0.3f, 3f) - 1f) * _settings.Wander
                       + Next(-0.35f, 0.35f) * _settings.Wander;
            along = Quaternion.AngleAxis(turn, s.Normal) * along;
            return new Stroke
            {
                At = s.Position, Normal = s.Normal, Along = along, Across = Vector3.Cross(s.Normal, along), Shell = s.Shell,
                HalfWidth = 0.5f * width * Next(0.75f, 1.2f), Seed = Next(0f, 1000f), Tone = Next(0f, 1f), Hue = Next(0f, 1f),
                Occlusion = s.Occlusion,
            };
        }

        private void Add(Layer layer, Stroke stroke)
        {
            var reach = Vector3.one * (stroke.HalfWidth * _settings.Length);
            var low = Vector3Int.FloorToInt((stroke.At - reach) / layer.Cell);
            var high = Vector3Int.FloorToInt((stroke.At + reach) / layer.Cell);
            for (var x = low.x; x <= high.x; x++)
                for (var y = low.y; y <= high.y; y++)
                    for (var z = low.z; z <= high.z; z++)
                    {
                        var cell = BakeMesh.Cell(new Vector3Int(x, y, z));
                        if (!layer.Grid.TryGetValue(cell, out var list)) layer.Grid[cell] = list = new List<int>();
                        list.Add(layer.Strokes.Count);
                    }

            layer.Strokes.Add(stroke);
        }

        // What the strokes so far come to at one place.
        public Painted Evaluate(in SurfaceBake.Sample s)
        {
            var painted = new Painted { Normal = s.Normal, Tone = 0.5f, Hue = 0.5f, Height = 0.5f, Occlusion = s.Occlusion };
            foreach (var layer in _layers)
            {
                if (!layer.Grid.TryGetValue(BakeMesh.Cell(Vector3Int.FloorToInt(s.Position / layer.Cell)), out var near)) continue;
                foreach (var i in near)
                {
                    var stroke = layer.Strokes[i];
                    if (stroke.Shell != s.Shell) continue;
                    var offset = s.Position - stroke.At;
                    // In half widths. The brush wraps around the form, but not around a corner.
                    var v = Vector3.Dot(offset, stroke.Across) / stroke.HalfWidth;
                    var u = Vector3.Dot(offset, stroke.Along) / stroke.HalfWidth;
                    var past = Mathf.Max(Mathf.Abs(u) - (_settings.Length - 1f), 0f);
                    var inside = 1f - Mathf.Sqrt(past * past + v * v);
                    if (inside < -0.5f * _settings.Ragged) continue;
                    var streak = Noise(v * 5f, u * 0.7f, stroke.Seed);
                    inside += (0.65f * streak + 0.35f * Noise(u * 2.5f, v * 2.5f, stroke.Seed + 7f) - 0.5f) * _settings.Ragged;
                    var alpha = Mathf.SmoothStep(0f, 1f, inside / Mathf.Max(_settings.Softness, 0.02f))
                                * Mathf.Clamp01((Vector3.Dot(s.Normal, stroke.Normal) - 0.35f) * 5f)
                                * Mathf.Clamp01(3f - 1.5f * Mathf.Abs(Vector3.Dot(offset, stroke.Normal)) / stroke.HalfWidth);
                    if (alpha <= 0f) continue;
                    var normal = Vector3.Lerp(s.Normal, stroke.Normal, _settings.Flatness)
                                 + stroke.Across * ((Noise(v * 5f + 0.3f, u * 0.7f, stroke.Seed) - streak) * 3f * _settings.Bristles);
                    painted.Normal = BakeMesh.Safe(Vector3.Lerp(painted.Normal, normal, alpha), s.Normal);
                    painted.Tone = Mathf.Lerp(painted.Tone, stroke.Tone, alpha);
                    painted.Hue = Mathf.Lerp(painted.Hue, stroke.Hue, alpha);
                    painted.Height = Mathf.Lerp(painted.Height, streak, alpha);
                    painted.Occlusion = Mathf.Lerp(painted.Occlusion, stroke.Occlusion, alpha);
                }
            }

            return painted;
        }

        public Painted[] Paint(SurfaceBake surface)
        {
            var painted = new Painted[surface.Samples.Length];
            Parallel.For(0, painted.Length, i => painted[i] = Evaluate(surface.Samples[i]));
            return painted;
        }

        private static float Noise(float x, float y, float seed)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y), s = (int)(seed * 97f);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(ix, iy, s), Hash(ix + 1, iy, s), fx),
                Mathf.Lerp(Hash(ix, iy + 1, s), Hash(ix + 1, iy + 1, s), fx), fy);
        }

        private static float Hash(int x, int y, int s)
        {
            unchecked
            {
                var h = (uint)(x * 374761393 + y * 668265263 + s * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffff) / 16777215f;
            }
        }
    }
}
