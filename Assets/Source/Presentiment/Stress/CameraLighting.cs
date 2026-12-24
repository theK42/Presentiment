using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Presentiment
{
    // How Presentiment/Model lights whatever this camera draws: by the scene, or by a light of
    // the camera's own (for UI). Put one on each camera that draws models.
    [RequireComponent(typeof(Camera))]
    public class CameraLighting : MonoBehaviour
    {
        public bool SceneLight;
        public Vector3 LightDirection = new(-0.4f, 0.6f, -0.7f); // towards the light, world space
        public Color LightColor = new Color(0.75f, 0.75f, 0.75f).gamma;
        public Color Ambient = new Color(0.25f, 0.25f, 0.25f).gamma;

        private Camera _camera;
        private Pass _pass;

        private void OnEnable()
        {
            _camera = GetComponent<Camera>();
            _pass ??= new Pass(this);
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        private void OnDisable() => RenderPipelineManager.beginCameraRendering -= Enqueue;

        private void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera == _camera) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_pass);
        }

        // A pass, not Shader.SetGlobal calls, so that the values stay in order with this
        // camera's draws.
        private class Pass : ScriptableRenderPass
        {
            private static readonly int SceneLightId = Shader.PropertyToID("_PresentimentSceneLight");
            private static readonly int FogId = Shader.PropertyToID("_ModelSceneFog");
            private static readonly int DirectionId = Shader.PropertyToID("_ModelUiLightDir");
            private static readonly int ColorId = Shader.PropertyToID("_ModelUiLightColor");
            private static readonly int AmbientId = Shader.PropertyToID("_ModelUiAmbient");

            private class Data
            {
                public float SceneLight, Fog;
                public Vector4 Direction, Color, Ambient;
            }

            private readonly CameraLighting _lighting;

            public Pass(CameraLighting lighting)
            {
                _lighting = lighting;
                renderPassEvent = RenderPassEvent.BeforeRendering;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                using var builder = renderGraph.AddUnsafePass<Data>("Camera lighting", out var data);
                data.SceneLight = _lighting.SceneLight ? 1f : 0f;
                data.Fog = RenderSettings.fog && RenderSettings.fogMode == FogMode.Linear ? 1f : 0f;
                data.Direction = _lighting.LightDirection.normalized;
                data.Color = _lighting.LightColor.linear;
                data.Ambient = _lighting.Ambient.linear;
                data.Ambient.w = 1f;
                builder.AllowGlobalStateModification(true);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) =>
                {
                    context.cmd.SetGlobalFloat(SceneLightId, d.SceneLight);
                    context.cmd.SetGlobalFloat(FogId, d.Fog);
                    context.cmd.SetGlobalVector(DirectionId, d.Direction);
                    context.cmd.SetGlobalVector(ColorId, d.Color);
                    context.cmd.SetGlobalVector(AmbientId, d.Ambient);
                });
            }
        }
    }
}
