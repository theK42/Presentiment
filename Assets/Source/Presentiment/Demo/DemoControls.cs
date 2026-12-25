using Heartwood.Rendering;

namespace Presentiment
{
    // Changes one thing about a demo and keeps the rest, for the buttons and cheats.
    public static class DemoControls
    {
        public static bool GridShowing =>
            StressRunner.Instance != null && StressRunner.Instance.Active && !TableShowing && !TransitionsShowing && !BlurShowing && !LensShowing && !LookShowing;

        public static bool LookShowing => LookRunner.Instance != null && LookRunner.Instance.Showing;

        public static bool LensShowing => LensRunner.Instance != null && LensRunner.Instance.Showing;

        public static bool BlurShowing => BlurRunner.Instance != null && BlurRunner.Instance.Showing;

        public static bool TransitionsShowing => TransitionRunner.Instance != null && TransitionRunner.Instance.Showing;

        public static bool TableShowing => TableRunner.Instance != null && TableRunner.Instance.Showing;

        public static void Grid(Approach? approach = null, int? count = null, bool? animate = null)
        {
            var grid = StressRunner.Instance;
            var showing = GridShowing;
            grid.Configure(
                approach ?? (showing ? grid.Approach : Approach.RenderTexture),
                count ?? (showing ? grid.Count : 9),
                animate ?? grid.Animate);
        }

        public static void Table(Approach? approach = null, MaskMode? mask = null, int? rows = null,
            bool? animate = null, float? scrollSpeed = null, float? softness = null)
        {
            var table = TableRunner.Instance;
            var showing = TableShowing;
            table.Configure(
                approach ?? (showing ? table.Approach : Approach.CameraCanvas),
                mask ?? (showing ? table.Mask : MaskMode.Hard),
                rows ?? (showing ? table.Rows : 30),
                animate ?? table.Animate,
                scrollSpeed ?? (showing ? table.AutoScroll : 0f),
                softness ?? table.Softness);
        }

        // Two 3D worlds, going back and forth between them.
        public static void Transitions(bool loop = true)
        {
            var transitions = TransitionRunner.Ensure();
            transitions.Loop = loop;
            transitions.Begin();
        }

        // A 3D world blurred behind UI, with one thing about it changed.
        public static void Blur(System.Action<BlurSettings> change = null)
        {
            var blur = BlurRunner.Ensure();
            var settings = blur.Settings.Clone();
            change?.Invoke(settings);
            blur.Apply(settings);
        }

        // An effect from its own defaults.
        public static void Lens(LensEffect effect) => LensRunner.Ensure().Apply(LensSettings.For(effect));

        // Lights at night, out of focus.
        public static void Bokeh() => LensRunner.Ensure().Apply(LensSettings.Bokeh);

        // A lens effect over a 3D world, with one thing about it changed.
        public static void Lens(System.Action<LensSettings> change)
        {
            var lens = LensRunner.Ensure();
            var settings = lens.Settings.Clone();
            change?.Invoke(settings);
            lens.Apply(settings);
        }

        // A look with its own outline, keeping where the turntable is and which model is on it.
        public static void Look(Look look)
        {
            var runner = LookRunner.Ensure();
            var settings = LookSettings.For(look);
            settings.Shape = runner.Showing ? runner.Settings.Shape : LookShape.Baked;
            settings.Speed = runner.Settings.Speed;
            runner.Apply(settings);
        }

        // The teapot, with one thing about it changed.
        public static void Look(System.Action<LookSettings> change)
        {
            var runner = LookRunner.Ensure();
            var settings = runner.Settings.Clone();
            change?.Invoke(settings);
            runner.Apply(settings);
        }

        public static void NextApproach()
        {
            if (LookShowing)
            {
                Look((Look)(((int)LookRunner.Instance.Settings.Look + 1) % 4));
                return;
            }

            if (LensShowing)
            {
                Lens(s => s.Method = (LensMethod)(((int)s.Method + 1) % 6));
                return;
            }

            if (BlurShowing)
            {
                Blur(s => s.Algorithm = (BlurAlgorithm)(((int)s.Algorithm + 1) % 3));
                return;
            }

            if (TransitionsShowing)
            {
                TransitionRunner.Instance.NextKind();
                return;
            }

            if (TableShowing)
            {
                Table(approach: TableRunner.Instance.Approach == Approach.CameraCanvas
                    ? Approach.RenderTexture
                    : Approach.CameraCanvas);
                return;
            }

            Grid(approach: StressRunner.Instance.Approach switch
            {
                Approach.RenderTexture => Approach.CameraCanvas,
                Approach.CameraCanvas when StressRunner.Instance.Content == GridContent.Knot => Approach.CanvasRenderer,
                _ => Approach.RenderTexture,
            });
        }
    }
}
