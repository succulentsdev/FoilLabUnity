# Wake foam: two layers (subsurface tint + eroded surface lace), physical wake only

Problem (8 kt, 15 kt wind, low sun, physical wake on): the white water behind each hull reads as long, smooth, grey-white
streaks along the track instead of lace.

## Why it streaks (from FL_WakeEvalDir, FoilLabWake.hlsl)

1. **The track squeeze is still applied under the physical wake.** `kelvin.track` is set by FL_Kelvin (FoilLabKelvin.hlsl:166)
   whatever `_FLPhysicalWake` is. FL_WakeEvalDir then squeezes the lace noise 5x along it (`FLW_Squeeze(lp, ..., 5.0)`), so every
   strand is stretched 5:1 down the track. That makes the streaks directly.
2. **The far-pixel averaging turns the foam into flat grey.** `foam = lerp(foam, 0.34*dens, smoothstep(0.035, 0.14, footprint))`.
   `footprint` is `max(|ddx p|, |ddy p|)`, and at a low grazing view that is the long axis of the pixel footprint. A pixel only a
   few metres behind the transom already reaches 0.14 m, so the lace is replaced by a uniform `0.34*dens` grey-white.
3. **The dense "sheet" term covers everything.** With `FLWL_PHYS_FOAM_GAIN` 1.6 the field's foam maps to dens of about 0.5 to 0.8
   along the hull track. `sheet` is on above dens 0.44, with only value-noise holes, and erosion and clumping are halved
   (`FLWL_PHYS_ERO`, `FLWL_PHYS_CLUMP`). The result is a smooth, solid ribbon the shape of the smooth field, and nothing erodes it.
4. **Layer A is drawn near-white.** `bubbleLight` (0.52 amb + 0.32 sun) is grey-white sky light. The composite lerps the body
   towards it, so the bubble plume adds a pale smear under the foam instead of a teal tint.

The fix: under FL_PhysicalWake(), FL_WakeEvalDir branches early into a new function, `FLW_PhysLayers`, which replaces 1 to 3.
Edit 5 retints layer A (4). With the physical wake off, the new branch is never taken and the old code below it is unchanged.

## Design

**Layer A, subsurface cloud.** `air = saturate(FLWL_SUB_BUB_K * fieldBubbles + FLWL_SUB_FOAM_K * fieldC)`. It is smooth, with no
noise, and the foam counts as a source of entrained air. Its depth runs from `FLWL_SUB_DEPTH_NEW` to `FLWL_SUB_DEPTH_OLD` with age,
so older bubbles sit deeper and the water filters them greener. In the composite, `bubbleLight` is multiplied by `FLWL_SUB_TINT`,
a light turquoise, so the cloud lightens the body without whitening it.

**Layer B, surface lace.** It is built from two hash-based Worley (cellular) patterns in world space. They never repeat, because
the hash is an integer PCG with no period. No textures are used: the only foam-named textures in the project are
`Art/Materials/BoatPBR/foamornonslipmaterial_*`, a deck non-slip material that does not fit.
- **Web** (`FLWL_WEB_M` = 0.6 m cells, lightly domain-warped): `e = F2 - F1`, which is small on the cell borders. The foam is
  `e < wW`, where the vein width wW grows with the density. At dens 1, wW = 0.9 and only small holes remain at the cell centres
  (a dense white web). At dens 0.4 it gives thin veins. Below `FLWL_WEB_DENS_LO` there are no veins at all.
- **Speckle** (`FLWL_SPECK_M` = 0.07 m cells): a disc of radius `FLWL_SPECK_R` around each feature point, kept only where the
  cell's id is below `keep(dens)`, which gives isolated specks. Specks outlast veins because `keep` starts at a lower density.
  The same F1 also punches micro-pores into the web (`FLWL_WEB_PORE`).
- The result is `max(web, FLWL_SPECK_GAIN * speck)`. As the field's foam decays astern, the look goes from webs to veins to specks
  to nothing. That decay is the field's own FoamLife, so no separate age erosion is needed.
- **Advection.** The pattern is sampled at the water particle's **rest label**:
  `qL = (displaced xz - drift*t) - (displaced xz - rest xz)`, where the rest xz is `i.p.xy` in WaterRealistic. The vertex
  shader displaces `i.p.xy` by the FFT / SeaField / Gerstner horizontal displacement, and the fragment receives the result as
  `posWS`. A pattern indexed by the rest label therefore moves exactly with the surface particle's orbit. This is honest
  Lagrangian advection by the ambient sea's orbital motion, and it costs no extra samples. The wake's own height field has no
  horizontal displacement, so the wake waves do not advect the lace. The drift term is the existing `uWakeMaskDrift`.
- **Anti-aliasing.** The lace uses `footLace = sqrt(|ddx p| * |ddy p|)` (the geometric mean) instead of the max. A grazing view no
  longer forces the average early; TAA handles the residual along-view shimmer. Each pattern fades to its *mean* only once a pixel
  is wider than the pattern's own cell (speck at 0.5 to 1.5 cells, web at 0.5 to 1.4 cells). The speck mean is small, so far
  foam goes faint rather than grey.

**Cost.** The physical path needs 2 value noises (warp, 8 hashes), a web Worley (9 hashes) and a speck Worley (9 hashes): at most
26 PCG hashes per wake pixel. The old path needed 13 to 21 value noises (52 to 84 hashes). Each Worley sits behind a `[branch]` on
density and footprint, and the whole function sits behind the existing `c + airC < 0.003` early-out.

**Layer gating.** `fieldFoam` arrives gated by `FL_WakeLayerKeep(1)` and `fieldAir` by `FL_WakeLayerKeep(2)` (WaterRealistic:675),
so both layers still isolate. With debug 2, layer A is bubbles only. With debug 1, the lace shows plus the foam's share of layer A
(the foam is that air's source).

## Edits

Use the Edit tool only. `FoilLabWake.hlsl` is CRLF and `WaterRealistic.shader` and `FoilLabWakeLayers.hlsl` are LF; the Edit tool
keeps each file's endings. Other sessions have uncommitted edits in these files, so make only the replacements below. Match the
text, not the line numbers.

### Edit 1: FoilLabWakeLayers.hlsl, new constants

Insert after the line `#define FLWL_FAR_PATCH_LO      0.25   // patch strength runs 0.25 .. 1.75 (mean 1)`:

```hlsl

// ---- physical-wake white water as two layers (Docs/WAKE_FOAM_LAYERS_PLAN.md). Used only behind FL_PhysicalWake(). ----
// Layer A, the subsurface bubble cloud: smooth, never white, a lighter turquoise in the water body
#define FLWL_SUB_BUB_K         0.75   // field bubbles (already 1 - exp(-0.9 b)) to cloud; the old FLWL_PHYS_AIR_KEEP
#define FLWL_SUB_FOAM_K        0.35   // field foam counts as entrained air under it: the white water sits on a bubble plume
#define FLWL_SUB_DEPTH_NEW     0.30   // m: fresh bubbles sit just under the surface (light, close to the foam's colour) ...
#define FLWL_SUB_DEPTH_OLD     0.90   // ... old ones deeper, so the water filters them green-blue
#define FLWL_SUB_TINT          float3(0.62, 0.92, 0.88)   // bubble light times this: light turquoise, red cut the most (water absorbs red)
// Layer B, the surface lace: two world-space cellular patterns thresholded by the field's foam (dens 0..1)
#define FLWL_WEB_M             0.60   // m: web cells (photos: foam webs 0.3..1 m between the hulls of a Hobie 16 at 8 kt)
#define FLWL_WEB_WARP_M        1.70   // m: scale of the warp that bends the straight Voronoi edges into veins
#define FLWL_WEB_WARP          0.35   // warp amplitude, in web cells
#define FLWL_WEB_DENS_LO       0.12   // below this density there are no veins, only specks
#define FLWL_WEB_W_MAX         0.90   // vein half-width in F2-F1 cell units at dens 1: only small holes at the cell centres
#define FLWL_WEB_PORE          0.50   // micro-bubble pores punched into the web by the speck pattern
#define FLWL_SPECK_M           0.07   // m: micro-bubble speckle cells (centimetre bubbles and clusters)
#define FLWL_SPECK_R           0.30   // speck radius, in speck cells
#define FLWL_SPECK_KEEP        0.55   // share of speck cells alive at full density (the rest stay bare water)
#define FLWL_SPECK_DENS_HI     0.35   // speck survival reaches full here; specks start at dens ~0.01, so they outlast the veins
#define FLWL_SPECK_GAIN        0.85   // specks are a little less opaque than webs (single bubbles, wet)
```

The constants are macros, so an unused one costs nothing. `FLWL_PHYS_ERO`, `FLWL_PHYS_CLUMP` and `FLWL_PHYS_AIR_KEEP` are no longer
reached under the physical wake. Leave them in place: they are still referenced in the old path's ternaries.

### Edit 2: FoilLabWake.hlsl, Worley helper and the physical layers

Insert directly **before** the comment line
`// pw: web-frame xz of the displaced surface point; field: the wake field's foam (B) and bubbles (A) here;`:

```hlsl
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
FLWakeLayers FLW_PhysLayers(float2 qL, float fieldC, float fieldBubbles, float youth, float ageN, float footLace)
{
    FLWakeLayers o = (FLWakeLayers)0;
    o.youth = youth;
    o.air = saturate(FLWL_SUB_BUB_K * fieldBubbles + FLWL_SUB_FOAM_K * fieldC);
    o.airDepth = lerp(FLWL_SUB_DEPTH_NEW, FLWL_SUB_DEPTH_OLD, ageN);
    o.foamTexture = 0.5;
    float dens = fieldC;
    [branch] if (dens < 0.01) return o;

    // speckle (also the web's pores): resolved while a pixel is under ~half a cell, its mean once wider than ~1.5 cells
    float keep = FLWL_SPECK_KEEP * smoothstep(0.01, FLWL_SPECK_DENS_HI, dens);
    float sRes = smoothstep(0.5, 1.5, footLace / FLWL_SPECK_M);
    float speck = keep * 3.14159265 * FLWL_SPECK_R * FLWL_SPECK_R;   // mean coverage
    float pores = 1.0;
    [branch] if (sRes < 1.0)
    {
        float3 s = FLW_Cell(qL / FLWL_SPECK_M + 41.3);
        float aaS = footLace / FLWL_SPECK_M + 0.03;
        float dot1 = (1.0 - smoothstep(FLWL_SPECK_R - aaS, FLWL_SPECK_R + aaS, s.x)) * step(s.z, keep);
        speck = lerp(dot1, speck, sRes);
        pores = lerp(lerp(1.0 - FLWL_WEB_PORE, 1.0, smoothstep(0.12, 0.32, s.x)), 1.0, sRes);
    }

    // web: veins along the warped cell borders, wider with density
    float wW = FLWL_WEB_W_MAX * pow(saturate((dens - FLWL_WEB_DENS_LO) / (1.0 - FLWL_WEB_DENS_LO)), 0.7);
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
    return o;
}

```

### Edit 3: FoilLabWake.hlsl, the entry point takes orbit and footLace, and branches

3a. Replace

```hlsl
FLWakeLayers FL_WakeEvalDir(float2 pw, float fieldFoam, float fieldAir, float kelvinAir, float t, float dist, float footprint,
    float fieldYouthIn, bool useMask, float2 track)
{
```

with

```hlsl
// orbit: the surface's horizontal displacement here (displaced minus rest xz), footLace: the geometric-mean footprint (m); both
// are read only by the physical wake (FL_WakeEvalDir passes 0 and footprint)
FLWakeLayers FL_WakeEvalDirO(float2 pw, float fieldFoam, float fieldAir, float kelvinAir, float t, float dist, float footprint,
    float fieldYouthIn, bool useMask, float2 track, float2 orbit, float footLace)
{
```

3b. Replace the single line

```hlsl
    float ageN = 1.0 - youth;
```

The text occurs only inside this function. If the Edit tool reports it is not unique, include the previous line
`    float youth = lerp(fieldYouth, m.g, wM);` with it. Replace it with:

```hlsl
    float ageN = 1.0 - youth;
    // physical wake: its own two layers (no track squeeze, no grey far average, no sheet); the code below is the old wake's
    [branch] if (FL_PhysicalWake()) return FLW_PhysLayers(q - orbit, fieldC, fieldBubbles, youth, ageN, footLace);
```

Under the physical wake, `m` is 0, so `youth` is the field's own B channel (`wakeYouth`).

3c. Replace

```hlsl
FLWakeLayers FL_WakeEval(float2 pw, float fieldFoam, float fieldAir, float kelvinAir, float t, float dist, float footprint,
    float fieldYouthIn, bool useMask)
{
```

with

```hlsl
FLWakeLayers FL_WakeEvalDir(float2 pw, float fieldFoam, float fieldAir, float kelvinAir, float t, float dist, float footprint,
    float fieldYouthIn, bool useMask, float2 track)
{
    return FL_WakeEvalDirO(pw, fieldFoam, fieldAir, kelvinAir, t, dist, footprint, fieldYouthIn, useMask, track, float2(0.0, 0.0), footprint);
}

FLWakeLayers FL_WakeEval(float2 pw, float fieldFoam, float fieldAir, float kelvinAir, float t, float dist, float footprint,
    float fieldYouthIn, bool useMask)
{
```

FL_WakeEval's body still calls `FL_WakeEvalDir(..., float2(0.0, 0.0))`, which now forwards; leave it.

**How the off path reduces:** when FL_PhysicalWake() is false, the new branch is not taken and everything below it is byte-for-byte
the old code. `orbit` and `footLace` are read nowhere else. All existing callers of FL_WakeEvalDir and FL_WakeEval keep their
exact semantics through the wrapper.

### Edit 4: WaterRealistic.shader, pass the orbit and the lace footprint

4a. Replace

```hlsl
                float footprint = max(length(ddx(p)), length(ddy(p)));
```

with

```hlsl
                float footprint = max(length(ddx(p)), length(ddy(p)));
                float footLace = sqrt(length(ddx(p)) * length(ddy(p)));   // physical-wake lace only: the grazing axis alone no longer averages it away
```

Derivatives must be taken here, outside any branch. With the physical wake off the value is unused and the compiler removes it.

4b. Replace

```hlsl
                    wl = FL_WakeEvalDir(wakePos, wk.b, wk.a, fieldOnly ? 0.0 : aeration,
                        uTime, dist, footprint, wakeYouth, !fieldOnly, kelvin.track);
```

with

```hlsl
                    wl = FL_WakeEvalDirO(wakePos, wk.b, wk.a, fieldOnly ? 0.0 : aeration,
                        uTime, dist, footprint, wakeYouth, !fieldOnly, kelvin.track, wakePos - i.p.xy, footLace);
```

`wakePos = (posWS.x, -posWS.z)` is the displaced web-frame xz `w.xz`, and `i.p.xy` is the rest xz `p` in the same frame (vertex:
`w = (p.x + d.x, d.y, p.y + d.z)`; the pressure height changes y only), so the difference is exactly the horizontal orbital
displacement. **Reduction:** the off path ignores both new arguments.

### Edit 5: WaterRealistic.shader, layer A tinted, not white

Replace

```hlsl
                bodyTone = lerp(bodyTone, ToneMap(bubbleLight + 0.20 * inscatter), saturate(bubbleCoverage));
```

with

```hlsl
                bodyTone = lerp(bodyTone, ToneMap(bubbleLight * (FL_PhysicalWake() ? FLWL_SUB_TINT : float3(1.0, 1.0, 1.0)) + 0.20 * inscatter), saturate(bubbleCoverage));
```

**Reduction:** off, the factor is `float3(1,1,1)`, so `bubbleLight * 1` is the original expression. Coverage is unchanged. It is
already `wakeAir * _WakeAirStrength` (0.35), so at most about a third of the way to the turquoise bubble light.

### Edit 6: Tools/OfflineCheck/harness_wake.hlsl

Replace

```hlsl
    FLWakeLayers w = FL_WakeEvalDir(p, k.foam, k.air, k.air, 3.0, 10.0, 0.02, -1.0, true, k.track);
```

with

```hlsl
    FLWakeLayers w = FL_WakeEvalDir(p, k.foam, k.air, k.air, 3.0, 10.0, 0.02, -1.0, true, k.track);
    FLWakeLayers w2 = FL_WakeEvalDirO(p, k.foam, k.air, 0.0, 3.0, 10.0, 0.02, 0.6, false, k.track, float2(0.3, -0.2), 0.01);
    w.foam += w2.foam + w2.air + w2.airDepth + w2.foamTexture + FLW_Cell(p).x;
```

## Do not touch

The compute, the CPU reference, FoilLabWaterPressure.hlsl, WaterUniformDriver.cs, LocalHullFluid.cs, FoilLabKelvin.hlsl,
FL_HullFroth, and the old-path code below the new branch.

## Checks

Offline (editor closed):
1. `powershell -File Tools\OfflineCheck\check-hlsl.ps1 -File Tools\OfflineCheck\harness_wake.hlsl -Entry main -Target ps_5_0 -Prelude Tools\OfflineCheck\unity_stubs.hlsl`
   (adjust the paths to the README's usage if it runs from Tools\OfflineCheck). It must compile with no errors. Fix warnings
   about `[unroll]` / `[branch]` if any appear.
2. Read the diff: `git diff -- Assets/FoilLab/Shaders Tools/OfflineCheck`. Confirm that only the hunks above changed, that
   FoilLabWake.hlsl is still CRLF throughout, and that the other two files have no CR (`git diff` shows `^M` if mixed).
3. No C# changed, so check-cs is not needed.

Capture needed (Grant; per the visual-review memory: full-res, every frame, real speed, one view per run). Use 8 kt, 15 kt wind,
low sun, physical wake on, from the same chase view as the problem shot:
- The transom wash should read as dense white webs with turquoise holes, breaking into veins within a few boat lengths and then
  specks. There should be no smooth streak along the track.
- Underneath, a soft lighter-turquoise lane, never grey-white.
- Toggle physical off: the old look must be pixel-identical.
- `_WakeLayerDebug` 1 and 2 still isolate.
- Look for shimmer on the web at grazing distance (TAA should hold it). If it crawls, raise the `wRes` start from 0.5 to 0.7.
- Tune only `FLWL_WEB_M`, `FLWL_WEB_W_MAX`, `FLWL_SPECK_KEEP` and `FLWL_SUB_TINT` after the capture.
