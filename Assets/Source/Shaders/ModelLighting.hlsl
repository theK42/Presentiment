#ifndef PRESENTIMENT_MODEL_LIGHTING
#define PRESENTIMENT_MODEL_LIGHTING

// One fixed light, shared by both model shaders so every approach shades identically.
float3 ShadeModel(float3 color, float3 worldNormal)
{
    float3 toLight = normalize(float3(-0.4, 0.6, -0.7));
    return color * (0.25 + 0.75 * saturate(dot(normalize(worldNormal), toLight)));
}

#ifdef PRESENTIMENT_URP
// URP models only: with _PresentimentSceneLight on, light them from the scene instead, the way
// a Lit shader would (main light, ambient, additional lights, fog), to measure what leaks in.
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

float _PresentimentSceneLight;
float4 _PresentimentUiAmbient; // rgb: the UI's own ambient; a > 0.5: use it, and ignore the scene's ambient and fog


float3 ShadeModelScene(float3 color, float3 worldNormal, float3 positionWS, float4 positionCS, float fogFactor)
{
    if (_PresentimentSceneLight < 0.5) return ShadeModel(color, worldNormal);
    float3 n = normalize(worldNormal);
    Light main = GetMainLight();
    uint layers = GetMeshRenderingLayer();
    bool own = _PresentimentUiAmbient.a > 0.5;
    // The scene's ambient has no layers: it is the same for every object. So the UI brings its own.
    float3 light = own ? _PresentimentUiAmbient.rgb : SampleSH(n);
    if (IsMatchingLightLayer(main, layers)) light += main.color * saturate(dot(n, main.direction));
    #if defined(_ADDITIONAL_LIGHTS) || USE_FORWARD_PLUS
        InputData inputData = (InputData)0;
        inputData.positionWS = positionWS;
        inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
        #if USE_CLUSTER_LIGHT_LOOP
        // Forward+ keeps directional lights apart from the tiled ones.
        [loop] for (uint d = 0; d < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); d++)
        {
            Light dl = GetAdditionalLight(d, positionWS);
            if (IsMatchingLightLayer(dl, layers)) light += dl.color * saturate(dot(n, dl.direction));
        }
        #endif
        uint count = GetAdditionalLightsCount();
        LIGHT_LOOP_BEGIN(count)
            Light l = GetAdditionalLight(lightIndex, positionWS);
            if (IsMatchingLightLayer(l, layers)) light += l.color * (l.distanceAttenuation * saturate(dot(n, l.direction)));
        LIGHT_LOOP_END
    #endif
    return own ? color * light : MixFog(color * light, fogFactor);
}
#endif

#endif
