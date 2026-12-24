using Heartwood;
using Heartwood.UI;
using UnityEngine;

namespace Presentiment
{
    // Shows the main menu or the demo HUD to match the runners, however they were driven:
    // buttons, cheats or the CLI.
    public class DemoFlow : MonoBehaviour
    {
        private Heartwood.UI.Screen _current;
        private bool _switching;

        public static void Install()
        {
            var go = new GameObject(nameof(DemoFlow), typeof(DemoFlow));
            DontDestroyOnLoad(go);
        }

        private void Update()
        {
            var runner = StressRunner.Instance;
            if (_switching || runner == null) return;

            var demo = runner.Active;
            if (demo ? _current is DemoHudScreen : _current is MainMenuScreen) return;

            Core.FireAndForget(SwitchAsync(demo ? new DemoHudScreen() : new MainMenuScreen()));
        }

        private async System.Threading.Tasks.Task SwitchAsync(Heartwood.UI.Screen next)
        {
            _switching = true;
            await ScreenManager.Instance.PushScreenAsync(next);
            if (_current != null) ScreenManager.Instance.Remove(_current);
            _current = next;
            _switching = false;
        }
    }
}
