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
    float sheet = smoothstep(0.44, 0.82, dens) * smoothstep(0.35, 0.69, medN + (bubN - 0.5) * 0.3)
                * lerp(0.22, 0.88, pores);
    float foam = max(strand * fragments * smoothstep(0.012, 0.15, dens), sheet);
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
    float dilution = lerp(1.0, 0.12, smoothstep(0.02, 0.65, ageN));
    o.air = airC * breakup * dilution * tailK;
    o.airDepth = lerp(0.13, 0.62, ageN) * lerp(1.25, 0.75, clouds);
    o.youth = youth;
    return o;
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
