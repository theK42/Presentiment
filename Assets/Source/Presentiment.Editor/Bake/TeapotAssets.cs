using System;
using System.Collections.Generic;
using System.IO;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Presentiment.EditorTools
{
    // Everything the looks demo is made of, from the teapot's patches:
    // a detailed mesh, a simple one, and textures that make the second look like the first, or like a painting.
    public static class TeapotAssets
    {
        private const string Folder = "Assets/Resources/Teapot";
        private const float GroundExtent = LookRunner.GroundExtent;
        private const float Reach = 0.4f; // between the two models

        // Kept between runs, so that repainting doesn't bake again. Gone after a recompile.
        private static SurfaceBake _surface;
        private static Dictionary<string, object> _report = new();

        [MenuItem("Presentiment/Rebuild Teapot Assets")]
        public static void Rebuild() => Build();

        [CliCommand("presentiment.teapot", "build", "Make the looks demo's assets: tessellate the teapot, simplify it, bake the difference into textures, and paint. Not in Play mode.")]
        public static object Build(
            [CliArg("triangles", "Of the simple model")] int triangles = 3000,
            [CliArg("divisions", "Of each side of each of the 32 patches of the detailed one")] int divisions = 32,
            [CliArg("size", "Of the baked textures")] int size = 1024)
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop playing first.");
            if (triangles < 100 || divisions is < 4 or > 64 || size is < 64 or > 2048)
                throw new ArgumentException("triangles is at least 100, divisions 4 to 64, and size 64 to 2048.");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "Teapot");

            var stages = new Dictionary<string, double>();
            void Stage(string name)
            {
                stages[name] = Math.Round(clock.Elapsed.TotalSeconds, 1);
                clock.Restart();
            }

            var high = BezierTeapot.Build(divisions);
            var low = Decimator.Run(high, triangles);
            var tree = new MeshTree(high);
            Stage("meshes");
            var lowMesh = ToMesh(low, tree, "Low");
            var highMesh = ToMesh(high, tree, "High");
            Stage("vertex_occlusion");
            Unwrap(lowMesh, size);
            Stage("unwrap");
            _surface = SurfaceBake.Run(lowMesh, tree, size, 2, Reach, true);
            Stage("texel_rays");

            Save(highMesh, "High");
            Save(lowMesh, "Low");
            var surface = _surface;
            var normals = surface.Resolve(i => SurfaceBake.ToTangent(surface.Samples[i], surface.Samples[i].Normal));
            Texture("Normal", size, Array.ConvertAll(normals, SurfaceBake.Pack), TextureImporterFormat.RG32, TextureImporterFormat.ASTC_4x4);
            Texture("Occlusion", size, surface.Resolve(i => Vector4.one * surface.Samples[i].Occlusion), TextureImporterFormat.BC4, TextureImporterFormat.ASTC_6x6);
            Texture("Ground", 256, Array.ConvertAll(SurfaceBake.Ground(tree, 256, GroundExtent), o => Vector4.one * o), TextureImporterFormat.BC4, TextureImporterFormat.ASTC_6x6);

            Stage("textures");
            Prefabs();
            var (bare, mapped, worst) = NormalError(surface, normals);
            var (off, furthest) = Distance(lowMesh, tree);
            _report = new Dictionary<string, object>
            {
                ["high_triangles"] = high.TriangleCount,
                ["low_triangles"] = low.TriangleCount,
                ["low_vertices"] = lowMesh.vertexCount,
                ["shells"] = high.ShellCount,
                ["texture_size"] = size,
                ["texture_used_percent"] = Math.Round(100.0 * surface.Samples.Length / ((double)size * size * 4), 1),
                ["rays_missed_percent"] = Math.Round(100.0 * surface.Missed / surface.Samples.Length, 2),
                ["mean_distance"] = Math.Round(off, 4),
                ["largest_distance"] = Math.Round(furthest, 4),
                ["mean_normal_error_degrees_without_map"] = Math.Round(bare, 3),
                ["mean_normal_error_degrees_with_map"] = Math.Round(mapped, 3),
                ["normal_error_degrees_with_map_99th_percentile"] = Math.Round(worst, 3),
                ["seconds"] = stages,
            };
            return Paint();
        }

        [CliCommand("presentiment.teapot", "paint", "Repaint the painted look's normal map. Bakes the same meshes again first if that hasn't been done since the last compile. Fine in Play mode.")]
        public static object Paint(
            [CliArg("width", "Of the largest strokes; the teapot is 6.4 across")] float width = 0.5f,
            [CliArg("length", "Of a stroke, in widths")] float length = 2.6f,
            [CliArg("layers", "1 to 5, each with strokes 0.55 times as wide")] int layers = 3,
            [CliArg("detail", "Finer strokes go only where the coarser ones are this many degrees wrong")] float detail = 14f,
            [CliArg("softness", "Of the edges, in half widths")] float softness = 0.3f,
            [CliArg("ragged", "How uneven the edges are")] float ragged = 0.45f,
            [CliArg("flatness", "1 gives each stroke a single normal, 0 leaves the shape alone")] float flatness = 0.92f,
            [CliArg("wander", "How far strokes turn from going around the model, in degrees")] float wander = 40f,
            [CliArg("bristles", "Grooves along the strokes, as a slope")] float bristles = 0.05f,
            [CliArg("seed", "For other strokes")] int seed = 1)
        {
            if (_surface == null)
            {
                // The meshes are all it takes to bake again.
                var lowMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{Folder}/Low.asset");
                var highMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{Folder}/High.asset");
                if (lowMesh == null || highMesh == null) throw new InvalidOperationException("Run presentiment.teapot build first.");
                var baked = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/Normal.png");
                _surface = SurfaceBake.Run(lowMesh, new MeshTree(FromMesh(highMesh)), baked != null ? baked.width : 1024, 2, Reach, true);
            }

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var surface = _surface;
            var painter = new NormalPainter(surface, new PaintSettings
            {
                Width = Mathf.Clamp(width, 0.05f, 3f), Length = Mathf.Clamp(length, 1f, 10f), Layers = Mathf.Clamp(layers, 1, 5),
                Detail = detail, Softness = softness, Ragged = ragged, Flatness = flatness, Wander = wander, Bristles = bristles, Seed = seed,
            });
            var painted = painter.Paint(surface);
            Texture("PaintedNormal", surface.Size,
                Array.ConvertAll(surface.Resolve(i => SurfaceBake.ToTangent(surface.Samples[i], painted[i].Normal)), SurfaceBake.Pack),
                TextureImporterFormat.BC5, TextureImporterFormat.ASTC_4x4);
            Texture("Strokes", surface.Size,
                surface.Resolve(i => new Vector4(painted[i].Tone, painted[i].Hue, painted[i].Height, painted[i].Occlusion)),
                TextureImporterFormat.BC7, TextureImporterFormat.ASTC_4x4);
            Materials();
            AssetDatabase.SaveAssets();
            _report["strokes"] = painter.StrokeCount;
            _report["paint_seconds"] = Math.Round(clock.Elapsed.TotalSeconds, 1);
            return _report;
        }

        // Colours hold what isn't in textures: red is the shell, green how open each vertex is.
        private static Mesh ToMesh(BakeMesh source, MeshTree tree, string name)
        {
            var open = SurfaceBake.AtVertices(source, tree);
            var colors = new Color32[source.Positions.Length];
            for (var i = 0; i < colors.Length; i++)
                colors[i] = new Color32((byte)source.Shells[i], (byte)Mathf.RoundToInt(255f * open[i]), 0, 255);
            var mesh = new Mesh
            {
                name = name,
                indexFormat = source.Positions.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                vertices = source.Positions, normals = source.Normals, colors32 = colors, triangles = source.Triangles,
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static BakeMesh FromMesh(Mesh mesh) => new()
        {
            Positions = mesh.vertices, Normals = mesh.normals, Triangles = mesh.triangles,
            Shells = Array.ConvertAll(mesh.colors32, c => (int)c.r),
        };

        private static void Unwrap(Mesh mesh, int size)
        {
            UnwrapParam.SetDefaults(out var settings);
            settings.hardAngle = 88f;
            settings.packMargin = Mathf.Min(6f / size, 0.008f); // larger, and the packing can go on forever
            if (!Unwrapping.GenerateSecondaryUVSet(mesh, settings)) throw new InvalidOperationException("Unwrapping failed.");
            mesh.uv = mesh.uv2;
            mesh.uv2 = null;
            mesh.RecalculateTangents();
        }

        // Keeps what is there, so references to it survive.
        private static void Save(Mesh mesh, string name)
        {
            var path = $"{Folder}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return;
            }

            // Not CopySerialized, which leaves the old mesh on the GPU.
            existing.Clear();
            existing.indexFormat = mesh.indexFormat;
            existing.vertices = mesh.vertices;
            existing.normals = mesh.normals;
            existing.tangents = mesh.tangents;
            existing.colors32 = mesh.colors32;
            existing.uv = mesh.uv;
            existing.triangles = mesh.triangles;
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
        }

        // Normals are plain data here, x and y in red and green, and not of the importer's normal map type: that keeps
        // 8 bits of them, and stores them differently on each platform.
        private static void Texture(string name, int size, Vector4[] pixels, TextureImporterFormat desktop, TextureImporterFormat phone)
        {
            var path = $"{Folder}/{name}.png";
            Png16.Write(path, size, pixels);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.textureType = TextureImporterType.Default;
            settings.sRGBTexture = false;
            settings.wrapMode = TextureWrapMode.Clamp;
            settings.filterMode = FilterMode.Trilinear;
            settings.mipmapEnabled = true;
            settings.aniso = 4;
            importer.SetTextureSettings(settings);
            foreach (var platform in new[] { "Standalone", "Android", "iPhone" })
                importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                {
                    name = platform, overridden = true, maxTextureSize = 2048,
                    format = platform == "Standalone" ? desktop : phone,
                });
            importer.SaveAndReimport();
        }

        // For loading by address, as Heartwood's View.SetModel does.
        internal static void Prefabs()
        {
            var settings = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.GetSettings(true);
            for (var i = 0; i < Teapots.Looks; i++)
            {
                // SetModel turns the root, so the teapot is below it.
                var root = new GameObject("Teapot");
                var pot = new GameObject("Model", typeof(MeshFilter), typeof(MeshRenderer), typeof(Spin), typeof(TeapotModel));
                pot.transform.SetParent(root.transform, false);
                pot.GetComponent<TeapotModel>().Look = (Look)i;
                StressAssets.SaveAddressable(settings, root, $"Assets/Teapot/{(Look)i}.prefab", Teapots.Address(i));
            }
        }

        [MenuItem("Presentiment/Rebuild Teapot Materials")]
        private static void Materials()
        {
            Make("Realistic", "Presentiment/Look Realistic", "Normal", "Occlusion");
            Make("Toon", "Heartwood/Toon", "Normal", "Occlusion", "_OcclusionMap");
            Make("Painted", "Presentiment/Look Painted", "PaintedNormal", "Strokes");
            Checks();
            Make("Plain", "Heartwood/Model", "Normal", "Occlusion", "_OcclusionMap", "Checks");
            Make("PlainStage", "Heartwood/Model", null, null);
            Make("Stage", "Presentiment/Look Stage", null, "Ground");
            Make("ModelLines", "Presentiment/Outline Model", null, null);
            Make("Hull", "Heartwood/Outline Hull", null, null);
            Make("Lines", "Hidden/Presentiment/Outline Lines", "Normal", null);
        }

        // A base color map, to try Heartwood/Model's with. It follows the texture's layout, so it is cut up at seams.
        private static void Checks()
        {
            const int size = 512, squares = 16;
            var path = $"{Folder}/Checks.png";
            if (File.Exists(path)) return;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false);
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                    texture.SetPixel(x, y, ((x * squares / size + y * squares / size) & 1) == 0
                        ? new Color(0.93f, 0.86f, 0.72f) : new Color(0.20f, 0.45f, 0.62f));
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
        }

        private static void Make(string name, string shaderName, string normal, string extra, string extraName = "_ExtraMap", string color = null)
        {
            var path = $"{Folder}/{name}.mat";
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new InvalidOperationException($"No shader {shaderName}.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) AssetDatabase.CreateAsset(material = new Material(shader), path);
            else material.shader = shader;
            if (normal != null) material.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/{normal}.png"));
            if (color != null)
            {
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/{color}.png"));
                material.SetColor("_Color", Color.white);
            }

            if (extra != null) material.SetTexture(extraName, AssetDatabase.LoadAssetAtPath<Texture2D>($"{Folder}/{extra}.png"));
            EditorUtility.SetDirty(material);
        }

        // How wrong the simple model's normals are by themselves, and with the map as it is stored before compression.
        private static (double, double, double) NormalError(SurfaceBake surface, Vector4[] normals)
        {
            double bare = 0, mapped = 0;
            var all = new float[surface.Samples.Length];
            for (var i = 0; i < all.Length; i++)
            {
                ref var s = ref surface.Samples[i];
                bare += Vector3.Angle(s.LowNormal, s.Normal);
                var wide = surface.Size * surface.Scale;
                Vector3 m = normals[s.Pixel / wide / surface.Scale * surface.Size + s.Pixel % wide / surface.Scale];
                Vector3 t = s.LowTangent;
                var back = t * m.x + Vector3.Cross(s.LowNormal, t) * (Mathf.Sign(s.LowTangent.w) * m.y) + s.LowNormal * m.z;
                all[i] = Vector3.Angle(back, s.Normal);
                mapped += all[i];
            }

            Array.Sort(all);
            return (bare / all.Length, mapped / all.Length, all[(int)(all.Length * 0.99)]);
        }

        private static (double, double) Distance(Mesh low, MeshTree high)
        {
            var positions = low.vertices;
            var triangles = low.triangles;
            var shells = low.colors32;
            double sum = 0, area = 0, most = 0;
            for (var t = 0; t < triangles.Length; t += 3)
            {
                Vector3 a = positions[triangles[t]], b = positions[triangles[t + 1]], c = positions[triangles[t + 2]];
                double size = Vector3.Cross(b - a, c - a).magnitude;
                double off = high.Closest((a + b + c) / 3f, shells[triangles[t]].r).Distance;
                sum += off * size;
                area += size;
                most = Math.Max(most, off);
            }

            return (sum / area, most);
        }
    }
}
