// Outlines found in a picture of the model's pieces, depths and normals: where one thing ends in front of another,
// where two pieces meet, and at creases. Drawn clean, or as if by hand.
Shader "Hidden/Presentiment/Outline Lines"
{
    Properties
    {
        [NoScaleOffset] _NormalMap ("Normals", 2D) = "bump" {}
        _LineColor ("Color", Color) = (0.05, 0.05, 0.12, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass // 0: the picture to look for edges in
        {
            Name "Surfaces"
            HLSLPROGRAM
            #pragma vertex LookVertex
            #pragma fragment frag
            #include "LookCommon.hlsl"

            float4 _SurfacesOf; // subtracted from depths; then multiplies them; added to pieces. See OutlinePass, ModelLines

            float4 frag(LookVaryings input) : SV_Target
            {
                float3 normal = TransformWorldToViewDir(LookNormal(input));
                float depth = (-TransformWorldToView(input.world).z - _SurfacesOf.x) * _SurfacesOf.y;
                return float4(normal.xy, depth, input.vertexData.x + 1 + _SurfacesOf.z);
            }
            ENDHLSL
        }

        Pass // 1: the lines
        {
            Name "Lines"
            ZTest Always ZWrite Off Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "LookCommon.hlsl"

            float4 _LineColor;
            float4 _LineShape;    // radius of the outline in pixels, of inner lines relative to it, least cosine that is no crease, depth step
            float4 _LineLight;    // xy: towards the light on the screen; z: how much thinner lines are on that side
            float4 _Sketch;       // x: 1 for drawn by hand; y: wobble in screen heights; z: changes the drawing; w: grain
            #include "OutlineLines.hlsl"

            float4 vert(uint id : SV_VertexID) : SV_POSITION
            {
                return float4((id == 1 ? 3 : -1), (id == 2 ? 3 : -1), UNITY_NEAR_CLIP_VALUE, 1);
            }

            float4 frag(float4 position : SV_POSITION) : SV_Target
            {
                LineScale = _SurfacesSize.y;
                LineTeeth = 1080 / _SurfacesSize.y;
                LineWobble = _Sketch.y * _SurfacesSize.y;
                LineLight = _LineLight.xy;
                return float4(_LineColor.rgb, _LineColor.a * Ink(position.xy));
            }
            ENDHLSL
        }
    }
}
