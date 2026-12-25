// The lines of OutlineLines for one model: a rectangle just around it on the screen, in the model's own place in the
// draw order, so masks, cells and other UI treat them as they do the model. Needs ModelLines, which draws the picture
// they are found in and keeps this rectangle on the model.
// Variant budget: 2 (unmasked and masked).
Shader "Presentiment/Outline Model"
{
    Properties
    {
        _LineColor ("Color", Color) = (0.10, 0.06, 0.14, 0.95)
        _Width ("Width, in heights of the picture drawn to", Float) = 0.004
        _Taper ("How much thinner towards the light", Range(0, 1)) = 0.6
        _Hand ("Drawn by hand", Float) = 1
        _Wobble ("How far lines stray, in widths", Float) = 1.1
        _Redraw ("New drawings a second", Float) = 6
        _Teeth ("1080 / the screen's height", Float) = 1
        [HideInInspector] _Skip ("Look first whether there can be a line; 0 to compare", Float) = 1
        [HideInInspector] _SrcBlend ("Source Blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination Blend", Float) = 0
        [HideInInspector] _MaskRect ("Mask Rect", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MaskSize ("Mask Size", Vector) = (0, 0, 0, 0)
        [HideInInspector] _MaskTex ("Mask Shape", 2D) = "white" {}
    }
    SubShader
    {
        // After models, masked or not, and after the canvas behind them, or it would cover lines outside the model.
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+4" }
        Pass
        {
            ZWrite Off Cull Off
            // Covers more of what is behind, for a render texture. So it can't be used where alpha is depth (LensPlane).
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ _MASKED
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.thek42.heartwood.graphics/Shaders/ModelFeatures.hlsl"
            #include "Noise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _LineColor;
                float _Width;
                float _Taper;
                float _Hand;
                float _Wobble;
                float _Redraw;
                float _Teeth;
                float _Skip;
                MODEL_MASK_FIELDS
            CBUFFER_END

            // Per model.
            float4 _BoundsCenter; // w: owner, as in the picture
            float4 _BoundsExtents;

            static float4 _LineShape, _LineLight, _Sketch;

            #define LINES_OF_ONE_MODEL
            #include "OutlineLines.hlsl"

            struct Varyings
            {
                float4 position : SV_POSITION;
                nointerpolation float4 place : TEXCOORD0; // the model's middle and size in pixels; z: size
                nointerpolation float2 light : TEXCOORD1;
            #ifdef _MASKED
                float4 screen : TEXCOORD2;
            #endif
            };

            // Clip space to pixels of the target, as SV_Position counts them.
            float2 Pixels(float2 ndc)
            {
            #if UNITY_UV_STARTS_AT_TOP
                ndc.y = -ndc.y;
            #endif
                return (ndc * 0.5 + 0.5) * _SurfacesSize.xy;
            }

            Varyings vert(float4 corner : POSITION) // -1 to 1
            {
                float2 low = 1e9, high = -1e9;
                float nearest = -1e9;
                for (int i = 0; i < 8; i++)
                {
                    float3 at = _BoundsCenter.xyz + _BoundsExtents.xyz * (float3(i & 1, (i >> 1) & 1, i >> 2) * 2 - 1);
                    float4 clip = TransformObjectToHClip(at);
                    float2 ndc = clip.xy / clip.w;
                    low = min(low, ndc);
                    high = max(high, ndc);
                #if UNITY_REVERSED_Z
                    nearest = max(nearest, clip.z / clip.w);
                #else
                    nearest = max(nearest, -clip.z / clip.w);
                #endif
                }

                // Room for lines outside the model, and for them to stray.
                float reach = _Width * _SurfacesSize.y * (1.2 + 1.2 * _Hand * _Wobble) + 2;
                float2 margin = reach * 2 / _SurfacesSize.xy;
                low -= margin;
                high += margin;

                Varyings output;
            #if !UNITY_REVERSED_Z
                nearest = -nearest;
            #endif
                output.position = float4(lerp(low, high, corner.xy * 0.5 + 0.5), nearest, 1);

                float4 middle = TransformObjectToHClip(_BoundsCenter.xyz);
                float size = length(TransformObjectToWorldDir(float3(0, 1, 0), false)) * length(_BoundsExtents.xyz);
                output.place = float4(Pixels(middle.xy / middle.w), size * abs(UNITY_MATRIX_P._m11) / middle.w * _SurfacesSize.y, 0);

                float3 toLight, unused, unused2;
                ModelUiLight(toLight, unused, unused2);
                if (ModelSceneLit()) toLight = _MainLightPosition.xyz;
                float2 light = mul((float3x3)UNITY_MATRIX_VP, toLight).xy * _SurfacesSize.xy;
            #if UNITY_UV_STARTS_AT_TOP
                light.y = -light.y;
            #endif
                output.light = light / max(length(light), 1e-4);
            #ifdef _MASKED
                output.screen = ComputeScreenPos(output.position);
            #endif
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                float alpha = 1;
            #ifdef _MASKED
                alpha = ModelMask(input.screen, _MaskRect, _MaskSize);
            #endif
                LineOwner = _BoundsCenter.w;
                LineOrigin = input.place.xy;
                // As the looks demo's drawing is to its teapot.
                LineScale = input.place.z / 0.65;
                LineTeeth = _Teeth;
                LineWobble = _Width * _Wobble * _SurfacesSize.y;
                LineLight = input.light;
                _LineShape = float4(max(0.75, _Width * _SurfacesSize.y), 0.5, 0.55, 0.1);
                _LineLight = float4(input.light, _Taper, 0);
                // Not the same drawing of each model.
                _Sketch = float4(_Hand, 0, floor(_Time.y * _Redraw) % 64 * 7.3 + _BoundsCenter.w * 0.37, 0.6);
                float reach = _LineShape.x * (_Hand > 0.5 ? 1.1 : 1) + LineWobble * 1.2 * _Hand;
                if (_Skip > 0.5 && !AnyLine(input.position.xy, reach)) return 0;
                return float4(_LineColor.rgb, _LineColor.a * Ink(input.position.xy) * alpha);
            }
            ENDHLSL
        }
    }
}
