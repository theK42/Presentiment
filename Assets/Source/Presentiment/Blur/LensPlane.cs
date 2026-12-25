using UnityEngine;

namespace Presentiment
{
    // The lens formula: how blurred a pixel is, as a linear function of its position on screen and depth.
    //
    //     x = A * u + B * v + C + D * depth    (u, v: 0..1)   1 is the largest blur; positive is nearer
    //     sigma = Largest * clamp01(|x| - Sharp)              than the focus, negative beyond it
    //
    // Raw depth is linear in 1/z, and so is the blur of a point at z; and on any plane 1/z is linear in
    // screen position. So depth of field is A = B = 0, a tilted focus plane uses all four constants, and
    // fake tilt shift is D = 0.
    //
    // `depth` isn't raw depth itself but the part of its range that matters here, 0 to 1, which
    // Model.shader writes to the picture's alpha as Encode says. URP throws away the depth buffer of a
    // camera that draws to a texture, and on a phone storing and reading it back would cost more.
    public struct LensPlane
    {
        public float A, B, C, D;
        public float Sharp;    // of x, on each side of the focus, that isn't blurred at all
        public float Largest;  // standard deviation, in source pixels
        public Vector4 Encode; // depth = raw * x - y (1 at the near plane); z = 1 if depth is needed

        // A sharp band across the screen. Lengths are in screen heights; the angle is the band's, in
        // degrees anticlockwise from level.
        public static LensPlane Band(Vector2 center, float angle, float band, float falloff, float aspect, float largest)
        {
            falloff = Mathf.Max(0.001f, falloff);
            var radians = angle * Mathf.Deg2Rad;
            var across = new Vector2(-Mathf.Sin(radians) * aspect, Mathf.Cos(radians)) / falloff;
            return new LensPlane
            {
                A = across.x, B = across.y, C = -Vector2.Dot(across, center),
                Sharp = 0.5f * band / falloff, Largest = largest,
            };
        }

        // A real lens, focused on a plane that crosses the middle of the view at a distance. The plane
        // faces the camera unless tilted: a positive tilt leans its top towards the camera, and angle
        // turns the line it tilts about. With allDepths `depth` also tells apart what is farther away than where
        // the blur is at its largest, at some cost in precision. Aperture is the lens's radius, as a standard deviation, in world units.
        public static LensPlane Focus(Camera camera, float aspect, float distance, float tilt, float angle, float aperture,
            float height, float largest, bool allDepths = false)
        {
            var half = Mathf.Tan(0.5f * camera.fieldOfView * Mathf.Deg2Rad);
            float near = 1f / camera.nearClipPlane, far = 1f / camera.farClipPlane;
            largest = Mathf.Max(0.01f, largest);
            // Blur over 1/z, in units of the largest blur.
            var k = Mathf.Max(1e-5f, aperture * height / (2f * half * largest));
            var slope = Slope(tilt, angle);
            float a = -k * 2f * slope.x * half * aspect / distance, b = -k * 2f * slope.y * half / distance;
            var c = k * far - k / distance - 0.5f * (a + b);
            var d = k * (near - far);

            // The depths at which the blur is at its largest over the whole screen, or beyond.
            var least = c + Mathf.Min(0f, a) + Mathf.Min(0f, b);
            var most = c + Mathf.Max(0f, a) + Mathf.Max(0f, b);
            var from = allDepths ? 0f : Mathf.Clamp01((-1f - most) / d);
            var to = Mathf.Clamp((1f - least) / d, from + 1e-5f, 1f + 1e-5f);
            var range = to - from;
            return new LensPlane
            {
                A = a, B = b, C = c + d * from, D = d * range, Largest = largest,
                Encode = new Vector4(1f / range, from / range, 1f, 0f),
            };
        }

        // For depth that no blur depends on: 0 as far as can be, 1 at a distance.
        public static Vector4 EncodeBeyond(Camera camera, float distance)
        {
            float near = 1f / camera.nearClipPlane, far = 1f / camera.farClipPlane;
            return new Vector4((near - far) / Mathf.Max(1e-4f, 1f / distance - far), 0f, 1f, 0f);
        }

        // The focus plane's 1/z is (1 + dot(slope, xy / z)) / distance.
        public static Vector2 Slope(float tilt, float angle)
        {
            var tangent = Mathf.Tan(Mathf.Clamp(tilt, -85f, 85f) * Mathf.Deg2Rad);
            return tangent * new Vector2(-Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad));
        }

        // What a camera sees from one point of such a lens: everything on the focus plane stays where it
        // was. Averaged over the lens, this is the real picture. Multiply the projection by it.
        public static Matrix4x4 Through(Vector2 point, float distance, float tilt, float angle)
        {
            var slope = Slope(tilt, angle);
            var shear = Matrix4x4.identity;
            for (var row = 0; row < 2; row++)
            {
                var o = point[row] / distance;
                shear[row, 0] += o * slope.x;
                shear[row, 1] += o * slope.y;
                shear[row, 2] = -o; // view space looks down -z
                shear[row, 3] = -point[row];
            }

            return shear;
        }

        // Points spread as a Gaussian of standard deviation 1.
        public static Vector2 Spread(int i, int count)
        {
            var radius = Mathf.Sqrt(-2f * Mathf.Log(1f - (i + 0.5f) / count));
            var angle = i * 2.39996323f;
            return radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        public float X(Vector2 uv, float depth = 0f) => A * uv.x + B * uv.y + C + D * depth;

        public float Sigma(Vector2 uv, float depth = 0f) => Largest * Mathf.Clamp01(Mathf.Abs(X(uv, depth)) - Sharp);

        public Vector4 Plane => new(A, B, C, D);
    }
}
