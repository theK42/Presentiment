// Glazed pottery in a photographer's studio: a coloured body under a clear, slightly uneven coat.
Shader "Presentiment/Look Realistic"
{
    Properties
    {
        _Color ("Color", Color) = (0.12, 0.31, 0.31, 1)
        _ShadeColor ("Shade", Color) = (0.1,0.1,0.2,1)
        _LightColor ("Light", Color) = (1,1,1,1)
        _GroundColor ("Ground", Color) = (1,1,1,1)
        _Roughness ("Roughness", Range(0, 1)) = 0.04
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

                float lit = saturate((dot(normal, toLight) + 0.12) / 1.12); // a large light reaches a little around
                lit *= LookSoftShadow(input.world, normal, 0.10);

                // Glaze runs off edges and pools in corners, where it is darker.
                float3 body = _Color.rgb * lerp(float3(0.30, 0.50, 0.58), float3(1.25, 1.10, 1.02), smoothstep(0.25, 1.0, open));
                // Light lost between surfaces is partly made up by light of their own colour bouncing around.
                float3 closed = max(open, ((open * (2.0404 * body - 0.3324) + (-4.7951 * body + 0.6417)) * open + (2.7552 * body + 0.6903)) * open);
                float3 diffuse = body * (lit * LookKey * float3(1.0, 0.96, 0.90) * 2.1 + StudioDiffuse(normal) * (closed * 1.35 + 0.08));

                // The surface of a fired glaze is never quite flat. In object space it would need another
                // input; the texture's is close enough at this size.
                float2 ripple = float2(Noise2(input.uv * 90), Noise2(input.uv * 90 + 57)) - 0.5;
                float3 coat = _Detail > 0.5 ? normalize(normal + 0.014 * (input.tangent.xyz * ripple.x + cross(input.normal, input.tangent.xyz) * ripple.y)) : normal;
                float facing = saturate(dot(coat, view));
                float fresnel = 0.045 + 0.955 * pow(1 - facing, 5) * (1 - 0.6 * _Roughness);
                float3 mirrored = reflect(-view, coat);
                // What the pot itself hides from the reflection.
                float seen = saturate(pow(facing + open, 2) - 1 + open);
                float3 reflected = Studio(mirrored, _Roughness) * seen;

                float3 color = diffuse * (1 - fresnel) + reflected * fresnel;
                return LookOutput(Film(color * 0.85), input);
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
