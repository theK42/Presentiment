// The one shader for 3D models, in the world and in the UI. Which lighting a pixel gets is
// decided per camera (CameraLighting), so one material serves both, at the same time.
//
// Variant budget: 2 (unmasked and masked). Anything that varies by scene, screen or camera
// is a constant, not a keyword. Adding a keyword doubles the budget at least; don't, without
// deciding to. No shadows, additional lights or depth passes yet.
Shader "Presentiment/Model"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.6, 0.2, 1)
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
            Blend [_SrcBlend] [_DstBlend], One [_DstBlend]
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _MASKED
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ModelFeatures.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                MODEL_MASK_FIELDS
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 normal : TEXCOORD0;
                float depth : TEXCOORD1;
            #ifdef _MASKED
                float4 screen : TEXCOORD2;
            #endif
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.position.xyz);
                // Exactly as ModelMaskedDepth computes it, or the depth test against its depth fails.
                output.position = TransformObjectToHClip(input.position.xyz);
                output.normal = TransformObjectToWorldNormal(input.normal);
                output.depth = -TransformWorldToView(world).z;
            #ifdef _MASKED
                output.screen = ComputeScreenPos(output.position);
            #endif
                return output;
            }

            float3 Shade(float3 color, float3 normal, float depth)
            {
                if (ModelSceneLit())
                {
                    Light main = GetMainLight();
                    color *= SampleSH(normal) + main.color * saturate(dot(normal, main.direction));
                    return ModelFog(color, depth);
                }

                float3 toLight, light, ambient;
                ModelUiLight(toLight, light, ambient);
                return color * (ambient + light * saturate(dot(normal, toLight)));
            }

            float4 frag(Varyings input) : SV_Target
            {
                float alpha = 1;
            #ifdef _MASKED
                alpha = ModelMask(input.screen, _MaskRect, _MaskSize);
            #endif
                return float4(Shade(_Color.rgb, normalize(input.normal), input.depth), ModelAlpha(alpha, input.position.z));
            }
            ENDHLSL
        }
    }
}
