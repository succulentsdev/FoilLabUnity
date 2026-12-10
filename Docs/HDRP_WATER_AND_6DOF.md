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

## Water: custom Gerstner, not the HDRP Water System
HDRP Water renders FFT bands and has its own CPU height query. It can't be driven by the 8-wave array the physics integrates, so the boat would ride a different sea than the one drawn. Its `supportWater` is off.

The custom path works like this:
- `WaveModel` (`WaveSpectrum.Sea`) builds 8 physics waves (λ 90 → 2.2 m) and 6 visual-only waves (λ 2.0 → 0.5 m).
  - Amplitudes come from JONSWAP for wind and fetch, with a TMA depth factor and depth dispersion.
  - Σ k·a is capped at 0.7.
- `ShelterGrid` holds 512² of depth and 128² × 8 of fetch. It bakes `Atten = depthFade · shelter(fetch upwind)` and rebuilds when the wind turns.
  - `ShelterGridBuilder` makes it from the baked shore field (CdA).
  - `WaveFieldUpload` puts it on the GPU as `uWaveAtten`.
- `Shaders/Include/FoilLabGerstner.hlsl` is the single GPU copy of the wave sum and attenuation. WaterRealistic uses it, and so does `Compute/GerstnerParity.compute`.
- `WaveModel.SampleWave(x, z, t)` returns a `WaveSample`: height, analytic normal, orbital velocity, crest factor, depth, shelter and source point.
  - It uses Newton iteration on the horizontal displacement and makes no allocations.
- Parity: `GerstnerGpuParityTests` measures a worst case of 0.017 cm against the 2 cm budget.
- Per-map settings: `MapEnvironmentProfile.fetchKm` and `waterDepthM`.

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

## Tests
- `Tests/EditMode/Waves/`: GPU parity, the spectrum, SampleWave inversion and normals, zero allocation, shelter.
- `Tests/EditMode/Physics/HullFoilPhase3Tests.cs`:
  - drop test for every class;
  - tow/take-off sweep, written to `Logs/tow-sweep-<class>.csv`;
  - NaN fuzzing and poisoned-state rollback;
  - grounding, events, lift lag, PID and zero GC.
- `Tests/PlayMode/HdrpRenderSmokeTests.cs`: renders the FoilLab scene under HDRP to `Logs/hdrp-smoke-main.png`.
