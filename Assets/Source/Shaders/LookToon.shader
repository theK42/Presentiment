// Flat areas of colour with clean edges: light, shade, a deeper shade in corners, and a highlight.
Shader "Presentiment/Look Toon"
{
    Properties
    {
        _Color ("Color", Color) = (0.13, 0.66, 0.66, 1)
        _ShadeColor ("Shade", Color) = (0.07, 0.36, 0.50, 1)
        _LightColor ("Light", Color) = (0.93, 1.0, 0.96, 1)
        _GroundColor ("Ground", Color) = (1,1,1,1)
        _Roughness ("Roughness", Range(0, 1)) = 0.2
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
                float open = _Detail > 0.5 ? SAMPLE_TEXTURE2D(_ExtraMap, sampler_ExtraMap, input.uv).r : input.vertexData.y;
                float3 view = GetWorldSpaceNormalizeViewDir(input.world);
                float3 toLight = LookToLight;

                float facing = dot(normal, toLight);
                float shadow = CrispStep(0.5, LookShadow(input.world, normal), 0.06);
                float lit = CrispStep(0.12, facing, 0.004) * shadow;
                float3 color = lerp(_ShadeColor.rgb * LookFill, _Color.rgb * LookKey, lit);
                color *= lerp(float3(0.62, 0.60, 0.72), 1, CrispStep(0.34, open, 0.01));

                // Light catching the far edge of the shaded side.
                float edge = 1 - dot(normal, view);
                color = lerp(color, _Color.rgb * LookKey * 0.95, 0.55 * (1 - lit) * CrispStep(0.72, edge * smoothstep(-0.1, 0.5, -dot(normal, toLight) + 0.3 * normal.y), 0.01));

                float shine = dot(normal, normalize(toLight + view));
                color = lerp(color, _LightColor.rgb * LookKey, lit * CrispStep(0.975, shine, 0.0012));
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
