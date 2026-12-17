// FoilLabTerrainMacro.hlsl: Lake Garda's pre-Alpine ground look (TerrainGround.shader, _FlPrealpine) from the baked macro textures
// (Docs/GARDA_ART_DIRECTION.md "Macro texture contract"): per-pixel normal, curvature and sky-view AO that a 21-62 m grid cannot carry.
//
// SPACE MAPPING (derived from TerrainGround.shader's vertex stage and TerrainQueries):
//   vTerLocal = FL_ToWeb(unity world).xz = web-frame world metres = geo metres * S (S = 0.7, TerrainQueries.S); +x along the frame
//   bearing, +z a quarter turn clockwise. Unity world z = -web z, so a web-frame normal (nx, ny, nz) is Unity (nx, ny, -nz): FL_ToWeb
//   is its own inverse and flips the normal's z, which is how the macro normal is turned back into Unity world below.
//   The macro PNGs share their level's DEM extent: half extent mid 8000 geo m, wide 22000 geo m (render-only ring), far 40000 geo m
//   = 5600 / 15400 / 28000 world m, pixel (i, j)
//   centre at (-half + (i+.5)*px, -half + (j+.5)*px) with i along +x, j along +z. The loader (TerrainMacro.cs) stores row j at v = j/N,
//   so uv = (vTerLocal + half) / (2 half) with half in world metres. Heights: vTerH = world m above the lake = geo m * S.
//
// Needs terNoise (Generated/TerrainGroundFS*.hlsl) and FL_ToWeb to be declared before this include.
#ifndef FL_TERRAIN_MACRO_INCLUDED
#define FL_TERRAIN_MACRO_INCLUDED

TEXTURE2D(_FlMacroMid); SAMPLER(sampler_FlMacroMid);
TEXTURE2D(_FlMacroFar); SAMPLER(sampler_FlMacroFar);
TEXTURE2D(_FlRockMid); SAMPLER(sampler_FlRockMid);   // rock material maps (bake_venue_rock.py): R rock, G scree, B tone, A streaks
TEXTURE2D(_FlRockFar); SAMPLER(sampler_FlRockFar);
TEXTURE2D(_FlMacroWide); SAMPLER(sampler_FlMacroWide);   // the render-only wide ring (+-22000 geo m, 21.5 m/px) between mid and far
TEXTURE2D(_FlRockWide); SAMPLER(sampler_FlRockWide);
float _FlMacroOn, _FlPrealpine, _FlMacroWideOn;   // _FlMacroWideOn 0: no wide textures bound, mid blends straight into far

static const float FL_MACRO_MID_HALF = 5600.0;    // 8000 geo m * 0.7
static const float FL_MACRO_WIDE_HALF = 15400.0;  // 22000 geo m * 0.7
static const float FL_MACRO_FAR_HALF = 28000.0;   // 40000 geo m * 0.7

// Macro fetch at a web-frame world position: returns the coverage weight (0 outside all levels). Blends mid -> wide -> far. nWeb = web-frame unit normal,
// curv: -1 gully .. +1 spur, ao: 0..1 (1 open). All levels are sampled unconditionally (uniform control flow for the derivatives).
float FL_MacroFetch(float2 local, out float3 nWeb, out float curv, out float ao, out float4 rock)
{
    float2 uvM = (local + FL_MACRO_MID_HALF) / (2.0 * FL_MACRO_MID_HALF);
    float2 uvW = (local + FL_MACRO_WIDE_HALF) / (2.0 * FL_MACRO_WIDE_HALF);
    float2 uvF = (local + FL_MACRO_FAR_HALF) / (2.0 * FL_MACRO_FAR_HALF);
    float4 m = SAMPLE_TEXTURE2D(_FlMacroMid, sampler_FlMacroMid, uvM);
    float4 w = SAMPLE_TEXTURE2D(_FlMacroWide, sampler_FlMacroWide, uvW);
    float4 f = SAMPLE_TEXTURE2D(_FlMacroFar, sampler_FlMacroFar, uvF);
    float2 em = abs(uvM - 0.5) * 2.0, ew = abs(uvW - 0.5) * 2.0, ef = abs(uvF - 0.5) * 2.0;   // 0 centre .. 1 edge
    float wM = 1.0 - smoothstep(0.80, 0.97, max(em.x, em.y));              // mid inside its extent, blended out near the edge
    float wW = _FlMacroWideOn * (1.0 - smoothstep(0.80, 0.97, max(ew.x, ew.y)));   // wide between mid and far, blended out near its own edge
    float wF = 1.0 - smoothstep(0.88, 0.99, max(ef.x, ef.y));              // far covers the rest, fades off at its own edge
    float4 s = lerp(lerp(f, w, wW), m, wM);
    rock = lerp(lerp(SAMPLE_TEXTURE2D(_FlRockFar, sampler_FlRockFar, uvF), SAMPLE_TEXTURE2D(_FlRockWide, sampler_FlRockWide, uvW), wW),
                SAMPLE_TEXTURE2D(_FlRockMid, sampler_FlRockMid, uvM), wM);
    float2 nxz = s.rg * 2.0 - 1.0;
    float nl = dot(nxz, nxz); if (nl > 0.9801) nxz *= 0.99 * rsqrt(nl);
    nWeb = float3(nxz.x, sqrt(max(1.0 - dot(nxz, nxz), 0.0001)), nxz.y);
    curv = clamp((s.b - 0.5) * 2.0, -1.0, 1.0);
    ao = s.a;
    return max(max(wM, wW), wF);
}

// How strongly the macro normal replaces the vertex normal: the vertex grid is coarse and its facets show with distance.
float FL_MacroNormalWeight(float cover, float viewDepth, float h)
{
    float land = smoothstep(-0.2, 1.5, h);                                  // flat on the bed under water (macro water pixels are flat anyway)
    return cover * land * lerp(0.7, 1.0, smoothstep(400.0, 5000.0, viewDepth));
}

// Rock mask from the baked texture (R): sharpened to a crisp edge, with the edge broken up by world-anchored noise only while a pixel is
// under ~6 m (so nothing shimmers at distance).
float FL_RockMask(float4 rk, float2 local, float fp)
{
    float det = 1.0 - smoothstep(1.0, 6.0, fp);
    float n = terNoise(local * (1.0 / 5.5) + 11.3) * 0.6 + terNoise(local * (1.0 / 1.9) - 4.1) * 0.4;
    float r = rk.r + (n - 0.5) * 0.42 * det;
    return smoothstep(0.36, 0.64, r);
}

// Bedding steps (horizontal, 5 m and 17 m in height) and vertical jointing (9 m across the fall line) on rock only. nW web-frame unit normal.
// Anchored to world height and position, each term faded out by its own pixel footprint.
void FL_RockNormal(inout float3 nW, float4 rk, float2 local, float h, float cover)
{
    float2 fp2 = fwidth(local); float fp = max(fp2.x, fp2.y) + 0.001;
    float hw = fwidth(h) + 0.001;
    float m = FL_RockMask(rk, local, fp) * smoothstep(0.15, 0.30, 1.0 - nW.y) * cover;
    float2 sd = normalize(nW.xz + 1e-5), tg = float2(-sd.y, sd.x);
    float n1 = terNoise(local * (1.0 / 37.0) + 2.7);
    float hb = h + 2.0 * sin(h * 0.21 + n1) + 1.2 * sin(h * 0.57 + 2.0);   // warped height: bed spacing varies ~3-35 m instead of a ruled 5 m (monotonic: |d/dh| of the warp < 1.1)
    float p1 = hb * 1.25 + (n1 - 0.5) * 6.0, p2 = hb * 0.37 + n1 * 4.0;
    float ba = 0.35 + 1.3 * terNoise(float2(h * 0.11, dot(local, sd) * 0.017) + 8.0);   // irregular: some beds step hard, some not at all
    float bed = ((sin(p1) + 0.45 * sin(2.0 * p1 + 1.3)) * 0.05 * (1.0 - smoothstep(0.15, 0.6, hw * 1.25))
              + sin(p2) * 0.04 * (1.0 - smoothstep(0.15, 0.6, hw * 0.37))) * ba;
    // jointing: columns that vary across the face but not with height (isotropic in the ground plane, so no swirl where the face turns)
    float joint = (terNoise(local * (1.0 / 8.0) + 5.0) * 0.6 + terNoise(local * (1.0 / 3.0) - 5.0) * 0.4 - 0.5) * 0.26 * ba * (1.0 - smoothstep(0.15, 0.6, fp / 3.0));
    float2 nxz = nW.xz + (sd * bed + tg * joint) * m;
    float nl = dot(nxz, nxz); if (nl > 0.9801) nxz *= 0.99 * rsqrt(nl);
    nW = float3(nxz.x, sqrt(max(1.0 - dot(nxz, nxz), 0.0001)), nxz.y);
}

// Pre-Alpine colour: biome zoning by altitude and slope, curvature and AO, and the baked rock material (rk: R rock, G scree, B tone, A streaks).
// albedo / rough are in and out; the vertex colour (the bake's biome) is the vegetated base. High-frequency terms fade out by pixel footprint.
void FL_PrealpineLook(inout float3 albedo, inout float rough, float3 nW, float curv, float ao, float cover,
                      float2 local, float h, float viewDepth, float4 rk)
{
    float2 fp2 = fwidth(local);                                             // derivatives first: this must run in uniform control flow
    float fp = max(fp2.x, fp2.y) + 0.001;                                   // world m per pixel on the ground
    float hw = fwidth(h) + 0.001;                                           // height change per pixel
    float on = cover * _FlPrealpine * smoothstep(0.3, 2.5, h);

    float elev = h / 0.7 + 65.0;                                            // m a.s.l. (lake 65 m)
    float steepAng = 1.0 - nW.y;                                            // 0.234 = 40 degrees
    float concave = saturate(-curv), convex = saturate(curv);

    float n1 = terNoise(local * (1.0 / 420.0) + 3.1), n2 = terNoise(local * (1.0 / 1500.0) - 7.7);
    float patch = (n1 - 0.5) * 0.6 + (n2 - 0.5) * 0.8;

    float rockZone = smoothstep(1850.0, 2150.0, elev + patch * 120.0);
    float meadowZone = smoothstep(1450.0, 1750.0, elev + patch * 140.0) * (1.0 - rockZone);

    float rock = FL_RockMask(rk, local, fp);
    float scree = smoothstep(0.05, 0.55, rk.g * (0.6 + 0.8 * lerp(terNoise(local * (1.0 / 55.0) + 7.0), 0.5, smoothstep(0.5, 2.0, fp / 55.0)))) * (1.0 - rock);

    // rock tone: weathered grey .. normal .. warm fresh scar (B); each stratigraphic tier (~45 m) a touch lighter or darker; fine bedding
    float3 cWeath = float3(0.120, 0.113, 0.100), cNorm = float3(0.190, 0.180, 0.155), cScar = float3(0.340, 0.270, 0.185);
    float3 cStreak = float3(0.050, 0.048, 0.043), cScree = float3(0.172, 0.172, 0.162);
    float3 rockCol = rk.b < 0.5 ? lerp(cWeath, cNorm, rk.b * 2.0) : lerp(cNorm, cScar, smoothstep(0.55, 0.85, rk.b));
    float tier = elev / 46.0 + (n1 - 0.5) * 1.5;
    float th = frac(sin(floor(tier) * 12.9898) * 43758.5453);
    rockCol *= 1.0 + (th - 0.5) * 0.22 * (1.0 - smoothstep(0.3, 1.0, hw / 32.2));
    float hbc = h + 2.0 * sin(h * 0.21 + n1) + 1.2 * sin(h * 0.57 + 2.0);   // same irregular bed spacing as FL_RockNormal
    float bed1 = sin(hbc * 0.9 + (n1 - 0.5) * 5.0) * (1.0 - smoothstep(0.4, 1.2, hw * 0.9));
    float bed2 = sin(hbc * 0.26 + (n2 - 0.5) * 4.0) * (1.0 - smoothstep(0.4, 1.2, hw * 0.26));
    rockCol *= 1.0 + 0.05 * bed1 + 0.07 * bed2;
    rockCol = lerp(rockCol, rockCol * float3(0.9, 0.9, 0.88), rockZone * 0.5);

    // dark water streaks: thin vertical lines (3 m wide, ~40 m long, anchored to the fall line) whose density follows the baked potential A;
    // when a pixel spans several lines they average to a soft darkening of A (no shimmer)
    // streak coordinate: across the fall line (phase measured inside a 256 m cell so the turning fall line cannot scramble it) and down it (height)
    float2 slopeDir = normalize(nW.xz + 1e-5), tang = float2(-slopeDir.y, slopeDir.x);
    float2 lc = local - 256.0 * floor(local * (1.0 / 256.0) + 0.5);
    float sc = dot(lc, tang);
    float sN = terNoise(float2(sc * (1.0 / 3.0), h * (1.0 / 40.0)) + 9.0) * 0.6 + terNoise(float2(sc * (1.0 / 1.1), h * (1.0 / 14.0)) - 2.0) * 0.4;
    float seg = 1.0;
    float thin = smoothstep(0.50, 0.72, sN * (0.45 + 1.0 * rk.a)) * seg;
    float streak = lerp(thin, rk.a * 0.35, smoothstep(0.6, 2.0, fp / 3.0));
    // grain: lithology patches and cracks at 23 / 7 / 2.3 m, each fading out when a pixel spans it
    float grain = (terNoise(local * (1.0 / 23.0) + 4.4) - 0.5) * 0.26 * (1.0 - smoothstep(0.3, 1.0, fp / 23.0))
                + (terNoise(local * (1.0 / 7.0) - 1.7) - 0.5) * 0.22 * (1.0 - smoothstep(0.3, 1.0, fp / 7.0))
                + (terNoise(local * (1.0 / 2.3) + 6.2) - 0.5) * 0.16 * (1.0 - smoothstep(0.3, 1.0, fp / 2.3));
    rockCol *= 1.0 + grain;
    rockCol = lerp(rockCol, cStreak, streak * 0.85);

    // scree: paler, cooler, rougher, grained (clasts 1-6 m); blotchy where it grades into forest
    float3 screeCol = cScree * (0.85 + 0.3 * terNoise(local * (1.0 / 9.0) + 1.1) + (terNoise(local * (1.0 / 2.2) + 3.3) - 0.5) * 0.28 * (1.0 - smoothstep(0.3, 1.0, fp / 2.2)));

    // vegetated ground: the bake's colour, darker and greener in gullies, a little lighter and drier on convex spurs
    float3 veg = albedo;
    veg *= lerp(1.0, 0.68, concave);
    veg = lerp(veg, veg * float3(0.80, 1.06, 0.78), concave * 0.6 * (1.0 - meadowZone));
    veg = lerp(veg, veg * float3(1.14, 1.08, 0.88), convex * 0.5);
    veg = lerp(veg, float3(0.26, 0.27, 0.095) * (0.9 + patch * 0.25), meadowZone * (1.0 - concave * 0.6));
    // steep ground the texture does not call rock is tree-covered ledge: the vertex colour's soft grey gives way to dark forest
    float3 ledgeForest = float3(0.020, 0.027, 0.014) * (0.8 + 0.5 * n1);
    veg = lerp(veg, ledgeForest, 0.75 * smoothstep(0.17, 0.27, steepAng) * (1.0 - meadowZone) * (1.0 - rockZone));

    float3 outC = lerp(veg, rockCol, rock);
    outC = lerp(outC, screeCol, scree * 0.92);
    outC *= lerp(0.62, 1.0, ao);                                            // sky-view AO reads as shadowed gully floors at distance
    albedo = lerp(albedo, outC, on);
    rough = lerp(rough, lerp(0.90, 0.95, scree), on * saturate(rock + scree));   // matte, no sheen
}

#endif
