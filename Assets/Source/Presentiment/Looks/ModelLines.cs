using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Presentiment
{
    // Clean or sketched lines for one model, wherever it is drawn, UI included. All of a camera's models that have
    // them are first drawn to one picture of pieces, depths and normals; then a rectangle just around each finds its
    // lines there (OutlineModel.shader). Those are ordinary renderers, so masks and draw order work as for any model.
    //
    // Not for a camera that writes depth to alpha for a lens blur: the lines would change it.
    public class ModelLines : MonoBehaviour
    {
        private const int Owners = 120; // a half-size float holds whole numbers up to 2048, and each has 16
        private static readonly int BoundsCenterId = Shader.PropertyToID("_BoundsCenter");
        private static readonly int BoundsExtentsId = Shader.PropertyToID("_BoundsExtents");
        private static readonly List<ModelLines> All = new();
        private static readonly Plane[] Planes = new Plane[6];
        private static MaterialPropertyBlock _block;
        private static SurfacesPass _pass;
        private static Mesh _square;
        private static int _nextOwner;

        public MeshRenderer Rectangle { get; private set; }

        private MeshFilter _model;
        private MeshRenderer _renderer;
        private Material _surfaces;
        private float _owner;

        // surfaces: a material of OutlineLines.shader, for the picture. lines: one of OutlineModel.shader, or a
        // mask's copy of it.
        public static ModelLines Add(MeshRenderer model, Material surfaces, Material lines)
        {
            if (!model.TryGetComponent(out ModelLines it)) it = model.gameObject.AddComponent<ModelLines>();
            it.Show(surfaces, lines);
            return it;
        }

        private void Show(Material surfaces, Material lines)
        {
            _surfaces = surfaces;
            _model = GetComponent<MeshFilter>();
            _renderer = GetComponent<MeshRenderer>();
            if (Rectangle == null)
            {
                _owner = 16f * (_nextOwner++ % Owners);
                var go = new GameObject("Lines", typeof(MeshFilter), typeof(MeshRenderer)) { layer = gameObject.layer };
                go.transform.SetParent(transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = Square;
                Rectangle = go.GetComponent<MeshRenderer>();
                Rectangle.shadowCastingMode = ShadowCastingMode.Off;
            }

            var bounds = _model.sharedMesh.bounds;
            Rectangle.sharedMaterial = lines;
            Rectangle.sortingOrder = _renderer.sortingOrder;
            // Its corners are placed by the shader; this is for culling, with some room for the lines.
            Rectangle.localBounds = new Bounds(bounds.center, bounds.size * 1.2f);
            _block ??= new MaterialPropertyBlock();
            _block.SetVector(BoundsCenterId, new Vector4(bounds.center.x, bounds.center.y, bounds.center.z, _owner));
            _block.SetVector(BoundsExtentsId, bounds.extents);
            Rectangle.SetPropertyBlock(_block);
        }

        private static Mesh Square
        {
            get
            {
                if (_square != null) return _square;
                _square = new Mesh
                {
                    name = "Lines", hideFlags = HideFlags.DontSave,
                    vertices = new[] { new Vector3(-1f, -1f), new Vector3(-1f, 1f), new Vector3(1f, -1f), new Vector3(1f, 1f) },
                    triangles = new[] { 0, 1, 2, 2, 1, 3 },
                };
                return _square;
            }
        }

        private void OnEnable()
        {
            if (All.Count == 0) RenderPipelineManager.beginCameraRendering += Enqueue;
            All.Add(this);
        }

        private void OnDisable()
        {
            All.Remove(this);
            if (All.Count == 0) RenderPipelineManager.beginCameraRendering -= Enqueue;
        }

        private static void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            _pass ??= new SurfacesPass();
            _pass.Models.Clear();
            GeometryUtility.CalculateFrustumPlanes(camera, Planes);
            foreach (var it in All)
                if (it._surfaces != null && (camera.cullingMask & (1 << it.gameObject.layer)) != 0 && it._renderer.enabled
                    && GeometryUtility.TestPlanesAABB(Planes, it._renderer.bounds))
                    _pass.Models.Add(it);
            if (_pass.Models.Count > 0) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_pass);
        }

        private class SurfacesPass : ScriptableRenderPass
        {
            private static readonly int SurfacesId = Shader.PropertyToID("_Surfaces");
            private static readonly int SizeId = Shader.PropertyToID("_SurfacesSize");

            public readonly List<ModelLines> Models = new();

            private class Data
            {
                public readonly List<(Mesh Mesh, Matrix4x4 Place, Material Material, Vector4 Of)> Items = new();
                public Vector4 Size;
            }

            public SurfacesPass() => renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var camera = frame.Get<UniversalCameraData>();
                var target = camera.cameraTargetDescriptor;
                var surfaces = graph.CreateTexture(new TextureDesc(target.width, target.height)
                {
                    name = "Model surfaces", format = GraphicsFormat.R16G16B16A16_SFloat, clearBuffer = true, clearColor = Color.clear,
                });
                var depth = graph.CreateTexture(new TextureDesc(target.width, target.height)
                {
                    name = "Model surfaces depth", format = GraphicsFormat.D32_SFloat, clearBuffer = true,
                });

                using var builder = graph.AddRasterRenderPass<Data>("Model surfaces", out var data);
                data.Size = new Vector4(target.width, target.height, 0f, 0f);
                data.Items.Clear();
                var view = camera.camera.worldToCameraMatrix;
                foreach (var it in Models)
                {
                    var place = it._renderer.localToWorldMatrix;
                    var bounds = it._model.sharedMesh.bounds;
                    var size = bounds.extents.magnitude * place.GetColumn(1).magnitude;
                    // Depths from its own middle and in its own size: they keep their precision far from the camera, and
                    // the step that makes a line is the same however large it is.
                    var middle = -view.MultiplyPoint3x4(place.MultiplyPoint3x4(bounds.center)).z;
                    data.Items.Add((it._model.sharedMesh, place, it._surfaces, new Vector4(middle, 1f / Mathf.Max(size, 1e-6f), it._owner, 0f)));
                }

                builder.SetRenderAttachment(surfaces, 0);
                builder.SetRenderAttachmentDepth(depth);
                builder.AllowPassCulling(false);
                builder.AllowGlobalStateModification(true);
                builder.SetGlobalTextureAfterPass(surfaces, SurfacesId);
                builder.SetRenderFunc(static (Data d, RasterGraphContext context) =>
                {
                    context.cmd.SetGlobalVector(SizeId, d.Size);
                    foreach (var (mesh, place, material, of) in d.Items)
                    {
                        context.cmd.SetGlobalVector(OutlinePass.SurfacesOfId, of);
                        context.cmd.DrawMesh(mesh, place, material, 0, 0);
                    }
                });
            }
        }
    }
}
