// Finds lines in a picture of pieces, depths and normals (OutlineLines.shader's first pass), clean or as if drawn by
// hand. Include after Noise.hlsl, and _LineShape, _LineLight and _Sketch, which OutlineLines.shader explains. With
// LINES_OF_ONE_MODEL, set LineOwner.
#ifdef LINES_OF_ONE_MODEL
static float LineOwner = 0;
#endif
TEXTURE2D(_Surfaces);
float4 _SurfacesSize; // width, height
// Where drawing is measured from, in pixels, and its size, so that it can stay with a model that moves.
static float2 LineOrigin = 0;
static float LineScale = 1080, LineTeeth = 1, LineWobble = 0;
static float2 LineLight = 0; // towards the light, in pixels

float4 At(float2 pixel)
{
    float4 surface = LOAD_TEXTURE2D(_Surfaces, (int2)clamp(pixel, 0, _SurfacesSize.xy - 1));
#ifdef LINES_OF_ONE_MODEL
    // The others count as nothing.
    surface.w -= LineOwner;
    if (surface.w < 0.5 || surface.w > 15.5) surface = 0;
#endif
    return surface;
}

float3 Unpack(float4 s) { return float3(s.xy, sqrt(saturate(1 - dot(s.xy, s.xy)))); }

// How much of a line covers a pixel: the share of a disc around it that is something else says how
// far away the edge is.
float Line(float2 pixel, float radius)
{
    float4 here = At(pixel);
    float3 normal = Unpack(here);
    float outer = 0, inner = 0;
    float2 towards = 0;
    const int taps = 24;
    for (int i = 0; i < taps; i++)
    {
        float2 offset;
        sincos(i * 2.39996323, offset.y, offset.x);
        offset *= sqrt((i + 0.5) / taps);
        float4 there = At(pixel + offset * radius);
        // The outline, and one part well in front of another.
        bool edge = (here.w < 0.5) != (there.w < 0.5)
            || (here.w > 0.5 && there.w > 0.5 && abs(here.z - there.z) > _LineShape.w);
        if (edge)
        {
            outer++;
            // Out of the model, from either side of its edge.
            towards += (there.w < 0.5 || (here.w > 0.5 && there.z > here.z)) ? offset : -offset;
        }

        there = At(pixel + offset * radius * _LineShape.y);
        inner += here.w > 0.5 && there.w > 0.5
            && (abs(here.w - there.w) > 0.5 || dot(normal, Unpack(there)) < _LineShape.z);
    }

    float side = dot(towards, LineLight) / max(length(towards), 1e-3); // 1 on the lit side
    float thin = 0.04 + 0.22 * _LineLight.z * saturate(side * 0.5 + 0.5);
    return max(smoothstep(thin, thin + 0.14, outer / taps), smoothstep(0.08, 0.26, inner / taps));
}

float Drawn(float2 pixel, float seed)
{
    float2 p = (pixel - LineOrigin) / LineScale;
    float2 slow = float2(Noise2(p * 7 + seed), Noise2(p * 7 + seed + 40)) - 0.5;
    float2 quick = float2(Noise2(p * 38 + seed), Noise2(p * 38 + seed + 40)) - 0.5;
    float2 moved = pixel + (slow * 2 + quick * 0.35) * LineWobble;
    float pressure = Noise2(p * 5 + seed * 3 + 9);
    float ink = Line(moved, _LineShape.x * lerp(0.55, 1.1, pressure));
    // Graphite catches on the paper's teeth, more so under a light hand.
    float2 q = (pixel - LineOrigin) * LineTeeth;
    float teeth = 0.55 * Noise2(q * 0.55) + 0.45 * Noise2(q * 0.23 + 11);
    float grain = smoothstep(-0.15, 0.3, lerp(0.35, 0.85, pressure) - teeth * _Sketch.w);
    return ink * grain * smoothstep(0.12, 0.42, pressure);
}

// Whether a line can be anywhere this near: a few looks around, where finding out how much of one takes 48 for clean
// lines and 96 by hand. Most of a model's pixels have none.
bool AnyLine(float2 pixel, float reach)
{
    float4 here = At(pixel);
    float3 normal = Unpack(here);
    const int looks = 14;
    for (int i = 0; i < looks; i++)
    {
        float2 offset;
        sincos(i * 2.39996323, offset.y, offset.x);
        float4 there = At(pixel + offset * reach * sqrt((i + 1.0) / looks));
        if (abs(here.w - there.w) > 0.5) return true;
        if (here.w > 0.5 && (abs(here.z - there.z) > 0.5 * _LineShape.w || dot(normal, Unpack(there)) < lerp(1, _LineShape.z, 0.5))) return true;
    }

    return false;
}

float Ink(float2 pixel)
{
    if (_Sketch.x < 0.5) return Line(pixel, _LineShape.x);
    // Gone over twice, not quite in the same place.
    float a = Drawn(pixel, _Sketch.z), b = Drawn(pixel, _Sketch.z + 19);
    return 1 - (1 - 0.85 * a) * (1 - 0.7 * b);
}
