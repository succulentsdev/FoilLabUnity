#ifndef FOILLAB_SUN_INCLUDED
#define FOILLAB_SUN_INCLUDED
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#define PUNCTUAL_SHADOW_LOW
#define DIRECTIONAL_SHADOW_MEDIUM
#define AREA_SHADOW_MEDIUM
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Lighting/Lighting.hlsl"
// what HDRP's cloud-shadow lookup reads: the planet (camera-relative centre, radius) and the cloud deck's base altitude
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Sky/PhysicallyBasedSky/ShaderVariablesPhysicallyBasedSky.cs.hlsl"
#ifndef _PlanetCenterPosition
#define _PlanetCenterPosition _PlanetCenterRadius.xyz
#endif
#ifndef _PlanetaryRadius
#define _PlanetaryRadius _PlanetCenterRadius.w
#endif
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Lighting/LightLoop/VolumetricCloudsShadowSampling.hlsl"
#include "FoilLabHDRP.hlsl"

// The shadow atlas uses camera-relative positions. Capture cameras omit shadow maps.
float FL_SunVisibility(float4 screen, float3 world, float3 normal)
{
    if (!FL_IsPhysical() || _FlCaptureExposure > 0 || _DirectionalShadowIndex < 0) return 1.0;
    DirectionalLightData light = _DirectionalLightDatas[_DirectionalShadowIndex];
    // HDRP's volumetric cloud shadow, as its own Lit pass applies it (SurfaceShading.hlsl). Without it the FoilLab passes kept the
    // full clear-sky beam under an overcast or squall deck: hard boat shadows and a sun glint on the water below a grey sky.
    float clouds = 1.0;
    if (_VolumetricCloudsShadowOriginToggle.w == 1.0) clouds = EvaluateVolumetricCloudsShadows(light, GetCameraRelativePositionWS(world));
    if (light.shadowIndex < 0) return clouds;
    HDShadowContext ctx = InitShadowContext();
    float visibility = GetDirectionalShadowAttenuation(ctx, screen.xy, GetCameraRelativePositionWS(world),
        SafeNormalize(normal), light.shadowIndex, -light.forward);
    return clouds * lerp(1.0, visibility, light.shadowDimmer);
}
#endif
