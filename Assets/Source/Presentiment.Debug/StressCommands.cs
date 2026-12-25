using System;
using Heartwood.Rendering;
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
            [CliArg("animate", "Whether the models spin")] bool animate = true,
            [CliArg("content", "Knot, or Teapot: in each look in turn (CanvasRenderer still draws knots)")] string content = "Knot",
            [CliArg("outline", "Teapot: None, Hull, Lines or Sketch")] string outline = "None",
            [CliArg("outline_width", "Teapot: in screen heights")] float outlineWidth = 0.003f)
        {
            if (!Enum.TryParse(approach, true, out Approach parsed) || !Enum.IsDefined(typeof(Approach), parsed))
                throw new ArgumentException($"Unknown approach '{approach}'.");
            Runner.Content = Parse<GridContent>(content);
            Runner.Outline = Parse<Outline>(outline);
            Runner.OutlineWidth = Hull(outlineWidth);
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

        [CliCommand("presentiment.stress", "stop", "Take the demo down and go back to the main menu.")]
        public static object Stop()
        {
            Runner.Stop();
            return Describe();
        }

        [CliCommand("presentiment.table", "set", "Show the scrolling, masked table and restart the statistics.")]
        public static object SetTable(
            [CliArg("approach", "CameraCanvas or RenderTexture")] string approach = "CameraCanvas",
            [CliArg("mask", "None, Hard, Soft or Shape")] string mask = "Hard",
            [CliArg("rows", "Rows of three models")] int rows = 30,
            [CliArg("animate", "Whether the models spin")] bool animate = true,
            [CliArg("scroll_speed", "Auto-scroll in canvas units per second; 0 to hold still")] float scrollSpeed = 0f,
            [CliArg("softness", "Fade height of the Soft mask, in canvas units")] float softness = 80f,
            [CliArg("content", "Knot, Bust (a capsule much taller than its square cell, rocking) or Teapot (in each look)")] string content = "Knot",
            [CliArg("outline", "Teapot: None, Hull, Lines or Sketch")] string outline = "None",
            [CliArg("outline_width", "Teapot: in screen heights")] float outlineWidth = 0.003f,
            [CliArg("cell_clip", "Keep each model inside its own cell")] bool cellClip = false,
            [CliArg("cell_shape", "Rect, or Circle for round portraits")] string cellShape = "Rect",
            [CliArg("frames", "A frame and a badge over each model")] bool frames = false,
            [CliArg("dither", "Fade the mask by noise, so stacked elements fade as one")] bool dither = false)
        {
            Table.Dither = dither;
            Table.Shape = Parse<CellShape>(cellShape);
            Table.Frames = frames;
            Table.Content = Parse<TableContent>(content);
            Table.Outline = Parse<Outline>(outline);
            Table.OutlineWidth = Hull(outlineWidth);
            Table.ClipCells = cellClip;
            Table.Configure(Parse<Approach>(approach), Parse<MaskMode>(mask), rows, animate, scrollSpeed, softness);
            return DescribeTable();
        }

        [CliCommand("presentiment.transition", "set", "Show two 3D worlds, the first at rest, and set how they transition.")]
        public static object SetTransition(
            [CliArg("kind", "Crossfade, FadeToBlack, IrisToBlack, IrisReveal or Wipe")] string kind = "Crossfade",
            [CliArg("duration", "Seconds")] float duration = 1.2f,
            [CliArg("softness", "Soft edges, in screen heights")] float softness = 0.05f,
            [CliArg("gap", "Black between the two in a wipe, in screen heights")] float gap = 0f,
            [CliArg("angle", "Direction of the wipe, in degrees")] float angle = 45f,
            [CliArg("center", "Where the iris closes, as 'x,y' in 0..1 (0,0 is the lower left)")] string center = "0.5,0.5",
            [CliArg("smooth", "Ease in and out")] bool smooth = true,
            [CliArg("loop", "Keep going back and forth")] bool loop = false,
            [CliArg("pause", "Seconds at rest between loops")] float pause = 1f,
            [CliArg("objects", "Shapes in each world")] int objects = 80,
            [CliArg("screen_camera", "auto (Editor only), true or false: a camera that stops the Editor saying no cameras are rendering during a transition")] string screenCamera = "auto",
            [CliArg("lean", "Strip the cameras down: no SSAO, depth or opaque texture, lightest renderer")] bool lean = true,
            [CliArg("letterbox", "Keep this aspect ratio (width / height) and black out the rest of the screen; 0 for none")] float letterbox = 0f,
            [CliArg("fill", "Full-screen layers of synthetic pixel load in each world, to test fill rate")] int fill = 0,
            [CliArg("fill_cost", "Loop iterations per pixel in each fill layer")] int fillCost = 64,
            [CliArg("letterbox_mode", "Viewport (smaller camera viewport), Bars (UI over a full-screen picture) or Mask (full screen, bars drawn first into depth)")] string letterboxMode = "Mask")
        {
            var t = TransitionRunner.Ensure();
            ApplyTransition(t, kind, duration, softness, gap, angle, center, smooth, loop, pause);
            t.Objects = objects;
            t.ScreenCamera = screenCamera.ToLowerInvariant() switch
            {
                "auto" => UnityEngine.Application.isEditor,
                "true" => true,
                "false" => false,
                _ => throw new ArgumentException($"screen_camera is auto, true or false, not '{screenCamera}'."),
            };
            t.Lean = lean;
            t.Fill = fill;
            t.FillCost = fillCost;
            t.Letterbox = letterbox;
            t.LetterboxMode = Enum.TryParse<LetterboxMode>(letterboxMode, true, out var mode)
                ? mode
                : throw new ArgumentException($"letterbox_mode is Viewport, Bars or Mask, not '{letterboxMode}'.");
            t.Begin();
            return DescribeTransition();
        }

        [CliCommand("presentiment.transition", "play", "Go to the other world now, with the settings from set.")]
        public static object PlayTransition(
            [CliArg("kind", "Change the kind first; empty keeps it")] string kind = "",
            [CliArg("duration", "Change the duration first; 0 keeps it")] float duration = 0f)
        {
            var t = TransitionRunner.Ensure();
            if (kind != "") t.Kind = Parse<TransitionKind>(kind);
            if (duration > 0f) t.Duration = duration;
            t.Play();
            return DescribeTransition();
        }

        [CliCommand("presentiment.transition", "scrub", "Hold part-way through a transition: 0 is the first world, 1 the other.")]
        public static object ScrubTransition(
            [CliArg("progress", "0 to 1")] float progress = 0.5f,
            [CliArg("kind", "Change the kind first; empty keeps it")] string kind = "")
        {
            var t = TransitionRunner.Ensure();
            if (kind != "") t.Kind = Parse<TransitionKind>(kind);
            t.Scrub(progress);
            return DescribeTransition();
        }

        [CliCommand("presentiment.transition", "show", "Rest on one world: 0 or 1.")]
        public static object ShowTransitionWorld([CliArg("world", "0 or 1")] int world = 0)
        {
            TransitionRunner.Ensure().Show(world);
            return DescribeTransition();
        }

        [CliCommand("presentiment.transition", "stats", "Averages since the last set or `stress reset`, so reset, hold with scrub, then read.")]
        public static object TransitionStats()
        {
            var result = Runner.Stats.Snapshot();
            foreach (var pair in DescribeTransition()) result[pair.Key] = pair.Value;
            return result;
        }

        [CliCommand("presentiment.table", "scroll", "Jump to a position: 1 is the top, 0 the bottom.")]
        public static object Scroll([CliArg("position", "0 to 1")] float position = 1f)
        {
            Table.AutoScroll = 0f;
            Table.Position = position;
            return DescribeTable();
        }

        [CliCommand("presentiment.table", "stats", "The table's state, and averages since the last set or reset.")]
        public static object TableStats()
        {
            var result = Runner.Stats.Snapshot();
            foreach (var pair in DescribeTable()) result[pair.Key] = pair.Value;
            return result;
        }

        [CliCommand("presentiment.world", "set", "Show a busy 3D world around the UI, or take it down (enabled false).")]
        public static object SetWorld(
            [CliArg("enabled", "Whether the world is there")] bool enabled = true,
            [CliArg("perspective", "A perspective camera; false for the original orthographic one")] bool perspective = true,
            [CliArg("fov", "Vertical field of view in degrees, for a perspective camera")] float fov = 60f,
            [CliArg("clutter", "Pillars and floating spheres")] int clutter = 60,
            [CliArg("speed", "Multiplies everything that moves; 0 freezes it")] float speed = 1f,
            [CliArg("slab", "A tilted wall sweeping through the UI plane")] bool slab = true,
            [CliArg("flyers", "Spheres and cubes flying through the UI toward the camera")] bool flyers = true,
            [CliArg("glass", "Transparent panes in front of and behind the UI")] bool glass = true,
            [CliArg("sway", "The camera looks around")] bool sway = true,
            [CliArg("ui_camera", "Shared (the world cuts through the UI), Orthographic or Perspective (a stacked UI camera)")] string uiCamera = "Orthographic",
            [CliArg("post", "Heavy post-processing on the world: grey, vignette, bloom, tonemapping")] bool post = false,
            [CliArg("ui_post", "Whether the UI camera applies post-processing too")] bool uiPost = false,
            [CliArg("ui_renderer", "The UI camera's renderer, an index into the pipeline asset's list; -1 for the default")] int uiRenderer = -1,
            [CliArg("sun", "A strong orange sun")] bool sun = false,
            [CliArg("ambient", "Strong magenta ambient light")] bool ambient = false,
            [CliArg("fog", "Thick green fog")] bool fog = false,
            [CliArg("bolt", "A bright cyan point light flying around at the depth of the UI")] bool bolt = false,
            [CliArg("scene_light", "UI models are lit by the scene's lights, ambient and fog")] bool sceneLight = false,
            [CliArg("light_layers", "Rendering layers keep the world's lights off the UI models, which get a light of their own")] bool lightLayers = false,
            [CliArg("ui_ambient", "UI models use their own ambient light and no fog instead of the scene's")] bool uiAmbient = false,
            [CliArg("per_camera", "The world camera lights models from the scene and the UI camera does not, whatever scene_light says")] bool perCamera = false,
            [CliArg("world_models", "The table's knots, with the same materials, also stand in the world")] bool worldModels = false,
            [CliArg("ui_light_color", "With per_camera, the UI's light as #rrggbb; empty for the default")] string uiLightColor = "",
            [CliArg("ui_light_ambient", "With per_camera, the UI's ambient as #rrggbb; empty for the default")] string uiLightAmbient = "",
            [CliArg("ui_light_dir", "With per_camera, the direction towards the UI's light as x,y,z; empty for the default")] string uiLightDir = "")
        {
            World.Apply(new WorldSettings
            {
                Enabled = enabled, Perspective = perspective, Fov = fov, Clutter = Math.Max(0, clutter),
                Speed = speed, Slab = slab, Flyers = flyers, Glass = glass, Sway = sway,
                UiCamera = Parse<UiCamera>(uiCamera), Post = post, UiPost = uiPost, UiRenderer = uiRenderer,
                Sun = sun, Ambient = ambient, Fog = fog, Bolt = bolt, SceneLight = sceneLight, LightLayers = lightLayers, UiAmbient = uiAmbient,
                PerCamera = perCamera, WorldModels = worldModels,
                UiLightColor = ParseColor(uiLightColor), UiLightAmbient = ParseColor(uiLightAmbient),
                UiLightDirection = ParseDirection(uiLightDir),
            });
            return DescribeWorld();
        }

        [CliCommand("presentiment.world", "stats", "The world's settings, and averages since the last set or reset.")]
        public static object WorldStats()
        {
            var result = Runner.Stats.Snapshot();
            foreach (var pair in DescribeWorld()) result[pair.Key] = pair.Value;
            return result;
        }

        [CliCommand("presentiment.particles", "set", "Show particles that follow the pointer, or take them down (enabled false).")]
        public static object SetParticles(
            [CliArg("enabled", "Whether the particles are there")] bool enabled = true,
            [CliArg("density", "Particles per 100 canvas units the pointer travels")] float density = 20f,
            [CliArg("idle", "Particles per second while the pointer is still")] float idle = 30f,
            [CliArg("size", "Particle size in canvas units")] float size = 40f,
            [CliArg("lifetime", "Seconds a particle lives")] float lifetime = 0.9f,
            [CliArg("burst", "Particles in the burst when pressed")] int burst = 40,
            [CliArg("demo", "A virtual pointer circles the screen, for when there is no real one")] bool demo = false,
            [CliArg("mode", "Unity (a ParticleSystem) or Canvas (quads in a UI graphic)")] string mode = "Unity")
        {
            Particles.Configure(enabled, density, idle, size, lifetime, burst, demo, Parse<ParticleMode>(mode));
            return DescribeParticles();
        }

        [CliCommand("presentiment.particles", "burst", "A burst at a position: 0,0 is bottom left, 1,1 top right.")]
        public static object ParticleBurst(
            [CliArg("x", "0 to 1")] float x = 0.5f,
            [CliArg("y", "0 to 1")] float y = 0.5f)
        {
            Particles.BurstAtViewport(new UnityEngine.Vector2(x, y));
            return DescribeParticles();
        }

        [CliCommand("presentiment.particles", "stats", "The particles' settings, and averages since the last set or reset.")]
        public static object ParticleStats()
        {
            var result = Runner.Stats.Snapshot();
            foreach (var pair in DescribeParticles()) result[pair.Key] = pair.Value;
            return result;
        }

        private static PointerParticles Particles => PointerParticles.Instance != null
            ? PointerParticles.Instance
            : throw new InvalidOperationException("The stress scene isn't running (Assets/Scenes/Stress.unity).");

        private static System.Collections.Generic.Dictionary<string, object> DescribeParticles() => new()
        {
            ["showing"] = Particles.Showing,
            ["alive"] = Particles.Alive,
            ["density"] = Particles.Density,
            ["idle"] = Particles.Idle,
            ["size"] = Particles.Size,
            ["lifetime"] = Particles.Lifetime,
            ["burst"] = Particles.Burst,
            ["demo"] = Particles.Demo,
            ["mode"] = Particles.Mode.ToString(),
        };

        private static WorldRunner World => WorldRunner.Instance != null
            ? WorldRunner.Instance
            : throw new InvalidOperationException("The stress scene isn't running (Assets/Scenes/Stress.unity).");

        private static System.Collections.Generic.Dictionary<string, object> DescribeWorld()
        {
            var s = World.Settings;
            return new()
            {
                ["showing"] = World.Showing,
                ["perspective"] = s.Perspective,
                ["fov"] = s.Fov,
                ["clutter"] = s.Clutter,
                ["speed"] = s.Speed,
                ["slab"] = s.Slab,
                ["flyers"] = s.Flyers,
                ["glass"] = s.Glass,
                ["sway"] = s.Sway,
                ["ui_camera"] = s.UiCamera.ToString(),
                ["post"] = s.Post,
                ["ui_post"] = s.UiPost,
                ["ui_renderer"] = s.UiRenderer,
                ["sun"] = s.Sun,
                ["ambient"] = s.Ambient,
                ["fog"] = s.Fog,
                ["bolt"] = s.Bolt,
                ["scene_light"] = s.SceneLight,
                ["light_layers"] = s.LightLayers,
                ["ui_ambient"] = s.UiAmbient,
                ["per_camera"] = s.PerCamera,
                ["world_models"] = s.WorldModels,
            };
        }

        private static UnityEngine.Color? ParseColor(string value) =>
            string.IsNullOrEmpty(value) ? null
            : UnityEngine.ColorUtility.TryParseHtmlString(value, out var color) ? color
            : throw new ArgumentException($"Not a colour: '{value}'.");

        private static UnityEngine.Vector3? ParseDirection(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            var parts = value.Split(',');
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            return parts.Length == 3
                ? new UnityEngine.Vector3(float.Parse(parts[0], culture), float.Parse(parts[1], culture), float.Parse(parts[2], culture))
                : throw new ArgumentException($"Not an x,y,z direction: '{value}'.");
        }

        private static T Parse<T>(string value) where T : struct, Enum =>
            Enum.TryParse(value, true, out T parsed) && Enum.IsDefined(typeof(T), parsed)
                ? parsed
                : throw new ArgumentException($"Unknown {typeof(T).Name} '{value}'.");

        internal static float Hull(float width) => UnityEngine.Mathf.Clamp(width, 0f, 0.03f);

        private static TableRunner Table => TableRunner.Instance != null
            ? TableRunner.Instance
            : throw new InvalidOperationException("The stress scene isn't running (Assets/Scenes/Stress.unity).");

        private static void ApplyTransition(TransitionRunner t, string kind, float duration, float softness,
            float gap, float angle, string center, bool smooth, bool loop, float pause)
        {
            var xy = center.Split(',');
            if (xy.Length != 2 || !float.TryParse(xy[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
                || !float.TryParse(xy[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y))
                throw new ArgumentException($"Expected 'x,y' for the center, not '{center}'.");
            t.Kind = Parse<TransitionKind>(kind);
            t.Duration = duration;
            t.Softness = softness;
            t.Gap = gap;
            t.Angle = angle;
            t.Center = new UnityEngine.Vector2(x, y);
            t.Smooth = smooth;
            t.Loop = loop;
            t.Pause = pause;
        }

        private static System.Collections.Generic.Dictionary<string, object> DescribeTransition()
        {
            var t = TransitionRunner.Ensure();
            return new()
            {
                ["showing"] = t.Showing,
                ["kind"] = t.Kind.ToString(),
                ["state"] = t.State.ToString(),
                ["progress"] = t.Progress,
                ["world"] = t.Current,
                ["cameras_drawing"] = t.CamerasDrawing,
                ["duration"] = t.Duration,
                ["softness"] = t.Softness,
                ["gap"] = t.Gap,
                ["angle"] = t.Angle,
                ["loop"] = t.Loop,
                ["smooth"] = t.Smooth,
                ["objects"] = t.Objects,
                ["screen_camera"] = t.ScreenCamera,
                ["lean"] = t.Lean,
                ["letterbox"] = t.Letterbox,
                ["fill"] = t.Fill,
                ["fill_cost"] = t.FillCost,
                ["letterbox_mode"] = t.LetterboxMode.ToString(),
                ["screen"] = $"{UnityEngine.Screen.width}x{UnityEngine.Screen.height}",
            };
        }

        private static System.Collections.Generic.Dictionary<string, object> DescribeTable()
        {
            var (bound, loaded) = Table.Models;
            return new()
            {
                ["showing"] = Table.Showing,
                ["approach"] = Table.Approach.ToString(),
                ["mask"] = Table.Mask.ToString(),
                ["content"] = Table.Content.ToString(),
                ["outline"] = Table.Outline.ToString(),
                ["outline_width"] = Table.OutlineWidth,
                ["cell_clip"] = Table.ClipCells,
                ["cell_shape"] = Table.Shape.ToString(),
                ["frames"] = Table.Frames,
                ["dither"] = Table.Dither,
                ["rows"] = Table.Rows,
                ["bound"] = bound,
                ["loaded"] = loaded,
                ["animate"] = Table.Animate,
                ["scroll_speed"] = Table.AutoScroll,
                ["position"] = Table.Position,
                ["screen"] = $"{UnityEngine.Screen.width}x{UnityEngine.Screen.height}",
            };
        }

        private static StressRunner Runner => StressRunner.Instance != null
            ? StressRunner.Instance
            : throw new InvalidOperationException("The stress scene isn't running (Assets/Scenes/Stress.unity).");

        private static System.Collections.Generic.Dictionary<string, object> Describe() => new()
        {
            ["approach"] = Runner.Approach.ToString(),
            ["content"] = Runner.Content.ToString(),
            ["outline"] = Runner.Outline.ToString(),
            ["outline_width"] = Runner.OutlineWidth,
            ["count"] = Runner.Count,
            ["loaded"] = Runner.Loaded,
            ["animate"] = Runner.Animate,
            ["screen"] = $"{UnityEngine.Screen.width}x{UnityEngine.Screen.height}",
        };
    }
}
