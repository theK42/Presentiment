using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Presentiment
{
    // Strips a camera down to what it draws: no depth or opaque texture, post-processing, shadows,
    // MSAA or HDR, and the first renderer in the pipeline asset that has no renderer features.
    //
    // The pipeline asset's settings and the default renderer's features (here the PC renderer's
    // SSAO) apply to every camera, even one that draws nothing: an empty black-clear camera still
    // ran SSAO and its blurs, a colour downsample and a final blit, and allocated screen-sized
    // targets, for about 0.8 ms a frame. Use this on cameras that clear, letterbox or draw only
    // simple unlit or per-camera-lit content.
    public static class LeanCamera
    {
        // The renderer to use: the first with no features, or -1 for the camera's default.
        public static int Renderer
        {
            get
            {
                if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset asset) return -1;
                var list = asset.rendererDataList;
                for (var i = 0; i < list.Length; i++)
                    if (list[i] != null && list[i].rendererFeatures.Count == 0)
                        return i;
                return -1;
            }
        }

        public static void Apply(Camera camera)
        {
            var data = camera.GetUniversalAdditionalCameraData();
            var renderer = Renderer;
            if (renderer >= 0) data.SetRenderer(renderer);
            data.requiresDepthOption = CameraOverrideOption.Off;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.antialiasing = AntialiasingMode.None;
            data.dithering = false;
            data.stopNaN = false;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.allowDynamicResolution = false;
            camera.useOcclusionCulling = false;
        }
    }
}
