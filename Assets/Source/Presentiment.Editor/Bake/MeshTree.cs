using System;
using System.Collections.Generic;
using UnityEngine;

namespace Presentiment.EditorTools
{
    // A bounding volume hierarchy over a mesh's triangles, for asking what is where. Reading it is thread-safe.
    public class MeshTree
    {
        public struct Hit
        {
            public Vector3 Position, Normal; // the smooth normal
            public float Distance;           // along the direction asked about; can be negative
        }

        private struct Node
        {
            public Vector3 Min, Max;
            public int Left, First, Count; // a leaf has a count; else the children are Left and Left + 1
        }

        private readonly BakeMesh _mesh;
        private readonly int[] _order;
        private readonly List<Node> _building = new();
        private readonly Node[] _nodes;
        private readonly Vector3[] _a, _ab, _ac; // of each triangle in _order: a corner and two sides
        private readonly Vector3[] _centres;

        public MeshTree(BakeMesh mesh)
        {
            _mesh = mesh;
            _order = new int[mesh.TriangleCount];
            _centres = new Vector3[_order.Length];
            for (var t = 0; t < _order.Length; t++)
            {
                _order[t] = t;
                _centres[t] = (P(t, 0) + P(t, 1) + P(t, 2)) / 3f;
            }

            _building.Add(default);
            Split(0, 0, _order.Length);
            _nodes = _building.ToArray();
            _a = new Vector3[_order.Length];
            _ab = new Vector3[_order.Length];
            _ac = new Vector3[_order.Length];
            for (var i = 0; i < _order.Length; i++)
            {
                _a[i] = P(_order[i], 0);
                _ab[i] = P(_order[i], 1) - _a[i];
                _ac[i] = P(_order[i], 2) - _a[i];
            }
        }

        private Vector3 P(int t, int k) => _mesh.Positions[_mesh.Triangles[3 * t + k]];
        private int Shell(int t) => _mesh.Shells[_mesh.Triangles[3 * t]];

        private void Split(int node, int first, int count)
        {
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            for (var i = first; i < first + count; i++)
                for (var k = 0; k < 3; k++)
                {
                    min = Vector3.Min(min, P(_order[i], k));
                    max = Vector3.Max(max, P(_order[i], k));
                }

            var made = new Node { Min = min, Max = max, First = first, Count = count };
            if (count > 4)
            {
                var size = max - min;
                var axis = size.x > size.y && size.x > size.z ? 0 : size.y > size.z ? 1 : 2;
                Array.Sort(_order, first, count, Comparer<int>.Create((a, b) => _centres[a][axis].CompareTo(_centres[b][axis])));
                made.Count = 0;
                made.Left = _building.Count;
                _building.Add(default);
                _building.Add(default);
                Split(made.Left, first, count / 2);
                Split(made.Left + 1, first + count / 2, count - count / 2);
            }

            _building[node] = made;
        }

        // The nearest surface of one shell along a line, looking both ways, that faces roughly along it.
        public bool Along(Vector3 from, Vector3 direction, float reach, int shell, out Hit hit)
        {
            hit = default;
            var found = -1;
            float best = reach, fu = 0f, fv = 0f, ft = 0f;
            var inverse = new Vector3(1f / direction.x, 1f / direction.y, 1f / direction.z);
            Span<int> stack = stackalloc int[64];
            var top = 0;
            stack[top++] = 0;
            while (top > 0)
            {
                ref readonly var node = ref _nodes[stack[--top]];
                if (!Crosses(node, from, inverse, -best, best)) continue;
                if (node.Count == 0)
                {
                    stack[top++] = node.Left;
                    stack[top++] = node.Left + 1;
                    continue;
                }

                for (var i = node.First; i < node.First + node.Count; i++)
                {
                    var t = _order[i];
                    if (Shell(t) != shell || !Meets(i, from, direction, out var at, out var u, out var v) || Mathf.Abs(at) >= best) continue;
                    if (Vector3.Dot(Vector3.Cross(_ab[i], _ac[i]), direction) <= 0f) continue;
                    best = Mathf.Abs(at);
                    (found, ft, fu, fv) = (t, at, u, v);
                }
            }

            if (found < 0) return false;
            hit = At(found, fu, fv);
            hit.Distance = ft;
            return true;
        }

        public bool Blocked(Vector3 from, Vector3 direction, float reach)
        {
            var inverse = new Vector3(1f / direction.x, 1f / direction.y, 1f / direction.z);
            Span<int> stack = stackalloc int[64];
            var top = 0;
            stack[top++] = 0;
            while (top > 0)
            {
                ref readonly var node = ref _nodes[stack[--top]];
                if (!Crosses(node, from, inverse, 0f, reach)) continue;
                if (node.Count == 0)
                {
                    stack[top++] = node.Left;
                    stack[top++] = node.Left + 1;
                    continue;
                }

                for (var i = node.First; i < node.First + node.Count; i++)
                    if (Meets(i, from, direction, out var at, out _, out _) && at > 0f && at < reach) return true;
            }

            return false;
        }

        // The nearest point of one shell, in any direction.
        public Hit Closest(Vector3 from, int shell)
        {
            var best = float.PositiveInfinity;
            Hit hit = default;
            Span<int> stack = stackalloc int[64];
            var top = 0;
            stack[top++] = 0;
            while (top > 0)
            {
                ref readonly var node = ref _nodes[stack[--top]];
                var inside = Vector3.Max(node.Min, Vector3.Min(node.Max, from));
                if ((inside - from).sqrMagnitude >= best) continue;
                if (node.Count == 0)
                {
                    stack[top++] = node.Left;
                    stack[top++] = node.Left + 1;
                    continue;
                }

                for (var i = node.First; i < node.First + node.Count; i++)
                {
                    var t = _order[i];
                    if (Shell(t) != shell) continue;
                    var (u, v) = Nearest(P(t, 0), P(t, 1), P(t, 2), from);
                    var made = At(t, u, v);
                    var distance = (made.Position - from).sqrMagnitude;
                    if (distance >= best) continue;
                    best = distance;
                    hit = made;
                }
            }

            hit.Distance = Mathf.Sqrt(best);
            return hit;
        }

        private Hit At(int t, float u, float v)
        {
            var w = 1f - u - v;
            int a = _mesh.Triangles[3 * t], b = _mesh.Triangles[3 * t + 1], c = _mesh.Triangles[3 * t + 2];
            return new Hit
            {
                Position = _mesh.Positions[a] * w + _mesh.Positions[b] * u + _mesh.Positions[c] * v,
                Normal = BakeMesh.Safe(_mesh.Normals[a] * w + _mesh.Normals[b] * u + _mesh.Normals[c] * v, Vector3.up),
            };
        }

        // Written out by number, as this is nearly all a bake does. A comparison with NaN is false, which leaves
        // the range alone.
        private static bool Crosses(in Node node, in Vector3 from, in Vector3 inverse, float near, float far)
        {
            float a = (node.Min.x - 1e-5f - from.x) * inverse.x, b = (node.Max.x + 1e-5f - from.x) * inverse.x;
            if (inverse.x >= 0f)
            {
                if (a > near) near = a;
                if (b < far) far = b;
            }
            else
            {
                if (b > near) near = b;
                if (a < far) far = a;
            }

            a = (node.Min.y - 1e-5f - from.y) * inverse.y;
            b = (node.Max.y + 1e-5f - from.y) * inverse.y;
            if (inverse.y >= 0f)
            {
                if (a > near) near = a;
                if (b < far) far = b;
            }
            else
            {
                if (b > near) near = b;
                if (a < far) far = a;
            }

            a = (node.Min.z - 1e-5f - from.z) * inverse.z;
            b = (node.Max.z + 1e-5f - from.z) * inverse.z;
            if (inverse.z >= 0f)
            {
                if (a > near) near = a;
                if (b < far) far = b;
            }
            else
            {
                if (b > near) near = b;
                if (a < far) far = a;
            }

            return near <= far;
        }

        private bool Meets(int i, in Vector3 from, in Vector3 d, out float at, out float u, out float v)
        {
            at = u = v = 0f;
            ref readonly var a = ref _a[i];
            ref readonly var ab = ref _ab[i];
            ref readonly var ac = ref _ac[i];
            float px = d.y * ac.z - d.z * ac.y, py = d.z * ac.x - d.x * ac.z, pz = d.x * ac.y - d.y * ac.x;
            var det = ab.x * px + ab.y * py + ab.z * pz;
            if (det < 1e-14f && det > -1e-14f) return false;
            float sx = from.x - a.x, sy = from.y - a.y, sz = from.z - a.z;
            u = (sx * px + sy * py + sz * pz) / det;
            if (u < -1e-4f || u > 1.0001f) return false;
            float qx = sy * ab.z - sz * ab.y, qy = sz * ab.x - sx * ab.z, qz = sx * ab.y - sy * ab.x;
            v = (d.x * qx + d.y * qy + d.z * qz) / det;
            if (v < -1e-4f || u + v > 1.0001f) return false;
            at = (ac.x * qx + ac.y * qy + ac.z * qz) / det;
            return true;
        }

        // Barycentric position of the point of a triangle nearest to p (Ericson, Real-Time Collision Detection).
        private static (float, float) Nearest(Vector3 a, Vector3 b, Vector3 c, Vector3 p)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a, bp = p - b, cp = p - c;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return (0f, 0f);
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return (1f, 0f);
            var vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return (d1 / (d1 - d3), 0f);
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return (0f, 1f);
            var vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return (0f, d2 / (d2 - d6));
            var va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            {
                var w = (d4 - d3) / (d4 - d3 + (d5 - d6));
                return (1f - w, w);
            }

            var sum = va + vb + vc;
            return sum > 1e-20f ? (vb / sum, vc / sum) : (0f, 0f);
        }
    }
}
