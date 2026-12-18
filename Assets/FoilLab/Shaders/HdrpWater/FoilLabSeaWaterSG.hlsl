// FoilLabSeaWaterSG.hlsl: Shader Graph Custom Function file for the HDRP Water ocean (HdrpOceanSwitch, Docs/HDRP_WATER_TOGGLE.md).
// Resources/FoilLabSeaWater.shadergraph is HDRP's default Water graph rewired to these two functions, so nobody
// wires anything by hand:
//   vertex:   FoilLabSeaDisplacement replaces "Evaluate Simulation Displacement" (feeds the Displacement and LowFrequencyHeight blocks);
//   fragment: FoilLabSeaNormal supplies sea normals, surface foam and subsurface air to native HDRP lighting.
// The waves are the ones the boat rides: SpectralOcean's FFT grids (FoilLabFft.hlsl) when that ocean is on, else SeaField's
// wave array (FoilLabGerstner.hlsl), the same terms WaterRealistic draws. On top: the wave-equation wake (WakeWaveSimulator's
// globals) and the attached bow ridge (FoilLabBow.hlsl). HdrpOceanSwitch copies the per-material uniforms every frame from
// EnvironmentView.WaterMaterial onto this graph's material.
// Frames: the WaterSurface sits at the origin with no rotation, so HDRP's water object space is Unity world space (absolute).
// FoilLab's web frame mirrors z: web (x, z) = (x, -z).
#ifndef FOILLAB_SEA_WATER_SG_INCLUDED
#define FOILLAB_SEA_WATER_SG_INCLUDED

#ifndef SHADERGRAPH_PREVIEW
#include "Assets/FoilLab/Shaders/Include/FoilLabGerstner.hlsl"
#include "Assets/FoilLab/Shaders/Include/FoilLabFft.hlsl"
#include "Assets/FoilLab/Shaders/Include/FoilLabBow.hlsl"
#include "Assets/FoilLab/Shaders/Include/FoilLabWake.hlsl"
#include "Assets/FoilLab/Shaders/Include/FoilLabHullFoam.hlsl"
#undef NW
#undef NS

// the wave-equation wake (WakeWaveSimulator publishes these as globals): height (m), window (xy corner web xz, z size m, w texel m)
TEXTURE2D(_WakeHeightTex); SAMPLER(sampler_WakeHeightTex);
TEXTURE2D(_WakeFoamTex); SAMPLER(sampler_WakeFoamTex);
float4 _WakeGridParams;
float _WakeHeightScale;

float FLSG_WakeUv(float2 pw, out float2 uv)
{
    uv = (pw - _WakeGridParams.xy) / _WakeGridParams.z;
    float2 e = min(uv, 1.0 - uv);
    float fade = smoothstep(0.0, 0.1, min(e.x, e.y)) * (1.0 - smoothstep(0.36, 0.5, length(uv - 0.5)));
    uv = saturate(uv);
    return fade;
}

// SeaField's analytic normal (web frame) at local = p - origin; detail slots fade by the pixel footprint
void FLSG_SeaNormal(float2 local, float fw, float fs, float footprint, out float3 nWeb, out float3 lWeb, out float jac)
{
    float dxx = 0, dxz = 0, dzx = 0, dzz = 0, dyx = 0, dyz = 0, lx = 0, lz = 0;
    int nd = (int)uSeaCfg0.x, n = (int)uSeaCfg0.y;
    [loop] for (int i = 0; i < n; i++)
    {
        float4 A = uSeaA[i], B = uSeaB[i];
        bool detail = i >= nd;
        float f = (detail ? fw : (A.w > 0.5 ? fs : fw)) * (1.0 - smoothstep(0.12 * B.w, 0.4 * B.w, footprint));
        float th = A.z * dot(A.xy, local) + B.z;
        float s = sin(th), c = cos(th);
        if (!detail)
        {
            float hk = f * B.y * A.z * c;
            dxx -= hk * A.x * A.x; dxz -= hk * A.x * A.y; dzx -= hk * A.y * A.x; dzz -= hk * A.y * A.y;
        }
        float ak = f * B.x * A.z * s;
        dyx -= ak * A.x; dyz -= ak * A.y;
        if (!detail) { lx -= ak * A.x; lz -= ak * A.y; }
    }
    nWeb = normalize(cross(float3(dxz, dyz, 1 + dzz), float3(1 + dxx, dyx, dzx)));
    lWeb = normalize(cross(float3(dxz, lz, 1 + dzz), float3(1 + dxx, lx, dzx)));
    jac = (1 + dxx) * (1 + dzz) - dxz * dzx;
}

// F4 panel (WaterVisualTuner pushes _FLCap* / _FLRip* / _FLSmooth*; EnvironmentView the wind and uFoldRms). A value <= 0 = never set: defaults.
float _FLCapThr, _FLCapCov, _FLCapOnsetKt, _FLCapBreak, _FLCapStreak, _FLCapDebug, _FLCapTrail;
float _FLRipStr, _FLRipTile, _FLRipScroll, _FLRipFade, _FLGustStr, _FLGustScale, _FLWindCouple;
float _FLSmoothMin, _FLSmoothMax, _FLFoamSmooth;
float _FLWindKt, _FLHs;
float4 _FLWindDir;
float uFoldRms;

float FLSG_Hash(float2 q) { q = frac(q * float2(123.34, 456.21)); q += dot(q, q + 45.32); return frac(q.x * q.y); }
// value noise and its gradient (d/dq)
float3 FLSG_NoiseD(float2 q)
{
    float2 i = floor(q), f = frac(q);
    float2 u = f * f * (3.0 - 2.0 * f), du = 6.0 * f * (1.0 - f);
    float a = FLSG_Hash(i), b = FLSG_Hash(i + float2(1, 0)), c = FLSG_Hash(i + float2(0, 1)), d = FLSG_Hash(i + float2(1, 1));
    float v = a + (b - a) * u.x + (c - a) * u.y + (a - b - c + d) * u.x * u.y;
    float2 g = du * float2(b - a + (a - b - c + d) * u.y, c - a + (a - b - c + d) * u.x);
    return float3(v, g);
}
float FLSG_Noise(float2 q) { return FLSG_NoiseD(q).x; }
// three-octave value noise, each octave faded to its mean (0.5) once its cells shrink under the pixel (no shimmer at range)
float FLSG_Fbm(float2 q, float cellsPerPixel)
{
    float n0 = lerp(FLSG_Noise(q), 0.5, smoothstep(0.3, 0.8, cellsPerPixel));
    float n1 = lerp(FLSG_Noise(q * 2.3 + 3.7), 0.5, smoothstep(0.3, 0.8, cellsPerPixel * 2.3));
    float n2 = lerp(FLSG_Noise(q * 5.1 + 9.2), 0.5, smoothstep(0.3, 0.8, cellsPerPixel * 5.1));
    return n0 * 0.55 + n1 * 0.3 + n2 * 0.15;
}
float2 FLSG_WindDir() { return dot(_FLWindDir.xy, _FLWindDir.xy) > 1e-4 ? normalize(_FLWindDir.xy) : float2(0.707, 0.707); }
float2 FLSG_Rot(float2 v, float a) { float s = sin(a), c = cos(a); return float2(c * v.x - s * v.y, s * v.x + c * v.y); }

// distance to the nearest jittered cell centre (0 at a centre, ~0.5-0.7 at the cell walls)
float FLSG_CellF1(float2 q)
{
    float2 i = floor(q), f = frac(q);
    float d = 8.0;
    [unroll] for (int y = -1; y <= 1; y++)
    [unroll] for (int x = -1; x <= 1; x++)
    {
        float2 o = float2(x, y);
        float2 h = float2(FLSG_Hash(i + o), FLSG_Hash(i + o + 17.31));
        float2 r = o + 0.15 + 0.7 * h - f;
        d = min(d, dot(r, r));
    }
    return sqrt(d);
}

// whitewash: a bubble raft broken at three scales. Each cell is a bubble or a gap whose hole grows as the foam thins (thin = 0 dense .. 1
// nearly gone): ~60 cm gaps of open water, ~13 cm bubbles and ~5 cm bubbles. Even fresh foam keeps visible bubbles and gaps; thin foam
// is a lace of walls round big holes. Each scale is replaced by its mean once its cells are smaller than the pixel (no shimmer).
float FLSG_BubbleLayer(float2 q, float r, float soft, float cellsPerPixel)
{
    float t = smoothstep(r, r + soft, FLSG_CellF1(q));
    return lerp(t, saturate(1.0 - 1.4 * r), smoothstep(0.3, 0.8, cellsPerPixel));
}
float FLSG_Bubbles(float2 q, float thin, float cellsPerPixel)
{
    thin = saturate(thin);
    float gaps = FLSG_BubbleLayer(q * 0.22 + 2.1, lerp(0.12, 0.5, thin), 0.2, cellsPerPixel * 0.22);
    float mid = FLSG_BubbleLayer(q, lerp(0.2, 0.52, thin), 0.1, cellsPerPixel);
    float fine = FLSG_BubbleLayer(q * 2.6 + 5.3, lerp(0.22, 0.48, thin), 0.12, cellsPerPixel * 2.6);
    // fine bubbles darken (holes in the sheet) rather than cut it, so dense foam stays foam with texture in it
    return gaps * mid * lerp(1.0, fine, 0.6);
}

// gust patches (cat's paws): 0..1, a 15-80 m noise drifting downwind
float FLSG_Gust(float2 w, float time)
{
    float2 wd = FLSG_WindDir();
    float scale = _FLGustScale > 0.0 ? _FLGustScale : 40.0;
    float2 q = float2(dot(w, wd) - time * (0.5 + 0.04 * _FLWindKt), dot(w, float2(-wd.y, wd.x))) / scale;
    float n = FLSG_Noise(q) * 0.65 + FLSG_Noise(q * 2.3 + 5.1) * 0.35;
    return saturate(smoothstep(0.38, 0.72, n) * (_FLGustScale > 0.0 ? _FLGustStr : 0.8));
}

// capillary ripples: two scrolling value-noise slope layers ~18 deg about the wind (web frame height gradient), faded by distance and
// pixel size; stronger in gusts, weaker in light air (WindCouple)
float2 FLSG_Ripples(float2 w, float dist, float footprint, float gust, float time)
{
    bool set = _FLRipTile > 0.0;
    float str = set ? _FLRipStr : 1.0, tl = set ? _FLRipTile : 1.2, scroll = set ? _FLRipScroll : 0.6, fadeD = set ? _FLRipFade : 110.0;
    float couple = set ? _FLWindCouple : 0.25;
    float2 wd = FLSG_WindDir();
    float2 dA = FLSG_Rot(wd, 0.16), dB = FLSG_Rot(wd, -0.16);
    float2 qA = float2(dot(w, dA), dot(w, float2(-dA.y, dA.x))) * tl - float2(time * scroll * tl, 0.0);
    float2 qB = float2(dot(w, dB), dot(w, float2(-dB.y, dB.x))) * tl * 1.31 - float2(time * scroll * 0.78 * tl * 1.31, 0.0) + 17.3;
    float2 gA = (FLSG_NoiseD(qA).yz + 0.45 * 2.13 * FLSG_NoiseD(qA * 2.13 + 3.7).yz) * tl;
    float2 gB = (FLSG_NoiseD(qB).yz + 0.45 * 2.13 * FLSG_NoiseD(qB * 2.13 + 8.1).yz) * tl * 1.31;
    float2 sA = (gA.x * dA + gA.y * float2(-dA.y, dA.x)) * 0.03;
    float2 sB = (gB.x * dB + gB.y * float2(-dB.y, dB.x)) * 0.03;
    float fade = (1.0 - smoothstep(0.5 * fadeD, fadeD, dist)) * (1.0 - smoothstep(0.12, 0.45, footprint * tl * 2.0));
    float windW = lerp(1.0, lerp(0.35, 1.0, saturate(_FLWindKt / 14.0)), couple);
    return (sA + sB) * str * windW * (1.0 + 0.8 * gust) * fade;
}

// The foam pattern at one point of its flow (along, across: wind-frame metres, already moved by the flow). region/resRegion come from
// the masks; returns coverage, freshOut the fresh share.
float FLSG_FoamDraw(float along, float across, float active, float residual, float front, float footprint, float streakLen, float trail,
    out float freshOut)
{
    // fresh caps: patch outlines from a ~0.5 m noise stretched along the crest (downslope on the front face), eroded by the activity;
    // inside, a bubble raft that is dense at the core and opens into lace toward the patch edge
    float2 qc = float2(along * lerp(2.2, 1.1, front), across);
    float nC = FLSG_Fbm(qc, footprint * 2.2);
    float thrC = 1.0 - active;
    float region = smoothstep(thrC - 0.05, thrC + 0.2, nC);
    float cap = region * FLSG_Bubbles(float2(along, across) * 7.5, 1.0 - region, footprint * 7.5);
    // residual: thin lace and streaks stretched downwind (the bubble raft at its thinnest), broken into patches by a coarse noise
    float2 ql = float2(along / streakLen, across) * 1.6 + 3.1;
    float coarse = FLSG_Fbm(ql, footprint * 1.6);
    float resRegion = smoothstep(1.0 - residual, 1.2 - residual * 0.7, coarse + 0.2);
    float2 qr = float2(along / lerp(1.0, streakLen, 0.5), across) * 6.0 + 9.1;
    float lace = resRegion * FLSG_Bubbles(qr, lerp(0.55, 0.85, 1.0 - resRegion), footprint * 6.0) * saturate(trail / 0.3);
    freshOut = cap;
    return saturate(max(cap, lace * 0.7));
}

// Whitecaps. Breaking starts where the crest is compressed (1 - J) past a threshold in sigma of this sea (uFoldRms), in slow clusters
// along the wind, on the upper part of the wave (crestH) and mostly on its front face (front). The foam then MOVES like spilling
// whitewash: on the front face it rides downwind with the breaking crest (about the wind sea's phase speed) and slides down the face
// (downhill: the ridden waves' slope, down); elsewhere it barely drifts. A two-phase flow blend (two copies of the pattern, each moved
// for one period then faded out as the other takes over) lets the speed vary across the wave without the pattern stretching.
// Returns coverage 0..1; fresh: the fresh share (for the bubble plume and the foam's relief).
float FLSG_Whitecaps(float2 w, float comp, float2 pfoam, float footprint, float time, float front, float crestH, float2 down, out float fresh)
{
    bool set = _FLCapThr > 0.0;
    float thr = set ? _FLCapThr : 1.8, cov = set ? _FLCapCov : 0.55, onset = set ? _FLCapOnsetKt : 10.0;
    float breakScale = set ? max(_FLCapBreak, 1.0) : 35.0, streakLen = set ? max(_FLCapStreak, 1.0) : 4.0;
    float trail = set ? _FLCapTrail : 0.3;
    float2 wd = FLSG_WindDir(), wp = float2(-wd.y, wd.x);
    float along = dot(w, wd), across = dot(w, wp);
    float foldN = max(comp, 0.0) / (uFoldRms > 0.0 ? max(uFoldRms, 0.02) : 0.1);
    float2 bq = float2(along - time * 1.2, across) / breakScale;
    float breakN = FLSG_Noise(bq) * 0.6 + FLSG_Noise(bq * 2.3 + 4.4) * 0.4;
    float covLo = lerp(0.7, 0.2, saturate(cov));
    float breakMask = smoothstep(covLo, covLo + 0.15, breakN);
    float windGate = smoothstep(onset, onset + 5.0, _FLWindKt);
    float jitter = FLSG_Noise(w * 0.8 + time * 0.15) - 0.5;
    float onCrest = smoothstep(0.05, 0.45, crestH);
    float active = smoothstep(thr - 0.3, thr + 0.6, foldN + jitter * 0.5) * breakMask * windGate * lerp(0.3, 1.0, front) * onCrest;
    float age = saturate(pfoam.x);
    float residual = max(smoothstep(thr - 0.3, thr + 0.3, foldN) * breakMask * 0.25 * onCrest, age) * windGate;
    fresh = 0.0;
    if (_FLCapDebug > 1.5) return max(active, residual * 0.5);
    if (_FLCapDebug > 0.5) return saturate(foldN / (2.0 * thr)) * (foldN > thr ? 1.0 : 0.5);
    // flow velocity (m/s, web frame): ride with the crest and slide downhill on the front face, a slow drift elsewhere
    float c = 0.45 * _FLWindKt * 0.514444;
    float slope = length(down);
    float2 downN = slope > 1e-4 ? down / slope : wd;
    float2 vel = wd * (0.3 + 0.9 * c * front) + downN * (1.5 * front * saturate(slope * 4.0));
    const float period = 1.6;
    float ph0 = frac(time / period), ph1 = frac(time / period + 0.5);
    float wt0 = 1.0 - abs(2.0 * ph0 - 1.0);
    float2 o0 = vel * (ph0 * period), o1 = vel * (ph1 * period) + float2(3.7, 1.9);   // the second copy is offset: not the same pattern
    float f0, f1;
    float c0 = FLSG_FoamDraw(along - dot(o0, wd), across - dot(o0, wp), active, residual, front, footprint, streakLen, trail, f0);
    float c1 = FLSG_FoamDraw(along - dot(o1, wd) + 3.7, across - dot(o1, wp) + 1.9, active, residual, front, footprint, streakLen, trail, f1);
    fresh = lerp(f1, f0, wt0);
    // blend by max-weighted coverage, not a plain average: an average of two bubble rafts is a grey smear
    return saturate(lerp(c1, c0, smoothstep(0.2, 0.8, wt0)));
}

// tilts a web-frame normal by a height gradient (d height / d web x, d height / d web z)
float3 FLSG_Tilt(float3 n, float2 g) { return normalize(float3(n.x - g.x * n.y, n.y, n.z - g.y * n.y)); }
#endif

// Vertex. PositionOS: the undisplaced vertex (a Position node, object space). Displacement in Unity axes.
// LowFrequencyHeight: the swell height, 0..1 over the sea's Hs (HDRP's scattering uses it for crests).
void FoilLabSeaDisplacement_float(float3 PositionOS, out float3 Displacement, out float LowFrequencyHeight)
{
#ifdef SHADERGRAPH_PREVIEW
    Displacement = 0; LowFrequencyHeight = 0.5;
#else
    float2 p = float2(PositionOS.x, -PositionOS.z);
    float2 cam = float2(_WorldSpaceCameraPos.x, -_WorldSpaceCameraPos.z);
    float spacing = length(p - cam) * 0.004;   // ~0.23 deg of view: drops waves the far mesh cannot carry, keeps every wave near the boat
    float3 d = 0;
    if (FL_FftOn())
    {
        float f0, f1, depth;
        FL_FftFactors(p, f0, f1, depth);
        d = FL_FftDisp(p - uGridOffset, f0, f1, spacing);
    }
    else if (FL_SeaOn())
    {
        float fw, fs, depth;
        FL_SeaFactors(p, fw, fs, depth);
        d = FL_SeaDispF(p - uSeaCfg2.xy, fw, fs, spacing);
    }
    LowFrequencyHeight = saturate(d.y / max(uSeaCfg2.z, 0.05) * 0.5 + 0.5);
    float2 w = p + d.xz;
    if (_WakeGridParams.z > 0.0)
    {
        float2 wuv;
        float wf = FLSG_WakeUv(w, wuv);
        float wh = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv, 0.0).r;
        d.y += wh * _WakeHeightScale * wf * (1.0 - smoothstep(3.0, 8.0, spacing));
    }
    d.y += FL_Bow(w).x * (1.0 - smoothstep(0.25, 0.8, spacing)) * (FL_PhysicalWake() ? 0.0 : 1.0);
    Displacement = float3(d.x, d.y, -d.z);
#endif
}

// Fragment. UV0 / UV1: HDRP's packed water data; uv0.xy is the undisplaced object-space xz, (uv0.w, uv1.w) the horizontal
// displacement (the water target packs them: PackWaterVertexData). NormalWS: waves with the normal-only detail, plus wake and bow slopes.
// LowFrequencyNormalWS: the ridden waves alone (HDRP uses it for refraction and scattering).
void FoilLabSeaNormal_float(float4 UV0, float4 UV1, out float3 NormalWS, out float3 LowFrequencyNormalWS,
    out float Foam, out float Smoothness, out float DeepFoam)
{
    Foam = 0.0; Smoothness = 0.95; DeepFoam = 0.0;
    NormalWS = float3(0, 1, 0); LowFrequencyNormalWS = float3(0, 1, 0);
#ifndef SHADERGRAPH_PREVIEW
    float2 p = float2(UV0.x, -UV0.y);
    float2 w = p + float2(UV0.w, -UV1.w);           // the displaced point, web frame
    float2 dpx = ddx(p), dpy = ddy(p);
    float footprint = max(length(dpx), length(dpy));
    float3 nWeb = float3(0, 1, 0), lWeb = float3(0, 1, 0);
    float jac = 1.0, seaFactor = 0.0;
    float2 pfoam = 0;
    if (FL_FftOn())
    {
        float f0, f1, depth, slopeVar;
        FL_FftFactors(p, f0, f1, depth);
        FL_FftShadeEx(p - uGridOffset, dpx, dpy, f0, f1, 1.0, nWeb, lWeb, jac, slopeVar);
        pfoam = FL_FftFoam(p - uGridOffset, dpx, dpy);
        seaFactor = f0;
    }
    else if (FL_SeaOn())
    {
        float fw, fs, depth;
        FL_SeaFactors(p, fw, fs, depth);
        FLSG_SeaNormal(p - uSeaCfg2.xy, fw, fs, footprint, nWeb, lWeb, jac);
        seaFactor = fw;
    }
    float2 g = 0;
    float3 churn = float3(0.0, 0.0, -1.0);
    if (_WakeGridParams.z > 0.0)
    {
        float2 wuv;
        float wf = FLSG_WakeUv(w, wuv);
        float texM = max(_WakeGridParams.w, 1e-3), tx = texM / _WakeGridParams.z;
        float hE = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(tx, 0.0), 0.0).r;
        float hW = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv - float2(tx, 0.0), 0.0).r;
        float hN = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(0.0, tx), 0.0).r;
        float hS = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv - float2(0.0, tx), 0.0).r;
        float k = _WakeHeightScale * wf * (1.0 - smoothstep(6.0 * texM, 24.0 * texM, footprint)) / (2.0 * texM);
        g += float2(hE - hW, hN - hS) * k;
        float3 wake = max(SAMPLE_TEXTURE2D_LOD(_WakeFoamTex, sampler_WakeFoamTex, wuv, 0.0).rgb, 0.0);
        churn = float3(wake.rg * wf, wake.b);
    }
    g += FL_Bow(w).yz * (1.0 - smoothstep(0.06, 0.35, footprint)) * (FL_PhysicalWake() ? 0.0 : 1.0);
    float2 cameraXZ = float2(_WorldSpaceCameraPos.x, -_WorldSpaceCameraPos.z);
    float dist = length(w - cameraXZ);
    float seaK = saturate(seaFactor * 4.0);
    float gust = FLSG_Gust(w, uTime) * seaK;
    float rippleK = FL_FftOn() || FL_SeaOn() ? 1.0 : 0.0;
    float2 rip = FLSG_Ripples(w, dist, footprint, gust, uTime) * rippleK;
    lWeb = FLSG_Tilt(lWeb, g);
    // spilling breakers: which face of the wave this is, from the ridden waves' normal (its tilt points downslope)
    float2 wdir = FLSG_WindDir();
    float front = smoothstep(-0.02, 0.15, dot(lWeb.xz, wdir));
    float fresh;
    float crestH = 0.0;
    if (FL_FftOn())
    {
        float f0, f1, depthC;
        FL_FftFactors(p, f0, f1, depthC);
        crestH = FL_FftDisp(p - uGridOffset, f0, f1, footprint).y;
    }
    else if (FL_SeaOn())
    {
        float fw, fs, depthC;
        FL_SeaFactors(p, fw, fs, depthC);
        crestH = FL_SeaDispF(p - uSeaCfg2.xy, fw, fs, footprint).y;
    }
    crestH /= max(_FLHs > 0.0 ? 0.5 * _FLHs : 0.5, 0.05);   // 0.5 Hs: a typical crest
    float caps = FLSG_Whitecaps(w, 1.0 - jac, pfoam, footprint, uTime, front, crestH, lWeb.xz, fresh) * seaK;
    // foam relief: the foam pattern is treated as a height (a pile ~6 cm thick at full coverage) and tilts the normal by its slope, so
    // the sun lights one side of each clump and bubble wall and shades the other. The slope comes from the pattern's screen derivatives
    // turned into world ones (no extra samples), faded out once the bubbles are smaller than the pixel.
    float2 foamSlope = 0;
    {
        float hx = ddx(caps), hy = ddy(caps);
        float det = dpx.x * dpy.y - dpx.y * dpy.x;
        if (abs(det) > 1e-10)
            foamSlope = float2(dpy.y * hx - dpx.y * hy, -dpy.x * hx + dpx.x * hy) / det;
        float relief = 0.06 * (1.0 - smoothstep(0.03, 0.15, footprint));
        foamSlope = clamp(foamSlope * relief, -1.5, 1.5);
    }
    // a breaking crest is turbulent: rough, churned slopes under fresh foam (a coarse noise gradient, faded with the pixel size)
    // whitewater against the hull and trailing aft with the flow (FoilLabHullFoam.hlsl); neutral when the texture is missing
    FLHullFoam hullFoam = FL_HullFoam(w, footprint);
    {
        float hx = ddx(hullFoam.height), hy = ddy(hullFoam.height);
        float det = dpx.x * dpy.y - dpx.y * dpy.x;
        if (abs(det) > 1e-10)
            foamSlope += clamp(float2(dpy.y * hx - dpx.y * hy, -dpy.x * hx + dpx.x * hy) / det * 0.05 * (1.0 - smoothstep(0.03, 0.15, footprint)), -1.5, 1.5);
    }
    float2 tq = w * 3.0 + float2(uTime * 1.3, 0.0);
    float2 turb = (FLSG_NoiseD(tq).yz + 0.5 * FLSG_NoiseD(tq * 2.2 + 5.0).yz) * 0.22 * fresh * (1.0 - smoothstep(0.1, 0.4, footprint * 3.0));
    nWeb = FLSG_Tilt(nWeb, g + rip * (1.0 - saturate(caps)) + turb + foamSlope);
    caps = max(caps, hullFoam.cover);   // the hull foam also flattens the ripples under it
    NormalWS = float3(nWeb.x, nWeb.y, -nWeb.z);
    LowFrequencyNormalWS = float3(lWeb.x, lWeb.y, -lWeb.z);

    FLWakeLayers layers = FL_WakeEval(w, churn.x, churn.y, 0.0, uTime, dist, footprint, churn.z, true);
    float wakeOpacity = lerp(0.70, 0.94, saturate(0.65 * layers.youth + 0.35 * layers.foamTexture));
    float far = 1.0 - smoothstep(300.0, 1200.0, dist);
    // HDRP keeps foam in its GBuffer as saturate(foam * 2) and reads it back * 0.5 (Water.hlsl CompressGBuffer2): everything above 0.5
    // is the same full foam. The whitecaps' 0..1 coverage is mapped onto that 0..0.5 range, so their bubbles and gaps survive.
    float capCover = caps * far;
    // hull foam: brightness from the bubble walls and a touch of fine sparkle, packed into HDRP's 0..0.5 foam range
    float hullCover = hullFoam.cover * far;
    float hullFoamV = 0.5 * hullCover * saturate(0.72 + 0.28 * hullFoam.albedo + 0.12 * hullFoam.sparkle);
    Foam = max(max(layers.foam * wakeOpacity * far, 0.5 * capCover), hullFoamV);
    bool smoothSet = _FLSmoothMax > 0.0;
    float waterSmooth = smoothSet ? lerp(_FLSmoothMax, _FLSmoothMin, gust) : _WaterSmoothness;
    Smoothness = lerp(waterSmooth, smoothSet ? _FLFoamSmooth : _WaterFoamSmoothness, saturate(max(max(capCover, hullCover), Foam * 2.0)));
    // a small, faint bubble plume right under fresh foam only (not a halo)
    DeepFoam = max(layers.air * exp(-3.0 * layers.airDepth), fresh * 0.18 * seaK) * (1.0 - smoothstep(160.0, 520.0, dist));
#endif
}

#endif
