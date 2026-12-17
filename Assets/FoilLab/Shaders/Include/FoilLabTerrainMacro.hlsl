// FoilLabTerrainMacro.hlsl: Lake Garda's pre-Alpine ground look (TerrainGround.shader, _FlPrealpine) from the baked macro textures
// (Docs/GARDA_ART_DIRECTION.md "Macro texture contract"): per-pixel normal, curvature and sky-view AO that a 21-62 m grid cannot carry.
//
// SPACE MAPPING (derived from TerrainGround.shader's vertex stage and TerrainQueries):
//   vTerLocal = FL_ToWeb(unity world).xz = web-frame world metres = geo metres * S (S = 0.7, TerrainQueries.S); +x along the frame
//   bearing, +z a quarter turn clockwise. Unity world z = -web z, so a web-frame normal (nx, ny, nz) is Unity (nx, ny, -nz): FL_ToWeb
//   is its own inverse and flips the normal's z, which is how the macro normal is turned back into Unity world below.
//   The macro PNGs share their level's DEM extent: half extent mid 8000 geo m, far 40000 geo m = 5600 / 28000 world m, pixel (i, j)
//   centre at (-half + (i+.5)*px, -half + (j+.5)*px) with i along +x, j along +z. The loader (TerrainMacro.cs) stores row j at v = j/N,
//   so uv = (vTerLocal + half) / (2 half) with half in world metres. Heights: vTerH = world m above the lake = geo m * S.
//
// Needs terNoise (Generated/TerrainGroundFS*.hlsl) and FL_ToWeb to be declared before this include.
#ifndef FL_TERRAIN_MACRO_INCLUDED
#define FL_TERRAIN_MACRO_INCLUDED

TEXTURE2D(_FlMacroMid); SAMPLER(sampler_FlMacroMid);
TEXTURE2D(_FlMacroFar); SAMPLER(sampler_FlMacroFar);
float _FlMacroOn, _FlPrealpine;

static const float FL_MACRO_MID_HALF = 5600.0;    // 8000 geo m * 0.7
static const float FL_MACRO_FAR_HALF = 28000.0;   // 40000 geo m * 0.7

// Macro fetch at a web-frame world position: returns the coverage weight (0 outside both levels). nWeb = web-frame unit normal,
// curv: -1 gully .. +1 spur, ao: 0..1 (1 open). Both levels are sampled unconditionally (uniform control flow for the derivatives).
float FL_MacroFetch(float2 local, out float3 nWeb, out float curv, out float ao)
{
    float2 uvM = (local + FL_MACRO_MID_HALF) / (2.0 * FL_MACRO_MID_HALF);
    float2 uvF = (local + FL_MACRO_FAR_HALF) / (2.0 * FL_MACRO_FAR_HALF);
    float4 m = SAMPLE_TEXTURE2D(_FlMacroMid, sampler_FlMacroMid, uvM);
    float4 f = SAMPLE_TEXTURE2D(_FlMacroFar, sampler_FlMacroFar, uvF);
    float2 em = abs(uvM - 0.5) * 2.0, ef = abs(uvF - 0.5) * 2.0;           // 0 centre .. 1 edge
    float wM = 1.0 - smoothstep(0.80, 0.97, max(em.x, em.y));              // mid inside its extent, blended out near the edge
    float wF = 1.0 - smoothstep(0.88, 0.99, max(ef.x, ef.y));              // far covers the rest, fades off at its own edge
    float4 s = lerp(f, m, wM);
    float2 nxz = s.rg * 2.0 - 1.0;
    float nl = dot(nxz, nxz); if (nl > 0.9801) nxz *= 0.99 * rsqrt(nl);
    nWeb = float3(nxz.x, sqrt(max(1.0 - dot(nxz, nxz), 0.0001)), nxz.y);
    curv = clamp((s.b - 0.5) * 2.0, -1.0, 1.0);
    ao = s.a;
    return max(wM, wF);
}

// How strongly the macro normal replaces the vertex normal: the vertex grid is coarse and its facets show with distance.
float FL_MacroNormalWeight(float cover, float viewDepth, float h)
{
    float land = smoothstep(-0.2, 1.5, h);                                  // flat on the bed under water (macro water pixels are flat anyway)
    return cover * land * lerp(0.7, 1.0, smoothstep(400.0, 5000.0, viewDepth));
}

// Pre-Alpine colour: biome zoning by altitude and slope, curvature and AO. albedo / rough are in and out; the vertex colour (the bake's
// biome) is the base, this adds what the grid cannot. All high-frequency terms fade out by pixel footprint (no shimmer at 5-35 km).
void FL_PrealpineLook(inout float3 albedo, inout float rough, float3 nW, float curv, float ao, float cover,
                      float2 local, float h, float viewDepth)
{
    float2 fp2 = fwidth(local);                                             // derivatives first: this must run in uniform control flow
    float fp = max(fp2.x, fp2.y) + 0.001;                                   // world m per pixel on the ground
    float hw = fwidth(h) + 0.001;                                           // height change per pixel
    float on = cover * _FlPrealpine * smoothstep(0.3, 2.5, h);

    float elev = h / 0.7 + 65.0;                                            // m a.s.l. (lake 65 m)
    float steepAng = 1.0 - nW.y;                                            // 0.234 = 40 degrees; rock from ~42 (0.26) to ~53 (0.40), as bake_venue_ground.py alpine_land
    float concave = saturate(-curv), convex = saturate(curv);

    // low-frequency patchiness (~400 m and ~1.5 km) so slopes are not uniform; gone only when a patch is under a few pixels
    float n1 = terNoise(local * (1.0 / 420.0) + 3.1), n2 = terNoise(local * (1.0 / 1500.0) - 7.7);
    float patch = (n1 - 0.5) * 0.6 + (n2 - 0.5) * 0.8;

    // zoning: rock above the treeline, meadow below it, forest density from altitude and gullies
    float rockZone = smoothstep(1850.0, 2150.0, elev + patch * 120.0);
    float meadowZone = smoothstep(1450.0, 1750.0, elev + patch * 140.0) * (1.0 - rockZone);

    // steep faces at any height go limestone; forest fills the ravines, spurs and ledges show more rock
    float steep = smoothstep(0.26, 0.42, steepAng + (convex - concave * 1.2) * 0.04 + patch * 0.02);
    float rock = saturate(steep * (1.0 - 0.55 * concave) * (0.75 + 0.5 * convex) + rockZone * smoothstep(0.05, 0.18, steepAng));
    rock = saturate(rock + rockZone * 0.5);

    // bedding (horizontal bands in height, three scales) and dark water streaks running down the fall line
    float bed1 = sin(h * 0.9 + (n1 - 0.5) * 5.0) * (1.0 - smoothstep(0.4, 1.2, hw * 0.9));
    float bed2 = sin(h * 0.26 + (n2 - 0.5) * 4.0) * (1.0 - smoothstep(0.4, 1.2, hw * 0.26));
    float bed3 = sin(h * 0.075 + n1 * 3.0) * (1.0 - smoothstep(0.4, 1.2, hw * 0.075));
    float bedding = 0.06 * bed1 + 0.08 * bed2 + 0.07 * bed3;
    float2 slopeDir = normalize(nW.xz + 1e-5);
    float2 tang = float2(-slopeDir.y, slopeDir.x);
    float sc = dot(local, tang);
    float streakFade = 1.0 - smoothstep(0.12, 0.45, fp / 11.0);
    float streakN = terNoise(float2(sc * (1.0 / 11.0), h * (1.0 / 140.0)) + 9.0) * 0.65 + terNoise(float2(sc * (1.0 / 4.0), h * (1.0 / 60.0)) - 2.0) * 0.35;
    float streak = smoothstep(0.58, 0.82, streakN) * streakFade;

    float3 limestone = float3(0.30, 0.285, 0.25);                           // pale grey-cream, linear
    float3 rockHigh = float3(0.27, 0.26, 0.235);
    float3 meadow = float3(0.26, 0.27, 0.095);                              // pale yellow-green
    float3 baseLime = lerp(limestone, rockHigh, rockZone);
    baseLime *= 1.0 + bedding * smoothstep(0.1, 0.25, steepAng);
    baseLime = lerp(baseLime, baseLime * float3(0.42, 0.42, 0.40), streak * smoothstep(0.17, 0.3, steepAng) * (1.0 - rockZone * 0.5));

    // vegetated ground: the bake's colour, darker and greener in gullies, a little lighter and drier on convex spurs
    float3 veg = albedo;
    veg *= lerp(1.0, 0.68, concave);
    veg = lerp(veg, veg * float3(0.80, 1.06, 0.78), concave * 0.6 * (1.0 - meadowZone));
    veg = lerp(veg, veg * float3(1.14, 1.08, 0.88), convex * 0.5);
    veg = lerp(veg, meadow * (0.9 + patch * 0.25), meadowZone * (1.0 - concave * 0.6));

    float3 outC = lerp(veg, baseLime, saturate(rock));
    outC *= lerp(0.62, 1.0, ao);                                            // sky-view AO reads as shadowed gully floors at distance
    albedo = lerp(albedo, outC, on);
    rough = lerp(rough, 0.92, on * rock);                                   // matte rock
}

#endif
