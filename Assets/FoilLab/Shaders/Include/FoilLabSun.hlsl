#ifndef FOILLAB_SUN_INCLUDED
#define FOILLAB_SUN_INCLUDED
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#define PUNCTUAL_SHADOW_LOW
#define DIRECTIONAL_SHADOW_MEDIUM
#define AREA_SHADOW_MEDIUM
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Lighting/Lighting.hlsl"
#include "FoilLabHDRP.hlsl"

// The shadow atlas uses camera-relative positions. Capture cameras omit shadow maps.
float FL_SunVisibility(float4 screen, float3 world, float3 normal)
{
    if (!FL_IsPhysical() || _FlCaptureExposure > 0 || _DirectionalShadowIndex < 0) return 1.0;
    DirectionalLightData light = _DirectionalLightDatas[_DirectionalShadowIndex];
    if (light.shadowIndex < 0) return 1.0;
    HDShadowContext ctx = InitShadowContext();
    float visibility = GetDirectionalShadowAttenuation(ctx, screen.xy, GetCameraRelativePositionWS(world),
        SafeNormalize(normal), light.shadowIndex, -light.forward);
    return lerp(1.0, visibility, light.shadowDimmer);
}
#endif
