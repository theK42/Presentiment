using System;
using Heartwood.Cheats;
using UnityEngine;

namespace Presentiment
{
    internal static class DemoCheats
    {
        private static readonly int[] Counts = { 1, 4, 9, 16, 36, 64, 100, 256 };
        private static readonly int[] Rows = { 10, 30, 100, 300 };
        private static readonly float[] Speeds = { 0f, 100f, 300f, 1000f };
        private static readonly float[] Softness = { 20f, 80f, 200f };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        private static void Register()
        {
            CheatSystem.Add(Build);
            CheatSystem.AddInfo(() =>
                $"{Application.platform}, {Screen.width}x{Screen.height}, version {Application.version}");
        }

        private static void Build(CheatMenu menu)
        {
            var runner = StressRunner.Instance;
            var table = TableRunner.Instance;
            if (runner == null || table == null) return; // not the stress scene

            var world = WorldRunner.Instance;
            if (world != null)
                menu.Category("World", w =>
                {
                    w.Toggle("3D world", () => world.Showing, v =>
                    {
                        var o = world.Settings.Clone();
                        o.Enabled = v;
                        world.Apply(o);
                    });
                    w.Toggle("Perspective", () => world.Settings.Perspective, v => Edit(world, o => o.Perspective = v));
                    w.Choose("Field of view", new[] { 30f, 45f, 60f, 90f }, f => Edit(world, o => o.Fov = f));
                    w.Choose("Clutter", new[] { 0, 20, 60, 150 }, n => Edit(world, o => o.Clutter = n));
                    w.Choose("Speed", new[] { 0f, 0.5f, 1f, 3f }, f => Edit(world, o => o.Speed = f));
                    w.Toggle("Slab", () => world.Settings.Slab, v => Edit(world, o => o.Slab = v));
                    w.Toggle("Flyers", () => world.Settings.Flyers, v => Edit(world, o => o.Flyers = v));
                    w.Toggle("Glass", () => world.Settings.Glass, v => Edit(world, o => o.Glass = v));
                    w.Choose("UI camera", (UiCamera[])Enum.GetValues(typeof(UiCamera)),
                        c => Edit(world, o => o.UiCamera = c));
                    w.Toggle("Sway", () => world.Settings.Sway, v => Edit(world, o => o.Sway = v));
                });

            var particles = PointerParticles.Instance;
            if (particles != null)
                menu.Category("Particles", p =>
                {
                    p.Toggle("Pointer particles", () => particles.Showing, v => SetParticles(particles, enabled: v));
                    p.Choose("Mode", (ParticleMode[])Enum.GetValues(typeof(ParticleMode)),
                        m => SetParticles(particles, mode: m));
                    p.Choose("Density", new[] { 5f, 20f, 60f, 200f }, d => SetParticles(particles, density: d));
                    p.Choose("Idle rate", new[] { 0f, 30f, 120f, 500f }, i => SetParticles(particles, idle: i));
                    p.Choose("Size", new[] { 15f, 40f, 90f, 200f }, z => SetParticles(particles, size: z));
                    p.Choose("Lifetime", new[] { 0.3f, 0.9f, 2f, 5f }, l => SetParticles(particles, lifetime: l));
                    p.Choose("Burst", new[] { 0, 40, 200, 1000 }, b => SetParticles(particles, burst: b));
                    p.Toggle("Demo pointer", () => particles.Demo, v => SetParticles(particles, demo: v));
                });

            if (DemoControls.GridShowing)
                menu.Category("Grid", grid =>
                {
                    grid.Choose("Approach",
                        new[] { Approach.RenderTexture, Approach.CameraCanvas, Approach.CanvasRenderer },
                        a => DemoControls.Grid(approach: a));
                    grid.Choose("Count", Counts, n => DemoControls.Grid(count: n));
                    grid.Toggle("Spin", () => runner.Animate, v => DemoControls.Grid(animate: v));
                });

            if (DemoControls.TableShowing)
                menu.Category("Table", t =>
                {
                    t.Choose("Approach", new[] { Approach.CameraCanvas, Approach.RenderTexture },
                        a => DemoControls.Table(approach: a));
                    t.Choose("Mask", (MaskMode[])Enum.GetValues(typeof(MaskMode)),
                        m => DemoControls.Table(mask: m));
                    t.Choose("Rows", Rows, n => DemoControls.Table(rows: n));
                    t.Toggle("Spin", () => table.Animate, v => DemoControls.Table(animate: v));
                    t.Toggle("Busts", () => table.Content == TableContent.Bust, v =>
                    {
                        table.Content = v ? TableContent.Bust : TableContent.Knot;
                        DemoControls.Table();
                    });
                    t.Toggle("Round cells", () => table.Shape == CellShape.Circle, v =>
                    {
                        table.Shape = v ? CellShape.Circle : CellShape.Rect;
                        DemoControls.Table();
                    });
                    t.Toggle("Dither fade", () => table.Dither, v =>
                    {
                        table.Dither = v;
                        DemoControls.Table();
                    });
                    t.Toggle("Frames", () => table.Frames, v =>
                    {
                        table.Frames = v;
                        DemoControls.Table();
                    });
                    t.Toggle("Cell clip", () => table.ClipCells, v =>
                    {
                        table.ClipCells = v;
                        DemoControls.Table();
                    });
                    t.Choose("Scroll speed", Speeds, s => table.AutoScroll = s);
                    t.Choose("Softness", Softness, s => DemoControls.Table(softness: s));
                    t.Category("Scroll to", to =>
                    {
                        to.Cheat("Top", () => Jump(table, 1f));
                        to.Cheat("Middle", () => Jump(table, 0.5f));
                        to.Cheat("Bottom", () => Jump(table, 0f));
                    });
                });

            if (DemoControls.TransitionsShowing)
            {
                var tr = TransitionRunner.Instance;
                menu.Category("Transition", t =>
                {
                    t.Choose("Kind", (TransitionKind[])Enum.GetValues(typeof(TransitionKind)), k =>
                    {
                        tr.Kind = k;
                        tr.Play();
                    });
                    t.Cheat("Play", tr.Play);
                    t.Toggle("Loop", () => tr.Loop, v => tr.Loop = v);
                    t.Choose("Duration", new[] { 0.3f, 0.6f, 1.2f, 2.5f, 6f }, d => tr.Duration = d);
                    t.Toggle("Smooth", () => tr.Smooth, v => tr.Smooth = v);
                    t.Choose("Softness", new[] { 0f, 0.03f, 0.1f, 0.3f }, s => tr.Softness = s);
                    t.Choose("Wipe gap", new[] { 0f, 0.02f, 0.08f, 0.25f }, g => tr.Gap = g);
                    t.Choose("Wipe angle", new[] { 0f, 30f, 45f, 90f, 135f }, a => tr.Angle = a);
                    t.Choose("Objects per world", new[] { 10, 80, 300, 1000 }, n =>
                    {
                        tr.Objects = n;
                        tr.Begin();
                    });
                    t.Choose("Letterbox", new[] { 0f, 1f, 1.33f, 2.4f }, a =>
                    {
                        tr.Letterbox = a;
                        tr.Begin();
                    });
                    t.Choose("Letterbox mode", (LetterboxMode[])Enum.GetValues(typeof(LetterboxMode)), m =>
                    {
                        tr.LetterboxMode = m;
                        tr.Begin();
                    });
                    t.Category("Hold at", hold =>
                    {
                        foreach (var at in new[] { 0.25f, 0.5f, 0.75f })
                            hold.Cheat($"{at:0%}", () => tr.Scrub(at));
                        hold.Cheat("Back to rest", () => tr.Show(tr.Current));
                    });
                });
            }

            if (runner.Active)
            {
                menu.Cheat("Reset stats", runner.Stats.ResetStats);
                menu.Toggle("Readout", () => DemoHudScreen.ShowReadout, v => DemoHudScreen.ShowReadout = v);
                menu.Cheat("Main menu", runner.Stop);
            }

            if (!DemoControls.GridShowing) menu.Cheat("Show grid", () => DemoControls.Grid());
            if (!DemoControls.TableShowing) menu.Cheat("Show table", () => DemoControls.Table());
            if (!DemoControls.TransitionsShowing) menu.Cheat("Show transitions", () => DemoControls.Transitions());

            menu.Category("Test", test =>
            {
                test.Cheat("Throw an exception", () => throw new Exception("Thrown from the cheat menu."),
                    keepOpen: true);
            });
        }

        // Changes one thing about the world, starting it from the defaults if it isn't there yet.
        private static void Edit(WorldRunner world, Action<WorldSettings> change)
        {
            var settings = world.Settings.Clone();
            settings.Enabled = true;
            change(settings);
            world.Apply(settings);
        }

        // Changes one thing about the particles and keeps the rest; any change turns them on.
        private static void SetParticles(PointerParticles p, bool? enabled = null, float? density = null,
            float? idle = null, float? size = null, float? lifetime = null, int? burst = null, bool? demo = null,
            ParticleMode? mode = null) =>
            p.Configure(enabled ?? true, density ?? p.Density, idle ?? p.Idle, size ?? p.Size,
                lifetime ?? p.Lifetime, burst ?? p.Burst, demo ?? p.Demo, mode ?? p.Mode);

        private static void Jump(TableRunner table, float position)
        {
            table.AutoScroll = 0f;
            table.Position = position;
        }
    }
}
