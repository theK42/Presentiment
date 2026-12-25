// The shadow pass of every look.
#include "LookCommon.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

float3 _LightDirection;

float4 ShadowVertex(LookAttributes input) : SV_POSITION
{
    float3 world = TransformObjectToWorld(input.position.xyz);
    return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(world, TransformObjectToWorldNormal(input.normal), _LightDirection)));
}

float4 ShadowFragment() : SV_Target { return 0; }
