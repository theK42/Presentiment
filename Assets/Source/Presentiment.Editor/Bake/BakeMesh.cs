using System.Collections.Generic;
using UnityEngine;

namespace Presentiment.EditorTools
{
    // A long's own hash is its halves xor'd, which for pairs of neighbours is the same few numbers over and over.
    internal sealed class LongKeys : IEqualityComparer<long>
    {
        public static readonly LongKeys Same = new();
        public bool Equals(long a, long b) => a == b;
        public int GetHashCode(long key) => (int)(((ulong)key * 0x9E3779B97F4A7C15UL) >> 33);
    }

    // A mesh as the bake works on it: every position once, and a number for each separate piece
    // ("shell"), so that a lid never picks up the detail of the body it sits in.
    public class BakeMesh
    {
        public Vector3[] Positions;
        public Vector3[] Normals;
        public int[] Triangles;
        public int[] Shells; // per vertex

        public int ShellCount;
        public int TriangleCount => Triangles.Length / 3;

        // Merges what is in the same place, turns every triangle to face outwards, and works out
        // shells and smooth normals.
        public static BakeMesh Weld(IReadOnlyList<Vector3> positions, IReadOnlyList<int> triangles, float tolerance = 1e-4f)
        {
            var index = new Dictionary<long, int>(LongKeys.Same);
            var kept = new List<Vector3>();
            var map = new int[positions.Count];
            for (var i = 0; i < map.Length; i++)
            {
                var key = Vector3Int.RoundToInt(positions[i] / tolerance);
                map[i] = -1;
                // Two points either side of a rounding boundary have different keys, so look around.
                for (var n = 0; n < 27 && map[i] < 0; n++)
                    if (index.TryGetValue(Cell(key + new Vector3Int(n % 3 - 1, n / 3 % 3 - 1, n / 9 - 1)), out var found)
                        && (kept[found] - positions[i]).sqrMagnitude <= tolerance * tolerance)
                        map[i] = found;
                if (map[i] >= 0) continue;
                map[i] = index[Cell(key)] = kept.Count;
                kept.Add(positions[i]);
            }

            var solid = new List<int>(triangles.Count);
            for (var t = 0; t < triangles.Count; t += 3)
            {
                int a = map[triangles[t]], b = map[triangles[t + 1]], c = map[triangles[t + 2]];
                if (a == b || b == c || c == a) continue;
                solid.Add(a);
                solid.Add(b);
                solid.Add(c);
            }

            var mesh = new BakeMesh { Positions = kept.ToArray(), Triangles = solid.ToArray() };
            mesh.Orient();
            mesh.RecalculateNormals();
            return mesh;
        }

        public static long Edge(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        // Vector3Int's own hash has many collisions, which made grids of them slow. 21 bits each way.
        public static long Cell(Vector3Int c) =>
            ((c.x + 0x100000L) & 0x1fffff) << 42 | ((c.y + 0x100000L) & 0x1fffff) << 21 | ((c.z + 0x100000L) & 0x1fffff);

        private void Orient()
        {
            var byEdge = new Dictionary<long, List<int>>(LongKeys.Same);
            for (var t = 0; t < TriangleCount; t++)
                for (var k = 0; k < 3; k++)
                {
                    var edge = Edge(Triangles[3 * t + k], Triangles[3 * t + (k + 1) % 3]);
                    if (!byEdge.TryGetValue(edge, out var list)) byEdge[edge] = list = new List<int>(2);
                    list.Add(t);
                }

            Shells = new int[Positions.Length];
            ShellCount = 0;
            var seen = new bool[TriangleCount];
            var queue = new Queue<int>();
            var members = new List<int>();
            for (var start = 0; start < TriangleCount; start++)
            {
                if (seen[start]) continue;
                members.Clear();
                seen[start] = true;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    var t = queue.Dequeue();
                    members.Add(t);
                    for (var k = 0; k < 3; k++)
                    {
                        int a = Triangles[3 * t + k], b = Triangles[3 * t + (k + 1) % 3];
                        Shells[a] = ShellCount;
                        foreach (var other in byEdge[Edge(a, b)])
                        {
                            if (seen[other]) continue;
                            seen[other] = true;
                            // Neighbours that agree go along the shared edge in opposite directions.
                            if (Goes(other, a, b)) Flip(other);
                            queue.Enqueue(other);
                        }
                    }
                }

                var centre = Vector3.zero;
                foreach (var t in members) centre += Positions[Triangles[3 * t]];
                centre /= members.Count;
                var volume = 0.0;
                foreach (var t in members)
                    volume += Vector3.Dot(Positions[Triangles[3 * t]] - centre,
                        Vector3.Cross(Positions[Triangles[3 * t + 1]] - centre, Positions[Triangles[3 * t + 2]] - centre));
                if (volume < 0)
                    foreach (var t in members) Flip(t);
                ShellCount++;
            }
        }

        private bool Goes(int t, int a, int b)
        {
            for (var k = 0; k < 3; k++)
                if (Triangles[3 * t + k] == a && Triangles[3 * t + (k + 1) % 3] == b) return true;
            return false;
        }

        private void Flip(int t) => (Triangles[3 * t + 1], Triangles[3 * t + 2]) = (Triangles[3 * t + 2], Triangles[3 * t + 1]);

        // Weighted by the angle at the vertex, so that how a surface is cut up doesn't matter.
        public void RecalculateNormals()
        {
            Normals = new Vector3[Positions.Length];
            for (var t = 0; t < Triangles.Length; t += 3)
            {
                var face = Vector3.Cross(Positions[Triangles[t + 1]] - Positions[Triangles[t]],
                    Positions[Triangles[t + 2]] - Positions[Triangles[t]]);
                var length = face.magnitude;
                if (length < 1e-12f) continue;
                face /= length;
                for (var k = 0; k < 3; k++)
                {
                    var at = Positions[Triangles[t + k]];
                    var angle = Vector3.Angle(Positions[Triangles[t + (k + 1) % 3]] - at, Positions[Triangles[t + (k + 2) % 3]] - at);
                    Normals[Triangles[t + k]] += face * angle;
                }
            }

            for (var i = 0; i < Normals.Length; i++) Normals[i] = Safe(Normals[i], Vector3.up);
        }

        // Vector3.Normalize gives up below 1e-5.
        public static Vector3 Safe(Vector3 v, Vector3 otherwise)
        {
            var length = v.magnitude;
            return length > 1e-12f ? v / length : otherwise;
        }

        // The open edges as loops, each running the way its triangles do.
        public List<List<int>> Loops()
        {
            var directed = new HashSet<long>(LongKeys.Same);
            for (var t = 0; t < Triangles.Length; t += 3)
                for (var k = 0; k < 3; k++) directed.Add(((long)Triangles[t + k] << 32) | (uint)Triangles[t + (k + 1) % 3]);
            var next = new Dictionary<int, int>();
            foreach (var edge in directed)
            {
                int a = (int)(edge >> 32), b = (int)(edge & 0xffffffff);
                if (!directed.Contains(((long)b << 32) | (uint)a)) next[a] = b;
            }

            var loops = new List<List<int>>();
            while (next.Count > 0)
            {
                int at = -1;
                foreach (var key in next.Keys)
                {
                    at = key;
                    break;
                }

                var loop = new List<int>();
                while (next.Remove(at, out var to))
                {
                    loop.Add(at);
                    at = to;
                }

                loops.Add(loop);
            }

            return loops;
        }
    }
}
