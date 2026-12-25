// Paint. The strokes are in the normal map (NormalPainter), so whole strokes catch the light together; this
// mixes a colour for each from a few on the palette, warm in the light and cool out of it.
Shader "Presentiment/Look Painted"
{
    Properties
    {
        _Color ("Color", Color) = (0.11, 0.50, 0.52, 1)
        _ShadeColor ("Shade", Color) = (0.10, 0.13, 0.33, 1)
        _LightColor ("Light", Color) = (0.72, 0.86, 0.66, 1)
        _GroundColor ("Ground", Color) = (0.86, 0.56, 0.38, 1)
        _Roughness ("Roughness", Range(0, 1)) = 0.3
        [NoScaleOffset] _NormalMap ("Normals", 2D) = "bump" {}
        [NoScaleOffset] _ExtraMap ("Occlusion, or strokes", 2D) = "white" {}
        _Detail ("Use the maps", Float) = 1
        [HideInInspector] _Look ("Look", Float) = 0
        [HideInInspector] _SrcBlend ("Source Blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination Blend", Float) = 0
        [HideInInspector] _MaskRect ("Mask Rect", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MaskSize ("Mask Size", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MaskTex ("Mask Shape", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend], One [_DstBlend]
            HLSLPROGRAM
            #pragma vertex LookVertex
            #pragma fragment frag
            #pragma multi_compile_local _ _MASKED
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "LookCommon.hlsl"

            float4 frag(LookVaryings input) : SV_Target
            {
                LookLight();
                float3 normal = LookNormal(input);
                float4 stroke = _Detail > 0.5 ? SAMPLE_TEXTURE2D(_ExtraMap, sampler_ExtraMap, input.uv) : float4(0.5, 0.5, 0.5, input.vertexData.y);
                float3 view = GetWorldSpaceNormalizeViewDir(input.world);
                float3 toLight = LookToLight;

                float value = dot(normal, toLight) * 0.5 + 0.5;
                value = min(value, lerp(0.42, 1, smoothstep(0.2, 0.8, LookShadow(input.world, normal))));
                value *= lerp(0.45, 1, smoothstep(0.1, 0.8, stroke.a));
                value += (stroke.r - 0.5) * 0.12;

                // A painter mixes a few values, not all of them.
                const float steps = 6;
                float at = value * steps;
                value = (floor(at) + smoothstep(0.3, 0.7, frac(at))) / steps;

                float3 color = lerp(_ShadeColor.rgb, _Color.rgb, smoothstep(0.18, 0.62, value));
                color = lerp(color, _LightColor.rgb, 0.75 * smoothstep(0.66, 1.0, value));
                // Light back up from the ground, on what faces it.
                color += _GroundColor.rgb * 0.22 * saturate(-normal.y + 0.15) * stroke.a;
                color = lerp(color, color * float3(1.25, 0.98, 0.78), saturate(stroke.g * 2 - 1) * 0.55);
                color = lerp(color, color * float3(0.80, 0.94, 1.28), saturate(1 - stroke.g * 2) * 0.55);

                float shine = dot(normal, normalize(toLight + view));
                color = lerp(color, float3(1.0, 0.95, 0.82), 0.9 * smoothstep(0.965, 0.980, shine) * smoothstep(0.4, 0.6, value)
                    // Not where one stroke blends into the next, whose normals pass through the highlight.
                    * smoothstep(0.014, 0.004, fwidth(shine)));

                color *= lerp(LookFill, LookKey, smoothstep(0.3, 0.7, value));
                color *= 1 + (stroke.b - 0.5) * 0.22; // thicker and thinner paint along the bristles
                color *= PaperGrain(input.position.xy, 0.12);
                return LookOutput(color, input);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            // The far side casts, so the near one's facets can't shadow themselves.
            Cull Front
            HLSLPROGRAM
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #include "LookShadow.hlsl"
            ENDHLSL
        }
    }
}
