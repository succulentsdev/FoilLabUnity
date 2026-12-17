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
//   - Cloud attenuation lives here. FoilLabSun.hlsl adds HDRP cascades in the receiving passes.
//   - Physical mode (_FlPhysical = 1, set by SkyWeatherController): the sun is in lux, the ambient probe and the sky
//     cube are HDRP's own (radiance, not pre-exposed), and HDRP exposes and tonemaps the frame. HDRP's colour buffer
//     holds pre-exposed linear values, so everything these passes light is multiplied by FL_Exposure() at the source
//     (light colour, ambient SH, environment reflection, fog colour), exactly where HDRP's own forward pass applies
//     GetCurrentExposureMultiplier(). toneMapping() becomes a passthrough. With _FlPhysical = 0 nothing changes.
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

// ---- physical lighting mode -------------------------------------------------------------------------------------------
float _FlPhysical;          // 1: HDRP physical sky / exposure drive the lighting (SkyWeatherController); 0: legacy look
float _FlMirrorExposure;    // the fixed exposure the planar mirror was rendered at (0 = none); the water rescales it to the live one
float _FlCaptureExposure;   // > 0 while a capture camera (planar mirror) renders: the main camera's exposure multiplier,
                            // because a capture camera has no exposure texture of its own
bool FL_IsPhysical() { return _FlPhysical > 0.5; }
float FL_Exposure() { return _FlCaptureExposure > 0.0 ? _FlCaptureExposure : GetCurrentExposureMultiplier(); }
float FL_PhysExposure() { return FL_IsPhysical() ? FL_Exposure() : 1.0; }   // 1 in the legacy look

// ---- main light ---------------------------------------------------------------------------------------------------
float4 _FlMainLightDir;     // xyz: toward the light (world)
float4 _FlMainLightColor;   // rgb: linear colour × intensity, as URP's _MainLightColor. Physical mode: colour × surface
                            // illuminance (lux) / π, because these URP-style BRDFs have no 1/π in their Lambert term

struct Light
{
    half3 direction;
    half3 color;
    float distanceAttenuation;
    half shadowAttenuation;
    uint layerMask;
};

// Cloud shadow: transmittance of the cloud layers along the main light, baked around the camera on the ground plane.
// A point above the ground is projected down the light ray first, so masts and hills take the shadow that falls on them.
TEXTURE2D(_FlCloudShadow);
float4 _FlCloudShadowParams;   // xy: map centre (world x, z), z: 1 / map extent (m), w: strength (0 = off)
half FL_CloudShadow(float3 positionWS)
{
    if (_FlCloudShadowParams.w <= 0.0) return 1.0;
    float3 L = normalize(_FlMainLightDir.xyz);
    float2 g = positionWS.xz - L.xz * (positionWS.y / max(L.y, 0.05));
    // texel rows run along the sim's web z (= -world z)
    float2 uv = float2(g.x - _FlCloudShadowParams.x, _FlCloudShadowParams.y - g.y) * _FlCloudShadowParams.z + 0.5;
    half t = SAMPLE_TEXTURE2D_LOD(_FlCloudShadow, s_linear_clamp_sampler, uv, 0).r;
    return lerp(1.0, t, _FlCloudShadowParams.w);
}

float4 TransformWorldToShadowCoord(float3 positionWS) { return float4(positionWS, 1); }   // w = 1: carries a position
half FL_MainLightShadow(float3 positionWS) { return FL_CloudShadow(positionWS); }

Light GetMainLight()
{
    Light l;
    l.direction = normalize(_FlMainLightDir.xyz);
    l.color = _FlMainLightColor.rgb * FL_PhysExposure();
    l.distanceAttenuation = 1.0;
    l.shadowAttenuation = 1.0;
    l.layerMask = 0xFFFFFFFF;
    return l;
}
Light GetMainLight(float4 shadowCoord)
{
    Light l = GetMainLight();
    if (shadowCoord.w > 0.5) l.shadowAttenuation = FL_MainLightShadow(shadowCoord.xyz);
    return l;
}
int GetAdditionalLightsCount() { return 0; }

// ---- ambient SH and the environment cube ----------------------------------------------------------------------------
float4 _FlSHAr, _FlSHAg, _FlSHAb, _FlSHBr, _FlSHBg, _FlSHBb, _FlSHC;

float3 SampleSH(float3 n)
{
    if (FL_IsPhysical())
    {
        // HDRP's ambient probe of the physically based sky (radiance SH, same convention as URP's: diffuse = SH × albedo)
        float4 sh[7];
        UNITY_UNROLL for (int k = 0; k < 7; k++) sh[k] = _AmbientProbeData[k];
        return max(0.0, SampleSH9(sh, n)) * FL_Exposure();
    }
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

// HDRP's sky cube (GGX-convolved per mip, radiance), pre-exposed here. Used in physical mode in place of _FlSpecCube.
float3 FL_SkyRadiance(float3 dirWS, float mip) { return SampleSkyTexture(dirWS, mip, 0).rgb * FL_Exposure(); }

// BoatReflectionCube.cs: the solid things round the boat (sails, the other hull, the shore) as a premultiplied cube, alpha = coverage
TEXTURECUBE(_FlBoatCube); SAMPLER(sampler_FlBoatCube);
float _FlBoatCubeOn, _FlBoatCubeExposure;

static half FL_BoatCubeK = 1.0;

half3 GlossyEnvironmentReflection(half3 reflectVector, half perceptualRoughness, half occlusion)
{
    half mip = perceptualRoughness * (1.7 - 0.7 * perceptualRoughness) * UNITY_SPECCUBE_LOD_STEPS;
    half3 env;
    if (FL_IsPhysical()) env = FL_SkyRadiance(reflectVector, mip);
    else
    {
        half4 enc = SAMPLE_TEXTURECUBE_LOD(_FlSpecCube, sampler_FlSpecCube, reflectVector, mip);
        env = DecodeHDREnvironment(enc, _FlSpecCube_HDR);
    }
    // The cube is captured at the boat's centre and includes the boat itself, so thin parts (sails, alloy beams, rigging) would reflect a
    // blurred, parallax-wrong copy of themselves. FL_BoatCubeK is 0 for those (set in UniversalFragmentPBR); hulls and decks keep it.
    if (_FlBoatCubeOn > 0.5 && FL_BoatCubeK > 0.0)
    {
        float4 bc = SAMPLE_TEXTURECUBE_LOD(_FlBoatCube, sampler_FlBoatCube, reflectVector, min(mip, 6.0));
        if (FL_IsPhysical() && _FlBoatCubeExposure > 0.0) bc.rgb *= GetCurrentExposureMultiplier() / _FlBoatCubeExposure;
        env = env * (1.0 - saturate(bc.a)) + bc.rgb;
    }
    return env * occlusion;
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
// (physical mode sets _FlFogColor.w = 0, so MixFog passes through: HDRP fogs the opaque passes in its own
//  atmospheric-scattering pass. Transparent passes call FL_HdrpFog themselves.)

// HDRP's analytic height fog for a transparent surface, as AtmosphericScattering.hlsl evaluates the distant fog, from
// the camera to positionWS (absolute world). The volumetric-fog buffer is not sampled: the analytic fog runs the whole
// distance instead, so local fog volumes and light shafts are missing on the surface itself (they still show behind
// it, in the refracted scene). Returns the colour fogged; pre-exposed, as the colour it is given must be.
float FL_HeightFogOpticalDepth(float cosZenith, float startHeight, float len)
{
    // homogeneous below the base height, exponential above (core VolumeRendering's OpticalDepthHeightFog)
    float H = _HeightFogExponents.y, rcpH = _HeightFogExponents.x;
    float absZ = max(abs(cosZenith), 0.001), rcpAbsZ = rcp(absZ);
    float endHeight = startHeight + len * cosZenith;
    float minHeight = min(startHeight, endHeight);
    float h = max(minHeight - _HeightFogBaseHeight, 0.0);
    float homDist = clamp((_HeightFogBaseHeight - minHeight) * rcpAbsZ, 0.0, len);
    float expDist = len - homDist;
    float expMult = exp(-h * rcpH) * (1.0 - exp(-expDist * absZ * rcpH)) * (rcpAbsZ * H);
    return _HeightFogBaseExtinction * (homDist + expMult);
}
float3 FL_HdrpFog(float3 c, float3 positionWS)
{
    if (!FL_IsPhysical() || !_FogEnabled) return c;
    float3 toP = positionWS - _WorldSpaceCameraPos;
    float dist = length(toP);
    float3 V = -toP / max(dist, 1e-4);                 // HDRP's V: from the surface toward the camera
    float3 up = _PlanetUpAltitude.xyz;
    float cosZenith = -dot(V, up);
    float len = min(dist, _MaxFogDistance);
    float od = FL_HeightFogOpticalDepth(cosZenith, 0.0, len);   // camera-relative: the camera is at height 0
    float tr = exp(-od);
    float3 fogCol = _FogColor.rgb;
    if (_FogColorMode == 1.0)   // FOGCOLORMODE_SKY_COLOR: Uncharted 4 mip sky fog, as HDRP's GetFogColor
    {
        float mip = (1.0 - _MipFogParameters.z * saturate((dist - _MipFogParameters.x) / (_MipFogParameters.y - _MipFogParameters.x))) * 6.0;
        fogCol *= SampleSkyTexture(-V, mip, 0).rgb;
    }
    float3 volAlbedo = _HeightFogBaseScattering.xyz / max(_HeightFogBaseExtinction, 1e-7);
    return c * tr + fogCol * FL_Exposure() * volAlbedo * (1.0 - tr);
}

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
    half3 clearCoatNormalWS;   // the coat's own normal (zero: the base normal), so a weave or grit under a smooth coat stays under it
};

// Occlusion of the main light's direct term (1 = none): BoatLit / BoatSail set it from HDRP's screen-space AO
// (directLightingStrength) before calling UniversalFragmentPBR, standing in for the contact shadows these passes don't get.
static half FL_DirectOcclusion = 1.0;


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
#ifdef FL_NO_BOAT_CUBE
    FL_BoatCubeK = 0.0;
#else
    // only clear-coated gelcoat (hull, deck) reflects the cube: sail cloth (BoatLit cloth mode), trampoline, metal beams, masts and rigging
    // would reflect a blurred, mirrored copy of themselves (the far side's lettering showed through the sail)
    FL_BoatCubeK = (s.metallic < 0.5 && s.clearCoatMask > 0.0) ? 1.0 : 0.0;
#endif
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
    half3 radiance = l.color * (l.distanceAttenuation * l.shadowAttenuation * FL_DirectOcclusion);
    half3 direct = (diffuse + specular * specularTerm) * radiance * NdotL;

    if (s.clearCoatMask > 0.0)
    {
        // Clear coat (URP's two-layer model): a smooth dielectric film (F0 0.04) over the base; what it reflects never
        // reaches the base, so the base is dimmed by the coat's Fresnel. Gelcoat, varnished carbon.
        half3 Nc = dot(s.clearCoatNormalWS, s.clearCoatNormalWS) > 0.01 ? normalize(s.clearCoatNormalWS) : N;
        half NoVc = saturate(dot(Nc, V));
        half coatFresnel = 0.04 + 0.96 * Pow4(1.0 - NoVc);
        half cPerceptual = 1.0 - s.clearCoatSmoothness;
        half cRough = max(cPerceptual * cPerceptual, 0.0078125);
        half cRough2 = max(cRough * cRough, 6.103515625e-5);
        half3 coatEnv = GlossyEnvironmentReflection(reflect(-V, Nc), cPerceptual, s.occlusion);
        half3 coatIndirect = coatEnv * (1.0 / (cRough2 + 1.0)) * lerp(0.04, saturate(s.clearCoatSmoothness + 0.04), Pow4(1.0 - NoVc));
        half NdotLc = saturate(dot(Nc, l.direction));
        float NoHc = saturate(dot(float3(Nc), H));
        float dc = NoHc * NoHc * (cRough2 - 1.0) + 1.00001;
        half coatSpecTerm = cRough2 / ((dc * dc) * max(0.1, LoH * LoH) * (cRough * 4.0 + 2.0));
        half3 coatDirect = 0.04 * coatSpecTerm * radiance * NdotLc;
        half att = 1.0 - coatFresnel * s.clearCoatMask;
        color = color * att + coatIndirect * s.clearCoatMask;
        direct = direct * att + coatDirect * s.clearCoatMask;
    }
    color += direct;

    color += s.emission;
    return half4(color, s.alpha);
}

#endif // FOILLAB_HDRP_INCLUDED
