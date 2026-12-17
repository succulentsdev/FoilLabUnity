// FoilLabTerrainShadow.hlsl: soft terrain self-shadows at any distance on Lake Garda, from baked horizon maps (Tools/VenueBake/bake_venue_horizon.py).
// HDRP's directional shadow map ends long before the 3-35 km mountains, so ridges never shadow valleys without this.
//
// DATA: _FlHorizonMid0..3 (mid level, +-8000 geo m) and _FlHorizonFar0..3 (far level, +-40000 geo m): 1024^2 RGBA8, same extent / pixel
// convention as the macro textures (uv = (web-frame world m + half) / (2 half), half = 5600 / 28000 world m, row j along +z). Texture t holds
// azimuths 4t..4t+3 in R,G,B,A; azimuth k = k * 22.5 deg in the web frame, 0 = +x, increasing toward +z (direction (cos, sin) in (x, z)).
// Each byte is sin(max terrain elevation angle toward that azimuth, out to 25 km) over [FL_HORIZON_LO, FL_HORIZON_HI].
//
// SUN: sunDirWeb = unit vector toward the sun in the web frame = FL_ToWeb(normalize(_FlMainLightDir.xyz)). _FlMainLightDir is the same sun that
// lights the terrain (FoilLabPipelineGlobals: RenderSettings.sun, else the brightest directional light; xyz = toward the light, i.e. the negated
// light.forward that FL_SunVisibility passes to HDRP). FL_ToWeb flips z (Unity world z = -web z). Elevation sin = sunDirWeb.y, azimuth =
// atan2(z, x) of the web-frame direction.
//
// PENUMBRA: smoothstep over sin(elevation) with full width = sun disc 0.27 deg + the map's own blur (mid 1.5 deg, far 3 deg: texel, quantisation,
// 22.5 deg azimuth interpolation and the max-pooled marching). Fetches use SAMPLE_TEXTURE2D_LOD(0) (no derivatives), so the branches below are
// legal in non-uniform flow; they depend only on the interpolated position, not on per-pixel data other than the cover weights.
#ifndef FL_TERRAIN_SHADOW_INCLUDED
#define FL_TERRAIN_SHADOW_INCLUDED

TEXTURE2D(_FlHorizonMid0); SAMPLER(sampler_FlHorizonMid0);
TEXTURE2D(_FlHorizonMid1); TEXTURE2D(_FlHorizonMid2); TEXTURE2D(_FlHorizonMid3);
TEXTURE2D(_FlHorizonFar0); SAMPLER(sampler_FlHorizonFar0);
TEXTURE2D(_FlHorizonFar1); TEXTURE2D(_FlHorizonFar2); TEXTURE2D(_FlHorizonFar3);
float _FlHorizonOn;

static const float FL_HORIZON_LO = -0.10;
static const float FL_HORIZON_HI = 0.80;
static const float FL_HORIZON_MID_HALF = 5600.0;    // 8000 geo m * 0.7
static const float FL_HORIZON_FAR_HALF = 28000.0;   // 40000 geo m * 0.7

// sin(horizon elevation) toward azimuth index k (0..15) at the uv of the mid (far = false) or far level.
float FL_HorizonSin(int k, float2 uv, bool far)
{
    int t = k >> 2, c = k & 3;
    float4 v;
    if (far)
    {
        if (t == 0) v = SAMPLE_TEXTURE2D_LOD(_FlHorizonFar0, sampler_FlHorizonFar0, uv, 0);
        else if (t == 1) v = SAMPLE_TEXTURE2D_LOD(_FlHorizonFar1, sampler_FlHorizonFar0, uv, 0);
        else if (t == 2) v = SAMPLE_TEXTURE2D_LOD(_FlHorizonFar2, sampler_FlHorizonFar0, uv, 0);
        else v = SAMPLE_TEXTURE2D_LOD(_FlHorizonFar3, sampler_FlHorizonFar0, uv, 0);
    }
    else
    {
        if (t == 0) v = SAMPLE_TEXTURE2D_LOD(_FlHorizonMid0, sampler_FlHorizonMid0, uv, 0);
        else if (t == 1) v = SAMPLE_TEXTURE2D_LOD(_FlHorizonMid1, sampler_FlHorizonMid0, uv, 0);
        else if (t == 2) v = SAMPLE_TEXTURE2D_LOD(_FlHorizonMid2, sampler_FlHorizonMid0, uv, 0);
        else v = SAMPLE_TEXTURE2D_LOD(_FlHorizonMid3, sampler_FlHorizonMid0, uv, 0);
    }
    float b = c == 0 ? v.r : (c == 1 ? v.g : (c == 2 ? v.b : v.a));
    return FL_HORIZON_LO + b * (FL_HORIZON_HI - FL_HORIZON_LO);
}

// Sun visibility 0..1 (1 = lit) of the terrain at one level for the sun at sunSin (elevation sine) / az (web azimuth, rad).
float FL_HorizonLevelVis(float2 uv, float sunSin, float azT, float halfWidthSin, bool far)
{
    int k0 = (int)floor(azT); float f = azT - k0;
    int k1 = (k0 + 1) & 15; k0 = k0 & 15;
    float h = lerp(FL_HorizonSin(k0, uv, far), FL_HorizonSin(k1, uv, far), f);
    return smoothstep(-halfWidthSin, halfWidthSin, sunSin - h);
}

// Terrain self-shadow at a web-frame world position (the terrain shader's vTerLocal): 1 lit, 0 shadowed by distant terrain.
float FL_TerrainHorizonShadow(float2 webLocal, float3 sunDirWeb)
{
    float sunSin = sunDirWeb.y;
    float az = atan2(sunDirWeb.z, sunDirWeb.x);                              // web frame, 0 = +x toward +z
    float azT = (az < 0.0 ? az + 6.28318530718 : az) * (16.0 / 6.28318530718);
    float2 uvM = (webLocal + FL_HORIZON_MID_HALF) / (2.0 * FL_HORIZON_MID_HALF);
    float2 uvF = (webLocal + FL_HORIZON_FAR_HALF) / (2.0 * FL_HORIZON_FAR_HALF);
    float2 em = abs(uvM - 0.5) * 2.0, ef = abs(uvF - 0.5) * 2.0;
    float wM = 1.0 - smoothstep(0.80, 0.97, max(em.x, em.y));                // as FL_MacroFetch
    float wF = 1.0 - smoothstep(0.88, 0.99, max(ef.x, ef.y));
    const float wMid = sin(radians((0.27 + 1.5) * 0.5));                     // half width of the smoothstep in sin space
    const float wFar = sin(radians((0.27 + 3.0) * 0.5));
    float vF = 1.0, vM = 1.0;
    if (wM < 1.0 && wF > 0.0) vF = FL_HorizonLevelVis(uvF, sunSin, azT, wFar, true);
    if (wM > 0.0) vM = FL_HorizonLevelVis(uvM, sunSin, azT, wMid, false);
    float v = lerp(vF, vM, wM);
    return lerp(1.0, v, max(wM, wF));                                        // outside both maps: unshadowed
}

#endif
