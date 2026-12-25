#ifndef PRESENTIMENT_MODEL_FEATURES
#define PRESENTIMENT_MODEL_FEATURES

// What every shader for 3D models here can do, whatever its look: be lit as its camera says (CameraLighting), be
// masked and clipped in UI (ViewportMask, CellClip), and write depth to alpha for a lens blur (LensPlane).
// Include after URP's Core.hlsl and Lighting.hlsl. To be masked, a shader needs:
//   #pragma multi_compile_local _ _MASKED   (multi_compile, not shader_feature: ViewportMask turns it on at run
//                                            time, on copies no build can see)
//   MODEL_MASK_FIELDS in its UnityPerMaterial, the _Mask... and _SrcBlend, _DstBlend properties, and
//   Blend [_SrcBlend] [_DstBlend], One [_DstBlend]
//   a screen position from ComputeScreenPos, for ModelMask
// Its clip position must come from TransformObjectToHClip, exactly as in ModelMaskedDepth, or the depth test
// against that shader's depth fails.
#include "ViewportMask.hlsl"
#include "CellClip.hlsl"

#define MODEL_MASK_FIELDS float4 _MaskRect; float4 _MaskSize; float _SrcBlend; float _DstBlend;
sampler2D _MaskTex;

// Set per camera.
float _PresentimentSceneLight; // > 0.5: lit by the scene
float _ModelSceneFog;          // > 0.5: the scene has linear fog
float4 _ModelUiLightDir;       // xyz: towards the UI's light, world space
float4 _ModelUiLightColor;
float4 _ModelUiAmbient;        // a > 0.5: the three UI values have been set
float4 _ModelLensDepth;        // z > 0.5: write depth to alpha, raw * x - y; see LensPlane

// What a light of a camera's own is unless told otherwise.
#define MODEL_UI_LIGHT 0.75
#define MODEL_UI_AMBIENT 0.25

bool ModelSceneLit() { return _PresentimentSceneLight > 0.5; }

// The camera's own light. With no camera setting one, a fixed one.
void ModelUiLight(out float3 direction, out float3 color, out float3 ambient)
{
    bool set = _ModelUiAmbient.a > 0.5;
    direction = set ? _ModelUiLightDir.xyz : normalize(float3(-0.4, 0.6, -0.7));
    color = set ? _ModelUiLightColor.rgb : MODEL_UI_LIGHT;
    ambient = set ? _ModelUiAmbient.rgb : MODEL_UI_AMBIENT;
}

// depth: distance in front of the camera
float3 ModelFog(float3 color, float depth)
{
    if (ModelSceneLit() && _ModelSceneFog > 0.5)
        color = lerp(unity_FogColor.rgb, color, saturate(depth * unity_FogParams.z + unity_FogParams.w));
    return color;
}

// How much of the pixel the mask and the cell let through. Drops the pixel if that is nothing.
float ModelMask(float4 screen, float4 rect, float4 size)
{
    float2 screenUV = screen.xy / screen.w;
    float alpha = ViewportMaskAlpha(screenUV, rect, size, _MaskTex) * CellAlpha(screenUV);
    clip(alpha - 1.0 / 255);
    return alpha;
}

// The alpha to write: the mask's, or for a lens blur the depth. raw: SV_Position.z
float ModelAlpha(float masked, float raw)
{
    if (_ModelLensDepth.z < 0.5) return masked;
#if !UNITY_REVERSED_Z
    raw = 1 - raw;
#endif
    return saturate(raw * _ModelLensDepth.x - _ModelLensDepth.y);
}

#endif
