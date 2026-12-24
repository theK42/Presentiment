// Opaque black that writes depth ahead of all other geometry, so that whatever is behind it is
// rejected before it is shaded. For letterbox bars on a full-screen camera.
Shader "Presentiment/DepthMask"
{
    SubShader
    {
        Tags { "Queue" = "Geometry-100" "RenderType" = "Opaque" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite On
        ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 vert(float4 position : POSITION) : SV_POSITION { return UnityObjectToClipPos(position); }
            float4 frag() : SV_Target { return float4(0, 0, 0, 1); }
            ENDCG
        }
    }
}
