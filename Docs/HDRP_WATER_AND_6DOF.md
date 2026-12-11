# HDRP migration, shared sea, 6DOF hull & foils

Branch `hdrp-migration` (worktree `FoilLab-hdrp`). Unity 6000.3.30f1, HDRP 17.3.

## Rendering: HDRP with hand-written shaders
- The FoilLab shaders still light and tonemap themselves (three.js parity). `Shaders/Include/FoilLabHDRP.hlsl` provides the URP subset they use: main light, SH, reflection cube, fog, `UniversalFragmentPBR`, scene colour/depth. It works in absolute world space under camera-relative rendering.
- The HDRP volume (`Resources/FoilLabHDRPVolume.asset`) sets Exposure Fixed 0, Tonemapping None, sky and fog off, and Bloom on.
- Custom passes (`Runtime/Presentation/Hdrp`):
  - scene colour/depth copy before transparents;
  - godrays and the Fantasy trip before post-processing;
  - the Firewatch grade after post-processing.
- SH and the reflection cube come from a skybox capture done in LateUpdate.
- Pipeline setup: menu **FoilLab ▸ HDRP ▸ Set Up Pipeline** (`Editor/FoilLabHdrpSetup.cs`).
- The active build target must be Windows (or another desktop/console target). On WebGL, HDRP won't start and every camera renders black. Batch runs need `-buildTarget Win64`.
- Known regressions:
  - Custom shaders receive no real-time shadows (`FL_MainLightShadow` returns 1).
  - Terrain gets no point lights.
  - Godrays have no shadow-map occlusion.
  - HDRP Bloom intensity is clamped to 0..1.
  - No WebGL or mobile builds.

## Water: one sea, ridden and drawn
The boat rides exactly the surface that is drawn. WaterRealistic (hand-lit, custom HDRP shader) is the shipping path. HDRP's
own Water System renders FFT bands with its own CPU query, so it can't take our wave array as is. A timeboxed test that
drives HDRP's Water Master Stack with our waves is in `HDRP_WATER_GRAPH_SPIKE.md`; WaterRealistic stays unless it passes.

### The sea core (pure C#, `Runtime/Sim/Waves`, no UnityEngine)
- `SimSettings.asset` now runs `spectrum: Sea` (it was the legacy Jonswap). Legacy spectra still work and keep their tests.
- `SeaState.cs`: three regimes, each its own band layout. 32 slots: displaced (ridden) slots, then normal-only detail.
  - **Lake**: wind sea only (short fetch chop).
  - **Bay**: wind sea plus a short swell (Hs 0.5 m, Tp 5.2 s).
  - **Ocean**: wind sea plus a long swell (Hs 1.6 m, Tp 11 s).
  - Crest coherence: the wind-sea slots near the spectral peak sit within a fifth of the band's spread (`SeaField.WindSpread`,
    Mitsuyasu-like, re-evaluated with the wind), opening to the full spread 2.5× off the peak; swell spread ±6° (Ocean) and
    ±8° (Bay). Choppiness 1.0 (trochoidal) with Σk·ha ≤ 0.8. Heights are unchanged (physical).
  - Maps pick one with `MapEnvironmentProfile.seaRegime`; `swellHsOverride` / `swellTpOverride` tune the swell.
- `SeaSpectrum.cs`: the wind sea follows the fetch-limited growth law Hs = 0.0016·√X·U²/g, capped at fully developed
  0.214·U²/g (**2.31 m at 20 kt**), JONSWAP shape, TMA depth factor, dispersion ω² = gk·tanh(kh), per-slot a ≤ λ/14 and
  Σk·a ≤ 0.7.
- `SeaField.cs`: per-point band factors from the shelter grid. Wind sea × wind attenuation, swell × swell attenuation, both ×
  Green's-law shoaling, capped by the breaking limit 0.78·h. Deeper than the reference depth = factor 1.
- `WaveModel.SampleWave` (height, analytic normal, orbital velocity, source point by Newton inversion) and `Disp` both read
  SeaField. Zero allocation per query and per tick.
- `waveAmplitude` / `wavelengthScale` on a profile apply to the legacy spectra only (or to Sea with `seaDebugScales`, which
  keeps sync but breaks the wind law).

### Shore and fetch damping on every map with land
- `ShelterGrid`: 512² of depth and 128² × 8 of upwind fetch; wind-sea and swell attenuation baked per wind direction.
- `ShelterGridBuilder`: CdA from its baked shore field; Tahoe, SF Bay, Garda and Hood River from the DEMs through
  `TerrainQueries.DistanceToShore` (6144 m square, 12 m cells, round the start). Ocean, Golden Gate, Sydney and R2AK have no
  terrain, so they are open water. Fantasy maps don't use EnvironmentView.
- The same grid is `FoilSim.Seabed`, so Realism grounding now works on the DEM lakes too.
- `WaveFieldUpload` puts it on the GPU as `uWaveAtten` (RGBAFloat: r wind-sea attenuation, g swell attenuation, b depth),
  copied bit for bit.

### The GPU copy
- `Shaders/Include/FoilLabGerstner.hlsl`: `FL_SeaFactors` / `FL_SeaDispF` mirror `SeaField.BandFactors` / `DispJ` term for term.
  WaterRealistic, `Compute/GerstnerParity.compute` (DisplaceSea kernel) and the HDRP test graph all use it.
- Phases are evaluated in double on the CPU at `SimRunner.RenderTime` and re-based on the grid origin, so the shader sees no
  large floats (checked to four hours of sim time).
- The water grid (`WaterUniformDriver.GridAxisDense`): 0.25 m cells to 28 m, then cells growing 1.5 % per cell to the 20 km
  edge (~1180² vertices): 2 m at 150 m, 9 m at 650 m, 38 m at 2.6 km. The shader keeps a wave while the cells are under
  ~λ/4.5, so chop carries a few hundred metres and the Ocean's dominant waves and swell reach the horizon. (The old quartic
  stretch had 8 m cells at 95 m and 19 m at 230 m: everything past ~50 m was flat.)
- Waves a pixel cannot resolve are dropped from the normal (no aliasing) but their slope variance goes into the reflection
  and glint roughness (`_SubPixelRough`), so distant water is a rough sea, not a mirror. Troughs shade darker (`_TroughShade`).
- Parity: the float shader mirror is within **0.012 cm** of the CPU (worst case, Ocean 30 kt, t = 7697 s). Mesh chord error
  under the boat is under 1.2 cm worst case and under 0.5 cm RSS.

### Look per regime and the F3 panel
- `MapEnvironmentController.RegimeLook`: whitecap onset (Ocean 8 kt, Bay 9, Lake 11), shore-break foam, open-ocean wind
  streaks, cat's-paws and the capillary detail band, as WaterRealistic floats.
- F3 sea panel (`BoatDebugHud`): Map / Lake / Bay / Ocean hot-swap (the regime and that regime's optics, on the current
  venue's shore), a 0–30 kt true-wind slider, and the live Hs (total, wind sea, swell) and wave counts.

## Physics (PhysicsModel.Realism only; Legacy is unchanged and the golden traces still match)
Already present before this work:
- Station-strip hull: buoyancy, ITTC-57 friction, wave-making hump vs Froude, planing lift, squat, deck immersion.
- Added mass from hull strips and foil plates.
- Kirchhoff/Munk terms.
- Adaptive 120 Hz substeps with an impulse clamp.
- Ventilation enter/exit hysteresis and cavitation.

Added here:
- `Sim/Hydro/LiftingSurface.cs`:
  - Wagner lift lag, τ = 3c/U held within 30–80 ms.
  - Ventilated sections: CLmax × (1 − 0.6k), so 40 % when fully ventilated, and CD × (1 + 2k).
  - `RideHeightPid`: gains scheduled by q(TuneKt)/q, anti-windup by conditional integration, slew limit (`RideCtlParams.RateMaxDeg`) after the actuator lag.
- `Sim/Hydro/Grounding.cs`: penalty contact for hull keel points and foil tips against `FoilSim.Seabed`, a ShelterGrid depth that EnvironmentView sets.
- `Sim/Boat/SimEvents.cs`: a ring buffer `FoilSim.Events` holding Splash, FoilBreach/Reattach, Slam, Capsize/Righted, Grounding and NumericFault. Nothing in the presentation reads it yet.
- `Sim/Boat/FoilSim.Guard.cs`: snapshots the state each step. On NaN or a runaway it rolls back, zeroes the rates and emits NumericFault.

## Play defaults (Dec 11 2026)
- `SimSettings.asset` saves `physicsModel: Realism`, so every class runs the station-strip hull, surf-along-slope, slam and
  foil events (Legacy stays selectable; its golden traces are unchanged). Realism sees 0.55 of the wave orbital velocity
  (`HydroParams.RealismOrbitalBlend`; Legacy keeps 0.42). Full orbital velocity trips the small cats' impulse clamp in a
  steep sea and over-ventilates the H14 J-foil in chop (gate tests), so it waits on a better slam / ventilation model.
- `FoilSim.Events` is read by `WaterUniformDriver.SprayFromEvents` (slam: a sheet off the bow; splash: round the hull; foil
  breach: a plume on that side) and by `CameraRig.KickFromEvents` (shake trauma plus a damped impact heave, ≤ 12 cm, under
  the existing camera-shake setting). The ring is cleared on reset; readers keep their own time cursor.
- Chase / Free cameras ride the slow mean sea level plus `waveHeaveFollow` (default 0.2) of the wave heave under the boat;
  foiling ride height is followed in full. The boat climbs and drops in frame instead of the horizon bobbing.
- In-game true-wind sliders go to 30 kt (as the F3 panel).
- Water mesh tiers (`EnvironmentView.meshTier`, `WaterUniformDriver.GrowthFor`): Ultra 1.39 M vertices, High 0.83 M, Medium
  0.56 M, SteamDeck 0.36 M; Auto picks by GPU (Deck / < 3 GB VRAM → SteamDeck, < 6 GB Medium, < 10 GB High, else Ultra).
  Every tier keeps the 0.25 m core under the boat, so the 2 cm sync is the same. (Chosen over GPU tessellation: the
  hand-written HDRP water would need hull / domain stages in every pass for the same budget control.)
- Surface current (`MapEnvironmentProfile.currentKt` / `currentTowardDeg`, compass, scene −z = north): `FoilSim.CurrentX/Z`
  makes U / W the velocity through the water, so the current carries the position and adds to the apparent wind;
  `SeaConditions.CurrentX/Z` scales each displaced slot by the wave-action factor 1/sqrt(1 + 2U/c) in [0.75, 1.6] (wind
  against tide steepens, wind with tide lays down; drawn and ridden surfaces share it). The foam trails and the wake field
  drift with it. Set: Hood River 1.2 kt, SF Bay 1.5 kt, Golden Gate 2.5 kt, all toward 180° (against the sim's wind, which
  blows toward −z); check each against its channel. Zero current leaves every result bit for bit (golden traces pass).
- No repeating patterns: wavelengths are log-spaced with a seeded ±0.35-step jitter (no shared ratios, no corduroy). Swell
  spread ±14–15°, with a cross-swell slot 32° (Bay) / 40° (Ocean) off carrying 40–45 % of its band energy. Wind sea ±40–45°,
  narrowing to about a third of that at the spectral peak. Wave groups: each band's factor is multiplied by
  E = N(1 + 0.17 cos θ₀ + 0.17 cos θ₁), two slow terms (80–200 m along the heading, 110–250 m across it) drifting at the
  peak group velocity, range 0.65–1.32, mean energy kept (Hs unchanged; the biggest single waves are 5–20 % taller, in
  groups). Same terms in `SeaField.GroupFactors` and `FL_SeaGroup` (uSeaEnv, phases re-based in double like the slots);
  Newton takes 4 steps. CPU / shader mirror gap 0.002 cm.
- Whitecaps: the Jacobian threshold is moved by a wind-stretched 3-octave fBm (`CrestPatches`), so foam breaks in patches
  along some crests. Ripple layers run at non-harmonic scales and odd angles off the wind.
- Far-water normals are filtered per wave along its own direction (anisotropic footprint): at grazing views waves
  running across the view stay resolved to the horizon, waves running toward the camera become roughness. Reflection and
  glint roughness use the pixel's narrow axis, and the planar reflection keeps its wave distortion to 300 m (was a mirror
  past ~60 m and an undistorted mirror past 200 m).
- Per-map water optics were already split (`absorbRGB`, `clarity`, `turbidity`, shallow / deep / SSS tints,
  `refractStrength`); the underwater pass reuses them.
- Underwater (`UnderwaterPass`, `Shaders/Underwater.shader`): a near-plane quad when the lens is within 0.6 m of the surface
  or under it. It multiplies by the water's transmittance and adds its in-scatter over the scene depth (capped 300 m; rays
  looking up stop at the surface), with a meniscus line where a crest crosses the lens (the surface at the lens is a plane
  from three HeightAt samples).

## Tests
- `Tests/EditMode/Waves/SeaSpectrumTests.cs` (runs outside Unity too): regime bands, Hs 2.3 m at 20 kt, dispersion depth term,
  steepness cap 0–40 kt, shore attenuation to 0 at the waterline, lee shore calms the wind sea but not the swell, ridden =
  drawn surface, normals, shader mirror < 2 cm over four hours, mesh chord error, no NaN 0–40 kt, zero allocation.
- `Tests/EditMode/Waves/GerstnerGpuParityTests.cs` (needs a GPU): the DisplaceSea compute kernel against `SampleWave` for each
  regime, winds 0–40 kt, up to four hours, plus a headland shore grid; the legacy kernel keeps its own test.
- `Tests/EditMode/Physics/HullFoilPhase3Tests.cs`:
  - drop test for every class;
  - calm tow/take-off sweep, written to `Logs/tow-sweep-<class>.csv` (no waves, unchanged by the sea rebuild);
  - tow sweep in each sea state, written to `Logs/tow-sweep-waves-<class>.csv` (baselines below);
  - NaN fuzzing and poisoned-state rollback;
  - grounding, events, lift lag, PID and zero GC.
- `Tests/PlayMode/HdrpRenderSmokeTests.cs`: renders the FoilLab scene under HDRP to `Logs/hdrp-smoke-main.png`.

### Tow-sweep baselines in waves (Dec 11 2026, foils riding the drawn surface)
40 s tow at a fixed speed, averaged after 10 s; the sea runs at the given true wind on the test's open-water site (no shore grid).
Hs is the sea's significant height; ride is mean ride height; flight and lift are mean fractions; min lift is the lowest
instant (negative = a momentary breach); pitch and heave are RMS.

| Class @ tow | Sea, wind | Hs (m) | Ride (m) | Flight | Lift % | Min lift % | Foil drag (N) | Pitch rms (°) | Heave rms (m/s) |
|---|---|---|---|---|---|---|---|---|---|
| ac50 @ 30 kt | Lake 8 kt | 0.21 | 1.121 | 0.324 | 91.2 | −1.5 | 6732 | 1.44 | 0.749 |
| ac50 @ 30 kt | Lake 15 kt | 0.39 | 1.131 | 0.333 | 91.8 | −20.4 | 6712 | 1.43 | 0.765 |
| ac50 @ 30 kt | Bay 8 kt | 0.48 | 1.105 | 0.326 | 92.1 | −16.6 | 6318 | 1.50 | 0.856 |
| ac50 @ 30 kt | Bay 15 kt | 0.63 | 1.116 | 0.396 | 92.8 | −23.5 | 5905 | 1.51 | 0.805 |
| ac50 @ 30 kt | Ocean 8 kt | 1.64 | 1.113 | 0.351 | 92.8 | −11.9 | 6102 | 1.56 | 0.868 |
| ac50 @ 30 kt | Ocean 15 kt | 2.06 | 1.105 | 0.351 | 88.9 | −11.6 | 5862 | 1.54 | 0.840 |
| persico69f @ 26 kt | Lake 8 kt | 0.21 | 0.814 | 1.000 | 100.2 | 67.3 | 767.5 | 4.09 | 0.105 |
| persico69f @ 26 kt | Lake 15 kt | 0.39 | 0.800 | 1.000 | 100.0 | 53.8 | 790.0 | 4.09 | 0.176 |
| persico69f @ 26 kt | Bay 8 kt | 0.48 | 0.814 | 1.000 | 100.2 | 63.3 | 786.0 | 4.23 | 0.152 |
| persico69f @ 26 kt | Bay 15 kt | 0.63 | 0.800 | 1.000 | 100.1 | 54.8 | 818.9 | 4.26 | 0.217 |
| persico69f @ 26 kt | Ocean 8 kt | 1.64 | 0.749 | 1.000 | 100.0 | 40.8 | 829.3 | 4.14 | 0.290 |
| persico69f @ 26 kt | Ocean 15 kt | 2.06 | 0.722 | 0.997 | 99.6 | −7.9 | 922.0 | 4.35 | 0.522 |

Calm reference (unchanged): ac50 takes off at 10 kt; at 30 kt ride 1.131 m, flight 0.319, lift 88.9 %, total drag 7188 N.
Reading it: the persico69f stays foiling in every sea and only touches down for an instant in the 2 m Ocean sea at 15 kt;
its heave and drag climb with Hs as expected. The ac50 flies about a third of the time at 30 kt in calm and in waves alike,
so its flight fraction is set by its controller, not the sea; its momentary breaches grow with Hs.

## Spectral FFT ocean (Phase 1: pure C# core, Dec 11 2026)

`Sim/Waves/`: `Fft2D` (radix-2 inverse FFT, float), `OceanCascade` (one band: N² patch, its wave vectors, fixed random
normals, per-step synthesis), `OceanSpectrum` (JONSWAP/TMA wind sea normalised to the growth-law Hs, swell + cross-swell
normalised to SwellHs, cos^{2s}(θ/2) spreading narrowing toward the peak, wave-current factor per mode, ridden modes
rescaled so the patch variance is the target exactly), `SpectralOcean` (timeline, worker, queries). No UnityEngine.

- Cascades: 0 (128², ridden), 1 (128², ridden, velocity at 0 and −1.2 m), 2 (64², normals only, `DetailEnabled` = the
  quality-tier hook). Patches Ocean 1013 / 157.3 / 24.6 m, Lake and Bay 331 / 51.7 / 8.13 m; each cascade carries
  |k| up to π·N/2L (4 cells per wavelength) above its parent's limit.
- Fields per grid: Dx, Dy, Dz, slopes, Jacobian terms, orbital velocity (6 or 7 complex transforms per ridden cascade,
  two real fields each). 7.3 ms per grid step (.NET, 3 cascades); a full surface query 1.7 µs.
- Timeline: grids at t_n = n/30 s in 8 slots; a query blends the two around t (the shader will blend the same two).
  Async mode: a background thread computes ahead of the newest queried time; a missing grid is computed or waited for.
  `synchronous: true`: no thread (tests, replays). Spectrum changes take effect 4 grid steps after the newest queried
  time, so async and sync are bit-identical (tested, with a wind change mid-run).
- Queries: Newton inversion on the grids' Jacobian (4 steps), exact-weight bilinear (periodic), per-cascade shore factor
  (ShelterGrid wind / swell attenuation blended by the cascade's swell share × shoaling at its mean k × the 0.78·h cap).
  Velocity: cascade 1 blends its two depths along e^{k̄y}, cascade 0 decays its surface field as e^{k̄y}. No allocation
  (tested, both modes).
- `WaveModel.SetSpectral(on, synchronous)` routes the Sea spectrum's queries to it. **Off by default**: the shader still
  draws the Gerstner SeaField until Phase 2 (texture upload + shader sampling), so turning it on now would split the drawn
  and ridden surfaces.
- Measured: spectrum Hs = targets for Lake / Bay / Ocean at 10 / 20 / 30 kt; the sampled surface 2–7 % under them (the
  bilinear grid smooths each cascade's shortest waves, as the shader will). Choppiness 1.0 (the fold guard never binds).

### Phase 2: the shader draws the FFT ocean (Dec 11 2026, not yet run in Unity)

- `FoilLabSimSettings.spectralOcean` (default on): `SimRunner.Build` calls `WaveModel.SetSpectral(true)` for the Sea spectrum,
  so the drawn and ridden surface is the spectral ocean. Off = the Gerstner SeaField as before.
- `FftOceanUpload` (Presentation): per ridden cascade two RGBAFloat displacement textures (Dx, Dy, Dz, Jxz; grids n and n+1 of
  the render time) and two RGBAHalf normal mip chains (Sx, Sz, Jxx, Jzz); the detail cascade two RGHalf mip chains. Only the
  newly needed grid is packed and uploaded when the render time crosses a grid step (~0.9 MB at 30 Hz); no allocation per
  frame. `SpectralOcean.PackGrid` packs (box-filtered mips, IEEE half), `FillGpu` fills `uFft[7]`.
- `Include/FoilLabFft.hlsl`: `FL_FftFactors` / `FL_FftDisp` mirror `SpectralOcean.Factors` / `DispJ` (Load, exact bilinear
  weights, grids blended first); `FL_FftShade` filters the normals by the pixel footprint (mips + aniso 4) and sends the
  filtered-away slope variance to the roughness. Whitecaps: the FFT Jacobian + the existing crest-patch FBM.
- Quality tiers: `EnvironmentView` sets `DetailEnabled` from the resolved mesh tier: Ultra / High draw the 64² detail
  cascade; Medium / Steam Deck drop it and keep the procedural ripple normals.
- Parity: `GerstnerParity.compute` kernel `DisplaceFft` + `GerstnerGpuParityTests.SpectralOcean_*` (Unity, GPU). Outside
  Unity, `SpectralOceanTests.GpuMirror_PackedGridsAndUniforms_MatchTheCpuQuery` runs the same maths in float over the packed
  grids and uniforms: worst gap 0.002 cm.
- Not converted: the legacy `FoilLab/Water` pass and `FantasyWater` still draw SeaField's slots (their styles would not match
  the ridden FFT sea), and the HDRP Water Master Stack spike reads the SeaField globals.
- Audit fixes folded in: the 8 WaterRealistic properties `Water.shader` lacked are declared; `_ReflStrength` applies once
  (the Fresnel mix), not also to the reflected colour; `_FL_WAKE` / `_FL_WATER_LITE` are `multi_compile_local`.
