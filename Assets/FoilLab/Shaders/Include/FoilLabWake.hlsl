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

float4 FLW_Mask(float2 pw)
{
    float2 uv = (pw - uWakeMaskXf.xy) * uWakeMaskXf.z;
    // a circle inside the square window, so the far trail never ends on a straight line
    float fade = 1.0 - smoothstep(0.40, 0.49, length(uv - 0.5));
    return SAMPLE_TEXTURE2D_LOD(uWakeMask, sampler_uWakeMask, saturate(uv), 0.0) * fade;
}

// pw: web-frame xz of the displaced surface point; field: the wake field's foam (B) and bubbles (A) here;
// kelvinAir: the analytic aeration wedge behind the hull (0 when unused); t: seconds; dist: metres to the camera;
// footprint: metres per pixel here (taken by the caller outside any branch: no derivatives are taken in here).
// fieldYouthIn: the field's own freshness (1 just made … 0 old; the wave-equation wake's B channel), or < 0 to derive it from
// the foam amount. With it the foam already sits only on the crests, so the stern hold-down below is skipped.
FLWakeLayers FL_WakeEval(float2 pw, float fieldFoam, float fieldAir, float kelvinAir, float t, float dist, float footprint,
    float fieldYouthIn, bool useMask)
{
    FLWakeLayers o = (FLWakeLayers)0;
    float4 m = useMask && uWakeMaskXf.w > 0.5 ? FLW_Mask(pw) : 0;
    // Soft-knee mapping retains the difference between light and energetic sources without early clipping.
    float fieldC = 1.0 - exp(-max(fieldFoam, 0.0) * 0.55);
    float c = max(m.r, fieldC);
    float fieldBubbles = 1.0 - exp(-max(0.23 * fieldAir + 0.13 * kelvinAir, 0.0));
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
    float cP = cE * lerp(1.0, smoothstep(0.16, 0.70, pn), smoothstep(0.03, 0.43, ageN));

    // erosion: density falls with age; the filaments thin with it until only a sparse web is left, then nothing
    float ero = pow(smoothstep(0.02, 0.8, ageN), 0.7) * look.z;
    float density = saturate(cP * saturate(1.0 - ero) * stern * tailK);
    // organic foam, no cellular noise: a domain-warped broken mask (lp is already warped) under a bubbly micro layer.
    // Coverage is ~60% sparser than the old lace; the density (the wave sim's crest / hull-entry foam, aged) sets the threshold.
    float dens = density * 0.85;
    float medN = FLW_VNoise(lp / (2.0 * scale)) * 0.6 + FLW_VNoise(lp / (0.9 * scale) + 31.7) * 0.4;
    float bubN = FLW_VNoise(lp / (0.22 * scale) + 5.1) * 0.55 + FLW_VNoise(lp / (0.1 * scale) - 3.3) * 0.45;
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
    o.foamTexture = lerp(bubN, 0.5, smoothstep(0.025 * scale, 0.10 * scale, footprint));

    // ---- Layer A: aerated subsurface trail -----------------------------------------------------------------------
    // Broad pockets of air open between the finer surface strands. Resolve the same
    // advected structure at both tacks and average it once pixels span several pockets.
    float clouds = 0.18 * nm + 0.42 * nh + 0.40 * medN;
    float breakup = smoothstep(0.38, 0.68, clouds + 0.05 * youth);
    breakup = lerp(breakup, 0.36, smoothstep(0.16 * scale, 0.6 * scale, footprint));
    float dilution = lerp(0.8, 0.08, smoothstep(0.02, 0.45, ageN));   // the bubble plume clears sooner: long uniform pale ribbons read as paint
    o.air = airC * breakup * dilution * tailK;
    o.airDepth = lerp(0.13, 0.62, ageN) * lerp(1.25, 0.75, clouds);
    o.youth = youth;
    return o;
}

#endif
