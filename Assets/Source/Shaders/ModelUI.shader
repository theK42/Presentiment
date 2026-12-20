// The same shading for a mesh drawn by a CanvasRenderer. The canvas needs the Normal channel.
Shader "Presentiment/ModelUI"
{
    Properties { _Color ("Color", Color) = (1, 0.6, 0.2, 1) }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Cull Back
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "ModelLighting.hlsl"

            float4 _Color;

            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; };
            struct Varyings { float4 position : SV_POSITION; float3 normal : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.position);
                output.normal = UnityObjectToWorldNormal(input.normal);
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                return float4(ShadeModel(_Color.rgb, input.normal), 1);
            }
            ENDCG
        }
    }
}
