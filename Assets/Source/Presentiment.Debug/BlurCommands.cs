using System;
using System.Collections.Generic;
using Unity.Pipeline.Commands;

namespace Presentiment
{
    // The agent-facing side of the blur demo, in the Editor and development builds only.
    public static class BlurCommands
    {
        [CliCommand("presentiment.blur", "set", "Show a 3D world blurred behind UI and restart the statistics.")]
        public static object Set(
            [CliArg("algorithm", "None, Gaussian or DualKawase")] string algorithm = "DualKawase",
            [CliArg("view", "Backdrop (all of it, behind a popup) or Panel (a frosted panel over a sharp world)")] string view = "Backdrop",
            [CliArg("radius", "Standard deviation of the blur, in screen heights")] float radius = 0.015f,
            [CliArg("downsample", "Blur a copy shrunk by 1, 2 or 4")] int downsample = 4,
            [CliArg("frozen", "Blur one frame, keep it, and stop drawing the world")] bool frozen = false,
            [CliArg("interval", "Frames between blurs; a backdrop's world is drawn as seldom")] int interval = 1,
            [CliArg("scene_scale", "Backdrop only: resolution the world is drawn at, 0.1 to 1")] float sceneScale = 1f,
            [CliArg("panel_size", "Panel only: its width and height, of the screen's")] float panelSize = 0.5f,
            [CliArg("drift", "Panel only: it moves around")] bool drift = true,
            [CliArg("crop", "Panel only: blur just what is behind it")] bool crop = true,
            [CliArg("world", "0 meadow, 1 night")] int world = 0,
            [CliArg("objects", "Shapes in the world")] int objects = 80,
            [CliArg("teapots", "A teapot in each look among the shapes")] bool teapots = false,
            [CliArg("hull", "Of the teapots: width of a hull outline in screen heights, such as 0.003; 0 for none")] float hull = 0f)
        {
            if (Sweep.Running) throw new InvalidOperationException("A sweep is running; see blur sweep_status.");
            Runner.Apply(new BlurSettings
            {
                Algorithm = Parse<BlurAlgorithm>(algorithm), View = Parse<BlurView>(view), Radius = radius,
                Downsample = downsample, Frozen = frozen, Interval = interval, SceneScale = sceneScale,
                PanelSize = panelSize, Drift = drift, Crop = crop, World = world, Objects = objects,
                Teapots = teapots, Hull = StressCommands.Hull(hull),
            });
            return Describe();
        }

        [CliCommand("presentiment.blur", "open", "Play the popup opening: the blur grows, and if frozen is then kept.")]
        public static object Open()
        {
            Runner.Open();
            return Describe();
        }

        [CliCommand("presentiment.blur", "stats", "The blur's settings and counted cost, and averages since the last set or `stress reset`.")]
        public static object Stats()
        {
            var result = StressRunner.Instance.Stats.Snapshot();
            foreach (var pair in Describe()) result[pair.Key] = pair.Value;
            return result;
        }

        [CliCommand("presentiment.blur", "compare", "How far each algorithm is from a full-resolution Gaussian of the same radius, on this frame.")]
        public static object Compare([CliArg("radius", "Standard deviation, in screen heights")] float radius = 0.015f) =>
            Runner.Compare(radius);

        [CliCommand("presentiment.blur", "sweep", "Measure a fixed list of blurs in turn. Returns at once; read sweep_status.")]
        public static object StartSweep([CliArg("seconds", "To measure each for")] float seconds = 1.5f,
            [CliArg("only", "Just the cases with this in their names, for example lights; the CSV is then left as it is")] string only = "")
        {
            Sweep.Run(seconds, only);
            return SweepStatus();
        }

        [CliCommand("presentiment.blur", "sweep_status", "The sweep's progress and results so far.")]
        public static object SweepStatus() => new Dictionary<string, object>
        {
            ["running"] = Sweep.Running,
            ["done"] = Sweep.Done,
            ["total"] = Sweep.Total,
            ["file"] = BlurSweep.FilePath,
            ["gpu"] = UnityEngine.SystemInfo.graphicsDeviceName,
            ["screen"] = $"{UnityEngine.Screen.width}x{UnityEngine.Screen.height}",
            ["results"] = Sweep.Results,
        };

        private static Dictionary<string, object> Describe()
        {
            var s = Runner.Settings;
            var cost = Runner.Cost;
            return new()
            {
                ["showing"] = Runner.Showing,
                ["algorithm"] = s.Algorithm.ToString(),
                ["view"] = s.View.ToString(),
                ["radius"] = s.Radius,
                ["downsample"] = s.Downsample,
                ["frozen"] = s.Frozen,
                ["interval"] = s.Interval,
                ["scene_scale"] = s.SceneScale,
                ["panel_size"] = s.PanelSize,
                ["drift"] = s.Drift,
                ["crop"] = s.Crop,
                ["teapots"] = s.Teapots,
                ["hull"] = s.Hull,
                ["world"] = s.World,
                ["objects"] = s.Objects,
                ["world_drawing"] = Runner.WorldDrawing,
                ["captured"] = Runner.Captured,
                ["amount"] = Runner.Amount,
                ["last_blur_passes"] = cost.Passes,
                ["last_blur_megasamples"] = Math.Round(cost.Samples / 1e6, 3),
                ["last_blur_megapixels"] = Math.Round(cost.Pixels / 1e6, 3),
                ["screen"] = $"{UnityEngine.Screen.width}x{UnityEngine.Screen.height}",
            };
        }

        private static BlurRunner Runner => Running(BlurRunner.Ensure);
        private static BlurSweep Sweep => Running(BlurSweep.Ensure);

        private static T Running<T>(Func<T> ensure) => StressRunner.Instance != null
            ? ensure()
            : throw new InvalidOperationException("The stress scene isn't running (Assets/Scenes/Stress.unity).");

        private static T Parse<T>(string value) where T : struct, Enum =>
            Enum.TryParse(value, true, out T parsed) && Enum.IsDefined(typeof(T), parsed)
                ? parsed
                : throw new ArgumentException($"Unknown {typeof(T).Name} '{value}'.");
    }
}
