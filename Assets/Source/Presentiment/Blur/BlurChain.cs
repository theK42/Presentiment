using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Presentiment
{
    public enum BlurAlgorithm
    {
        None,
        Gaussian,   // two passes, one per direction, on a copy shrunk by Downsample; taps grow with the radius
        DualKawase, // halve the picture several times and double it back, with a few taps each time
    }

    // What one blur costs, counted rather than timed, so it means something on any GPU.
    public struct BlurCost
    {
        public int Passes;
        public double Pixels;  // shaded, and written to memory
        public double Samples; // texture samples

        public static BlurCost operator +(BlurCost a, BlurCost b) => new()
        {
            Passes = a.Passes + b.Passes, Pixels = a.Pixels + b.Pixels, Samples = a.Samples + b.Samples,
        };
    }

    // Blurs part of a texture. The radius is the standard deviation in source pixels whichever the
    // algorithm, so their costs can be compared for the same picture. The result is smaller than
    // the source and is meant to be stretched back by bilinear filtering when it is drawn.
    public sealed class BlurChain : IDisposable
    {
        public const int MaxTaps = 96; // as in Blur.shader
        private const int MaxLevels = 8;
        private const int DownPass = 0, UpPass = 1, BoxPass = 2, GaussianPass = 3, CopyPass = 4, VariablePass = 5, NearPass = 6;
        private const int BoxAlphaPass = 7, AddPass = 8, ShrinkPass = 9, TilePass = 10, SpreadTilePass = 11, GatherPass = 12,
            LayerShrinkPass = 13, LayerGatherPass = 14;
        public const int MaxGather = 64; // as in Blur.shader

        private static readonly int SourceId = Shader.PropertyToID("_BlurSource");
        private static readonly int RectId = Shader.PropertyToID("_BlurRect");
        private static readonly int StepId = Shader.PropertyToID("_BlurStep");
        private static readonly int TapsId = Shader.PropertyToID("_BlurTaps");
        private static readonly int TapCountId = Shader.PropertyToID("_BlurTapCount");
        private static readonly int CenterWeightId = Shader.PropertyToID("_BlurCenterWeight");
        private static readonly int LensPlaneId = Shader.PropertyToID("_BlurLensPlane");
        private static readonly int LensShapeId = Shader.PropertyToID("_BlurLensShape");
        private static readonly int LensUVId = Shader.PropertyToID("_BlurLensUV");
        private static readonly int LensPixelId = Shader.PropertyToID("_BlurLensPixel");
        private static readonly int SpreadId = Shader.PropertyToID("_BlurSpread");
        private static readonly int SpreadCountId = Shader.PropertyToID("_BlurSpreadCount");
        private static readonly int SpreadCenterId = Shader.PropertyToID("_BlurSpreadCenter");
        private static readonly int NearId = Shader.PropertyToID("_BlurNear");
        private static readonly int TileId = Shader.PropertyToID("_BlurTile");
        private static readonly int TilesId = Shader.PropertyToID("_BlurTiles");
        private static readonly int TileUVId = Shader.PropertyToID("_BlurTileUV");
        private static readonly int GatherId = Shader.PropertyToID("_BlurGather");
        private static readonly int GatherCountId = Shader.PropertyToID("_BlurGatherCount");
        private static readonly int LayerId = Shader.PropertyToID("_BlurLayer");
        private static readonly int LayerDepthId = Shader.PropertyToID("_BlurLayerDepth");
        private static readonly Vector4 Whole = new(1f, 1f, 0f, 0f);

        public BlurAlgorithm Algorithm = BlurAlgorithm.DualKawase;
        public int Downsample = 4; // shrink the picture this much first: 1, 2 or 4

        public RenderTexture Output { get; private set; }
        public RenderTexture Hidden { get; private set; } // RecordTransparent only
        public RenderTexture Front { get; private set; } // over Output, premultiplied; RecordLayers only
        public RectInt Area { get; private set; } // of the source that Output covers; may reach past its edges
        public BlurCost Cost { get; private set; }

        private readonly Material _material;
        private readonly List<RenderTexture> _targets = new();
        private readonly Vector4[] _taps = new Vector4[MaxTaps];
        private readonly Vector4[] _spread = new Vector4[16]; // as in Blur.shader
        private readonly Vector4[] _gather = new Vector4[MaxGather];
        private readonly RenderTargetIdentifier[] _layers = new RenderTargetIdentifier[2];
        private BlurCost _cost;

        public BlurChain(Material material) => _material = material;

        // Records a blur of the part of `source` needed to fill `wanted` (in source pixels).
        public void Record(CommandBuffer cmd, Texture source, Rect wanted, float sigma)
        {
            _cost = default;
            var whole = wanted.xMin <= 0f && wanted.yMin <= 0f && wanted.xMax >= source.width && wanted.yMax >= source.height;
            if (Algorithm == BlurAlgorithm.DualKawase)
            {
                // In shrunk pixels, less what the shrinking blurs by itself.
                var d = Downsample;
                PlanKawase(Mathf.Sqrt(Mathf.Max(0f, sigma * sigma - (d * d - 1) / 12f)) / d, out var levels, out var offset);
                Area = Cover(wanted, whole ? 0f : 2.5f * sigma, d << levels, !whole);
                RecordKawase(cmd, source, levels, offset);
            }
            else
            {
                Area = Cover(wanted, whole ? 0f : 2.5f * sigma, Downsample, !whole);
                RecordGaussian(cmd, source, sigma);
            }

            Cost = _cost;
        }

        // A blur of the whole source whose radius varies as the lens says. Returns the smallest radius
        // it can manage: where the lens asks for less, blend with the sharp source.
        public float RecordVariable(CommandBuffer cmd, Texture source, LensPlane lens)
        {
            _cost = default;
            var d = ShrinkFor(lens, out var smallest);
            Area = Cover(new Rect(0f, 0f, source.width, source.height), 0f, d, false);
            var first = Target(0, d);
            var second = Target(1, d);
            Draw(cmd, source, first, BoxAlphaPass, SourceRect(source), 0.25f * d * Texel(source), 4);

            // Never more than two texels between taps, or the bilinear filter skips some.
            var count = Mathf.Clamp(Mathf.CeilToInt(1.5f * lens.Largest / d), 4, _spread.Length);
            var total = 1f;
            for (var i = 0; i < count; i++)
            {
                var x = 3f * (i + 1) / count;
                _spread[i] = new Vector4(x, Mathf.Exp(-0.5f * x * x), 0f, 0f);
                total += 2f * _spread[i].y;
            }

            for (var i = 0; i < count; i++) _spread[i].y /= total;
            SetLens(cmd, lens);
            cmd.SetGlobalVector(LensUVId, SourceRect(source));
            cmd.SetGlobalVector(LensPixelId, new Vector4(d, smallest, 0f, 0f));
            cmd.SetGlobalVectorArray(SpreadId, _spread);
            cmd.SetGlobalFloat(SpreadCountId, count);
            cmd.SetGlobalFloat(SpreadCenterId, 1f / total);
            Draw(cmd, first, second, VariablePass, Whole, new Vector2(Texel(first).x, 0f), 1 + 2 * count);
            Draw(cmd, second, first, VariablePass, Whole, new Vector2(0f, Texel(second).y), 1 + 2 * count);
            Finish(0, 2);
            Cost = _cost;
            return Mathf.Sqrt(smallest);
        }

        // A blur that varies with depth, in two layers: Output is what is behind, and Front is the blurred
        // foreground. What is too sharp for either belongs between them, from the sharp source; Output's
        // alpha says where to look for it. It
        // gathers in both directions at once, because only that can tell which taps may spread this far.
        // Returns the smallest radius. The cost is the most it can be: tiles in focus are skipped.
        public float RecordLayers(CommandBuffer cmd, Texture source, LensPlane lens, int taps)
        {
            _cost = default;
            taps = Mathf.Clamp(taps, 4, MaxGather);
            var d = ShrinkFor(lens, out var smallest);
            Area = Cover(new Rect(0f, 0f, source.width, source.height), 0f, d, false);
            // Coverage goes with the depth in alpha, which takes more than 8 bits.
            var shrunk = Sized(0, Mathf.Max(1, Area.width / d), Mathf.Max(1, Area.height / d), true, RenderTextureFormat.ARGBHalf);
            var behind = Target(1, d);
            var front = Target(2, d);
            SetLens(cmd, lens);
            cmd.SetGlobalVector(LensPixelId, new Vector4(d, smallest, 0f, 0f));
            Draw(cmd, source, shrunk, ShrinkPass, SourceRect(source), 0.25f * d * Texel(source), 16);
            RecordTiles(cmd, shrunk, 3, lens, d, true);
            SetGather(cmd, taps);
            cmd.SetGlobalTexture(SourceId, shrunk);
            cmd.SetGlobalVector(RectId, Whole);
            cmd.SetGlobalVector(StepId, Texel(shrunk));
            DrawTwo(cmd, behind, front, GatherPass, 11 + taps);

            Finish(1, 5);
            Front = front;
            Cost = _cost;
            return Mathf.Sqrt(smallest);
        }

        // The blurred part of a layer of transparent things: premultiplied, to be added to what of it is
        // sharp. Hidden says how much of all of it is behind blurred foreground. `source` is the opaque
        // picture, whose alpha says what could hide it.
        public void RecordTransparent(CommandBuffer cmd, Texture source, LensLayer layer, LensPlane lens, int taps)
        {
            _cost = default;
            taps = Mathf.Clamp(taps, 4, MaxGather);
            var d = ShrinkFor(lens, out var smallest);
            Area = Cover(new Rect(0f, 0f, source.width, source.height), 0f, d, false);
            var color = Target(0, d);
            var depth = Sized(1, color.width, color.height, true);
            var output = Target(2, d);
            var hidden = Sized(3, color.width, color.height, true);

            SetLens(cmd, lens);
            cmd.SetGlobalVector(LensPixelId, new Vector4(d, smallest, 0f, 0f));
            cmd.SetGlobalTexture(LayerId, layer.Color);
            cmd.SetGlobalTexture(LayerDepthId, layer.Depth);
            cmd.SetGlobalTexture(SourceId, source);
            cmd.SetGlobalVector(RectId, SourceRect(source));
            cmd.SetGlobalVector(StepId, 0.25f * d * Texel(source));
            DrawTwo(cmd, color, depth, LayerShrinkPass, 12);
            RecordTiles(cmd, depth, 4, lens, d);
            SetGather(cmd, taps);
            cmd.SetGlobalTexture(LayerDepthId, depth);
            cmd.SetGlobalTexture(SourceId, color);
            cmd.SetGlobalVector(RectId, Whole);
            cmd.SetGlobalVector(StepId, Texel(color));
            DrawTwo(cmd, output, hidden, LayerGatherPass, 3 + 2 * taps);
            Finish(2, 6);
            Hidden = hidden;
            Cost = _cost;
        }

        // The largest blur around each part of a picture whose alpha is the lens's x, in targets `index`
        // and the next. Tiles are as wide as a blur reaches, so that looking one tile further is enough.
        private void RecordTiles(CommandBuffer cmd, RenderTexture shrunk, int index, LensPlane lens, int d, bool packed = false)
        {
            var size = Mathf.Clamp(Mathf.CeilToInt(3f * lens.Largest / d), 4, 32);
            int across = (shrunk.width + size - 1) / size, down = (shrunk.height + size - 1) / size;
            var tiles = Sized(index, across, down, true);
            var spread = Sized(index + 1, across, down, true);
            cmd.SetGlobalVector(TileId, new Vector4(size, packed ? 1f : 0f, shrunk.width, shrunk.height));
            Draw(cmd, shrunk, tiles, TilePass, Whole, Vector2.zero, size * size);
            cmd.SetGlobalVector(TileId, new Vector4(1f, 0f, across, down));
            Draw(cmd, tiles, spread, SpreadTilePass, Whole, Vector2.zero, 9);
            cmd.SetGlobalTexture(TilesId, spread);
            cmd.SetGlobalVector(TileUVId, new Vector4(shrunk.width / (float)(across * size), shrunk.height / (float)(down * size), 0f, 0f));
        }

        private void SetGather(CommandBuffer cmd, int taps)
        {
            for (var i = 0; i < taps; i++) _gather[i] = LensPlane.Spread(i, taps);
            cmd.SetGlobalVectorArray(GatherId, _gather);
            cmd.SetGlobalFloat(GatherCountId, taps);
        }

        private void DrawTwo(CommandBuffer cmd, RenderTexture first, RenderTexture second, int pass, int samples)
        {
            _layers[0] = first;
            _layers[1] = second;
            cmd.SetRenderTarget(_layers, _layers[0]);
            cmd.DrawProcedural(Matrix4x4.identity, _material, pass, MeshTopology.Triangles, 3);
            var pixels = (double)first.width * first.height;
            _cost.Passes++;
            _cost.Pixels += 2 * pixels;
            _cost.Samples += pixels * samples;
        }

        // How far to shrink the picture for a varying blur, and the variance that costs: shrinking and
        // stretching back, or at full size only the four taps' own spread.
        private static int ShrinkFor(LensPlane lens, out float smallest)
        {
            var d = lens.Largest >= 3f ? 4 : lens.Largest >= 1.5f ? 2 : 1;
            smallest = d == 1 ? 0.25f : (d * d - 1) / 12f + d * d / 6f;
            return d;
        }

        // Adds a picture to a sum.
        public void Add(CommandBuffer cmd, Texture source, RenderTexture sum, float weight)
        {
            cmd.SetGlobalVector(NearId, new Vector4(weight, 0f, 0f, 0f));
            cmd.SetRenderTarget(sum, RenderBufferLoadAction.Load, RenderBufferStoreAction.Store);
            cmd.SetGlobalTexture(SourceId, source);
            cmd.SetGlobalVector(RectId, Whole);
            cmd.DrawProcedural(Matrix4x4.identity, _material, AddPass, MeshTopology.Triangles, 3);
        }

        public void Copy(CommandBuffer cmd, Texture source, RenderTexture target) =>
            Draw(cmd, source, target, CopyPass, Whole, Vector2.zero, 1);

        // What a varying blur should look like, slowly: many even ones, each shown only where the
        // lens asks for about that radius. Runs the commands itself.
        public void RecordReference(CommandBuffer cmd, Texture source, LensPlane lens, int steps, RenderTexture target)
        {
            var sum = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGBFloat);
            cmd.Clear();
            cmd.SetRenderTarget(sum);
            cmd.ClearRenderTarget(false, true, Color.clear);
            SetLens(cmd, lens);
            var gap = Mathf.Max(0.01f, lens.Largest / steps);
            for (var i = 0; i <= steps; i++)
            {
                if (i > 0) Record(cmd, source, new Rect(0f, 0f, source.width, source.height), i * gap);
                cmd.SetGlobalVector(NearId, new Vector4(i * gap, gap, 0f, 0f));
                cmd.SetRenderTarget(sum, RenderBufferLoadAction.Load, RenderBufferStoreAction.Store);
                cmd.SetGlobalTexture(SourceId, i > 0 ? Output : source);
                cmd.SetGlobalVector(RectId, Whole);
                cmd.DrawProcedural(Matrix4x4.identity, _material, NearPass, MeshTopology.Triangles, 3);
            }

            Draw(cmd, sum, target, CopyPass, Whole, Vector2.zero, 1);
            Graphics.ExecuteCommandBuffer(cmd);
            RenderTexture.ReleaseTemporary(sum);
        }

        private static void SetLens(CommandBuffer cmd, LensPlane lens)
        {
            cmd.SetGlobalVector(LensPlaneId, lens.Plane);
            cmd.SetGlobalVector(LensShapeId, new Vector4(lens.Sharp, lens.Largest, 0f, 0f));
        }

        // Stretches the output back over the source's own rectangle, to look at or measure.
        public void Resolve(CommandBuffer cmd, RenderTexture target)
        {
            var uv = UVs(new Rect(0f, 0f, target.width, target.height));
            Draw(cmd, Output, target, CopyPass, new Vector4(uv.width, uv.height, uv.x, uv.y), Vector2.zero, 1);
        }

        // Where a rectangle of the source is in Output.
        public Rect UVs(Rect source) => new(
            (source.x - Area.x) / Area.width, (source.y - Area.y) / Area.height,
            source.width / Area.width, source.height / Area.height);

        // Frees everything but the output, for a blur that is kept.
        public void Trim()
        {
            foreach (var target in _targets)
                if (target != Output) RenderTexture.ReleaseTemporary(target);
            _targets.RemoveAll(target => target != Output);
        }

        public void Dispose()
        {
            foreach (var target in _targets) RenderTexture.ReleaseTemporary(target);
            _targets.Clear();
            Output = Front = Hidden = null;
        }

        // Whole blocks of pixels on a grid fixed to the source, so that every level halves exactly
        // and a moving area doesn't shimmer; and always the same number of them for the same size.
        private static RectInt Cover(Rect wanted, float margin, int block, bool moves)
        {
            var spare = moves ? 1 : 0;
            var x = Mathf.FloorToInt((wanted.xMin - margin) / block);
            var y = Mathf.FloorToInt((wanted.yMin - margin) / block);
            var width = Mathf.CeilToInt((wanted.width + 2f * margin) / block - 0.001f) + spare;
            var height = Mathf.CeilToInt((wanted.height + 2f * margin) / block - 0.001f) + spare;
            return new RectInt(x * block, y * block, width * block, height * block);
        }

        // The variance the passes add up to is (a * offset^2 + b), from the taps' weights and the
        // bilinear filter's own spread; pick the fewest levels that keep the offset small enough
        // not to show the taps, then solve for the offset.
        private static void PlanKawase(float sigma, out int levels, out float offset)
        {
            const float largest = 1.7f;
            offset = largest;
            for (levels = 1; levels <= MaxLevels; levels++)
            {
                var a = 0f;
                var b = 4f / 6f; // Output is half size: stretched back by the bilinear filter
                for (var i = 0; i < levels; i++)
                {
                    var texel = Mathf.Pow(4f, i); // squared
                    a += 0.5f * texel;
                    b += 0.25f * texel;
                    if (i == 0) continue;
                    a += 4f * texel / 3f;
                    b += 0.75f * texel;
                }

                offset = Mathf.Sqrt(Mathf.Max(0f, (sigma * sigma - b) / a));
                if (offset <= largest) return;
            }

            levels = MaxLevels;
            offset = largest;
        }

        private void RecordKawase(CommandBuffer cmd, Texture source, int levels, float offset)
        {
            for (var i = 0; i < levels; i++) Target(i, Downsample * 2 << i);
            var d = Downsample;
            var rect = SourceRect(source);
            if (d > 1)
            {
                var shrunk = Target(levels, d); // after the levels
                Draw(cmd, source, shrunk, BoxPass, rect, 0.25f * d * Texel(source), 4);
                source = shrunk;
                rect = Whole;
            }

            for (var i = 0; i < levels; i++)
            {
                var from = i == 0 ? source : _targets[i - 1];
                Draw(cmd, from, _targets[i], DownPass, i == 0 ? rect : Whole, offset * Texel(from), 5);
            }

            for (var i = levels - 1; i > 0; i--)
                Draw(cmd, _targets[i], _targets[i - 1], UpPass, Whole, 0.5f * offset * Texel(_targets[i]), 8);
            Finish(0, d > 1 ? levels + 1 : levels);
        }

        private void RecordGaussian(CommandBuffer cmd, Texture source, float sigma)
        {
            var d = Downsample;
            var from = source;
            var rect = SourceRect(source);
            var first = Target(0, d);
            var second = Target(1, d);
            if (d > 1)
            {
                Draw(cmd, source, first, BoxPass, rect, 0.25f * d * Texel(source), 4);
                from = first;
                rect = Whole;
                // What shrinking and stretching back blur by themselves.
                sigma = Mathf.Sqrt(Mathf.Max(0.01f, sigma * sigma - (d * d - 1) / 12f - d * d / 6f)) / d;
            }

            var count = Weigh(sigma, out var center);
            cmd.SetGlobalVectorArray(TapsId, _taps);
            cmd.SetGlobalFloat(TapCountId, count);
            cmd.SetGlobalFloat(CenterWeightId, center);
            var texel = Texel(from);
            Draw(cmd, from, second, GaussianPass, rect, new Vector2(texel.x, 0f), 1 + 2 * count);
            Draw(cmd, second, first, GaussianPass, Whole, new Vector2(0f, Texel(second).y), 1 + 2 * count);
            Finish(0, 2);
        }

        private int Weigh(float sigma, out float center)
        {
            float G(int x) => Mathf.Exp(-0.5f * x * x / Mathf.Max(1e-4f, sigma * sigma));
            var count = Mathf.Clamp(Mathf.CeilToInt(3f * sigma / 2f), 1, MaxTaps);
            var total = 1f;
            for (var i = 0; i < count; i++)
            {
                float near = G(2 * i + 1), far = G(2 * i + 2), both = near + far;
                _taps[i] = new Vector4(2 * i + 1 + (both > 0f ? far / both : 0f), both, 0f, 0f);
                total += 2f * both;
            }

            for (var i = 0; i < count; i++) _taps[i].y /= total;
            center = 1f / total;
            return count;
        }

        private Vector4 SourceRect(Texture source) => new(
            Area.width / (float)source.width, Area.height / (float)source.height,
            Area.x / (float)source.width, Area.y / (float)source.height);

        private static Vector2 Texel(Texture texture) => new(1f / texture.width, 1f / texture.height);

        private RenderTexture Target(int index, int shrink) =>
            Sized(index, Mathf.Max(1, Area.width / shrink), Mathf.Max(1, Area.height / shrink), false);

        private RenderTexture Sized(int index, int width, int height, bool linear,
            RenderTextureFormat format = RenderTextureFormat.ARGB32)
        {
            if (index < _targets.Count)
            {
                var old = _targets[index];
                if (old.width == width && old.height == height && old.sRGB != linear && old.format == format) return old;
                RenderTexture.ReleaseTemporary(old);
            }

            var target = RenderTexture.GetTemporary(width, height, 0, format,
                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            target.filterMode = FilterMode.Bilinear;
            target.wrapMode = TextureWrapMode.Clamp;
            if (index < _targets.Count) _targets[index] = target;
            else _targets.Add(target);
            return target;
        }

        private void Finish(int output, int used)
        {
            Output = _targets[output];
            for (var i = _targets.Count - 1; i >= used; i--)
            {
                RenderTexture.ReleaseTemporary(_targets[i]);
                _targets.RemoveAt(i);
            }
        }

        private void Draw(CommandBuffer cmd, Texture from, RenderTexture to, int pass, Vector4 rect, Vector2 step, int samples)
        {
            // Never loaded: a phone's GPU would otherwise read the old contents back first.
            cmd.SetRenderTarget(to, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store);
            cmd.SetGlobalTexture(SourceId, from);
            cmd.SetGlobalVector(RectId, rect);
            cmd.SetGlobalVector(StepId, step);
            cmd.DrawProcedural(Matrix4x4.identity, _material, pass, MeshTopology.Triangles, 3);
            var pixels = (double)to.width * to.height;
            _cost.Passes++;
            _cost.Pixels += pixels;
            _cost.Samples += pixels * samples;
        }
    }
}
