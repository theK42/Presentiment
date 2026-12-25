using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace Presentiment
{
    // Averages frame timings and render counters since the last Reset.
    public class FrameStats : MonoBehaviour
    {
        private const int SettleFrames = 10;

        private static readonly (string Key, string Counter)[] Counters =
        {
            ("drawCalls", "Draw Calls Count"),
            ("setPassCalls", "SetPass Calls Count"),
            ("batches", "Batches Count"),
            ("triangles", "Triangles Count"),
            ("renderTextureBytes", "Render Textures Bytes"),
        };

        private readonly FrameTiming[] _timing = new FrameTiming[1];
        private readonly Dictionary<string, double> _sums = new();
        private readonly Dictionary<string, int> _samples = new();
        private ProfilerRecorder[] _recorders;
        private int _skip;
        private int _frames;

        private void OnEnable()
        {
            _recorders = new ProfilerRecorder[Counters.Length];
            for (var i = 0; i < Counters.Length; i++)
                _recorders[i] = ProfilerRecorder.StartNew(ProfilerCategory.Render, Counters[i].Counter);
            ResetStats();
        }

        private void OnDisable()
        {
            foreach (var r in _recorders) r.Dispose();
        }

        public void ResetStats()
        {
            _sums.Clear();
            _samples.Clear();
            _frames = 0;
            _skip = SettleFrames;
        }

        private void Update()
        {
            FrameTimingManager.CaptureFrameTimings();
            if (_skip > 0)
            {
                _skip--;
                return;
            }

            _frames++;
            Add("frameMs", Time.unscaledDeltaTime * 1000.0);

            // Zero means not reported, and the GPU timer now and then returns garbage.
            if (FrameTimingManager.GetLatestTimings(1, _timing) > 0)
            {
                AddIfReported("cpuMainMs", _timing[0].cpuMainThreadFrameTime);
                AddIfReported("cpuRenderMs", _timing[0].cpuRenderThreadFrameTime);
                AddIfReported("gpuMs", _timing[0].gpuFrameTime);
            }

            for (var i = 0; i < Counters.Length; i++)
                if (_recorders[i].Valid)
                    Add(Counters[i].Key, _recorders[i].LastValue);
        }

        // For a demo's own timings; zero means not reported, as below.
        public void Record(string key, double value)
        {
            if (_skip == 0) AddIfReported(key, value);
        }

        private void AddIfReported(string key, double value)
        {
            if (value > 0 && value < 10000) Add(key, value);
        }

        private void Add(string key, double value)
        {
            _sums.TryGetValue(key, out var sum);
            _samples.TryGetValue(key, out var n);
            _sums[key] = sum + value;
            _samples[key] = n + 1;
        }

        public Dictionary<string, object> Snapshot()
        {
            var result = new Dictionary<string, object> { ["frames"] = _frames };
            foreach (var pair in _sums)
                result[pair.Key] = System.Math.Round(pair.Value / _samples[pair.Key], 3);
            return result;
        }
    }
}
