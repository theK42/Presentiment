using System;
using System.Collections.Generic;
using UnityEngine;

namespace Presentiment.EditorTools
{
    // Edge collapse with quadric error metrics (Garland and Heckbert): each vertex remembers the planes
    // it has stood for, and the edge whose removal strays least from them goes first.
    public static class Decimator
    {
        private struct Quadric
        {
            private double _xx, _xy, _xz, _xw, _yy, _yz, _yw, _zz, _zw, _ww;

            public static Quadric Plane(Vector3 n, Vector3 point, double weight)
            {
                double x = n.x, y = n.y, z = n.z, w = -(x * point.x + y * point.y + z * point.z);
                return new Quadric
                {
                    _xx = weight * x * x, _xy = weight * x * y, _xz = weight * x * z, _xw = weight * x * w,
                    _yy = weight * y * y, _yz = weight * y * z, _yw = weight * y * w,
                    _zz = weight * z * z, _zw = weight * z * w, _ww = weight * w * w,
                };
            }

            public void Add(in Quadric o)
            {
                _xx += o._xx; _xy += o._xy; _xz += o._xz; _xw += o._xw;
                _yy += o._yy; _yz += o._yz; _yw += o._yw;
                _zz += o._zz; _zw += o._zw; _ww += o._ww;
            }

            public double Error(Vector3 p)
            {
                double x = p.x, y = p.y, z = p.z;
                return x * x * _xx + y * y * _yy + z * z * _zz + _ww
                       + 2 * (x * y * _xy + x * z * _xz + y * z * _yz + x * _xw + y * _yw + z * _zw);
            }

            // The point of least error, unless it's as good as undefined (flat or straight surroundings).
            public bool Best(out Vector3 p)
            {
                double a = _yy * _zz - _yz * _yz, b = _xz * _yz - _xy * _zz, c = _xy * _yz - _xz * _yy;
                var det = _xx * a + _xy * b + _xz * c;
                var scale = _xx + _yy + _zz;
                p = default;
                if (Math.Abs(det) < 1e-9 * scale * scale * scale) return false;
                double d = _xx * _zz - _xz * _xz, e = _xy * _xz - _xx * _yz, f = _xx * _yy - _xy * _xy;
                p = new Vector3((float)(-(a * _xw + b * _yw + c * _zw) / det),
                    (float)(-(b * _xw + d * _yw + e * _zw) / det),
                    (float)(-(c * _xw + e * _yw + f * _zw) / det));
                return true;
            }
        }

        private struct Collapse
        {
            public double Cost;
            public int A, B, StampA, StampB;
            public Vector3 To;
        }

        private class Heap
        {
            private readonly List<Collapse> _items = new();
            public int Count => _items.Count;
            public void Clear() => _items.Clear();

            public void Push(Collapse item)
            {
                _items.Add(item);
                var i = _items.Count - 1;
                while (i > 0 && _items[(i - 1) / 2].Cost > item.Cost)
                {
                    _items[i] = _items[(i - 1) / 2];
                    i = (i - 1) / 2;
                }

                _items[i] = item;
            }

            public Collapse Pop()
            {
                var top = _items[0];
                var last = _items[^1];
                _items.RemoveAt(_items.Count - 1);
                if (_items.Count == 0) return top;
                var i = 0;
                while (true)
                {
                    var child = 2 * i + 1;
                    if (child >= _items.Count) break;
                    if (child + 1 < _items.Count && _items[child + 1].Cost < _items[child].Cost) child++;
                    if (_items[child].Cost >= last.Cost) break;
                    _items[i] = _items[child];
                    i = child;
                }

                _items[i] = last;
                return top;
            }
        }

        public static BakeMesh Run(BakeMesh source, int targetTriangles)
        {
            var positions = (Vector3[])source.Positions.Clone();
            var triangles = (int[])source.Triangles.Clone();
            var count = triangles.Length / 3;
            var alive = new bool[count];
            var around = new List<int>[positions.Length]; // the triangles at each vertex
            var quadrics = new Quadric[positions.Length];
            var stamps = new int[positions.Length];
            for (var i = 0; i < around.Length; i++) around[i] = new List<int>(8);

            var edges = new Dictionary<long, int>(LongKeys.Same); // and how many triangles have it
            for (var t = 0; t < count; t++)
            {
                alive[t] = true;
                var normal = Face(t, -1, default, out var area);
                var quadric = Quadric.Plane(normal, positions[triangles[3 * t]], area);
                for (var k = 0; k < 3; k++)
                {
                    around[triangles[3 * t + k]].Add(t);
                    quadrics[triangles[3 * t + k]].Add(quadric);
                    var edge = BakeMesh.Edge(triangles[3 * t + k], triangles[3 * t + (k + 1) % 3]);
                    edges[edge] = edges.TryGetValue(edge, out var n) ? n + 1 : 1;
                }
            }

            // An open edge is held in place by planes standing on it.
            for (var t = 0; t < count; t++)
                for (var k = 0; k < 3; k++)
                {
                    int a = triangles[3 * t + k], b = triangles[3 * t + (k + 1) % 3];
                    if (edges[BakeMesh.Edge(a, b)] != 1) continue;
                    var along = positions[b] - positions[a];
                    var wall = Quadric.Plane(BakeMesh.Safe(Vector3.Cross(along, Face(t, -1, default, out _)), Vector3.up),
                        positions[a], 4.0 * along.sqrMagnitude);
                    quadrics[a].Add(wall);
                    quadrics[b].Add(wall);
                }

            var changed = new List<int>();
            var marks = new int[positions.Length]; // what has been seen, by the number of the search
            var search = 0;
            var leastShape = 0.05;
            var heap = new Heap();
            foreach (var edge in edges.Keys) Consider((int)(edge >> 32), (int)(edge & 0xffffffff));

            var left = count;

            var leftBefore = left;
            while (left > targetTriangles)
            {
                if (heap.Count == 0 || left < 0.85 * leftBefore)
                {
                    // What was refused may be allowed now that its surroundings have changed, so offer everything
                    // again now and then. Otherwise the cheap edges run out and the model is eaten by dear ones.
                    // If nothing at all is allowed, accept thinner triangles, down to a point.
                    if (left == leftBefore && (leastShape *= 0.5) < 0.005) break;
                    leftBefore = left;
                    heap.Clear();
                    for (var t = 0; t < count; t++)
                        for (var k = 0; k < 3 && alive[t]; k++)
                            if (triangles[3 * t + k] < triangles[3 * t + (k + 1) % 3] || !Shared(t, k))
                                Consider(triangles[3 * t + k], triangles[3 * t + (k + 1) % 3]);
                    if (heap.Count == 0) break;
                }

                var next = heap.Pop();
                int a = next.A, b = next.B;
                if (stamps[a] != next.StampA || stamps[b] != next.StampB) continue;
                if (!Allowed(a, b, next.To)) continue;

                positions[a] = next.To;
                quadrics[a].Add(quadrics[b]);
                foreach (var t in around[b])
                {
                    if (around[a].Contains(t))
                    {
                        alive[t] = false;
                        left--;
                        for (var k = 0; k < 3; k++)
                            if (triangles[3 * t + k] != b) around[triangles[3 * t + k]].Remove(t);
                        continue;
                    }

                    for (var k = 0; k < 3; k++)
                        if (triangles[3 * t + k] == b) triangles[3 * t + k] = a;
                    around[a].Add(t);
                }

                around[b].Clear();
                stamps[a]++;
                stamps[b]++;
                Ring(a, changed);
                foreach (var n in changed) Consider(a, n);
            }

            return Compact();

            // Whether another triangle has this edge too, and so offers it from its own side.
            bool Shared(int t, int k)
            {
                foreach (var other in around[triangles[3 * t + k]])
                    if (other != t && around[triangles[3 * t + (k + 1) % 3]].Contains(other)) return true;
                return false;
            }

            Vector3 Face(int t, int moved, Vector3 to, out double area)
            {
                Vector3 P(int k) => triangles[3 * t + k] == moved ? to : positions[triangles[3 * t + k]];
                var cross = Vector3.Cross(P(1) - P(0), P(2) - P(0));
                area = 0.5 * cross.magnitude;
                return BakeMesh.Safe(cross, Vector3.zero);
            }

            void Ring(int v, List<int> into)
            {
                into.Clear();
                marks[v] = ++search;
                foreach (var t in around[v])
                    for (var k = 0; k < 3; k++)
                    {
                        var n = triangles[3 * t + k];
                        if (marks[n] == search) continue;
                        marks[n] = search;
                        into.Add(n);
                    }
            }

            void Consider(int a, int b)
            {
                var sum = quadrics[a];
                sum.Add(quadrics[b]);
                Vector3 pa = positions[a], pb = positions[b], middle = (pa + pb) * 0.5f;
                var length = (pa - pb).sqrMagnitude;
                if (!Linked(a, b)) return;
                var found = false;
                Vector3 to = default;
                if (sum.Best(out var best) && (best - middle).sqrMagnitude <= length) Try(best);
                if (!found)
                {
                    Try(middle);
                    Try(pa);
                    Try(pb);
                }

                if (!found) return;

                void Try(Vector3 at)
                {
                    if (found && sum.Error(at) >= sum.Error(to)) return;
                    if (!Holds(a, b, at) || !Holds(b, a, at)) return;
                    found = true;
                    to = at;
                }

                // The small term keeps triangles even where the surface is flat and any choice is free.
                heap.Push(new Collapse
                {
                    Cost = Math.Max(0.0, sum.Error(to)) + 1e-7 * length, A = a, B = b, To = to,
                    StampA = stamps[a], StampB = stamps[b],
                });
            }

            bool Allowed(int a, int b, Vector3 to) => Linked(a, b) && Holds(a, b, to) && Holds(b, a, to);

            bool Linked(int a, int b)
            {
                var shared = 0;
                foreach (var t in around[a])
                    if (around[b].Contains(t)) shared++;
                if (shared == 0) return false;
                // More neighbours in common than triangles would pinch the surface together.
                var ofA = ++search;
                foreach (var t in around[a])
                    for (var k = 0; k < 3; k++) marks[triangles[3 * t + k]] = ofA;
                marks[a] = marks[b] = 0;
                var common = 0;
                foreach (var t in around[b])
                    for (var k = 0; k < 3; k++)
                    {
                        if (marks[triangles[3 * t + k]] != ofA) continue;
                        marks[triangles[3 * t + k]] = 0; // counted
                        common++;
                    }

                return common == shared;
            }

            // No triangle turns over or becomes a sliver, unless it was a worse one.
            bool Holds(int v, int other, Vector3 to)
            {
                foreach (var t in around[v])
                {
                    if (around[other].Contains(t)) continue;
                    var before = Face(t, -1, default, out var areaBefore);
                    var after = Face(t, v, to, out var area);
                    if (Vector3.Dot(before, after) < 0.3f) return false;
                    var shape = area / Longest(t, v, to);
                    if (shape < leastShape && shape < areaBefore / Longest(t, -1, default)) return false;
                }

                return true;
            }

            double Longest(int t, int moved, Vector3 to)
            {
                var longest = 1e-20f;
                for (var k = 0; k < 3; k++)
                {
                    int i = triangles[3 * t + k], j = triangles[3 * t + (k + 1) % 3];
                    longest = Mathf.Max(longest, ((i == moved ? to : positions[i]) - (j == moved ? to : positions[j])).sqrMagnitude);
                }

                return longest;
            }

            BakeMesh Compact()
            {
                var map = new Dictionary<int, int>();
                var made = new BakeMesh { ShellCount = source.ShellCount };
                var points = new List<Vector3>();
                var shells = new List<int>();
                var indices = new List<int>();
                for (var t = 0; t < count; t++)
                {
                    if (!alive[t]) continue;
                    for (var k = 0; k < 3; k++)
                    {
                        var v = triangles[3 * t + k];
                        if (!map.TryGetValue(v, out var to))
                        {
                            map[v] = to = points.Count;
                            points.Add(positions[v]);
                            shells.Add(source.Shells[v]);
                        }

                        indices.Add(to);
                    }
                }

                made.Positions = points.ToArray();
                made.Shells = shells.ToArray();
                made.Triangles = indices.ToArray();
                made.RecalculateNormals();
                return made;
            }
        }
    }
}
