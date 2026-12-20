// FoilLabWake.hlsl — the boat's trailing wake as two layers of the water surface itself (WaterRealistic includes it).
//
// Inputs: the world-space wake mask (WakeMaskView / WakeMask.shader: R foam coverage, G youth, B bubbles, A youth in
// seconds) and the GPU wake field's foam and bubbles near the boat (WakeFieldView, already sampled by the caller).
//
//   Layer A  subsurface bubbles: patchy scattering and a depth proxy that increases as bubbles age.
//   Layer B  broken contours of warped, water-advected noise. Density and age
//            determine the thickness and survival of the strands.
//
// Nothing here is a ribbon-local coordinate, so a turn can't bend the pattern and no quad or segment edge exists to show.
// Because it is evaluated in the water's own fragment, the foam rides the live FFT / Gerstner surface exactly.
#ifndef FOILLAB_WAKE_INCLUDED
#define FOILLAB_WAKE_INCLUDED

#include "FoilLabWakeLayers.hlsl"

uniform float4 uWakeMaskXf;      // xy = web-frame xz of mask uv (0, 0), z = 1 / window (m), w = on
uniform float2 uWakeMaskDrift;   // the water's drift (m/s), as the trails use it
uniform float4 uWakeLook;        // x cell scale, y edge softness (cell units), z erosion, w outward spread (m per s of age)
TEXTURE2D(uWakeMask); SAMPLER(sampler_uWakeMask);

struct FLWakeLayers
{
    float foam;      // layer B coverage, 0..1, crisp
    float air;       // layer A coverage, 0..1, soft
    float airDepth;  // effective bubble depth for water extinction, in metres
    float foamTexture; // resolved bubble structure for diffuse lighting
    float youth;     // 1 at the transom, 0 at the tail (brightness of fresh foam)
    float density;   // eroded coverage before the lace pattern is cut from it (particle-mode Voronoi filler driver)
};

// integer hash: stable at any world coordinate (no sin / frac precision loss far from the origin)
uint2 FLW_Pcg2(uint2 v)
{
    v = v * 1664525u + 1013904223u;
    v.x += v.y * 1664525u; v.y += v.x * 1664525u;
    v ^= v >> 16u;
    v.x += v.y * 1664525u; v.y += v.x * 1664525u;
    v ^= v >> 16u;
    return v;
}
float2 FLW_Hash22(float2 c) { return float2(FLW_Pcg2(asuint(int2(c)))) * (1.0 / 4294967296.0); }
float FLW_Hash12(float2 c) { return FLW_Hash22(c).x; }

float FLW_VNoise(float2 x)
{
    float2 i = floor(x), f = frac(x);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = FLW_Hash12(i), b = FLW_Hash12(i + float2(1, 0)), c = FLW_Hash12(i + float2(0, 1)), d = FLW_Hash12(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// the wake's medium and bubble noise (x = medN, y = bubN) at p
float2 FLW_MedBub(float2 p, float scale)
{
    float medN = FLW_VNoise(p / (2.0 * scale)) * 0.6 + FLW_VNoise(p / (0.9 * scale) + 31.7) * 0.4;
    float bubN = FLW_VNoise(p / (0.22 * scale) + 5.1) * 0.55 + FLW_VNoise(p / (0.1 * scale) - 3.3) * 0.45;
    return float2(medN, bubN);
}
// p squeezed by k along the fixed direction at angle th: a rigid linear map, so the pattern is continuous everywhere
float2 FLW_Squeeze(float2 p, float th, float k)
{
    float2 a = float2(cos(th), sin(th));
    return p + a * (dot(p, a) * (1.0 / k - 1.0));
}

float4 FLW_Mask(float2 pw)
{
    float2 uv = (pw - uWakeMaskXf.xy) * uWakeMaskXf.z;
    // a circle inside the square window, so the far trail never ends on a straight line
    float fade = 1.0 - smoothstep(0.40, 0.49, length(uv - 0.5));
    return SAMPLE_TEXTURE2D_LOD(uWakeMask, sampler_uWakeMask, saturate(uv), 0.0) * fade;
}

// cellular noise, p in cell units: x = F1, y = F2 - F1 (0 on the cell borders), z = the nearest feature's id (0..1)
float3 FLW_Cell(float2 p)
{
    float2 i = floor(p), f = p - i;
    float d1 = 8.0, d2 = 8.0, id = 0.0;
    [unroll] for (int y = -1; y <= 1; y++)
    [unroll] for (int x = -1; x <= 1; x++)
    {
        float2 c = float2(x, y);
        float2 h = FLW_Hash22(i + c);
        float2 r = c + h - f;
        float d = dot(r, r);
        if (d < d1) { d2 = d1; d1 = d; id = frac(h.x * 7.31 + h.y * 13.7); }
        else if (d < d2) d2 = d;
    }
    d1 = sqrt(d1);
    return float3(d1, sqrt(d2) - d1, id);
}

// Physical wake (FL_PhysicalWake() only; Docs/WAKE_FOAM_LAYERS_PLAN.md). fieldC / fieldBubbles: the field's foam and bubbles as
// cover (0..1); qL: the water particle's rest label minus drift (the pattern rides the sea's orbits); footLace: the geometric-mean
// pixel footprint in metres. Layer A is the smooth field itself; layer B is the field's foam thresholding two cellular patterns,
// so as the foam decays astern it erodes from webs to veins to specks, never to a uniform smear.
FLWakeLayers FLW_PhysLayers(float2 qL, float fieldC, float fieldBubbles, float youth, float ageN, float footLace, float footSpeck)
{
    FLWakeLayers o = (FLWakeLayers)0;
    o.youth = youth;
    o.air = saturate(FLWL_SUB_BUB_K * fieldBubbles + FLWL_SUB_FOAM_K * fieldC);
    o.airDepth = lerp(FLWL_SUB_DEPTH_NEW, FLWL_SUB_DEPTH_OLD, ageN);
    o.foamTexture = 0.5;
    o.density = saturate(fieldC);   // particle-mode Voronoi filler driver (FL_VoronoiLace)
    // clumping: metre-scale patches of thick churn and open water, so the lace never reads as an even net
    float2 cq = qL / FLWL_CLUMP_M;
    float clump = 0.65 * FLW_VNoise(cq) + 0.35 * FLW_VNoise(cq * 2.3 + 5.1);
    float dens = fieldC * lerp(FLWL_CLUMP_LO, FLWL_CLUMP_HI, smoothstep(0.25, 0.75, clump));
    [branch] if (dens < 0.01) return o;

    // speckle (also the web's pores): resolved while a pixel is under ~half a cell, its mean once wider than ~1.5 cells
    float keep = FLWL_SPECK_KEEP * smoothstep(0.01, FLWL_SPECK_DENS_HI, dens);
    float sRes = smoothstep(0.5, 1.5, footSpeck / FLWL_SPECK_M);
    float speck = keep * 3.14159265 * FLWL_SPECK_R * FLWL_SPECK_R;   // mean coverage
    float pores = 1.0;
    [branch] if (sRes < 1.0)
    {
        float3 s = FLW_Cell(qL / FLWL_SPECK_M + 41.3);
        float aaS = footSpeck / FLWL_SPECK_M + 0.03;
        float dot1 = (1.0 - smoothstep(FLWL_SPECK_R * lerp(0.7, 1.15, frac(s.z * 7.13)) - aaS, FLWL_SPECK_R * lerp(0.7, 1.15, frac(s.z * 7.13)) + aaS, s.x)) * step(s.z, keep);
        speck = lerp(dot1, speck, sRes);
        pores = lerp(lerp(1.0 - FLWL_WEB_PORE, 1.0, smoothstep(0.12, 0.32, s.x)), 1.0, sRes);
    }

    // web: veins along the warped cell borders, wider with density
    float wW = FLWL_WEB_W_MAX * pow(saturate((dens - FLWL_WEB_DENS_LO) / (1.0 - FLWL_WEB_DENS_LO)), 0.7) * lerp(0.35, 1.0, saturate(ageN * 1.5));
    float web = 0.0;
    [branch] if (wW > 0.0)
    {
        float wRes = smoothstep(0.5, 1.4, footLace / FLWL_WEB_M);
        float webMean = saturate(1.1 * wW);
        web = webMean;
        [branch] if (wRes < 1.0)
        {
            float2 wq = qL / FLWL_WEB_WARP_M;
            float2 warp = (float2(FLW_VNoise(wq), FLW_VNoise(wq + 7.7)) - 0.5) * (2.0 * FLWL_WEB_WARP);
            float3 w = FLW_Cell(qL / FLWL_WEB_M + warp);
            float aaW = footLace / FLWL_WEB_M + 0.02;
            web = lerp((1.0 - smoothstep(wW - aaW, wW + aaW, w.y)) * pores, webMean, wRes);
            o.foamTexture = saturate(0.35 + 0.65 * saturate(w.y / max(wW, 1e-3)) * pores);
        }
    }
    o.foam = saturate(max(web, FLWL_SPECK_GAIN * speck)) * smoothstep(0.0, 0.08, dens);
    // only fresh, dense foam is opaque white; aged lace is a thin film the turquoise bubble water shows through
    o.foam *= lerp(FLWL_LACE_OPACITY_OLD, 1.0, saturate(youth * FLWL_LACE_FRESH_K) * smoothstep(0.4, 1.0, dens));
    return o;
}

// pw: web-frame xz of the displaced surface point; field: the wake field's foam (B) and bubbles (A) here;
// kelvinAir: the analytic aeration wedge behind the hull (0 when unused); t: seconds; dist: metres to the camera;
// footprint: metres per pixel here (taken by the caller outside any branch: no derivatives are taken in here).
// fieldYouthIn: the field's own freshness (1 just made … 0 old; the wave-equation wake's B channel), or < 0 to derive it from
// the foam amount. With it the foam already sits only on the crests, so the stern hold-down below is skipped.
// orbit: the surface's horizontal displacement here (displaced minus rest xz), footLace: the geometric-mean footprint (m); both
// are read only by the physical wake (FL_WakeEvalDir passes 0 and footprint)
FLWakeLayers FL_WakeEvalDirO(float2 pw, float fieldFoam, float fieldAir, float kelvinAir, float t, float dist, float footprint,
    float fieldYouthIn, bool useMask, float2 track, float2 orbit, float footLace, float footSpeck)
{
    FLWakeLayers o = (FLWakeLayers)0;
    float4 m = useMask && uWakeMaskXf.w > 0.5 ? FLW_Mask(pw) : 0;
    m.r *= FL_PhysicalWake() ? 0.0 : FL_WakeLayerKeep(3);   // physical wake: the field alone; the mask's foam and bubbles are dropped
    m.b *= FL_PhysicalWake() ? 0.0 : FL_WakeLayerKeep(4);
    // Soft-knee mapping retains the difference between light and energetic sources without early clipping.
    float fieldC = 1.0 - exp(-max(fieldFoam, 0.0) * (FL_PhysicalWake() ? FLWL_PHYS_FOAM_GAIN : 0.55));
    float c = max(m.r, fieldC);
    float fieldBubbles = 1.0 - exp(-max((FL_PhysicalWake() ? FLWL_PHYS_AIR_GAIN : 0.23) * fieldAir + 0.13 * kelvinAir, 0.0));
    float airC = max(0.60 * m.b, fieldBubbles);
    [branch] if (c + airC < 0.003 || dist > 1200.0) return o;

    // look (WakeMaskView sets it; these defaults hold if it never ran)
    float4 look = uWakeLook.x > 0.0 ? uWakeLook : float4(1.0, 0.035, 1.0, 0.05);
    float scale = max(look.x, 0.05);
    // the water carries its foam: the pattern lives in the water's frame, not the boat's or a ribbon's
    float2 q = pw - uWakeMaskDrift * t;

    // youth: the mask's where the trail dominates, the field's own freshness near the boat
    float fieldYouth = fieldYouthIn >= 0.0 ? saturate(fieldYouthIn) : saturate(0.6 + 0.4 * fieldFoam);
    float mp = max(m.r, m.b);   // the mask is here (foam or bubbles): its age rules
    float wM = saturate(mp / max(mp + max(fieldC, fieldBubbles), 1e-4));
    float youth = lerp(fieldYouth, m.g, wM);
    float ageN = 1.0 - youth;
    // physical wake: its own two layers (no track squeeze, no grey far average, no sheet); the code below is the old wake's
    [branch] if (FL_PhysicalWake()) return FLW_PhysLayers(q - orbit, fieldC, fieldBubbles, youth, ageN, footLace, footSpeck);

    // gentle outward spreading: away from the trail's centre line, by the trail's age in seconds (continuous: central
    // differences of the bilinear mask, so the offset has no texel steps)
    float2 spread = 0;
    if (uWakeMaskXf.w > 0.5 && m.r > 0.002)
    {
        float h = 1.5 / (uWakeMaskXf.z * 1024.0);   // ~1.5 texels of the desktop mask
        float gx = FLW_Mask(pw + float2(h, 0)).r - FLW_Mask(pw - float2(h, 0)).r;
        float gz = FLW_Mask(pw + float2(0, h)).r - FLW_Mask(pw - float2(0, h)).r;
        float2 g = float2(gx, gz);
        float ageS = (1.0 - m.a) * 40.0;
        spread = -g / max(length(g), 0.02) * min(look.w * ageS, 1.5);
    }

    // noise-eroded cross-track edge: the boundary of the coverage becomes ragged at two scales; zero stays zero
    float nm = FLW_VNoise(q * 0.45 + 17.3), nh = FLW_VNoise(q * 1.7 - 5.1);
    float cE = c * smoothstep(0.0, 1.0, saturate((c - 0.08 + (nm - 0.5) * 0.32 + (nh - 0.5) * 0.16) / 0.3));
    // both layers dissolve before the trail ends, along a ragged line (the mask fades from 0.70 too; this frays it)
    float nt = FLW_VNoise(q * 0.31 - 13.7) * 0.7 + nh * 0.3;
    float tailK = 1.0 - smoothstep(0.58 + 0.16 * nt, 0.78 + 0.16 * nt, ageN);
    // just behind the transom (first fifth of the trail) the foam is narrow, light and broken: no white cone
    float stern = fieldYouthIn >= 0.0 ? 1.0 : lerp(0.45, 1.0, smoothstep(0.0, 0.2, ageN));

    // ---- Layer B: lace -------------------------------------------------------------------------------------------
    float2 wq = q * 0.33;
    float2 warp = (float2(FLW_VNoise(wq), FLW_VNoise(wq + 7.7)) - 0.5) * 1.3
                + (float2(FLW_VNoise(q * 1.1 + 3.3), FLW_VNoise(q * 1.1 - 9.1)) - 0.5) * 0.35;
    float2 lp = q + warp + spread;
    // once the churn opens up, the foam gathers in meandering clumps with bare turquoise between them
    float pq = 0.09 / scale;
    float pn = FLW_VNoise(q * pq + warp * 0.4) * 0.7 + FLW_VNoise(q * (pq * 2.7) + 5.5) * 0.3;
    float patch = smoothstep(0.30, 0.72, pn);
    float cP = cE * lerp(1.0, smoothstep(0.16, 0.70, pn), smoothstep(0.03, 0.43, ageN) * (FL_PhysicalWake() ? FLWL_PHYS_CLUMP : 1.0));

    // erosion: density falls with age; the filaments thin with it until only a sparse web is left, then nothing
    float ero = pow(smoothstep(0.02, 0.8, ageN), 0.7) * look.z * (FL_PhysicalWake() ? FLWL_PHYS_ERO : 1.0);
    float density = saturate(cP * saturate(1.0 - ero) * stern * tailK);
    // organic foam, no cellular noise: a domain-warped broken mask (lp is already warped) under a bubbly micro layer.
    // Coverage is ~60% sparser than the old lace; the density (the wave sim's crest / hull-entry foam, aged) sets the threshold.
    float dens = density * 0.85;
    // along a hull's track the churned water is drawn out into filaments. The stretch is done in 8 fixed directions
    // (a squeeze is the same either way along a line, so 8 cover 180 degrees) and the two nearest are blended by value,
    // as is the isotropic noise off the tracks: no coordinate here depends on position, so nothing tears.
    float2 mb = FLW_MedBub(lp, scale);
    float aw = smoothstep(0.1, 0.5, length(track));
    [branch] if (aw > 0.0)
    {
        float s = atan2(track.y, track.x) * (8.0 / 3.14159265);
        float i0 = floor(s);
        float f = smoothstep(0.25, 0.75, s - i0);
        float dth = 3.14159265 / 8.0;
        float2 m0 = FLW_MedBub(FLW_Squeeze(lp, i0 * dth, 5.0), scale);
        float2 m1 = FLW_MedBub(FLW_Squeeze(lp, (i0 + 1.0) * dth, 5.0), scale);
        mb = lerp(mb, lerp(m0, m1, f), aw);
    }
    float medN = mb.x;
    float bubN = mb.y;
    // Band-pass the warped field. High frequency noise punctures the strands,
    // while the shrinking band leaves disconnected tips as the foam ages.
    float ridge = abs(medN + 0.19 * (bubN - 0.5) - 0.51);
    float width = lerp(0.009, 0.098, saturate(dens * 1.7));
    float aa = clamp(footprint / scale, 0.008, 0.09) + 0.2 * look.y;
    float strand = 1.0 - smoothstep(width - aa, width + aa, ridge);
    float fragments = smoothstep(0.34, 0.62, bubN + 0.30 * (patch - 0.5));
    // Keep water visible through the dense core while the stretched strand survives outside it.
    float pores = smoothstep(0.28, 0.52, bubN);
    // centimetre bubble grain: frays the sheet's rim and breaks its face, so dense wake foam is not a smooth white blob
    float fineN = FLW_VNoise(lp / (0.04 * scale) + 11.3);
    fineN = lerp(fineN, 0.5, smoothstep(0.02 * scale, 0.07 * scale, footprint));
    float sheet = smoothstep(0.44, 0.82, dens) * smoothstep(0.38, 0.66, medN + (bubN - 0.5) * 0.46 + (fineN - 0.5) * 0.26)
                * lerp(0.22, 0.88, pores) * lerp(0.42, 1.0, smoothstep(0.25, 0.62, 0.6 * fineN + 0.4 * bubN));
    // thin foam must fade, not survive as a full-white contour line (those drew closed loops on open water)
    float foam = max(strand * fragments * smoothstep(0.04, 0.26, dens) * lerp(0.6, 1.0, saturate(dens * 2.2)), sheet);
    float avg = 0.34 * saturate(dens * 1.45);
    foam = lerp(foam, avg, smoothstep(0.035 * scale, 0.14 * scale, footprint));
    o.foam = saturate(foam);
    o.density = density;
    o.foamTexture = lerp(bubN, 0.5, smoothstep(0.025 * scale, 0.10 * scale, footprint));

    // ---- Layer A: aerated subsurface trail -----------------------------------------------------------------------
    // Broad pockets of air open between the finer surface strands. Resolve the same
    // advected structure at both tacks and average it once pixels span several pockets.
    float clouds = 0.18 * nm + 0.42 * nh + 0.40 * medN;
    float breakup = smoothstep(0.38, 0.68, clouds + 0.05 * youth);
    breakup = lerp(breakup, 0.36, smoothstep(0.16 * scale, 0.6 * scale, footprint));
    float dilution = lerp(0.8, 0.08, smoothstep(0.02, 0.45, ageN));   // the bubble plume clears sooner: long uniform pale ribbons read as paint
    o.air = FL_PhysicalWake() ? airC * breakup * FLWL_PHYS_AIR_KEEP : airC * breakup * dilution * tailK;
    o.airDepth = lerp(0.13, 0.62, ageN) * lerp(1.25, 0.75, clouds);
    o.youth = youth;
    return o;
}

FLWakeLayers FL_WakeEvalDir(float2 pw, float fieldFoam, float fieldAir, float kelvinAir, float t, float dist, float footprint,
    float fieldYouthIn, bool useMask, float2 track)
{
    return FL_WakeEvalDirO(pw, fieldFoam, fieldAir, kelvinAir, t, dist, footprint, fieldYouthIn, useMask, track, float2(0.0, 0.0), footprint, footprint);
}

FLWakeLayers FL_WakeEval(float2 pw, float fieldFoam, float fieldAir, float kelvinAir, float t, float dist, float footprint,
    float fieldYouthIn, bool useMask)
{
    return FL_WakeEvalDir(pw, fieldFoam, fieldAir, kelvinAir, t, dist, footprint, fieldYouthIn, useMask, float2(0.0, 0.0));
}

// ---- Hull froth ------------------------------------------------------------------------------------------------------
// The white water a hull drags along its waterline (LocalHullFluid's foam: the bow's compression, the skin layer's air, the
// fallen side spray). That field is 5 cm cells of smooth density; real froth is bubbles of a centimetre or two. Here the
// density is the threshold on bubble-scale noise that lives in the water's frame: where the foam is dense and new the
// bubbles close into a raft with pinholes; as it decays (the field's value is density and age at once) the raft opens along
// the hull's path into streaks, then single flecks, then clear water. Nothing is drawn where the field holds no foam.
uniform float _FLHullFrothDelta;   // LocalHullFluid.Froth - 1 (unset reads 0: the tuned froth)

// x: bubble rafts (7 cm) broken by bubbles (3 cm), y: a centimetre grain that winks as bubbles burst
float2 FLW_FrothNoise(float2 p, float t, float footprint)
{
    float rafts = FLW_VNoise(p * 14.0 + 3.1);
    float bubbles = lerp(FLW_VNoise(p * 34.0 - 7.7), 0.5, smoothstep(0.012, 0.045, footprint));
    float grain = lerp(FLW_VNoise(p * 64.0 + float2(0.9, -0.7) * t), 0.5, smoothstep(0.006, 0.022, footprint));
    return float2(0.58 * rafts + 0.42 * bubbles, grain);
}

// pw: web-frame xz; density: the local field's foam here, 0..1; along: any vector along the hull's path (web xz, either
// way); footprint: metres per pixel (from the caller: no derivatives are taken in here).
// Returns x: coverage 0..1, y: bubble structure for the foam's diffuse light.
float2 FL_HullFroth(float2 pw, float density, float2 along, float t, float footprint)
{
    float f = saturate(density * max(0.0, 1.0 + _FLHullFrothDelta));
    [branch] if (f < 0.03) return 0.0;
    float2 q = pw - uWakeMaskDrift * t;
    q += (float2(FLW_VNoise(q * 2.3 + 1.7), FLW_VNoise(q * 2.3 - 6.2)) - 0.5) * 0.12;
    // drawn out along the path: two of 8 fixed directions blended by value, as the wake's filaments, so a turn never
    // slides the pattern
    float s = atan2(along.y, along.x) * (8.0 / 3.14159265);
    float i0 = floor(s);
    float w = smoothstep(0.25, 0.75, s - i0);
    float dth = 3.14159265 / 8.0;
    float2 n = lerp(FLW_FrothNoise(FLW_Squeeze(q, i0 * dth, 3.5), t, footprint),
                    FLW_FrothNoise(FLW_Squeeze(q, (i0 + 1.0) * dth, 3.5), t, footprint), w);
    // each bubble patch holds until the density falls under its own level: most by 0.45, the last flecks to 0.12
    float level = 0.12 + 0.70 * saturate((n.x - 0.5) * 2.1 + 0.5);
    float aa = 0.05 + clamp(footprint * 1.5, 0.0, 0.12);
    float cover = smoothstep(level - aa, level + aa, f);
    // pinholes: even a closed raft shows water between its bubbles
    cover *= lerp(0.70, 1.0, smoothstep(0.32, 0.6, n.y));
    // far off a pixel spans many bubbles: their average instead of their sparkle
    cover = lerp(cover, 0.85 * smoothstep(0.15, 0.80, f), smoothstep(0.03, 0.12, footprint));
    return float2(saturate(cover), 0.5 * n.x + 0.5 * n.y);
}

// ---- particle-mode Voronoi lace filler -----------------------------------------------------------------------
// The foam particles are discrete discs; on their own they read as dots on bare water. This fills the water
// between them with the structure real foam actually has: a warped Voronoi web whose F2-F1 borders are the
// strands, whose cell interiors are pores (cyan aerated water, darkest at the pore centre), and whose vertices
// (F1 ~ F2 ~ F3) are the bright junctions where strands meet and foam rafts collect. Three scales: a coarse
// ~0.43 m web for the patch structure, a fine ~0.17 m web at particle spacing, and a micro ~0.08 m breakup
// that only modulates the strands up close. The domain is warped by two noise octaves and each scale is
// rotated off the others, so no honeycomb lattice survives. The pattern lives in the water's frame (advected
// by the same drift as the mask lace) and the warp phase creeps, so the web is left behind with the wake and
// slowly re-knits instead of travelling with the boat or freezing rigid.
// Erosion is by age and density together: strand width and per-edge survival fall as the wake ages and thins,
// so fresh dense water is a continuous web with small pores, old sparse water is a broken web, and the last
// thing left is the junction nodes. Caller gates this on particle mode; legacy mode never evaluates it.
struct FLVoronoiLace
{
    float foam;     // strand + junction coverage, 0..1 (below particle opacity: the discs stay the heroes)
    float poreAir;  // cyan aeration inside the pores, 0..1, for max() into the bubble layer
    float poreDark; // dark pore centres, 0..1, for dimming the composite under the foam
    float junction; // bright vertices, 0..1, for lifting the foam diffuse texture
};

// F1/F2/F3 distances (cell units) and the owning cells, for edge-pair and vertex survival hashes. Jitter is
// held inside the middle of each cell, which keeps the 3x3 search honest for F2/F3 as well as F1.
void FLW_Voronoi(float2 q, float2 seed, out float f1, out float f2, out float f3,
    out float2 id1, out float2 id2, out float2 id3)
{
    float2 cell = floor(q);
    f1 = f2 = f3 = 8.0;
    id1 = id2 = id3 = cell;
    [unroll] for (int j = -1; j <= 1; ++j)
    [unroll] for (int i = -1; i <= 1; ++i)
    {
        float2 c = cell + float2(i, j);
        float2 pt = c + 0.18 + 0.64 * FLW_Hash22(c + seed);
        float d = length(pt - q);
        if (d < f1)      { f3 = f2; id3 = id2; f2 = f1; id2 = id1; f1 = d; id1 = c; }
        else if (d < f2) { f3 = f2; id3 = id2; f2 = d; id2 = c; }
        else if (d < f3) { f3 = d; id3 = c; }
    }
}

// One web scale. width is the strand half-width in cell units; surviveK is the erosion level a strand's
// edge hash must beat (nodes get a kinder level: they outlive their strands). Outputs fade to their spatial
// mean as the pixel footprint approaches the cell size, so the web dissolves into its average coverage
// instead of shimmering.
void FLW_LaceScale(float2 pw, float freq, float2 rotCS, float2 seed, float width,
    float surviveK, float footprint, out float strand, out float junction, out float pore, out float centre)
{
    float2 q = float2(rotCS.x * pw.x - rotCS.y * pw.y, rotCS.y * pw.x + rotCS.x * pw.y) * freq;
    float f1, f2, f3;
    float2 id1, id2, id3;
    FLW_Voronoi(q, seed, f1, f2, f3, id1, id2, id3);
    float edge = 0.5 * (f2 - f1);   // ~distance to the cell border, cell units
    float aa = clamp(footprint * freq * 0.65, 0.004, 0.16);
    // survival is hashed on the unordered edge (and vertex) identity, so a strand breaks segment by segment
    // at its junctions as it erodes, never split lengthways down its own centreline
    float edgeHash = FLW_Hash12((id1 + id2) * 0.5 + abs(id1 - id2) * 7.31 + seed);
    float nodeHash = FLW_Hash12((id1 + id2 + id3) * 0.3333 + seed * 1.7);
    float survive = smoothstep(edgeHash - 0.18, edgeHash + 0.18, surviveK);
    float nodeSurvive = smoothstep(nodeHash - 0.18, nodeHash + 0.18, saturate(surviveK * 1.6 + 0.08));
    // vertices: all three distances nearly equal, and far from every seed
    float vertex = (1.0 - smoothstep(0.02, 0.16, f3 - f1)) * smoothstep(0.22, 0.42, f1);
    // strands widen into the junction, so nodes read as collected rafts, not crossings of threads
    float w = width + vertex * 0.09;
    strand = (1.0 - smoothstep(w - aa, w + aa, edge)) * survive;
    junction = vertex * (1.0 - smoothstep(w - aa, w + aa + 0.05, edge)) * nodeSurvive;
    strand = max(strand, junction);
    pore = smoothstep(width + aa, width + 0.24, edge);
    centre = (1.0 - smoothstep(0.0, 0.30, f1)) * pore;
    float resolved = 1.0 - smoothstep(0.35, 0.90, footprint * freq);
    float mean = saturate(3.5 * width) * saturate(surviveK + 0.25);
    strand = lerp(mean, strand, resolved);
    junction *= resolved;
    pore *= resolved;
    centre *= resolved;
}

// pw: web-frame xz; density: eroded wake coverage (FLWakeLayers.density, or the bow breaker); youth: 1 fresh
// .. 0 old; t: seconds; footprint: metres per pixel; dist: metres to camera. No derivatives taken in here.
FLVoronoiLace FL_VoronoiLace(float2 pw, float density, float youth, float t, float footprint, float dist)
{
    FLVoronoiLace o = (FLVoronoiLace)0;
    float gate = smoothstep(0.005, 0.05, density);
    if (gate <= 0.0) return o;
    float ageK = lerp(0.45, 1.0, pow(saturate(youth), 0.7));        // old webs erode even where density lingers
    float surviveK = saturate(0.05 + 1.05 * density) * ageK;
    float widthK = saturate(density * 1.2) * lerp(0.5, 1.0, saturate(youth));
    // water frame, warped at two octaves; the warp phase creeps so the web re-knits over ~a minute
    float2 q0 = pw - uWakeMaskDrift * t;
    float2 warp = (float2(FLW_VNoise(q0 * 0.55 + float2(0.013 * t, 0.0)),
                          FLW_VNoise(q0 * 0.55 + 7.7 - float2(0.0, 0.011 * t))) - 0.5) * 0.34
                + (float2(FLW_VNoise(q0 * 1.9 + 3.3), FLW_VNoise(q0 * 1.9 - 9.1)) - 0.5) * 0.10;
    float2 wp = q0 + warp;

    float cStrand, cJunction, cPore, cCentre;
    FLW_LaceScale(wp, 1.05, float2(0.974, -0.228), float2(37.0, -91.0),
        lerp(0.008, 0.036, widthK), surviveK, footprint, cStrand, cJunction, cPore, cCentre);
    float fStrand, fJunction, fPore, fCentre;
    FLW_LaceScale(wp, 2.7, float2(0.892, 0.452), float2(-53.0, 17.0),
        lerp(0.010, 0.068, widthK), surviveK * 0.92, footprint, fStrand, fJunction, fPore, fCentre);

    // aged, thinning trail: a large ~2.2 m web takes over from the coarse one, so the patches grow and drift apart with
    // dark water between them. A crossfade between fixed scales (not a rescale) so the pattern never crawls; fresh
    // water near the hulls and transom keeps the small cells and the blanket below.
    float grow = saturate(smoothstep(0.25, 0.85, 1.0 - youth) + 0.5 * (1.0 - smoothstep(0.05, 0.45, density)) * smoothstep(0.1, 0.4, 1.0 - youth));
    [branch] if (grow > 0.01)
    {
        float bStrand, bJunction, bPore, bCentre;
        FLW_LaceScale(wp, 0.45, float2(0.809, 0.588), float2(-17.0, 63.0),
            lerp(0.010, 0.040, widthK), surviveK, footprint, bStrand, bJunction, bPore, bCentre);
        cStrand = lerp(cStrand, bStrand, grow); cJunction = lerp(cJunction, bJunction, grow);
        cPore = lerp(cPore, bPore, grow); cCentre = lerp(cCentre, bCentre, grow);
        fStrand *= lerp(1.0, 0.6 + 0.4 * (1.0 - bPore), grow);   // the fine web clears out of the big pores
    }
    // fresh, dense water (right along the hulls and in the first metres of the wake) is a dense foam blanket, not a web: the big coarse cells
    // fade out and the pores close up, leaving only fine bubbly breakup; the lace appears further out as density and youth fall
    float solid = smoothstep(0.45, 0.90, density) * smoothstep(0.30, 0.75, youth);
    cStrand *= 1.0 - solid; cPore *= 1.0 - solid; cCentre *= 1.0 - solid;
    fPore *= 1.0 - 0.8 * solid; fCentre *= 1.0 - solid;
    float foam = 1.0 - (1.0 - 0.42 * cStrand) * (1.0 - 0.82 * fStrand * (0.35 + 0.65 * (1.0 - cPore))); foam *= 1.0 - 0.55 * cPore * cCentre * (0.4 + 0.6 * (1.0 - saturate(youth)));
    // micro breakup: a third web that only roughens the strands up close, never webs the pores shut
    [branch] if (footprint < 0.02)
    {
        float mStrand, mJunction, mPore, mCentre;
        FLW_LaceScale(wp, 12.7, float2(0.498, 0.867), float2(11.0, 71.0),
            lerp(0.02, 0.13, widthK), saturate(surviveK + 0.25), footprint,
            mStrand, mJunction, mPore, mCentre);
        foam *= lerp(0.72, 1.18, mStrand);
    }
    float junction = max(cJunction, 0.8 * fJunction);
    foam = max(foam, 0.92 * junction);
    foam = max(foam, solid * (0.62 + 0.30 * saturate(fStrand + 0.5 * cJunction)));   // the blanket, with a little fine texture in it
    // past particle range (~90 m) the web takes over briefly, then hands back to the far mask lace
    float farK = 1.0 - smoothstep(140.0, 260.0, dist);
    o.foam = saturate(foam) * gate * farK;
    o.junction = junction * gate * farK;
    // cyan aeration fills the pore interiors but not their cores; it is a young-water effect (bubbles rise
    // and dissolve), while the dark centre is what an old pore is left with
    float pore = cPore * (0.35 + 0.65 * fPore);
    o.poreAir = saturate(0.80 * pore * (1.0 - 0.75 * cCentre)) * gate
              * lerp(0.30, 1.0, saturate(youth)) * (1.0 - smoothstep(120.0, 240.0, dist));
    o.poreDark = saturate(cCentre * (0.65 + 0.35 * fCentre)) * gate
               * lerp(1.0, 0.55, saturate(youth)) * (1.0 - smoothstep(100.0, 200.0, dist));
    return o;
}

#endif
