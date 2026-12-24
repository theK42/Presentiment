using System;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build.Reporting;

namespace Presentiment.EditorTools
{
    // A Windows development player of the stress scene, which carries the runtime Pipeline server
    // so it can be driven with `unity command --runtime-path Builds/WindowsDev ...`.
    //
    //     unity build --target StandaloneWindows64 --execute-method Presentiment.EditorTools.PlayerBuild.WindowsDevelopment --allow-dirty-build
    public static class PlayerBuild
    {
        public const string Folder = "Builds/WindowsDev";

        [MenuItem("Presentiment/Build Windows Development Player")]
        public static void WindowsDevelopment()
        {
            TransitionAssets.Rebuild(); // so a new material is never missing from a headless build
            AddressableAssetSettings.BuildPlayerContent(out var content);
            if (!string.IsNullOrEmpty(content.Error)) throw new Exception($"Addressables: {content.Error}");

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Stress.unity" },
                locationPathName = $"{Folder}/Presentiment.exe",
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new Exception($"Build {report.summary.result}, {report.summary.totalErrors} errors.");
        }
    }
}
