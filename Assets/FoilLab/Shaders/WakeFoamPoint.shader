// WakeFoamPoint.shader - draw pass for WakeFoamParticles.compute: one opaque, surface-aligned disc per alive
// foam particle, instanced indirectly (Graphics.RenderMeshIndirect). Host binds _Particles (stride 48) and
// _AliveIndices (uint, compacted by CSUpdate) on the material; the mesh is a 4-vert quad, POSITION.xz =
// (+-0.5, +-0.5), 6 indices. Discs lie flat in world XZ at the particle position (compute sticks them to the
// surface + _SurfaceLift), radius = misc.x metres.
//
// Look: binary edge (discard, no blending, ZWrite On, alpha always 1) so foam occludes and is occluded like a
// solid crust and sorts cleanly against the transparent water behind it (Queue Transparent-5: after opaque,
// before water). No HDRP shadow receiving (cloud shadow only) and no casting: at 0.02..0.10 m radius neither
// reads, and a shadow pass would double the instanced draw.
//
// Interior: a two-scale warped Voronoi web in disc space (rotated/seeded per particle, so overlapping discs
// in a cluster interleave instead of aligning, and the pattern travels with the disc rather than swimming
// through it). Coarse F2-F1 borders are the bright spiderweb strands, cell interiors are pores that darken
// toward _PoreColor, vertices (F1 ~ F2 ~ F3) widen and brighten into filament junctions, and a finer rotated
// web subdivides the pores and leaves dispersed bubble rims in them. Age erodes the web: cells enlarge
// (scale falls ~1.8x over life), strands thin and break segment by segment (per-edge survival hash, junctions
// outliving their strands), and a growing share of pore cells opens outright (discard, revealing the water
// and its own lace filler beneath) before the late-life dissolve finishes the disc. Young foam is the
// opposite end of the same curves: small cells, thick strands, closed pale pores, solid rim. All of it stays
// binary - pores are dark albedo or discard, never alpha - and _VoronoiStrength 0 restores the plain disc.
//
// Perf / LOD (30k discs of 4..20 cm diameter are sub-pixel past ~30 m, and opaque discard defeats early-Z, so
// fragment overdraw - not vertex count - is the cost):
//   - Coverage-preserving stochastic thinning in the VERTEX shader. A disc whose projected diameter falls
//     under _MinDiameterPx, or that sits past _LodStartDistance, is drawn enlarged (capped at _MaxEnlarge x)
//     with keep probability (trueDiam/drawnDiam)^2, hashed on the stable pool index + seed. Expected covered
//     area is unchanged, survivors are big enough to rasterise without shimmer, and culled discs cost four
//     degenerate vertices and zero fragments. Past _MaxDistance everything is culled, with the keep
//     probability ramped to zero over the last 12% so the far edge fades instead of popping. This is a draw
//     cull only: the particle stays alive in the compute pool, so moving closer brings it back (unlike the
//     compute's _KillRadius, which kills permanently - leave that at 0).
//   - Detail fades with projected size (and grazing angle): edge wobble, dome-normal tilt, centre-rim albedo
//     gradient and per-particle colour variance all flatten as the disc approaches a few pixels, because at
//     that size they are sub-pixel noise that crawls. Late-life dither dissolve likewise becomes a whole-disc
//     keep probability when the disc is small, instead of per-pixel discard. The Voronoi web has its own,
//     stricter gate (fogAdd.w, smoothstep over 7..20 effective px): below it the 18-cell search is skipped
//     entirely, which is most discs most of the time, and inside the band strand/pore contrast and pore
//     openness scale down while their AA bands widen with the pixel footprint, so the web low-passes into
//     its mean instead of aliasing. An age-erosion mean darkening is applied at every LOD so a far aged disc
//     matches the average of its near, eroded self rather than popping brighter as the web fades.
//   - Edge anti-aliasing is stochastic discard over a ~1 px band (coverage from fwidth), gated off for tiny
//     discs where the vertex keep probability already accounts for their area. No alpha, no alpha-to-coverage:
//     the pass stays binary opaque whether or not HDRP MSAA is on.
//   - The dither hash is in DISC space (fixed grid over the quad, seeded per particle), never screen space:
//     the pattern travels with the disc instead of swimming across it as the camera moves. Nothing here uses
//     _Time, so a still camera gives a still image.
//   - Lighting is per-vertex: sun, ambient SH, cloud shadow and fog are all low-frequency across a <=20 cm
//     disc, and the dome-normal irradiance is near-linear in disc uv, so interpolating it matches the old
//     per-pixel result while the fragment shader drops to albedo * irradiance + fog. Fog (legacy MixFog then
//     HDRP height fog) is affine in colour, so it is evaluated at 0 and 1 in the vertex shader and applied as
//     col * a + b in the fragment shader; that keeps the sky-texture sample out of the fragment stage.
//   - Fragment early-outs: interior/exterior of the wobble annulus skip the atan2/sin edge, exterior pixels
//     discard before the Voronoi search, and pixels the edge/dissolve dither kills discard before it too.
//
// HDRP exposure: output is pre-exposed linear colour, exactly like HDRP's forward pass. GetMainLight(),
// SampleSH() and FL_HdrpFog() already multiply by FL_Exposure() in physical mode (see FoilLabHDRP.hlsl), so
// this shader must NOT apply exposure again - that would double-expose the foam against the water. Albedo is
// clamped to a reflectance of 1 so the bright centre cannot gain energy under a physical sun; drive brightness
// with _SunBoost/_AmbientBoost (leave both at 1 for a physically consistent look), not with colours over 1.
Shader "FoilLab/WakeFoamPoint"
{
    Properties
    {
        _FoamColor ("Foam white", Color) = (0.96, 0.98, 0.99, 1)
        _FoamCyan ("Foam cyan (ambient/aged)", Color) = (0.35, 0.72, 0.78, 1)
        _AmbientBoost ("Ambient boost", Float) = 1.0
        _SunBoost ("Sun boost", Float) = 1.0
        [Header(Distance LOD)]
        _MinDiameterPx ("Min disc diameter (px)", Range(0.5, 4)) = 1.25
        _MaxEnlarge ("Max LOD enlargement (x)", Range(1, 6)) = 1.9
        _LodStartDistance ("LOD thinning starts (m)", Range(5, 120)) = 28
        _MaxDistance ("Cull distance (m)", Range(10, 250)) = 90
        _EdgeAa ("Edge AA width (px)", Range(0, 2)) = 1.0
        [Header(Voronoi foam web)]
        _VoronoiStrength ("Voronoi web strength (0 = plain disc)", Range(0, 1)) = 1.0
        _VoronoiScale ("Voronoi scale (cells per disc radius, mid-age)", Range(1, 9)) = 1.8
        _VoronoiWarp ("Voronoi domain warp", Range(0, 1)) = 0.55
        _StrandWidth ("Strand half-width (cell units)", Range(0.01, 0.2)) = 0.04
        _PoreColor ("Pore colour (dark cell interior)", Color) = (0.06, 0.22, 0.26, 1)
        _PoreDarkness ("Pore darkness", Range(0, 1)) = 0.85
        _PoreOpen ("Pore openness (share of aged cells discarded)", Range(0, 1)) = 0.70
        _AgeErosion ("Age erosion (cell growth, thinning, breakup)", Range(0, 2)) = 1.25
        _BubbleAmount ("Dispersed bubbles in pores", Range(0, 1)) = 0.35
        _JunctionBoost ("Filament junction widening/brightening", Range(0, 2)) = 1.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-5" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FoilLabWakeFoamPoint"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend Off
            ZWrite On
            ZTest LEqual
            Cull Off
            Offset -1, -1   // sit on the water without z-fighting it; _SurfaceLift in compute does the rest

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FL_WakeFoamVert
            #pragma fragment FL_WakeFoamFrag

            #include "Include/FoilLabHDRP.hlsl"

            // Must match WakeFoamParticles.compute exactly (48-byte stride).
            struct WakeFoamParticle
            {
                float4 posAge;   // xyz world, w age s
                float4 velLife;  // xyz velocity, w life s
                float4 misc;     // x radius m, y seed, z strength, w source emitter
            };
            StructuredBuffer<WakeFoamParticle> _Particles;
            StructuredBuffer<uint> _AliveIndices;

            float4 _FoamColor;
            float4 _FoamCyan;
            float _AmbientBoost;
            float _SunBoost;
            float _MinDiameterPx;
            float _MaxEnlarge;
            float _LodStartDistance;
            float _MaxDistance;
            float _EdgeAa;
            float _VoronoiStrength;
            float _VoronoiScale;
            float _VoronoiWarp;
            float _StrandWidth;
            float4 _PoreColor;
            float _PoreDarkness;
            float _PoreOpen;
            float _AgeErosion;
            float _BubbleAmount;
            float _JunctionBoost;

            struct Attributes
            {
                float3 positionOS : POSITION;   // quad corner, xz in +-0.5
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_Position;
                float2 uv : TEXCOORD0;          // disc space, -1..1
                float2 grain : TEXCOORD4;        // grain cells per radius, projected visibility
                float4 data : TEXCOORD1;        // seed, strength, ageFrac, detail 0..1
                float4 irr : TEXCOORD2;         // rgb irradiance * fog transmittance, w fragment dissolve keep
                float4 fogAdd : TEXCOORD3;      // xyz fog in-scatter (affine fog: col = albedo * irr + fogAdd), w Voronoi LOD 0..1
            };

            // Stable per-particle hash in [0,1): pool index (identity for the particle's whole life, unlike the
            // compaction order) mixed with the seed (so a reused slot re-rolls). Same seed-bits trick the
            // compute uses for its death hazard.
            float FL_FoamHash01(uint poolId, float seed)
            {
                uint h = poolId * 0x9e3779b9u ^ (uint)(seed * 16777216.0) * 0x85ebca6bu;
                h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15;
                return (h >> 8) * (1.0 / 16777216.0);
            }

            Varyings FL_WakeFoamVert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                uint poolId = _AliveIndices[IN.instanceID];
                WakeFoamParticle p = _Particles[poolId];
                float life = max(p.velLife.w, 1e-4);
                float ageFrac = saturate(p.posAge.w / life);
                float2 corner = IN.positionOS.xz * 2.0;
                // grow in at birth, ease off at the very end; strength fattens the disc a little
                float rScale = smoothstep(0.0, 0.06, ageFrac) * (1.0 - 0.35 * smoothstep(0.8, 1.0, ageFrac));
                float radius = p.misc.x * rScale * (0.75 + 0.45 * p.misc.z);

                float3 centreWS = p.posAge.xyz;
                float2 dc = centreWS.xz - _WorldSpaceCameraPos.xz;
                centreWS.y -= dot(dc, dc) * 9.76e-8; // same curvature as FL_WaterSurface
                float4 centreCS = TransformWorldToHClip(centreWS);
                float3 toCam = _WorldSpaceCameraPos - centreWS;
                float camDist = length(toCam);
                float lodStart = min(_LodStartDistance, _MaxDistance - 1.0);
                float maxDist = max(_MaxDistance, lodStart + 1.0);

                // Behind the camera a flat quad projects flipped and screen-filling; past maxDist, or with no
                // radius yet, there is nothing to draw. Collapse all four verts: zero fragments.
                if (centreCS.w <= 0.05 || camDist >= maxDist || radius <= 1e-5)
                {
                    OUT.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return OUT;
                }

                // Projected disc diameter in pixels (mean edge 0.84 of the quad; same px-per-metre as
                // BowSplashPoint). _ScreenSize is the scaled resolution, so dynamic resolution is accounted.
                float pxPerMetre = 0.5 * _ScreenSize.y * abs(UNITY_MATRIX_P[1][1]) / centreCS.w;
                float diamPx = 2.0 * radius * 0.84 * pxPerMetre;

                // Distance thinning, only for discs that are already small on screen (a zoom lens must not
                // turn big discs into fewer bigger blobs): survivors enlarge by 1/sqrt(thin), capped.
                float thin = 1.0 - smoothstep(lodStart, maxDist, camDist);
                thin = lerp(1.0, thin, 1.0 - smoothstep(6.0, 14.0, diamPx));
                float maxEnlarge = max(_MaxEnlarge, 1.0);
                float drawnPx = max(diamPx, _MinDiameterPx);
                drawnPx = min(drawnPx / sqrt(max(thin, 1.0 / (maxEnlarge * maxEnlarge))),
                              max(diamPx * maxEnlarge, _MinDiameterPx));

                // Keep probability that preserves expected covered area, plus the far fade band so the cull
                // distance itself never pops. Birth grow-in folds in here too: a sub-minimum newborn disc
                // appears at minimum size with probability proportional to its true area, once, stably.
                float keep = saturate(diamPx / drawnPx);
                keep *= keep;
                keep *= 1.0 - smoothstep(maxDist * 0.88, maxDist, camDist);

                // Detail level from effective size: a grazing view foreshortens the disc to a sliver whose
                // vertical extent is what aliases, so scale by sqrt(sin of elevation).
                float effPx = drawnPx * sqrt(clamp(abs(toCam.y) / max(camDist, 1e-4), 0.05, 1.0));
                float detail = smoothstep(3.0, 10.0, effPx);

                // Late-life dissolve: per-pixel dither when big, whole-disc keep when small (a 2 px disc
                // dithering per pixel is just flicker). fragDissolve is what is left for the fragment stage.
                float dissolve = 1.0 - 0.9 * smoothstep(0.6, 1.0, ageFrac);
                float small = 1.0 - smoothstep(3.5, 9.0, effPx);
                keep *= lerp(1.0, dissolve, small);
                float fragDissolve = lerp(dissolve, 1.0, small);

                if (FL_FoamHash01((uint)(p.misc.y * 16777216.0), p.misc.y) >= keep)
                {
                    OUT.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return OUT;
                }

                float drawnRadius = radius * (drawnPx / max(diamPx, 1e-4));
                float3 posWS = centreWS + float3(corner.x, 0.0, corner.y) * drawnRadius;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = corner;
                // A carrier covers many ~10 mm grains. Filter them back to mean coverage
                // as the projected grain diameter drops below a pixel.
                OUT.grain = float2(drawnRadius / 0.010, smoothstep(0.9, 2.4, pxPerMetre * 0.010));
                OUT.data = float4(p.misc.y, p.misc.z, ageFrac, detail);

                // Per-vertex lighting (see header). Dome normal tilt fades with detail so tiny discs shade
                // flat instead of sparkling. Exposure is already inside GetMainLight/SampleSH - do not add it.
                float3 n = normalize(float3(corner.x * 0.38 * detail, 1.0, corner.y * 0.38 * detail));
                Light sun = GetMainLight();
                float ndl = saturate(dot(n, sun.direction));
                float3 sunTerm = sun.color * ndl * FL_CloudShadow(centreWS) * _SunBoost;
                float3 ambient = SampleSH(n) * lerp(float3(1, 1, 1), _FoamCyan.rgb * 1.6, 0.45) * _AmbientBoost;
                float3 irradiance = sunTerm + ambient;

                // Affine fog coefficients from the centre: fogged(col) = col * a + b. Legacy mode fogs in
                // MixFog and FL_HdrpFog passes through; physical mode is the reverse, so composing both is
                // still exactly one fog. a is a scalar transmittance; evaluate per channel anyway.
                float fogFactor = ComputeFogFactor(centreCS.z);
                float3 fogB = FL_HdrpFog(MixFog(float3(0, 0, 0), fogFactor), centreWS);
                float3 fogA = FL_HdrpFog(MixFog(float3(1, 1, 1), fogFactor), centreWS) - fogB;
                OUT.irr = float4(irradiance * fogA, fragDissolve);
                // Voronoi LOD: cells are ~1/9 of the disc diameter young, ~1/5 aged, so the web only resolves
                // once the disc is well past the plain-detail threshold. fogAdd.w carries it for free.
                OUT.fogAdd = float4(fogB, smoothstep(7.0, 20.0, effPx));
                return OUT;
            }

            float FL_FoamPixHash(float2 cell, float seed)
            {
                float3 q = float3(cell, seed * 4096.0);
                q = frac(q * 0.3183099 + float3(0.1, 0.17, 0.13));
                q *= 17.0;
                return frac(q.x * q.y * q.z * (q.x + q.y + q.z));
            }

            // Integer cell hash: xy jitter the Voronoi seed point, z is the cell's own random (pore opening,
            // bubble presence). Seeded per particle so no two discs in a cluster share a web.
            float3 FL_FoamCellHash(int2 cell, uint seedBits)
            {
                uint2 u = asuint(cell);
                uint h = u.x * 0x8da6b343u ^ u.y * 0xd8163841u ^ seedBits;
                h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; h ^= h >> 16;
                uint h2 = h * 0x9e3779b9u; h2 ^= h2 >> 13; h2 *= 0x85ebca6bu; h2 ^= h2 >> 11;
                uint h3 = h2 * 0x27d4eb2fu; h3 ^= h3 >> 15;
                return float3(h >> 8, h2 >> 8, h3 >> 8) * (1.0 / 16777216.0);
            }

            // F1/F2/F3 distances (cell units), the nearest cell's random, and the two nearest cell ids (for the
            // per-edge survival hash). Squared distances while searching, three sqrt at the end. Seed jitter is
            // held to the middle of each cell, which keeps the 3x3 search honest for F2/F3 as well as F1.
            void FL_FoamVoronoi(float2 q, uint seedBits, out float f1, out float f2, out float f3,
                                out float cellRand, out int2 id1, out int2 id2)
            {
                int2 cell = int2(floor(q));
                float d1 = 8.0, d2 = 8.0, d3 = 8.0;
                cellRand = 0.0;
                id1 = id2 = cell;
                [unroll] for (int j = -1; j <= 1; ++j)
                [unroll] for (int i = -1; i <= 1; ++i)
                {
                    int2 c = cell + int2(i, j);
                    float3 hash = FL_FoamCellHash(c, seedBits);
                    float2 diff = q - (float2(c) + 0.18 + 0.64 * hash.xy);
                    float d = dot(diff, diff);
                    if (d < d1)      { d3 = d2; d2 = d1; id2 = id1; d1 = d; id1 = c; cellRand = hash.z; }
                    else if (d < d2) { d3 = d2; d2 = d; id2 = c; }
                    else if (d < d3) { d3 = d; }
                }
                f1 = sqrt(d1); f2 = sqrt(d2); f3 = sqrt(d3);
            }

            // Survival random for the strand segment between two cells: hashed on the unordered pair, so a
            // filament breaks whole, junction to junction, never split lengthways down its centreline.
            float FL_FoamEdgeHash(int2 a, int2 b, uint seedBits)
            {
                int2 s = a + b;
                int2 d = abs(a - b);
                return FL_FoamCellHash(int2(s.x + d.x * 57, s.y + d.y * 131), seedBits ^ 0x51ed270bu).x;
            }

            float4 FL_WakeFoamFrag(Varyings IN) : SV_Target
            {
                float seed = IN.data.x, strength = IN.data.y, ageFrac = IN.data.z, detail = IN.data.w;
                float r = length(IN.uv);
                // Derivatives before any discard, so fwidth stays well-defined across the quad. pixUv (disc
                // units per pixel) sizes the Voronoi AA bands without taking derivatives of the web field.
                float aa = min(_EdgeAa * fwidth(r) * saturate(detail * 2.5), 0.12);
                float pixUv = max(fwidth(IN.uv.x), fwidth(IN.uv.y));

                // Blobby binary edge: radius wobbles with angle, per particle; wobble amplitude fades with
                // detail (sub-pixel wobble is shimmer, a plain circle is the correct far LOD). Only the
                // annulus pays for atan2/sin; interior and exterior resolve on r alone.
                float edge = 0.84;
                float wobble = 0.14 * detail;
                if (r > edge + wobble + 0.5 * aa) discard;
                if (r > edge - wobble - 0.5 * aa)
                {
                    float ang = atan2(IN.uv.y, IN.uv.x);
                    edge += detail * (0.10 * sin(ang * 3.0 + seed * 40.0)
                                    + 0.06 * sin(ang * 7.0 - seed * 91.0));
                }

                // Stochastic edge AA + late-life dissolve, one disc-space hash: coverage falls across the
                // ~1 px edge band, dissolve eats the same pixels first (disc shrinks as it breaks up). The
                // same dither value is reused for the Voronoi pore boundary below, so eroded pores and the
                // dissolve take the same pixels first instead of compounding. Interior pixels of a young,
                // far disc skip the hash entirely, which is most fragments.
                float coverage = saturate(0.5 + (edge - r) / max(aa, 1e-4));
                float keepEdge = min(coverage, IN.irr.w);
                // A disc only a few grains across IS a grain: draw it plain (round, dome-lit) instead of painting a
                // Voronoi lace inside it. Only large carrier discs (4+ grain cells per radius) get the pattern.
                float vorAmt = saturate(_VoronoiStrength) * IN.fogAdd.w * smoothstep(1.5, 4.0, IN.grain.x);
                float dither = 1.0;
                if (keepEdge < 0.999 || vorAmt > 0.002)
                {
                    float2 cell = floor((IN.uv * 0.5 + 0.5) * 64.0);
                    dither = FL_FoamPixHash(cell, seed);
                    if (dither > keepEdge) discard;
                }

                // Age erosion 0..1 drives the whole web (cell growth, strand thinning/breakup, pore opening)
                // and the LOD-independent mean darkening in the albedo below.
                float erode = saturate(smoothstep(0.12, 0.88, ageFrac) * _AgeErosion);
                float strandMask = 0.0, poreMask = 0.0, junctionMask = 0.0;
                float bubbleRim = 0.0, bubbleCore = 0.0;
                float grainLight = 1.0;
                [branch] if (vorAmt > 0.002)
                {
                    uint seedBits = (uint)(seed * 16777216.0);
                    // Cells enlarge as the foam ages (scale 1.22x young to 0.68x old) and pack tighter in
                    // strong, freshly churned foam. Rotation is per particle: cluster discs interleave.
                    float scale = lerp(max(_VoronoiScale, 0.1), IN.grain.x, 0.8)
                                * lerp(1.12, 0.78, erode) * (0.9 + 0.2 * strength);
                    float w = _StrandWidth * lerp(1.5, 0.55, erode) * (0.8 + 0.4 * strength);
                    float rotS, rotC;
                    sincos(seed * 6.2831853, rotS, rotC);
                    float2 p = float2(rotC * IN.uv.x - rotS * IN.uv.y,
                                      rotS * IN.uv.x + rotC * IN.uv.y) * scale;
                    // Two-octave analytic warp: borders bend into spiderweb strands instead of honeycomb.
                    // Amplitude grows a little with erosion; kept under the fold threshold at defaults.
                    float warpAmp = 0.32 * _VoronoiWarp * (0.7 + 0.6 * erode);
                    float2 q = p + warpAmp * float2(sin(p.y * 1.7 + seed * 40.0) + 0.4 * sin(p.y * 3.3 - seed * 17.0),
                                                    cos(p.x * 1.9 - seed * 31.0) + 0.4 * cos(p.x * 3.7 + seed * 23.0));
                    float f1, f2, f3, cellRand;
                    int2 id1, id2;
                    FL_FoamVoronoi(q, seedBits, f1, f2, f3, cellRand, id1, id2);
                    float grainRadius = lerp(0.34, 0.56, cellRand);
                    float dome = sqrt(saturate(1 - f1 * f1 / (grainRadius * grainRadius)));
                    grainLight += IN.grain.y * vorAmt * (0.34 * dome - 0.13);
                    float openEdge = smoothstep(0.48, 0.87, r) * (1 - 0.4 * strength);
                    if (f1 > grainRadius && cellRand < openEdge * IN.grain.y * vorAmt) discard;
                    float edgeDist = 0.5 * (f2 - f1);   // ~distance to the cell border, cell units
                    // AA band from the pixel footprint, capped so a mid-size disc's pore boundary stays a
                    // boundary instead of a wide dither-speckle zone (vorAmt handles the rest of the fade).
                    float aaWeb = clamp(pixUv * scale * 0.65, 0.004, 0.09);

                    // Junctions: all three distances nearly equal, away from every seed. Strands widen into
                    // them so nodes read as collected rafts of foam, not crossings of threads.
                    junctionMask = (1.0 - smoothstep(0.02, 0.16, f3 - f1)) * smoothstep(0.22, 0.42, f1);
                    float wEff = w * (1.0 + 0.9 * junctionMask * saturate(_JunctionBoost));
                    // Per-edge survival: filaments break segment by segment as erosion rises; junctions get a
                    // kinder level and are the last of the web left standing.
                    float edgeHash = FL_FoamEdgeHash(id1, id2, seedBits);
                    float surviveK = 1.15 - 0.60 * erode * (1.0 - 0.4 * strength);
                    float survive = smoothstep(edgeHash - 0.15, edgeHash + 0.15, surviveK);
                    float nodeSurvive = smoothstep(edgeHash - 0.15, edgeHash + 0.15, min(surviveK * 1.5, 1.15));
                    strandMask = 1.0 - smoothstep(wEff * 0.4 - aaWeb, wEff + aaWeb, edgeDist);
                    strandMask *= lerp(0.65, 1.0, strandMask);   // ~pow 1.3: soft shoulders, firm core
                    strandMask *= max(survive, junctionMask * nodeSurvive);
                    poreMask = smoothstep(w, w + 0.18, edgeDist);

                    // Fine web, rotated off the coarse one: subdivides pores, textures strands faintly, and
                    // its seed points carry the dispersed bubbles (bright rim, dark core) inside the pores.
                    float2 fq = float2(0.765 * q.x - 0.644 * q.y, 0.644 * q.x + 0.765 * q.y) * 2.4
                              + float2(11.3, 5.9);
                    fq += 0.22 * _VoronoiWarp * float2(sin(fq.y * 1.9 + 9.0), cos(fq.x * 2.1 - 4.0));
                    float g1, g2, g3, fineRand;
                    int2 gid1, gid2;
                    FL_FoamVoronoi(fq, seedBits ^ 0x5bd1e995u, g1, g2, g3, fineRand, gid1, gid2);
                    float fw = w * 0.65;
                    float aaFine = clamp(pixUv * scale * 2.4 * 0.65, 0.004, 0.09);
                    float fineStrand = 1.0 - smoothstep(fw * 0.4 - aaFine, fw + aaFine, 0.5 * (g2 - g1));
                    fineStrand *= lerp(0.65, 1.0, fineStrand);
                    fineStrand *= (0.15 + 0.85 * poreMask) * (1.0 - 0.45 * erode) * 0.5;
                    strandMask = max(strandMask, fineStrand);

                    float bubbleCell = step(fineRand, _BubbleAmount * (0.25 + 0.75 * erode)) * poreMask;
                    bubbleRim = smoothstep(0.03, 0.09, g1) * (1.0 - smoothstep(0.11, 0.19, g1)) * bubbleCell;
                    bubbleCore = (1.0 - smoothstep(0.02, 0.08, g1)) * bubbleCell;

                    // Open pores: a growing share of aged cells is discarded outright, the hole eating in
                    // from the pore centre toward the strands (a dead strand lets it eat further). Bubbles
                    // stranded in an open pore stay, and a young disc keeps a solid rim so fresh foam reads
                    // as a raft, not lace. Stochastic boundary on the shared dither, scaled by vorAmt so
                    // openness fades with the LOD gate instead of popping.
                    float openFrac = _PoreOpen * smoothstep(0.15, 1.0, erode) * (1.0 - 0.45 * strength);
                    float openCell = step(cellRand, openFrac);
                    float wKeep = w * (0.3 + 0.7 * survive);
                    float poreKeep = 1.0 - openCell * vorAmt
                        * smoothstep(wKeep + 0.015 - aaWeb * 0.6, wKeep + 0.09 + aaWeb * 0.6, edgeDist);
                    poreKeep = max(poreKeep, max(bubbleRim, bubbleCore * 0.9) * vorAmt);
                    float rim = smoothstep(edge - 0.18, edge - 0.03, r);
                    poreKeep = max(poreKeep, rim * (1.0 - erode));
                    strandMask = max(strandMask, rim * 0.35 * (1.0 - erode));
                    if (dither > poreKeep) discard;
                }

                // Albedo: fresh foam near-white, aged foam cyan. Per-particle variance and the bright-centre
                // gradient flatten with detail so distant foam reads as a steady patch, not salt-and-pepper.
                float freshMean = saturate(0.55 + 0.45 * strength - 0.55 * ageFrac);
                float fresh = lerp(freshMean, saturate(freshMean + 0.2 * (seed - 0.5)), lerp(0.3, 1.0, detail));
                float3 albedo = lerp(_FoamCyan.rgb, _FoamColor.rgb, fresh);
                float grad = 0.80 + 0.30 * saturate(1.0 - (r * r) / (0.84 * 0.84));
                albedo *= lerp(0.95, grad, detail);
                // Erosion mean: aged foam is darker on average once its pores open, at every LOD, so the
                // web fading out with distance does not brighten the disc. Zero with the web disabled.
                albedo *= 1.0 - 0.20 * erode * saturate(_VoronoiStrength);
                // Web albedo: pores sink toward the dark pore colour (pale cyan while young, near-black
                // teal when old), strands stay whiter than the disc mean, junctions lift a little further,
                // bubbles are a bright rim around a dark core. All contrast scales with vorAmt.
                float poreMix = poreMask * (0.22 + 0.58 * erode) * _PoreDarkness * vorAmt;
                float3 poreCol = lerp(_PoreColor.rgb, _FoamCyan.rgb, (1.0 - erode) * 0.55);
                albedo = lerp(albedo, poreCol, saturate(poreMix));
                float3 strandCol = lerp(_FoamCyan.rgb, _FoamColor.rgb, saturate(fresh + 0.25));
                albedo = lerp(albedo, strandCol, saturate(strandMask * vorAmt));
                albedo *= 1.0 + 0.10 * junctionMask * _JunctionBoost * vorAmt;
                albedo += (bubbleRim * 0.15 - bubbleCore * 0.08) * vorAmt;
                albedo = clamp(albedo, float3(0.0, 0.0, 0.0), float3(1.0, 1.0, 1.0));   // reflectance cap, see header

                float3 col = albedo * grainLight * IN.irr.rgb + IN.fogAdd.rgb;
                return float4(col, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
