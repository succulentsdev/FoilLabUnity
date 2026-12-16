# Slow catamaran wake: analysis handoff (Dec 16)

Hobie 16 at 3-4 kt, matched to a drone photo. Checkout `FoilLab-hdrp`, branch `hdrp-migration`. **Nothing is committed.**
`Shaders/Include/FoilLabKelvin.hlsl` and `Runtime/Presentation/KelvinWakeView.cs` are untracked, so git cannot restore them.

## Where to look

- Reference set: `Docs/Reference/hobie16_slow_wake/` (`reference_crop_wake.png` is the target; `current_*.png` is the latest
  render; `session_start_7_overhead.png` is where the day began; README says what to compare).
- Every pass's frames: `Logs/WakeIter/passA` .. `passG` (git-ignored, survives editor restarts; `Temp/` does not).
- Capture: menu `FoilLab/LookDev/Catamaran wake - Slow (3 kt, calm)`, views 7 (overhead), 8 (helm aft), 9 (overhead close).
- Code: `FoilLabKelvin.hlsl` (pattern, wedge, foam, slick), `WaterRealistic.shader` near lines 764-780 and 1227-1245 (how the
  wake is lit), `KelvinWakeView.cs` (defaults), `Look/LookDevSailingRig.cs` (`LightAirSea`, tints: look-dev rig only).

## What the photo shows (the target)

1. Behind each rudder, a narrow wedge of choppy water with white lace at its head.
2. A glassy, paler triangle between the two wedges, closing about two beams astern where the wedges merge.
3. After the merge, the inner arms cross in a soft lattice; soft ridges run out from the bows on both sides.
4. Wind ripple and soft glints everywhere; mid grey-green teal water, roughly sRGB 40/95/100.

## Mistakes, causes, effects

| # | Mistake | Cause | Effect | Fix or status |
|---|---|---|---|---|
| 1 | Changed five or six values per capture in the first session | Trying to save capture time | Could not tell which change helped or hurt; several were later reversed | Now one change per capture |
| 2 | Narrowed the wavelets to almost one wavelength (kPeak 14 -> 7, sigma 0.8 -> 0.55) | Measured crest spacing in the photo and matched only that | Regular smooth ribs, "soft scales"; lost the fine streaks the start had | Pass A: kPeak 11, sigma 1.1 |
| 3 | Raised `BodyContrast` and relied on the height-based tint to make crests visible | Overhead the mirror shows little, so tint was the quick way to see crests | Dark blobs with glints wherever two arms added up | Pass B: height term removed, slope (sun-facing) term kept |
| 4 | Raised the floor on long edge (cusp) waves to 0.25 in pass A | Wanted the wedge edges to read | Humps with oval glints, as the original author's comment had warned | Pass B: floor 0.06 |
| 5 | Judged only the overhead view for several passes | The reference is an overhead photo | Broke the helm view twice: dark stains from body tint, then worm-like foam | Tint fades out below a ~50 deg down-look (`overK`); lace made finer; check view 8 every pass |
| 6 | Brightened captures with exposure (EV 13.3) | Fastest way to lift the water | Blew out sky and hulls from the helm | Reverted |
| 7 | Changed the deep tint expecting brighter water | Did not read the shader first | Almost no change: in physical mode the tint sets hue only, brightness comes from `rDeep` (0.032 + 0.03 x turbidity, capped 0.10) | Turbidity 1.3 -> 2.2 in the rig; cap untouched |
| 8 | Read the photo as "Kelvin wave arms" for most of the day | Did not crop and study the reference until late | Tuned wavelets for hours when the photo's main feature is a turbulent wedge with foam | Pass C onward built the wedge |
| 9 | Treated one bad capture as a possible shader bug | Did not know captures vary | Lost a cycle | Repeat with no edits before believing a surprise |
| 10 | Assumed captures are repeatable | Never tested it | Ambient ripple differs between identical captures (`passC` vs `passC2`), so ambient tuning by eye is unreliable | Open: cause not found (gust patches suspected) |
| 11 | Added delayed bubble rise, then immediate foam at the rudders | The photo shows foam at the rudder at once; the user asked for a delayed rise | Two behaviours now coexist | Kept both on purpose: lace is immediate, lingering specks rise over ~2.6 s |
| 12 | Edited without a git fallback | The two main files are untracked and committing needs the user's go-ahead | Old values survive only in docs and a temporary scratch copy | Open: commit a baseline first |

## Improvements that worked, and why

| Change | Why it worked | Where |
|---|---|---|
| Wide wavelet band, fine waves dying within a few metres | In a Kelvin wake each direction carries one wavelength, so a wide band means long waves at the edges and fine streaks near the track, as in the photo | `FLK_System`, diverging block |
| Lighting crests by slope only | Summed slopes of two hulls weave; a height tint darkens where they add | `WaterRealistic.shader` ~1236 |
| Chop wedge fixed in the water, drifting with time | The wake stops looking drawn on: texture falls astern and keeps moving | `FL_Kelvin`, `chop` block (half width hb + 0.05 + 0.21 X) |
| Low ridge along each wedge edge | Gives the wedge a readable boundary from both views | same block, `rw` / `re` |
| Lace as thin, broken filaments from two fine noise octaves | Blots read as camouflage, long filaments as worms; short fragments read as foam | `FL_Kelvin`, `n2` / `broken` |
| Slick between the wedges | Calms ripple and lightens the water only where a point is between two hulls and outside both wedges | `FLKelvin.slick`; used in `WaterRealistic.shader` ~768 and ~1242 |
| Wavelet strength varied in water-fixed patches | The pattern stands still beside the hull but passes through water that does not | `gate *= ...` before `FLK_System` calls |
| Ambient ripple given the same overhead relief as the wake | From above the sea was a flat sheet of colour | `aFace` line in `WaterRealistic.shader` |
| Cheap subagent applies a prepared patch, compiles, captures; main model only compares | About 3-4 minutes per pass, no failed edits in seven passes | patch scripts were in the session scratchpad (temporary) |

## Current values

- `KelvinWakeView`: `WaveletSlope` 0.32, `BodyContrast` 0.40, `LifeSeconds` 6, `MinWavelength` 0.12, `Transverse` 0.15,
  `Lane` 1, `Flecks` 1, `SternChurn` 1 (also scales wedge chop, ridge and lace), `SlowWhiteWater` 0.
- `FLK_System`: kPeak = max(1.5 k0, 11), log-k sigma 1.1, band floor 0.06, packet modulation 0.7 + 0.6, second harmonic 0.55.
- `WaterRealistic.shader`: wake share of the reflection normal 0.8; `overK = smoothstep(0.35, 0.8, V.y)`.
- `LightAirSea` (rig only): turbidity 2.2, capillary 1.0, wave amp 0.18; deep tint 0.07 / 0.30 / 0.31.
- Values at the start of the day, for reference: slope 0.28, contrast 0.16, life 11, min wavelength 0.06, kPeak 14, sigma 0.8,
  band floor 0.02, harmonics 0.6 / 0.3, reflection share 0.6, turbidity 1.3, capillary 0.7, amp 0.12, deep tint 0.012 / 0.14 / 0.125.

## Still open, in priority order

1. **Brightness and colour.** About a stop darker and bluer than the photo. The lever is `rDeep` in `WaterRealistic.shader`
   (~line 863). It is global: every venue changes. Needs a decision, then checks at sunset and in daylight.
2. **Outer bow arms and the merge lattice** are fainter than the photo.
3. **Foam density** at the wedge heads is lower than the photo.
4. **Capture variance** in ambient ripple: find the cause before tuning the ambient sea.
5. **Coverage:** only 3 kt shot. 0.5, 1, 2, 4 kt, turns, other boats and a player build are unchecked. The ambient relief and
   `overK` fade are global shader changes checked in one light-air scene only.
6. **Hobie 16 waterline table is stale.** Baked from an earlier `model.glb`; the current one is Draco-compressed and
   `Tools/HullWaterlineBake/bake_hull_waterlines.py` cannot read it. Length, hull spacing, waterline and rudder positions do match.
7. **Commit.** Not done; needs Grant's go-ahead.

## Working rules that held up

- One change per capture. Compare view 9 to `reference_crop_wake.png` and look at view 8 every time.
- If a capture surprises you, repeat it with no edits before changing anything.
- Read the shader path before turning a knob (mistake 7).
- Restart the editor after several capture runs; Unity MCP must be reconnected by hand afterwards.
- Tests: EditMode groups Wake, WaterShaderCompile, WhiteWater, FoamSpray, HullWaterline (38 passed after pass G).
