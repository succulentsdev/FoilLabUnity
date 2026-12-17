# Wake overhaul plan: physics, grid and white water

Revision 2, 2026-12-16. Supersedes the proposal of the same morning and `WAKE_OVERHAUL_NEXT_SESSION_PROMPT.md`.
Reference photos: `Docs/Reference/hobie16_wake_references/` (slow, medium, high speed).

## 1. Status

Built and checked offline (no editor, nothing committed):

| Piece | File | State |
|---|---|---|
| CPU reference solver and footprint | `Assets/FoilLab/Runtime/Sim/Waves/WakeSpectralReference.cs` (`WakeSpectralReference`) | Compiles; all numeric checks pass (section 4) |
| White-water laws and look constants | same file (`WakeWhiteWater`) | Compiles; hand values checked. The look itself is untested |
| GPU solver | `Assets/FoilLab/Resources/FoilLabWakeSpectral.compute` (kernels Pre, FftPass, Advance, Post, Foam, Half) | All six kernels compile with fxc (`check-hlsl`). Never run on a GPU |
| EditMode tests | `Assets/FoilLab/Tests/EditMode/WakeSpectralReferenceTests.cs` | 11 pass offline under `run-tests.ps1` (12 s); not yet run in Unity |
| Offline tooling | `Tools/OfflineCheck/`: `check-cs.ps1 -ExtraFiles`, `run-tests.ps1` + `NUnitLite.cs`, `check-wakemath.ps1` + `WakeMathCheck.cs` | Working |
| A. Driver and switch | `Runtime/Presentation/WakeSpectralField.cs` (new), `WakeWaveSimulator.cs` (`WakeSolver solver`, `StepSpectral`), `Editor/WakeSolverMenu.cs` (new) | Compiles; uniforms and the 45/40-dispatch order reviewed against the compute and `WakeSpectralReference.Step`. Never run |
| B. Sources | `Runtime/Presentation/WakeSpectralSources.cs` (new; Unity-free core `WakeSpectralSourcesCore`), `Tests/EditMode/WakeSpectralSourcesTests.cs` | Compiles; 8 tests pass offline. The Unity wrapper is not tested |
| C. Shader switch | `Shaders/Include/FoilLabWakeLayers.hlsl` (new); gated lines in `WaterRealistic.shader`, `FoilLabKelvin.hlsl`, `FoilLabWake.hlsl`; `harness_wake.hlsl` | Harness compiles; each edit reviewed to reduce to the original with both globals 0. `WaterRealistic.shader` itself not compiled (ShaderLab) |
| D. Parity test | `Tests/EditMode/WakeSpectralParityTests.cs` (N 256, 30 m, 20 uneven frames, with and without a strut point) | Compiles; runs in the editor only |
| E. Capture | `Editor/LookDevSailingCapture.cs` (refuses while compiling or failed; speed sweep 3/6/9/13/16 kt), `LookDevSailingRig.cs` (stops on assembly reload) | Compiles |

Packages A to E built 2026-12-16, checked offline, not committed. Everything is behind the switch: `solver = Legacy` (default), `_FLPhysicalWake = 0`, `_WakeLayerDebug = 0` leave today's look and physics as they were.

Still open:
- `EnvironmentView.cs:694` now passes `runner.Sim` (`_waveSim.Step(d, runner.Sim)`), so Spectral gets strut points and rudder and transom blobs. The blades are placed from `sim.Out`'s pose, while the hulls use the interpolated Unity pose; the two can differ by up to one physics step. If that shows, pass the driver's pose through `WakeSpectralSources`' `in RenderWaterPose` overload.
- In Spectral, `WakeWaveSimulator.Height` / `.Foam` still return the legacy textures (nothing reads them; the globals are right), and `WakeDiagnosticsLog` still prints the legacy planner's stamp counts.
- Layer gating 1 and 2 covers the spectral field read only, not the old `uWakeOn` branch.
- Section 8 still applies in full: no GPU run yet. The parity test is the gate.

## 2. What changed from the first design, and why

Each row was either measured on the CPU reference or follows from a line of arithmetic given here.

| # | First design | Now | Why |
|---|---|---|---|
| 1 | Force by `phi -= g D dt`, then step the free waves | Step `H = eta + D` and `phi` together as a free oscillator; store `eta = H - D` | The first is a first-order split: its error grows with `omega dt` (0.5 for the shortest waves at 30 fps) and the dent under a still hull is only roughly cancelled. The second is exact for a footprint held for the frame, and `H` is the compensated height the design wanted anyway. A hull at rest gives `H = 0` to the last bit |
| 2 | Footprint taken where the boat is drawn | Waves forced by the footprint at the boat's mid-frame place; the footprint added back for `H` at its end-of-frame place | A held footprint leads the real one by half a frame. Measured at 9 kt, 120 Hz against 20 Hz: wake differs 12 % without this, 1.0 % with it |
| 3 | Second FFT channel carries `u_x, u_z` | It carries the vertical velocity `w = kappa phi` and acceleration `a = -g kappa H` | The breaking test needs `a`. The first design got it by differencing `eta` twice in time, which is noisy with uneven frames and needs a previous-height texture carried and shifted. This way it is exact and free. `u` is `grad phi`, available from neighbouring texels if ever wanted |
| 4 | State `(eta, phi, w)` plus previous `eta`; separate shift kernels | State `(eta, phi, w, a)`, one texture; the Pre kernel reads it at `p + shift` | Two fewer textures, three fewer dispatches |
| 5 | Foam advected semi-Lagrangian by `u` | Foam stays where it was laid; the window moves in whole texels so nothing is resampled | Bilinear resampling diffuses by up to `dx^2 / (8 dt)` = 0.10 m²/s on the 1024 grid at 60 fps, more than the physical spreading constant (0.08). Wave orbital motion only moves foam about one wave height back and forth |
| 6 | Damping `exp(-2 nu k^2 dt)` | Filter `exp(-(dt / 0.5 s) (k / kNyquist)^4)` | With `k^2` a 1 m wave loses 5 % a second on the 1024 grid and 20 % on the 512 grid, so the two quality levels would show different wakes. With `k^4`: 0.6 % and 10 % |
| 7 | Keep the mean of `eta` | Zero the mean of `H` every frame | Nothing restores a mean (`omega = 0`), and the sponge and the window shift both feed it. Measured mean stays under 1e-7 m. The true mean of `eta` over the window is minus the hull volume over the window area, 14 micrometres |
| 8 | Sponge multiplies by a fixed factor per frame | Sponge is a rate: `exp(-4/s x dt x s^2)`, `s` rising from 0 to 1 across the outer 12 % | Frame-rate independent. The FFT is periodic: the sponge is what stops a wave that leaves one side re-entering on the other |
| 9 | Nothing at start-up | After a clear the first frame starts settled (`eta = -D`) | Otherwise every reset drops the hull into flat water: measured, a 14 cm mound that leaves as a ring |
| 10 | Check 19.5° at 9 kt | Check 19.5° on a low-Froude case; print the Hobie's own angle | The Hobie at 9 kt is at length Froude 0.67, where the largest waves sit inside the Kelvin line. See section 4 |
| 11 | Footprint ends at the last station | Quartic caps one half-width long at the first and last wet stations | A transom's footprint otherwise ends in a 14 cm step, which a spectral solver turns into ringing. Footprint volume is within -1.3 / +0.9 % of the hull's at any place and heading |
| 12 | Read back the height at grid size | `Half` kernel: physics reads a 2x2 mean, 512 x 512 at 23 cm | Same readback size and contract as today (`WakeSurface(512)`); 1024² floats would be 4 MB per readback |
| 13 | Separate constants for breaking foam and blade foam; transom from `WhiteWater.Power` | Every source is first J/m² of dissipated energy; one constant turns that into foam. Transom from the hydrostatic law | `WhiteWater.Power` is a ratio to the same hull at Froude 0.5, not watts. One energy scale means the rudder, transom and breaking crests keep their real proportions at every speed |
| 14 | Rudder ventilates above depth Froude 2 | Smooth onset from 1.0 to 2.5 | A threshold at 2.0 switches the Hobie rudder's white water on and off around 8.2 kt |
| 15 | Explicit diffusion, "check stability" | Face-averaged (conservative) diffusion with the diffusion number clamped to 0.2 | Limit is 0.25. At full agitation: 0.097 (1024 grid, 60 fps), 0.19 (1024, 30 fps), 0.024 (512, 60 fps) |
| 16 | Analytic Kelvin wavelets fade out between `lambda0` = 3 and 6 texels | Fade between 6 and 12 texels (1024 grid: 2.0 to 2.9 kt; 512 grid: 2.9 to 4.1 kt) | Arm waves are 2/3 of `lambda0`: at 6 texels they are 4 texels long, where the footprint's 3-texel minimum width and the filter have already taken most of them. Not measured; revisit in captures |
| 17 | Deep water only | `kappa = k tanh(k h)`, depth a parameter, deep by default | One `tanh` per wavenumber. Shallow venues get the right (wider, slower) wake |
| 18 | External `AddImpulse` users mapped to a footprint | Not supported in Spectral mode | There are no callers in the tree (grep). The queue is ignored; Legacy keeps it |
| 19 | Nothing limits a wave's steepness (the first design dropped the old ±0.38 m clamp and added nothing) | Where a crest breaks, its height and potential lose energy at the rate the foam law says: 75 % a period | Linear waves never break, so a fast hull's short waves pile up. Measured on the Hobie at 16 kt: crests at 0.87 g downward 10 to 40 m back without it, 0.66 g with it. The same number sets the foam, so foam appears where the wave is being worn down |

Kept as designed: the Stockham FFT index formula (checked against a naive DFT), one complex FFT for both real fields, the footprint
profile `(1 - (y/w)^2)^2` with `w = max(half-beam, 1.5 dx)` and peak `15 A / (16 w)`, the appendage volume law, the single switch, default off.

## 3. The design as built

### 3.1 Wave field
Linear waves under a pressure footprint `D(x, z)` in metres of equivalent draft (`p / rho = g D`):

    d(eta)/dt = kappa phi          kappa = |k| tanh(|k| h), = |k| in deep water
    d(phi)/dt = -g (eta + D)       phi in m²/s

With `H = eta + D`, per wavenumber, `omega = sqrt(g kappa)`:

    H'   = H cos(omega dt) + (kappa / omega) phi sin(omega dt)
    phi' = phi cos(omega dt) - (g / omega) H sin(omega dt)
    w    = kappa phi'        a = -g kappa H'

Units: `D`, `eta`, `H` in m; `phi` in m²/s; `w` in m/s; `a` in m/s².

One frame, 45 dispatches at N = 1024 (40 at 512), no substeps, any `dt`:

1. **Pre.** Read last frame's `(eta, phi)` at `p + shift` (0 outside). Raster the footprint twice: `D_end` at the texel, `D_mid` at the texel plus half the boat's move. Write `Z = (eta + D_mid) + i phi`. Store `(D_mid, D_end)`.
2. **FftPass** forward: log2 N passes along x, then along z. For output index `i`: `q = i / 2m`, `j = i % 2m`, `e = q m + (j % m)`, `o = e + N/2`, `out[i] = in[e] + exp(-2 pi i j / 2m) in[o]`.
3. **Advance.** `H^ = (Z(k) + conj Z(-k)) / 2`, `phi^ = (Z(k) - conj Z(-k)) / 2i`, with `Z(-k)` at index `((N - ix) % N, (N - iy) % N)`. Rotate, filter. Zero `k = 0` and the Nyquist row and column. Write `xy = H' + i phi'`, `zw = w^ + i a^`.
4. **FftPass** inverse (plus sign).
5. **Post.** Divide by N², sponge, breaking loss (`H` and `phi` times `WakeWhiteWater.BreakingKeep`), `eta = H - D_mid`, store `(eta, phi, w, a)`, publish `H_out = eta + D_end` clamped to ±2 m.
6. **Foam** (3.3). 7. **Half** when N = 1024.

Grid: 1024² over 120 m on desktop (11.7 cm), 512² on small devices. Textures at 1024²: state and two FFT targets RGBAFloat (48 MB), draft RGFloat (8 MB), height RFloat (4 MB), half height (1 MB), two foam ARGBHalf (16 MB): 77 MB. At 512²: 19 MB.

Removed in Spectral mode: the boat-tied wave speed, the spring, the ±0.38 m clamp, the 90 Hz substeps, every gain.

### 3.2 Sources
- **Hulls.** `WakeSpectralReference.BuildHullSegments` turns each hull's 33 `HullSection`s (`WaterUniformDriver.RenderHullSections`) into footprint segments. A hull flown clear has zero area at every station and writes none.
- **Rudders and boards.** `AppendageVolume(chord, thickness, depth, U) = chord x thickness x (1 - exp(-k0 d)) / k0`, `k0 = g / U²`, as a Gaussian of 1.25 texels. Hobie rudder at 9 kt: 0.0027 m³ against 0.106 m³ per hull. Its waves are small; its visible wake is white water.
- Thickness is not in `FoilSegment`; use 12 % of chord.

### 3.3 White water (one state; R foam, G bubbles, B youth, A agitation, as the legacy field)
Everything that whitens the water is first energy dissipated per square metre, J/m².
- **Breaking crests** (in the Foam kernel): where `H > 0` and `-a > 0.3 g`, strength `smoothstep(0.3 g, 0.5 g, -a)`. For one wave `-a / g` is its steepness. Power per area `= strength x 0.75 x rho g H² x omega / 2 pi` with `omega = min(sqrt(-a / H), sqrt(g pi / dx))`: the crest's energy, its local frequency (never above what the grid carries), 75 % lost per period (Duncan's steady breaker, `b = 0.03`). The Post kernel takes the same energy out of the wave. Nothing breaks under the hull (`D_end > 1 cm`).
- **Blades.** Power `= 1/2 rho 0.5 (thickness x depth) U³ x ventilation`. Band half-width `= (0.5 U)² sin 50° sin 30° / g`, not under 0.06 m or 1.5 dx.
- **Transoms.** Power `= 1/2 rho g T² (2b) (2/3) U`. Dry share `smoothstep(2, 3, U / sqrt(g T))`: the dry share lays foam, all of it lays bubbles and agitation.
- **Hull friction wake.** Power `= 1/2 rho Cf S U^3` (ITTC-57, S from the wet stations' girth x spacing), band half-width the widest wet half-beam (at least 1.5 dx); no foam, bubbles and agitation times `HullWakeShare`.
- Blades and transoms reach the kernel as deposit blobs: quartic along and across, centre gain `WakeWhiteWater.BlobCentreEnergy`. A point the trail passes collects `P / (U x 2 half-width)` on average.
- **Near hull.** Where `_FLLocalState` covers a texel, `foam = max(foam, local.a x LocalHandoff)`. The local solver is read, not edited.
- **Spreading.** Diffusivity `0.08 m²/s x agitation`, agitation decaying in 3.0 s.
- Foam does not move with the waves (table row 5).

### 3.4 Shader, behind `_FLPhysicalWake` (0 by default)
`_WakeHeightTex`, `_WakeFoamTex`, `_WakeGridParams` and `_WakeHeightScale` keep their meaning, so `WaterRealistic.shader` reads the new field unchanged. With the switch on: ignore the wake mask's foam and bubbles; ignore Kelvin churn and the analytic rudder block; `FL_KelvinWhiteWater()` returns 1; keep the Kelvin lane, flecks and slick under the fade of row 16; keep the strand renderer.
Physical-mode look helpers and constants: `FoilLabWakeLayers.hlsl` (see `WAKE_LOOK_FIX_PLAN.md`).

## 4. What the checks measured

`powershell -File Tools\OfflineCheck\check-wakemath.ps1` (CPU reference, float, the GPU's index formulas).

| Check | Result |
|---|---|
| Forward FFT against a naive DFT, 32², both channels | max error 1.7e-7 of the largest term (limit 1e-4) |
| Inverse of forward, 1024² | max error 8.9e-7 on values of order 1 |
| Single modes (5.0 m, 1.74 m, 0.75 m; 5.0 m in 0.5 m of water), uneven frames | period within 0.00 % of `2 pi / sqrt(g kappa)`; amplitude loss matches the filter within 0.3 % |
| Breaking loss on a single 0.94 m wave | steepness 0.6 falls to 78 % of its height in 4 s; the same wave at steepness 0.07 keeps over 95 % |
| Mean height | 0 to 1e-7 m in every run |
| Footprint volume over 24 places and headings | 0.987 to 1.009 of the hull's volume (1024 grid), 0.988 to 1.002 (512) |
| Hull at rest, started settled | height exactly 0: no dent, no splash |
| Hull dropped into flat water | first frame 14.1 cm; 35 to 40 s later 0.01 cm (0.1 % of the draft) |
| Kelvin wake, one 5 m hull at 2.5 m/s (Froude 0.36), 30 and 60 fps | transverse wavelength 4.010 m against 4.003 m (+0.2 %); largest waves along 19.6° (Kelvin 19.47°) |
| 120 s at 9 kt, frames from 1/144 to 1/20 s | bounded: largest height 9.6 cm, the same in the last 20 s as in seconds 20 to 40 |
| Frame-rate independence, 120 Hz against 20 Hz at 9 kt | 1.0 % (12 % without the mid-frame footprint) |

The Hobie 16 on the reference: two 4.9 m hulls 2.3 m apart, 0.106 m³ each, rudders, 120 m window, 30 fps.

| | 5 kt, 1024 | 9 kt, 1024 | 9 kt, 512 | 16 kt, 1024 |
|---|---|---|---|---|
| Length Froude number | 0.37 | 0.67 | 0.67 | 1.19 |
| Transverse wavelength, measured / `2 pi U² / g` | 4.24 / 4.24 m | 13.78 / 13.73 m | 13.74 / 13.73 m | 43 m: under two fit in the window |
| Line of the largest waves | 19.5° | 10.7° | 11.0° | 7.9° |
| Outer half-height edge of the wake | 18.8° | 18.5° | 18.7° | 14.7° |
| Height beside the hulls | 3.9 cm | 5.4 cm | 4.2 cm | 11.0 cm |
| Height 0 to 3 m behind the sterns | 5.2 cm | 8.1 cm | 7.4 cm | 9.4 cm |
| Height 10 to 40 m back | 2.3 cm | 5.0 cm | 4.4 cm | 10.6 cm |
| Steepest slope 10 to 40 m back | 0.06 | 0.15 | 0.07 | 0.48 |
| Crest downward acceleration beside the hulls | 0.20 g | 0.32 g | 0.12 g | 0.51 g |
| The same, 0 to 3 m behind the sterns | 0.36 g | 0.45 g | 0.14 g | 0.80 g |
| The same, 10 to 40 m back | 0.09 g | 0.19 g | 0.10 g | 0.66 g |
| Surface breaking (over 0.3 g) | 0.01 m² | 0.06 m² | none | 7.6 m², 253 W |
| Wave drag from the wake's energy, both hulls | 13 N | 51 N | 44 N | 49 N |

Reading these:
- **Angle.** At 5 kt the wake is the classic Kelvin wedge. At 9 kt the largest waves lie along 10.7° with the outer edge still near 19°, and at 16 kt along 7.9°: a fast boat's narrower wake comes out of the solver with no tuning. The first design's check of 19.5° ± 1.5° at 9 kt would have failed on a correct solver.
- **Does the surface reach the 0.3 g breaking onset at 9 kt?** On the 1024 grid, yes but barely: 0.45 g just behind the sterns, 0.32 g beside the hulls, over 0.06 m² in all. On the 512 grid, no (0.14 g): the short steep waves that break are under its resolution. So at 9 kt almost none of the white water comes from the wide field's breaking; it comes from the rudders, the transoms and the near-hull solver's handoff. Field breaking only matters from about 13 kt up.
- **16 kt.** Without a breaking loss the far wake reached 0.87 g, steeper than water can stand. With it (row 19) 0.66 g and a slope of 0.48, and the wave drag falls from 66 N to 49 N. The loss is a rate (31 % of amplitude a period at full strength), not a hard limit: a wave of steepness 0.6 settles near 0.47. A Hobie at 16 kt has usually flown a hull, which removes that hull's footprint.
- **Size.** 5 cm of wake at 9 kt and about 50 N of wave drag for the pair are plausible for a Hobie 16. There is no gain anywhere: the only input is the displaced volume.

White-water hand values (Hobie 16; rudder 0.03 m thick, 0.45 m deep; transom half-beam 0.08 m, draft 0.15 m):

| Speed | Rudder ventilation | Rudder power | Spray band | Rudder trail foam | Transom dry | Transom foam |
|---|---|---|---|---|---|---|
| 3 kt | 0 | 0 W | ±0.02 m | 0 | 0 | 0 |
| 6 kt | 0.23 | 23 W | ±0.09 m | 0.48 | 0.57 | 0.27 |
| 9 kt | 0.90 | 301 W | ±0.21 m | 1.86 | 1.00 | 0.47 |
| 13 kt | 1.00 | 1009 W | ±0.44 m | 2.07 | 1.00 | 0.47 |
| 16 kt | 1.00 | 1882 W | ±0.66 m | 2.07 | 1.00 | 0.47 |

Foam 1 is full cover; the channel holds up to 2. Trail half-width at 9 kt from the spreading law (an upper bound, agitation 1): 0.75 m at 5 m back, 0.97 m at 15 m, 1.02 m at 30 m; the hulls are 1.15 m off the centreline, so the two trails touch about three lengths back. Foam left: 76 % at 5 m, 44 % at 15 m, 20 % at 30 m.

## 5. Look constants

All in `WakeWhiteWater` (C#); the compute receives them as uniforms. Nothing else in the physical wake is tunable.

| Constant | Value | Sets |
|---|---|---|
| `FoamPerJoule` | 0.012 per J/m² | how white any source is |
| `BubblesPerJoule` | 0.02 | the pale lane |
| `AgitationPerJoule` | 0.02 | how readily a trail spreads |
| `FoamLife`, `BubbleLife`, `YouthLife`, `AgitationLife` | 4.0, 2.5, 4.0, 3.0 s | fade times (medium photo: lace to about 6 s, bubbles 2 to 3 s) |
| `SpreadDiffusivity` | 0.08 m²/s | where the two hulls' trails merge |
| `BreakingLossPerPeriod` | 0.75 | foam from breaking crests, and how fast a breaking wave is worn down (known to a factor of two) |
| `YouthRate` | 0.5 foam/s | what counts as fresh foam |
| `LocalHandoff` | 1.0 | near-hull solver's foam into the trail |
| `HullWakeShare` | 0.25 | how stirred and pale each hull's lane is |

Physical constants, not for tuning: breaking onset 0.3 g to 0.5 g, blade drag 0.5, ventilation Froude 1.0 to 2.5, transom dry Froude 2 to 3, spray launch 0.5 U at 25° up and 30° out, solver filter 0.5 s, sponge 12 % at 4 /s.

## 6. Work packages for the implementing agents

Rules for every package: work in `C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp` only; no Unity editor, no Unity MCP, no captures; do not commit or push; touch only the files named; other sessions have uncommitted edits in this tree, so change only the lines needed in shared files and never edit `LocalHullFluid.cs` or `FoilLabLocalFluid.compute`. Do not change the math in `WakeSpectralReference.cs` or `FoilLabWakeSpectral.compute`; if they disagree with each other or with this plan, stop and report. Check with the commands given; all must be clean before reporting.

Extra-files string used below (one line):
`$X = "FoilLab.Sim=Assets\FoilLab\Runtime\Sim\Waves\WakeSpectralReference.cs,FoilLab.Tests.EditMode=Assets\FoilLab\Tests\EditMode\WakeSpectralReferenceTests.cs"`; append each new file as `<Project>=<path>`.

### A. Driver: `WakeSpectralField` and the solver switch (opus; the largest package)
New file `Assets/FoilLab/Runtime/Presentation/WakeSpectralField.cs`: a plain class (not a MonoBehaviour) that owns the render textures, buffers and the command buffer for `FoilLabWakeSpectral.compute`, mirroring `WakeSpectralReference.Step` dispatch for dispatch.
- `Init(int n, double window, ComputeShader cs)`, `Step(in Frame f)`, `Clear()`, `Release()`, and properties `Height`, `HalfHeight` (null at 512), `Foam`, `State`, `OriginX/Z`, `Dx`, `N`.
- Window origin in whole texels, exactly as `WakeWavePlanner.Plan` computes it (centre a quarter behind the boat, surface current carried as whole-texel drift, clear on a jump of more than N/2). Reuse that code by moving nothing: copy the dozen lines.
- Uniforms: every name in the compute. `_FootBounds` from `WakeSpectralReference.Bounds`. `_Lead.xy` = half the boat's move this frame in texels (from the window centre's motion; zero on the first frame and after a teleport). `_Shift.z = 1` on the first frame after a clear. `_Decay` = `exp(-dt / life)` for foam, bubbles, youth, agitation. `_Rates` = `(FoamPerJoule, BubblesPerJoule, AgitationPerJoule, SpreadDiffusivity dt / dx²)`. `_Break` = `(0.3 g, 0.5 g, BreakingLossPerPeriod rho g / 2 pi, 0.2)`. `_BreakLoss` = `(0.3 g, 0.5 g, 0.5 BreakingLossPerPeriod dt / 2 pi, WakeWhiteWater.MaxOmega(dx))`, set for both Post and Foam. `_YouthRate` = `YouthRate`. `_LocalHandoff` = `LocalHandoff`. `_Origin.xy` = window corner in metres. `_FilterDt = dt / 0.5`. `_SpongeDt = 4 dt`, `_Sponge = 0.12 N`, `_Clamp = 2`. `_LocalState` / `_LocalGrid` from `Shader.GetGlobalTexture` / `GetGlobalVector` of `_FLLocalState` / `_FLLocalGrid` (zero vector when unset). `dt` clamped to 1/15 s.
- FFT: two RGBAFloat targets ping-ponged; `_M` = 1, 2 ... N/2 with `_Columns` 0 then 1; `_Sign` -1 forward, +1 inverse. A 2D transform is 2 log2 N passes, always even, so it ends in the target it started in: forward A to A, Advance A to B, inverse B to B, Post reads B.
- Formats: state and FFT `ARGBFloat`, draft `RGFloat`, height and half height `RFloat`, foam `ARGBHalf`; all `enableRandomWrite`, bilinear, clamp. `Supported` is false if any format or kernel is missing.

Edit `Assets/FoilLab/Runtime/Presentation/WakeWaveSimulator.cs` (minimal): add `public enum WakeSolver { Legacy, Spectral }` and `public WakeSolver solver`; at `Init`, if the environment variable `FOILLAB_PHYSICAL_WAKE` is `1` choose Spectral; load `Resources.Load<ComputeShader>("FoilLabWakeSpectral")` inside this class; in `Step`, when Spectral and supported, build sources (package B), step the field, publish its `Height` and `Foam` under the existing global names with `_WakeGridParams` from the field, set `Shader.SetGlobalFloat("_FLPhysicalWake", 1)`, and read back `HalfHeight ?? Height` into a `WakeSurface` sized to that texture with its texel size. In Legacy set `_FLPhysicalWake` to 0 and leave every existing line as it is. Switching solver at run time clears both. `AddImpulse` returns false in Spectral.

New file `Assets/FoilLab/Editor/WakeSolverMenu.cs`: menu `FoilLab/Wake/Physical wake` with a check mark, toggling `solver` on the live `WakeWaveSimulator` and an `EditorPrefs` key read at `Init` in the editor.

Done when: `check-cs` clean on FoilLab.Runtime and FoilLab.Editor with the new files in `-ExtraFiles`; `check-hlsl` on the compute still clean; with `solver = Legacy` no existing behaviour changes (diff shows only additions and one branch).

### B. Sources: `WakeSpectralSources` (sonnet)
New file `Assets/FoilLab/Runtime/Presentation/WakeSpectralSources.cs`, plain static C#:
- `BuildFootprint(WaterUniformDriver d, FoilSim sim, double dx, long ox, long oz, Span<WakeFootprintSegment>, Span<WakeFootprintPoint>, out int segments, out int points)`: `BuildHullSegments` per hull over `d.RenderHullSections` (`FoilSim.MaxHullEmitters` x `FoilSim.SectionCount`); one point per immersed strut segment of `sim.RudderSegments` and `sim.MainSegments` (`Kind == Strut`, not `Elevator`) with `AppendageVolume(Chord, 0.12 Chord, immersed depth, speed)`. Capacity: 3 x 34 segments, 16 points.
- `BuildBlobs(...)`: per immersed rudder or board blade, `BladePower`, `SprayHalfWidth` (not under 0.06 m), a blob centred half a frame's move behind the blade, half-length `max(U dt, 1.5 dx)`, with foam = `FoamPerJoule x BlobCentreEnergy`, bubbles and agitation likewise. Per wet hull, a transom blob from the last wet station: half-beam its `HalfBeam`, draft `Area / (1.4 HalfBeam)`, `TransomPower`, half-width `max(HalfBeam, 1.5 dx)`, foam scaled by `TransomDry`. Capacity 16 blobs.
- Speeds from `HullSection.Surge` / `Sway` or the driver's per-hull speed; a hull under 0.3 m/s lays nothing.
- Pack into the `float4` layouts the compute documents.

New test file `Assets/FoilLab/Tests/EditMode/WakeSpectralSourcesTests.cs`: a flown hull gives no segments and no transom blob; segment count and total footprint volume for a synthetic hull; blob energy for a rudder at 9 kt equals `BladePower x dt` when integrated (`(16/15)² x half-length x half-width x centre`).

Done when: `check-cs` clean on FoilLab.Runtime and FoilLab.Tests.EditMode. Read `WaterUniformDriver.cs:655-700` (BuildPiercings) and `:750-770` first for how depth and relative velocity are found; do not edit that file.

### C. Shader switch and layer debug (sonnet)
New include `Assets/FoilLab/Shaders/Include/FoilLabWakeLayers.hlsl`: `float _FLPhysicalWake; int _WakeLayerDebug;` and two functions, `FL_WakeLayerKeep(int layer)` (1 when the debug switch is 0 or equals `layer`) and `FL_PhysicalWake()`. Layers: 1 field foam, 2 field bubbles, 3 mask foam, 4 mask bubbles, 5 Kelvin foam, 6 Kelvin lane, 7 bow breaker, 8 hull froth, 9 contacts, 10 whitecaps, 11 rudder.
Edit `WaterRealistic.shader`, `FoilLabKelvin.hlsl`, `FoilLabWake.hlsl` only where a layer is produced: multiply it by its keep; with `FL_PhysicalWake()` zero the mask foam and bubbles, Kelvin churn and the rudder block, make `FL_KelvinWhiteWater()` return 1, and fade the Kelvin wavelets by `1 - smoothstep(6 texel, 12 texel, 2 pi U² / g)` with the texel from `_WakeGridParams.w`. Add the include and one call of each function to `Tools/OfflineCheck/harness_wake.hlsl`.
Done when: `check-hlsl -File Tools\OfflineCheck\harness_wake.hlsl` is clean and, with both globals 0, every edited expression reduces to what it was (state this line by line in the report).

### D. Parity and integration tests (sonnet; after A)
New file `Assets/FoilLab/Tests/EditMode/WakeSpectralParityTests.cs` (runs in Unity only): for N = 256 over 30 m, step `WakeSpectralField` and `WakeSpectralReference` through the same 20 frames of a towed synthetic hull with uneven `dt`, read back state and height, assert max difference under 1e-4 m (height), 1e-3 (phi, w), 2e-2 (a). `Assert.Ignore` when compute shaders are unsupported. Also: Legacy mode still publishes the same globals as before (extend `WakeDiagnosticsTests` only if needed).
Done when: `check-cs` clean on FoilLab.Tests.EditMode.

### E. Capture hardening and speed sweep (sonnet or haiku; independent)
`Assets/FoilLab/Editor/LookDevSailingCapture.cs`: refuse to start while `EditorApplication.isCompiling` or `EditorUtility.scriptCompilationFailed`, with a logged reason; add menu entries that run the same heading and sea at 3, 6, 9, 13 and 16 kt by setting `FOILLAB_LOOKDEV_SPEED`. `LookDevSailingRig.cs`: log and stop cleanly on `AssemblyReloadEvents.beforeAssemblyReload`.
Done when: `check-cs` clean on FoilLab.Runtime and FoilLab.Editor.

Order: A, B, C and E can run in parallel (no shared files; B's types come from the existing reference file). D follows A. After all five, one reviewer runs every check in section 7.

## 7. Checks to run after implementation

    powershell -File Tools\OfflineCheck\check-wakemath.ps1 -Quick
    powershell -File Tools\OfflineCheck\run-tests.ps1 -Tests Assets\FoilLab\Tests\EditMode\WakeSpectralReferenceTests.cs
    powershell -File Tools\OfflineCheck\check-cs.ps1 -Project FoilLab.Tests.EditMode -ExtraFiles $X      (also FoilLab.Runtime, FoilLab.Editor)
    powershell -File Tools\OfflineCheck\check-hlsl.ps1 -File Assets\FoilLab\Resources\FoilLabWakeSpectral.compute
    powershell -File Tools\OfflineCheck\check-hlsl.ps1 -File Tools\OfflineCheck\harness_wake.hlsl

Then, in the editor (Grant's call when): run the EditMode tests including the parity test; turn the wake on with `FOILLAB_PHYSICAL_WAKE=1` or the menu `FoilLab/Wake/Physical wake`; capture the speed sweep, one change per capture, against the three photo sets; measure GPU time of the 45 dispatches.

## 8. Untested until the editor runs

- The compute has never executed. fxc accepts it; Unity's compiler, the `sampler_LinearClamp` name, and `RGFloat` random-write support are unverified. The parity test is the gate.
- GPU cost. Estimate 1 to 2 ms at 1024² on a desktop card; if it is more, halve the passes with a radix-4 FFT or fall back to 512².
- Every look constant in section 5. The energy scale is physical; how white a joule looks is not.
- The boat's physics now reads a wake with no ±0.38 m clamp and real dispersion. `WakeSurface.Sample` still soft-limits at 0.22 m. Watch for heave feeding back into the footprint (a hull bobbing on its own waves); `WakeDiagnostics.physicsFeedback` scales it.
- A hull's section areas change as sea waves pass, so the footprint pumps small rings. That is physical (the hull radiates), but its size has not been looked at.
- Row 16's fade range.
- On the 512 grid the surface never reaches the breaking onset at 9 kt, on the 1024 grid it barely does. The two grids will differ in fine crest foam; the trails (blades, transoms, handoff) are the same on both.
- At 16 kt slopes reach 0.48 in the far wake. Whether that reads as a lively fast wake or as sparkle noise in the normals needs a capture.

## 9. Open decisions for Grant

1. 1024² on desktop if it costs 1 to 2 ms and 77 MB?
2. Commit the uncommitted wake work (yesterday's strand, rudder and pierce edits, and this session's new files) as a checkpoint before the agents start?
3. Once the physical wake is approved in captures, delete the legacy wave equation and the analytic rudder block, or keep them behind the switch?
