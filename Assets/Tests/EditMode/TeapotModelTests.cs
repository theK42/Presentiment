using Heartwood.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Presentiment.Tests
{
    public class TeapotModelTests
    {
        [Test]
        public void MeshFitsABallAroundTheOrigin()
        {
            var furthest = 0f;
            foreach (var v in Teapots.Mesh.vertices) furthest = Mathf.Max(furthest, v.magnitude);
            Assert.AreEqual(1f, furthest, 1e-3f);
            Assert.AreEqual(0f, Teapots.Mesh.bounds.center.magnitude, 1e-3f);
        }

        // In a fading mask both depths must be there before either is blended, all after the canvas.
        [Test]
        public void MaskedCopiesOfEveryLookDrawInOrder()
        {
            var canvas = new GameObject("Canvas", typeof(Canvas));
            try
            {
                var go = new GameObject("Mask", typeof(RectTransform), typeof(ViewportMask));
                go.transform.SetParent(canvas.transform, false);
                var mask = go.GetComponent<ViewportMask>();
                var hullDepth = mask.Material(Teapots.Hull(0.003f, true));
                var hull = mask.Material(Teapots.Hull(0.003f));
                var sketch = mask.Material(Teapots.Lines(0.003f, true));
                Assert.IsTrue(sketch.IsKeywordEnabled("_MASKED"));
                Assert.Greater(hullDepth.renderQueue, (int)RenderQueue.Transparent);
                Assert.IsTrue(hull.IsKeywordEnabled("_MASKED"));
                for (var look = 0; look < Teapots.Looks; look++)
                {
                    var model = mask.Material(Teapots.Material(look));
                    Assert.IsTrue(model.IsKeywordEnabled("_MASKED"), model.shader.name);
                    Assert.AreEqual((float)BlendMode.SrcAlpha, model.GetFloat("_SrcBlend"));
                    Assert.Greater(model.renderQueue, hullDepth.renderQueue);
                    Assert.Greater(sketch.renderQueue, model.renderQueue);
                    Assert.GreaterOrEqual(hull.renderQueue, model.renderQueue);
                }
            }
            finally
            {
                Object.DestroyImmediate(canvas);
            }
        }

        [Test]
        public void ShadersKeepToTheirVariantBudgets()
        {
            foreach (var report in ShaderBudget.InspectAll("Assets/Source/Shaders"))
                Assert.IsFalse(report.Over, report.ToString());
        }
    }
}
