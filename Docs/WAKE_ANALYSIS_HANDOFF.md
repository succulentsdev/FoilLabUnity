# Slow catamaran wake: analysis handoff (Dec 16)

Hobie 16 at 3-4 kt, matched to a drone photo. Checkout `FoilLab-hdrp`, branch `hdrp-migration`. Baseline committed as `4a3a89b` and pushed (by the 18ft skiff session's push, not on request); everything after it is uncommitted.
`FoilLabKelvin.hlsl` and `KelvinWakeView.cs` are tracked from `4a3a89b` on.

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

## Session 2 (Dec 16, later): what changed and what was found

Kept, uncommitted, all in `FoilLabKelvin.hlsl` unless noted:

| Pass | Change | Result |
|---|---|---|
| H | Stipple (chop) gets its own fade `exp(-(X / max(1.1 U, 0.8))^2)`; ridges, slick, lace keep the long `wedge` envelope | Stipple ends ~1.5 m behind each rudder (was 48% strength at 5 m: fade length was 4.5 U = 6.9 m at 3 kt). Stable in every capture since |
| I | Solid foam blot term multiplied by `smoothstep(0.6, 0.9, churn)` (rudder line only) | Chunky 8 cm grey flakes gone overhead and at the helm. Wedge heads now have too little white |

Capture repeatability (the old "ambient ripple differs between identical captures" item). All fixes are in `LookDevSailingRig.cs` / `LookDevMode.cs`:

| Cause | Evidence | Fix | Status |
|---|---|---|---|
| Reset heading varies | Three identical runs at 94, 100, 107 deg. `FoilSim.Reset` sets `Psi = PsiForTwa(Ctl.Twa) - ShiftNow`; on the tiller the sim keeps writing the sailed angle into `Ctl.Twa`, and `ShiftNow` includes the weather's veer, both left over from real-time play before the capture | `SetControls(Shift = 0, Twa = ResetTwa (100))` + one step before the reset; `LookDevMode.HoldPsi` pins `Psi` and yaw rate each step (`FOILLAB_LOOKDEV_FREE_HEADING=1` frees it for a turn); veer subtracted from the held value | **Not fixed.** passN1 / passN2 (all fixes in, compile clean): `heading_deg` -1.39 vs 8.47 with `veer_deg` 0 in both, so the heading is neither the reset value for TWA 100 nor held. Next: log `St.Psi` right after the reset and per step, check `Ctl.Helm` and that `LookDevMode.Pin` runs while sailing live |
| Cloud shadow | One run with no sun glints at all, the next with glint streaks; clouds drift on real-time wind | `SkyWeatherController.cloudShadows = false` for `wake_*` presets | In, not isolated |
| Ripple clock | `water_driver.RippleTime` 9.2 vs 15.8: `_rippleT` runs on real time from Play through the shader warm-up | Set to `RippleClock` (18.7) by reflection just before the real shots | Fixed: equal in passM1 / passM2 |
| Surface roughness flips | Every capture is either smooth (~1.0 MB view 9) or choppy with glints (~1.3 MB); identical runs land on either; no recorded state differs. Not the mesh tier (`DetailEnabled` is fixed per machine) | None yet. The dump now writes `fft_cfg`, `frame`, `unity_time`, `heading_deg`, `veer_deg` | **Open, cause unknown.** passN1 and passN2 are both in the smooth state, so that pair says nothing about it; `fft_cfg` differs between them, but so do boat position and heading, which it depends on. Fix the heading first, then compare a smooth and a choppy run |

Mistakes this session:

| Mistake | Effect | Rule |
|---|---|---|
| Launched a capture in the same message as an edit that then failed to apply | One capture of an unchanged shader | Confirm the edit landed before launching |
| Said the boat "yaws freely"; it is on an autopilot and the reset heading was the variable | First heading fix pinned a different heading each run | Read the reset path, not only the per-step path |
| Called repeatability fixed after one matching pair (K2 / K3) | The next pair was 19 deg apart | One matching pair is not proof; the match was timing luck |
| Shared editor: four sessions (wake, sailor rig, Hobie hero boat, 18ft skiff) | Captures lost to others' Play, test runs and script saves; my capture env vars ran the wake rig inside their Play sessions | Turn-taking by cross-session message: one line before Play / tests / scene switch / saves under Assets, wait for "free" |
| A capture subagent refused to run because the context contained the user's "Yes, stop it" | A lost cycle | Start each capture brief with a line saying the work is wanted |

What view 9 still shows against the photo (after H and I):

1. Wedge heads too dark: lace filaments are 1.5-3 mm wide (`0.010 + 0.045 churn` in noise units), under a pixel overhead. Plan: about `0.02 + 0.09 churn`; check view 8 for worms.
2. The slick is one flat colour. Cause: inside it ambient slope is cut to 0.25-0.35 and the wavelets to 0.3, and the relief shading is slope-driven. Plan: calm only fine ripple (`slope *= lerp(1, 0.35, slick)` -> ~0.8, `o.slope *= 1 - 0.7 slick` -> ~0.3). No sun glint there is correct (flat water seen from above). The photo's brown patches are the bottom through shallow water; do not fake.
3. Open water sRGB 0/50/67 vs the photo's 19/62/68: red crushed. `rDeep = clamp(0.032 + 0.03 turb, 0.032, 0.10)` is 0.098 at the rig's turbidity 2.2, so turbidity is spent. Plan: raise only the cap (0.10 -> ~0.18, affects venues with turbidity > 2.27; list them, check sunset and daylight) and rig turbidity ~4; hue via a rig-only deep tint toward grey-green.
4. Oval glints on the wedge-edge ridges where the photo has thin bright lines.

## Medium wake (9-13 kt, Froude 0.66-0.95): baseline and plan, nothing built

Unedited baseline: `Logs/WakeIter/medium_base_9kt`, `medium_base_13kt` (13 kt = `wake_medium` with `FOILLAB_LOOKDEV_SPEED=13`), sheets `medium_base_*_9kt_vs_13kt.png`. References: Grant's overhead and helm photos (in the chat only, not saved to the repo).

Against the photos, worst first: (1) foam is soft blobs and, at 13 kt, a honeycomb of holes; the photos have thin strands stretched along the track; (2) bubble lanes are 3-4 ruler-straight hard-edged pale bands; the photos have one soft patchy turquoise lane; (3) no stern jet (photo: raised white mound 20-40 cm behind each transom); (4) no feathered crests off the sterns, no foam-capped outer crest; (5) ambient whitecaps at 12 kt wind are large cheese-holed patches (sea look, global); (6) slow features do not visibly bleed through, though the chop wedge and slick have no upper speed gate in code.

Reusable from the slow work: age-based fades, water-fixed drifting textures, lace filaments and the flow-stretched clump noise (basis for strands), flecks (tail), `kelvin.air` (bubble lane), wedge ridges (outer crest), slope-only lighting and `overK`. To build: long-lived stretched foam strands (wave-field crest foam fades in ~1 s), merged soft bubble lane, stern jet with height (wave field texel is ~23 cm, too coarse), feathered stern crests. Suggested order 1, 2, 3, 4. **Grant has not approved any medium change.**

## Still open, in priority order

1. **Roughness bimodality** in captures (above). Until found, judge only wake features between passes, not the ambient sea.
2. **Lace width** at the wedge heads, then **slick undulations** (items 1-2 of the view 9 list).
3. **Brightness and colour** (`rDeep` cap, global: needs Grant's go-ahead and sunset / daylight checks).
4. **Outer bow arms and merge lattice** too faint (the slick change may help: same arms).
5. **Coverage:** slow sweep 0.5, 1, 2, 3, 4 kt and a turn (`FOILLAB_LOOKDEV_FREE_HEADING=1`) not shot.
6. **Medium wake:** waiting on Grant's approval; foam strands first.
7. **Hobie 16 waterline table is stale** (Draco `model.glb`; `Tools/HullWaterlineBake/bake_hull_waterlines.py` cannot read it).
8. **Commit** passes H, I and the rig fixes: ask first. `current_*.png` in the reference folder is from passM2 (choppy state).

## Working rules that held up

- One change per capture. Compare view 9 to `reference_crop_wake.png` and look at view 8 every time.
- If a capture surprises you, repeat it with no edits before changing anything.
- Read the shader path before turning a knob (mistake 7).
- Restart the editor after several capture runs; Unity MCP must be reconnected by hand afterwards.
- The editor is shared with other Claude sessions: message before using it, send "free" after, and never batch a state check with the action it gates.
- Tests: EditMode groups Wake, WaterShaderCompile, WhiteWater, FoamSpray, HullWaterline (38 passed after pass G).
