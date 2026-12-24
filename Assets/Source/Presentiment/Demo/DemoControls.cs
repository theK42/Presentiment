namespace Presentiment
{
    // Changes one thing about a demo and keeps the rest, for the buttons and cheats.
    public static class DemoControls
    {
        public static bool GridShowing =>
            StressRunner.Instance != null && StressRunner.Instance.Active && !TableShowing && !TransitionsShowing;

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

        public static void NextApproach()
        {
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
                Approach.CameraCanvas => Approach.CanvasRenderer,
                _ => Approach.RenderTexture,
            });
        }
    }
}
