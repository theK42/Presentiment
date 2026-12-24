// Blends two full-screen renders (the old world in _MainTex, the new one in _TexB) for a
// screen transition. One shader for every kind, chosen by _Mode, so it adds no variants.
//   _Params: x = softness of the edge, y = width of black between the two (wipe), z = angle in
//   degrees (wipe), w = screen aspect. Lengths are in screen heights.
Shader "Presentiment/Transition"
{
    Properties
    {
        [PerRendererData] _MainTex ("From", 2D) = "black" {}
        _TexB ("To", 2D) = "black" {}
        _Progress ("Progress", Range(0, 1)) = 0
        _Mode ("Kind", Float) = 0
        _Params ("Softness, Gap, Angle, Aspect", Vector) = (0.05, 0, 45, 1.78)
        _Center ("Iris Center", Vector) = (0.5, 0.5, 0, 0)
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

            sampler2D _MainTex;
            sampler2D _TexB;
            float _Progress;
            float _Mode;
            float4 _Params;
            float4 _Center;

            struct Attributes { float4 position : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float3 a = tex2D(_MainTex, uv).rgb;
                float3 b = tex2D(_TexB, uv).rgb;
                float p = _Progress;
                float soft = max(_Params.x, 0.002);
                float aspect = _Params.w;
                float3 color;

                if (_Mode < 0.5)
                {
                    // Crossfade: straight from one to the other, nothing in between.
                    color = lerp(a, b, p);
                }
                else if (_Mode < 1.5)
                {
                    // Fade to black and back: the old one down to black, then the new one up.
                    color = p < 0.5 ? a * (1 - 2 * p) : b * (2 * p - 1);
                }
                else if (_Mode < 3.5)
                {
                    // Irises: a circle in screen heights, big enough at its largest to cover the corners.
                    float2 center = _Center.xy;
                    float radius = length(max(center, 1 - center) * float2(aspect, 1));
                    float dist = length((uv - center) * float2(aspect, 1));
                    if (_Mode < 2.5)
                    {
                        // Closes on the old one until it is black, then opens on the new one.
                        float k = p < 0.5 ? 1 - 2 * p : 2 * p - 1;
                        float r = (radius + soft) * k;
                        float inside = 1 - smoothstep(r - soft, r, dist);
                        color = (p < 0.5 ? a : b) * inside;
                    }
                    else
                    {
                        // The new one grows out of a point, over the old one: no black at all.
                        float r = (radius + soft) * p;
                        color = lerp(a, b, 1 - smoothstep(r - soft, r, dist));
                    }
                }
                else
                {
                    // Wipe: a line crossing the screen at an angle, the new one behind it. A gap
                    // leaves a band of black between the two; with none they meet exactly.
                    float angle = radians(_Params.z);
                    float2 dir = float2(cos(angle), sin(angle));
                    float t = dot((uv - 0.5) * float2(aspect, 1), dir);
                    float half = 0.5 * (abs(dir.x) * aspect + abs(dir.y));
                    float gap = _Params.y * 0.5;
                    float reach = half + gap + soft;
                    float d = t - lerp(-reach, reach, p);
                    float wa = smoothstep(gap - soft, gap + soft, d);
                    float wb = smoothstep(gap - soft, gap + soft, -d);
                    color = a * wa + b * wb;
                }

                return float4(color, 1);
            }
            ENDCG
        }
    }
}
