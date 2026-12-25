using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Presentiment
{
    // Small lights, drawn as the shape a lens gives them (LensLight.shader). Each costs the pixels it covers,
    // so many large discs cost more than one blur of the whole picture; see Measure.
    public sealed class LensLights : IDisposable
    {
        public int Blades;             // the lens's: 0 for a round one, or 3 and up
        public float Angle;            // of the blades, in degrees
        public float Brightness = 1f;
        public int Looks = 4;          // for what hides a light, each up to two samples; 0 only looks at its own pixel

        private static readonly int WorldId = Shader.PropertyToID("_LightWorld");
        private static readonly int ViewProjectionId = Shader.PropertyToID("_LightViewProjection");
        private static readonly int EncodeId = Shader.PropertyToID("_LightEncode");
        private static readonly int PlaneId = Shader.PropertyToID("_LightPlane");
        private static readonly int ShapeId = Shader.PropertyToID("_LightShape");
        private static readonly int LensId = Shader.PropertyToID("_LightLens");
        private static readonly int SizeId = Shader.PropertyToID("_LightSize");
        private static readonly int PictureId = Shader.PropertyToID("_LightPicture");

        private readonly Transform _root;
        private readonly Material _material;
        private readonly Mesh _mesh;
        private readonly Vector4[] _lights; // where, and how large

        // `lights` are places from `root` and sizes, as the standard deviation of a Gaussian.
        public LensLights(Transform root, Material material, Vector4[] lights, Color[] colors)
        {
            _root = root;
            _material = material;
            _lights = lights;
            var positions = new Vector3[lights.Length * 4];
            var uvs = new Vector3[positions.Length];
            var tints = new Color[positions.Length];
            var triangles = new int[lights.Length * 6];
            for (var i = 0; i < positions.Length; i++)
            {
                positions[i] = lights[i / 4];
                uvs[i] = new Vector3(i & 1, (i >> 1) & 1, lights[i / 4].w);
                tints[i] = colors[i / 4].linear;
            }

            for (var i = 0; i < triangles.Length; i++) triangles[i] = i / 6 * 4 + (i % 6) switch { 0 => 0, 1 or 4 => 1, 5 => 3, _ => 2 };
            _mesh = new Mesh { name = "Lights", indexFormat = IndexFormat.UInt32, vertices = positions, colors = tints, triangles = triangles };
            _mesh.SetUVs(0, uvs);
        }

        // Adds the lights to `target` as the camera sees them. `picture` is what it drew, with depth in alpha.
        public void Draw(CommandBuffer cmd, Camera camera, Texture picture, RenderTexture target, LensPlane lens, bool sharp = false)
        {
            cmd.SetRenderTarget(target);
            cmd.SetGlobalMatrix(WorldId, _root.localToWorldMatrix);
            cmd.SetGlobalMatrix(ViewProjectionId, GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix);
            cmd.SetGlobalVector(EncodeId, lens.Encode);
            cmd.SetGlobalVector(PlaneId, lens.Plane);
            cmd.SetGlobalVector(ShapeId, new Vector4(sharp ? 0f : lens.Largest, lens.Sharp, PixelsPerUnit(camera, target.height), Brightness));
            // In a fake everything at a pixel is blurred as much, so there is no telling what is on the way.
            cmd.SetGlobalVector(LensId, new Vector4(Blades, Angle * Mathf.Deg2Rad, sharp || lens.D == 0f ? 0f : Looks, 0f));
            cmd.SetGlobalVector(SizeId, new Vector4(target.width, target.height, 1f / target.width, 1f / target.height));
            cmd.SetGlobalTexture(PictureId, picture);
            cmd.DrawMesh(_mesh, Matrix4x4.identity, _material, 0, 0);
        }

        // About how much drawing them takes: pixels are those of their quads that are on screen, and samples the most
        // it can be.
        public BlurCost Measure(Camera camera, LensPlane lens, int width, int height)
        {
            var pixels = 0.0;
            var perUnit = PixelsPerUnit(camera, height);
            var toClip = GL.GetGPUProjectionMatrix(camera.projectionMatrix, false) * camera.worldToCameraMatrix * _root.localToWorldMatrix;
            var part = Blades > 2 ? Mathf.PI / Blades : 0f;
            var corner = Blades > 2 ? Mathf.Sqrt(part / Mathf.Tan(part)) / Mathf.Cos(part) : 1f;
            foreach (var light in _lights)
            {
                var clip = toClip * new Vector4(light.x, light.y, light.z, 1f);
                if (clip.w <= 0.01f) continue;
                var raw = SystemInfo.usesReversedZBuffer ? clip.z / clip.w : 0.5f - 0.5f * clip.z / clip.w;
                var middle = new Vector2(0.5f + 0.5f * clip.x / clip.w, 0.5f + 0.5f * clip.y / clip.w);
                var x = Mathf.Max(0f, Mathf.Abs(lens.X(middle, raw * lens.Encode.x - lens.Encode.y)) - lens.Sharp);
                var radius = 2f * lens.Largest * x;
                var soft = Mathf.Max(0.7f, light.w * perUnit / clip.w);
                var reach = Mathf.Max(radius * corner + 3.5f * soft, radius < 3f * soft ? 4f * Mathf.Sqrt(soft * soft + 0.25f * radius * radius) : 0f);
                float Across(float at, float size) => Mathf.Max(0f, Mathf.Min(size, at * size + reach) - Mathf.Max(0f, at * size - reach));
                pixels += Across(middle.x, width) * Across(middle.y, height);
            }

            return new BlurCost { Passes = 1, Pixels = pixels, Samples = pixels * (lens.D == 0f || Looks < 1 ? 1 : 2 * Looks) };
        }

        // A point of the lens, spread evenly over its shape; `lens` has the same area whatever its blades.
        public Vector2 Point(int i, int count)
        {
            if (Blades < 3)
            {
                var around = i * 2.39996323f;
                return Mathf.Sqrt((i + 0.5f) / count) * new Vector2(Mathf.Cos(around), Mathf.Sin(around));
            }

            // One triangle of the shape for each blade, in turn.
            var part = Mathf.PI / Blades;
            var corner = Mathf.Sqrt(part / Mathf.Tan(part)) / Mathf.Cos(part);
            var k = i / Blades + 0.5f; // each has its own even spread
            float a = Mathf.Repeat(k * 0.7548777f + (i % Blades) * 0.618f, 1f), b = Mathf.Repeat(k * 0.5698403f + (i % Blades) * 0.414f, 1f);
            if (a + b > 1f) (a, b) = (1f - a, 1f - b);
            var from = Angle * Mathf.Deg2Rad + (2 * (i % Blades) - 1) * part;
            Vector2 Corner(float angle) => corner * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            return a * Corner(from) + b * Corner(from + 2f * part);
        }

        public void Dispose() => UnityEngine.Object.Destroy(_mesh);

        private static float PixelsPerUnit(Camera camera, int height) =>
            0.5f * height / Mathf.Tan(0.5f * camera.fieldOfView * Mathf.Deg2Rad);
    }
}
