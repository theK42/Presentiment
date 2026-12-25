// Opaque shader for models drawn by a MeshRenderer.
Shader "Presentiment/ModelLit"
{
    Properties { _Color ("Color", Color) = (1, 0.6, 0.2, 1) }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _ADDITIONAL_LIGHTS _FORWARD_PLUS
            #pragma multi_compile_fragment _ _LIGHT_LAYERS
            #define PRESENTIMENT_URP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "ModelLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; };
            struct Varyings { float4 position : SV_POSITION; float3 normal : TEXCOORD0; float3 world : TEXCOORD1; float fog : TEXCOORD2; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position.xyz);
                output.normal = TransformObjectToWorldNormal(input.normal);
                output.world = TransformObjectToWorld(input.position.xyz);
                output.fog = ComputeFogFactor(output.position.z);
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                return float4(ShadeModelScene(_Color.rgb, input.normal, input.world, input.position, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
