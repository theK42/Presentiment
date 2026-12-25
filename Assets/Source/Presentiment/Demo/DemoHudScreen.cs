using Heartwood;
using UnityEngine;

namespace Presentiment
{
    // Over a running demo: back, switch approach, cheats and a statistics readout. Only the
    // buttons take input, so the table underneath still scrolls.
    public class DemoHudScreen : Heartwood.UI.Screen
    {
        // Off for measurements the readout's own cost would disturb.
        public static bool ShowReadout = true;

        protected override string Address => null;
        protected override bool BuildsOwnRoot => true;

        protected override GameObject BuildRoot(Transform parent)
        {
            var root = DemoUI.Root("DemoHud", parent);
            var topLeft = new Vector2(0f, 1f);
            var box = new Vector2(280f, 100f);
            DemoUI.AddButton(root, "Back", topLeft, new Vector2(20f, -20f), box,
                () => StressRunner.Instance.Stop());
            var approach = DemoUI.AddButton(root, "Approach", topLeft, new Vector2(320f, -20f),
                new Vector2(460f, 100f), DemoControls.NextApproach);
            if (CheatAccess.Available)
                DemoUI.AddButton(root, "Cheats", new Vector2(1f, 1f), new Vector2(-20f, -20f), box,
                    CheatAccess.Open);

            var readout = DemoUI.Text(root, "Readout", 32f, Vector2.zero, new Vector2(20f, 20f),
                new Vector2(760f, 90f));
            readout.alignment = TMPro.TextAlignmentOptions.BottomLeft;
            root.gameObject.AddComponent<DemoHudReadout>().Bind(approach, readout);
            return root.gameObject;
        }
    }
}
