using Heartwood.UI;
using UnityEditor;
using UnityEditor.AddressableAssets;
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
        private const float Tube = 0.28f;

        [MenuItem("Presentiment/Rebuild Stress Assets")]
        public static void Build()
        {
            // First, because opening a scene unloads assets and would null references to them.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Stress");

            var mesh = BuildKnot(out var radius);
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

            BuildScene(cellPrefab.GetComponent<View>(), modelPrefab, mesh, ui, radius);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene("Assets/Scenes/SampleScene.unity", true),
            };
            AssetDatabase.SaveAssets();
        }

        private static void BuildScene(View cell, GameObject model, Mesh mesh, Material ui, float radius)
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

            var runner = new SerializedObject(new GameObject("Stress").AddComponent<StressRunner>());
            runner.FindProperty("_camera").objectReferenceValue = camera;
            runner.FindProperty("_rttCell").objectReferenceValue = cell;
            runner.FindProperty("_model").objectReferenceValue = model;
            runner.FindProperty("_mesh").objectReferenceValue = mesh;
            runner.FindProperty("_uiMaterial").objectReferenceValue = ui;
            runner.FindProperty("_meshRadius").floatValue = radius;
            runner.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Vector3 Path(float t) => new Vector3(
            (2f + Mathf.Cos(3f * t)) * Mathf.Cos(2f * t),
            (2f + Mathf.Cos(3f * t)) * Mathf.Sin(2f * t),
            Mathf.Sin(3f * t)) / 3f;

        private static Mesh BuildKnot(out float radius)
        {
            var vertices = new Vector3[Segments * Sides];
            var normals = new Vector3[vertices.Length];
            radius = 0f;
            for (var i = 0; i < Segments; i++)
            {
                var t = i * Mathf.PI * 2f / Segments;
                var center = Path(t);
                var tangent = (Path(t + 0.001f) - Path(t - 0.001f)).normalized;
                var side = Vector3.Cross(tangent, center).normalized;
                var up = Vector3.Cross(side, tangent);
                for (var j = 0; j < Sides; j++)
                {
                    var a = j * Mathf.PI * 2f / Sides;
                    var v = i * Sides + j;
                    normals[v] = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                    vertices[v] = center + normals[v] * Tube;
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
