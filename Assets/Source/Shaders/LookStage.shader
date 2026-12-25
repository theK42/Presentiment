// The floor and the wall behind the teapot, as one sweep, in each look (_Look: 0 realistic, 1 toon, 2 painted).
// The occlusion map is the ground's and turns with the teapot.
// Variant budget: 1.
Shader "Presentiment/Look Stage"
{
    Properties
    {
        _Color ("Color", Color) = (0.62, 0.60, 0.57, 1)
        _ShadeColor ("Shade", Color) = (0.3, 0.3, 0.4, 1)
        _LightColor ("Light", Color) = (1,1,1,1)
        _GroundColor ("Ground", Color) = (1,1,1,1)
        _Roughness ("Roughness", Range(0, 1)) = 0.1
        [NoScaleOffset] _NormalMap ("Normals", 2D) = "bump" {}
        [NoScaleOffset] _ExtraMap ("Occlusion, or strokes", 2D) = "white" {}
        _Detail ("Use the maps", Float) = 1
        [HideInInspector] _Look ("Look", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex StageVertex
            #pragma fragment frag
            #include_with_pragmas "Packages/com.thek42.heartwood.graphics/Shaders/ModelShadows.hlsl"
            #include "LookCommon.hlsl"

            float4 _StageTurn; // cos, sin of the teapot's angle, and half the side of the square the map covers

            struct StageVaryings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 along : TEXCOORD2; // distances on the sweep
            };

            StageVaryings StageVertex(LookAttributes input)
            {
                StageVaryings output;
                output.world = TransformObjectToWorld(input.position.xyz);
                output.position = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normal);
                output.along = input.uv;
                return output;
            }

            float Open(float3 world)
            {
                float2 p = float2(world.x * _StageTurn.x - world.z * _StageTurn.y, world.x * _StageTurn.y + world.z * _StageTurn.x) / _StageTurn.z;
                float open = SAMPLE_TEXTURE2D(_ExtraMap, sampler_ExtraMap, p * 0.5 + 0.5).r;
                float2 edge = smoothstep(1, 0.7, abs(p));
                return lerp(1, open, edge.x * edge.y);
            }

            float Vignette(float2 pixel)
            {
                float2 p = pixel / _ScaledScreenParams.xy - 0.5;
                return 1 - dot(p, p) * 0.55;
            }

            float3 Realistic(StageVaryings input, float3 normal)
            {
                float lit = saturate(dot(normal, LookToLight)) * LookSoftShadow(input.world, 0, lerp(0.05, 0.5, saturate(length(input.world.xz) / 5 - 0.3)));
                float open = Open(input.world);
                lit *= smoothstep(0.02, 0.2, open); // a shadow map lets a little light in where things touch
                lit *= 1 / (1 + 0.004 * dot(input.world, input.world)); // the light is not infinitely far
                float3 color = _Color.rgb * (lit * LookKey * float3(1.0, 0.96, 0.90) * 1.5 + StudioDiffuse(normal) * open * open);
                float grain = Hash21(input.position.xy) - 0.5;
                return Film(color * 0.85 * Vignette(input.position.xy)) * (1 + grain * 0.02);
            }

            float3 Toon(StageVaryings input, float3 normal)
            {
                float lit = CrispStep(0.5, LookShadow(input.world, 0), 0.06);
                return lerp(_ShadeColor.rgb, _Color.rgb, lit);
            }

            // Strokes on the floor and the wall. Each takes the shadow in its middle, so shadows have painted edges.
            float3 Painted(StageVaryings input, float3 normal)
            {
                const float2 cell = float2(1.1, 0.42);
                float2 p = input.along;
                float2 home = floor(p / cell);
                // Where no stroke reaches, what is under them shows.
                const float under = 0.01;
                float total = under, shadow = LookShadow(input.world, 0) * under, open = Open(input.world) * under;
                float tone = 0.3 * under, hue = 0.5 * under, streak = 0.5 * under;
                for (int y = -2; y <= 2; y++)
                    for (int x = -1; x <= 1; x++)
                    {
                        float2 id = home + float2(x, y);
                        float2 random = Hash22(id + 17);
                        float2 from = p - (id + 0.5 + (random - 0.5) * 0.9) * cell;
                        float angle = (Noise2(id * 0.35) - 0.5) * 1.6 + (random.x - 0.5) * 0.5;
                        float2 turned = float2(from.x * cos(angle) + from.y * sin(angle), from.y * cos(angle) - from.x * sin(angle));
                        float bristle = Noise2(float2(turned.x * 1.5, turned.y * 16) + random * 100);
                        float2 half2 = float2(0.62, 0.05);
                        float inside = 0.33 - length(max(abs(turned) - half2, 0)) + (bristle - 0.5) * 0.12;
                        // The one on top wins, all but its soft edge.
                        float weight = smoothstep(0, 0.08, inside) * exp2(Hash21(id + 5) * 24);
                        float3 middle = input.world;
                        // Along the sweep the floor's second coordinate is depth; on the wall there is no shadow to speak of.
                        middle.xz -= from;
                        total += weight;
                        shadow += weight * LookShadow(middle, 0);
                        open += weight * Open(middle);
                        tone += weight * random.x;
                        hue += weight * random.y;
                        streak += weight * bristle;
                    }
                float over = 1 / total;
                shadow *= over; open *= over; tone *= over; hue *= over; streak *= over;
                float value = lerp(0.12, 1, smoothstep(0.25, 0.75, shadow)) * lerp(0.35, 1, open);
                value = saturate(value + (tone - 0.5) * 0.18);
                float3 color = lerp(_ShadeColor.rgb, _Color.rgb, value);
                color = lerp(color, _GroundColor.rgb, 0.45 * smoothstep(5, 13, input.along.y + 2 * (tone - 0.5)));
                color *= lerp(float3(1.10, 0.98, 0.88), float3(0.92, 1.0, 1.10), hue);
                color *= 1 + (streak - 0.5) * 0.14;
                return color * PaperGrain(input.position.xy, 0.12) * lerp(1, Vignette(input.position.xy), 0.6);
            }

            float4 frag(StageVaryings input) : SV_Target
            {
                LookLight();
                float3 normal = normalize(input.normal);
                // Real branches: with ?: every pixel would work out all three.
                float3 color;
                UNITY_BRANCH if (_Look < 0.5) color = Realistic(input, normal);
                else UNITY_BRANCH if (_Look < 1.5) color = Toon(input, normal);
                else color = Painted(input, normal);
                return float4(color, 1);
            }
            ENDHLSL
        }
    }
}
