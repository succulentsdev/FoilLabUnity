// FoilLabWake.hlsl — the boat's trailing wake as two layers of the water surface itself (WaterRealistic includes it).
//
// Inputs: the world-space wake mask (WakeMaskView / WakeMask.shader: R foam coverage, G youth, B bubbles, A youth in
// seconds) and the GPU wake field's foam and bubbles near the boat (WakeFieldView, already sampled by the caller).
//
//   Layer A  subsurface bubble trail: wider than the foam, soft noise-eroded edges, tints the water toward aerated
//            turquoise (uWakeAirDeep -> uWakeAirShallow). The caller lights it with the scene's sky and sun, so it dims
//            with them at dusk instead of glowing.
//   Layer B  surface foam lace: Worley cell walls (F2 - F1 edge distance) at two scales over a gentle domain warp,
//            sampled in WORLD space anchored to the water (it drifts with the water, never with a ribbon or a quad).
//            The mask puts it on the two diverging arms of a sailboat's hollow V. Erosion by age thins the walls: light,
//            broken foam at the transom (no prop wash), crisp webbing in clumps mid-wake, sparse filaments far aft, gone
//            along a ragged line before the trail ends. Dark water shows through every cell.
//
// Nothing here is a ribbon-local coordinate, so a turn can't bend the pattern and no quad or segment edge exists to show.
// Because it is evaluated in the water's own fragment, the foam rides the live FFT / Gerstner surface exactly.
#ifndef FOILLAB_WAKE_INCLUDED
#define FOILLAB_WAKE_INCLUDED

uniform float4 uWakeMaskXf;      // xy = web-frame xz of mask uv (0, 0), z = 1 / window (m), w = on
uniform float2 uWakeMaskDrift;   // the water's drift (m/s), as the trails use it
uniform float4 uWakeLook;        // x cell scale, y edge softness (cell units), z erosion, w outward spread (m per s of age)
uniform float4 uWakeAirDeep;     // rgb linear #0E5A68, w = layer A strength
uniform float4 uWakeAirShallow;  // rgb linear #2A8F9D
TEXTURE2D(uWakeMask); SAMPLER(sampler_uWakeMask);

struct FLWakeLayers
{
    float foam;      // layer B coverage, 0..1, crisp
    float air;       // layer A coverage, 0..1, soft
    float3 airAlb;   // layer A albedo (linear), to be lit by the caller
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

// cellular edge distance: 0 on a cell wall, ~0.5 at the cell centre (half of F2 - F1, in cell units). Thresholding it
// at a thickness gives filaments of even width that thin out evenly (no star-shaped leftovers at the junctions). The
// feature points breathe very slowly (period ~40 s, a tenth of a cell) so the lace evolves without swirling.
float FLW_Edge(float2 x, float t)
{
    float2 i = floor(x), f = frac(x);
    float d1 = 8.0, d2 = 8.0;
    [unroll] for (int y = -1; y <= 1; y++)
    [unroll] for (int xx = -1; xx <= 1; xx++)
    {
        float2 g = float2(xx, y);
        float2 h = FLW_Hash22(i + g);
        float2 o = 0.12 + 0.76 * h + 0.07 * sin(t * 0.16 + 6.2831 * h.yx);
        float2 r = g + o - f;
        float d = dot(r, r);
        if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) d2 = d;
    }
    return 0.5 * (sqrt(d2) - sqrt(d1));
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
    float fieldYouthIn)
{
    FLWakeLayers o = (FLWakeLayers)0;
    float4 m = uWakeMaskXf.w > 0.5 ? FLW_Mask(pw) : 0;
    // the GPU field's churn right behind the hull is held down: a sailboat slices the water, it has no prop wash
    float fieldC = saturate(fieldFoam * 0.7 + 0.3 * kelvinAir);
    float c = max(m.r, fieldC);
    float airC = max(m.b, saturate(0.45 * fieldAir + 0.2 * fieldFoam + 0.38 * kelvinAir));
    [branch] if (c + airC < 0.003 || dist > 1200.0) return o;

    // look (WakeMaskView sets it; these defaults hold if it never ran)
    float4 look = uWakeLook.x > 0.0 ? uWakeLook : float4(1.0, 0.035, 1.0, 0.05);
    float scale = max(look.x, 0.05);
    // the water carries its foam: the pattern lives in the water's frame, not the boat's or a ribbon's
    float2 q = pw - uWakeMaskDrift * t;

    // youth: the mask's where the trail dominates, the field's own freshness near the boat
    float fieldYouth = fieldYouthIn >= 0.0 ? saturate(fieldYouthIn) : saturate(0.6 + 0.4 * fieldFoam);
    float mp = max(m.r, m.b);   // the mask is here (foam or bubbles): its age rules
    float wM = saturate(mp / max(mp + fieldC, 1e-4));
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
    float cellA = 1.25 * scale, cellB = 0.46 * scale;
    float eA = FLW_Edge(lp / cellA, t);
    float eB = FLW_Edge(lp / cellB + 31.7, t * 1.3);

    // once the churn opens up, the foam gathers in meandering clumps with bare turquoise between them
    float pq = 0.09 / scale;
    float pn = FLW_VNoise(q * pq + warp * 0.4) * 0.7 + FLW_VNoise(q * (pq * 2.7) + 5.5) * 0.3;
    float patch = smoothstep(0.30, 0.72, pn);
    float cP = cE * lerp(1.0, 0.35 + 0.9 * patch, smoothstep(0.04, 0.35, ageN));

    // erosion: density falls with age; the filaments thin with it until only a sparse web is left, then nothing
    float ero = pow(smoothstep(0.02, 0.8, ageN), 0.7) * look.z;
    float density = saturate(cP * saturate(1.0 - ero) * stern * tailK);
    // filament thickness (cell units; ~0.5 fills the cell solid). Noise along the web tapers it to zero in places,
    // so the net breaks into open lace instead of a closed mesh.
    float brk = FLW_VNoise(lp * 0.7 + 11.0) * 0.6 + FLW_VNoise(lp * 2.1 - 4.0) * 0.4;
    float thickA = 0.5 * pow(density, 1.3) * clamp(brk * 1.6 - 0.3, 0.0, 1.2) * lerp(0.7, 1.0, smoothstep(0.0, 0.2, ageN));
    // the fine bubbles exist only just behind the transom, and stay broken there
    float thickB = 0.3 * pow(density, 1.5) * clamp(brk * 1.6 - 0.4, 0.0, 1.0) * (1.0 - smoothstep(0.0, 0.3, ageN));

    // crisp, but never sharper than a pixel can show
    float fp = footprint;
    float softA = max(look.y, 1.2 * fp / cellA), softB = max(look.y, 1.2 * fp / cellB);
    float foam = max(1.0 - smoothstep(thickA - softA, thickA + softA, eA),
                     1.0 - smoothstep(thickB - softB, thickB + softB, eB));
    foam *= smoothstep(0.0, 0.04, thickA + thickB);   // a vanishing thickness leaves nothing, not a hairline
    // far away the cells drop under a pixel: fade to their area-average coverage instead of shimmering
    float avg = saturate(density * 1.6) * 0.8;
    foam = lerp(foam, avg, smoothstep(0.18 * cellB, 0.45 * cellA, fp));
    o.foam = saturate(foam);

    // ---- Layer A: aerated subsurface trail -----------------------------------------------------------------------
    float nl = FLW_VNoise(q * 0.22 + 2.9) * 0.65 + nm * 0.35;
    o.air = airC * smoothstep(0.04, 0.45, airC + (nl - 0.5) * 0.36) * tailK;
    bool airSet = uWakeAirDeep.w > 0.0;
    float3 deep = airSet ? uWakeAirDeep.rgb : float3(0.0044, 0.1022, 0.1384);       // #0E5A68
    float3 shallow = airSet ? uWakeAirShallow.rgb : float3(0.0232, 0.2747, 0.3372);  // #2A8F9D
    o.airAlb = lerp(deep, shallow, saturate(youth * 1.15 + 0.15 * cE));
    o.youth = youth;
    return o;
}

#endif
