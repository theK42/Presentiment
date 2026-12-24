// A deliberately expensive full-screen layer, for fill-rate tests: a per-pixel loop whose result
// is added at a strength too small to see. Writes no depth, so a stack of them is real overdraw,
// and the cost scales with the pixels a camera covers. It does test depth, like any transparent
// thing, so a depth mask over the letterbox bars rejects it there.
Shader "Presentiment/FillLoad"
{
    Properties
    {
        _Iterations ("Loop iterations per pixel", Float) = 64
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        ZTest LEqual
        Blend One One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _Iterations;

            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(float4 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(position);
                output.uv = uv;
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                float acc = input.uv.x + input.uv.y * 1.7;
                [loop] for (int i = 0; i < (int)_Iterations; i++)
                    acc = sin(acc * 1.3 + i) + cos(acc * 0.7 - i * 0.1);
                return float4(frac(acc).xxx * 0.00001, 0);
            }
            ENDCG
        }
    }
}
