using UnityEditor;
using UnityEngine;

namespace Presentiment.EditorTools
{
    // The materials the transition, blur and tilt shift demos load by name, kept in a Resources folder so the
    // shaders they use go into every build.
    public static class TransitionAssets
    {
        private const string Folder = "Assets/Resources/Transitions";

        [MenuItem("Presentiment/Rebuild Transition Assets")]
        public static void Rebuild()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "Transitions");
            Make("Composite", "Presentiment/Transition");
            Make("World", "Presentiment/Model");
            Make("Fill", "Presentiment/FillLoad");
            Make("Mask", "Presentiment/DepthMask");
            Make("Blur", "Hidden/Presentiment/Blur");
            Make("Lens", "Presentiment/Lens");
            Make("LensTransparent", "Presentiment/LensTransparent");
            Make("LensLight", "Presentiment/LensLight");
            AssetDatabase.SaveAssets();
        }

        private static void Make(string name, string shader)
        {
            var path = $"{Folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
                AssetDatabase.CreateAsset(new Material(Shader.Find(shader)), path);
            else
                material.shader = Shader.Find(shader);
        }
    }
}
