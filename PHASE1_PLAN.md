# Phase 1 audit and plan (no code changed)

Goal: AAA physics, water and per-map look. This file is Phase 1 only. Phases 2-5 start on your go.

## Audit (read from the project)
- Unity 6000.3.30f1, **URP 17.3.0** (GraphicsSettings -> PC_RPAsset). Not HDRP, so no HDRP Water System. Burst 1.8.17, Collections 2.4.3, Mathematics 1.3.2, Cinemachine 3.1.5 are installed.
- One gameplay scene: `Assets/FoilLab/Scenes/FoilLab.unity` (plus the template `SampleScene`). Maps are not scenes. They are chosen at runtime through `FoilLabLaunch` (Lake / Map / Boat / Gfx) and loaded by `TerrainView` (lakes) and `FantasyMapView` (fantasy).
- This is a **port of a three.js sim** (`HANDOFF.md`, `*ParityTests`, "constants.js", "runtime.js" in comments). Physics is a custom double-precision 6-DOF `FoilSim.Step(dt)` called from `SimRunner.FixedUpdate` at 1/120 s. No Rigidbody. Unity transforms are views (`BoatRigView`, `ClassBoatView`, `GlbBoatView`, `BoatSailsView`).
- Boat model: `BoatParams` (Mass, Hull, Rig, Crew, Rudder, Planing, Hydro, RakeFly), `Foils` (Strut/Wing, J/Z/T/N, cant, ride-height flap), `HobieSails` / `HobieRig`, `BoatClasses` (hobie, hobie16, ilca, 49er, nacra17, skiff18, jclass, ac50, ac75, imoca). Params are plain C# classes, not ScriptableObjects. `FoilLabSimSettings` + `SimSettings.asset` is the only SO.
- Water: `WaterRealistic.shader` already has CPU/GPU Gerstner sync (`uWaveA/uWaveB` filled by `WaveModel.FillUniforms`), Beer-Lambert from scene depth, Schlick Fresnel with probe + planar reflection, GGX glints, backlit SSS, Jacobian whitecaps, depth-intersection foam, two scrolling detail normals. `WakeFieldView/WakeSim` and `FoamTrails` give wakes. `WaveModel` has JONSWAP, Gerstner4 and Classic spectra, with wind and depth scaling.
- Already failing before any work (HANDOFF.md): 4 EditMode groups (Clouds, ClassBake, FantasyBake, LakeQueries). The "zero errors" gate must be defined against this baseline.
- Unity MCP is not exposed as a tool in this session. I could not read the Console. Nothing was edited, so there is nothing new to check yet.

## Map classification
| Map id | Real place | Archetype | Water / wave / light direction |
|---|---|---|---|
| tahoe | Lake Tahoe | Alpine freshwater lake | Emerald-to-navy, very clear, short fetch chop, gusty thermal wind, crisp fog |
| cda | Coeur d'Alene | Forested inland lake (variant of Alpine) | Green-teal, clear, soft chop, mild haze |
| sfbay | SF Bay | Coastal bay / estuary | Slate-teal, turbid, tidal feel, marine-layer fog, chop over a long swell |
| garda | Lake Garda | Warm inland sea / Mediterranean | Cobalt-azure, bright high sun, steep thermal chop (Ora/Peler) |
| hoodriver | Columbia Gorge | **New:** River gorge | Grey-green turbid, wind against current, steep short chop, dry bright air |
| 10 fantasy maps (antarctic-labyrinth, astral-coral-reverie, bioluminescent-trench, chromatic-mirage, clockwork-lotus, cloud-sea, flooded-canopy, prismatic-salt-flats, sunken-megacity, volcanic-caldera) | none | Stylized / surreal | Keep each baked palette; upgrade Fresnel, depth absorption, sun quality only |

No Open Ocean map exists. I will not invent one silently. Decision for you below.

## Wave model
URP, so the multi-band Gerstner field already in `WaveModel` + `WaterRealistic` stays. An FFT compute field would break exact CPU sync (FFT cannot be sampled analytically on the CPU without readback). Choice: extend the Gerstner bank per `MapEnvironmentProfile` (swell bands + chop bands, direction, steepness, wavelength). Both sides read one `WaveBank` struct array.

CPU/GPU sync at zero GC: `WaveBank` is a blittable struct array (NativeArray or a fixed `static readonly` array), uploaded once per profile change with `Shader.SetGlobalVectorArray` using preallocated `Vector4[]`. Per-tick sampling uses `SampleWaveSurface` with no allocation. Many hull points use a Burst job over a `NativeArray<float3>`.

## Where your brief collides with the code
1. **Phase 2 asks for a rewritten `FixedUpdate` physics.** The shipped sim is a 6-DOF port locked by golden parity tests (`GoldenParityTests`, `PhysicsGatesTests`). A rewrite on Rigidbody would delete the parity baseline and the foil/ride-height model that already exists. Recommended: keep `FoilSim`, add what is genuinely missing (see below), expose it through ScriptableObjects.
2. **Phase 3 is mostly built.** What is missing is data-driving it from a profile, plus per-map tuning, fog/sky/post controller, and the MapEnvironmentProfile assets.
3. Phase 4/5 are additive and fit as written.

## Gap list (what each phase would really change)
- P2: audit hull sampling points, wave-making drag, CoE apparent wind, polar curves in `HobieSails`/`FoilSim`; fill only the gaps. Add `BoatPresetSO` mirroring `BoatParams` with a one-way apply (SO -> `BoatParams`), edits live in Play Mode. Risk: parity tests pin current numbers.
- P3: `MapEnvironmentProfile` SO, `MapEnvironmentController`, 5 real profiles + stylized overrides, `WaterRealistic` reads profile instead of hardcoded values, shadow cascade/bias, ACES + bloom threshold > 1.
- P4: sail deform from apparent wind, spray scaled by impact, read-only `BoatTelemetry` (`FoilLabTelemetry.cs` exists, extend it), Cinemachine hook.
- P5: debug HUD/Gizmos (`BoatDebugView.cs` exists, extend it).

## Unproven
Whether the existing hull model already integrates over multiple sample points, and how much of the sail CL/CD curve is table-driven. I only read type lists, not `FoilSim.Step`. Phase 2 starts by reading it.
