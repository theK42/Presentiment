using Heartwood.Rendering;
using Heartwood.UI;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Presentiment.EditorTools
{
    // Generates everything the stress scene is made of. Rerunning it overwrites the assets.
    public static class StressAssets
    {
        private const string Folder = "Assets/Stress";
        private const string ScenePath = "Assets/Scenes/Stress.unity";

        // A (2,3) torus knot: concave and self-overlapping, so depth problems show.
        private const int Segments = 200;
        private const int Sides = 16;
        private const string ShapePath = Folder + "/MaskShape.asset";

        [MenuItem("Presentiment/Rebuild Stress Assets")]
        public static void Build()
        {
            // First, because opening a scene unloads assets and would null references to them.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Stress");

            var mesh = BuildKnot(2, 3, 0.28f, out var radius);
            AssetDatabase.CreateAsset(mesh, Folder + "/Knot.asset");

            var lit = new Material(Shader.Find("Presentiment/ModelLit"));
            AssetDatabase.CreateAsset(lit, Folder + "/ModelLit.mat");
            var ui = new Material(Shader.Find("Presentiment/ModelUI"));
            AssetDatabase.CreateAsset(ui, Folder + "/ModelUI.mat");

            // The spinning part is a child, leaving the root's transform to whoever places it.
            var model = new GameObject("Knot");
            var spinner = new GameObject("Mesh", typeof(MeshFilter), typeof(MeshRenderer), typeof(Spin));
            spinner.transform.SetParent(model.transform, false);
            spinner.GetComponent<MeshFilter>().sharedMesh = mesh;
            spinner.GetComponent<MeshRenderer>().sharedMaterial = lit;
            var modelPrefab = PrefabUtility.SaveAsPrefabAsset(model, Folder + "/Knot.prefab");
            Object.DestroyImmediate(model);

            var cell = new GameObject("RttCell", typeof(RectTransform), typeof(RawImage), typeof(View));
            cell.GetComponent<RawImage>().raycastTarget = false;
            cell.GetComponent<View>().EditorReferences["Model"] = cell;
            var cellPrefab = PrefabUtility.SaveAsPrefabAsset(cell, Folder + "/RttCell.prefab");
            Object.DestroyImmediate(cell);

            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            var entry = settings.CreateOrMoveEntry(
                AssetDatabase.AssetPathToGUID(Folder + "/Knot.prefab"), settings.DefaultGroup);
            entry.address = StressRunner.ModelAddress;

            var table = BuildTable(settings, mesh, radius);
            BuildScene(cellPrefab.GetComponent<View>(), modelPrefab, mesh, ui, radius, table, BuildWorldMaterials());
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene("Assets/Scenes/SampleScene.unity", true),
            };
            AssetDatabase.SaveAssets();
        }

        private class WorldMaterials
        {
            public Material[] Solids;
            public Material Ground, Glass, Particle, ParticleUi;
        }

        // URP Lit materials for the 3D world behind the UI, a transparent one for glass.
        private static WorldMaterials BuildWorldMaterials()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var colors = new[]
            {
                new Color(0.80f, 0.30f, 0.28f), new Color(0.95f, 0.75f, 0.25f), new Color(0.30f, 0.65f, 0.45f),
                new Color(0.35f, 0.55f, 0.90f), new Color(0.75f, 0.45f, 0.85f),
            };
            var solids = new Material[colors.Length];
            for (var i = 0; i < colors.Length; i++)
            {
                var m = new Material(shader) { name = "World" + i };
                m.SetColor("_BaseColor", colors[i]);
                m.SetFloat("_Smoothness", 0.25f);
                AssetDatabase.CreateAsset(m, $"{Folder}/World{i}.mat");
                solids[i] = m;
            }

            var ground = new Material(shader) { name = "WorldGround" };
            ground.SetFloat("_Smoothness", 0f);
            AssetDatabase.CreateAsset(ground, Folder + "/WorldGround.mat");

            var glass = new Material(shader) { name = "WorldGlass" };
            glass.SetColor("_BaseColor", new Color(0.55f, 0.8f, 1f, 0.35f));
            glass.SetFloat("_Surface", 1f);
            glass.SetFloat("_Blend", 0f);
            glass.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            glass.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            glass.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_ZWrite", 0f);
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.SetShaderPassEnabled("ShadowCaster", false);
            glass.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            AssetDatabase.CreateAsset(glass, Folder + "/WorldGlass.mat");

            // Additive and soft: a glow that adds to whatever is under it. Drawn after the table's
            // models, which are in the transparent queue too, so it is in front of them.
            var particle = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "ParticleDot" };
            particle.SetFloat("_Surface", 1f);
            particle.SetFloat("_Blend", 2f);
            particle.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            particle.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            particle.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            particle.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            particle.SetFloat("_ZWrite", 0f);
            particle.SetOverrideTag("RenderType", "Transparent");
            particle.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            particle.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;
            AssetDatabase.CreateAsset(particle, Folder + "/ParticleDot.mat");

            var particleUi = new Material(Shader.Find("Heartwood/UI Additive")) { name = "UIAdditive" };
            AssetDatabase.CreateAsset(particleUi, Folder + "/UIAdditive.mat");

            return new WorldMaterials
                { Solids = solids, Ground = ground, Glass = glass, Particle = particle, ParticleUi = particleUi };
        }

        private static void BuildScene(View cell, GameObject model, Mesh mesh, Material ui, float radius,
            TableAssets table, WorldMaterials world)
        {
            var cameraGo = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" };
            cameraGo.transform.position = new Vector3(0f, 0f, -10f);
            var camera = cameraGo.GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            camera.farClipPlane = 1000f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.12f, 0.13f, 0.16f);
            camera.cullingMask = ~LayerMask.GetMask("UIModelLayer", "DoNotRenderLayer");

            var stress = new GameObject("Stress");
            var runner = new SerializedObject(stress.AddComponent<StressRunner>());
            runner.FindProperty("_camera").objectReferenceValue = camera;
            runner.FindProperty("_rttCell").objectReferenceValue = cell;
            runner.FindProperty("_model").objectReferenceValue = model;
            runner.FindProperty("_mesh").objectReferenceValue = mesh;
            runner.FindProperty("_uiMaterial").objectReferenceValue = ui;
            runner.FindProperty("_meshRadius").floatValue = radius;
            runner.ApplyModifiedPropertiesWithoutUndo();

            var tables = new SerializedObject(stress.AddComponent<TableRunner>());
            tables.FindProperty("_camera").objectReferenceValue = camera;
            tables.FindProperty("_table").objectReferenceValue = table.Table;
            tables.FindProperty("_rttCell").objectReferenceValue = cell;
            SetArray(tables.FindProperty("_meshes"), table.Meshes);
            SetArray(tables.FindProperty("_materials"), table.Materials);
            tables.FindProperty("_depthMaterial").objectReferenceValue = table.Depth;
            tables.FindProperty("_plateMaterial").objectReferenceValue = table.Plate;
            tables.FindProperty("_meshRadius").floatValue = table.Radius;
            tables.ApplyModifiedPropertiesWithoutUndo();

            var worlds = new SerializedObject(stress.AddComponent<WorldRunner>());
            worlds.FindProperty("_camera").objectReferenceValue = camera;
            SetArray(worlds.FindProperty("_solids"), world.Solids);
            worlds.FindProperty("_ground").objectReferenceValue = world.Ground;
            worlds.FindProperty("_glass").objectReferenceValue = world.Glass;
            worlds.ApplyModifiedPropertiesWithoutUndo();

            var particles = new SerializedObject(stress.AddComponent<PointerParticles>());
            particles.FindProperty("_camera").objectReferenceValue = camera;
            particles.FindProperty("_material").objectReferenceValue = world.Particle;
            particles.FindProperty("_uiMaterial").objectReferenceValue = world.ParticleUi;
            particles.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (var i = 0; i < values.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        private class TableAssets
        {
            public View Table;
            public Mesh[] Meshes;
            public Material[] Materials;
            public Material Depth, Plate;
            public float Radius;
        }

        // The masked scrolling table: its second model, materials, mask shape and prefabs.
        private static TableAssets BuildTable(AddressableAssetSettings settings, Mesh first, float radius)
        {
            var second = BuildKnot(3, 4, 0.2f, out var secondRadius);
            AssetDatabase.CreateAsset(second, Folder + "/KnotB.asset");

            var materials = new Material[2];
            var colors = new[] { new Color(1f, 0.6f, 0.2f), new Color(0.15f, 0.75f, 0.7f) };
            for (var i = 0; i < 2; i++)
            {
                materials[i] = new Material(Shader.Find("Heartwood/Model"));
                materials[i].SetColor("_Color", colors[i]);
                AssetDatabase.CreateAsset(materials[i], $"{Folder}/Model{i}.mat");
            }

            var depth = new Material(Shader.Find("Heartwood/Model Masked Depth"));
            AssetDatabase.CreateAsset(depth, Folder + "/ModelMaskedDepth.mat");
            var plate = new Material(Shader.Find("Heartwood/UI Masked"));
            AssetDatabase.CreateAsset(plate, Folder + "/UIMasked.mat");

            // The render-texture table loads its models by address, each in its own color.
            var lit = new Material(Shader.Find("Presentiment/ModelLit"));
            lit.SetColor("_Color", colors[1]);
            AssetDatabase.CreateAsset(lit, Folder + "/ModelLitB.mat");
            var model = new GameObject("KnotB");
            var spinner = new GameObject("Mesh", typeof(MeshFilter), typeof(MeshRenderer), typeof(Spin));
            spinner.transform.SetParent(model.transform, false);
            spinner.GetComponent<MeshFilter>().sharedMesh = second;
            spinner.GetComponent<MeshRenderer>().sharedMaterial = lit;
            SaveAddressable(settings, model, Folder + "/KnotB.prefab", TableRunner.ModelAddresses[1]);

            var row = new GameObject("TableRow", typeof(RectTransform), typeof(View), typeof(TableRow));
            ((RectTransform)row.transform).sizeDelta = new Vector2(0f, 260f);
            SaveAddressable(settings, row, Folder + "/TableRow.prefab", TableRunner.RowAddress);

            AssetDatabase.CreateAsset(BuildShape(), ShapePath);

            return new TableAssets
            {
                Table = BuildTableView(AssetDatabase.LoadAssetAtPath<Texture2D>(ShapePath)),
                Meshes = new[] { first, second },
                Materials = materials,
                Depth = depth,
                Plate = plate,
                Radius = Mathf.Max(radius, secondRadius),
            };
        }

        // Saves and destroys a temporary object, as a prefab with an address.
        internal static void SaveAddressable(AddressableAssetSettings settings, GameObject go, string path, string address)
        {
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), settings.DefaultGroup).address = address;
        }

        private static View BuildTableView(Texture2D shape)
        {
            var root = new GameObject("Table", typeof(RectTransform), typeof(View));
            Stretch((RectTransform)root.transform);

            var scroll = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
            scroll.transform.SetParent(root.transform, false);
            var scrollRect = (RectTransform)scroll.transform;
            // Off center, so a mask that lands in the wrong place shows.
            scrollRect.anchorMin = new Vector2(0.14f, 0.08f);
            scrollRect.anchorMax = new Vector2(0.86f, 0.82f);
            scrollRect.offsetMin = scrollRect.offsetMax = Vector2.zero;

            // The clear image only catches drags.
            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(ViewportMask));
            viewport.transform.SetParent(scroll.transform, false);
            Stretch((RectTransform)viewport.transform);
            viewport.GetComponent<Image>().color = Color.clear;
            var mask = new SerializedObject(viewport.GetComponent<ViewportMask>());
            mask.FindProperty("_shape").objectReferenceValue = shape;
            mask.ApplyModifiedPropertiesWithoutUndo();

            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup));
            content.transform.SetParent(viewport.transform, false);
            var contentRect = (RectTransform)content.transform;
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = Vector2.one;
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.sizeDelta = Vector2.zero;
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;

            var scroller = scroll.GetComponent<ScrollRect>();
            scroller.viewport = (RectTransform)viewport.transform;
            scroller.content = contentRect;
            scroller.horizontal = false;

            root.GetComponent<View>().EditorReferences["Scroll"] = scroll;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Folder + "/Table.prefab");
            Object.DestroyImmediate(root);
            return prefab.GetComponent<View>();
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // A rounded ticket with a bite out of each side and a point at the bottom, drawn
        // as a signed distance so its edge is smooth.
        private static Texture2D BuildShape()
        {
            const int size = 512;
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f) / size;
                var fromCenter = new Vector2(Mathf.Abs(p.x - 0.5f), Mathf.Abs(p.y - 0.5f));
                var q = fromCenter - new Vector2(0.38f, 0.38f);
                var box = Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - 0.12f;
                var bite = 0.13f - new Vector2(Mathf.Min(p.x, 1f - p.x), p.y - 0.5f).magnitude;
                var point = (0.28f * Mathf.Abs(p.x - 0.5f) - p.y) * 0.96f;
                var distance = Mathf.Max(box, Mathf.Max(bite, point));
                var alpha = Mathf.Clamp01(0.5f - distance * size / 1.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
                { name = "MaskShape", wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        private static Vector3 Path(int p, int q, float t) => new Vector3(
            (2f + Mathf.Cos(q * t)) * Mathf.Cos(p * t),
            (2f + Mathf.Cos(q * t)) * Mathf.Sin(p * t),
            Mathf.Sin(q * t)) / 3f;

        // A (p,q) torus knot.
        private static Mesh BuildKnot(int p, int q, float tube, out float radius)
        {
            var vertices = new Vector3[Segments * Sides];
            var normals = new Vector3[vertices.Length];
            radius = 0f;
            for (var i = 0; i < Segments; i++)
            {
                var t = i * Mathf.PI * 2f / Segments;
                var center = Path(p, q, t);
                var tangent = (Path(p, q, t + 0.001f) - Path(p, q, t - 0.001f)).normalized;
                var side = Vector3.Cross(tangent, center).normalized;
                var up = Vector3.Cross(side, tangent);
                for (var j = 0; j < Sides; j++)
                {
                    var a = j * Mathf.PI * 2f / Sides;
                    var v = i * Sides + j;
                    normals[v] = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                    vertices[v] = center + normals[v] * tube;
                    radius = Mathf.Max(radius, vertices[v].magnitude);
                }
            }

            var triangles = new int[Segments * Sides * 6];
            var k = 0;
            for (var i = 0; i < Segments; i++)
            for (var j = 0; j < Sides; j++)
            {
                var a = i * Sides + j;
                var b = (i + 1) % Segments * Sides + j;
                var c = (i + 1) % Segments * Sides + (j + 1) % Sides;
                var d = i * Sides + (j + 1) % Sides;
                k = Triangle(triangles, k, vertices, normals, a, b, c);
                k = Triangle(triangles, k, vertices, normals, a, c, d);
            }

            var mesh = new Mesh { name = "Knot", vertices = vertices, normals = normals, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }

        // Winds the triangle to face the way its normals point.
        private static int Triangle(int[] triangles, int k, Vector3[] v, Vector3[] n, int a, int b, int c)
        {
            if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), n[a]) < 0f) (b, c) = (c, b);
            triangles[k++] = a;
            triangles[k++] = b;
            triangles[k++] = c;
            return k;
        }
    }
}
