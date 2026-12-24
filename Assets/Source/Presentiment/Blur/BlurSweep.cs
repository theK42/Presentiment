using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Presentiment
{
    // Measures a fixed list of blurs and lens effects, one after another, and saves the results on the device, so
    // that a phone with nothing attached can be measured from its cheat menu.
    public class BlurSweep : MonoBehaviour
    {
        // Not gpuMs: with a blur it misses most of the frame (0.07 ms, when the blur alone took 1.5).
        private static readonly string[] Columns =
        {
            "frameMs", "blurGpuMs", "cpuMainMs", "cpuRenderMs", "renderTextureBytes",
        };

        public static BlurSweep Instance { get; private set; }

        public bool Running { get; private set; }
        public int Done { get; private set; }
        public int Total { get; private set; }
        public List<Dictionary<string, object>> Results { get; } = new();
        public static string FilePath => Path.Combine(Application.persistentDataPath, "blur-sweep.csv");

        public static BlurSweep Ensure() =>
            Instance != null ? Instance : StressRunner.Instance.gameObject.AddComponent<BlurSweep>();

        private void Awake() => Instance = this;

        // `only` takes just the cases with that in their names, and nothing is saved then.
        public void Run(float seconds = 1.5f, string only = "")
        {
            if (!Running) StartCoroutine(Measure(Mathf.Max(0.2f, seconds), only ?? ""));
        }

        private static List<(string, BlurSettings, LensSettings)> Cases()
        {
            var cases = new List<(string, BlurSettings, LensSettings)>();
            void Add(string name, BlurSettings settings) => cases.Add((name, settings, null));
            void Lens(LensEffect effect, LensMethod method, int taps = 48, LensTransparency? transparency = null)
            {
                var settings = LensSettings.For(effect);
                settings.Method = method;
                settings.Taps = taps;
                if (transparency.HasValue)
                {
                    settings.Glass = 24;
                    settings.Particles = 200;
                    settings.Transparency = transparency.Value;
                }

                cases.Add(($"{effect}, {method}" + (method == LensMethod.Layered ? $", {taps} taps" : "") + (transparency.HasValue ? $", glass: {transparency}" : ""), null, settings));
            }

            Add("no blur", new BlurSettings { Algorithm = BlurAlgorithm.None });
            foreach (var radius in new[] { 0.005f, 0.015f, 0.04f })
            {
                foreach (var downsample in new[] { 1, 2, 4 })
                    Add($"gaussian 1/{downsample}", new BlurSettings { Algorithm = BlurAlgorithm.Gaussian, Downsample = downsample, Radius = radius });
                foreach (var downsample in new[] { 1, 2, 4 })
                    Add($"kawase 1/{downsample}", new BlurSettings { Downsample = downsample, Radius = radius });
            }

            Add("kawase, world at half size", new BlurSettings { SceneScale = 0.5f });
            Add("kawase, every 2nd frame", new BlurSettings { Interval = 2 });
            Add("kawase, frozen", new BlurSettings { Frozen = true });
            Add("panel, whole screen blurred", new BlurSettings { View = BlurView.Panel, Crop = false });
            Add("panel, cropped", new BlurSettings { View = BlurView.Panel });
            Add("small panel, cropped", new BlurSettings { View = BlurView.Panel, PanelSize = 0.25f });
            for (var method = LensMethod.None; method <= LensMethod.Variable; method++) Lens(LensEffect.FakeTiltShift, method);
            foreach (var effect in new[] { LensEffect.DepthOfField, LensEffect.TiltShift })
            {
                Lens(effect, LensMethod.None);
                Lens(effect, LensMethod.Variable);
                foreach (var taps in new[] { 16, 32, 48 }) Lens(effect, LensMethod.Layered, taps);
            }
            Lens(LensEffect.DepthOfField, LensMethod.None, 48, LensTransparency.Behind);
            foreach (LensTransparency transparency in System.Enum.GetValues(typeof(LensTransparency)))
                Lens(LensEffect.DepthOfField, LensMethod.Layered, 48, transparency);
            void Lights(string name, int count, System.Action<LensSettings> change = null)
            {
                var settings = LensSettings.Bokeh;
                settings.FocusPull = false;
                settings.Lights = count;
                change?.Invoke(settings);
                cases.Add(($"lights: {name}", null, settings));
            }

            Lights("none", 0);
            foreach (var count in new[] { 50, 150, 500, 1500 }) Lights($"{count}", count);
            Lights("500, 6 blades", 500, s => s.Blades = 6);
            Lights("500, hidden by own pixel only", 500, s => s.Looks = 0);
            Lights("500, lens twice as open", 500, s => s.Aperture *= 2f);
            Add("no blur, again", new BlurSettings { Algorithm = BlurAlgorithm.None }); // has the clock drifted?
            return cases;
        }

        private IEnumerator Measure(float seconds, string only)
        {
            Running = true;
            Results.Clear();
            var readout = DemoHudScreen.ShowReadout;
            DemoHudScreen.ShowReadout = false;
            var blur = BlurRunner.Ensure();
            var lens = LensRunner.Ensure();
            var wasLens = lens.Showing;
            var before = blur.Settings.Clone();
            var lensBefore = lens.Settings.Clone();
            bool Showing(LensSettings l) => l != null ? lens.Showing : blur.Showing;
            var cases = Cases();
            cases.RemoveAll(c => c.Item1.IndexOf(only, System.StringComparison.OrdinalIgnoreCase) < 0);
            Total = cases.Count;
            Done = 0;
            foreach (var (name, settings, lensSettings) in cases)
            {
                if (lensSettings != null) lens.Apply(lensSettings);
                else blur.Apply(settings);
                yield return new WaitForSecondsRealtime(0.4f);
                if (!Showing(lensSettings)) break; // someone left the demo
                StressRunner.Instance.Stats.ResetStats();
                yield return new WaitForSecondsRealtime(seconds);
                if (!Showing(lensSettings)) break;

                var stats = StressRunner.Instance.Stats.Snapshot();
                // What is kept from an earlier frame costs nothing now.
                var cost = lensSettings != null ? lens.Cost + lens.LightCost : settings.Frozen ? default : blur.Cost;
                var interval = settings?.Interval ?? 1;
                var row = new Dictionary<string, object>
                {
                    ["case"] = name,
                    ["radius"] = lensSettings?.Radius ?? (settings.Algorithm == BlurAlgorithm.None ? 0f : settings.Radius),
                    ["passes"] = cost.Passes,
                    ["megasamples"] = System.Math.Round(cost.Samples / interval / 1e6, 3),
                    ["megapixels"] = System.Math.Round(cost.Pixels / interval / 1e6, 3),
                };
                foreach (var column in Columns)
                    row[column] = stats.TryGetValue(column, out var value) ? value : null;
                Results.Add(row);
                Done++;
            }

            DemoHudScreen.ShowReadout = readout;
            Running = false;
            if (only == "") Save();
            if (!blur.Showing && !lens.Showing) yield break;
            if (wasLens) lens.Apply(lensBefore);
            else blur.Apply(before);
        }

        private void Save()
        {
            if (Results.Count == 0) return;
            var text = new StringBuilder();
            text.AppendLine($"# {SystemInfo.deviceModel}, {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}, {Screen.width}x{Screen.height}");
            text.AppendLine(string.Join(",", Results[0].Keys));
            foreach (var row in Results)
            {
                var cells = new List<string>();
                foreach (var value in row.Values)
                {
                    var cell = System.Convert.ToString(value, CultureInfo.InvariantCulture);
                    cells.Add(cell.Contains(",") ? $"\"{cell}\"" : cell);
                }

                text.AppendLine(string.Join(",", cells));
            }

            File.WriteAllText(FilePath, text.ToString());
            Debug.Log($"Blur sweep saved to {FilePath}\n{text}");
        }
    }
}
