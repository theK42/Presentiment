using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Presentiment
{
    // How Presentiment/Model and the looks light whatever this camera draws: by the scene, or by a light of
    // the camera's own (for UI). Put one on each camera that draws models.
    [RequireComponent(typeof(Camera))]
    public class CameraLighting : MonoBehaviour
    {
        public bool SceneLight;
        public Vector3 LightDirection = new(-0.4f, 0.6f, -0.7f); // towards the light, world space
        public Color LightColor = new Color(0.75f, 0.75f, 0.75f).gamma;
        public Color Ambient = new Color(0.25f, 0.25f, 0.25f).gamma;

        // For a lens blur: Presentiment/Model writes depth to alpha as this says. See LensPlane.
        [System.NonSerialized] public Vector4 LensDepth;
        public static readonly int LensDepthId = Shader.PropertyToID("_ModelLensDepth");
        public static readonly int SceneLightId = Shader.PropertyToID("_PresentimentSceneLight");

        [System.NonSerialized] public Vector4 LensPlane, LensShape; // for LensTransparent.shader, which says what they are
        private static readonly int LensPlaneId = Shader.PropertyToID("_ModelLensPlane");
        private static readonly int LensShapeId = Shader.PropertyToID("_ModelLensShape");

        private static readonly int AmbientId = Shader.PropertyToID("_ModelUiAmbient");

        private Camera _camera;
        private Pass _pass;

        private void OnEnable()
        {
            _camera = GetComponent<Camera>();
            _pass ??= new Pass(this);
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            // Or models drawn by cameras without one of these would keep this light, even after its demo is gone.
            Shader.SetGlobalVector(AmbientId, Vector4.zero);
        }

        private void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera == _camera) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_pass);
        }

        // A pass, not Shader.SetGlobal calls, so that the values stay in order with this
        // camera's draws.
        private class Pass : ScriptableRenderPass
        {
            private static readonly int FogId = Shader.PropertyToID("_ModelSceneFog");
            private static readonly int DirectionId = Shader.PropertyToID("_ModelUiLightDir");
            private static readonly int ColorId = Shader.PropertyToID("_ModelUiLightColor");

            private class Data
            {
                public float SceneLight, Fog;
                public Vector4 Direction, Color, Ambient, LensDepth, LensPlane, LensShape;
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
                data.LensDepth = _lighting.LensDepth;
                data.LensPlane = _lighting.LensPlane;
                data.LensShape = _lighting.LensShape;
                builder.AllowGlobalStateModification(true);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data d, UnsafeGraphContext context) =>
                {
                    context.cmd.SetGlobalFloat(SceneLightId, d.SceneLight);
                    context.cmd.SetGlobalFloat(FogId, d.Fog);
                    context.cmd.SetGlobalVector(DirectionId, d.Direction);
                    context.cmd.SetGlobalVector(ColorId, d.Color);
                    context.cmd.SetGlobalVector(AmbientId, d.Ambient);
                    context.cmd.SetGlobalVector(LensDepthId, d.LensDepth);
                    context.cmd.SetGlobalVector(LensPlaneId, d.LensPlane);
                    context.cmd.SetGlobalVector(LensShapeId, d.LensShape);
                });
            }
        }
    }
}
