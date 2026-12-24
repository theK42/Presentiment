// The default UI look, faded by a ViewportMask, for what shares a masked area with models.
Shader "Presentiment/UIMasked"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        [HideInInspector] _ZTest ("Depth Test", Float) = 4 // LEqual; Always draws over models
        [HideInInspector] _MaskRect ("Mask Rect", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MaskSize ("Mask Size", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MaskTex ("Mask Shape", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest [_ZTest]
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "ViewportMask.hlsl"

            sampler2D _MainTex;
            sampler2D _MaskTex;
            float4 _MaskRect;
            float4 _MaskSize;

            struct Attributes { float4 position : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float4 screen : TEXCOORD1; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.position);
                output.color = input.color;
                output.uv = input.uv;
                output.screen = ComputeScreenPos(output.position);
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                float4 color = tex2D(_MainTex, input.uv) * input.color;
                color.a *= ViewportMaskAlpha(input.screen.xy / input.screen.w, _MaskRect, _MaskSize, _MaskTex);
                return color;
            }
            ENDCG
        }
    }
}
