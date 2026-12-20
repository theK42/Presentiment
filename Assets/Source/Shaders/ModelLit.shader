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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "ModelLighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
            CBUFFER_END

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; };
            struct Varyings { float4 position : SV_POSITION; float3 normal : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position.xyz);
                output.normal = TransformObjectToWorldNormal(input.normal);
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                return float4(ShadeModel(_Color.rgb, input.normal), 1);
            }
            ENDHLSL
        }
    }
}
