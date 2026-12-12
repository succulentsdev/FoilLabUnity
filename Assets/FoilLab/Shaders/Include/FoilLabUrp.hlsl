// FoilLabUrp.hlsl — the include the URP / WebGL build's newer shaders (WaterRealistic, Underwater, Unlit*) share. The HDRP branch
// had FoilLabHDRP.hlsl here (camera-relative rendering, HDRP exposure, fog and sky, custom-pass scene copies); URP needs none of it:
// positions are already absolute, the scene copies are URP's own opaque / depth textures, and "physical mode" (HDRP's sky and
// exposure driving the lighting) does not exist, so those hooks are constants.
#ifndef FOILLAB_URP_INCLUDED
#define FOILLAB_URP_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#if defined(_FL_REFR) || defined(FL_NEED_SCENE)
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
#endif

#define FL_MATRIX_M_ABS UNITY_MATRIX_M
#define FL_MATRIX_V_ABS UNITY_MATRIX_V

float _FlMirrorExposure;
bool FL_IsPhysical() { return false; }
float FL_Exposure() { return 1.0; }
float FL_PhysExposure() { return 1.0; }
float GetCurrentExposureMultiplier() { return 1.0; }
float3 FL_SkyRadiance(float3 dirWS, float mip) { return 0.0.xxx; }
float3 FL_HdrpFog(float3 c, float3 positionWS) { return c; }

#endif // FOILLAB_URP_INCLUDED
