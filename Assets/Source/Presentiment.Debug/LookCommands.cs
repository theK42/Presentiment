using System;
using System.Collections.Generic;
using Unity.Pipeline.Commands;
using UnityEngine;

namespace Presentiment
{
    // The agent-facing side of the looks demo, in the Editor and development builds only.
    public static class LookCommands
    {
        [CliCommand("presentiment.look", "set", "Show the teapot as a photograph, a cartoon, a painting or plainly, and restart the statistics. What isn't given takes the look's own default.")]
        public static object Set(
            [CliArg("look", "Realistic, Toon, Painted, or Plain (Heartwood/Model with all its maps)")] string look = "Realistic",
            [CliArg("shape", "Baked (few triangles and a normal map), Low (without it) or High")] string shape = "Baked",
            [CliArg("outline", "None, Hull, Lines or Sketch")] string outline = "",
            [CliArg("width", "Of the outline, in screen heights")] float width = -1f,
            [CliArg("taper", "Lines and Sketch: how much thinner towards the light, 0 to 1")] float taper = -1f,
            [CliArg("wobble", "Sketch: how far lines stray, in screen heights")] float wobble = -1f,
            [CliArg("redraw", "Sketch: new drawings a second; 0 for one that stays")] float redraw = -1f,
            [CliArg("speed", "Of the turntable, in degrees a second")] float speed = 20f,
            [CliArg("angle", "Where the turntable starts, in degrees")] float angle = 25f,
            [CliArg("hold", "From 0: everything as it is at this many seconds")] float hold = -1f,
            [CliArg("msaa", "1, 2 or 4")] int msaa = 4)
        {
            var settings = LookSettings.For(Parse<Look>(look));
            settings.Shape = Parse<LookShape>(shape);
            if (outline != "") settings.Outline = Parse<Outline>(outline);
            if (width >= 0f) settings.Width = width;
            if (taper >= 0f) settings.Taper = taper;
            if (wobble >= 0f) settings.Wobble = wobble;
            if (redraw >= 0f) settings.Redraw = redraw;
            settings.Speed = speed;
            settings.Angle = angle;
            settings.Hold = hold;
            settings.Msaa = msaa;
            Runner.Apply(settings);
            return Describe();
        }

        [CliCommand("presentiment.look", "capture", "Save the picture as a PNG, without the buttons over it.")]
        public static object Capture([CliArg("path", "Where to, in full")] string path,
            [CliArg("width", "In pixels; 0 for the screen's")] int width = 0, [CliArg("height", "In pixels; 0 for the screen's")] int height = 0)
        {
            if (!Runner.Showing) throw new InvalidOperationException("Nothing is showing; see look set.");
            Runner.Capture(path, width > 0 ? width : Screen.width, height > 0 ? height : Screen.height);
            return path;
        }

        [CliCommand("presentiment.look", "compare", "How far the simple model's picture is from the detailed one's in the look that is showing, with and without the baked maps. Leaves the outline out.")]
        public static object Compare() => Runner.Compare();

        [CliCommand("presentiment.look", "stats", "The look's settings, and averages since the last set or `stress reset`.")]
        public static object Stats()
        {
            var result = StressRunner.Instance.Stats.Snapshot();
            foreach (var pair in Describe()) result[pair.Key] = pair.Value;
            return result;
        }

        private static Dictionary<string, object> Describe()
        {
            var s = Runner.Settings;
            return new()
            {
                ["showing"] = Runner.Showing,
                ["look"] = s.Look.ToString(),
                ["shape"] = s.Shape.ToString(),
                ["triangles"] = Runner.Triangles,
                ["outline"] = s.Outline.ToString(),
                ["width"] = s.Width,
                ["taper"] = s.Taper,
                ["wobble"] = s.Wobble,
                ["redraw"] = s.Redraw,
                ["speed"] = s.Speed,
                ["turn"] = Runner.Turn,
                ["hold"] = s.Hold,
                ["msaa"] = s.Msaa,
                ["screen"] = $"{Screen.width}x{Screen.height}",
            };
        }

        private static LookRunner Runner => StressRunner.Instance != null
            ? LookRunner.Ensure()
            : throw new InvalidOperationException("The stress scene isn't running (Assets/Scenes/Stress.unity).");

        private static T Parse<T>(string value) where T : struct, Enum =>
            Enum.TryParse(value, true, out T parsed) && Enum.IsDefined(typeof(T), parsed)
                ? parsed
                : throw new ArgumentException($"Unknown {typeof(T).Name} '{value}'.");
    }
}
