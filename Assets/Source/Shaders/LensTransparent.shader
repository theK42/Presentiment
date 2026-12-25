// Glass and soft glowing particles for a world seen through a lens blur (LensRunner). One blend covers
// both: colour is premultiplied, and what adds light without covering anything has no alpha.
// Which passes are on is LensTransparency's business; there are no variants.
Shader "Presentiment/LensTransparent"
{
    Properties
    {
        _Color ("Color", Color) = (0.6, 0.85, 1, 0.35)
        _Particle ("Particle", Float) = 0 // 1: vertices are quads around a centre, with size in uv.z
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        ZWrite Off

        HLSLINCLUDE
        #pragma vertex vert
        #pragma fragment frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float _Particle;
        CBUFFER_END

        float4 _ModelLensDepth; // depth = raw * x - y; see LensPlane
        float4 _ModelLensPlane;
        float4 _ModelLensShape; // x = largest blur, y = sharp, z = pixels per unit at distance 1, w = 1: particles blur themselves

        struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float3 uv : TEXCOORD0; float4 color : COLOR; };
        struct Varyings
        {
            float4 position : SV_POSITION;
            float3 normal : TEXCOORD0;
            float3 view : TEXCOORD1;
            float2 corner : TEXCOORD2; // in standard deviations
            float4 color : COLOR;
        };

        float LensDepth(float raw)
        {
        #if !UNITY_REVERSED_Z
            raw = 1 - raw;
        #endif
            return raw * _ModelLensDepth.x - _ModelLensDepth.y;
        }

        Varyings vert(Attributes input)
        {
            Varyings output;
            float3 world = TransformObjectToWorld(input.position.xyz);
            output.position = TransformWorldToHClip(world);
            output.normal = TransformObjectToWorldNormal(input.normal);
            output.view = GetWorldSpaceViewDir(world);
            output.corner = 0;
            output.color = _Color;
            if (_Particle > 0.5)
            {
                float4 clip = output.position;
                float size = input.uv.z * _ModelLensShape.z / clip.w; // standard deviation, in pixels
                float wide = size;
                if (_ModelLensShape.w > 0.5)
                {
                    // A blurred Gaussian is a wider, dimmer one: exact, and it costs only the pixels it covers.
                    float raw = clip.z / clip.w;
                #if !UNITY_REVERSED_Z
                    raw = raw * 0.5 + 0.5;
                #endif
                    float2 screen = float2(clip.x, clip.y * _ProjectionParams.x) / clip.w * 0.5 + 0.5;
                    float x = dot(_ModelLensPlane.xy, screen) + _ModelLensPlane.z + _ModelLensPlane.w * LensDepth(raw);
                    float blur = _ModelLensShape.x * max(0, abs(x) - _ModelLensShape.y); // with no upper limit
                    wide = sqrt(size * size + blur * blur);
                }
                output.corner = (input.uv.xy * 2 - 1) * 3;
                output.position.xy += output.corner * wide * 2 / _ScreenParams.xy * clip.w;
                output.color = input.color * _Color * (size * size / (wide * wide));
            }
            return output;
        }

        // Premultiplied. Alpha is how much of what is behind it hides.
        float4 Shade(Varyings input)
        {
            if (_Particle > 0.5)
                return float4(input.color.rgb * exp(-0.5 * dot(input.corner, input.corner)), 0);
            float facing = abs(dot(normalize(input.normal), normalize(input.view)));
            float rim = pow(1 - facing, 3);
            float cover = saturate(_Color.a + rim * 0.6);
            return float4(lerp(_Color.rgb, 1, rim * 0.6) * cover, cover);
        }
        ENDHLSL

        Pass
        {
            Name "Over the picture, leaving the depth in its alpha"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            float4 frag(Varyings input) : SV_Target { return Shade(input); }
            ENDHLSL
        }

        Pass
        {
            Name "Replacing that depth"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ColorMask A
            HLSLPROGRAM
            float4 frag(Varyings input) : SV_Target
            {
                float4 color = Shade(input);
                clip(max(color.a, max(color.r, max(color.g, color.b))) - 0.1);
                return saturate(LensDepth(input.position.z));
            }
            ENDHLSL
        }

        Pass
        {
            Name "To a layer of its own"
            Tags { "LightMode" = "LensLayer" }
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            struct Layer { float4 color : SV_Target0; float4 depth : SV_Target1; };
            Layer frag(Varyings input)
            {
                Layer output;
                output.color = Shade(input);
                // The nearest glass decides, premultiplied by how much of it there is.
                float weight = saturate(4 * output.color.a);
                output.depth = float4(saturate(LensDepth(input.position.z)) * weight, weight, 0, weight);
                return output;
            }
            ENDHLSL
        }

        Pass
        {
            // Particles that have blurred themselves, so they mustn't be again with what is around them.
            Name "To a picture of what adds light"
            Tags { "LightMode" = "LensGlow" }
            Blend One One
            HLSLPROGRAM
            float4 frag(Varyings input) : SV_Target { return Shade(input); }
            ENDHLSL
        }
    }
}
