using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Presentiment
{
    // Draws one mesh's pieces, depths and normals to a texture, and lines where those change over the picture.
    internal class OutlinePass : ScriptableRenderPass
    {
        private static readonly int SurfacesId = Shader.PropertyToID("_Surfaces");
        private static readonly int SurfacesSizeId = Shader.PropertyToID("_SurfacesSize");

        public static readonly int SurfacesOfId = Shader.PropertyToID("_SurfacesOf");

        private class Data
        {
            public Mesh Mesh;
            public Matrix4x4 Place;
            public Material Material;
            public TextureHandle Surfaces;
            public Vector4 Size;
        }

        public Mesh Mesh;
        public Transform Place;
        public Material Material;

        public OutlinePass() => renderPassEvent = RenderPassEvent.AfterRenderingTransparents;

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var target = frame.Get<UniversalCameraData>().cameraTargetDescriptor;
            var size = new Vector4(target.width, target.height, 0f, 0f);
            var surfaces = graph.CreateTexture(new TextureDesc(target.width, target.height)
            {
                name = "Outline surfaces", format = GraphicsFormat.R16G16B16A16_SFloat, clearBuffer = true, clearColor = Color.clear,
            });
            var depth = graph.CreateTexture(new TextureDesc(target.width, target.height)
            {
                name = "Outline depth", format = GraphicsFormat.D32_SFloat, clearBuffer = true,
            });

            using (var builder = graph.AddRasterRenderPass<Data>("Outline surfaces", out var data))
            {
                data.Mesh = Mesh;
                data.Place = Place.localToWorldMatrix;
                data.Material = Material;
                builder.SetRenderAttachment(surfaces, 0);
                builder.SetRenderAttachmentDepth(depth);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, RasterGraphContext context) =>
                {
                    context.cmd.SetGlobalVector(SurfacesOfId, new Vector4(0f, 1f, 0f, 0f)); // plain depths, of the only model
                    context.cmd.DrawMesh(d.Mesh, d.Place, d.Material, 0, 0);
                });
            }

            using (var builder = graph.AddRasterRenderPass<Data>("Outline lines", out var data))
            {
                data.Material = Material;
                data.Surfaces = surfaces;
                data.Size = size;
                builder.UseTexture(surfaces);
                builder.SetRenderAttachment(frame.Get<UniversalResourceData>().activeColorTexture, 0);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (Data d, RasterGraphContext context) =>
                {
                    context.cmd.SetGlobalTexture(SurfacesId, d.Surfaces);
                    context.cmd.SetGlobalVector(SurfacesSizeId, d.Size);
                    context.cmd.DrawProcedural(Matrix4x4.identity, d.Material, 1, MeshTopology.Triangles, 3);
                });
            }
        }
    }
}
