using System;
using Unity.Pipeline.Commands;

namespace Presentiment
{
    // The agent-facing side of the stress scene, in the Editor and development builds only.
    public static class StressCommands
    {
        [CliCommand("presentiment.stress", "set", "Rebuild the stress scene and restart its statistics.")]
        public static object Set(
            [CliArg("approach", "None, RenderTexture, CameraCanvas or CanvasRenderer")] string approach = "RenderTexture",
            [CliArg("count", "Number of models")] int count = 9,
            [CliArg("animate", "Whether the models spin")] bool animate = true)
        {
            if (!Enum.TryParse(approach, true, out Approach parsed) || !Enum.IsDefined(typeof(Approach), parsed))
                throw new ArgumentException($"Unknown approach '{approach}'.");
            Runner.Configure(parsed, count, animate);
            return Describe();
        }

        [CliCommand("presentiment.stress", "reset", "Restart the statistics, once loading has finished.")]
        public static object ResetStats()
        {
            Runner.Stats.ResetStats();
            return Describe();
        }

        [CliCommand("presentiment.stress", "stats", "Averages since the last set or reset.")]
        public static object Stats()
        {
            var result = Runner.Stats.Snapshot();
            foreach (var pair in Describe()) result[pair.Key] = pair.Value;
            return result;
        }

        private static StressRunner Runner => StressRunner.Instance != null
            ? StressRunner.Instance
            : throw new InvalidOperationException("The stress scene isn't running (Assets/Scenes/Stress.unity).");

        private static System.Collections.Generic.Dictionary<string, object> Describe() => new()
        {
            ["approach"] = Runner.Approach.ToString(),
            ["count"] = Runner.Count,
            ["loaded"] = Runner.Loaded,
            ["animate"] = Runner.Animate,
            ["screen"] = $"{UnityEngine.Screen.width}x{UnityEngine.Screen.height}",
        };
    }
}
