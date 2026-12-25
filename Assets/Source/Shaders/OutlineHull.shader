// An outline the cheap way: the model once more, inside out and a little larger, behind itself. It needs normals
// that are the same for all vertices in one place, or the hull splits open. It draws where the model ends or overlaps
// itself, but not where two parts meet.
Shader "Presentiment/Outline Hull"
{
    Properties
    {
        _LineColor ("Color", Color) = (0.05, 0.05, 0.12, 1)
        _Width ("Width, in heights of the picture drawn to", Float) = 0.004
        [HideInInspector] _ColorMask ("Channels; 0 for only depth, before a masked outline is blended", Float) = 15
        [HideInInspector] _SrcBlend ("Source Blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination Blend", Float) = 0
        [HideInInspector] _MaskRect ("Mask Rect", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MaskSize ("Mask Size", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MaskTex ("Mask Shape", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry+1" }
        Pass
        {
            Cull Front
            ColorMask [_ColorMask]
            Blend [_SrcBlend] [_DstBlend], One [_DstBlend]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _MASKED
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ModelFeatures.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _LineColor;
                float _Width;
                float _ColorMask;
                MODEL_MASK_FIELDS
            CBUFFER_END

            struct Varyings
            {
                float4 position : SV_POSITION;
                float depth : TEXCOORD0;
            #ifdef _MASKED
                float4 screen : TEXCOORD1;
            #endif
            };

            Varyings vert(float4 position : POSITION, float3 normal : NORMAL)
            {
                Varyings output;
                float4 clip = TransformObjectToHClip(position.xyz);
                float2 away = mul((float3x3)UNITY_MATRIX_VP, TransformObjectToWorldNormal(normal)).xy;
                away.x *= _ScreenParams.x / _ScreenParams.y; // as wide across as up
                away /= max(length(away), 1e-4);
                away.x *= _ScreenParams.y / _ScreenParams.x;
                clip.xy += away * _Width * 2 * clip.w; // times w, so distance doesn't matter
                output.position = clip;
                output.depth = -TransformWorldToView(TransformObjectToWorld(position.xyz)).z;
            #ifdef _MASKED
                output.screen = ComputeScreenPos(clip);
            #endif
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                float alpha = 1;
            #ifdef _MASKED
                alpha = ModelMask(input.screen, _MaskRect, _MaskSize);
            #endif
                return float4(ModelFog(_LineColor.rgb, input.depth), ModelAlpha(alpha, input.position.z));
            }
            ENDHLSL
        }
    }
}
