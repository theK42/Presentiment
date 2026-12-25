// Outlines found in a picture of the model's pieces, depths and normals: where one thing ends in front of another,
// where two pieces meet, and at creases. Drawn clean, or as if by hand.
Shader "Hidden/Presentiment/Outline Lines"
{
    Properties
    {
        [NoScaleOffset] _NormalMap ("Normals", 2D) = "bump" {}
        _LineColor ("Color", Color) = (0.05, 0.05, 0.12, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass // 0: the picture to look for edges in
        {
            Name "Surfaces"
            HLSLPROGRAM
            #pragma vertex LookVertex
            #pragma fragment frag
            #include "LookCommon.hlsl"

            float4 frag(LookVaryings input) : SV_Target
            {
                float3 normal = TransformWorldToViewDir(LookNormal(input));
                return float4(normal.xy, -TransformWorldToView(input.world).z, input.vertexData.x + 1);
            }
            ENDHLSL
        }

        Pass // 1: the lines
        {
            Name "Lines"
            ZTest Always ZWrite Off Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "LookCommon.hlsl"

            TEXTURE2D(_Surfaces);
            float4 _SurfacesSize; // width, height
            float4 _LineColor;
            float4 _LineShape;    // radius of the outline in pixels, of inner lines relative to it, least cosine that is no crease, depth step
            float4 _LineLight;    // xy: towards the light on the screen; z: how much thinner lines are on that side
            float4 _Sketch;       // x: 1 for drawn by hand; y: wobble in screen heights; z: changes the drawing; w: grain

            float4 vert(uint id : SV_VertexID) : SV_POSITION
            {
                return float4((id == 1 ? 3 : -1), (id == 2 ? 3 : -1), UNITY_NEAR_CLIP_VALUE, 1);
            }

            float4 At(float2 pixel)
            {
                return LOAD_TEXTURE2D(_Surfaces, (int2)clamp(pixel, 0, _SurfacesSize.xy - 1));
            }

            float3 Unpack(float4 s) { return float3(s.xy, sqrt(saturate(1 - dot(s.xy, s.xy)))); }

            // How much of a line covers a pixel: the share of a disc around it that is something else says how
            // far away the edge is.
            float Line(float2 pixel, float radius)
            {
                float4 here = At(pixel);
                float3 normal = Unpack(here);
                float outer = 0, inner = 0;
                float2 towards = 0;
                const int taps = 24;
                for (int i = 0; i < taps; i++)
                {
                    float2 offset;
                    sincos(i * 2.39996323, offset.y, offset.x);
                    offset *= sqrt((i + 0.5) / taps);
                    float4 there = At(pixel + offset * radius);
                    // The outline, and one part well in front of another.
                    bool edge = (here.w < 0.5) != (there.w < 0.5)
                        || (here.w > 0.5 && there.w > 0.5 && abs(here.z - there.z) > _LineShape.w);
                    if (edge)
                    {
                        outer++;
                        // Out of the model, from either side of its edge.
                        towards += (there.w < 0.5 || (here.w > 0.5 && there.z > here.z)) ? offset : -offset;
                    }

                    there = At(pixel + offset * radius * _LineShape.y);
                    inner += here.w > 0.5 && there.w > 0.5
                        && (abs(here.w - there.w) > 0.5 || dot(normal, Unpack(there)) < _LineShape.z);
                }

                float side = dot(towards, _LineLight.xy) / max(length(towards), 1e-3); // 1 on the lit side
                float thin = 0.04 + 0.22 * _LineLight.z * saturate(side * 0.5 + 0.5);
                return max(smoothstep(thin, thin + 0.14, outer / taps), smoothstep(0.08, 0.26, inner / taps));
            }

            float Drawn(float2 pixel, float seed)
            {
                float2 p = pixel / _SurfacesSize.y;
                float2 slow = float2(Noise2(p * 7 + seed), Noise2(p * 7 + seed + 40)) - 0.5;
                float2 quick = float2(Noise2(p * 38 + seed), Noise2(p * 38 + seed + 40)) - 0.5;
                float2 moved = pixel + (slow * 2 + quick * 0.35) * _Sketch.y * _SurfacesSize.y;
                float pressure = Noise2(p * 5 + seed * 3 + 9);
                float ink = Line(moved, _LineShape.x * lerp(0.55, 1.1, pressure));
                // Graphite catches on the paper's teeth, more so under a light hand.
                float2 q = pixel * 1080 / _SurfacesSize.y;
                float teeth = 0.55 * Noise2(q * 0.55) + 0.45 * Noise2(q * 0.23 + 11);
                float grain = smoothstep(-0.15, 0.3, lerp(0.35, 0.85, pressure) - teeth * _Sketch.w);
                return ink * grain * smoothstep(0.12, 0.42, pressure);
            }

            float4 frag(float4 position : SV_POSITION) : SV_Target
            {
                float2 pixel = position.xy;
                float ink;
                if (_Sketch.x > 0.5)
                {
                    // Gone over twice, not quite in the same place.
                    float a = Drawn(pixel, _Sketch.z), b = Drawn(pixel, _Sketch.z + 19);
                    ink = 1 - (1 - 0.85 * a) * (1 - 0.7 * b);
                }
                else
                    ink = Line(pixel, _LineShape.x);
                return float4(_LineColor.rgb, _LineColor.a * ink);
            }
            ENDHLSL
        }
    }
}
