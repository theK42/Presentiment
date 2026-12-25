using System.Linq;
using NUnit.Framework;
using Presentiment.EditorTools;
using UnityEditor;
using UnityEngine;

namespace Presentiment.Tests
{
    public class TeapotBakeTests
    {
        private static BakeMesh _high;
        private static BakeMesh High => _high ??= BezierTeapot.Build(12);

        private static int[] TrianglesPerShell(BakeMesh mesh)
        {
            var counts = new int[mesh.ShellCount];
            for (var t = 0; t < mesh.Triangles.Length; t += 3) counts[mesh.Shells[mesh.Triangles[t]]]++;
            return counts;
        }

        [Test]
        public void TeapotIsFourPiecesFacingOut()
        {
            Assert.AreEqual(4, High.ShellCount); // body, handle, spout, lid
            // The body's outside, away from its axis and below the rim.
            for (var i = 0; i < High.Positions.Length; i++)
            {
                var p = High.Positions[i];
                var out2 = new Vector2(p.x, p.z);
                if (High.Shells[i] != High.Shells[0] || out2.magnitude < 1.6f) continue;
                Assert.Greater(Vector2.Dot(out2.normalized, new Vector2(High.Normals[i].x, High.Normals[i].z)), 0f);
            }
        }

        // It used to eat whole pieces once the cheap edges it had refused ran out.
        [Test]
        public void SimplifyingKeepsEveryPieceAndTheShape()
        {
            var low = Decimator.Run(High, 1000);
            Assert.LessOrEqual(low.TriangleCount, 1000);
            Assert.Greater(low.TriangleCount, 900);
            Assert.That(TrianglesPerShell(low), Has.All.GreaterThan(40));
            var tree = new MeshTree(High);
            for (var t = 0; t < low.Triangles.Length; t += 3)
            {
                var middle = (low.Positions[low.Triangles[t]] + low.Positions[low.Triangles[t + 1]] + low.Positions[low.Triangles[t + 2]]) / 3f;
                Assert.Less(tree.Closest(middle, low.Shells[low.Triangles[t]]).Distance, 0.15f);
            }
        }

        [Test]
        public void TreeFindsTheSurfaceBothWaysAndOnlyOfItsShell()
        {
            var tree = new MeshTree(High);
            for (var i = 0; i < High.Positions.Length; i += 37)
            {
                Vector3 p = High.Positions[i], n = High.Normals[i];
                foreach (var side in new[] { 0.02f, -0.02f })
                {
                    Assert.IsTrue(tree.Along(p + n * side, n, 0.4f, High.Shells[i], out var hit));
                    Assert.Less((hit.Position - p).magnitude, 0.03f);
                }
            }

            Assert.IsTrue(tree.Blocked(new Vector3(-10f, 1f, 0f), Vector3.right, 100f));
            Assert.IsFalse(tree.Blocked(new Vector3(-10f, 5f, 0f), Vector3.right, 100f));
        }

        [Test]
        public void TangentSpaceComesBackAsItWent()
        {
            var s = new SurfaceBake.Sample
            {
                LowNormal = new Vector3(0.1f, 0.9f, 0.2f), LowTangent = new Vector4(0.9f, 0.05f, -0.1f, -1f),
            };
            var wanted = new Vector3(0.3f, 0.8f, 0.4f).normalized;
            var n = SurfaceBake.ToTangent(s, wanted);
            Vector3 t = s.LowTangent;
            var back = (t * n.x + Vector3.Cross(s.LowNormal, t) * (s.LowTangent.w * n.y) + s.LowNormal * n.z).normalized;
            Assert.Less(Vector3.Angle(wanted, back), 0.1f);
        }

        // Unity's own encoder silently writes 8 bits.
        [Test]
        public void PngKeepsSixteenBits()
        {
            const string path = "Assets/Tests/EditMode/png16-test.png";
            try
            {
                var pixels = Enumerable.Range(0, 32 * 32).Select(i => new Vector4((30000 + i) / 65535f, 0f, 0f, 1f)).ToArray();
                Png16.Write(path, 32, pixels);
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.sRGBTexture = false;
                importer.mipmapEnabled = false;
                importer.isReadable = true;
                importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Standalone", overridden = true, format = TextureImporterFormat.RG32 });
                importer.SaveAndReimport();
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                var read = texture.GetPixels();
                Assert.AreEqual(1024, read.Select(c => c.r).Distinct().Count());
                Assert.AreEqual(pixels[5 * 32 + 3].x, read[5 * 32 + 3].r, 1e-5f);
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
