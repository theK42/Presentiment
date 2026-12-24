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
            // multi_compile, not shader_feature: ViewportMask turns it on at run time, on copies
            // no build can see.
            #pragma multi_compile_local _ _MASKED
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "ViewportMask.hlsl"
            #include "CellClip.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _MaskRect;
                float4 _MaskSize;
                float _SrcBlend;
                float _DstBlend;
            CBUFFER_END
            sampler2D _MaskTex;

            // Set per camera.
            float _PresentimentSceneLight; // > 0.5: lit by the scene
            float _ModelSceneFog;          // > 0.5: the scene has linear fog
            float4 _ModelUiLightDir;       // xyz: towards the UI's light, world space
            float4 _ModelUiLightColor;
            float4 _ModelUiAmbient;        // a > 0.5: the three UI values have been set
            float4 _ModelLensDepth;        // z > 0.5: write depth to alpha, raw * x - y; see LensPlane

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
                if (_PresentimentSceneLight > 0.5)
                {
                    Light main = GetMainLight();
                    color *= SampleSH(normal) + main.color * saturate(dot(normal, main.direction));
                    if (_ModelSceneFog > 0.5)
                        color = lerp(unity_FogColor.rgb, color, saturate(depth * unity_FogParams.z + unity_FogParams.w));
                    return color;
                }

                // With no camera saying otherwise: one fixed light.
                bool set = _ModelUiAmbient.a > 0.5;
                float3 toLight = set ? _ModelUiLightDir.xyz : normalize(float3(-0.4, 0.6, -0.7));
                float3 light = set ? _ModelUiLightColor.rgb : 0.75;
                float3 ambient = set ? _ModelUiAmbient.rgb : 0.25;
                return color * (ambient + light * saturate(dot(normal, toLight)));
            }

            float4 frag(Varyings input) : SV_Target
            {
                float alpha = 1;
            #ifdef _MASKED
                float2 screenUV = input.screen.xy / input.screen.w;
                alpha = ViewportMaskAlpha(screenUV, _MaskRect, _MaskSize, _MaskTex) * CellAlpha(screenUV);
                clip(alpha - 1.0 / 255);
            #endif
                if (_ModelLensDepth.z > 0.5)
                {
                    float raw = input.position.z;
                #if !UNITY_REVERSED_Z
                    raw = 1 - raw;
                #endif
                    alpha = saturate(raw * _ModelLensDepth.x - _ModelLensDepth.y);
                }
                return float4(Shade(_Color.rgb, normalize(input.normal), input.depth), alpha);
            }
            ENDHLSL
        }
    }
}
