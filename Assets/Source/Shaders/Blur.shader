// The passes BlurChain is made of. Everything is a constant, so there are no variants.
//   _BlurRect: xy = scale, zw = offset, from this pass's UV to the source's: the first pass of a
//   chain reads only part of the source. _BlurStep: how far the taps are apart, in source UV.
Shader "Hidden/Presentiment/Blur"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always

        HLSLINCLUDE
        #pragma vertex vert
        #pragma fragment frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BlurSource);
        float4 _BlurRect;
        float4 _BlurStep;

        struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };

        Varyings vert(uint id : SV_VertexID)
        {
            Varyings output;
            output.position = GetFullScreenTriangleVertexPosition(id);
            output.uv = GetFullScreenTriangleTexCoord(id) * _BlurRect.xy + _BlurRect.zw;
            return output;
        }

        // The lens formula, for the passes whose radius varies; see Lens.shader.
        float4 _BlurLensPlane;
        float4 _BlurLensShape;
        // -1 to 1: how far out of focus, positive towards the camera.
        float LensX(float2 uv, float depth)
        {
            float x = dot(_BlurLensPlane.xy, uv) + _BlurLensPlane.z + _BlurLensPlane.w * depth;
            return sign(x) * saturate(abs(x) - _BlurLensShape.x);
        }
        float LensSigma(float2 uv, float depth) { return _BlurLensShape.y * abs(LensX(uv, depth)); }

        // The lens's x and how much of a texel is that, in one number that a half holds exactly.
        float Pack(float x, float coverage)
        {
            return round((x * 0.5 + 0.5) * 255) * 8 + clamp(round(coverage * 8), 1, 8) - 1;
        }
        float2 Unpack(float packed)
        {
            float x = floor(packed / 8);
            return float2(x / 127.5 - 1, (packed - 8 * x + 1) / 8);
        }

        // How much of a thing blurred by x is nearly in focus: too sharp for these texels, so left to
        // Lens.shader, which draws it from the sharp picture. The same as there.
        float Near(float x, float smallest) { return saturate(2.5 - 2 * abs(x) / smallest); }

        float4 Tap4(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_BlurSource, sampler_LinearClamp, uv, 0); }
        float3 Tap(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_BlurSource, sampler_LinearClamp, uv, 0).rgb; }
        ENDHLSL

        Pass
        {
            Name "Dual Kawase down"
            HLSLPROGRAM
            float4 frag(Varyings i) : SV_Target
            {
                float2 s = _BlurStep.xy;
                float3 sum = Tap(i.uv) * 4;
                sum += Tap(i.uv + s) + Tap(i.uv - s);
                sum += Tap(i.uv + float2(s.x, -s.y)) + Tap(i.uv + float2(-s.x, s.y));
                return float4(sum / 8, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Dual Kawase up"
            HLSLPROGRAM
            float4 frag(Varyings i) : SV_Target
            {
                float2 s = _BlurStep.xy;
                float3 sum = Tap(i.uv + float2(2 * s.x, 0)) + Tap(i.uv - float2(2 * s.x, 0));
                sum += Tap(i.uv + float2(0, 2 * s.y)) + Tap(i.uv - float2(0, 2 * s.y));
                sum += 2 * (Tap(i.uv + s) + Tap(i.uv - s));
                sum += 2 * (Tap(i.uv + float2(s.x, -s.y)) + Tap(i.uv + float2(-s.x, s.y)));
                return float4(sum / 12, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Box down"
            HLSLPROGRAM
            float4 frag(Varyings i) : SV_Target
            {
                float2 s = _BlurStep.xy;
                float3 sum = Tap(i.uv + s) + Tap(i.uv - s);
                sum += Tap(i.uv + float2(s.x, -s.y)) + Tap(i.uv + float2(-s.x, s.y));
                return float4(sum / 4, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Gaussian, one direction"
            HLSLPROGRAM
            // Each pair of taps is one bilinear sample between them. x = offset in texels, y = weight.
            #define MAX_TAPS 96
            float4 _BlurTaps[MAX_TAPS];
            float _BlurTapCount;
            float _BlurCenterWeight;

            float4 frag(Varyings i) : SV_Target
            {
                float3 sum = Tap(i.uv) * _BlurCenterWeight;
                int count = (int)_BlurTapCount;
                for (int t = 0; t < count; t++)
                {
                    float2 s = _BlurStep.xy * _BlurTaps[t].x;
                    sum += (Tap(i.uv + s) + Tap(i.uv - s)) * _BlurTaps[t].y;
                }
                return float4(sum, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Copy"
            HLSLPROGRAM
            float4 frag(Varyings i) : SV_Target { return float4(Tap(i.uv), 1); }
            ENDHLSL
        }

        Pass
        {
            Name "Variable Gaussian, one direction"
            HLSLPROGRAM
            // The taps reach 3 standard deviations whatever the radius, so their weights are fixed
            // and only their spacing varies. x = offset in deviations, y = weight.
            float4 _BlurSpread[16];
            float _BlurSpreadCount;
            float _BlurSpreadCenter;
            float4 _BlurLensUV;    // from this pass's own UV to the whole source's
            float4 _BlurLensPixel; // x = source pixels per texel, y = variance already there

            float4 frag(Varyings i) : SV_Target
            {
                float4 middle = Tap4(i.uv);
                float sigma = LensSigma(i.uv * _BlurLensUV.xy + _BlurLensUV.zw, middle.a);
                sigma = sqrt(max(0, sigma * sigma - _BlurLensPixel.y)) / _BlurLensPixel.x;
                float3 sum = middle.rgb * _BlurSpreadCenter;
                int count = (int)_BlurSpreadCount;
                for (int t = 0; t < count; t++)
                {
                    float2 s = _BlurStep.xy * (_BlurSpread[t].x * sigma);
                    sum += (Tap(i.uv + s) + Tap(i.uv - s)) * _BlurSpread[t].y;
                }
                return float4(sum, middle.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Add where the radius is near this one"
            Blend One One
            HLSLPROGRAM
            float4 _BlurNear; // x = this radius, y = the distance to the next

            float4 frag(Varyings i) : SV_Target
            {
                float weight = saturate(1 - abs(LensSigma(i.uv, 0) - _BlurNear.x) / _BlurNear.y);
                return float4(Tap(i.uv), 1) * weight;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Box down, keeping alpha"
            HLSLPROGRAM
            float4 frag(Varyings i) : SV_Target
            {
                float2 s = _BlurStep.xy;
                float4 sum = Tap4(i.uv + s) + Tap4(i.uv - s);
                sum += Tap4(i.uv + float2(s.x, -s.y)) + Tap4(i.uv + float2(-s.x, s.y));
                return sum / 4;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Add"
            Blend One One
            HLSLPROGRAM
            float4 _BlurNear; // x = weight
            float4 frag(Varyings i) : SV_Target { return float4(Tap(i.uv), 1) * _BlurNear.x; }
            ENDHLSL
        }

        // The rest are for a blur that varies with depth, where a blurred foreground must spill over
        // what is behind it but nothing sharp may smear into a blurred background.

        Pass
        {
            Name "Layers: shrink, with the lens's x and coverage in alpha"
            HLSLPROGRAM
            float4 _BlurLensPixel; // y = variance already there
            float4 frag(Varyings i) : SV_Target
            {
                // Pixel by pixel: averaged first, near and far would become in focus.
                float4 taps[16];
                float x = -1;
                int t;
                for (t = 0; t < 16; t++)
                {
                    float2 uv = i.uv + (float2(t % 4u, t / 4u) - 1.5) * _BlurStep.xy;
                    taps[t] = SAMPLE_TEXTURE2D_LOD(_BlurSource, sampler_PointClamp, uv, 0);
                    taps[t].a = LensX(uv, taps[t].a);
                    x = max(x, taps[t].a);
                }

                // An edge belongs to the nearer side, as far as that covers it. But beyond the focus all
                // is one layer, so there it is just the average.
                float beyond = x < 0 ? 1 - Near(x, sqrt(_BlurLensPixel.y) / _BlurLensShape.y) : 0;
                float4 sum = 0;
                float mean = 0;
                for (t = 0; t < 16; t++)
                {
                    float weight = max(beyond, saturate(1 - 0.5 * _BlurLensShape.y * (x - taps[t].a))) + 0.0001;
                    sum += float4(taps[t].rgb, 1) * weight;
                    mean += taps[t].a * weight;
                }
                return float4(sum.rgb / sum.a, Pack(lerp(x, mean / sum.a, beyond), sum.a / 16));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Layers: the largest blur in each tile"
            HLSLPROGRAM
            float4 _BlurTile; // x = texels per side, y = 1 if alpha is packed; zw = the source's size
            float4 frag(Varyings i) : SV_Target
            {
                int size = (int)_BlurTile.x;
                int2 corner = (int2)i.position.xy * size;
                int2 last = (int2)_BlurTile.zw - 1;
                float2 most = 0;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float blur = LOAD_TEXTURE2D_LOD(_BlurSource, min(corner + int2(x, y), last), 0).a;
                    blur = _BlurTile.y > 0.5 ? Unpack(blur).x : blur * 2 - 1;
                    most = max(most, float2(blur, abs(blur)));
                }
                return float4(most, 0, 1); // x = nearer than the focus, y = either side
            }
            ENDHLSL
        }

        Pass
        {
            Name "Layers: and in the tiles around it"
            HLSLPROGRAM
            float4 _BlurTile; // zw = the source's size
            float4 frag(Varyings i) : SV_Target
            {
                int2 last = (int2)_BlurTile.zw - 1;
                float2 most = 0;
                for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                    most = max(most, LOAD_TEXTURE2D_LOD(_BlurSource, clamp((int2)i.position.xy + int2(x, y), 0, last), 0).rg);
                return float4(most, 0, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Layers: gather"
            HLSLPROGRAM
            TEXTURE2D(_BlurTiles);
            float4 _BlurTileUV;
            float4 _BlurLensPixel; // x = source pixels per texel, y = variance already there
            float4 _BlurGather[64]; // xy = a point of a Gaussian of deviation 1
            float _BlurGatherCount;

            float4 Texel4(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_BlurSource, sampler_PointClamp, uv, 0); }

            // How far Lens.shader must look for such things here, as a part of 1.25 * smallest. 0 where
            // there are none, and where all is perfectly in focus.
            float Edges(float2 uv, float smallest)
            {
                float most = 0, least = 1, reach = 0;
                for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    float there = Unpack(Texel4(uv + float2(x, y) * _BlurStep.xy).a).x;
                    float near = Near(there, smallest);
                    most = max(most, near);
                    least = min(least, near);
                    if (near > 0) reach = max(reach, abs(there));
                }
                reach /= 1.25 * smallest;
                return most > 0 && (least < 1 || reach > 0.2) ? clamp(reach, 0.2, 1) : 0;
            }

            struct Layers { float4 behind : SV_Target0; float4 front : SV_Target1; };

            // A blur's deviation in texels, less what shrinking and stretching back add.
            float Texels(float x)
            {
                float sigma = x * _BlurLensShape.y;
                return sqrt(max(0, sigma * sigma - _BlurLensPixel.y)) / _BlurLensPixel.x;
            }

            // How much a point spread over `sigma` puts here, by a tap from a kernel spread over `kernel`.
            float Weight(float distance2, float kernel, float sigma)
            {
                float ratio = kernel * kernel / (sigma * sigma);
                return ratio * exp(-0.5 * distance2 * (ratio - 1));
            }

            Layers frag(Varyings i)
            {
                Layers output;
                float2 most = SAMPLE_TEXTURE2D_LOD(_BlurTiles, sampler_LinearClamp, i.uv * _BlurTileUV.xy, 0).rg;
                float4 middle = Texel4(i.uv);
                float smallest = sqrt(_BlurLensPixel.y) / _BlurLensShape.y; // as x
                float edges = Edges(i.uv, smallest);
                output.behind = float4(middle.rgb, edges);
                output.front = 0;

                UNITY_BRANCH
                if (most.y > smallest)
                {
                    float x = Unpack(middle.a).x;
                    float own = max(Texels(abs(x)), 1);
                    float kernel = max(own, Texels(most.x));
                    int count = (int)_BlurGatherCount;
                    float least = kernel * 2 / sqrt((float)count); // or it would fall between the taps
                    float hides = x > 0 ? 1 - Near(x, smallest) : 0;
                    float4 behind = float4(middle.rgb, 1) * 0.0001;
                    float4 front = 0;
                    for (int t = 0; t < count; t++)
                    {
                        // Whole texels: between two, near and far would average to in focus.
                        float2 p = round(_BlurGather[t].xy * kernel);
                        float4 tap = Texel4(i.uv + p * _BlurStep.xy);
                        float distance2 = dot(_BlurGather[t].xy, _BlurGather[t].xy);
                        float2 packed = Unpack(tap.a);
                        float there = packed.x, coverage = packed.y;
                        float sigma = Texels(abs(there));
                        float apart = 1 - Near(there, smallest);
                        float nearer = there > 0 ? apart : 0;
                        front += float4(tap.rgb, 1) * (coverage * nearer * Weight(distance2, kernel, max(sigma, least)));
                        // What is behind this pixel can't spread over it by more than its own blur. Where
                        // it is in focus this isn't shown, but fill it for the blurred pixels next to it.
                        // Where it is blurred foreground, guess what it hides from as far as it spreads.
                        if (there < x) sigma = lerp(min(sigma, own), own, hides);
                        // Failing that, from foreground that is less near. That is in `front` as well.
                        float back = max(1 - nearer, 0.05 * hides * saturate((x - there) / smallest - 1));
                        // And what is nearly in focus must not smear into it, but may be what is hidden.
                        float blurred = 0.001 + max(apart, hides);
                        behind += float4(tap.rgb, 1) * (coverage * back * blurred * Weight(distance2, kernel, max(sigma, least)));
                    }

                    output.behind = float4(behind.rgb / behind.a, edges);
                    float cover = saturate(front.a / count);
                    output.front = float4(front.rgb / max(front.a, 1e-4) * cover, cover);
                }
                return output;
            }
            ENDHLSL
        }

        // For what is transparent and drawn apart (LensTransparency.Layer).

        Pass
        {
            Name "Transparent: shrink the part that is blurred"
            HLSLPROGRAM
            TEXTURE2D(_BlurLayer);
            TEXTURE2D(_BlurLayerDepth);
            float4 _BlurLensPixel; // y = the smallest blur's variance

            struct Shrunk
            {
                float4 color : SV_Target0; // premultiplied
                float4 depth : SV_Target1; // as x, 0 to 1: r = the opaque picture's, a = this layer's; g = is there any
            };

            Shrunk frag(Varyings i)
            {
                float2 s = _BlurStep.xy;
                float2 uv[4] = { i.uv + s, i.uv - s, i.uv + float2(s.x, -s.y), i.uv + float2(-s.x, s.y) };
                float4 color = 0;
                float opaque = -1, sum = 0, total = 0;
                for (int t = 0; t < 4; t++)
                {
                    float2 depth = SAMPLE_TEXTURE2D_LOD(_BlurLayerDepth, sampler_LinearClamp, uv[t], 0).rg;
                    float x = depth.g > 0.01 ? LensX(uv[t], depth.r / depth.g) : 0;
                    float sigma = x * _BlurLensShape.y;
                    color += SAMPLE_TEXTURE2D_LOD(_BlurLayer, sampler_LinearClamp, uv[t], 0) * saturate(sigma * sigma / _BlurLensPixel.y);
                    sum += x * depth.g;
                    total += depth.g;
                    opaque = max(opaque, LensX(uv[t], Tap4(uv[t]).a));
                }

                Shrunk output;
                output.color = color / 4;
                output.depth = float4(opaque * 0.5 + 0.5, saturate(total), 0, sum / max(total, 0.01) * 0.5 + 0.5);
                return output;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Transparent: gather"
            HLSLPROGRAM
            TEXTURE2D(_BlurLayerDepth);
            TEXTURE2D(_BlurTiles);
            float4 _BlurTileUV;
            float4 _BlurLensPixel;
            float4 _BlurGather[64];
            float _BlurGatherCount;

            float Texels(float x)
            {
                float sigma = x * _BlurLensShape.y;
                return sqrt(max(0, sigma * sigma - _BlurLensPixel.y)) / _BlurLensPixel.x;
            }

            float Weight(float distance2, float kernel, float sigma)
            {
                float ratio = kernel * kernel / (sigma * sigma);
                return ratio * exp(-0.5 * distance2 * (ratio - 1));
            }

            // `hidden`: how much of it the blurred opaque foreground covers.
            struct Gathered { float4 color : SV_Target0; float4 hidden : SV_Target1; };

            Gathered frag(Varyings i)
            {
                Gathered output;
                output.color = Tap4(i.uv);
                output.hidden = 0;
                float2 most = SAMPLE_TEXTURE2D_LOD(_BlurTiles, sampler_LinearClamp, i.uv * _BlurTileUV.xy, 0).rg;
                float kernel = Texels(most.g);
                UNITY_BRANCH
                if (kernel < 0.25) return output;

                float4 here = SAMPLE_TEXTURE2D_LOD(_BlurLayerDepth, sampler_LinearClamp, i.uv, 0);
                float opaque = here.r * 2 - 1, own = here.a * 2 - 1;
                float smallest = sqrt(_BlurLensPixel.y) / _BlurLensShape.y;
                int count = (int)_BlurGatherCount;
                float least = kernel * 2 / sqrt((float)count);
                float4 sum = 0;
                float seen = 0, hidden = 0;
                float limit = max(Texels(abs(opaque)), least);
                float front = max(opaque, here.g > 0.01 ? own : -1);
                for (int t = 0; t < count; t++)
                {
                    float2 p = _BlurGather[t].xy;
                    float2 uv = i.uv + p * kernel * _BlurStep.xy;
                    float4 depth = SAMPLE_TEXTURE2D_LOD(_BlurLayerDepth, sampler_LinearClamp, uv, 0);
                    float x = depth.a * 2 - 1;
                    float sigma = max(Texels(abs(x)), least);
                    float weight = Weight(dot(p, p), kernel, sigma);
                    // It can't spread over something nearer by more than that is blurred itself. All of
                    // these are gradual, or the ground around a pane's foot would cut through its blur.
                    float nearer = saturate((opaque - x) / smallest - 1);
                    float limited = pow(saturate(abs(opaque) / smallest), 4) * Weight(dot(p, p), kernel, min(sigma, limit));
                    sum += Tap4(uv) * lerp(weight, limited, nearer);
                    // Where something much nearer hides it, nobody knows what is there: leave the tap out.
                    float there = depth.r * 2 - 1;
                    seen += here.g > 0.01 && depth.g < 0.01 ? 1 - saturate((there - own) / smallest - 2) : 1;
                    // That covers what is seen here as far as it is blurred, if it is nearer than all of it.
                    hidden += saturate(there / smallest - 1) * saturate((there - front) / smallest - 1)
                        * Weight(dot(p, p), kernel, max(Texels(abs(there)), least));
                }
                output.color = sum / max(seen, 0.25 * count);
                output.hidden = saturate(hidden / count);
                return output;
            }
            ENDHLSL
        }
    }
}
