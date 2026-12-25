using UnityEngine;
using UnityEngine.UI;

namespace Presentiment
{
    // Draws a 3D mesh as a UI element by handing it straight to the CanvasRenderer. The mesh
    // is in its own units; scale the transform to size it. There is no depth buffer, so only
    // back-face culling hides surfaces: a mesh that overlaps itself draws in triangle order.
    [RequireComponent(typeof(CanvasRenderer))]
    public class CanvasMeshGraphic : MaskableGraphic
    {
        private Mesh _mesh;

        public void SetMesh(Mesh mesh)
        {
            _mesh = mesh;
            SetVerticesDirty();
        }

        protected override void UpdateGeometry() => canvasRenderer.SetMesh(_mesh);
    }
}
