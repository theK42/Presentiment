using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Presentiment
{
    // Checks each method against the right answer, made slowly. With no depth in it that is a blend of many
    // full-resolution Gaussians, so close together that every pixel gets the radius it asked for. For a real
    // lens it is the average of the world drawn from many points on it, each moved within a pixel, so that
    // what is in focus has smooth edges.
    public partial class LensRunner
    {
        private const int ReferenceSteps = 24;
        private const int ReferenceViews = 512;
        private const int LightViews = 1024; // more, as a light is smaller than the gaps between them would be

        private bool _comparing;

        // What a comparison draws with, put away again at the end.
        private sealed class Bench : IDisposable
        {
            public readonly int Width = Screen.width, Height = Screen.height;
            public readonly RenderTexture Source, Whole;
            public readonly CommandBuffer Cmd = new() { name = "Lens comparison" };
            public readonly Material Material;
            private readonly LensRunner _runner;
            private readonly RenderTexture _target;

            public Bench(LensRunner runner)
            {
                _runner = runner;
                _target = runner._world.Camera.targetTexture;
                Source = runner.CreateSource(Width, Height);
                Whole = RenderTexture.GetTemporary(Width, Height, 0, RenderTextureFormat.ARGBFloat);
                Material = new Material(runner._lensMaterial);
                runner._comparing = true;
            }

            public void Dispose()
            {
                _runner._world.Camera.targetTexture = _target;
                _runner._comparing = false;
                _runner.Use(_runner.Transparency(_runner.Settings.Method));
                Cmd.Release();
                Destroy(Material);
                RenderTexture.ReleaseTemporary(Whole);
                RenderTexture.ReleaseTemporary(Source);
            }
        }

        // On this frame.
        public List<Dictionary<string, object>> Compare(string saveTo = null)
        {
            if (!Showing) Apply(Settings.Clone());
            using var bench = new Bench(this);
            var lens = Lens(bench.Width, bench.Height);
            var reference = DrawReference(bench, lens);
            if (!string.IsNullOrEmpty(saveTo)) TextureCompare.Save(reference, bench.Width, bench.Height, Path.Combine(saveTo, "Reference.png"));
            var capped = Capped(bench, lens);

            var rows = new List<Dictionary<string, object>>();
            foreach (var (name, method, transparency) in Cases(true))
            {
                using var blur = new LensBlur(_blurMaterial);
                var pixels = DrawCase(bench, lens, blur, method, transparency);
                if (!string.IsNullOrEmpty(saveTo))
                {
                    TextureCompare.Save(pixels, bench.Width, bench.Height, Path.Combine(saveTo, $"{name}.png"));
                    TextureCompare.Save(TextureCompare.Error(pixels, reference), bench.Width, bench.Height, Path.Combine(saveTo, $"{name} error.png"));
                }

                var (rms, worst) = TextureCompare.Difference(pixels, reference);
                var edges = blur.Edges == null ? 0f : TextureCompare.ReadAlpha(blur.Edges).Average(a => a > 0.02f ? 1f : 0f);
                var composite = (blur.CompositeSamples(lens) - 1f + LensBlur.EdgeSamples * edges) * bench.Width * bench.Height;
                rows.Add(new Dictionary<string, object>
                {
                    ["method"] = name,
                    ["largest_px"] = Math.Round(lens.Largest, 2),
                    ["percent_at_largest"] = capped,
                    ["rms_of_255"] = rms,
                    ["worst_of_255"] = worst,
                    ["percent_edges"] = Math.Round(100.0 * edges, 1),
                    ["passes"] = blur.Cost.Passes,
                    ["blur_megasamples"] = Math.Round(blur.Cost.Samples / 1e6, 2),
                    ["extra_composite_megasamples"] = Math.Round(composite / 1e6, 2),
                });
            }

            return rows;
        }

        // Over a moving sequence: how much each method's error jitters from frame to frame, which is seen as
        // shimmering or crawling. What stays, or drifts steadily, cancels out. `step` is in seconds of the
        // world's time; the default moves the picture about a quarter of a pixel a frame, as slow movement
        // shows it best. Separately for what is in focus (blurred by less than two pixels) and what isn't.
        public List<Dictionary<string, object>> CompareMotion(int frames, float step, string saveTo = null)
        {
            if (!Showing) Apply(Settings.Clone());
            frames = Mathf.Clamp(frames, 3, 60);
            using var bench = new Bench(this);
            var cases = Cases(false);
            var errors = new float[cases.Count][][];
            var totals = new float[cases.Count][];
            var sums = new double[cases.Count, 2];
            var counts = new long[2];
            for (var c = 0; c < cases.Count; c++) errors[c] = new float[3][];
            for (var c = 0; c < cases.Count; c++) totals[c] = new float[bench.Width * bench.Height];
            var start = _time;
            for (var frame = 0; frame < frames; frame++)
            {
                _time = start + frame * step;
                _world.Pose(_time, Settings.World);
                var lens = Lens(bench.Width, bench.Height);
                var reference = DrawReference(bench, lens);
                var focused = InFocus(bench, lens);
                if (frame > 1)
                    foreach (var f in focused) counts[f ? 0 : 1]++;
                for (var c = 0; c < cases.Count; c++)
                {
                    using var blur = new LensBlur(_blurMaterial);
                    var error = DrawCase(bench, lens, blur, cases[c].Method, cases[c].Transparency);
                    for (var i = 0; i < error.Length; i++) error[i] -= reference[i];
                    var (before, last) = (errors[c][0], errors[c][1]);
                    errors[c][0] = last;
                    errors[c][1] = error;
                    if (frame < 2) continue;
                    for (var i = 0; i < focused.Length; i++)
                    {
                        var jitter = 0f;
                        for (var k = 3 * i; k < 3 * i + 3; k++)
                        {
                            var d = 0.5f * (before[k] - 2f * last[k] + error[k]);
                            jitter += d * d;
                        }

                        sums[c, focused[i] ? 0 : 1] += jitter;
                        totals[c][i] += jitter;
                    }
                }
            }

            double Rms(double sum, long count) => Math.Round(Math.Sqrt(sum / Math.Max(1, 3 * count)), 3);
            var rows = new List<Dictionary<string, object>>();
            for (var c = 0; c < cases.Count; c++)
            {
                var visible = 0;
                foreach (var total in totals[c])
                    if (total > 3f * (frames - 2)) visible++;
                rows.Add(new Dictionary<string, object>
                {
                    ["method"] = cases[c].Name,
                    ["shimmer_of_255"] = Rms(sums[c, 0] + sums[c, 1], counts[0] + counts[1]),
                    ["in_focus"] = Rms(sums[c, 0], counts[0]),
                    ["blurred"] = Rms(sums[c, 1], counts[1]),
                    ["percent_flickering"] = Math.Round(100.0 * visible / totals[c].Length, 3), // by more than 1 of 255
                    ["percent_in_focus"] = Math.Round(100.0 * counts[0] / (counts[0] + counts[1]), 1),
                    ["frames"] = frames,
                });
                if (string.IsNullOrEmpty(saveTo)) continue;
                var picture = new float[3 * totals[c].Length];
                for (var i = 0; i < picture.Length; i++) picture[i] = 8f * Mathf.Sqrt(totals[c][i / 3] / (3 * (frames - 2)));
                TextureCompare.Save(picture, bench.Width, bench.Height, Path.Combine(saveTo, $"{cases[c].Name} shimmer.png"));
            }

            return rows;
        }

        private List<(string Name, LensMethod Method, LensTransparency Transparency)> Cases(bool all)
        {
            var cases = new List<(string, LensMethod, LensTransparency)>();
            void Add(LensMethod method, LensTransparency transparency) =>
                cases.Add((_transparent == null ? method.ToString() : $"{method}, {transparency}", method, transparency));
            foreach (LensMethod method in Enum.GetValues(typeof(LensMethod)))
                if (all || method is LensMethod.None or LensMethod.Variable or LensMethod.Layered) Add(method, LensTransparency.Behind);
            if (_transparent == null) return cases;
            Add(LensMethod.Layered, LensTransparency.Nearest);
            Add(LensMethod.Layered, LensTransparency.Layer);
            return cases;
        }

        private void DrawSource(Bench bench, LensPlane lens, LensTransparency transparency)
        {
            Use(transparency);
            _layer.Resize(bench.Width, bench.Height, Settings.Msaa);
            Encode(lens, bench.Height);
            _world.Camera.targetTexture = bench.Source;
            _world.Camera.Render();
        }

        private float[] DrawCase(Bench bench, LensPlane lens, LensBlur blur, LensMethod method, LensTransparency transparency)
        {
            DrawSource(bench, lens, transparency);
            bench.Cmd.Clear();
            blur.Record(bench.Cmd, bench.Source, method, lens, Settings.Taps, bench.Material, _layer.Enabled ? _layer : null);
            DrawLights(bench.Cmd, bench.Source, lens);
            LensBlur.Shape(bench.Material, lens, 1f, false);
            bench.Cmd.Blit(bench.Source, bench.Whole, bench.Material, 0);
            Graphics.ExecuteCommandBuffer(bench.Cmd);
            return TextureCompare.Read(bench.Whole);
        }

        // Leaves the source drawn with its transparent things over it.
        private float[] DrawReference(Bench bench, LensPlane lens)
        {
            var fake = Settings.Effect == LensEffect.FakeTiltShift;
            if (fake && 3f * lens.Largest > 2 * BlurChain.MaxTaps) throw new ArgumentException("The radius is too large for the reference.");
            DrawSource(bench, lens, LensTransparency.Behind);
            using var chain = new BlurChain(_blurMaterial) { Algorithm = BlurAlgorithm.Gaussian, Downsample = 1 };
            if (fake) chain.RecordReference(bench.Cmd, bench.Source, lens, ReferenceSteps, bench.Whole);
            else
            {
                RenderThroughLens(bench, chain);
                RenderLights(bench, chain, lens, bench.Whole);
            }

            return TextureCompare.Read(bench.Whole);
        }

        private void RenderThroughLens(Bench bench, BlurChain chain)
        {
            var camera = _world.Camera;
            var cmd = bench.Cmd;
            var view = RenderTexture.GetTemporary(bench.Width, bench.Height, 24);
            cmd.Clear();
            cmd.SetRenderTarget(bench.Whole);
            cmd.ClearRenderTarget(false, true, Color.clear);
            Graphics.ExecuteCommandBuffer(cmd);
            camera.targetTexture = view;
            var straight = camera.projectionMatrix;
            for (var i = 0; i < ReferenceViews; i++)
            {
                var point = Settings.Aperture * LensPlane.Spread(i, ReferenceViews);
                // Evenly over a pixel, in an order unrelated to the points'.
                var within = Matrix4x4.identity;
                within.m03 = (Mathf.Repeat(i * 0.7548777f, 1f) - 0.5f) * 2f / bench.Width;
                within.m13 = (Mathf.Repeat(i * 0.5698403f, 1f) - 0.5f) * 2f / bench.Height;
                camera.projectionMatrix = within * straight * LensPlane.Through(point, FocusDistance, Tilt, Settings.Angle);
                camera.Render();
                cmd.Clear();
                chain.Add(cmd, view, bench.Whole, 1f / ReferenceViews);
                Graphics.ExecuteCommandBuffer(cmd);
            }

            camera.ResetProjectionMatrix();
            camera.targetTexture = bench.Source;
            RenderTexture.ReleaseTemporary(view);
        }

        // Adds the lights as they are: the average of what a lens evenly open over its shape sees of them from each
        // of its points, with what is in the way hiding them from there.
        private void RenderLights(Bench bench, BlurChain chain, LensPlane lens, RenderTexture target)
        {
            if (_lights == null) return;
            var camera = _world.Camera;
            var cmd = bench.Cmd;
            var view = RenderTexture.GetTemporary(bench.Width, bench.Height, 24, RenderTextureFormat.ARGBHalf); // for its depth in alpha
            var seen = RenderTexture.GetTemporary(bench.Width, bench.Height, 0, RenderTextureFormat.ARGBHalf);
            camera.targetTexture = view;
            var straight = camera.projectionMatrix;
            for (var i = 0; i < LightViews; i++)
            {
                camera.projectionMatrix = straight * LensPlane.Through(2f * Settings.Aperture * _lights.Point(i, LightViews), FocusDistance, Tilt, Settings.Angle);
                camera.Render();
                cmd.Clear();
                cmd.SetRenderTarget(seen);
                cmd.ClearRenderTarget(false, true, Color.clear);
                _lights.Draw(cmd, camera, view, seen, lens, true);
                chain.Add(cmd, seen, target, 1f / LightViews);
                Graphics.ExecuteCommandBuffer(cmd);
            }

            camera.ResetProjectionMatrix();
            camera.targetTexture = bench.Source;
            RenderTexture.ReleaseTemporary(seen);
            RenderTexture.ReleaseTemporary(view);
        }

        // Only the lights, on this frame, by how many places are looked at for what hides them. `lit` is how bright
        // the right answer is, as an error to compare the others with.
        public List<Dictionary<string, object>> CompareLights(string saveTo = null)
        {
            if (!Showing) Apply(Settings.Clone());
            if (_lights == null || Settings.Effect == LensEffect.FakeTiltShift)
                throw new InvalidOperationException("Show a real lens with lights first: presentiment.lens set --effect DepthOfField --lights 150");
            using var bench = new Bench(this);
            using var chain = new BlurChain(_blurMaterial);
            var lens = Lens(bench.Width, bench.Height);
            void Clear()
            {
                bench.Cmd.Clear();
                bench.Cmd.SetRenderTarget(bench.Whole);
                bench.Cmd.ClearRenderTarget(false, true, Color.clear);
            }

            DrawSource(bench, lens, LensTransparency.Behind);
            Clear();
            Graphics.ExecuteCommandBuffer(bench.Cmd);
            RenderLights(bench, chain, lens, bench.Whole);
            var reference = TextureCompare.Read(bench.Whole);
            if (!string.IsNullOrEmpty(saveTo)) TextureCompare.Save(reference, bench.Width, bench.Height, Path.Combine(saveTo, "Lights reference.png"));
            var lit = TextureCompare.Difference(reference, new float[reference.Length]).Rms;

            DrawSource(bench, lens, LensTransparency.Behind);
            var rows = new List<Dictionary<string, object>>();
            foreach (var looks in new[] { 0, 1, 2, 3, 4, 6, 12 })
            {
                _lights.Looks = looks;
                Clear();
                _lights.Draw(bench.Cmd, _world.Camera, bench.Source, bench.Whole, lens);
                Graphics.ExecuteCommandBuffer(bench.Cmd);
                var pixels = TextureCompare.Read(bench.Whole);
                var (rms, worst) = TextureCompare.Difference(pixels, reference);
                var cost = _lights.Measure(_world.Camera, lens, bench.Width, bench.Height);
                rows.Add(new Dictionary<string, object>
                {
                    ["looks"] = looks, ["rms_of_255"] = rms, ["worst_of_255"] = worst, ["lit"] = lit,
                    ["megapixels"] = Math.Round(cost.Pixels / 1e6, 2), ["most_megasamples"] = Math.Round(cost.Samples / 1e6, 2),
                });
                if (string.IsNullOrEmpty(saveTo)) continue;
                TextureCompare.Save(pixels, bench.Width, bench.Height, Path.Combine(saveTo, $"Lights {looks}.png"));
                TextureCompare.Save(TextureCompare.Error(pixels, reference), bench.Width, bench.Height, Path.Combine(saveTo, $"Lights {looks} error.png"));
            }

            _lights.Looks = Settings.Looks;
            return rows;
        }

        // The blur each pixel of the source asks for, by its alpha.
        private static IEnumerable<float> Sigmas(Bench bench, LensPlane lens)
        {
            var depths = TextureCompare.ReadAlpha(bench.Source);
            for (var i = 0; i < depths.Length; i++)
                yield return lens.Sigma(new Vector2((i % bench.Width + 0.5f) / bench.Width, (i / bench.Width + 0.5f) / bench.Height), depths[i]);
        }

        // Percent of the picture as blurred as Radius allows. A real lens has no such limit, so where it
        // would have blurred more, no method can match it.
        private static double Capped(Bench bench, LensPlane lens)
        {
            var count = 0;
            foreach (var sigma in Sigmas(bench, lens))
                if (sigma >= 0.999f * lens.Largest) count++;
            return Math.Round(100.0 * count / (bench.Width * bench.Height), 1);
        }

        private static bool[] InFocus(Bench bench, LensPlane lens)
        {
            var result = new bool[bench.Width * bench.Height];
            var i = 0;
            foreach (var sigma in Sigmas(bench, lens)) result[i++] = sigma < 2f;
            return result;
        }
    }
}
