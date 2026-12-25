// Shows a picture with a blur that varies across it, by blending between the sharp picture and up
// to three blurred copies: whichever two are nearest to the radius a pixel needs.
//   _LensPlane: the lens formula. x = dot(plane.xy, uv) + plane.z + plane.w * the picture's alpha is
//   how far out of focus a pixel is, where 1 is the largest blur and positive is nearer. See LensPlane.cs.
//   _LensShape: x = how much of that stays sharp, y = the largest radius, z = saturation,
//   w > 0.5 to show the radius itself.
//   _LensSigmas: xyz = the copies' radii, w = how many there are. Radii are in source pixels.
//   w = -1: level 1 is what is behind and level 2 the blurred foreground to lay over it, with its
//   coverage in alpha, both from BlurChain.RecordLayers. What is nearly in focus is in neither: it is
//   laid between them from the sharp picture, by a few taps where level 1's alpha says there are edges.
Shader "Presentiment/Lens"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sharp", 2D) = "black" {}
        _Level1 ("Blurred", 2D) = "black" {}
        _Level2 ("More Blurred", 2D) = "black" {}
        _Level3 ("Most Blurred", 2D) = "black" {}
        _Layer ("Transparent", 2D) = "black" {}
        _LayerDepth ("Transparent Depth", 2D) = "black" {}
        _LayerBlur ("Transparent Blurred", 2D) = "black" {}
        _LayerHidden ("Transparent Hidden", 2D) = "black" {}
        _Glow ("Particles And Lights", 2D) = "black" {}
        _LayerOn ("Glass Apart", Float) = 0
        _GlowOn ("Particles Apart", Float) = 0
        _LensPlane ("Plane", Vector) = (0, 0, 0, 0)
        _LensShape ("Shape", Vector) = (0, 0, 1, 0)
        _LensSigmas ("Sigmas", Vector) = (1, 1, 1, 0)
        _LevelRect1 ("Level 1 UV", Vector) = (1, 1, 0, 0)
        _LevelRect2 ("Level 2 UV", Vector) = (1, 1, 0, 0)
        _LevelRect3 ("Level 3 UV", Vector) = (1, 1, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Opaque" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _MainTex_TexelSize;
            sampler2D _MainTex, _Level1, _Level2, _Level3;
            float4 _LensPlane, _LensShape, _LensSigmas;
            sampler2D _Layer, _LayerDepth, _LayerBlur, _LayerHidden, _Glow; // LensLayer's, and BlurChain.RecordTransparent's
            float _LayerOn, _GlowOn;
            float4 _LevelRect1, _LevelRect2, _LevelRect3;

            struct Attributes { float4 position : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                return output;
            }

            float3 L1(float2 uv) { return tex2Dlod(_Level1, float4(uv * _LevelRect1.xy + _LevelRect1.zw, 0, 0)).rgb; }
            float3 L2(float2 uv) { return tex2Dlod(_Level2, float4(uv * _LevelRect2.xy + _LevelRect2.zw, 0, 0)).rgb; }
            float3 L3(float2 uv) { return tex2Dlod(_Level3, float4(uv * _LevelRect3.xy + _LevelRect3.zw, 0, 0)).rgb; }

            // The middle, and points of a Gaussian of deviation 1.
            static const float2 Points[9] =
            {
                float2(0, 0),
                float2(0.3593, 0.0000), float2(-0.4752, 0.4353),
                float2(0.0757, -0.8624), float2(0.6527, 0.8513),
                float2(-1.2662, -0.2240), float2(1.2869, -0.8186),
                float2(-0.4750, 1.7670), float2(-1.0854, -2.0898)
            };

            // What is nearly in focus around here: its colour, and how much of the pixel it covers.
            float4 Near(float2 uv, float4 sharp, float x, float edges)
            {
                float smallest = _LensSigmas.x;
                float near = saturate(2.5 - 2 * _LensShape.y * saturate(abs(x) - _LensShape.x) / smallest);
                float4 result = float4(sharp.rgb, near);
                UNITY_BRANCH
                if (edges > 0.02)
                {
                    float own = _LensShape.y * saturate(abs(x) - _LensShape.x);
                    float reach = max(0.6, 1.25 * smallest * edges);
                    // Taps this far apart can't show less blur; nor should an edge be sharper than a pixel.
                    float least = max(0.6, 0.6 * reach);
                    float4 sum = 0;
                    float around = 1e-4;
                    for (int t = 0; t < 9; t++)
                    {
                        // Whole pixels: between two, near and far would average to in focus.
                        float2 p = round(Points[t] * reach);
                        float2 at = uv + p * _MainTex_TexelSize.xy;
                        p /= reach;
                        float4 tap = tex2Dlod(_MainTex, float4(at, 0, 0));
                        float there = dot(_LensPlane.xy, at) + _LensPlane.z + _LensPlane.w * tap.a;
                        float sigma = _LensShape.y * saturate(abs(there) - _LensShape.x);
                        float part = saturate(2.5 - 2 * sigma / smallest);
                        float ratio = reach / max(sigma, least);
                        ratio *= ratio;
                        float weight = part * ratio * exp(-0.5 * dot(p, p) * (ratio - 1));
                        sum += float4(tap.rgb, 1) * weight;
                        // Blurred foreground hides what is here, so it says nothing about it.
                        around += weight + (there < 0 ? 1 - part : 0);
                    }
                    result = float4(sum.rgb / max(sum.a, 1e-4), sum.a / around);
                    // Keep the detail of what isn't blurred.
                    result.rgb = lerp(result.rgb, sharp.rgb, near * saturate(1 - own));
                }
                return result;
            }

            float4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float4 sharp = tex2Dlod(_MainTex, float4(uv, 0, 0));
                float x = dot(_LensPlane.xy, uv) + _LensPlane.z + _LensPlane.w * sharp.a;
                float sigma = _LensShape.y * saturate(abs(x) - _LensShape.x);
                // Blend by variance (radius squared), which is what adds up when blurs are mixed.
                float v = sigma * sigma;
                float3 s = _LensSigmas.xyz * _LensSigmas.xyz;
                float count = _LensSigmas.w;
                float3 color;

                // Real branches: without layers, at most two samples besides the sharp one, and eight more at edges in focus.
                UNITY_BRANCH
                if (count < -0.5)
                {
                    float4 front = tex2Dlod(_Level2, float4(uv * _LevelRect2.xy + _LevelRect2.zw, 0, 0));
                    float4 behind = tex2Dlod(_Level1, float4(uv * _LevelRect1.xy + _LevelRect1.zw, 0, 0));
                    float4 near = Near(uv, sharp, x, behind.a);
                    color = lerp(behind.rgb, near.rgb, near.a) * (1 - front.a) + front.rgb;
                    UNITY_BRANCH
                    if (_LayerOn > 0.5)
                    {
                        float4 small = float4(uv * _LevelRect1.xy + _LevelRect1.zw, 0, 0);
                        float4 layer = tex2Dlod(_Layer, float4(uv, 0, 0));
                        float2 depth = tex2Dlod(_LayerDepth, float4(uv, 0, 0)).rg;
                        float there = depth.g > 0.01 ? dot(_LensPlane.xy, uv) + _LensPlane.z + _LensPlane.w * depth.r / depth.g : 0;
                        float blur = _LensShape.y * saturate(abs(there) - _LensShape.x);
                        layer = layer * (1 - saturate(blur * blur / s.x)) + tex2Dlod(_LayerBlur, small);
                        layer *= 1 - tex2Dlod(_LayerHidden, small).r;
                        color = color * (1 - layer.a) + layer.rgb;
                    }
                }
                else if (v < 0.01 || count < 0.5) color = sharp.rgb;
                else if (v < s.x) color = lerp(sharp.rgb, L1(uv), v / s.x);
                else if (count < 1.5) color = L1(uv);
                else if (v < s.y) color = lerp(L1(uv), L2(uv), (v - s.x) / (s.y - s.x));
                else if (count < 2.5) color = L2(uv);
                else if (v < s.z) color = lerp(L2(uv), L3(uv), (v - s.y) / (s.z - s.y));
                else color = L3(uv);

                if (_GlowOn > 0.5) color += tex2Dlod(_Glow, float4(uv, 0, 0)).rgb;
                color = max(0, lerp(dot(color, float3(0.2126, 0.7152, 0.0722)), color, _LensShape.z));
                if (_LensShape.w > 0.5) color = lerp(color, x > 0 ? float3(1, 0, 0.5) : float3(0, 0.3, 1), 0.7 * sigma / max(_LensShape.y, 0.001));
                return float4(color, 1);
            }
            ENDCG
        }
    }
}
