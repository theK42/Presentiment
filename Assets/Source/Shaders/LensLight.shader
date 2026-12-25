// Small bright lights as a lens shows them: each a quad with the lens's own shape on it, as wide as its
// blur and dimmer to match, so nothing needs to be blurred. LensLights.cs draws them, after the world, and
// says what the values mean.
Shader "Presentiment/LensLight"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend One One
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5 // for Gather
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4x4 _LightWorld, _LightViewProjection;
            float4 _LightEncode;  // depth = raw * x - y, as in the picture's alpha; see LensPlane
            float4 _LightPlane;
            float4 _LightShape;   // x = largest blur in pixels, y = sharp, z = pixels per unit at distance 1, w = brightness
            float4 _LightLens;    // x = blades, or 0 for a round lens; y = their angle; z = looks for what hides a light
            float4 _LightSize;    // xy = the picture's, zw = one over it
            TEXTURE2D(_LightPicture);

            struct Attributes { float4 position : POSITION; float3 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 offset : TEXCOORD0;             // from the light, in pixels, up positive
                nointerpolation float4 light : TEXCOORD1; // xy = its place in pixels, z = depth, w = the lens's x
                nointerpolation float4 shape : TEXCOORD2; // x = radius of the blur, y = softness, z = to the blades, w = how much a shape
                nointerpolation float3 color : COLOR;
            };

            float LensX(float2 pixel, float depth)
            {
                float x = dot(_LightPlane.xy, pixel * _LightSize.zw) + _LightPlane.z + _LightPlane.w * depth;
                return sign(x) * max(0, abs(x) - _LightShape.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                float4 clip = mul(_LightViewProjection, mul(_LightWorld, float4(input.position.xyz, 1)));
                float raw = clip.z / clip.w;
            #if !UNITY_REVERSED_Z
                raw = 0.5 - 0.5 * raw;
            #endif
            #if UNITY_UV_STARTS_AT_TOP
                float up = -1;
            #else
                float up = 1;
            #endif
                float2 middle = (0.5 + 0.5 * float2(1, up) * clip.xy / clip.w) * _LightSize.xy;
                float depth = raw * _LightEncode.x - _LightEncode.y;
                float x = LensX(middle, depth);

                // A uniform lens twice as wide as a Gaussian one's deviation blurs as much.
                float radius = 2 * _LightShape.x * abs(x);
                float size = input.uv.z * _LightShape.z / clip.w;
                float soft = max(size, 0.7); // smaller than that, it would twinkle as it moves
                float wide2 = soft * soft + 0.25 * radius * radius;

                // The blades' distance that gives them a circle's area, and so its brightness.
                float blades = _LightLens.x;
                float part = blades > 2.5 ? PI / blades : 0;
                float reach = blades > 2.5 ? sqrt(part / tan(part)) : 1;
                float corner = reach / cos(part);
                float shaped = smoothstep(1, 3, radius / soft);

                float light = _LightShape.w * size * size; // over 2 pi, all there is of it
                float most = light * lerp(1 / wide2, 2 / (radius * radius + soft * soft), shaped);
                float reaches = max(radius * corner + 3.5 * soft, shaped < 1 ? 4 * sqrt(wide2) : 0);
                // Nothing for what is behind the camera, or too dim to see.
                if (clip.w <= 0.01 || most * Max3(input.color.r, input.color.g, input.color.b) < 0.0005) reaches = 0;

                output.offset = (input.uv.xy * 2 - 1) * reaches;
                output.position = float4(clip.xy / clip.w + output.offset * 2 * _LightSize.zw * float2(1, up), 0.5, 1);
                if (reaches == 0) output.position = float4(-2, -2, 0.5, 1);
                output.light = float4(middle, depth, x);
                output.shape = float4(radius, soft, radius * reach, shaped);
                output.color = input.color.rgb * light;
                return output;
            }

            float Depth(float2 pixel)
            {
                return SAMPLE_TEXTURE2D_LOD(_LightPicture, sampler_PointClamp, pixel * _LightSize.zw, 0).a;
            }

            // Light that lands here went through one point of the lens. What is on its way there hides it, and
            // the lens's x says where in the sharp picture that would be seen. So go to places along the way,
            // take what is seen there, and look again exactly where that would have to be to be in the way.
            float Hidden(float2 pixel, float2 offset, float4 light, float radius)
            {
                const float close = 0.006; // more than the picture's depth is rounded by
                int looks = (int)_LightLens.z;
                // How far a thing with an x of 1 is moved by being seen from that point.
                float2 moved = offset / max(radius, length(offset)) * sign(light.w) * 2 * _LightShape.x;
                float to = max(1, light.w);
                float hidden = 0;
                for (int i = 0; i < max(looks, 1); i++)
                {
                    float2 place = pixel;
                    float there = 0;
                    if (looks > 0)
                    {
                        float x = looks == 1 ? 0 : lerp(light.w, to, i / (looks - 1.0));
                        there = Depth(pixel - moved * x);
                        if (there <= light.z + close) continue;
                        place = pixel - moved * LensX(pixel - moved * x, there);
                    }

                    // The four pixels around it, each in the way or not, so that the edge of what is there is smooth.
                    float4 depths = GATHER_ALPHA_TEXTURE2D(_LightPicture, sampler_PointClamp, place * _LightSize.zw);
                    float4 hides = depths > light.z + close;
                    // Something nearer still may cover it there, and it most likely goes on behind that.
                    if (looks > 0) hides *= _LightPlane.w * (depths - there) > -0.1;
                    float2 part = frac(place - 0.5);
                    float2 rows = lerp(hides.wx, hides.zy, part.x); // lower, upper
                    hidden = max(hidden, lerp(rows.x, rows.y, part.y));
                }
                return hidden;
            }

            // How much of a Gaussian is inside a straight edge, near enough; `past` in deviations.
            float Inside(float past)
            {
                past = clamp(past, -6, 6);
                return 1 / (1 + exp(past * (1.5976 + 0.07056 * past * past)));
            }

            float4 frag(Varyings input) : SV_Target
            {
                float radius = input.shape.x, soft = input.shape.y;
                float2 p = input.offset * (input.light.w > 0 ? -1 : 1); // nearer than the focus it is upside down
                float away = length(p);
                float inside;
                if (_LightLens.x > 2.5)
                {
                    float sector = 2 * PI / _LightLens.x;
                    float angle = atan2(p.y, p.x) - _LightLens.y;
                    angle = abs(angle - sector * round(angle / sector));
                    // The nearest blade, and the next one as far as it makes a corner let through the part of the
                    // light that is inside the corner's angle: so corners are as round as the light is large.
                    inside = Inside((away * cos(angle) - input.shape.z) / soft)
                        * pow(Inside((away * cos(sector - angle) - input.shape.z) / soft), -log2(1 - 2 / _LightLens.x));
                }
                else inside = Inside((away - input.shape.z) / soft);

                // The shape's edge is as soft as the light is large.
                float flat = 2 * inside / (radius * radius + soft * soft);
                float wide2 = soft * soft + 0.25 * radius * radius;
                float round_ = max(0, exp(-0.5 * away * away / wide2) - 0.000335) / wide2; // 0 at the edge of the quad
                float amount = lerp(round_, flat, input.shape.w);
                UNITY_BRANCH
                if (amount * Max3(input.color.r, input.color.g, input.color.b) < 0.0002) return 0;
                float2 pixel = input.light.xy + input.offset;
                return float4(input.color * amount * (1 - Hidden(pixel, input.offset, input.light, radius)), 0);
            }
            ENDHLSL
        }
    }
}
