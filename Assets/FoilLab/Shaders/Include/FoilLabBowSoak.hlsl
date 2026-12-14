// FoilLabBowSoak.hlsl — Layer 4 of the bow wave on the hull itself: the band of topsides the bow sheet runs up gets soaked.
// BowWaveView sets one entry per wet hull (up to 3) each frame from BowWaveCore: where the stem is, which way it points, how
// far aft and how high the soak reaches, and how wet it is now (rises in ~0.15 s while the sheet runs up, dries over ~4 s; a
// slam soaks fully). BoatLit reads it: darker base colour, smoothness ~0.95, a small metallic boost and a glossy water film
// along the splash line, ragged at its top edge, with splatter spots above it and drip streaks running down. Sails and glass
// are left dry. With no entries (_FlBowSoakParams.w = 0) this costs one branch.
#ifndef FOILLAB_BOWSOAK_INCLUDED
#define FOILLAB_BOWSOAK_INCLUDED
#include "FoilLabBowWave.hlsl"

float4 _FlBowSoakA[3];      // xyz: the stem at the waterline (Unity world), w: soak 0 … 1
float4 _FlBowSoakB[3];      // xy: forward (Unity world x, z, unit), z: half beam (m), w: soak reach aft of the stem (m)
float4 _FlBowSoakC[3];      // x: soak height above the water (m), y: seed, zw: unused
float4 _FlBowSoakParams;    // x: base colour darkening (multiplier), y: smoothness, z: metallic boost, w: hulls set (0 … 3)

// 0 … 1: how soaked this hull point is. upFacing: 0 … 1 for decks (left dry: the sheet runs up the sides, not over the deck).
float FL_BowSoak(float3 posWS, float3 nWS, float upFacing)
{
    int count = (int)_FlBowSoakParams.w;
    if (count <= 0) return 0.0;
    float best = 0.0;
    float waterY = FLB_WaterHeight(posWS.xz);
    float hgt = posWS.y - waterY;
    [unroll] for (int k = 0; k < 3; k++)
    {
        if (k >= count) break;
        float4 A = _FlBowSoakA[k], B = _FlBowSoakB[k], C = _FlBowSoakC[k];
        if (A.w <= 0.002) continue;
        float2 d = posWS.xz - A.xz;
        float2 f = B.xy, r = float2(f.y, -f.x);
        float aft = -dot(d, f), lat = abs(dot(d, r));
        float reach = max(B.w, 0.1);
        if (aft < -0.4 || aft > reach * 1.2 || lat > B.z + 0.6) continue;
        float a01 = saturate(aft / reach);
        // the band: from just under the water up to the soak height, tallest a little aft of the stem, ragged at the top
        float top = C.x * (0.55 + 0.45 * sin(PI * saturate(a01 * 1.4 + 0.15))) * (1.0 - smoothstep(0.75, 1.0, a01));
        float2 sp = float2(aft * 6.0, hgt * 9.0) + C.y * 13.0;
        float rag = (FLB_Noise2(sp * float2(1.0, 0.6)) - 0.5) * 0.45 * top + (FLB_Noise2(sp * 3.1) - 0.5) * 0.15 * top;
        float band = smoothstep(-0.08, 0.0, hgt) * (1.0 - smoothstep(top * 0.85, top * 1.05, hgt + rag));
        // drips: thin streaks running down from the band's top
        float drip = smoothstep(0.62, 0.9, FLB_Noise2(float2(aft * 38.0 + C.y * 7.0, hgt * 2.2 - _Time.y * 0.15)));
        drip *= step(hgt, top * 1.25) * smoothstep(-0.02, 0.1, hgt);
        // splatter: spots thrown above the band
        float2 v = FLB_Voronoi(float2(aft, hgt) * 16.0 + C.y * 5.0);
        float spot = (1.0 - smoothstep(0.08, 0.2, v.x)) * step(0.55, FLB_Hash12(floor(float2(aft, hgt) * 16.0) + C.y * 3.0));
        spot *= smoothstep(top * 1.8, top * 1.0, hgt) * step(top * 0.8, hgt);
        float lead = smoothstep(-0.4, 0.0, aft);
        float m = saturate(max(band, max(drip * 0.8, spot * 0.9))) * lead;
        best = max(best, m * A.w);
    }
    // the sheet runs up the sides: decks and upward-facing tops stay dry
    return best * (1.0 - upFacing) * (1.0 - smoothstep(0.55, 0.85, nWS.y));
}
#endif
