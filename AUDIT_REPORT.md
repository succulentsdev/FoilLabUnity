# FoilLab Unity — Technical Audit (read-only)

**Scope actually covered.** Unity project root is `FoilLabUnity/FoilLab/` (has `ProjectSettings`, `Packages`, `Library`). Read in full or in the relevant ranges: `SimRunner`, `FoilLabInput`, `FoilLabHud`, `WaveSampler`, `WaterUniformDriver` (update path), `EnvironmentView.LateUpdate`, asmdefs, manifest, URP asset, Project/Time/Dynamics/Editor settings. The rest was swept with greps (allocation patterns, lifecycle methods, `Time.*`, Input, resource create/destroy, CBUFFER, string property setters). ~46k lines is mostly generated HLSL/data (`Shaders/Generated`, `Presentation/Generated`); I did **not** read the 1500-line `WaterFS.hlsl` or the foil aerodynamics line by line. Unity Console / compile was not checked (no edits made, so nothing to compile). Line numbers are from the `FoilLab/Assets/FoilLab` tree.

**Premise correction.** This is not a Rigidbody game. `FoilSim` is a custom double-precision 6-DOF solver (`Runtime/Sim`, `noEngineReferences: true`) that is a deliberate, golden-tested port of `physics.js`. So Rigidbody `AddForce`/`AddTorque`, inertia-tensor override and solver-iteration items are **N/A**; `DynamicsManager` values are irrelevant. Several "port scar" findings below are intentional parity choices and are labelled so.

---

## 1. Executive Health Score

| Area | Score | One-line reason |
|---|---|---|
| Architecture | **7/10** | Sim/presentation split via `FoilLab.Sim` asmdef is genuinely good. Loses points for a duplicate project tree, a 5-file `Presentation` monolith asmdef, `FindFirstObjectByType` wiring. |
| Physics | **8/10** | Fixed 120 Hz, interpolation, double math, golden/parity tests. Spiral-of-death cap and unaudited NaN containment are the gaps. |
| Performance / GC | **5/10** | Sim core is allocation-light. View layer does ~157 string-keyed shader property sets per frame, IMGUI HUD string formatting, and `WaveSampler` Burst job is built but unused. |
| Graphics / Shaders | **5/10** | Water + sky shaders declare uniforms outside `UnityPerMaterial` (SRP Batcher off for them), depth+opaque texture always on, 4 cascades to 1200 m. Visual correctness appears careful. |
| Unity idioms | **6/10** | New Input System + Cinemachine are present and wrapped; legacy fallback and OnGUI remain; no per-class ScriptableObject boat data. |

---

## 2. P0 — Critical

**P0-1. Duplicate source tree: `FoilLabUnity/Assets/FoilLab` (324 files) vs `FoilLabUnity/FoilLab/Assets/FoilLab` (739 files).**
`diff -rq` shows the outer copy is a stale older fork (missing `WaveSampler.cs`, `BoatAudio.cs`, `BoatCinemachineRig.cs`, `MapEnvironmentProfile.cs`, `WaterRealistic.shader`, the scene, `SimSettings.asset`; `Foils.cs`, `WaveModel.cs`, `Water.shader`, `WaterVS.hlsl` differ). Any tool/agent/IDE opened at `FoilLabUnity/` edits the wrong code. *Failure mode:* silent edit-the-wrong-file, regenerated shader output landing in the dead copy. *Fix:* confirm `FoilLab/` is canonical, then delete or archive outer `Assets/` (outside git, so archive to a zip first).

**P0-2. No verified spiral-of-death guard on the fixed loop** — `SimRunner.cs:49-50, 87-108`.
Code sets `Time.maximumDeltaTime = 0.1f` in `Awake`, but `ProjectSettings/TimeManager.asset` says `Fixed Timestep: 0.02`, `Maximum Allowed Timestep: 0.3333`. Anything that runs before `SimRunner.Awake` (or a domain-reload-off enter-play) sees 50 Hz/0.33 s. At 0.1 s cap the engine can run **12** `FixedUpdate`s in one frame; each does `Waves.Update` + `Sim.Step` + `WindBegin` delegate + `Stepped` event (`:98-107`). If one step costs >1/120 s on a slow machine, frame time grows and each frame demands more steps. *Fix:* set `Fixed Timestep = 0.008333333` and `Maximum Allowed Timestep = 0.05` in `TimeManager.asset` (not only at runtime); keep the `Awake` assignment as a belt-and-braces; add a per-frame step budget (drop interpolation catch-up beyond 6 steps and log once).

**P0-3. `Time.fixedDeltaTime` is written at runtime in `Awake`** (`SimRunner.cs:49`) — this is a global side effect that changes every other fixed-time consumer (Cinemachine, anything physics) and persists after leaving Play in the editor session only until domain reload, but with Enter-Play-Mode-Options (reload off) it leaks across sessions. Same root cause as P0-2; fix together.

**P0-4. NaN containment in the sim is only checked at `Reset`** — `FoilSim.cs:248-249, 274` (`IsFinite` used for `Px/Pz` only). Nothing in the grep shows a per-step `IsFinite` check on `St.*` after integration, and `Out.*` is cast straight to `float` into `SimToUnity.BoatPose` (`SimRunner.cs:105`) and into `transform`s/uniforms. One NaN in a double state poisons pose, camera and every `Shader.Set*` for the rest of the session (NaN transform = invisible world, unrecoverable without reset). *Fix:* after `Sim.Step`, `if (!o.IsFinite()) { Debug.LogError(...); ResetBoat(); return; }` where `IsFinite` checks `Px,Pz,U,W,Vy,P,Q,R,Roll,Pitch,Psi`; and clamp in `BoatPose`.

**P0-5. 157 string-keyed material/shader property accesses per frame vs 15 `Shader.PropertyToID` uses.** Hot site: `EnvironmentView.cs:324-404` (`LateUpdate`) does ~30 `w.SetFloat("u…")`/`SetVector("u…")` plus `_water.GetVector("uMoonDir")` every frame; same pattern in `FantasyMapView`, `FoamTrails`, `FwClouds`, `FirewatchView`. Each string → `Shader.PropertyToID` hash lookup per call. *Not a GC allocation*, but it is measurable CPU on the main thread every frame. *Fix:* `static readonly int ID_Time = Shader.PropertyToID("uTime");` for each, or better one `MaterialPropertyBlock`/global uniform push. Also replace `GetVector("uMoonDir")` by reading the value the driver already computed.

---

## 3. P1 — High impact / port debt

**P1-1. SRP Batcher incompatibility for water/sky/atmosphere/foam shaders.** `Water.shader`, `Atmosphere.shader`, `Sky.shader`, `FwSky.shader`, `FwClouds`(has CBUFFER? no `Properties`-driven), `FoamTrails.shader`, `FineSpray.shader`, `WakeSim.shader`, `FantasyWater.shader`, `Godrays.shader` have `HLSLPROGRAM` but **no `CBUFFER_START(UnityPerMaterial)`** (grep: only `BoatLit`, `BoatSail`, `FantasyFx`, `FantasyParticles`, `FantasyTrail`, `LandmarkGlows`, `Terrain`, `TerrainGround` declare one). Uniforms (`uWaveA`, `uTime`, `uContacts`…) are declared in `Generated/WaterFS.hlsl`-style includes outside any cbuffer and set via `Material.SetFloat("u…")` with no `Properties` entry. Result: those materials fall back to the non-SRP-Batcher path. For a handful of full-screen/large objects the batch count is small, so this is **P1, not P0**. Fix only if profiling shows SetPass/CPU render thread cost: declare `Properties`, wrap in `UnityPerMaterial`. Arrays (`uWaveA[…]`) cannot live in UnityPerMaterial — keep them global (`Shader.SetGlobalVectorArray`) and say so.

**P1-2. URP asset (`Assets/Settings/PC_RPAsset.asset`) costs.** `m_RequireDepthTexture: 1`, `m_RequireOpaqueTexture: 1` always on (`:22-23`) even when water refraction is off (`_FL_REFR` keyword exists in `Water.shader`); `m_SupportsHDR: 1`; `m_MSAA: 1` (off) so aliasing on water edges/rigging is solved by nothing (no TAA/FXAA either, unverified); `m_ShadowDistance: 1200`, 4 cascades, 2048 map (`:46-58`) — 2048² across 1.2 km is ~0.6 m/texel on the farthest cascade and 4 cascades × all boat/shadow casters. *Fix:* drive depth/opaque from the quality tier (`UniversalRenderPipelineAsset` per Quality level, or camera `UniversalAdditionalCameraData.requiresDepthTexture`), cut shadow distance to what the cascade resolution justifies (~300–500 m), pick MSAA 4x or SMAA.

**P1-3. Hot path `FoilLabHud.OnGUI` (`FoilLabHud.cs:47-70`)** builds ~6 interpolated strings + `RoundToInt` per `OnGUI` call; `OnGUI` fires at least twice/frame (Layout + Repaint) plus input events. That is steady GC (several hundred bytes/frame). The project already uses UI Toolkit (`FoilLabPanel`, `FoilLabMenu`, `FoilLabGraphicsPanel`). *Fix:* move HUD into the existing UIDocument, update labels at 10 Hz from `SimRunner.Stepped`, cache the `StringBuilder`. Same for `WaterStyleControls.OnGUI` (debug only: wrap in `#if UNITY_EDITOR || DEVELOPMENT_BUILD`).

**P1-4. Burst job exists but is unused.** `WaveSampler.cs` (`WaveHeightJob : IJobParallelFor`, `Allocator.Persistent`, correct `Dispose`) is explicitly "Not used by FoilSim". Hull/foil queries inside `FoilSim` (`Surf` → `Waves.HeightAt(...)`, `FoilSim.cs:279`, called per hull point, per foil segment, per step at 120 Hz) run single-threaded managed double math. *Do not* convert the sim to Jobs: determinism and golden parity are the project's invariant; the single-boat point count (tens) is far below job-scheduling break-even. Burst/Jobs is justified only for **AI fleets, wake/spray probes, and `FoamTrails`**, which is where `WaveSampler` is aimed. Keep as is until a multi-boat feature exists. `Schedule()` also calls `waves.Fade()` (a managed delegate) on the main thread per point, which caps the gain.

**P1-5. `JsonUtility` on jagged arrays — already known failures** (`HANDOFF.md`): ClassBake 9, FantasyBake 10, LakeQueries 4, Clouds 1 test failures. `FwClouds.BuildCluster(0,false)` returns `h.Length = 0` (logic bug) and `DistanceToShore` is 1–9 % off golden. These are **correctness bugs in shipped code paths**, not test noise. Sequence in HANDOFF.md is sound.

**P1-6. Hard-coded tuning vs ScriptableObject.** Positive: `FoilLabSimSettings`, `BoatTuningPreset`, `MapEnvironmentProfile` exist. Gaps: boat classes are code (`Runtime/Sim/BoatClasses.cs`, `Foils.cs`, `BoatParams.cs` — `sealed class` data bags), and the camera presets are a hard-coded `CFG[]` table (`CameraRig.cs`), shader-side constants live in generated HLSL. This is acceptable *while parity with the web build is the goal*; it becomes a P1 the moment you want designers to author boats. Don't change before parity tests stop being the gate.

**P1-7. Assembly boundaries.** `FoilLab.Runtime` is one asmdef holding 60+ files: sim adapters, UI Toolkit panels, environment, terrain, clouds, audio, Cinemachine, URP renderer feature (`FoilLabGodraysFeature.cs`). Any edit recompiles all. `FoilLab.Sim` is clean (no engine refs) — keep it. `autoReferenced: true` on Runtime/Sim/Glb means stray `Assembly-CSharp` code can bind to them (low risk, no code in Assembly-CSharp except `TutorialInfo`).

**P1-8. Domain-reload / lifecycle.** `FindFirstObjectByType` wiring (`BoatAudio.cs:31`, `BoatCinemachineRig.cs:23`, `BoatVfx.cs:12`, `FoilLabLookSetup.cs:22`, `FantasyMapView.cs:87`, `EnvironmentView.cs:331` (every 32 frames until found)) is ordering-fragile. `SimRunner.Stepped`/`Rebuilt` are C# events: `CourseView.cs:72` unsubscribes in `OnDestroy`; **I did not verify the other subscribers** (`Stepped +=` in `FoilLabHud`, `FoilLabTelemetry`, `BoatVfx`…) pair with `-=` — grep before the refactor phase. Statics: `FantasyMapView._t16` static array is shared mutable scratch (not thread-safe, fine on main thread).

---

## 4. P2 — Polish

- **Input:** `activeInputHandler: 1` (Input System only). `FoilLabInput`/`FoilLabHud` have a `#else` legacy branch compiled out — **I checked: no runtime exception risk**. Delete the dead legacy branches to remove the trap; replace polling `Keyboard.current[...]` with an `InputActionAsset` for rebinding and pad support.
- **Camera:** `CameraRig` (custom, `LateUpdate`, `Update` at `:64/:235`, interpolated sim pose) coexists with `BoatCinemachineRig`. Two camera systems; pick one. `CameraRig.Start` uses `Camera.main` (cached once; fine).
- **Float time in shaders:** `uTime` = sim time cast to `float` (`EnvironmentView.cs:354,374`). Same clock as the CPU wave model (good: no `_Time.y` vs `Time.time` drift in the water). But `float` loses sub-ms phase precision past ~2 h of sim time (`th = k·x − ω·t`, `t≈7e3 s` → ~1 ms). Wrap `t` modulo the common period or send hi/lo parts.
- **CPU double vs GPU float wave math:** same Gerstner parameters feed both (`WaterUniformDriver.cs:151-158` fills `WaveA/WaveB` from `waves.FillUniforms`). Drift sources: float world position in the shader far from origin, and the 3-step displacement inversion (`WaveSampler.cs:43`) vs the shader's iteration count — **confirm the shader uses the same 3 steps** (not read).
- **Audio:** `BoatAudio.cs` exists, `Update()` smoothing with `Time.deltaTime` (fine); verify `spatialBlend` and pooling (not checked).
- **Particles/Spray:** `FoamSprayView`/`FoamTrails`/`FantasyEffects` use preallocated arrays and `Mesh.MarkDynamic` — good; `ComputeBuffer`s in `FantasyEffects.cs:51,107` and `FantasyMapView.cs:295,448` are released in `Dispose/OnDestroy` — good.
- **Allocation hygiene in `FoilSim`:** `HullZs()` (`:55`) allocates a `new[]` if `SpringPointsZ == null` but is only called from `Reset/Build` (`:268`) — fine. Per-step allocation in `Step` not found by grep; verify with Profiler (`FoilLab.SimStep` marker exists).
- **Editor settings:** `m_SerializationMode: 2` (force text) — correct. `m_AssetPipelineMode: 1` (v1) — upgrade to v2 when convenient.
- **Dead/unsafe leftovers:** `Assets/TutorialInfo` + `ReadmeEditor.cs` template; `Temp/`, `Logs/`, `Library/` are present locally (ensure `.gitignore`).
- **Coordinate/handedness:** conversion is centralized in `SimToUnity` (e.g. `BuoysView.cs:99` flips normal `z`). That is the right pattern. `FantasyMapView.cs:410` passes `-cp.z` inline — a single hand-rolled flip outside `SimToUnity`; route it through the converter. I did not audit winding order per mesh; `BoatBake`/`Buoys` bake paths negate Z, so **winding must be flipped too** — verify `BuoysView.cs:95-105` and `FantasyMapView.cs:247-265` flip triangle order when negating Z (not confirmed).

### Verified non-issues (so you don't chase them)
- FixedUpdate sim + render interpolation is implemented correctly (`SimRunner.GetInterpolatedPose`).
- HUD legacy `Input.*` is compiled out under Input System.
- Resource ownership: Materials/Meshes/RTs/ComputeBuffers in the views are destroyed/released in `OnDestroy`/`Dispose`; `WaveSampler` disposes its `NativeArray`s.
- `JsonUtility`/GUIDs/missing scripts: scene has 0 `m_Script: {fileID: 0}` (missing-script check passed).

---

## 5. Phased Execution Plan (each: compile + Unity Console check via MCP + run `FoilLab.Tests.EditMode`)

1. **Housekeeping (no behavior change):** archive/delete outer `Assets/`; set `TimeManager` to 1/120 and 0.05 max; delete legacy-input `#else` branches. *Gate:* clean compile, tests same as baseline (24 failures → no new ones).
2. **Sim safety:** per-step finite check + reset in `SimRunner`; step-budget guard. *Gate:* new EditMode test injecting NaN; golden parity unchanged.
3. **Fix known red tests** per `HANDOFF.md` (ClassBake → LakeQueries → Clouds → FantasyBake) — these are behavior bugs.
4. **Property-ID pass:** replace string setters in `EnvironmentView`, `FantasyMapView`, `FoamTrails`, `FwClouds`, `FirewatchView` with cached IDs. *Gate:* image diff of a fixed-seed frame; Profiler `EnvironmentView.LateUpdate` before/after.
5. **HUD to UI Toolkit** at 10 Hz, no per-frame string allocs. *Gate:* GC.Alloc = 0 in Profiler Deep for the HUD.
6. **URP tuning by quality tier** (depth/opaque on demand, shadow distance, MSAA/SMAA). *Gate:* GPU frame time via Frame Debugger/Profiler on the ocean scene.
7. **(Only if profiled hot) SRP Batcher + CBUFFER for water-family shaders; assembly split `Presentation` → View / UI / Environment.**
8. **(Only with multi-boat feature) Wire `WaveSampler` for AI/wake probes.**

**Not recommended:** converting `FoilSim` to Jobs/Burst, replacing double with float, or moving boat data to ScriptableObjects before parity with the web build stops being the acceptance gate.
