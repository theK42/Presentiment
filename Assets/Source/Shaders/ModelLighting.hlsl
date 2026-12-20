#ifndef PRESENTIMENT_MODEL_LIGHTING
#define PRESENTIMENT_MODEL_LIGHTING

// One fixed light, shared by both model shaders so every approach shades identically.
float3 ShadeModel(float3 color, float3 worldNormal)
{
    float3 toLight = normalize(float3(-0.4, 0.6, -0.7));
    return color * (0.25 + 0.75 * saturate(dot(normalize(worldNormal), toLight)));
}

#endif
