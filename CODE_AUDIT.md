# Sailborne HDRP engineering audit · 17 December 2026

**Recommendation** — close the ocean worker leak first. Then address menu residency and verify race rendering in a player. Keep the 120 Hz physics step intact. The best first low-end rendering experiment is to disable the extra boat reflection camera and compare the same route.

## Scope and factual progress

Reviewed the live hdrp-migration checkout at 073f8fb, including local changes. The December 14 hull handoff recorded 18338ef. The later December 14 visual roadmap already credited hull wetness, bow sheets, spray and two water modes, so those are baseline work. Git counts 124 reachable commits in 18338ef..073f8fb including merges. The committed Runtime diff spans 232 files, 19,584 additions and 1,155 deletions. Some work was already present locally on the 14th. These counts measure history, not new features or speed.

- **Sailing** — 0145d65, c0d6edd and c25bd76 added H16 crew and hull response, rudder loading and spray resistance. See Runtime/Sim/FoilSim.Hull.cs:463–478 and Runtime/Sim/FoilSim.cs:650. The code applies drag at distinct hull and rudder points. Sea-trial accuracy remains unverified.
- **Handling** — 3026fad, a30972d, 031d99c and 3d32058 changed reverse assist, rail steering and chase framing. Runtime/Presentation/ManualHelm.cs:138–152 shows the separate mouse and assisted steering paths.
- **Water** — F12 now changes wide-wake solvers, so repeating December 14's F12 comparison would test something different. Runtime/Presentation/WakeWaveSimulator.cs:25–37,143–151 defaults to Legacy with a spectral opt-in. Runtime/Presentation/WakeParticleView.cs:44,191–215 keeps the particle experiment off by default. The spectral ocean for sailing is a separate system.
- **World** — e073c04 imported CDA assets and 0145d65 added San Diego night reflections. Local Runtime/Landmarks/VenueProps.cs:137 wires in harbor traffic. This last change still depends on untracked files.

**Method and limits** — inventory and pattern searches across Assets, followed by manual tracing of selected owners, callbacks, shaders, scene transitions and simulation paths. Inventory at scan time included 429 C# files, 56 shaders, 55 HLSL includes, 7 compute files and 10 scenes. ProjectSettings/EditorBuildSettings.asset:8–12 enables FoilLab and LookDev_Sailing. Packages/manifest.json:49 selects HDRP 17.3.0. File references below are relative to Assets/FoilLab unless rooted at the project. The working tree changed during inspection. Recheck line numbers before applying patches. No Unity execution, profiling, builds, tests or source edits in this audit. Costs below are source-derived estimates or test hypotheses. No measured FPS, leak slope or physics calibration is claimed.

## P0 — Fix Immediately

### 01 · A scene change can strand a spectral ocean and its thread

**Evidence** — Runtime/Presentation/FoilLabSimSettings.cs:29, Runtime/Presentation/SimRunner.cs:65–77, Runtime/Sim/Waves/WaveModel.cs:246–252, Runtime/Sim/Waves/SpectralOcean.cs:78–87,102–119,376–384,411–430. Runtime/SailingSimUI/Bridge/SailingSimUIHost.cs:263 reloads the scene.

**Impact** — rebuilding the same runner shuts down its old sea, but destroying the runner has no corresponding shutdown. The worker lambda reads the instance field _gate, capturing the ocean strongly despite its WeakReference. WorkOnce also holds the target during its idle wait. An idle worker can keep eight grid slots, spectra and scratch arrays alive and wake every 500 ms after each reload. This applies to asynchronous spectral seas.

**Fix** — call Waves?.SetSpectral(false) on runner destruction. Make disposal idempotent, signal under the lock and verify thread exit outside the lock. Remove the instance capture and move idle waiting out of the strong-reference scope if retaining the weak fallback. Do not use a blocking join under the gate.

### 02 · Venue thumbnails can consume hundreds of MiB on the menu path

**Evidence** — Runtime/SailingSimUI/Bridge/HelmBackend.cs:189–204, Runtime/SailingSimUI/Helm/HelmVenueScreen.cs:93–96,118–120, Runtime/SailingSimUI/Menu/SiteKit.cs:75–84,94 and Runtime/SailingSimUI/Menu/RuntimeLeakGuard.cs:17–25. PNG header inspection found 13 files matching Assets/StreamingAssets/menu/chart-v-*.png, all 2048 × 2048.

**Impact** — building all cards synchronously reads and decodes each available chart on first use. The static cache keeps them across scene changes. At RGBA32 each base level is 16 MiB. All 13 would be 208 MiB, about 277 MiB with full mip chains. Actual residency depends on venue availability and GPU format. LoadImage already drops the CPU copy. The editor quit guard does nothing for player residency.

**Fix** — bake separate 512 px or smaller thumbnails, load visible cards first and release menu-only references on exit. Keep full resolution only for views that require it. At 512², 13 RGBA32 base levels total 13 MiB. Verify other consumers before eviction.

### 03 · Race course materials have no HDRP shader path

**Evidence** — Runtime/SailingSimUI/Bridge/SailingSimUIHost.cs:262 exposes racing. Runtime/Presentation/AiRaceController.cs:88–91,179,194–196,208–218 builds marks and fallback boats using URP or built-in shaders. Packages/manifest.json:49 and ProjectSettings/GraphicsSettings.asset:48 select HDRP. Compare Runtime/Presentation/Marina/PlayerMarina.cs:174–183.

**Impact** — every course needs these marks. Incompatible passes can produce error materials, and a stripped player can return null for both shader lookups. Neither result was reproduced here. A missing start line or windward mark compromises the entire race.

**Fix** — reference build-included HDRP lit and unlit materials, configure HDRP color and emission correctly and validate them before starting a race. Fail setup cleanly if unavailable. Reuse those templates for proxies.

### 04 · A tracked-only handoff would break compilation and water rendering

**Evidence** — Runtime/Landmarks/VenueProps.cs:137 calls HarborLife, Runtime/SailingSimUI/Menu/SiteKit.cs:84,124 calls RuntimeLeakGuard, and Shaders/WaterRealistic.shader:199,1398 includes FoilLabWaterSurface.hlsl for both passes. Git listed Runtime/Landmarks/HarborLife.cs, Runtime/SailingSimUI/Menu/RuntimeLeakGuard.cs, Shaders/Include/FoilLabWaterSurface.hlsl, their .meta files and Assets/StreamingAssets/landmarks/sandiego-harborlife.json plus its .meta as untracked.

**Impact** — the dependencies exist locally. Sending only the tracked diff loses C# types, a shared shader include and placement data. This is a handoff blocker, not a claim that HEAD alone fails.

**Fix** — include the matching dependencies and metadata with their callers in the eventual change set. Verify in an isolated checkout. Avoid sweeping unrelated work into that change.

## P1 — High-Leverage Wins

### Native lifecycle and loading

**05 · Generated UI sprites escape editor cleanup.** Runtime/SailingSimUI/Core/UIKit.cs:68–88 and Runtime/SailingSimUI/Menu/SiteKit.cs:44–63 create HideAndDontSave sprites and textures. Runtime/SailingSimUI/Menu/RuntimeLeakGuard.cs:17–39 only destroys registered objects or qualifying FoilLab-prefixed objects. These pairs are unnamed and Sprite is outside the fallback types. Repeated domain reloads can orphan both halves. Register both explicitly, destroy sprites before textures, clear the dictionaries, and verify play cycles with domain reload on and off. Replace broad name-based destruction with positive ownership as coverage improves.

**06 · Preview terrain accumulates until the stage dies.** Runtime/SailingSimUI/Menu/WorldMapUI.cs:257 calls Runtime/SailingSimUI/Bridge/WorldMapStage.cs:254–265,273–309,333–339. Changing lakes destroys child objects but appends each 110 × 110-cell terrain mesh to the stage-wide list. A→B→A creates three meshes. MaterialOwner handles only the material. Own the generated mesh on the terrain child, never the built-in cube. Destroy it on replacement and on shader lookup failure. Release its CPU data after bounds and normals if no readers remain. Check 50 selection changes.

**07 · Local baked-file completion can defeat eviction.** Runtime/Presentation/FoilLabBakedStream.cs:59–67,91–108,142–157. A fast Task.Run read can already be complete at await. Its finally then removes the key before the caller inserts the completed task. InFlight can retain bytes after ClearCache or replay a failed result. Late reads can also repopulate a cleared cache. Publish a completion source before starting local I/O as the web path does, remove only the matching operation and invalidate stale writes with a cache generation. Test immediate success, fault, clear during load and retry.

**08 · Wake target support is optimistic.** Runtime/Presentation/WakeWaveSimulator.cs:151–183,357–363 checks render formats and kernels, then ignores Create results for five random-write textures. Runtime/Presentation/EnvironmentView.cs:679–711 chooses the solver using Supported. A failed UAV allocation can route simulation into invalid targets. Check random-write support and every allocation, release partial state and switch to the existing fallback. Inject failure on target three and verify no surviving buffers or stale globals.

**09 · Optional particle buffers are paid for while disabled.** Runtime/Presentation/EnvironmentView.cs:305,1003 and Runtime/Presentation/WakeParticleView.cs:29,44,77,128–152,206–215,526–532. On supported hardware the two particle payloads alone total 2,160,000 bytes plus a 1,440,000-byte managed reset array and auxiliary buffers. Disposal exists. Defer allocation until activation, separate capability probing from allocation and prewarm only for users who enable it. Check first-toggle latency.

**10 · Proxy materials and generated tones lack owners.** Runtime/Presentation/AiRaceController.cs:41,109–119,175–190,226–235. The fallback proxy shares one new material between hull and sail but teardown destroys only its root and templates. Generated clips also survive controller teardown until reclaimed. Store and destroy one material per proxy and release both clips on controller destruction. Test repeated fallback race starts without reloading.

### Frame time and low-end hardware

**11 · Extra HDRP capture and periodic whole-scene scan.** Runtime/Presentation/Hdrp/FoilLabPipelineGlobals.cs:295 and Runtime/Presentation/Hdrp/BoatReflectionCube.cs:15,27–59,63–81. The gate always returns true. With a valid nearby boat, a 128² face is requested every frame and mips every sixth face. Every 120 frames the code allocates a global renderer array, reads shader names and creates another array. It aggregates all qualifying boats within 60 m, so a fleet can move the center or exceed the 40 m cutoff. Bind the player renderer list on rebuild, add a real low-tier off switch and throttle other tiers. Only copy successful captures. Compare CPU render submission, GPU time and reflections in a crowded start.

**12 · Deck measurement cooks colliders synchronously.** Runtime/Presentation/DeckWalk/DeckWalkController.cs:55,201,450–506. Measurement defaults on. Temporary MeshColliders, Physics.SyncTransforms and per-cell raycasts across probes run together. The 400,000-cell guard caps cells, not cells times probes. Cleanup exists. Cache the local height grid by hull asset revision, layout and scale, or bake it offline. Preserve the runtime fallback for custom boats. Trace cold spawn and repeat resets, then walk the edges and trampoline.

**13 · Legacy wake tests every source at every texel.** Runtime/Presentation/WakeWavePlanner.cs:23–24,90, Runtime/Presentation/WakeWaveSimulator.cs:219–226,256–262 and Resources/FoilLabWakeWave.compute:83–111. At 512² × 32 stamps × 4 substeps the ceiling is 33,554,432 source tests per frame before accounting for early rejection. At 384² it is 18,874,368. These are upper bounds. Bin source bounds into tiles while retaining stamp order and full propagation. First record actual substeps and counts. Compare identical height and foam fields including window shifts.

**14 · Weak GPU detection ignores the GPU.** Runtime/Presentation/EnvironmentView.cs:279–305 and Runtime/Presentation/WakeWaveSimulator.cs:143–151. A 720p laptop with more than four logical processors gets full wake settings and local fluid eligibility. Add an explicit low-end override tied to graphics quality, then gate reflection cadence, local fluid and particle allocation together. Preserve wave sampling and steering at 120 Hz. Check 720p and 1080p separately.

**15 · Wetness scans allocate even when nothing changed.** Runtime/Presentation/DeckWetnessController.cs:49–64,83–89. The one-second check allocates a renderer array, then scans again on a count change and reads sharedMaterials arrays. Equal-count replacements can be missed without Rebuilt. Use a reusable list, refresh on model completion and reuse the same scan for any fallback poll. Verify same-count swaps and GC.Alloc.

**16 · Water fragment work extends beyond the contact area.** Shaders/WaterRealistic.shader:1229–1236 unrolls ten contact tests and computes a distance for each active contact reaching that block, even far from the boat. Gate the block with a conservative combined world-space bound and active count. Benchmark on an integrated GPU before retaining the branch. Check foil contacts at the edge and disjoint hulls.

### Physics, input and race state

**17 · One gun tick can emit both Started and Ocs.** Runtime/Sim/Race/RaceDirector.cs:47–58,69–76,82–100. Tick advances the clock and processes crossings before Gun checks the end position. A boat below the line at the gun and above it by tick end can receive Started then Ocs, leaving start time and stage populated. Interpolate position at zero, resolve OCS once, then process the post-gun segment. Test crossings before, exactly at and after zero, plus outside the pins.

**18 · Finished races keep simulating and ranking.** Runtime/Sim/Race/RaceDirector.cs:47–64 and Runtime/Presentation/AiRaceController.cs:95,109–135,151,264–275. Tick only rejects Idle. After the eight-second finish grace period the results are captured, yet AI stepping, ranking and events can continue on player ticks. Freeze scoring and detach the race tick after final events. If visible boats should sail on, separate that behavior. Assert stable standings and no post-finish scoring events.

**19 · AI lacks the player's finite-state boundary.** Runtime/Presentation/SimRunner.cs:168–189 validates player output. Runtime/Sim/Race/RaceDirector.cs:49–52, Runtime/Sim/Race/RaceBoat.cs:43–48 and Runtime/Presentation/AiRaceController.cs:126–131 advance AI and publish pose without that check. A nonfinite AI position contaminates course comparisons and view transforms. Share a finite-state validator, quarantine the affected boat before ranking or rendering and log a reproducible state. Inject NaN into one AI at a time. No spontaneous NaN was established.

**20 · UI-originated mouse presses can take the tiller.** Runtime/Presentation/ManualHelm.cs:62–64,122–142 and Runtime/Presentation/CameraRig.cs:563,581,672–704. MouseSteering is reset before its own test. The UI check runs on the press frame only. Holding RMB into the next frame bypasses it whenever input is otherwise unblocked. OnDisable leaves the static flag for the camera to read. Latch ownership on press through release, clear it on disable and focus loss, and handle rail mode separately. Test a slider drag, UI-to-water drag and disabling helm mid-turn.

**21 · Wind restoration is skipped on a simulation exception.** Runtime/Presentation/SimRunner.cs:166–170 calls the temporary wind hook, steps, then restores. If Step throws, modified controls can persist into the next tick. Put restoration in finally and preserve the original exception. Exercise with a throwing step and a known wind override.

## P2 — Safe Cleanup

**22 · Remove redundant race navigation calculations.** Runtime/Sim/Race/RaceBoat.cs:51 and Runtime/Sim/Race/RaceDirector.cs:168–172 show that the negative-stage calculation adds zero on both branches and is overwritten by −1. Runtime/Presentation/AiRaceController.cs:248–257 also reads an unused stage and chooses identical start-line text. Read NavStage once and use a single start label. Compare HUD output before start, on course and after finish.

**23 · Cache the temporary wake notice style.** Runtime/Presentation/WakeWaveSimulator.cs:36,40–47 constructs GUIStyle for each IMGUI event during the three-second notice. Cache lazily and draw the fixed rectangle on repaint. Verify toggles and timing.

**24 · Standalone showroom primitive clones.** Runtime/SailingSimUI/Menu/BoatShowroomController.cs:75,92–96,229–244,283. The water clone has teardown. Placeholder boat primitives use renderer.material.color without equivalent per-object teardown. Use a shared template with property blocks or explicit per-placeholder ownership. This is the standalone setup path in Runtime/SailingSimUI/Editor/SailingSimUISetup.cs:90–92. Verify with placeholder swaps before touching the live showroom.

**25 · Release the loading overlay background.** Runtime/Presentation/FoilLabBakedStream.cs:236–247 creates a native 1×1 texture for the loading box and destroys only the overlay object. Keep a field and destroy the texture in OnDestroy, or use a tinted shared white texture. Verify repeated uncached loads. The cost per instance is small.

### Checks that avoided false positives

- Runtime/SailingSimUI/Bridge/WorldMapStage.cs:145–148 needs readable pixels for Compress before final Apply. The separate DEM reader at lines 263–265 uses GetPixels32.

- Runtime/Presentation/WaveSampler.cs:65–70,88–94 disposes its four persistent arrays. Runtime/Presentation/LocalHullFluid.cs:229–241 and Runtime/Presentation/WakeSpectralField.cs:368–383 show explicit release paths. No blanket buffer leak was inferred from allocation counts.
- Runtime/Presentation/FftOceanUpload.cs:212–240 repeatedly updates its CPU-backed textures. Removing readability there would break later uploads. Runtime/Presentation/EnvironmentView.cs:595–599,619–621 reads then destroys its decode staging object and drops the final CPU copy.
- Runtime/Sim/FoilSim.cs:881–907 guards the apparent division by dt. A zero-time initialization does not reach it. No evidence supports changing the integrator or removing legacy wake fallback. Searches for isolated names included Unity callbacks and initialization hooks, so no entire script is recommended for deletion.

## Batched Fix Plan

1. **P0-01 · Ocean lifetime only.** Record worker count and managed memory after warm-up. Switch venue or reload ten times with spectral enabled, then repeat with it disabled. Pass when live ocean threads equal active asynchronous oceans after settling, retired grids are collectible and reset still works.
2. **P0-02 · Thumbnail assets and cache only.** Record cold menu time, maximum frame time, native texture memory and post-launch residency. Repeat with thumbnails and cycle menu → sail → menu five times. Pass when cards remain correct, no full-size charts load for thumbnails and memory plateaus.
3. **P0-03 · Race materials only.** Test match and fleet, including forced proxies, in Editor and a development player. Pass when the line, both end marks, gate and windward mark render in daylight and low sun with no shader errors.
4. **P0-04 · Dependency verification only.** Assemble the approved files and metadata in isolation. Confirm all callers resolve, import both water passes, open San Diego and run the targeted tests. No unrelated assets should enter the change set.

After these passes, prioritize race-start correctness and input ownership, then profile reflection capture and deck loading before changing wake math. Use the same H16 and F27 route, wind, camera and resolution. Record p50, p95 and p99 CPU and GPU frame times, GC bytes per frame and peak memory. Compare wake height, speed, heel and rudder response against the unchanged baseline.
