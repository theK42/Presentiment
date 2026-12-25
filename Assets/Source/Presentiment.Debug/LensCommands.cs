using System;
using System.Collections.Generic;
using Unity.Pipeline.Commands;

namespace Presentiment
{
    // The agent-facing side of the lens demo, in the Editor and development builds only.
    public static class LensCommands
    {
        [CliCommand("presentiment.lens", "set", "Show a 3D world with depth of field, tilt shift or a fake of it, and restart the statistics. What isn't given takes the effect's own default.")]
        public static object Set(
            [CliArg("effect", "FakeTiltShift, DepthOfField or TiltShift")] string effect = "FakeTiltShift",
            [CliArg("method", "None, OneLevel, TwoLevels, ThreeLevels, Variable or Layered")] string method = "",
            [CliArg("radius", "The largest blur's standard deviation, in screen heights")] float radius = -1f,
            [CliArg("aperture", "Real lens: its radius as a standard deviation, in world units")] float aperture = -1f,
            [CliArg("focus", "Real lens: distance to the focus plane; 0 for the middle of the world")] float focus = 0f,
            [CliArg("tilt", "TiltShift: of the focus plane, in degrees; positive leans its top closer")] float tilt = 45f,
            [CliArg("taps", "Layered: per pixel of the small copy, 4 to 64")] int taps = 48,
            [CliArg("focus_x", "Fake: a point on the focus line, 0 to 1 from the left")] float focusX = 0.5f,
            [CliArg("focus_y", "Fake: a point on the focus line, 0 to 1 from the bottom")] float focusY = 0.45f,
            [CliArg("angle", "Of the focus line, or the line the focus plane tilts about, in degrees anticlockwise from level")] float angle = 0f,
            [CliArg("band", "Fake: height that stays sharp, in screen heights")] float band = 0.12f,
            [CliArg("falloff", "Fake: from there to the largest blur, in screen heights")] float falloff = 0.35f,
            [CliArg("saturation", "1 leaves the colours alone")] float saturation = -1f,
            [CliArg("show_radius", "Tint by the blur's radius: pink nearer than the focus, blue beyond")] bool showRadius = false,
            [CliArg("miniature", "true to look down through a long lens, as at a model; false to stand in the world")] string miniature = "",
            [CliArg("world", "0 meadow, 1 night; -1 for the demo's own")] int world = -1,
            [CliArg("objects", "Shapes in the world; -1 for the demo's own")] int objects = -1,
            [CliArg("msaa", "Samples per pixel of the world's picture: 1, 2 or 4; 0 for the effect's default, 4 for the fake and 1 with depth, where more spoils edges")] int msaa = 0,
            [CliArg("glass", "Transparent panes and balls in the world")] int glass = 0,
            [CliArg("particles", "Soft glowing particles in the world")] int particles = 0,
            [CliArg("transparency", "Behind, Nearest or Layer: whose depth blurs glass. Nearest and Layer also have particles blur themselves, and need the Layered method")] string transparency = "Nearest",
            [CliArg("bokeh", "Start from the bokeh demo, lights at night, not from an effect's defaults")] bool bokeh = false,
            [CliArg("lights", "Small bright lights, drawn as the lens's shape")] int lights = -1,
            [CliArg("blades", "Lights: the lens's blades, 3 to 12, or 0 for a round one")] int blades = 0,
            [CliArg("blade_angle", "Lights: of the blades, in degrees")] float bladeAngle = 0f,
            [CliArg("brightness", "Lights: of one in focus, where 1 is white")] float brightness = -1f,
            [CliArg("looks", "Lights: places to look for what hides one, 0 to 16; 0 only tests each pixel's own depth")] int looks = 4,
            [CliArg("focus_pull", "true to move the focus slowly back and forth; false to hold it")] string focusPull = "",
            [CliArg("hold", "Keep the world as it is at this time, in seconds, to compare settings on the same picture; negative to let it move")] float hold = -1f,
            [CliArg("teapots", "A teapot in each look among the shapes")] bool teapots = false,
            [CliArg("hull", "Of the teapots: width of a hull outline in screen heights, such as 0.003; 0 for none")] float hull = 0f)
        {
            if (BlurSweep.Instance != null && BlurSweep.Instance.Running)
                throw new InvalidOperationException("A sweep is running; see blur sweep_status.");
            var s = bokeh ? LensSettings.Bokeh : LensSettings.For(Parse<LensEffect>(effect, "effect"));
            if (!string.IsNullOrEmpty(method)) s.Method = Parse<LensMethod>(method, "method");
            if (radius >= 0f) s.Radius = radius;
            if (aperture >= 0f) s.Aperture = aperture;
            if (saturation >= 0f) s.Saturation = saturation;
            if (!string.IsNullOrEmpty(miniature)) s.Miniature = bool.Parse(miniature);
            if (focus > 0f || !bokeh) s.Focus = focus;
            s.Tilt = tilt;
            s.Taps = taps;
            s.Center = new UnityEngine.Vector2(focusX, focusY);
            s.Angle = angle;
            s.Band = band;
            s.Falloff = falloff;
            s.ShowRadius = showRadius;
            if (world >= 0) s.World = world;
            if (objects >= 0) s.Objects = objects;
            if (lights >= 0) s.Lights = lights;
            s.Blades = blades;
            s.BladeAngle = bladeAngle;
            if (brightness >= 0f) s.Brightness = brightness;
            s.Looks = looks;
            s.Hold = hold;
            s.Teapots = teapots;
            s.Hull = StressCommands.Hull(hull);
            if (!string.IsNullOrEmpty(focusPull)) s.FocusPull = bool.Parse(focusPull);
            if (msaa > 0) s.Msaa = msaa;
            s.Glass = Math.Max(0, glass);
            s.Particles = Math.Max(0, particles);
            s.Transparency = Parse<LensTransparency>(transparency, "transparency");
            Runner.Apply(s);
            return Describe();
        }

        private static T Parse<T>(string value, string what) where T : struct, Enum =>
            Enum.TryParse(value, true, out T parsed) && Enum.IsDefined(typeof(T), parsed)
                ? parsed
                : throw new ArgumentException($"Unknown {what} '{value}'.");

        [CliCommand("presentiment.lens", "stats", "The lens's settings and counted cost, and averages since the last set or `stress reset`.")]
        public static object Stats()
        {
            var result = StressRunner.Instance.Stats.Snapshot();
            foreach (var pair in Describe()) result[pair.Key] = pair.Value;
            return result;
        }

        [CliCommand("presentiment.lens", "compare", "How far each method is from a slow, exact version of the current lens, on this frame. For a real lens that is the world drawn from 512 points on it.")]
        public static object Compare(
            [CliArg("save_to", "A folder to save the pictures in, and their errors four times as bright, as PNGs; none are saved without it")] string saveTo = "") => Runner.Compare(saveTo);

        [CliCommand("presentiment.lens", "compare_lights", "How far the lights alone are from what a real lens of that shape shows of them (1024 views), by how many places are looked at for what hides them.")]
        public static object CompareLights(
            [CliArg("save_to", "A folder to save the pictures in, and their errors four times as bright; none are saved without it")] string saveTo = "") =>
            Runner.CompareLights(saveTo);

        [CliCommand("presentiment.lens", "compare_motion", "How much each method shimmers: the jitter of its error over a slowly moving sequence, in what is in focus and what is blurred. Takes about a second a frame.")]
        public static object CompareMotion(
            [CliArg("frames", "3 to 60")] int frames = 12,
            [CliArg("step", "Seconds of the world's time per frame")] float step = 0.001f,
            [CliArg("save_to", "A folder to save pictures of where it shimmers in, eight times as bright; none are saved without it")] string saveTo = "") =>
            Runner.CompareMotion(frames, step, saveTo);

        private static Dictionary<string, object> Describe()
        {
            var s = Runner.Settings;
            var cost = Runner.Cost;
            return new()
            {
                ["showing"] = Runner.Showing,
                ["effect"] = s.Effect.ToString(),
                ["method"] = s.Method.ToString(),
                ["radius"] = s.Radius,
                ["aperture"] = s.Aperture,
                ["focus_distance"] = Math.Round(Runner.FocusDistance, 2),
                ["tilt"] = s.Tilt,
                ["taps"] = s.Taps,
                ["focus_x"] = s.Center.x,
                ["focus_y"] = s.Center.y,
                ["angle"] = s.Angle,
                ["band"] = s.Band,
                ["falloff"] = s.Falloff,
                ["saturation"] = s.Saturation,
                ["show_radius"] = s.ShowRadius,
                ["miniature"] = s.Miniature,
                ["world"] = s.World,
                ["objects"] = s.Objects,
                ["teapots"] = s.Teapots,
                ["hull"] = s.Hull,
                ["msaa"] = s.Msaa,
                ["lights"] = s.Lights,
                ["blades"] = s.Blades,
                ["blade_angle"] = s.BladeAngle,
                ["brightness"] = s.Brightness,
                ["looks"] = s.Looks,
                ["hold"] = s.Hold,
                ["focus_pull"] = s.FocusPull,
                ["focus_distance"] = Runner.FocusDistance,
                ["light_megapixels"] = Math.Round(Runner.LightCost.Pixels / 1e6, 2),
                ["light_megasamples_at_most"] = Math.Round(Runner.LightCost.Samples / 1e6, 2),
                ["glass"] = s.Glass,
                ["particles"] = s.Particles,
                ["transparency"] = s.Transparency.ToString(),
                ["blur_passes"] = cost.Passes,
                ["blur_megasamples"] = Math.Round(cost.Samples / 1e6, 3),
                ["blur_megapixels"] = Math.Round(cost.Pixels / 1e6, 3),
                ["composite_samples_per_pixel"] = Math.Round(Runner.CompositeSamples, 3),
                ["screen"] = $"{UnityEngine.Screen.width}x{UnityEngine.Screen.height}",
            };
        }

        private static LensRunner Runner => StressRunner.Instance != null
            ? LensRunner.Ensure()
            : throw new InvalidOperationException("The stress scene isn't running (Assets/Scenes/Stress.unity).");
    }
}
