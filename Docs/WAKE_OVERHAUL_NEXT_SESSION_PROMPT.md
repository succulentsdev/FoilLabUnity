# Next-session prompt: build the physical wake overhaul (offline, no editor)

> Superseded 2026-12-16 by `WAKE_OVERHAUL_PLAN.md` revision 2, which changes parts of this design (see its section 2) and holds the work packages. Do not implement from this file.

Paste everything below the line into the new session.

---

You are continuing the Hobie 16 wake work in `C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp` (branch `hdrp-migration`, the main Unity line; see the project CLAUDE.md). Grant's standing instruction for this task, verbatim: "Go through and build everything without using the editor or running screenshots; just do all the physics and math, double check your plan, sanity check, double check the math, then come back to me."

## Rules
- Do NOT use the Unity editor (no Unity MCP, no Play, no refresh, no captures). Other sessions share the editor; it crashed twice today in the NVIDIA D3D12 driver.
- Do not commit or push without asking Grant. Never touch `C:\Users\Grant\Desktop\foil-lab-src` (live website).
- Opus orchestrates and reviews the math; sonnet/haiku subagents write code. Each subagent brief starts by saying the work is wanted, names exact files and what done looks like, and says "no Unity tools".
- Other sessions have uncommitted edits in this tree (boat, sail, sailor, skiff, FoilSpray, WhiteWater.cs, LocalHullFluid.cs, EnvironmentView.cs, FoilLabLocalFluid.compute, ...). Touch only the files this plan needs, and only the lines you need. LocalHullFluid / FoilLabLocalFluid.compute belong to the bow-spray session: read them, do not edit them.
- Everything new goes behind one switch, default OFF, so the shared editor keeps today's look until Grant flips it: `WakeWaveSimulator.solver = Legacy | Spectral` plus a shader global `_FLPhysicalWake` (0/1), settable from env var `FOILLAB_PHYSICAL_WAKE=1` and a menu toggle `FoilLab/Wake/Physical wake`.

## Offline checking (built last session, works)
`Tools\OfflineCheck\` (README.md there):
- C#: `powershell -NoProfile -File Tools\OfflineCheck\check-cs.ps1 -Project FoilLab.Runtime` (also FoilLab.Sim, FoilLab.Editor, FoilLab.Tests.EditMode). It reads Unity's generated csproj, so a NEW .cs file is not seen. First task: add an `-ExtraFiles <paths>` option, or put new classes in a new file and pass it explicitly.
- HLSL: `powershell -NoProfile -File Tools\OfflineCheck\check-hlsl.ps1 -File <path>` compiles every `#pragma kernel` of a .compute as cs_5_0. `Tools\OfflineCheck\harness_wake.hlsl` (ps_5_0) covers FoilLabWake.hlsl and FoilLabKelvin.hlsl. Code inside WaterRealistic.shader is not covered: move new shader logic into includes, or extend the harness.
- For math tests, write a console harness (compile with Unity's `NetCoreRuntime\dotnet.exe` + `DotNetSdkRoslyn\csc.dll`, as HlslCheck.cs does) that references the offline-built FoilLab.Sim dll and runs the CPU reference solver.

## State of the tree (all uncommitted, Grant has not answered the commit question)
Earlier today's wake work, all unverified in captures unless noted:
- `LookDevSailingRig.cs:229`: reset passes `Controls = new ControlPatch { Twa = ResetTwa }`. Heading repeat fixed and verified (passO1/O2, medP0b/c).
- `FoilLabWake.hlsl`: `FL_WakeEvalDir(..., float2 track)` with medN/bubN noise blended across 8 fixed squeeze directions (`FLW_MedBub`, `FLW_Squeeze`); `FL_WakeEval` wrapper kept for the SG path. `FoilLabKelvin.hlsl`: `FLKelvin.track`. `WaterRealistic.shader:1156` calls `FL_WakeEvalDir(..., kelvin.track)`. medQ2 never captured.
- Analytic rudder wake: `_FLKelvinRudder[3]` uniform (KelvinWakeView.RudderFor) plus the rudder block in FL_Kelvin (tail, V edges with breakup, mound). Captured medR1/medR2: it shows behind one hull only, as long tram lines (source not yet confirmed).
- `WaterUniformDriver.BuildPiercings`: a fully drowned rudder blade still pierces at its head, because the Hobie blade top (y 0.25) sits at the waterline. Not compiled in Unity. Run check-cs first.
- New docs: `Docs/WAKE_OVERHAUL_PLAN.md` (the phases Grant approved) and `Docs/Reference/hobie16_wake_references/` (photos).
- Captures: `Logs/WakeIter/` (medP0b/c = 9 kt baseline; medQ1, medR1, medR2).

## Facts established (file:line from a survey this session)
- Wide field: `Resources/FoilLabWakeWave.compute` is a damped leapfrog wave equation (9-point Laplacian, spring `restoreRate` 1.85, clamp ±0.38 m, sponge). Grid is 512² over 120 m (23.4 cm), 90 Hz, up to 4 substeps. A single wave speed `c = max(1, U/3)` (`WaterUniformDriver.cs:832-836`, `WakeWavePlanner.cs:133`) means no dispersion.
- Sources: `WakeWavePlanner.BuildImpulses` (bow mound, six flank pushes, point sources, stern wash), max 32 stamps.
- Foam targets: `_WakeFoamTex` ARGBHalf, R foam (0.9 s), G bubbles (7 s), B youth, A agitation. Height: `_WakeHeightTex` RFloat. Globals: `_WakeGridParams` (corner xz, size, texel), `_WakeHeightScale`.
- Shader read: `WaterRealistic.shader:661-707` samples them; `wk = float4(h0, 0, wf.r, wf.g)`, `wakeYouth = wf.b`, churn = `wf.a`. Physics reads `_h1` back via AsyncGPUReadback into `WaveModel.Wake` (`WakeWaveSimulator.cs:255-276`).
- Hull geometry per frame: `WaterUniformDriver.RenderHullSections[hull*33 + k]` (`HullSection`: X, Z keel web xz, HalfBeam, Area, Surge, Sway, Down, Spacing; `SimTypes.cs:140`), `FoilSim.SectionCount = 33`, `MaxHullEmitters = 3`. `HullFx` (`WaterUniformDriver.cs:520`) has Bow, Stern, Fwd, Right, Shoulder/Mid/ExitBeam, Immersion, Speed, SectionArea.
- Local fluid: `FoilLabLocalFluid.compute` is a shallow-water solver, 512² over 24 m (4.7 cm), depth 0.8 m, publishing `_FLLocalState` (R height, GB face velocity, A foam) and `_FLLocalGrid`. It is on by default on desktop.
- White-water layers stacked by max() in WaterRealistic.shader:
  - field foam and bubbles
  - wake mask `FLW_Mask` (300 m, 1024², FoamTrails ribbons; B bubbles up to 40 m wide)
  - Kelvin churn and flecks
  - FL_Bow breaker
  - hull froth
  - contacts
  - whitecaps
- The teal lanes are `bubbleCoverage = wakeAir * _WakeAirStrength` (~:1241), fed by field G (7 s life, 8%/step diffusion) and mask B. `FL_KelvinWhiteWater()` gates field white water by Froude (WaterRealistic.shader:744-748).

## The design to build (math already worked out; double-check each step)
### 1. Spectral deep-water wide field (replaces the wave equation in Spectral mode)
- State (spatial, float4 RGBAFloat): (η, φ, w, 0). η is the surface height, φ the surface velocity potential, w = ∂η/∂t from the last frame.
- Grid: desktop N = 1024 over W = 120 m (dx = 0.117 m); small devices 512. Window shift by whole texels as now (shift all channels, the previous-η texture and foam).
- Per frame, with dt = the frame dt clamped to ≤ 1/30 (substep if larger):
  1. **Force:** rasterize the pressure footprint D(x, z) (metres of equivalent draft, see §2). Then φ -= g·D·dt. Linear Bernoulli: ∂φ/∂t = −gη − p/ρ, with p/ρ = g·D.
  2. **Forward 2D FFT** of Z = η + iφ (complex, so one FFT for both fields).
  3. **Advance per k**, with Z⁻ = Ẑ(−k) at index ((N−ix)%N, (N−iy)%N):
     - η̂ = ½(Ẑk + conj Ẑ−k), φ̂ = (Ẑk − conj Ẑ−k)/(2i).
     - ω = √(g|k|):
       - η̂′ = η̂ cos ωdt + (|k|/ω) φ̂ sin ωdt
       - φ̂′ = φ̂ cos ωdt − (g/ω) η̂ sin ωdt
       - Check: η̇ = |k|φ and φ̇ = −gη give η̈ = −g|k|η.
     - Damping factor exp(−2ν_n k² dt), with ν_n = 1/(2 k_max²) and k_max = π/dx. This kills Nyquist waves in about 1 s; a 13.7 m wave loses about 3e-4 per second.
     - k = 0: keep η̂, set φ̂ = 0. Zero the Nyquist row and column.
     - Write the float4 spectrum: xy = η̂′ + iφ̂′; zw = û_x + iû_z, where û_x = i k_x φ̂′ and û_z = i k_z φ̂′.
     - k_x = (2π/W)·(ix < N/2 ? ix : ix − N).
  4. **Inverse 2D FFT** of the float4, giving (η, φ, u_x, u_z); normalize by 1/N².
  5. **Post** (per texel):
     - Sponge multiplies η and φ over the outer ~12% of the window.
     - w_new = (η − η_prev)/dt and a = (w_new − w_old)/dt. Store (η, φ, w_new).
     - Height out = η + D. This compensated height goes to BOTH render and physics readback. Without it, the boat's own static depression under the hull (−D) would double-count its displacement in the physics and show a dip in the render.
     - NaN guard. Safety clamp ±2 m.
  - **FFT:** Stockham radix-2, natural order, ping-pong on float4 (two complex channels at once). Pass with half-size m = 2^p and span 2m, output index i: q = i / (2m), k′ = i % (2m), e = q·m + (k′ % m), o = e + N/2, out[i] = in[e] + exp(∓2πi k′/(2m))·in[o] (minus sign forward). Rows, then columns. Verify against a naive DFT in the CPU test before trusting the GPU copy.
  - **Cost:** 1 forward and 1 inverse 2D FFT per frame; at 1024², 2×20 passes. Target ≤ 2 ms desktop. RGBAFloat 1024² is 16 MB per target.
  - **Remove in Spectral mode:** the boat-tied wave speed, the spring, the ±0.38 clamp, the 90 Hz substeps.
- Keep the analytic Kelvin wavelets only below the grid: multiply them by 1 − smoothstep(3dx, 6dx, λ0), where λ0 = 2πU²/g.

### 2. Sources (physical, no gain beyond 1)
- **Hull:** each section k has half-beam b and area A. The pressure footprint is D(s, y) = T″(s)·(1 − (y/w)²)² for |y| < w, with w = max(b, 1.5dx) and T″ = 15A/(16w) so that ∫D dy = A. This is the same profile FoilLabLocalFluid uses. Interpolate linearly between sections along the hull axis. Then ∫D dA is the displaced volume: hydrostatic equivalence (Havelock pressure-patch model). A hull flown clear has A = 0, so it makes no wake.
- **Appendages** (rudder, board), from the pierce list (drowned-blade fix included). An equivalent volume V_eff = c·τ·(1 − e^(−k0·D_imm))/k0, with k0 = g/U², chord c, thickness τ and immersed depth D_imm, spread as a Gaussian of radius about dx with ∫D dA = V_eff. Physically the rudder's wave is tiny (Hobie at 9 kt: about 0.0026 m³ against about 0.1 m³ per hull), which is right: its visible wake is white water (§3).
- External `AddImpulse` users (grep them): map Accel to an equivalent D, or keep them on the Legacy path, and document which.

### 3. One white-water model (in the wide field's foam target; keep R/G/B/A semantics so the shader keeps working)
- **Breaking:** b = smoothstep(0.3g, 0.5g, −a)·[η > 0] (Longuet-Higgins downward crest acceleration). Foam rate = K_b·b. Bubbles get a share.
- **Rudder and board white water** (replaces the analytic rudder block in Spectral mode). It is deposited each frame along the segment the blade swept.
  - Dissipated power P = ½ρ·C_D·(τ·D_imm)·U³, with C_D about 0.5 once ventilated. Ventilation onset: depth Froude U/√(g·D_imm) > ~2. For the Hobie at 9 kt, U = 4.63 and D = 0.45 give Fn_h 2.2, i.e. onset.
  - Foam rate = c_foam·P.
  - Spray-landing band half-width y_max = v0²·sin2α·sinβ/g, with v0 ≈ 0.5U, α ≈ 25° and β ≈ 30°; check the numbers.
  - The V then widens as a turbulent wake, b(x) = b0 + √(κθx): foam diffusivity K = κ_A·A from the agitation channel, decaying with e-fold ~1.5 s, so the two hulls' trails merge about three lengths back as in the photos. Explicit diffusion stays stable while K·dt/dx² < 0.25; check it.
- **Transom:** power from `WhiteWater.Power` (existing law) and the immersed transom area (ExitBeam × stern draft). A dry transom (U/√(gT) > ~3) whitens; a wet one leaves bubbles.
- **Near hull:** where `_FLLocalState` covers a texel, foam = max(foam, local.a·k_handoff). This hands the local solver's bow and side white water into the wide trail without editing the local fluid.
- **Lifetimes, from the medium photo:** surface foam ~3–6 s (lace to ~6 s), bubbles ~2–3 s, youth ~4 s. Foam is advected semi-Lagrangian by (u_x, u_z) and diffused by K. These and c_foam/K_b are the only look constants; record them in one place.
- **In Spectral mode (shader, behind `_FLPhysicalWake`):**
  - Ignore the wake mask's foam and bubbles. The window keeps foam for at least 11 s of wake at 16 kt.
  - Ignore Kelvin churn and the rudder block.
  - Set `FL_KelvinWhiteWater()` to 1.
  - Keep Kelvin lane, flecks and slick for slow speeds.
  - Keep the strand renderer (`FL_WakeEvalDir` with `kelvin.track`).

### 4. Phase 0 items (cheap, do alongside)
- Shader global `_WakeLayerDebug` (int): 0 off; n shows layer n alone (field foam, field bubbles, mask foam, mask bubbles, Kelvin foam, Kelvin lane, bow breaker, hull froth, contacts, whitecaps, rudder). Put the switch logic in an include so the harness compiles it.
- Capture hardening: `LookDevSailingCapture` refuses to start while `EditorApplication.isCompiling` or scripts are dirty, and the rig logs and aborts if a domain reload kills it. (Today a reload during Play left the rig running forever.)
- Speed-sweep menu: 3, 6, 9, 13 and 16 kt at the same heading and sea (env `FOILLAB_LOOKDEV_SPEED` exists).

## Verification you must do before reporting (offline)
1. CPU reference solver in plain C# (Runtime/Sim, no UnityEngine), the same math and index formulas as the GPU, with these checks:
   - FFT matches a naive DFT to 1e-4 relative.
   - A single mode oscillates with period 2π/√(gk) within 0.5%.
   - Mean η stays at 0.
   - A moving pressure patch (U = 4.63 m/s, Hobie-like footprint) produces:
     - a wake half-angle of 19.5° ± 1.5° (at high hull Froude the apparent angle narrows; note which applies);
     - a transverse wavelength of 2πU²/g ± 5%;
     - η + D ≈ 0 under a stationary patch (static compensation).
   - The run stays bounded for 120 s simulated.
   - Print the measured crest acceleration at 9 kt: does it reach the 0.3g breaking onset near the stern?
2. check-cs on FoilLab.Sim, Runtime, Editor and Tests.EditMode, and check-hlsl on the new compute (all kernels) and on harness_wake.hlsl. All must be clean.
3. Write EditMode tests mirroring step 1 (they run later in Unity), plus a GPU-vs-CPU parity test for one frame.
4. Re-read every formula against this prompt. Units: D in m, p/ρ in m²/s², φ in m²/s, a in m/s².
5. Update `Docs/WAKE_OVERHAUL_PLAN.md` with what was built, the measured numbers, every look constant, and how to switch it on. Then report to Grant: what exists, what each check measured, what is untested until the editor runs, and how to turn it on for a capture. Do not commit.
