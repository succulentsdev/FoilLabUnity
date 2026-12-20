# Sailborne (FoilLab-hdrp) Audit Plan

- **Checkout audited:** `C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp` (branch `hdrp-migration`, HEAD `aa9d540a`, Unity 6000.3.30f1, HDRP 17.3.0), read from the local working tree. The tree has many uncommitted edits (the audit reads those). The enclosing `FoilLabUnity` checkout is the old built-in-pipeline port and was not audited.
- **Mode:** read-only. This file is the only thing written. Scratch scripts are under the conversation's `scratch/` folder, outside the repo.
- **All paths are relative to** `Assets/FoilLab/` unless they start with `ProjectSettings/` or `Packages/`. Line numbers are from the working tree on 2026-12-20.

> [!WARNING]
> **Coverage is partial, and you should know where.** I started a six-way parallel audit. All six sub-audits died on a quota error (429) before reporting, so everything below is what I verified myself. Each item cites the lines I read, or a repo-wide grep or script result.
>
> **Covered in depth:** simulation bridge and NaN handling, lighting/weather/post ownership, UI host and legacy-UI stacks, settings stores, debug and hotkey sprawl, shader-stripping risk, build pipeline, per-frame allocations (a script scanned every `Update`, `LateUpdate`, `FixedUpdate` and `OnGUI` body), dead-class reference counts, test coverage.
>
> **Not audited line by line (see section 4, "Open leads"):** compute-shader struct and stride contracts, `WaterRealistic.shader` and `WaterFS.hlsl` cost, native resource leaks in wake/spray views, venue placement O(N²) loops, `Mesh`/`Material` lifetime in boat/sail/marina builders, audio-thread safety, and division-by-zero in `FoilSim.*` force code.
>
> Run the audit again for those areas when quota resets. I will not claim anything about them.

---

## 1. Executive Summary

### Health assessment

The core is in better shape than the surrounding layers.

- **Sim core:** `SimRunner` keeps a fixed 120 Hz double-precision step, interpolates the pose, and shares one `WaveModel` between the boat and the water shader. The shared model is guarded by `MapEnvironmentController.ApplySea` (`Runtime/Presentation/MapEnvironmentController.cs:179-181`), and AI boats are handed the same `WaveModel` (`Runtime/Presentation/AiRaceController.cs:118`). The Realism model has a rollback guard.
- **Hot-path GC:** a script scan of every per-frame method found very little allocation. The real hits are listed in P1-07 and P1-08.
- **Test suite:** large (about 100 EditMode files) and covers physics, waves, weather, venues and parity.

The risk is in the layers around the core:

1. **Silent system overrides.** Post-processing, sun and settings each have several owners, and some of them are masked.
2. **Four generations of UI.** Two of them still run in the shipping scene or are still compiled and reachable.
3. **Dev tools that ship in the player.** Several have no compile-time guard.
4. **Release plumbing that depends on a build-time fixup.** The checked-in `FoilLabShaderRefs.asset` is stale.
5. **A recovery path for non-finite physics that is much weaker for the Legacy model.** Legacy is the code default in `FoilLabSimSettings`, but the scenes' `Data/SimSettings.asset` sets Realism (see L-10, resolved), so this bites only when Legacy is picked at runtime.

### Top 5 highest-impact issues to fix first

| # | ID | One line |
|---|---|---|
| 1 | **P0-01** | Every map profile's bloom override is silently overridden by `SkyWeatherController`'s priority-100 Bloom, and a code comment asserts the opposite. |
| 2 | **P0-02** | (Lower impact than first thought: the shipping scene runs Realism, see L-10.) A non-finite sim state under the Legacy model has no rollback. `SimRunner` rebuilds the whole sim (new `WaveModel`, teleport to the start pose). Its finite check also covers fewer fields than the Realism guard. |
| 3 | **P0-03** | Dev hotkeys collide (F4, F6 and F8 each have more than one owner), and some dev `OnGUI` code leaks textures and allocates every event. **Shipping the dev tools is intended (Grant, 2026-12-19), so they stay in every build.** |
| 4 | **P1-01** | Eight shaders reachable only through `Shader.Find` are missing from the checked-in `FoilLabShaderRefs.asset` and `GraphicsSettings.asset`. They survive only if the build goes through `FoilLabBuild`. `HarborLights` fails silently. |
| 5 | **P1-02** | The legacy `FoilLabPanel` stays enabled and ticking, hidden, in the shipping scene, and allocates strings every frame. The runtime sweep disables its siblings but not this one. |

### Inventory: overlapping systems and debug tools

**Which survives:** the system to keep, the one to demote (behind `#if UNITY_EDITOR || DEVELOPMENT_BUILD`), and the one to delete.

| Area | System A | System B / C / D | Overlap evidence | Survivor | Action |
|---|---|---|---|---|---|
| Bloom writers | `SkyWeatherController` runtime volume (`Runtime/Presentation/Weather/SkyWeatherController.cs:251-254`) | `MapEnvironmentController.ApplyBloom` (`Runtime/Presentation/MapEnvironmentController.cs:204-212`); `FirewatchView` (`Runtime/Presentation/FirewatchView.cs:132-145`); `GraphicsTuningPanel` (`Runtime/Presentation/Look/GraphicsTuningPanel.cs:78-82, 135`) | All three write the first scene-Volume Bloom. The sky volume's priority is 100 and its Bloom parameters are overridden. | `SkyWeatherController` owns Bloom | Route the profile and tuning values into it (P0-01). |
| Sun and light owner | `SkyWeatherController` (saves and restores the scene light, `:98`) | `EnvironmentView.mainLight` (`Runtime/Presentation/EnvironmentView.cs:34`, gated by `ExternalSky`, `:217`); `MapEnvironmentController.ApplyOnce` (`:190-199`) | Three writers to the same `Light`. Ownership is a static bool. All 14 profiles have `overrideSun: 0`, so the third path is dead by data. | `SkyWeatherController` | See P1-10. |
| Menu and HUD | **Helm** menu (`Runtime/SailingSimUI/Helm/*`) plus **`SiteHud`** in-game (`SailingSimUIHost.cs:187-190, 287`) | Gen 1: `FoilLabMenu`, `FoilLabHud`, `FoilLabPanel`, `FoilLabTelemetry`, `FoilLabGraphicsPanel`, `FoilLabOptionsScreen`, `FoilLabWorldMap`. Gen 2: `MainMenuController`, `SailingHUDController`, `BoatShowroomController`. Gen 3: `SiteMenu`, `FleetStage`, `WorldMapStage`, `WorldMapUI` (only if env `FOILLAB_UI_LEGACY=1`). | Gen 1 components are in `FoilLab.unity` (`:150, :201, :441`). Gen 2 is never instantiated at runtime (only by editor menu items). Gen 3 is reachable only through an env var. | Helm + SiteHud + `PauseMenuController` | P1-02, P1-03. |
| Settings stores | `FoilLabSettings` (prefix `foillab.opt.`, `Runtime/Presentation/FoilLabSettings.cs`) | `SailingSettings` (prefix `SailingSim.`, `Runtime/SailingSimUI/Data/SailingSettings.cs`) | Two camera-sensitivity keys. In-game input reads one (`FoilLabInput.cs:50`), the showrooms read the other (`LiveBoatShowroom.cs:59`). Two master-volume keys, bridged by hand (`SailingSettings.cs:67`). | One store | P1-04. |
| Audio | `SailingAudioController` (in scene) | `BoatAudio` plus `ProceduralAudio`, added by `FoilLabGame.cs:37-41` only if the first is absent | `ProceduralAudio` is referenced only by `BoatAudio`. | `SailingAudioController` | P2-02. |
| Dev hotkeys | See the collision table in P1-05 | F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12 | Collisions on F4, F6, F8 | A single dev-input registry | P1-05. |
| Debug HUD / OnGUI | `BoatDebugHud` (guarded, `:34-37`), `SkyWeatherPanel` (guarded via `WeatherDriver.cs:70-72`), `GraphicsTuningPanel` (guarded, `:53-58`), `WaterStyleControls` (guarded, `:117-127`) | `FpsCounter`, `WakeWaveSimulator`, `SkyWeatherController.OnGUI`, `R2akRace.OnGUI`, `WaterVisualTuner.OnGUI`, `EnvironmentView.OnGUI` | Mixed guarding policy. | Guard all dev overlays the same way. | P0-03. |
| Wake / spray | `WakeParticleView` (+ `WakeFoamParticles.compute`), `WakeWaveSimulator` (F12 Legacy vs Spectral) | `WakeFieldView`, `KelvinWakeView`, `FoamTrails`, `LocalHullFluid`, `BowSheetView`, `ChineSprayView`, `HullRollView`, `SprayClumpView` | **Not audited** (open lead L-03). `WaterUniformDriver.EventSprayGain` and `PierceSprayGain` already exist to stop double-throwing (`Runtime/Presentation/WaterUniformDriver.cs:130-136`), which is a symptom. | n/a | Needs the next pass. |

---

## 2. Detailed Findings

### P0: Critical

- **[P0-01] Bloom is written by four systems, and the profile and tuning writes are masked** (`P0` | Silent system override)
  - **Location:**
    - `Runtime/Presentation/Weather/SkyWeatherController.cs:251-254`. Adds a Bloom override with intensity 0.085, threshold 1.15 and scatter 0.54 to the runtime volume with priority 100 (`:176`).
    - `Runtime/Presentation/MapEnvironmentController.cs:204-212`. `ApplyBloom` skips volumes under `SkyWeatherController` (`:209`) and edits the scene Volume's Bloom instead.
    - `Runtime/Presentation/FirewatchView.cs:132-145`, `Runtime/Presentation/Look/GraphicsTuningPanel.cs:78-82, 135`. Same scene Volume. The panel carries the comment "the runtime sky volume has no Bloom" at `:81`, which is false per `SkyWeatherController.cs:251`.
    - `Resources/MapProfiles/*.asset`: all 14 profiles have `overrideBloom: 1`.
  - **Problem:** HDRP resolves overlapping volumes by priority, and a higher-priority parameter with `Override(...)` wins. With the physical sky on (the default, `SkyWeatherController.cs:38`), every bloom value the profile, Firewatch palette or F4 tuning panel writes is shadowed by the sky volume's three overridden Bloom parameters. The panel's own code is written against an assumption that the code contradicts.
  - **Impact:** Per-venue bloom tuning has no effect. The F4 panel's Bloom sliders do nothing while the physical sky is on. Any visual comparison or look-dev of bloom is misleading. This is silent because nothing logs it.
  - **Proposed Fix:**
    1. Make `SkyWeatherController` the single Bloom owner. Add `public float bloomIntensity, bloomThreshold, bloomScatter` and a setter.
    2. Have `MapEnvironmentController.ApplyBloom`, `FirewatchView` and `GraphicsTuningPanel` call that setter instead of searching for "the first Volume with a Bloom".
    3. Delete the `FindObjectsByType<Volume>` bloom searches.
    4. Add an EditMode test: apply a profile with `bloomIntensity = X`, evaluate the resolved Bloom, and assert it equals X.

- **[P0-02] A non-finite sim state under Legacy has no rollback, and the fallback is a full rebuild with a weaker check** (`P0` | Physics stability)
  - **Location:**
    - `Runtime/Sim/FoilSim.cs:492-503`. `Step` sends Legacy (non-small-cat) straight to `StepCore`, bypassing the guard.
    - `Runtime/Sim/FoilSim.Realism.cs:37-52`, `Runtime/Sim/Boat/FoilSim.Guard.cs:93-117`. The `Snapshot`/`StateFinite`/`Restore` guard runs only inside the Realism path.
    - `Runtime/Presentation/SimRunner.cs:183-188, 197-201, 247`. Fallback: `IsFinite(o)` then `ResetBoat()` then `Build(Sim.Boat.Id)`.
    - `Runtime/Presentation/FoilLabSimSettings.cs:17`. `physicsModel` defaults to `Legacy` in code, **but** `Assets/FoilLab/Data/SimSettings.asset:34` sets `physicsModel: 1` (Realism), and both `FoilLab.unity` and `LookDev_Sailing.unity` reference that asset. Legacy runs only when switched at runtime.
  - **Problem:**
    - Under Legacy there is no per-step rollback. A NaN is only caught after `Sim.Step` and `Stepped?.Invoke` has not yet run.
    - `ResetBoat` calls `Build(Sim.Boat.Id)` with no position (`SimRunner.cs:247`, `:67`). This creates a new `WaveModel`, stops and restarts the spectral worker threads (`:70, :73-74`), reloads the tuning from `Resources` (`:80`) and fires `Rebuilt` (`:107`). The boat returns to the venue start.
    - `SimRunner.IsFinite` sums 11 fields (`:199`). `StateFinite` checks about 20 plus magnitude limits (`FoilSim.Guard.cs:105-108`). Several guarded fields (`Flap`, `FlapI`, `MaHeave`, `MaRoll`, `MaPitch`, `Delta`) are missing from the runner's check.
    - I did not verify what protects AI boats' `FoilSim` instances. They step inside `SimRunner.Stepped` (`AiRaceController.cs:4`). The `IsFinite` check in `FixedStep` only inspects the player's output `o`.
  - **Impact:** One NaN in a Legacy session gives a visible hitch (full rebuild), a teleport to the start, and a lost race state, instead of a one-step recovery. A NaN confined to a state field outside the 11-term sum can persist and leak into the view for steps.
  - **Proposed Fix:**
    1. Move `Snapshot`/`StateFinite`/`Restore` to wrap `Step` for all models (call it from `FoilSim.Step`, not only `StepRealism`).
    2. Make the runner's `IsFinite` delegate to the same `StateFinite()` through a public `FoilSim.IsStateFinite`.
    3. On failure, `Restore()` in place and log once per second. Reserve `Build` for a second failure within a step.
    4. Apply the same guard to AI `FoilSim` instances (`RaceSetup.MakeAi`).
    5. Add an EditMode test that injects NaN into `St.Px` and asserts one `Step` recovers on both `PhysicsModel` values.

- **[P0-03] Dev overlays and hotkeys with no compile-time guard ship in release players** (`P0` | Debug sprawl / ship-readiness)
  - **Location:**
    - `Runtime/Presentation/FpsCounter.cs:38-45, 50, 53-61, 103-112`. `BeforeSceneLoad` installer with no `#if`. Visible by default (`PlayerPrefs.GetInt(PrefKey, 1)` at `:50`). F11 hotkey at `:56`.
    - `Runtime/Presentation/Weather/SkyWeatherController.cs:364-365, 388-395`. F5 toggles `physical` and F2 cycles the sky, both unguarded. `OnGUI` draws a sky label.
    - `Runtime/Presentation/MapEnvironmentController.cs:225`. F6 toggles `classicClearWater`.
    - `Runtime/Presentation/WakeWaveSimulator.cs:31-46`. F12 flips the wake solver. `OnGUI` allocates a `GUIStyle` on every event while the label shows (`:46`).
    - `Runtime/Landmarks/R2akRace.cs:261-271`. `OnGUI` and a `new Texture2D(1,1)` with no guard.
    - `Runtime/Presentation/WaterVisualTuner.cs:73, 251`. F4 overlay with no guard (whether the component is instantiated in the shipping scene is not verified).
    - Contrast (correctly guarded): `BoatDebugHud.cs:34-37`, `GraphicsTuningPanel.cs:53-58`, `WaterStyleControls.cs:117-127`, `VisualPresets.cs:256-266`, `WeatherDriver.cs:70-72`. The runtime gates in `FoilLabPerfLog.cs:25` and `FoilLabMemReport.cs:21` (`Debug.isDebugBuild`) work but still compile in.
  - **Ruling (Grant, 2026-12-19):** "dont drop lookdev" and keep everything in the game that helps him develop. The LookDev scene, Test/Look-Dev mode, F-key hotkeys, drone keys, the backquote panel and the FPS counter stay in **every** build. Do not gate them behind `#if` or `Debug.isDebugBuild` unless he asks. What remains of this finding is the collisions and the leaks below.
  - **Problem:** The project's own pattern (`#if UNITY_EDITOR || DEVELOPMENT_BUILD`) is applied to some dev tools and not others. (Under the ruling above this inconsistency is not to be "fixed" by adding guards.)
  - **Impact:**
    - Players see an FPS counter by default.
    - F5 in a release build turns the physical sky off and swaps the entire lighting stack to the legacy look mid-session.
    - F6 changes water optics. F12 re-initialises the wake.
    - The unguarded `OnGUI` methods cost IMGUI layout events every frame while visible.
  - **Proposed Fix:**
    1. ~~Guard the dev tools out of release~~ (overruled, see Ruling).
    2. Hoist all dev keys into one `DevInput` registry (compiled into every build) so the F4/F6/F8 collisions are resolved in one place (see P1-05).
    3. Cache `GUIStyle`/`Texture2D` once and destroy the texture (`R2akRace.cs:267` and `FoilLabBakedStream.cs:254` allocate textures that are never released).

### P1: High

- **[P1-01] Shader stripping depends on a build-time fixup, the checked-in reference list is stale, and `HarborLights` fails silently** (`P1` | Ship-readiness)
  - **Location:**
    - `Resources/FoilLabShaderRefs.asset` (40 entries). Compared by GUID with `Shaders/*.shader`.
    - `ProjectSettings/GraphicsSettings.asset:29-41` (always-included list).
    - `Runtime/Presentation/EnvironmentView.cs:302-305`, `Runtime/Presentation/FftOceanUpload.cs:144`, `Runtime/Landmarks/HarborLights.cs:32`, `Runtime/Presentation/HullRollView.cs:93`, `Runtime/Presentation/SprayClumpView.cs:57`.
    - `Editor/FoilLabBuild.cs:45, 52-76, 130`. `RefreshShaderRefs()` is invoked from the two scripted build entry points.
  - **Problem:**
    - Missing from the checked-in list, not in `GraphicsSettings.asset`, and referenced by no `.mat`, `.unity`, `.prefab` or `.asset`: `FoilLab/BowSheet`, `FoilLab/ChineSpray`, `Hidden/FoilLab/CrestFoam`, `FoilLab/HarborLights`, `FoilLab/HullRoll`, `Hidden/FoilLab/KelvinTrack`, `Hidden/FoilLab/LensDroplets`, `FoilLab/SprayClump`.
    - Each is loaded by `Shader.Find`. A player build that does not go through `FoilLabBuild`'s refresh (File > Build, a CI step, a different build script) would strip them.
    - `HarborLights.Emit` does `if (sh == null) return;` (`HarborLights.cs:32`), so the harbor night lights vanish with no log line.
  - **Impact:** Latent. Missing bow sheet, chine spray, Kelvin wake, crest foam, hull roll, droplets and harbor lights in a build, found only by looking. The failure mode of the other seven is a `NullReferenceException` or a quiet disable.
  - **Proposed Fix:**
    1. Run `RefreshShaderRefs()` from an `IPreprocessBuildWithReport`, so every build path gets it.
    2. Commit the refreshed asset.
    3. Add an EditMode test that greps `Shader.Find("...")` literals in `Runtime/**` and asserts each is in the asset or `GraphicsSettings`.
    4. Log an error (not a silent return) when a required shader is null.
    5. Remove `Shader.Find("Standard")` and `"Unlit/Color"` fallbacks (`PlayerMarina.cs:177,183`, `R2akRace.cs:182,193`, `BoatShowroomController.cs:243`). They do not exist in an HDRP-only build and only hide the real failure.

- **[P1-02] The legacy `FoilLabPanel` stays enabled and ticking in the shipping scene, and allocates strings every frame** (`P1` | Perf / overlapping systems)
  - **Location:**
    - `Scenes/FoilLab.unity:197` (`m_Enabled: 1` for `FoilLabPanel`), `:150` (`FoilLabHud`), `:441` (`FoilLabMenu`).
    - `Runtime/SailingSimUI/Bridge/SailingSimUIHost.cs:149-150` (disables `FoilLabMenu`), `:504-517` (`HideOldUi`).
    - `Runtime/Presentation/FoilLabPanel.cs:60-215, 248-251, 314`.
    - `Runtime/Presentation/FoilLabGraphicsPanel.cs:68, 160` (`OnEnable`, `Update`).
  - **Problem:**
    - `HideOldUi` disables `WaterStyleControls`, `BoatDebugHud`, `FoilLabHud` and `FoilLabTelemetry` (`:506-509`) and sets `display: none` on every `UIDocument` root. It never disables `FoilLabPanel` or `FoilLabGraphicsPanel`.
    - `FoilLabPanel.OnEnable` builds the whole panel. Its `Update` runs every refresh closure each frame (`:250`).
    - Each slider closure formats a string each frame (`val.text = fmt(sl.value)`, `:314`, formats like `$"{v:0.0} kt"`).
  - **Impact:** About a dozen slider and segment closures plus string allocations every frame for the lifetime of the session, in a panel the player cannot see. It also makes legacy settings paths (`SetBoatClass`, `FoilLabPanel.cs:86`) reachable. It adds a second owner for `waveAmplitude`, `waveMode` and sky selection (`FoilLabPanel.cs:143-167`) next to `SiteHudHost`.
  - **Proposed Fix:** In `SailingSimUIHost.Begin`, disable `FoilLabPanel` and `FoilLabGraphicsPanel` with the others. Better, remove these components from `FoilLab.unity` (see P1-03) and keep a dev-only prefab for them.

- **[P1-03] Four UI generations, two of them dead or env-var-gated, in the build** (`P1` | Dead code / architecture)
  - **Location and evidence:**

    | Stack | Files | Status | Evidence |
    |---|---|---|---|
    | Live | `Helm/*`, `SiteHud*`, `SiteHudHost`, `PauseMenuController`, `RaceUi`, `LoadingScreen`, `HowToSailCard`, `WindInstrument`, `FleetStage` (in-game carousel) | Used | `SailingSimUIHost.cs:187-190, 213-223, 264-304` |
    | Gen 1 | `FoilLabMenu`, `FoilLabHud`, `FoilLabPanel`, `FoilLabTelemetry`, `FoilLabGraphicsPanel`, `FoilLabOptionsScreen`, `FoilLabWorldMap` | In scene, disabled or hidden at boot. `FoilLabOptionsScreen` and `FoilLabWorldMap` are referenced only by `FoilLabMenu`. | scene `:150, :201, :441`; reference counts |
    | Gen 2 | `MainMenuController` (526 lines), `SailingHUDController` (292), `BoatShowroomController` (258) | Never instantiated. `Create` has no caller. The only references are `SailingSimUISetup` menu items (`Editor/SailingSimUISetup.cs:98, 114`) and comments. | `SailingSimUIHost.cs:285-286` ("stays in the project but is no longer built here") |
    | Gen 3 | `SiteMenu` (386), `WorldMapStage` (316), `WorldMapUI` (357), `FleetUI` | Reachable only with env var `FOILLAB_UI_LEGACY=1` (`SailingSimUIHost.cs:33, 190-209`). `SiteMenu` is referenced only there. | |

  - **Impact:** About 2,300 lines of UI that compile, expose three alternative start paths (one reachable by env var in a release player), and drag along their own settings keys and hotkeys (F1 hints in `SailingHUDController.cs:108`).
  - **Proposed Fix:**
    1. Delete Gen 2 and its editor setup menu in one commit (editor-only references).
    2. Move Gen 1 and Gen 3 into a `Dev/` folder behind a scripting define, or delete them.
    3. Remove the `FOILLAB_UI_LEGACY` branch from release builds.
    4. Remove the Gen 1 components from `FoilLab.unity`.

- **[P1-04] Two persisted settings stores, with divergent keys for the same option** (`P1` | Config hygiene)
  - **Location:**
    - `Runtime/Presentation/FoilLabSettings.cs:14-39` (prefix `foillab.opt.`). Includes `"look"` (look sensitivity), `"vol"`, FOV, VSync, frame cap.
    - `Runtime/SailingSimUI/Data/SailingSettings.cs:25, 52-57, 67, 74-79` (prefix `SailingSim.`). Includes `camSens`, `master`, `quality`. Also `FoilLab.AA` and `FoilLab.Upscale` (`:39-45`), and further `foillab.menu.*` and `foillab.quality` keys in `SailingSimUIHost.cs:78`.
    - Readers: in-game look uses `FoilLabSettings.LookSensitivity` (`FoilLabInput.cs:50`). `SailingSettings.CameraSensitivity` is read only by the showrooms (`LiveBoatShowroom.cs:59`, `BoatShowroomController.cs:190`). The in-game `CameraRig` has its own serialized `helmLookSensitivity = 0.45` (`CameraRig.cs:76, 746, 765, 801`).
  - **Problem:** The same concept lives under two or three keys. Only volume is bridged (`SailingSettings.cs:67`). Which slider is live depends on which screen exposes it.
  - **Impact:** A user can set a "camera sensitivity" that does nothing in the camera that matters. Settings persist across versions under keys that no code path owns.
  - **Proposed Fix:** One `GameSettings` static facade that all screens read and write, with a one-time key migration. Keep `FoilLabSettings` and delete the other store. Make `CameraRig` read the same value.

- **[P1-05] Hotkey collisions and no registry** (`P1` | Debug sprawl)
  - **Location:**

    | Key | Users |
    |---|---|
    | F4 | `WaterVisualTuner.cs:73` overlay; `GraphicsTuningPanel.cs:113` panel; `WakeParticleView.cs:264` (with Shift) |
    | F6 | `MapEnvironmentController.cs:225` classic clear water; `R2akRace.cs:144, 148` ("F6: next route") |
    | F8 | `WaterStyleControls.cs:134` style cycle; `PlayerMarina.cs:491` teleport; `HelmMenu.cs:335` theme |
    | F2 | `SkyWeatherController.cs:365`; `UIInput.cs:24` defines `UIKey.F2` |
    | F1 | `SailingHUDController.cs:108` (dead stack) |
    | F3 | `BoatDebugHud.cs:51` |
    | F5 / F7 / F9 / F10 / F11 / F12 | `SkyWeatherController.cs:364` / `VisualPresets.cs:409` / `LookDevMode.cs:242` / `ShoreCameraBookmarks.cs:92` / `FpsCounter.cs:56` / `WakeWaveSimulator.cs:34` |

  - **Impact:** One keypress triggers two systems (F4 toggles two overlays; F6 on R2AK toggles the water mode and changes the route and restarts the race). `PlayerMarina` F8 is a gameplay teleport that shares a key with a dev style switch.
  - **Proposed Fix:** A single `DevInput.cs` (dev builds only) that owns all F-keys and a printed table (the H overlay). Move gameplay actions off F-keys.

- **[P1-06] The 120 Hz sim slows to slow-motion below 40 fps, and the comment says the opposite** (`P1` | Frame-rate dependence)
  - **Location:** `Runtime/Presentation/SimRunner.cs:5-6` (header: `maximumDeltaTime` "is set to 0.1 s"), `:56` (`Time.maximumDeltaTime = 0.025f`, "caps catch-up at 3 steps/frame").
  - **Problem:** With a 1/120 s fixed step and a 0.025 s cap, a frame longer than 25 ms advances at most 3 steps. At 30 fps the boat runs at 0.75x real time, and the wind, race clock and weather advance at different rates (weather uses `Time.deltaTime`, `WeatherDriver.cs:137`). The header comment is out of date.
  - **Impact:** On weaker hardware (the project targets Steam Deck, `SkyWeatherController.cs:137-143`) the sim goes slow-mo and race times become frame-rate dependent. This is a deliberate trade-off that nobody has surfaced.
  - **Proposed Fix:** Correct the header, make the cap a setting, and show a "slow-mo" indicator when `steps_available > steps_run`. Decide explicitly whether time trials are valid below the threshold.

- **[P1-07] `EnvironmentView.UpdateHullWetness`: string-keyed globals and per-frame wave sampling, hard-coded to one boat** (`P1` | CPU hot path / architecture)
  - **Location:** `Runtime/Presentation/EnvironmentView.cs:140-200` (string `Shader.SetGlobal*` at `:148, :194-199`; `waves.HeightAt` per station and lane at `:164-176`; `Boat.Id == "hobie16"` at `:113, :144`), called every frame.
  - **Problem:** Seven `SetGlobal*("...")` calls per frame use uncached string lookups. The loop makes `9 stations x 4 lanes` wave queries per frame plus a hull-effects inner loop (`:177-184`). Only `hobie16` uses it, and the class id is hard-coded in the view.
  - **Impact:** Constant per-frame cost for one boat class, in a 1,061-line god class. It is also a template for the next boat class that needs wetness.
  - **Proposed Fix:** Cache `Shader.PropertyToID` values as `static readonly int`. Move the logic into a `HullWetness` component driven by a per-class `HullWaterlines` capability, not an id string.

- **[P1-08] String-keyed material access every frame in sail and rig views** (`P1` | CPU hot path)
  - **Location:** `Runtime/Presentation/ClassJib.cs:171`, `Runtime/Presentation/ClassSailCloth.cs:315` (`GetTexture("_BaseMap")` per link in `Update`), `Runtime/Presentation/SailLoadDriver.cs:129, 137` (`SetColor("_BaseColor")`, `SetTexture("_BaseMap")` on a MaterialPropertyBlock per `Update`).
  - **Impact:** Small per call, but multiplied by every sail renderer and every AI boat, each frame.
  - **Proposed Fix:** `static readonly int` IDs. Skip the writes when the value is unchanged.

- **[P1-09] God classes that mix simulation glue, rendering and debug UI** (`P1` | Architecture)
  - **Location (current line counts):** `Runtime/Presentation/WaterUniformDriver.cs` (1,382), `Runtime/Presentation/Weather/SkyWeatherController.cs` (1,167), `Runtime/Sim/FoilSim.cs` (1,244, plus 9 partials), `Runtime/Presentation/EnvironmentView.cs` (1,061), `Runtime/Presentation/CameraRig.cs` (1,060), `Resources/WakeFoamParticles.compute` (1,292), `Shaders/WaterRealistic.shader` (1,650), `Runtime/Presentation/WakeParticleView.cs` (874).
  - **Problem:** `EnvironmentView` owns water mesh build, sky domes, shore data, wake views, hull wetness, GPU tier detection and an IMGUI debug HUD (`:940-957`). `SkyWeatherController` owns the volume, bakes, sun, moon, exposure and an IMGUI label.
  - **Impact:** Every change to water or sky touches a 1,000-line file with several unrelated owners. This is the structural reason P0-01 happened.
  - **Proposed Fix:** Split by owner, one extraction per batch with tests. Start with `HullWetness` (P1-07), `SkyDebugOverlay` and the Bloom/post owner (P0-01).

- **[P1-10] The sun and exposure have documented but fragile ownership** (`P1` | Competing systems)
  - **Location:** `Runtime/Presentation/Weather/SkyWeatherController.cs:98, 145-153` (saves and restores the light), `Runtime/Presentation/EnvironmentView.cs:34, 215-217` (aims `mainLight`; `ExternalSky` static), `Runtime/Presentation/MapEnvironmentController.cs:190-199`, `Runtime/Presentation/Look/VisualPresets.cs:36, 436-451` (order 410, sets weather, clock, exposure compensation).
  - **Problem:** A static `bool ExternalSky` is the arbitration. The execution orders are `WeatherDriver -110`, `SkyWeatherController -50`, `EnvironmentView 100`, `MapEnvironmentController 300`, `VisualPresets 410`. `AGENTS.md` already warns that "a selected profile can be overridden by a later startup preset". All 14 profiles currently have `overrideSun: 0`, so the third writer is idle by data.
  - **Impact:** The next profile with `overrideSun: 1` silently conflicts with `SkyWeatherController`. Order bugs show up only at runtime.
  - **Proposed Fix:** Remove `overrideSun` (and the `ApplyOnce` sun block) or route it through `SkyWeatherController`. Add a PlayMode test that loads each shipped venue and asserts the sun's rotation, intensity and the Exposure mode against expected values (this also backs `AGENTS.md`'s "confirm actual runtime values after scene load").

- **[P1-11] Build pipeline mutates project settings permanently, ships the look-dev scene, and keeps the dropped WebGL track** (`P1` | Ship-readiness / dead code)
  - **Location:**
    - `Editor/FoilLabBuild.cs:27-43, 114-128` (writes `PlayerSettings` with no restore, in the same method as `RefreshShaderRefs` and `SaveAssets`, `:45-46, 130-131`), `:236-238` (scripting defines).
    - `ProjectSettings/EditorBuildSettings.asset` lists `LookDev_Sailing.unity` next to the game scene. **This is intended (Grant: "dont drop lookdev"); not a finding.**
    - `Editor/FoilLabWebGLStreamBuild.cs` (159 lines), `FoilLabBuild.cs:114-224` (WebGL path), `Runtime/Presentation/FoilLabBakedStream.cs:47-217` (`#if !UNITY_WEBGL` branches). `CLAUDE.md` says "the WebGL track is dropped".
  - **Impact:** A build changes tracked `ProjectSettings` and leaves them dirty. Dead WebGL code complicates the build and the stream loader.
  - **Proposed Fix:** Keep the scene list as it is. Capture and restore `PlayerSettings` in `try/finally`. Delete the WebGL build and stream branches in one commit.

### P2: Cleanup and polish

- **[P2-01] Dead or inert code** (`P2` | Dead code)
  - `Runtime/Presentation/BoatCinemachineRig.cs` (46 lines): zero references anywhere in `Assets/FoilLab` (repo-wide count).
  - `Runtime/Sim/BoatClasses.cs:573-575`: `JClassWebRainbow` is declared and read but never assigned, so `JClassRainbowWeb()` is unreachable.
  - `Runtime/Presentation/WaterStyleDriver.cs` (19 lines): referenced only by `WaterStyleControls`; confirm it does anything.
  - **Fix:** Delete after a final repo-wide check (including scenes and prefabs, as in the reference-count script).

- **[P2-02] Legacy audio fallback** (`P2` | Duplicate code)
  - `Runtime/Presentation/BoatAudio.cs` + `ProceduralAudio.cs` are added by `FoilLabGame.cs:37-41` only when `SailingAudioController` is missing. `FoilLab.unity` contains `SailingAudioController`, so the fallback does not run in the main scene. `ProceduralAudio` is referenced only by `BoatAudio`.
  - **Fix:** Remove the fallback, or add a test that fails if neither controller is present. (Audio-thread safety of `OnAudioFilterRead` was not audited; see L-05.)

- **[P2-03] IMGUI texture and style leaks in dev overlays** (`P2` | Resource hygiene)
  - `Runtime/Landmarks/R2akRace.cs:267-271`, `Runtime/Presentation/FoilLabBakedStream.cs:254-258`, `Runtime/Presentation/Marina/PlayerMarina.cs:816-818` allocate `Texture2D` and `GUIStyle` once but never `Destroy` the textures. `WakeWaveSimulator.cs:46` allocates a style per event.
  - **Fix:** Cache and destroy in `OnDestroy`, or move to uGUI.

- **[P2-04] Log files and diagnostics in release** (`P2` | Debug hygiene)
  - `Runtime/Presentation/FoilLabPerfLog.cs:40-41, 74` and `WakeDiagnosticsLog.cs:102-104` write `Logs/perf.log` and `Logs/wake.log`. Both swallow IO exceptions. The perf log is gated at runtime (`:25`), so it does not run in a release player, but it is compiled in.
  - `Runtime/Presentation/SailingSimUIHost.cs:437` logs on every in-place launch.
  - **Fix:** Wrap the file loggers in `#if UNITY_EDITOR || DEVELOPMENT_BUILD`.

- **[P2-05] Time-scale owners are uncoordinated** (`P2` | Lifecycle)
  - `PauseMenuController.cs:112-113, 133`, `HowToSailCard.cs:63-64, 127, 133`, `AiRaceController.cs:56, 68` each save the previous `Time.timeScale` (each guards against 0) and restore it independently.
  - **Impact:** If two of them overlap, the first restore unpauses under the second still-open UI. I did not find a stuck-at-zero path because all three clamp a zero save to 1.
  - **Fix:** One `TimeScaleStack` with push and pop and a reason string.

- **[P2-06] Stale comments that contradict the code** (`P2` | Maintainability, only where it misleads)
  - `SimRunner.cs:5-6` (see P1-06), `GraphicsTuningPanel.cs:81` (see P0-01), `FoilLab.Runtime` header comments that reference "URP" while the project is HDRP (`EnvironmentView.cs:11`).
  - **Fix:** Correct while touching the file.

---

### Follow-up pass (2026-12-20): leads L-01 to L-07, L-09

Four read-only sub-audits, each spot-checked against the code. Nothing was run or profiled. The game's own Resources folder is 240 MB and StreamingAssets is 543 MB (measured).

- **[P1-12] `BoatDebugView` leaks meshes and materials on every rebuild** (`P1` | Resource leak)
  - **Location:** `Runtime/Presentation/BoatDebugView.cs:32-39, 58-90`. `Rebuild()` destroys only `_root`; `Mat()` makes a `new Material` whenever the serialized slot is empty (all are `{fileID: 0}` in `FoilLab.unity:391-395`). No `OnDestroy`.
  - **Impact:** About 4 meshes and up to 5 materials per rebuild. It rebuilds on `Rebuilt` and via `RebuildIfNeeded()` from `ClassBoatView`, `BoatSailsView` and `BoatBakeView`, so several times per boat swap, boarding or respawn. Freed only by the next scene load. (Rebuilds per swap estimated, not traced.)
  - **Fix:** Cache the materials once, destroy old meshes in `Rebuild()`, add `OnDestroy`.
- **[P1-13] `GlbBoatView` accumulates materials and never disposes `GltfImport`** (`P1` | Resource leak)
  - **Location:** `Runtime/Presentation/GlbBoatView.cs:196-202`, `Glb/GlbTFastLoader.cs:19-24`, `ClassBoatView.cs:318-321`.
  - **Impact:** Each swap away from a glb class and back reloads it and appends new materials to `_mats` (cleared only in `OnDestroy`); glTFast textures stay referenced.
  - **Fix:** Keep one `GltfImport` per slug and `Dispose()` it in `Forget`, destroying that slug's materials.
- **[P1-14] SprayClump binds a 48-byte-stride buffer as `StructuredBuffer<float4>`** (`P1` | CPU/GPU contract, needs a device test)
  - **Location:** `Resources/SprayClumpParticles.compute:29, 79, 113` (indexes `_Emitters[i * _EmitterStride + k]`), buffer created with stride 48 at `WakeParticleView.cs:200`.
  - **Impact:** D3D takes the SRV stride from the buffer, not the shader; a mismatch is undefined. On some drivers clumps spawn from the wrong emitter or none. Not seen in play yet, so confirm with the D3D debug layer.
  - **Fix:** Declare the real 3×float4 struct, or allocate the emitter buffer as stride 16 × count×3.
- **[P1-15] The wake stencil samples on every sea pixel** (`P1` | GPU perf)
  - **Location:** `Shaders/WaterRealistic.shader:802-853` (about 14 taps of `_WakeHeightTex`/`_WakeFoamTex` plus noise) and the legacy branch `:855-869` (5 × `WakeBicubic`, about 25 taps). The mask `wm` from `FL_WaveWakeUv` is computed but does not gate the work.
  - **Fix:** `[branch] if (wm > 0)` around both branches. Low risk, likely a measurable win at the horizon.
- **[P1-16] San Diego builds synchronously in one frame** (`P1` | Load hitch)
  - **Location:** `Runtime/Landmarks/VenueProps.cs:43-46`. `VenueDetail.Load` reads `sandiego-vis-detail.bytes` (42 MB) via `Resources.Load` + `t.bytes` (a second managed copy); `VenueHeroes.Load` streams `sandiego-heroes3.bytes` (35 MB); about 27k skyline footprints and 2.9k houses are built in the same frame. The loading bar cannot animate.
  - **Also:** `VenueHeroes.cs:554-559` always builds at least one deferred hero tile per frame, so one large tile can blow the 3 ms budget during play.
  - **Fix:** Parse on a worker (the readers are plain C#), upload meshes on the main thread over several frames behind the loading screen; split large hero tiles.
- **[P1-17] The whole prop library loads for every venue and stays pinned** (`P1` | Memory)
  - **Location:** `VenuePropLibrary.cs:69`, `PropInstancer.cs:73` (also loads `BotdPropLibrary`). 81 props, 380 dependency GUIDs, about 164 MB of mesh assets on disk, held by a static field for the session even though each prop has a `Venues` filter.
  - **Fix:** One library per venue (or Addressables); drop the static reference on scene change.
- **[P2-07] About 143 MB of unused venue data ships** (`P2` | Build size)
  - `Resources/Skylines/sandiego-detail.bytes` (46 MB), `sandiego.bytes`, `sandiego-houses.bytes` are fallbacks never read while `VenueSkyline.PreferVisFiltered = true` (`VenueSkyline.cs:21`, never set false). `StreamingAssets/baked/landmarks/sandiego-heroes.bytes` (94 MB) is superseded by v3 (`VenueHeroes.cs:94`) and read only by `VenueBakeReadTests`. Move them out of Resources/StreamingAssets or exclude them in `FoilLabBuild`.
- **[P2-08] Wake foam reset uploads 25 MB on every bake-mode toggle** (`P2` | Perf)
  - `WakeParticleView.cs:109` keeps `uint[FoamCapacity*12]` (about 25 MB managed) and uploads it at `:289` and `:423` whenever `baked != _bakeWasOn`. One-off clears also allocate 4.7 MB (`:359`) and 4 MB (`LocalHullFluid.cs:69`). Fix: a small GPU clear kernel; drop the CPU arrays.
- **[P2-09] Small leaks and dead GPU code** (`P2` | Hygiene)
  - `ClassBoatView.cs:681`: the "class stays" material is never added to `m.Mats`, so it leaks per hobie16 rebuild.
  - `AiRaceController.cs:272-273`: `_beep`/`_gun` clips are never destroyed. `BoatAudio.cs:36` fallback clips have no `OnDestroy` (fallback is not reached in either shipped scene).
  - `HullRollParticles.compute` is loaded (`WakeParticleView.cs:205`) but never dispatched. `BowSheetView` is `Enabled = false` (`BowSheetView.cs:22`) yet `Push` runs every frame. `WakeFieldView`/`WakeMaskView` hold RTs that sit idle on the realistic path.
  - `SailingAudioController.UseProfile` (`:136`) regenerates about 49 s of noise on the main thread per class change; cache it.
- **[P2-10] Theoretical sim domain errors (bad class data only)** (`P2` | Robustness)
  - `FoilSim.Realism.cs:75-77` chord 0 gives NaN `kappa`; `FoilSim.cs:660` `(FrFull - FrStart)` unguarded on the Legacy path (guarded at `FoilSim.Hull.cs:498`); `FoilSim.cs:90, 1142`, `Foils.cs:227-228` divide by config values; `Foils.cs:198` `Acos` unclamped. Fix: `Max(1e-6, …)` / clamp, plus a class-data validation test.
- **Leads closed with nothing found:**
  - **L-01 (rest):** every other buffer stride, kernel name, dispatch ceil-division and the `uFft` uniform packing match.
  - **L-02:** the live sea pass has 4 variants (+1 prepass). Main per-pixel cost is the FFT normal (about 24 aniso samples); the 10 moment samples in `FL_FftCov` run even when `_LeanK = 0` (gate it, P2). `Water.shader`'s 16 legacy `ForwardOnly` variants still compile but are disabled at runtime.
  - **L-03 / L-09:** all wake/spray views, `WakeWaveSimulator` and `WaterVisualTuner` are created in `EnvironmentView.Awake` (`:263-307`); none is serialized in the scene. `WakeSpectralField` runs only with env `FOILLAB_PHYSICAL_WAKE=1`.
  - **L-04 (rest):** boat swap disposes the old `SpectralOcean` and joins its workers (`SimRunner.cs:70`, `SpectralOcean.cs:465-477`); every wake/spray view is released in `EnvironmentView.OnDestroy`. `RuntimeLeakGuard` is editor-only, so it is no safety net in players.
  - **L-05:** no `OnAudioFilterRead`/`PCMReaderCallback` anywhere; all audio is pre-built clips. No threading risk.
  - **L-06:** every input reachable in normal play (rest, zero apparent wind, hull clear of water, dt = 0) hits an existing guard.
  - **L-07 (rest):** keep-out checks are grid-indexed and rejection sampling is bounded. Remaining O(N²)-ish spots are P2: `CdaProps.cs:557-565` dock scan, `VenueHouses.cs:236` `host.Find`, `VenueDetail.cs:166-169` overlay test.
- **Still unconfirmed:** real load times (read the `[VenueProps]` BuildStep log on San Diego and CdA), `SpectralOcean.Dispose` join hitch on swap, `FoilLabSeaWater.shadergraph` + `FoilLabHdrpOcean.mat` sitting in Resources (probably dead), `_Hits`/`_Landings` reset ordering, `SetInts` on an `int4` under Vulkan, Legacy `Tan(Th)` near pitch-pole.

## 3. Phased Execution Plan

Order is by dependency and blast radius: guards and tests first, deletions after, refactors last.

### Batch 1: Safety nets (no behavior change)
- **IDs:** new tests for P0-01, P0-02, P1-01, P1-10.
- **Work:**
  1. EditMode test: every `Shader.Find` literal in `Runtime/**` is in `FoilLabShaderRefs` or `GraphicsSettings`.
  2. EditMode test: NaN injected into `St.Px` recovers on both models (will fail until Batch 3).
  3. PlayMode test: resolved HDRP Bloom equals the profile's (will fail until Batch 3).
  4. PlayMode test: per venue, sun and Exposure values.
- **Risk:** none (tests only). Expect two or three red tests, which document the bugs.
- **Verify:** run the existing EditMode suite first for a baseline (`AGENTS.md` command with no filter). Failures must match the baseline plus the new red tests.

### Batch 2: Release hygiene
- **IDs:** P0-03, P2-03, P2-04, P1-05 (registry only), P1-11 (build restore, scene list).
- **Work:** add a `DevInput` registry (kept in every build) that resolves the F4/F6/F8 collisions, fix the `OnGUI` texture/`GUIStyle` leaks, `IPreprocessBuildWithReport` for shader refs (closes P1-01 as well), restore `PlayerSettings` in `finally`. Do **not** guard out dev tools or drop `LookDev_Sailing` (Grant's ruling, see P0-03).
- **Risk:** low. Check the `FOILLAB_INPUT_SYSTEM` define is still set in player builds.
- **Verify:**
  1. Build a **non-development** Windows player. Confirm every dev tool still works (FPS overlay, F-keys, LookDev scene) and each key does one thing.
  2. Confirm that all 8 shaders from P1-01 are present (open the water wake, bow spray and harbor lights in the player).
  3. Confirm the LookDev scene is still in the player.
  4. Check `git status` after the build: `ProjectSettings` unchanged.

### Batch 3: Correctness fixes
- **IDs:** P0-01, P0-02, P1-06, P1-10.
- **Work:** single Bloom owner. Wrap `FoilSim.Step` with the finite guard for all models and for AI boats. Make the time-step cap a setting with a slow-mo indicator. Remove or reroute `overrideSun`.
- **Risk:** **visual change.** Bloom values that were being masked will now take effect. Every venue's look may shift. Physics: the guard adds a snapshot copy per step (28 doubles), so measure the cost.
- **Verify:**
  1. The Batch 1 tests go green.
  2. `FleetPhysicsBenchmarkTests`, `GoldenParityTests`, `PhysicsGatesTests`, `RealismGatesTests` are unchanged.
  3. Capture San Diego sunset with `Tools/CaptureSanDiego.ps1 -Sun 7 -CheckShadows` before and after (new output directories), plus `-Sun 42` for daylight and one Coeur d'Alene check, as `AGENTS.md` requires. The bloom change should be visible and intentional. Review all frames.
  4. Check the sim step timing in the Profiler (`FoilLab.SimStep`).

### Batch 4: UI and settings consolidation
- **IDs:** P1-02, P1-03, P1-04, P2-05.
- **Work:** disable then remove Gen 1 from the scene. Delete Gen 2 and its editor menu. Gate or delete Gen 3. One settings facade with key migration. `TimeScaleStack`.
- **Risk:** **highest blast radius.** Scene edits to `FoilLab.unity` (a merge hazard with `LookDev_Sailing.unity`). Anything that calls `FindFirstObjectByType<FoilLabPanel>` or similar (`SiteHudHost.cs:39-43`, `FoilLabMenu`) must be checked. Do the scene change in its own commit.
- **Verify:**
  1. PlayMode smoke: boot, Helm menu, launch a venue, pause, change boat, return to menu, relaunch (scene reload and in-place paths: `SailingSimUIHost.cs:274, 419, 425`).
  2. Check cursor lock and `Time.timeScale` after each transition.
  3. Compare GC allocations per frame in the Profiler (expect the `FoilLabPanel` strings to disappear).
  4. Settings: change each option, restart, and confirm it persists and takes effect (look sensitivity, volume).

### Batch 5: Dead code removal
- **IDs:** P2-01, P2-02, P2-06, WebGL half of P1-11.
- **Work:** delete files that have a verified zero-reference count (re-run the reference script with scenes and prefabs). Keep `.meta` files moving with their assets.
- **Risk:** low if Batch 4 is done. Fantasy venues are out of scope per `AGENTS.md`; the deletion list above does not touch them.
- **Verify:** project compiles in the Editor and in a build, EditMode suite matches the Batch 1 baseline, no missing-script warnings when opening both scenes.

### Batch 6: Hot-path cleanup and decomposition
- **IDs:** P1-07, P1-08, P1-09.
- **Work:** cache property IDs. Extract `HullWetness`, then `SkyDebugOverlay`. Make per-class capabilities data, not id strings.
- **Risk:** medium. Water shader globals feed several passes. Property names must not change.
- **Verify:** `WaterShaderCompileTests`, `RenderWaterContactTests`, `GerstnerGpuParityTests`, `WaveProfileSyncTests`. Before and after look captures. Profiler: GC Alloc per frame and `EnvironmentView.Update` time.

### Batch 7: Follow-up findings
- **IDs:** P1-12 to P1-17, P2-07 to P2-10.
- **Work:** fix the boat-view leaks (P1-12, P1-13, P2-09) and the SprayClump stride (P1-14) first, since they are small and local. Then gate the wake stencil (P1-15). Venue loading (P1-16, P1-17, P2-07) is the largest piece; do it in its own batch.
- **Verify:** swap boat class 10 times in a player and watch the Profiler's material/mesh counts stay flat; run with the D3D debug layer on for P1-14; compare GPU frame time looking at the horizon before/after P1-15; time San Diego load from the `[VenueProps]` log.

---

## 4. Open leads (all followed up 2026-12-20, see the follow-up pass in section 2)

These are things I saw or suspect but did not prove. Treat them as questions for the next pass.

| ID | Lead | Where to look first |
|---|---|---|
| L-01 | CPU/GPU contract drift: compute buffer strides and struct layouts versus HLSL structs. | `Resources/*.compute`, `WakeParticleView.cs`, `LocalHullFluid.cs`, `FftOceanUpload.cs` |
| L-02 | `WaterRealistic.shader` (1,650 lines) and generated `WaterFS.hlsl` per-pixel cost and variant count. | `Shaders/WaterRealistic.shader`, `Shaders/Generated/WaterFS*.hlsl`, `multi_compile` lines |
| L-03 | Which wake and spray systems are active versus abandoned (about 20 classes). | `EnvironmentView.cs:80-102, 280-320` instantiation list |
| L-04 | Native resource release (`ComputeBuffer`, `RenderTexture`, `Texture2D`, `Mesh`, `Material`) on boat swap, venue reload and `OnDisable`. `SimRunner.SwapBoatClass` creates a new `WaveModel` and spectral worker threads each time (`SimRunner.cs:67-79`, `SpectralOcean.cs:132-136`), so check the old model is released. | `ClassBoatView`, `BoatSailsView`, `PlayerMarina`, `FftOceanUpload`, `RuntimeLeakGuard` |
| L-05 | `OnAudioFilterRead` thread safety and `AudioClip.Create` lifetimes. | `BoatAudio.cs`, `ProceduralAudio.cs`, `SailingNoiseClips.cs` |
| L-06 | Division by zero and domain errors (`Acos`, `Asin`, `Sqrt`, `Pow`) in force code. | `FoilSim.Hull.cs`, `FoilSim.Aero.cs`, `Foils.cs`, `HobieSails.cs`, `SmallCatBuoyancy.cs` |
| L-07 | Venue build cost and O(N²) keep-out and route checks; `Resources` footprint (HDRI, `VenuePropLibrary`) and synchronous loads at startup. | `VenueProps.cs`, `CdaProps.cs`, `ShoreBoulders.cs`, `VenueHeroes.cs`, `Resources/` |
| L-08 | `AiRaceController.cs:115-120` applies the player runner's `Tuning` (`_runner.Tuning`) to every AI boat. **Resolved, not a bug:** `cls = sim.Boat.Id` (`AiRaceController.cs:85`), so AI boats are always the player's class. | `AiRaceController.cs:107-126`, `RaceSetup.MakeAi` |
| L-09 | Whether `WaterVisualTuner` and `WakeWaveSimulator` are instantiated in the shipping scene (they are not among the components serialized in `FoilLab.unity`, so they are probably added at runtime). | `EnvironmentView.cs` (`AddComponent` calls) |
| L-10 | Default `PhysicsModel`: `FoilLabSimSettings` defaults to Legacy, but the settings asset serialized in the scene may override it. **Resolved:** `Data/SimSettings.asset:34` sets `physicsModel: 1` (Realism) and both scenes use it, so P0-02 applies only after a runtime switch to Legacy. | `Scenes/FoilLab.unity` SimRunner block, the `FoilLabSimSettings` asset |

---

## 5. Evidence notes

- **Dead-class counts** came from a script that counts, for each class name, the number of other `.cs`, `.unity` and `.prefab` files that mention it as a word (tests excluded). Counts include comments, so a count of 1 to 3 is a reason to look and not proof of use. Items I call dead (`BoatCinemachineRig`, `MainMenuController`, `SailingHUDController`, `BoatShowroomController`) additionally had `AddComponent`/`Create` call sites checked.
- **Hot-path scan** brace-matched `Update`, `LateUpdate`, `FixedUpdate` and `OnGUI` bodies and flagged `Find*`, `GetComponent`, string-keyed property calls, LINQ, string interpolation and `new` of common allocating types. Of about 70 hits, most are inside one-time init blocks or dev-only code. Only the ones listed in P1-02, P1-07 and P1-08 are real per-frame costs in a shipping path.
- **Shader coverage** was computed by resolving `FoilLabShaderRefs.asset` GUIDs against `*.shader.meta`, then scanning every `.mat`, `.unity`, `.prefab` and `.asset` under `Assets/` and `ProjectSettings/` for the GUIDs of the nine shaders not in the list. Only `ConiferFoliage` is referenced elsewhere (by materials). The four unresolved GUIDs in the asset (`fileID: -6465566751694194690`) are Shader Graph assets that my scan did not map.
- **Untouched:** every `git`-tracked and untracked file. No Unity editor was launched. I could not run any test, so every statement about test results above is a plan, not a result.
