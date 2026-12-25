// What the teapot's looks share: one set of properties, the geometry, the baked maps, the light and some noise.
#ifndef PRESENTIMENT_LOOK_COMMON
#define PRESENTIMENT_LOOK_COMMON

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "ModelFeatures.hlsl"

// The same in every pass of every look, as the SRP batcher wants.
CBUFFER_START(UnityPerMaterial)
    float4 _Color;
    float4 _ShadeColor;
    float4 _LightColor;
    float4 _GroundColor;
    float _Detail;    // 1: use the baked maps; 0: just the vertices
    float _Roughness;
    float _Look;      // the stage only
    MODEL_MASK_FIELDS // the looks themselves only
CBUFFER_END

TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
TEXTURE2D(_ExtraMap);  SAMPLER(sampler_ExtraMap); // occlusion, or for paint: tone, hue, height, occlusion

struct LookAttributes
{
    float4 position : POSITION;
    float3 normal : NORMAL;
    float4 tangent : TANGENT;
    float4 color : COLOR; // r: which piece, of 255; g: how open
    float2 uv : TEXCOORD0;
};

struct LookVaryings
{
    float4 position : SV_POSITION;
    float3 world : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float4 tangent : TEXCOORD2;
    float2 uv : TEXCOORD3;
    float2 vertexData : TEXCOORD4; // piece, open
#ifdef _MASKED
    float4 screen : TEXCOORD5;
#endif
};

LookVaryings LookVertex(LookAttributes input)
{
    LookVaryings output;
    output.world = TransformObjectToWorld(input.position.xyz);
    output.position = TransformObjectToHClip(input.position.xyz); // see ModelFeatures
    // Not normalized here or in the fragment before use: the bake did it this way too.
    output.normal = TransformObjectToWorldNormal(input.normal);
    output.tangent = float4(TransformObjectToWorldDir(input.tangent.xyz), input.tangent.w);
    output.uv = input.uv;
    output.vertexData = float2(input.color.r * 255, input.color.g);
#ifdef _MASKED
    output.screen = ComputeScreenPos(output.position);
#endif
    return output;
}

float3 LookNormal(LookVaryings input)
{
    if (_Detail < 0.5) return normalize(input.normal);
    float2 stored = SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv).rg * 2 - 1;
    float3 n = float3(stored, sqrt(saturate(1 - dot(stored, stored))));
    float3 bitangent = cross(input.normal, input.tangent.xyz) * (input.tangent.w < 0 ? -1 : 1);
    return normalize(input.tangent.xyz * n.x + bitangent * n.y + input.normal * n.z);
}

// The light, from the scene or the camera's own. The looks have colours of their own for light and shade, tuned for
// a plain white light, so these are how much stronger or weaker than that it is; in the scene, only the main light
// is looked at, not its ambient.
static float3 LookToLight = float3(0, 1, 0);
static float3 LookKey = 1, LookFill = 1;

// Call first in every fragment.
void LookLight()
{
    if (ModelSceneLit())
    {
        LookToLight = _MainLightPosition.xyz;
        LookKey = _MainLightColor.rgb;
        return;
    }

    ModelUiLight(LookToLight, LookKey, LookFill);
    LookKey /= MODEL_UI_LIGHT;
    LookFill /= MODEL_UI_AMBIENT;
}

// What a look's fragment returns.
float4 LookOutput(float3 color, LookVaryings input)
{
    float alpha = 1;
#ifdef _MASKED
    alpha = ModelMask(input.screen, _MaskRect, _MaskSize);
#endif
    color = ModelFog(color, -TransformWorldToView(input.world).z);
    return float4(color, ModelAlpha(alpha, input.position.z));
}

// 1 is lit. The receiver is moved off the simple model's facets, which would otherwise show in it.
float LookShadow(float3 world, float3 normal)
{
#if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
    if (!ModelSceneLit()) return 1; // they are the scene light's
    return MainLightRealtimeShadow(TransformWorldToShadowCoord(world + normal * 0.03));
#else
    return 1;
#endif
}

// A light as wide as a softbox: shadows blurred over a disc of this radius.
float LookSoftShadow(float3 world, float3 normal, float radius)
{
    if (!ModelSceneLit()) return 1;
    float3 toLight = LookToLight;
    float3 side = normalize(cross(toLight, float3(0.31, 0.95, 0.1)));
    float3 up = cross(side, toLight);
    float lit = 0;
    const int taps = 24;
    for (int i = 0; i < taps; i++)
    {
        float2 at;
        sincos(i * 2.39996323, at.y, at.x);
        at *= sqrt((i + 0.5) / taps) * radius;
        lit += LookShadow(world + side * at.x + up * at.y, normal);
    }
    return lit / taps;
}

float Hash21(float2 p)
{
    float3 q = frac(p.xyx * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

float2 Hash22(float2 p)
{
    float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.xx + q.yz) * q.zy);
}

float Noise2(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), f.x),
                lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), f.x), f.y);
}

// A step as wide as a pixel, at least.
float CrispStep(float edge, float value, float width)
{
    float w = max(fwidth(value) * 0.7, width);
    return smoothstep(edge - w, edge + w, value);
}

// Paper or canvas, fixed to the screen. Around 1.
float PaperGrain(float2 pixel, float amount)
{
    float scale = _ScreenParams.y / 1080;
    float2 p = pixel / max(scale, 0.25);
    float grain = 0.6 * Noise2(p * 0.45) + 0.4 * Noise2(p * float2(0.12, 0.9) + 31);
    return 1 + (grain - 0.5) * amount;
}

// A photograph's response to light: rolls off instead of clipping (Narkowicz's fit of ACES).
float3 Film(float3 x)
{
    return saturate(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14));
}

// The studio the realistic look stands in, as seen in a direction: large soft lights in a dim room. As it is a
// formula, a rough surface's reflection is the same thing with softer edges, and there is no cubemap.
float SoftBox(float3 direction, float3 toBox, float2 size, float rough)
{
    float3 side = normalize(cross(float3(0, 1, 0.02), toBox));
    float3 up = cross(toBox, side);
    float forward = dot(direction, toBox);
    float2 at = abs(float2(dot(direction, side), dot(direction, up)) / max(forward, 0.05)) - size;
    float distance = length(max(at, 0)) + min(max(at.x, at.y), 0);
    float soft = 0.02 + rough * 1.5;
    float covered = saturate(size.x * size.y * 4 / (soft * soft)); // spread thinner once wider than the box
    return forward > 0 ? smoothstep(soft, -soft, distance) * lerp(covered, 1, 0.3) * smoothstep(0.05, 0.3, forward) : 0;
}

float3 Studio(float3 direction, float rough)
{
    float3 room = lerp(float3(0.16, 0.15, 0.145), float3(0.30, 0.31, 0.33), smoothstep(-0.2, 1, direction.y));
    float3 floorLight = float3(0.52, 0.50, 0.47);
    float3 light = LookFill * lerp(floorLight, room, smoothstep(-0.12 - rough, 0.02 + rough, direction.y));
    light += LookKey * float3(1.0, 0.96, 0.90) * 13.0 * SoftBox(direction, normalize(LookToLight), float2(0.42, 0.30), rough);
    light += LookFill * float3(0.85, 0.93, 1.0) * 3.5 * SoftBox(direction, normalize(float3(0.95, 0.35, -0.35)), float2(0.12, 0.75), rough);
    light += LookFill * 2.0 * SoftBox(direction, normalize(float3(-0.5, 0.35, 0.9)), float2(0.35, 0.6), rough);
    return light;
}

// Light from everywhere but the key light, on a matt surface.
float3 StudioDiffuse(float3 normal)
{
    float3 up = float3(0.34, 0.35, 0.37), down = float3(0.27, 0.255, 0.235);
    float3 fill = float3(0.85, 0.93, 1.0) * 0.10 * saturate(dot(normal, normalize(float3(0.95, 0.35, -0.35))));
    return LookFill * (lerp(down, up, normal.y * 0.5 + 0.5) + fill);
}

#endif
