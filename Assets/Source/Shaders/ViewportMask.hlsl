#ifndef PRESENTIMENT_VIEWPORT_MASK
#define PRESENTIMENT_VIEWPORT_MASK

// How much of a pixel a ViewportMask lets through, shared by everything it masks.
//   rect: xy = the mask's lower left in screen UV, zw = 1 / its size in screen UV
//   size: xy = its size in canvas units, z = 1 to dither, w = width of the soft edge in the same units
// Dithered, a pixel is either wholly through or wholly blocked, by the same noise for everything
// the mask covers. So stacked elements (a plate, a model, a badge) fade as one, where faded
// separately each would show through the others.
// A zero size means there is no mask.
float ViewportMaskAlpha(float2 screenUV, float4 rect, float4 size, sampler2D shape)
{
    if (size.x <= 0) return 1;
    float2 uv = (screenUV - rect.xy) * rect.zw;
    // Sampled before the early out, so the mip derivatives stay defined.
    float alpha = tex2D(shape, uv).a;
    if (any(uv < 0) || any(uv > 1)) return 0;
    float2 fade = saturate(min(uv, 1 - uv) * size.xy / max(size.zw, 0.0001));
    // Eased, because a ramp that stops dead reads as an edge, more so blended in linear color.
    fade = smoothstep(0, 1, fade);
    alpha *= fade.x * fade.y;
    if (size.z > 0.5)
    {
        // Interleaved gradient noise, in screen pixels.
        float2 pixel = screenUV * _ScreenParams.xy;
        float noise = frac(52.9829189 * frac(dot(pixel, float2(0.06711056, 0.00583715))));
        return alpha > noise ? 1 : 0;
    }

    return alpha;
}

#endif
