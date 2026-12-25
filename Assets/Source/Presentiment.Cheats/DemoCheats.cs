using System;
using Heartwood.Cheats;
using Heartwood.Rendering;
using UnityEngine;

namespace Presentiment
{
    internal static class DemoCheats
    {
        private static readonly int[] Counts = { 1, 4, 9, 16, 36, 64, 100, 256 };
        private static readonly int[] Rows = { 10, 30, 100, 300 };
        private static readonly float[] Speeds = { 0f, 100f, 300f, 1000f };
        private static readonly float[] Widths = { 0.002f, 0.003f, 0.004f, 0.006f };
        private static readonly float[] Hulls = { 0f, 0.002f, 0.003f, 0.005f };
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
                    grid.Toggle("Teapots", () => runner.Content == GridContent.Teapot, v =>
                    {
                        runner.Content = v ? GridContent.Teapot : GridContent.Knot;
                        DemoControls.Grid();
                    });
                    grid.Choose("Teapot outline", (Outline[])Enum.GetValues(typeof(Outline)), k =>
                    {
                        runner.Outline = k;
                        DemoControls.Grid();
                    });
                    grid.Choose("Teapot outline width", Widths, w =>
                    {
                        runner.OutlineWidth = w;
                        DemoControls.Grid();
                    });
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
                    t.Toggle("Teapots", () => table.Content == TableContent.Teapot, v =>
                    {
                        table.Content = v ? TableContent.Teapot : TableContent.Knot;
                        DemoControls.Table();
                    });
                    t.Choose("Teapot outline", (Outline[])Enum.GetValues(typeof(Outline)), k =>
                    {
                        table.Outline = k;
                        DemoControls.Table();
                    });
                    t.Choose("Teapot outline width", Widths, w =>
                    {
                        table.OutlineWidth = w;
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

            if (DemoControls.BlurShowing)
            {
                var blur = BlurRunner.Instance;
                menu.Category("Blur", b =>
                {
                    b.Choose("Algorithm", (BlurAlgorithm[])Enum.GetValues(typeof(BlurAlgorithm)),
                        a => DemoControls.Blur(s => s.Algorithm = a));
                    b.Choose("View", (BlurView[])Enum.GetValues(typeof(BlurView)),
                        v => DemoControls.Blur(s => s.View = v));
                    b.Choose("Radius", new[] { 0.002f, 0.005f, 0.015f, 0.04f, 0.1f },
                        r => DemoControls.Blur(s => s.Radius = r));
                    b.Choose("Downsample", new[] { 1, 2, 4 }, d => DemoControls.Blur(s => s.Downsample = d));
                    b.Toggle("Frozen", () => blur.Settings.Frozen, v => DemoControls.Blur(s => s.Frozen = v));
                    b.Cheat("Open popup", blur.Open);
                    b.Choose("Interval", new[] { 1, 2, 3, 4 }, n => DemoControls.Blur(s => s.Interval = n));
                    b.Choose("Scene scale", new[] { 0.25f, 0.5f, 0.75f, 1f }, z => DemoControls.Blur(s => s.SceneScale = z));
                    b.Choose("Panel size", new[] { 0.25f, 0.5f, 0.75f, 1f }, z => DemoControls.Blur(s => s.PanelSize = z));
                    b.Toggle("Crop to panel", () => blur.Settings.Crop, v => DemoControls.Blur(s => s.Crop = v));
                    b.Toggle("Drift", () => blur.Settings.Drift, v => DemoControls.Blur(s => s.Drift = v));
                    b.Toggle("Teapots", () => blur.Settings.Teapots, v => DemoControls.Blur(s => s.Teapots = v));
                    b.Choose("Teapot hull outline", Hulls, w => DemoControls.Blur(s => s.Hull = w));
                    b.Toggle("Night world", () => blur.Settings.World == 1, v => DemoControls.Blur(s => s.World = v ? 1 : 0));
                    b.Cheat("Run sweep", () => BlurSweep.Ensure().Run());
                });
            }

            if (DemoControls.LensShowing)
            {
                var lens = LensRunner.Instance;
                menu.Category("Lens", l =>
                {
                    l.Choose("Effect", (LensEffect[])Enum.GetValues(typeof(LensEffect)), e => DemoControls.Lens(e));
                    l.Choose("Method", (LensMethod[])Enum.GetValues(typeof(LensMethod)),
                        m => DemoControls.Lens(s => s.Method = m));
                    l.Choose("Radius", new[] { 0.004f, 0.008f, 0.012f, 0.02f, 0.04f },
                        r => DemoControls.Lens(s => s.Radius = r));
                    if (lens.Settings.Effect == LensEffect.FakeTiltShift)
                    {
                        l.Choose("Focus height", new[] { 0.2f, 0.35f, 0.45f, 0.6f, 0.8f },
                            y => DemoControls.Lens(s => s.Center = new Vector2(0.5f, y)));
                        l.Choose("Band", new[] { 0f, 0.12f, 0.25f, 0.5f }, b => DemoControls.Lens(s => s.Band = b));
                        l.Choose("Falloff", new[] { 0.1f, 0.2f, 0.35f, 0.7f }, f => DemoControls.Lens(s => s.Falloff = f));
                    }
                    else
                    {
                        l.Choose("Aperture", new[] { 0.1f, 0.25f, 0.5f, 0.8f, 1.5f }, a => DemoControls.Lens(s => s.Aperture = a));
                        // 0 is the middle of the world.
                        l.Choose("Focus distance", new[] { 0f, 6f, 10f, 20f, 30f, 45f }, f => DemoControls.Lens(s => s.Focus = f));
                        if (lens.Settings.Effect == LensEffect.TiltShift)
                            l.Choose("Tilt", new[] { -54f, -30f, 0f, 30f, 45f, 60f }, t => DemoControls.Lens(s => s.Tilt = t));
                        l.Choose("Taps", new[] { 16, 32, 48, 64 }, n => DemoControls.Lens(s => s.Taps = n));
                        l.Choose("MSAA", new[] { 1, 2, 4 }, n => DemoControls.Lens(s => s.Msaa = n));
                    }

                    l.Choose("Angle", new[] { -30f, -10f, 0f, 10f, 30f, 90f }, a => DemoControls.Lens(s => s.Angle = a));
                    l.Choose("Saturation", new[] { 1f, 1.2f, 1.35f, 1.6f }, c => DemoControls.Lens(s => s.Saturation = c));
                    l.Toggle("Glass", () => lens.Settings.Glass > 0, v => DemoControls.Lens(s => s.Glass = v ? 24 : 0));
                    l.Toggle("Particles", () => lens.Settings.Particles > 0, v => DemoControls.Lens(s => s.Particles = v ? 200 : 0));
                    l.Choose("Transparency", (LensTransparency[])Enum.GetValues(typeof(LensTransparency)),
                        t => DemoControls.Lens(s => s.Transparency = t));
                    l.Choose("Lights", new[] { 0, 50, 150, 500, 1500 }, n => DemoControls.Lens(s => s.Lights = n));
                    if (lens.Settings.Lights > 0)
                    {
                        l.Choose("Blades", new[] { 0, 5, 6, 7, 8 }, n => DemoControls.Lens(s => s.Blades = n));
                        l.Choose("Light brightness", new[] { 4f, 12f, 40f, 120f }, b => DemoControls.Lens(s => s.Brightness = b));
                        l.Choose("Looks for what hides lights", new[] { 0, 2, 3, 4, 6 }, n => DemoControls.Lens(s => s.Looks = n));
                        l.Toggle("Focus pull", () => lens.Settings.FocusPull, v => DemoControls.Lens(s => s.FocusPull = v));
                    }

                    l.Toggle("Show radius", () => lens.Settings.ShowRadius, v => DemoControls.Lens(s => s.ShowRadius = v));
                    l.Toggle("Miniature view", () => lens.Settings.Miniature, v => DemoControls.Lens(s => s.Miniature = v));
                    l.Toggle("Teapots", () => lens.Settings.Teapots, v => DemoControls.Lens(s => s.Teapots = v));
                    l.Choose("Teapot hull outline", Hulls, w => DemoControls.Lens(s => s.Hull = w));
                    l.Toggle("Night world", () => lens.Settings.World == 1, v => DemoControls.Lens(s => s.World = v ? 1 : 0));
                    l.Cheat("Run sweep", () => BlurSweep.Ensure().Run());
                });
            }

            if (DemoControls.LookShowing)
            {
                var look = LookRunner.Instance;
                menu.Category("Look", l =>
                {
                    l.Choose("Look", (Look[])Enum.GetValues(typeof(Look)), k => DemoControls.Look(k));
                    l.Choose("Shape", (LookShape[])Enum.GetValues(typeof(LookShape)), h => DemoControls.Look(s => s.Shape = h));
                    l.Choose("Outline", (Outline[])Enum.GetValues(typeof(Outline)), o => DemoControls.Look(s => s.Outline = o));
                    l.Choose("Outline width", new[] { 0.002f, 0.004f, 0.006f, 0.009f, 0.014f }, w => DemoControls.Look(s => s.Width = w));
                    l.Choose("Taper", new[] { 0f, 0.3f, 0.6f, 1f }, t => DemoControls.Look(s => s.Taper = t));
                    l.Choose("Wobble", new[] { 0f, 0.003f, 0.006f, 0.012f }, w => DemoControls.Look(s => s.Wobble = w));
                    l.Choose("Redraws a second", new[] { 0f, 3f, 6f, 12f }, r => DemoControls.Look(s => s.Redraw = r));
                    l.Toggle("Turn", () => look.Settings.Speed > 0f, v => DemoControls.Look(s =>
                    {
                        s.Angle = look.Turn;
                        s.Speed = v ? 20f : 0f;
                    }));
                    l.Choose("MSAA", new[] { 1, 2, 4 }, n => DemoControls.Look(s => s.Msaa = n));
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

            if (!DemoControls.BlurShowing) menu.Cheat("Show blur", () => DemoControls.Blur());

            if (!DemoControls.LensShowing)
            {
                menu.Cheat("Show depth of field", () => DemoControls.Lens(LensEffect.DepthOfField));
                menu.Cheat("Show bokeh lights", DemoControls.Bokeh);
                menu.Cheat("Show tilt shift", () => DemoControls.Lens(LensEffect.TiltShift));
                menu.Cheat("Show fake tilt shift", () => DemoControls.Lens(LensEffect.FakeTiltShift));
            }

            if (!DemoControls.LookShowing) menu.Cheat("Show teapot looks", () => DemoControls.Look(Look.Realistic));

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
