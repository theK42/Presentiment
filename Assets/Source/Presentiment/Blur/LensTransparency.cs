using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Presentiment
{
    // What transparent things do about a lens blur, which has room for one depth per pixel.
    public enum LensTransparency
    {
        Behind,  // nothing: they are blurred as much as what is behind them
        Nearest, // glass replaces the depth: what is behind is blurred as much as it is
        Layer,   // glass is drawn apart, blurred by its own depth, and laid over the rest
        // In the last two, particles are drawn apart as wider, dimmer ones, which needs no blurring.
    }

    // Draws a camera's transparent things into textures of their own, against the depth its opaque ones
    // left, while that still exists.
    public sealed class LensLayer : IDisposable
    {
        public RenderTexture Color { get; private set; } // premultiplied
        public RenderTexture Depth { get; private set; } // x = depth as LensPlane has it, times y; y = how much there is
        public RenderTexture Glow { get; private set; }  // particles, which blur themselves: to be added
        public bool GlassApart, ParticlesApart;
        public bool Enabled => GlassApart || ParticlesApart;

        private readonly Camera _camera;
        private readonly Pass _pass;
        private RTHandle _color, _depth, _glow;

        public LensLayer(Camera camera)
        {
            _camera = camera;
            _pass = new Pass(this);
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        // Which of LensTransparent's passes draw.
        public static void Apply(Material material, LensTransparency transparency)
        {
            var particle = material.GetFloat("_Particle") > 0.5f;
            var apart = transparency == LensTransparency.Layer || particle && transparency == LensTransparency.Nearest;
            material.SetShaderPassEnabled("UniversalForward", !apart);
            material.SetShaderPassEnabled("SRPDefaultUnlit", !apart && transparency == LensTransparency.Nearest);
            material.SetShaderPassEnabled("LensLayer", apart && !particle);
            material.SetShaderPassEnabled("LensGlow", apart && particle);
        }

        public void Resize(int width, int height, int msaa)
        {
            var any = Color != null ? Color : Glow;
            if (any != null && any.width == width && any.height == height && any.antiAliasing == msaa
                && Color != null == GlassApart && Glow != null == ParticlesApart) return;
            Release();
            if (ParticlesApart)
            {
                Glow = Create(width, height, msaa, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                _glow = RTHandles.Alloc(Glow);
            }

            if (!GlassApart) return;
            Color = Create(width, height, msaa, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Depth = Create(width, height, msaa, RenderTextureFormat.RGHalf, RenderTextureReadWrite.Linear); // 8 bits show as stripes
            _color = RTHandles.Alloc(Color);
            _depth = RTHandles.Alloc(Depth);
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            Release();
        }

        private static RenderTexture Create(int width, int height, int msaa, RenderTextureFormat format, RenderTextureReadWrite space)
        {
            var texture = RenderTexture.GetTemporary(width, height, 0, format, space, msaa); // as the depth they are drawn against
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            return texture;
        }

        private void Release()
        {
            _color?.Release();
            _depth?.Release();
            _glow?.Release();
            _color = _depth = _glow = null;
            foreach (var texture in new[] { Color, Depth, Glow })
                if (texture != null) RenderTexture.ReleaseTemporary(texture);
            Color = Depth = Glow = null;
        }

        private void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (Enabled && camera == _camera)
                camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_pass);
        }

        private class Pass : ScriptableRenderPass
        {
            private static readonly ShaderTagId GlassTag = new("LensLayer"), ParticleTag = new("LensGlow");

            private class Data
            {
                public RendererListHandle List;
            }

            private readonly LensLayer _layer;

            public Pass(LensLayer layer)
            {
                _layer = layer;
                renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (_layer._color != null) Draw(renderGraph, frameData, "Lens glass", GlassTag, _layer._color, _layer._depth);
                if (_layer._glow != null) Draw(renderGraph, frameData, "Lens particles", ParticleTag, _layer._glow);
            }

            private static void Draw(RenderGraph renderGraph, ContextContainer frameData, string name, ShaderTagId tag,
                RTHandle first, RTHandle second = null)
            {
                var resources = frameData.Get<UniversalResourceData>();
                var drawing = RenderingUtils.CreateDrawingSettings(tag, frameData.Get<UniversalRenderingData>(),
                    frameData.Get<UniversalCameraData>(), frameData.Get<UniversalLightData>(), SortingCriteria.CommonTransparent);
                var filtering = new FilteringSettings(RenderQueueRange.transparent);
                var clear = new ImportResourceParams { clearOnFirstUse = true, clearColor = UnityEngine.Color.clear };
                using var builder = renderGraph.AddRasterRenderPass<Data>(name, out var data);
                data.List = renderGraph.CreateRendererList(
                    new RendererListParams(frameData.Get<UniversalRenderingData>().cullResults, drawing, filtering));
                builder.UseRendererList(data.List);
                builder.SetRenderAttachment(renderGraph.ImportTexture(first, clear), 0);
                if (second != null) builder.SetRenderAttachment(renderGraph.ImportTexture(second, clear), 1);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data d, RasterGraphContext context) => context.cmd.DrawRendererList(d.List));
            }
        }
    }
}
