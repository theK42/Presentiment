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
            var box = new Vector2(600f, 140f);
            DemoUI.Text(root, "Title", 90f, middle, new Vector2(0f, 300f), new Vector2(900f, 140f)).text =
                "Presentiment";
            DemoUI.AddButton(root, "Model grid", middle, new Vector2(0f, 150f), box,
                () => DemoControls.Grid());
            DemoUI.AddButton(root, "Scrolling table", middle, new Vector2(0f, 0f), box,
                () => DemoControls.Table());
            DemoUI.AddButton(root, "Transitions", middle, new Vector2(0f, -150f), box,
                () => DemoControls.Transitions());
            if (CheatAccess.Available)
                DemoUI.AddButton(root, "Cheats", middle, new Vector2(0f, -300f), box, CheatAccess.Open);
            return root.gameObject;
        }
    }
}
