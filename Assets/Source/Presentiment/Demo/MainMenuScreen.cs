using Heartwood;
using UnityEngine;
using UnityEngine.UI;

namespace Presentiment
{
    public class MainMenuScreen : Heartwood.UI.Screen
    {
        protected override string Address => null;
        protected override bool BuildsOwnRoot => true;

        protected override GameObject BuildRoot(Transform parent)
        {
            var root = DemoUI.Root("MainMenu", parent);
            root.gameObject.AddComponent<Image>().color = new Color(0.10f, 0.11f, 0.15f);

            var middle = new Vector2(0.5f, 0.5f);
            var box = new Vector2(600f, 115f);
            DemoUI.Text(root, "Title", 90f, middle, new Vector2(0f, 400f), new Vector2(900f, 140f)).text =
                "Presentiment";
            DemoUI.AddButton(root, "Model grid", middle, new Vector2(0f, 260f), box,
                () => DemoControls.Grid());
            DemoUI.AddButton(root, "Scrolling table", middle, new Vector2(0f, 130f), box,
                () => DemoControls.Table());
            var half = new Vector2(500f, 115f);
            DemoUI.AddButton(root, "Transitions", middle, new Vector2(-265f, 0f), half,
                () => DemoControls.Transitions());
            DemoUI.AddButton(root, "Teapot looks", middle, new Vector2(265f, 0f), half,
                () => DemoControls.Look(Look.Realistic));
            DemoUI.AddButton(root, "Blur", middle, new Vector2(-265f, -130f), half,
                () => DemoControls.Blur());
            DemoUI.AddButton(root, "Depth of field", middle, new Vector2(265f, -130f), half,
                () => DemoControls.Lens(LensEffect.DepthOfField));
            DemoUI.AddButton(root, "Tilt shift", middle, new Vector2(-265f, -260f), half,
                () => DemoControls.Lens(LensEffect.TiltShift));
            DemoUI.AddButton(root, "Fake tilt shift", middle, new Vector2(265f, -260f), half,
                () => DemoControls.Lens(LensEffect.FakeTiltShift));
            DemoUI.AddButton(root, "Bokeh lights", middle, new Vector2(CheatAccess.Available ? -265f : 0f, -390f), half,
                DemoControls.Bokeh);
            if (CheatAccess.Available)
                DemoUI.AddButton(root, "Cheats", middle, new Vector2(265f, -390f), half, CheatAccess.Open);
            return root.gameObject;
        }
    }
}
