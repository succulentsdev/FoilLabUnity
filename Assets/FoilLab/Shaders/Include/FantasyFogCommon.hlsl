// FantasyFogCommon.hlsl — the Dreaming River's extra transparent props (FantasySheet, FantasySpray, FantasyBillow) share the fantasy fog and the value-noise fbm of the web GLSL.
// Those live in the generated trail fragment stage (applyFog, fbm2g), which wants the trail's uniforms and statics declared first; declared here, unused by these shaders.
// Globals FantasyMapView sets: uTime uSunDir uFogCol uFogSun uFogDen uFogHeight uHFog uFogRange uFogNear uFogMid uFogFar uFogHor.
#ifndef FANTASY_FOG_COMMON
#define FANTASY_FOG_COMMON
float uTime; float3 uSunDir; float3 uFogCol, uFogSun; float uFogDen, uFogHeight;
float4 uHFog, uFogRange; float3 uFogNear, uFogMid, uFogFar, uFogHor;
float3 uColA, uColB; float uMode, uBright, _Additive;
#define FA_F(i) (_Additive > 0.5)
static float vAge, vSide, vHalf, vDist; static float3 vW;
#include "../Generated/FantasyTrailFS.hlsl"
#endif
