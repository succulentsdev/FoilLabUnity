// FoilLabHDRP.hlsl — the slice of URP's shader API the FoilLab shaders were written against, rebuilt on HDRP's
// ShaderVariables. Include first, in place of URP's Core.hlsl / Lighting.hlsl / DeclareDepthTexture.hlsl /
// DeclareOpaqueTexture.hlsl / Shadows.hlsl.
//
// What changes under HDRP and how this file hides it:
//   - Camera-relative rendering: HDRP's UNITY_MATRIX_M / TransformObjectToWorld give positions relative to the camera.
//     The FoilLab shaders do world-space maths (waves, shore, fog, the web-frame mirror), so TransformObjectToWorld and
//     TransformWorldToHClip below take and give ABSOLUTE world positions. FL_MATRIX_M_ABS and FL_MATRIX_V_ABS are the
//     absolute model / view matrices for code that multiplies matrices itself.
//   - No URP main light, ambient SH, fog or reflection probe: FoilLabPipelineGlobals.cs sets _FlMainLight*, _FlSH*,
//     _FlFog* and _FlSpecCube every frame from the scene's sun, the baked sky and RenderSettings.
//   - Scene colour / depth: FoilLabCustomPasses copies the opaque colour and depth before transparents into plain
//     full-size 2D textures (_FlSceneColor / _FlSceneDepth), sampled with 0..1 screen uvs as URP's copies were.
//   - Shadows: HDRP's shadow atlas is not readable from these hand-written passes; shadow attenuation is 1 for now.
#ifndef FOILLAB_HDRP_INCLUDED
#define FOILLAB_HDRP_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/EntityLighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ImageBasedLighting.hlsl"

#define kDielectricSpec half4(0.04, 0.04, 0.04, 1.0 - 0.04)
half OneMinusReflectivityMetallic(half metallic) { return kDielectricSpec.a * (1.0 - metallic); }

// ---- absolute world space ----------------------------------------------------------------------------------------
#define FL_MATRIX_M_ABS GetRawUnityObjectToWorld()

float4x4 FL_ViewAbs()
{
    float4x4 t = float4x4(1, 0, 0, -_WorldSpaceCameraPos.x, 0, 1, 0, -_WorldSpaceCameraPos.y, 0, 0, 1, -_WorldSpaceCameraPos.z, 0, 0, 0, 1);
    return mul(UNITY_MATRIX_V, t);
}
#define FL_MATRIX_V_ABS FL_ViewAbs()

float3 FL_ObjectToWorldAbs(float3 positionOS) { return GetAbsolutePositionWS(TransformObjectToWorld(positionOS)); }
float4 FL_WorldAbsToHClip(float3 positionWS) { return mul(UNITY_MATRIX_VP, float4(GetCameraRelativePositionWS(positionWS), 1.0)); }
float3 FL_ViewDirAbs(float3 positionWS) { return normalize(_WorldSpaceCameraPos - positionWS); }
float3 FL_WorldAbsToView(float3 positionWS) { return TransformWorldToView(GetCameraRelativePositionWS(positionWS)); }

// From here on the URP names mean absolute world positions.
#define TransformObjectToWorld(p) FL_ObjectToWorldAbs(p)
#define TransformWorldToHClip(p) FL_WorldAbsToHClip(p)
#define TransformWorldToView(p) FL_WorldAbsToView(p)   // HDRP's view matrix is camera-relative: without this, drawn geometry
                                                     // is shifted by the camera's world position (and misses its depth pass)
#define GetWorldSpaceNormalizeViewDir(p) FL_ViewDirAbs(p)
#define GetWorldSpaceViewDir(p) (_WorldSpaceCameraPos - (p))

float2 GetNormalizedScreenSpaceUV(float4 positionCS) { return positionCS.xy * _ScreenSize.zw; }
float2 GetNormalizedScreenSpaceUV(float2 positionCS) { return positionCS * _ScreenSize.zw; }

#ifndef UNITY_Z_0_FAR_FROM_CLIPSPACE
    #if UNITY_REVERSED_Z
        #define UNITY_Z_0_FAR_FROM_CLIPSPACE(coord) max(((1.0 - (coord) / _ProjectionParams.y) * _ProjectionParams.z), 0)
    #else
        #define UNITY_Z_0_FAR_FROM_CLIPSPACE(coord) (coord)
    #endif
#endif

// ---- scene colour / depth (opaque copies) ------------------------------------------------------------------------
#ifndef FL_NO_SCENE_DECL
TEXTURE2D(_FlSceneColor); SAMPLER(sampler_FlSceneColor);
TEXTURE2D_FLOAT(_FlSceneDepth); SAMPLER(sampler_FlSceneDepth);
float SampleSceneDepth(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_FlSceneDepth, s_point_clamp_sampler, uv, 0).r; }
float3 SampleSceneColor(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_FlSceneColor, s_linear_clamp_sampler, uv, 0).rgb; }
#endif

// ---- main light ---------------------------------------------------------------------------------------------------
float4 _FlMainLightDir;     // xyz: toward the light (world)
float4 _FlMainLightColor;   // rgb: linear colour × intensity, as URP's _MainLightColor

struct Light
{
    half3 direction;
    half3 color;
    float distanceAttenuation;
    half shadowAttenuation;
    uint layerMask;
};

float4 TransformWorldToShadowCoord(float3 positionWS) { return float4(0, 0, 0, 0); }
half FL_MainLightShadow(float3 positionWS) { return 1.0; }

Light GetMainLight()
{
    Light l;
    l.direction = normalize(_FlMainLightDir.xyz);
    l.color = _FlMainLightColor.rgb;
    l.distanceAttenuation = 1.0;
    l.shadowAttenuation = 1.0;
    l.layerMask = 0xFFFFFFFF;
    return l;
}
Light GetMainLight(float4 shadowCoord) { return GetMainLight(); }
int GetAdditionalLightsCount() { return 0; }

// ---- ambient SH and the environment cube ----------------------------------------------------------------------------
float4 _FlSHAr, _FlSHAg, _FlSHAb, _FlSHBr, _FlSHBg, _FlSHBb, _FlSHC;

float3 SampleSH(float3 n)
{
    float4 N = float4(n, 1.0);
    float3 r;
    r.r = dot(_FlSHAr, N); r.g = dot(_FlSHAg, N); r.b = dot(_FlSHAb, N);
    float4 v = n.xyzz * n.yzzx;
    r.r += dot(_FlSHBr, v); r.g += dot(_FlSHBg, v); r.b += dot(_FlSHBb, v);
    r += _FlSHC.rgb * (n.x * n.x - n.y * n.y);
    return max(0.0, r);
}

TEXTURECUBE(_FlSpecCube); SAMPLER(sampler_FlSpecCube);
float4 _FlSpecCube_HDR;
#define unity_SpecCube0 _FlSpecCube
#define samplerunity_SpecCube0 sampler_FlSpecCube
#define unity_SpecCube0_HDR _FlSpecCube_HDR

#ifndef UNITY_SPECCUBE_LOD_STEPS
    #define UNITY_SPECCUBE_LOD_STEPS 6
#endif

half3 GlossyEnvironmentReflection(half3 reflectVector, half perceptualRoughness, half occlusion)
{
    half mip = perceptualRoughness * (1.7 - 0.7 * perceptualRoughness) * UNITY_SPECCUBE_LOD_STEPS;
    half4 enc = SAMPLE_TEXTURECUBE_LOD(_FlSpecCube, sampler_FlSpecCube, reflectVector, mip);
    return DecodeHDREnvironment(enc, _FlSpecCube_HDR) * occlusion;
}

// ---- fog (RenderSettings, as URP's unity_FogParams / unity_FogColor) ----------------------------------------------
float4 _FlFogParams;   // x density/sqrt(ln2), y density/ln2, z -1/(end-start), w end/(end-start)
float4 _FlFogColor;    // rgb linear, w mode: 0 off, 1 linear, 2 exp, 3 exp2
#define unity_FogParams _FlFogParams
#define unity_FogColor _FlFogColor

float ComputeFogFactor(float zPositionCS)
{
    float z = UNITY_Z_0_FAR_FROM_CLIPSPACE(zPositionCS);
    if (_FlFogColor.w < 0.5) return 0.0;
    if (_FlFogColor.w < 1.5) return saturate(z * _FlFogParams.z + _FlFogParams.w);
    return _FlFogParams.x * z;
}
float ComputeFogIntensity(float fogFactor)
{
    if (_FlFogColor.w < 0.5) return 1.0;
    if (_FlFogColor.w < 1.5) return fogFactor;
    if (_FlFogColor.w < 2.5) return saturate(exp2(-fogFactor));
    return saturate(exp2(-fogFactor * fogFactor));
}
float3 MixFogColor(float3 c, float3 fogColor, float fogFactor) { return lerp(fogColor, c, ComputeFogIntensity(fogFactor)); }
float3 MixFog(float3 c, float fogFactor) { return MixFogColor(c, _FlFogColor.rgb, fogFactor); }

// ---- URP's PBR forward model (BRDFData / DirectBRDF / GlobalIllumination), main light only -----------------------------
struct InputData
{
    float3 positionWS;
    float4 positionCS;
    float3 normalWS;
    half3 viewDirectionWS;
    float4 shadowCoord;
    half fogCoord;
    half3 bakedGI;
    float2 normalizedScreenSpaceUV;
    half4 shadowMask;
};

struct SurfaceData
{
    half3 albedo;
    half3 specular;
    half metallic;
    half smoothness;
    half3 normalTS;
    half3 emission;
    half occlusion;
    half alpha;
    half clearCoatMask;
    half clearCoatSmoothness;
};

half4 UniversalFragmentPBR(InputData d, SurfaceData s)
{
    half oneMinusReflectivity = 0.96 * (1.0 - s.metallic);
    half reflectivity = 1.0 - oneMinusReflectivity;
    half3 diffuse = s.albedo * oneMinusReflectivity;
    half3 specular = lerp(half3(0.04, 0.04, 0.04), s.albedo, s.metallic);
    half perceptualRoughness = 1.0 - s.smoothness;
    half roughness = max(perceptualRoughness * perceptualRoughness, 0.0078125);
    half roughness2 = max(roughness * roughness, 6.103515625e-5);
    half normalizationTerm = roughness * 4.0 + 2.0;
    half grazingTerm = saturate(s.smoothness + reflectivity);

    half3 N = d.normalWS, V = d.viewDirectionWS;
    // GlobalIllumination: SH diffuse + environment specular with URP's EnvironmentBRDF
    half NoV = saturate(dot(N, V));
    half fresnelTerm = Pow4(1.0 - NoV);
    half3 indirectDiffuse = d.bakedGI * s.occlusion;
    half3 indirectSpecular = GlossyEnvironmentReflection(reflect(-V, N), perceptualRoughness, s.occlusion);
    half surfaceReduction = 1.0 / (roughness2 + 1.0);
    half3 color = indirectDiffuse * diffuse + surfaceReduction * indirectSpecular * lerp(specular, grazingTerm, fresnelTerm);

    // main light: Lambert + URP's minimalist Cook-Torrance
    Light l = GetMainLight(d.shadowCoord);
    half NdotL = saturate(dot(N, l.direction));
    float3 H = SafeNormalize(float3(l.direction) + float3(V));
    float NoH = saturate(dot(float3(N), H));
    half LoH = saturate(dot(l.direction, H));
    float dd = NoH * NoH * (roughness2 - 1.0) + 1.00001;
    half specularTerm = roughness2 / ((dd * dd) * max(0.1, LoH * LoH) * normalizationTerm);
    color += (diffuse + specular * specularTerm) * l.color * (l.distanceAttenuation * l.shadowAttenuation * NdotL);

    color += s.emission;
    return half4(color, s.alpha);
}

#endif // FOILLAB_HDRP_INCLUDED
