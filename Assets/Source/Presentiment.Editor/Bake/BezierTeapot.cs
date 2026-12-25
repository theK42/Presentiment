using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Presentiment.EditorTools
{
    // The Utah teapot, from Martin Newell's Bezier patches, as finely cut as wanted.
    // Data: teapotCGA.bpt from http://www.holmes3d.net/graphics/teapot/ (32 patches, z up).
    public static class BezierTeapot
    {
        public const string DataPath = "Assets/Teapot/teapotCGA.bpt";

        public static BakeMesh Build(int divisions)
        {
            var positions = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var patch in Read(DataPath)) Tessellate(patch, divisions, positions, triangles);
            var open = BakeMesh.Weld(positions, triangles);

            positions = new List<Vector3>(open.Positions);
            triangles = new List<int>(open.Triangles);
            Seal(open, positions, triangles);
            return BakeMesh.Weld(positions, triangles);
        }

        private static List<Vector3[]> Read(string path)
        {
            var words = File.ReadAllText(path).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var at = 0;
            float Next() => float.Parse(words[at++], CultureInfo.InvariantCulture);
            var patches = new List<Vector3[]>();
            var count = (int)Next();
            for (var p = 0; p < count; p++)
            {
                if (Next() != 3f || Next() != 3f) throw new InvalidDataException($"{path}: patch {p} isn't bicubic.");
                var points = new Vector3[16];
                for (var i = 0; i < 16; i++)
                {
                    float x = Next(), y = Next(), z = Next();
                    points[i] = new Vector3(x, z, y); // y up
                }

                patches.Add(points);
            }

            return patches;
        }

        private static void Tessellate(Vector3[] patch, int divisions, List<Vector3> positions, List<int> triangles)
        {
            var first = positions.Count;
            var row = divisions + 1;
            for (var i = 0; i < row; i++)
                for (var j = 0; j < row; j++)
                {
                    var u = Bernstein(i / (float)divisions);
                    var v = Bernstein(j / (float)divisions);
                    var point = Vector3.zero;
                    for (var k = 0; k < 16; k++) point += patch[k] * (u[k / 4] * v[k % 4]);
                    positions.Add(point);
                }

            for (var i = 0; i < divisions; i++)
                for (var j = 0; j < divisions; j++)
                {
                    var a = first + i * row + j;
                    triangles.AddRange(new[] { a, a + 1, a + row, a + row, a + 1, a + row + 1 });
                }
        }

        private static Vector4 Bernstein(float t)
        {
            var s = 1f - t;
            return new Vector4(s * s * s, 3f * s * s * t, 3f * s * t * t, t * t * t);
        }

        // The patches have no thickness, so one can see out of the back of the teapot through the gap
        // around the lid and the hole in the spout. Continue those edges inwards, out of sight.
        private static void Seal(BakeMesh open, List<Vector3> positions, List<int> triangles)
        {
            List<int> spout = null;
            var furthest = 0f;
            foreach (var loop in open.Loops())
            {
                var centre = Centre(open, loop);
                if (centre.x > furthest && centre.x > 1f && centre.y > 2f)
                {
                    furthest = centre.x;
                    spout = loop;
                }

                if (Mathf.Abs(centre.x) > 0.1f || Mathf.Abs(centre.z) > 0.1f) continue;
                var body = (open.Positions[loop[0]] - centre).magnitude > 1.35f; // else the lid
                var ledge = Extrude(loop, p => body ? new Vector3(p.x * 0.8f, p.y - 0.06f, p.z * 0.8f) : p + Vector3.down * 0.12f);
                if (!body) Extrude(ledge, p => new Vector3(p.x * 0.8f, p.y, p.z * 0.8f));
            }

            if (spout == null) throw new InvalidDataException("No open end found on the spout.");
            var mouth = Centre(open, spout);
            // Down the inside of the spout, narrowing, to a floor.
            var throat = Extrude(spout, p => Vector3.Lerp(p, mouth, 0.1f) + new Vector3(-0.18f, -0.22f, 0f));
            throat = Extrude(throat, p => Vector3.Lerp(p, mouth + new Vector3(-0.18f, -0.22f, 0f), 0.35f) + new Vector3(-0.2f, -0.3f, 0f));
            var floor = positions.Count;
            positions.Add(mouth + new Vector3(-0.38f, -0.52f, 0f));
            for (var i = 0; i < throat.Count; i++) triangles.AddRange(new[] { throat[(i + 1) % throat.Count], throat[i], floor });

            List<int> Extrude(List<int> loop, Func<Vector3, Vector3> move)
            {
                var made = new List<int>();
                foreach (var i in loop)
                {
                    made.Add(positions.Count);
                    positions.Add(move(positions[i]));
                }

                for (var i = 0; i < loop.Count; i++)
                {
                    var j = (i + 1) % loop.Count;
                    triangles.AddRange(new[] { loop[j], loop[i], made[i], loop[j], made[i], made[j] });
                }

                return made;
            }
        }

        private static Vector3 Centre(BakeMesh mesh, List<int> loop)
        {
            var sum = Vector3.zero;
            foreach (var i in loop) sum += mesh.Positions[i];
            return sum / loop.Count;
        }
    }
}
