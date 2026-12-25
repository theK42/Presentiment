using TMPro;
using UnityEngine;

namespace Presentiment
{
    // Refreshes the HUD's text twice a second.
    public class DemoHudReadout : MonoBehaviour
    {
        private TMP_Text _approach;
        private TMP_Text _readout;
        private float _wait;

        public void Bind(TMP_Text approach, TMP_Text readout)
        {
            _approach = approach;
            _readout = readout;
        }

        private void Update()
        {
            _readout.enabled = DemoHudScreen.ShowReadout;
            _wait -= Time.unscaledDeltaTime;
            var grid = StressRunner.Instance;
            if (_wait > 0f || grid == null) return;
            _wait = 0.5f;

            var transitions = DemoControls.TransitionsShowing ? TransitionRunner.Instance : null;
            var table = DemoControls.TableShowing ? TableRunner.Instance : null;
            var blur = DemoControls.BlurShowing ? BlurRunner.Instance : null;
            var lens = DemoControls.LensShowing ? LensRunner.Instance : null;
            var look = DemoControls.LookShowing ? LookRunner.Instance : null;
            _approach.text = look != null
                ? look.Settings.Look.ToString()
                : lens != null
                ? lens.Settings.Method.ToString()
                : blur != null
                ? blur.Settings.Algorithm.ToString()
                : transitions != null
                ? transitions.Kind.ToString()
                : (table != null ? table.Approach : grid.Approach).ToString();
            if (!DemoHudScreen.ShowReadout) return;

            var stats = grid.Stats.Snapshot();
            var what = look != null
                ? $"{look.Settings.Shape}, {look.Triangles} triangles, outline {look.Settings.Outline}"
                : lens != null
                ? $"{lens.Settings.Effect}, {lens.Cost.Passes} passes, {lens.Cost.Samples / 1e6:0.0}M samples" +
                  (lens.Settings.Lights > 0 ? $", lights {lens.LightCost.Pixels / 1e6:0.0}M pixels" : "")
                : blur != null
                ? $"{blur.Settings.View}, " + (blur.Settings.Frozen ? "frozen" : $"{blur.Cost.Passes} passes, {blur.Cost.Samples / 1e6:0.0}M samples")
                : transitions != null
                ? $"{transitions.CamerasDrawing} world{(transitions.CamerasDrawing == 1 ? "" : "s")} drawing, {transitions.State}"
                : table != null
                ? $"{table.Rows} rows, {table.Mask} mask"
                : $"{grid.Loaded}/{grid.Count} models";
            _readout.text = stats.TryGetValue("frameMs", out var ms)
                ? $"{what}\n{(double)ms:0.0} ms ({1000.0 / (double)ms:0} fps)"
                : what;
        }
    }
}
