using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Presentiment.EditorTools
{
    // What the detailed model looks like from each texel of the simple one's texture.
    public class SurfaceBake
    {
        public struct Sample
        {
            public int Pixel;                  // of the supersampled texture
            public int Shell;
            public Vector3 Position, Normal;   // on the detailed model, object space
            public Vector3 LowNormal;          // interpolated on the simple one, as the shader does
            public Vector4 LowTangent;
            public float Occlusion;            // 1 is open
        }

        private const int OcclusionRays = 256; // over the whole sphere

        public readonly int Size, Scale; // of the finished texture, and samples along each side of a texel
        public readonly Sample[] Samples;
        public int Missed { get; private set; }

        private SurfaceBake(int size, int scale, Sample[] samples)
        {
            Size = size;
            Scale = scale;
            Samples = samples;
        }

        // `low` needs normals, tangents, unwrapped UVs, and its shell in the colours' red (as written by TeapotAssets).
        public static SurfaceBake Run(Mesh low, MeshTree high, int size, int scale, float reach, bool ground)
        {
            var bake = new SurfaceBake(size, scale, Cover(low, size * scale));
            var missed = 0;
            Parallel.For(0, bake.Samples.Length, i =>
            {
                ref var s = ref bake.Samples[i];
                var direction = s.LowNormal.normalized;
                if (!high.Along(s.Position, direction, reach, s.Shell, out var hit))
                {
                    hit = high.Closest(s.Position, s.Shell);
                    System.Threading.Interlocked.Increment(ref missed);
                }

                s.Position = hit.Position;
                s.Normal = hit.Normal;
            });
            bake.Missed = missed;
            bake.Occlude(high, ground);
            return bake;
        }

        private static Sample[] Cover(Mesh low, int pixels)
        {
            var positions = low.vertices;
            var normals = low.normals;
            var tangents = low.tangents;
            var uvs = low.uv;
            var colors = low.colors32;
            var triangles = low.triangles;
            var taken = new bool[pixels * pixels];
            var samples = new List<Sample>();
            for (var t = 0; t < triangles.Length; t += 3)
            {
                int ia = triangles[t], ib = triangles[t + 1], ic = triangles[t + 2];
                Vector2 a = uvs[ia] * pixels, b = uvs[ib] * pixels, c = uvs[ic] * pixels;
                var det = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                if (Mathf.Abs(det) < 1e-9f) continue;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x, c.x))), x1 = Mathf.Min(pixels - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x, c.x)));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y, c.y))), y1 = Mathf.Min(pixels - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y, c.y)));
                for (var y = y0; y <= y1; y++)
                    for (var x = x0; x <= x1; x++)
                    {
                        var p = new Vector2(x + 0.5f, y + 0.5f) - a;
                        var v = (p.x * (c.y - a.y) - (c.x - a.x) * p.y) / det;
                        var w = ((b.x - a.x) * p.y - p.x * (b.y - a.y)) / det;
                        var u = 1f - v - w;
                        if (u < -1e-4f || v < -1e-4f || w < -1e-4f || taken[y * pixels + x]) continue;
                        taken[y * pixels + x] = true;
                        samples.Add(new Sample
                        {
                            Pixel = y * pixels + x,
                            Shell = colors[ia].r,
                            Position = positions[ia] * u + positions[ib] * v + positions[ic] * w,
                            LowNormal = normals[ia] * u + normals[ib] * v + normals[ic] * w,
                            LowTangent = tangents[ia] * u + tangents[ib] * v + tangents[ic] * w,
                        });
                    }
            }

            return samples.ToArray();
        }

        // The same evenly spread directions everywhere: no noise, and each is too faint to see alone.
        // One sample per texel is enough, as Resolve averages only those that have one.
        private void Occlude(MeshTree high, bool ground)
        {
            var directions = Sphere(OcclusionRays);
            var wide = Size * Scale;
            Parallel.For(0, Samples.Length, i =>
            {
                ref var s = ref Samples[i];
                s.Occlusion = -1f;
                if (s.Pixel % wide % Scale != 0 || s.Pixel / wide % Scale != 0) return;
                s.Occlusion = Open(high, s.Position + s.Normal * 0.01f, s.Normal, directions, ground);
            });

            // Give the others in the texel the same.
            var byTexel = new Dictionary<int, float>();
            foreach (var s in Samples)
                if (s.Occlusion >= 0f) byTexel[Texel(s.Pixel)] = s.Occlusion;
            var rest = new List<int>();
            for (var i = 0; i < Samples.Length; i++)
                if (Samples[i].Occlusion < 0f)
                {
                    if (byTexel.TryGetValue(Texel(Samples[i].Pixel), out var o)) Samples[i].Occlusion = o;
                    else rest.Add(i);
                }

            Parallel.ForEach(rest, i =>
                Samples[i].Occlusion = Open(high, Samples[i].Position + Samples[i].Normal * 0.01f, Samples[i].Normal, directions, ground));
        }

        private int Texel(int pixel) => pixel / (Size * Scale) / Scale * Size + pixel % (Size * Scale) / Scale;

        private static Vector3[] Sphere(int count)
        {
            var directions = new Vector3[count];
            for (var i = 0; i < count; i++)
            {
                var y = 1f - (2f * i + 1f) / count;
                var r = Mathf.Sqrt(1f - y * y);
                var angle = i * 2.39996323f;
                directions[i] = new Vector3(Mathf.Cos(angle) * r, y, Mathf.Sin(angle) * r);
            }

            return directions;
        }

        private static float Open(MeshTree tree, Vector3 from, Vector3 normal, Vector3[] directions, bool ground)
        {
            float open = 0f, all = 0f;
            foreach (var d in directions)
            {
                var weight = Vector3.Dot(d, normal);
                if (weight <= 0f) continue;
                all += weight;
                if (!tree.Blocked(from, d, 100f))
                    open += !ground || d.y >= 0f ? weight : weight * Floor(from - d * (from.y / d.y));
            }

            return all > 0f ? open / all : 1f;
        }

        // How bright the ground is at a place, next to the sky: dark only under the model, which stands on it.
        private static float Floor(Vector3 at) => 0.8f * Mathf.SmoothStep(0f, 1f, (new Vector2(at.x, at.z).magnitude - 1.3f) / 2f);

        // How open the ground around the model is, over a square `extent` to each side of the origin.
        public static float[] Ground(MeshTree high, int size, float extent)
        {
            var directions = Sphere(OcclusionRays * 2);
            var open = new float[size * size];
            Parallel.For(0, open.Length, i =>
            {
                var at = new Vector3((i % size + 0.5f) / size * 2f - 1f, 0f, (i / size + 0.5f) / size * 2f - 1f) * extent;
                open[i] = Open(high, at + Vector3.up * 0.002f, Vector3.up, directions, false);
            });
            return open;
        }

        public static float[] AtVertices(BakeMesh mesh, MeshTree high)
        {
            var directions = Sphere(OcclusionRays);
            var open = new float[mesh.Positions.Length];
            Parallel.For(0, open.Length, i =>
                open[i] = Open(high, mesh.Positions[i] + mesh.Normals[i] * 0.02f, mesh.Normals[i], directions, true));
            return open;
        }

        // An object-space normal as the shader will read it: against the simple model's own frame.
        public static Vector3 ToTangent(in Sample s, Vector3 normal)
        {
            Vector3 n = s.LowNormal, t = s.LowTangent;
            var b = Vector3.Cross(n, t) * Mathf.Sign(s.LowTangent.w);
            // Solves normal = x t + y b + z n, as interpolated frames are neither square nor of length 1.
            var det = Vector3.Dot(t, Vector3.Cross(b, n));
            if (Mathf.Abs(det) < 1e-6f) return Vector3.forward;
            var made = new Vector3(Vector3.Dot(normal, Vector3.Cross(b, n)), Vector3.Dot(normal, Vector3.Cross(n, t)),
                Vector3.Dot(normal, Vector3.Cross(t, b))) / det;
            made.z = Mathf.Max(made.z, 0.05f * made.magnitude); // the textures can't hold one that faces away
            return made.normalized;
        }

        // Averages the samples of each texel and spreads the edges outwards, so filtering doesn't pick up nothing.
        public Vector4[] Resolve(Func<int, Vector4> value)
        {
            var result = new Vector4[Size * Size];
            var counts = new int[Size * Size];
            for (var i = 0; i < Samples.Length; i++)
            {
                result[Texel(Samples[i].Pixel)] += value(i);
                counts[Texel(Samples[i].Pixel)]++;
            }

            var empty = new List<int>();
            for (var i = 0; i < result.Length; i++)
                if (counts[i] > 0) result[i] /= counts[i];
                else empty.Add(i);

            for (var step = 0; step < 16 && empty.Count > 0; step++)
            {
                var filled = new List<(int, Vector4)>();
                var still = new List<int>();
                foreach (var i in empty)
                {
                    var sum = Vector4.zero;
                    var n = 0;
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            int x = i % Size + dx, y = i / Size + dy;
                            if (x < 0 || y < 0 || x >= Size || y >= Size || counts[y * Size + x] == 0) continue;
                            sum += result[y * Size + x];
                            n++;
                        }

                    if (n > 0) filled.Add((i, sum / n));
                    else still.Add(i);
                }

                foreach (var (i, v) in filled)
                {
                    result[i] = v;
                    counts[i] = 1;
                }

                empty = still;
            }

            return result;
        }

        public static Vector4 Pack(Vector4 normal)
        {
            var n = BakeMesh.Safe(normal, Vector3.forward);
            return new Vector4(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
        }
    }
}
