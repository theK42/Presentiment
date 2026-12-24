// Lays down a model's depth before Model's masked variant blends it, so that in a soft edge only the
// front surface shows through, not the far side of the model too.
Shader "Presentiment/ModelMaskedDepth"
{
    Properties
    {
        [HideInInspector] _MaskRect ("Mask Rect", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MaskSize ("Mask Size", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MaskTex ("Mask Shape", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+1" "RenderType" = "Transparent" }
        Pass
        {
            ColorMask 0
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "ViewportMask.hlsl"
            #include "CellClip.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MaskRect;
                float4 _MaskSize;
            CBUFFER_END
            sampler2D _MaskTex;

            struct Varyings { float4 position : SV_POSITION; float4 screen : TEXCOORD0; };

            Varyings vert(float4 position : POSITION)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position.xyz);
                output.screen = ComputeScreenPos(output.position);
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                // The cell too, or it would hide the neighbours' models.
                float2 screenUV = input.screen.xy / input.screen.w;
                clip(ViewportMaskAlpha(screenUV, _MaskRect, _MaskSize, _MaskTex) * CellAlpha(screenUV) - 1.0 / 255);
                return 0;
            }
            ENDHLSL
        }
    }
}
