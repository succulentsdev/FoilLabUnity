# HDRP wake: lace foam over a turquoise bubble trail

The trailing wake is no longer a visible ribbon. The trail ribbons that `FoamTrails.cs` already builds (unchanged, so the web-parity tests still hold) are drawn top-down every frame into a world-space wake mask, and the realistic water shader turns that mask into two layers of the water surface itself.

Audit of the old wake and why it looked wrong: `/mnt/project-files/foil-lab-unity/wake-audit.md` (cloud copy). In short: the ribbon's outer edge stayed 28 to 66 percent bright, so its geometric edge showed as a hard line; several alpha-blended ribbons overlapped and started and stopped; the lace noise lived in ribbon-local coordinates, so it stretched and swirled in turns; and the fade was one uniform alpha ramp.

## How it works

| Piece | What it does |
| --- | --- |
| `Runtime/Presentation/WakeMaskView.cs` | Owns one RGBA8 render target (1024² over 300 m, 512² over 200 m on small devices) that follows the boat, snapped to whole texels. Each frame it rasterises the trails into it with one command buffer and sends it to the water. It draws its own mesh over the trails' vertex arrays with its own triangles: a trail broken by a frame hitch is bridged (only a jump over 40 m stays open), short dips in strength are filled, and the last metres of every trail fade out. It also keeps every trail opening at the Kelvin angle (half width 0.354 x distance behind the boat, up to 40 m) past FoamTrails' 5.5 m cap, so each hull's V keeps diverging and the V's of a catamaran's or trimaran's hulls cross. Hides the old on-screen ribbon while the realistic pass is on. Allocated once: no per-frame GC. |
| `Shaders/WakeMask.shader` (`Hidden/FoilLab/WakeMask`) | Draws the ribbons with max blending: R foam coverage in a sailboat's hollow V (peaks on the two diverging arms just inside the Kelvin lines, arms about 1 to 2 m wide however far the V has opened, only 0.12 to 0.24 along a narrow hull track in the middle, zero before the edge), G youth, B bubbles (faint in the middle, stronger under the arms), A age in seconds. Both layers fade from 0.70 of the trail's life. Overlapping ribbons never stack. |
| `Shaders/Include/FoilLabWake.hlsl` | `FL_WakeEval`: per water pixel, the two layers. Everything is in world space, drifting with the water. |
| `Shaders/WaterRealistic.shader` | Calls `FL_WakeEval` with the mask, the GPU wake field's foam and bubbles near the boat, and the Kelvin aeration wedge, then lights both layers with the scene's sky and sun. |

Layer A, the bubble trail: turquoise `#0E5A68` (old) to `#2A8F9D` (fresh), faint down the middle and stronger under the arms, with noise-eroded edges, lit by the same ambient and sun as the water, so it dims and warms at sunset and never glows.

Layer B, the lace: Worley cell walls at two scales (about 1.25 m and 0.46 m cells) over a gentle domain warp, concentrated on the V arms with only sparse wisps in the middle. Age thins the walls: narrow, light, broken foam behind the transom (density and filament width held down over the first fifth of the trail, the GPU field's churn too, so there is no prop-wash cone), webbing opening up along the arms mid-wake, sparse filaments far aft, gone along a ragged line before the trail ends (both layers). Dark water shows through every cell. The fine cells exist only near the stern. Foam is matte (a broad, faint sun lobe), lit by the scene light.

The surface it sits on is the water's own displaced surface, so it follows the live FFT and Gerstner waves exactly. Width, density and length come from the trails, which already scale with speed and hull immersion, and stop feeding when a hull lifts out while foiling.

## Tunables (on `WakeMaskView`)

`FoamScale` (cell size, 1), `EdgeSoftness` (filament edge in cell units, 0.035), `Erosion` (1), `Spread` (outward drift of the lace, 0.05 m per second of age, capped at 1.5 m), `AirDeep`, `AirShallow`, `AirStrength` (0.75).

Note: the material's `_WakeFoam` (default 1.2) is now capped at 1 for the wake, so the old 1.2 boost no longer applies.

## Files touched

New: `WakeMaskView.cs`, `WakeMask.shader`, `Include/FoilLabWake.hlsl` (with .meta files), this doc.
Edited: `WaterRealistic.shader` (wake block and composite), `EnvironmentView.cs` (+5 lines: create, render, dispose), `FoamSprayView.cs` (+3 lines: exposes the trail object), `Resources/FoilLabShaderRefs.asset` (+1 line: keeps the new shader in builds).
Not touched: `Runtime/Sim`, `FoamTrails.cs`, `FoamTrails.shader`, the wake field, `WaterUniformDriver.cs`, tests.

## Not verified in the cloud

Nothing here was compiled or rendered in Unity. The look was checked only with an offline numpy port of the shader (top-down previews in `/mnt/project-files/foil-lab-unity/wake-preview/`).

## Play-mode checklist

Realistic water on (Quality High or above), any hull boat, then a catamaran.

Stern chase camera, close:
1. No straight edges, quad seams, dark gaps across the wake or segment steps anywhere, also in a hard turn and right after a frame hitch (a capsize reset, a map load).
2. No circular smearing or swirling: the lace pattern stays put on the water as the boat moves away from it.
3. Crisp white webbing with dark water visible through the cells, over a soft turquoise trail.
4. The foam rides the waves, not floating above or sinking under them.
5. At sunset the foam warms and the turquoise dims with the light; at night neither glows.

High top-down camera:
6. A hollow V: clearish dark water down the middle with faint turquoise and a few wisps, lacy foam on the two diverging arms. No solid white block behind the transom. Thin filaments far aft, and both the foam and the turquoise gone before the trail ends, with no straight cutoff.
7. The turquoise trail is wider than the foam and fades out softly, with no square or circular cutoff.
8. Each hull's V keeps opening behind the boat; on a catamaran or trimaran the inner arms of neighbouring hulls cross and carry on. When the boat foils, the hull V's fade and only the strut wakes remain.

Then:
9. San Diego: check the F11 counter with the wake on screen against the same view with realistic water off.
10. EditMode tests, including `FoamSprayParityTests` and `WakeFieldParityTests`, still pass.
11. Before a player build: FoilLab > Release > Refresh shader references.

## Wave-equation wake (realistic water)

When the realistic water is on, the flat ribbon mask and the analytic Kelvin wedge are switched off and the wake comes from a
real-time GPU heightfield instead. The web look (FoilLab/Water) keeps the older 64 m field and the ribbon mask unchanged.

### How it works

- `WakeWaveSimulator` (added by `EnvironmentView`) runs `Resources/FoilLabWakeWave.compute` at a fixed 90 Hz, up to 4 substeps
  a frame, on a 512² window (384² on small devices) covering 120 m, centred a quarter of a window behind the boat.
- Three RFloat height targets ping-pong (previous, current, next) and two ARGBHalf targets hold foam (R), bubbles (G) and
  foam youth (B). All are bilinear and clamped, made once in `Init` and released in `OnDestroy`.
- The window moves in whole texels. Before a step that moves it, the `ShiftHeight` and `ShiftFoam` kernels carry both height
  levels and the foam across, and the newly exposed strip reads as calm water. A jump of more than half a window clears it.
- The scheme is the 2D wave equation with an isotropic 9-point Laplacian (the V's arms look the same at any heading), the
  Courant number held at or under 0.5, a slow damping (`waveLife`), a small viscosity, and a sponge over the outer 9% that
  soaks up waves before they can reflect off the window edge.
- Wave speed is U/3 of the fastest wet hull (the driver's `WakeWaveSpeed`), which gives the 19.5° Kelvin half-angle.
- Each wet hull or ama stamps an elliptical pressure dipole: a mound at the bow and an equal trough 0.62 of a length behind,
  scaled by immersion and speed, so a hull that lifts clear stamps nothing. Slender hulls get a stronger push per square metre
  so cat and tri Vs still read and foam where they cross. Foil struts, rudders and vent flashes come in as point sources.
- Foam grows where the surface is a sharp raised crest or steep (the V's arms and the peaks where two Vs cross) and fades in
  about a second, so it rides the crests and leaves the V's middle clear. Bubbles from the hulls fade over about 7 s and make
  the turquoise trail down the middle.
- Globals published each frame: `_WakeHeightTex`, `_WakeFoamTex`, `_WakeGridParams` (xy: web-frame xz of the window's corner,
  z: window size in metres, w: texel size; z = 0 means off), `_WakeHeightScale`.
- `WaterRealistic.shader` displaces vertices by height × `_WakeHeightScale`, fading over the outer part of the window and on
  far vertices too coarse to show it, blends the height's slope into the FFT normal (so the wake bends sky reflections and sun
  glints), and drives the existing lace foam from the field's foam, bubbles and youth.

### Stamping from another component (bow wave hook)

`WakeWaveSimulator.AddImpulse(in WakeImpulse)` queues one impulse for the next step (up to 16 a frame; the queue empties every
step). Call it from Update or a LateUpdate that runs before `EnvironmentView.LateUpdate`. Fields, web frame metres
(X = Unity x, Z = −Unity z):

- `X, Z`: centre. `DirX, DirZ`: unit heading of the stamp's long axis (the hull's forward, same frame).
- `RAlong, RAcross`: Gaussian radii in metres (clamped to at least 1.2 texels, with the push scaled to keep its volume).
- `Accel`: m/s², positive heaps the water up, negative presses a trough. A mound and an equal trough keep the mean level.
- `Foam, Bub`: deposits per second at the centre. `Osc, OscRate, Phase`: pulsing share of Accel (0 for steady).

Set `builtInHullDipoles = false` to stop the simulator's own hull dipoles when another component stamps each hull's mound and
trough itself; foil and rudder sources stay.

### Tunables (on `WakeWaveSimulator`)

`heightScale` 1, `hullGain` 1, `pointGain` 1, `waveLife` 9 s, `viscosity` 0.02, `hullPulse` 0.15 (rings inside the V),
`spongeShare` 0.09, `foamLife` 0.9 s, `bubbleLife` 7 s, `youthLife` 4 s, `crestCurvature` (0.04, 0.12),
`crestHeight` (0.02, 0.08) m, `steepness` (0.12, 0.10), `steepWeight` 0.6, `crestFoamRate` 1.6.

### Files touched

- New: `Runtime/Presentation/WakeWavePlanner.cs` (plain C#: window, substeps, impulses), `Runtime/Presentation/WakeWaveSimulator.cs`,
  `Resources/FoilLabWakeWave.compute`, `Tests/EditMode/WakeWavePlannerTests.cs` (each with a .meta).
- Changed: `EnvironmentView.cs` (adds the simulator, picks it when the realistic water is on), `WakeMaskView.cs` (mask off
  under the wave wake, lace drift and colours still set), `Shaders/Include/FoilLabWake.hlsl` (youth from the field),
  `Shaders/WaterRealistic.shader` (height, normals, foam from the field).
- Not touched: `Runtime/Sim`, `WakeFieldStepper`/`WakeFieldView`/`WakeSim.shader`, `WaterUniformDriver.cs`, existing tests.

### Not verified in the cloud

Nothing here was compiled or rendered in Unity. The compute kernel and planner were checked against an exact numpy mirror
(monohull, catamaran, trimaran, foiling cat, hull lifting out) and rendered offline from above and from a low stern chase.

### Play-mode checklist

1. EditMode tests: `WakeWavePlannerTests`, `WakeFieldParityTests`, `FoamSprayParityTests` all pass.
2. Console is clean on entering Play: no compute shader compile error, `FoilLabWakeWave` loads from Resources, no RT warnings.
3. Realistic water, monohull at speed, top-down: a hollow V at about 20° each side, lace on the arms, turquoise centre, no
   white stripe or cone at the stern.
4. Low stern-chase camera into a low sun: the wake's crests visibly lift and bend the sun's path and sky reflection.
5. Catamaran and trimaran: each hull's V carries on and crosses its neighbours', with brighter foam at the crossing peaks.
6. Turn hard and run 60 s: no square edge to the wake, no waves bouncing back from the window edge.
7. Foiling (AC75, AC40, flying cat hull): the lifted hull leaves no new wake; struts and rudders leave thin lines.
8. Toggle to the web water look and back: the older wake still shows there, the new one comes back without a jump.
9. San Diego with F11: compare gpu ms with the wake on and off (expect well under 1 ms for 4 substeps at 512²).

## Hull wake diagnostics (Dec 15)

`EnvironmentView` → **Wake Diagnostics** (`WakeDiagnostics.cs`). Every gain starts at 1, which changes nothing; each scales one
source alone and leaves foam, bubbles, spray and the foil sources as they are, so a comparison changes one thing at a time.

| Switch | What it scales | Where |
|---|---|---|
| `bowMound` | BowMound's mound and trough height forcing in the wide wake | `WakeWavePlanner.BowMoundGain` |
| `acrossAccel` | the hull flanks' outward push alone (stamp widths and foam stay) | `WakeWavePlanner.AcrossAccelGain` |
| `localSource` | the local hull water's own height forcing (its foam source stays) | `_SourceGainDelta` in `FoilLabLocalFluid.compute` |
| `localComposite` | local height and slope shown on the water; `min(g, 1)` of the wide wake and bow ridge it replaces (0 = wide only) | `_FLLocalComposeDelta` in `WaterRealistic.shader` |
| `attachedRidge` | the analytic ridge at the bow (`FL_Bow`) | `_FLBowData` port / starboard heights |
| `physicsFeedback` | the wide wake height the boat's hydrostatics read back (0 = the boat ignores its wake) | `WakeWaveSimulator` readback scale |

The shader and compute values are sent as gain − 1, so a value never set reads as no change.

`log` writes a block to `Logs/wake.log` (and the Console) every `logEvery` seconds of sim time: the switches, the hull geometry
source (model tables or section law, `HullWaterlines.Enabled`), stamp counts, bow flow split, the local field's budget sample,
the wide snapshot's peak, trough and RMS, then per hull its wet flag, speed, Froude number, wet length, immersion, waterplane area
and volume, half-breadths and slam, and the wide wake's highest crest and deepest trough across the hull at 0.12 / 0.25 / 0.52 /
0.81 wet length and 0.5 / 1 / 2 lengths astern, in metres and as height over immersion. All heights on a line come from one GPU
snapshot, in raw simulated metres (before `heightScale`). The lines cross both hulls of a cat or a trimaran's floats.

Suggested passes (flat calm, no current, Corsair F27, fixed speed and heading, Wake comparison to clear between runs):
A all at 1 · C `localComposite` 0 and `localSource` 0 · D C plus `acrossAccel` 0 · E C plus `bowMound` 0 · F C plus both 0 ·
G `bowMound` and `acrossAccel` 0 with local on · H `physicsFeedback` 0 · J `HullWaterlines.Enabled` false (the old section law).

Not compiled or run in Unity yet.

## Hull displacement budget (Dec 15)

The wide wake's hull pushes now follow the water each hull displaces, not its beam.

- **Volume matches weight.** `FoilSim.MatchDisplacement` scales the emitter's section areas (model shape kept) so their
  volume equals this step's buoyancy, `Buoy / ρg`. Before, cutting the model at the physics hull's draft gave 0.45x to
  2.2x the real displacement (the 49er's wake hull held twice its 280 kg). Output only; handling is identical.
  `SimOutput.HullVolumeScale` is the factor (clamped 0.25-4).
- **Load.** `BowMound.DisplacementLoad` = head x widest immersed section / waterline length, with the head
  U² capped at 2gT (immersion), so a fast hull skimming the surface can't drive a full wake. `HullFx.SectionArea` carries the section.
- **Budget.** With `WakeWaveSimulator.displacementBudget` = 1 (default), the mound pair totals `BowMound.MoundPerLoad` x load
  and the six flank stamps total `WakeWavePlanner.FlankPerLoad` x load, in the old 1.25/0.65/0.35 station weights.
  The flank total is also divided by (half-beam / 0.17)^0.87: the field's far reply grows that way with the gap between
  the two sides' pushes (fitted on a CPU copy of the wave step, ±15%). 0 brings back the old laws exactly; a hull with no
  section data always keeps them.
- **Calibration.** Both constants keep the Hobie 14's far wake as it was (15-40 m astern, p99 of |height|, CPU copy of
  `FoilLabWakeWave.compute`, hulls held at speed):

| Boat | Fr 0.3 old → new | Fr 0.5 old → new | Fr 0.75 old → new |
|---|---|---|---|
| Hobie 14 | 0.3 → 0.3 cm | 2.1 → 2.1 cm | 2.4 → 2.2 cm |
| Hobie 16 | 0.5 → 0.3 | 2.9 → 1.7 | 3.5 → 2.5 |
| 49er | 1.4 → 0.4 | 6.9 → 2.4 | 6.0 → 1.4 |
| Corsair F27 | 4.8 → 2.0 | 8.8 → 4.3 | 7.9 → 3.5 |

  The F27 now makes about twice the Hobie 14's wake at Fr 0.5, about what wake height ∝ L·Fr²·∇/L³ predicts; before, it
  sat on the 0.38 m height clamp near the hull (16,000 clamped cell-steps a run) and the wide dinghies out-waked it.
- Not compiled or run in Unity yet. The wake log (`WakeDiagnostics.log`) prints the volume factor, buoyant volume, each
  hull's section area and load, and the budget setting.

## Local and wide fields share one height near a hull (Dec 15)

The 24 m local hull water and the 120 m wave wake are both driven by the hull's displaced volume. Before this change the water
added the local height everywhere in its window and cut the wide wake only along the bow run (bow + run + 3 m), so along the rest
of the hull and just behind the stern the two were summed.

- **Now:** one partition per place, `wide × (1 − e) + local × e` for heights and slopes. `e` is 1 from the stem to the wet stern
  inside the hull corridor, fades to 0 over a handover length behind the stern (half the wet length, 1.5 to 4 m), and is 0
  beyond it, where the wide wake carries the detached wake alone. `LocalWideHandover.Envelope` is the C# copy of
  `FL_LocalHullBlend`; `EnvironmentView` sends each wet hull's wet length and handover in `_FLHullSpan`.
- **Rollback / comparison:** Wake Diagnostics → `oldLocalOverlap` brings back the older sum without a code change.
- **Tests:** `LocalWideHandoverTests` (whole wet hull owned by the local field, wide alone past the handover, partition sums to 1,
  handover stays inside the local window's unsponged core, dry hull falls back to the bow corridor).

CPU copies of both grids (the container harness, Release build; flat water, speed held, 12 s, second half averaged), p99 height in
cm within 4 m of the main hull's centreline, at Froude 0.5. Columns: wide alone / local alone / old sum / new.

| Boat | Alongside (0.25 to 1 L) | Handover (L to L + H) | Behind (past L + H) |
|---|---|---|---|
| Hobie 14 | 30.1 / 6.5 / 18.3 / 6.5 | 16.3 / 4.2 / 15.4 / 12.2 | 10.1 / 0.7 / 10.0 / 10.1 |
| Hobie 16 | 21.4 / 4.0 / 11.8 / 4.0 | 10.9 / 3.2 / 12.1 / 6.7 | 7.1 / 1.0 / 6.8 / 7.1 |
| 49er | 15.3 / 7.1 / 16.1 / 6.7 | 7.5 / 4.6 / 10.6 / 7.2 | 7.6 / 1.3 / 7.7 / 7.6 |
| 18 ft skiff | 19.0 / 9.7 / 18.4 / 9.7 | 11.1 / 8.3 / 16.8 / 10.5 | 11.2 / 4.3 / 10.9 / 11.2 |
| Persico 69F | 10.3 / 5.1 / 8.9 / 5.1 | 5.8 / 8.9 / 12.2 / 8.0 | 5.7 / 5.4 / 5.8 / 5.7 |
| Corsair F27 | 28.8 / 11.5 / 22.9 / 11.5 | 13.2 / 10.9 / 23.2 / 11.4 | 11.6 / 2.9 / 11.1 / 11.6 |

"Alongside" includes water under the hull, which the hull hides. Small boats are nearly unchanged past the handover. At Froude
0.75 the local field (constant 0.8 m depth, wave speed 2.8 m/s) is larger than the wide wake behind fast boats (F27 behind the
stern: local 7.6, wide 3.7, old sum 11.0, new 3.7 cm), so fast boats lose that height over the handover.

Things to look at in Play mode (not compiled or run in Unity yet):
- A visible step or shrink across the handover behind a fast F27, Nacra 17 or Persico (toggle `oldLocalOverlap` to compare).
- Foil and rudder waves along a foiler's hull: the wide field carries them and is now replaced by the local water along the
  whole wet hull, not only the bow run.
- Spray landing rings in the local water that fall outside the hull corridor now show only as foam, not height.
- The slope blend ignores the gradient of `e` itself; with a 1.5 m minimum fade and cm-scale differences that term is about 0.02.

## White water grows with speed (Dec 15)

Grant's ask: "It doesn't disturb water when it's slow but when it's faster it's a lot of white water and foam."

- **Before:** hull foam followed speed directly (`min(U, 14) × Smooth(0.08, 0.48, Fr)`), so a hull at a slow walk already foamed
  and a fast hull foamed only a little more than at Froude 0.5. Wake crests foamed by sharpness alone, so small slow crests went white too.
- **Now:** white water follows the power a hull spends making waves that break (`WhiteWater.Power`): `(U / U_ref)³ × Breaking(Fr)`,
  with `U_ref` the speed at Froude 0.5 and `Breaking` rising from Froude 0.25 to 0.5. It is exactly the old amount at Froude 0.5,
  then levels off at up to 3× (`WhiteWater.Visible`) so a foiler never paints the whole window white.

| Froude | 0.25 | 0.3 | 0.4 | 0.5 | 0.65 | 0.8 | 1.0 |
|---|---|---|---|---|---|---|---|
| Hull white water vs old Fr 0.5 amount | 0 | 0.02 | 0.33 | 1 | 1.9 | 2.6 | 2.9 |

Where it lands:
- **Bow shoulder and flank stamps** (`WakeWavePlanner`): foam and bubbles follow the power above; the pushes (the wave itself) are untouched.
- **Stern wash** (new, `WakeWavePlanner`): one stamp per wet hull just behind the transom, foam plus extra bubbles (the churned turquoise),
  from Froude 0.3, full by 0.65, only for hulls with a wet exit section. No push. `wake.log` counts them as `stern=`.
- **Wake crests** (`FoilLabWakeWave.compute`): crest and arm foam weighted by crest height squared (wave energy), so low crests stay clear.
- **Bow compression foam in the local hull water** (`FoilLabLocalFluid.compute`, gain from `WhiteWater.LocalFoamGain`).
- **Stern foam trails** (`WaterUniformDriver`, wave wake only): fade in with the same power instead of from 0.4 m/s.

Switch: `WakeWaveSimulator.whiteWater` (0..1, default 1). 0 gives back the old foam everywhere, including both compute shaders and the trails.
The web look (old 64 m field) is unchanged. Tests: `WhiteWaterTests`.

Play-mode checklist (not compiled or run in Unity yet):
- Drift and slow reach (under about 2 m/s on a dinghy, 3 m/s on the F27): bow and wake should be nearly clear, only the turquoise trail.
- Froude 0.5 (F27 about 4.5 m/s): about the same foam as before. Slide `whiteWater` 0↔1 to compare.
- Fast reach or foiling takeoff: heavier shoulder foam, white along the tall wake arms, churned bubbly water right behind each stern fading to lace.
- Shader compile errors in either compute shader, and `wake.log` showing `white=` near 1 at Froude 0.5.

## Slow wake: Kelvin wavelets, lane and flecks (Dec 16)

For a displacement hull below about Froude 0.34 (a Hobie 16 up to ~4.5 kt) the wake is ripples, not foam, and its wavelengths
(2πU²/g: 4 cm at 0.5 kt, 1.5 m at 3 kt) are under the wave-equation wake's 23 cm texels. A separate layer draws it.

- `Runtime/Presentation/KelvinWakeView.cs` keeps the path each wet hull's bow has sailed (72 m / 45 s, drifting with the current)
  and draws it each frame as a ribbon into a float target (one 512² tile per hull over 96 m) holding track coordinates:
  metres since the bow passed, metres to the side, the direction of travel scaled by how wet the hull was.
  `Shaders/KelvinTrack.shader` is the raster pass.
- `Shaders/Include/FoilLabKelvin.hlsl` (`FL_Kelvin`, called from `WaterRealistic.shader`) evaluates per pixel, from those
  coordinates: the stationary-phase Kelvin pattern from the bow and the stern of every hull (diverging wavelets, faint
  transverse waves from Froude 0.12), the lane behind each stern (ambient ripples calmed a little, a slow boil, a greener
  body colour), a short bubble smear and churn at the transom, and sparse clumped foam flecks along the arms. Nothing is
  stored, so it is sharp at any zoom, bends through turns and the hulls' fans cross.
- Which wavelets show: a band about 0.45 m long (log-normal in wavenumber around `max(1.5 k0, 14 rad/m)`), in short
  packets with peaked crests. A slender hull makes waves a few beams long whatever its speed, so at 4 kt the band sits
  12-16° off the track, inside the 19.5° line, and at 1-2 kt it is the cusp itself. The 1.8 m waves on the cusp line at 4 kt
  are left faint on purpose: weighted up they drew smooth humps with oval sun glints from overhead and mirrored the haze
  as pale flat patches from the helm. The same goes for the transverse waves and for calming the lane too far.
- Overhead the mirror shows almost nothing, so each wavelet face tilted toward the sun also brightens the water's body
  colour (`BodyContrast`).
- Speed response: no wavelets under ~0.4 kt (no gravity wave is that slow), only a faint lane; wavelength grows with U²;
  flecks and churn from ~1.5 kt, full at 4 kt; wavelets drop to 45% between Froude 0.42 and 0.8 as the wave wake takes over.
- `FL_KelvinWhiteWater` switches the wave-equation wake's foam, bubbles and crest tint off below Froude 0.34 (back by 0.5):
  they drew white splats and teal bands beside a 4 kt boat. Its height and slope are unchanged. `SlowWhiteWater` = 1 restores them.

Tunables (fields on `KelvinWakeView`; `EnvironmentView._kelvin`): `WaveletSlope` 0.32, `LifeSeconds` 6, `Transverse` 0.15,
`MinWavelength` 0.12 m, `BodyContrast` 0.40, `Lane` 1, `Flecks` 1, `SternChurn` 1, `SlowWhiteWater` 0.

Capture: FoilLab > LookDev > Catamaran wake - Slow sweep (0.5, 1, 2, 3, 4 kt). Checked in the editor on the Hobie 16 in the
light-air sea, overhead and from the helm (1, 2, 3, 4 kt in `Temp/LookDevSailing/20261216_045449` and `_050216`; 0.5 kt
not looked at since the retune). The light-air presets also set the water's tints (`LookDevSailingRig.LightAirDeep` 0.012,
0.14, 0.125 and `LightAirShallow` 0.14, 0.62, 0.50, turbidity 1.3): the default Tropical style's deep tint rendered navy
against the references' dark teal. No venue profile was changed.

Capture cautions: the first play session after the editor starts shows a second, mastless Hobie (orange trampoline) near
the start point, so discard that sweep (cause not found; not the wake). The editor leaks VRAM across play sessions
(5.9 GB after four), so restart it every four sweeps. A script edit by anyone while a sweep plays reloads the domain and
ends it early. Not checked: turns, other boats, a player build (add `Hidden/FoilLab/KelvinTrack`
with FoilLab > Release > Refresh shader references first).
