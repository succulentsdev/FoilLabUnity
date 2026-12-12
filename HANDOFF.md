## Handoff — 2026-12-11 (branch hdrp-migration, worktree FoilLab-hdrp)
- **Pushed earlier:** hardware animation/furl/tack-gybe/upright FPV; bow-wave sources, bow/slam/strut telemetry, wind-blown spray. **This commit (unpushed):** sail realism.
- **Files:** `Sim/FoilSim.cs` (sheet hauling `SheetStep`), `Sim/FoilSim.Aero.cs` (sail-fill lag), `Sim/BoatParams.cs`, `Sim/TuningMultipliers.cs`, `Sim/SimTypes.cs`, `BoatTuningPreset.cs`, `Resources/BoatTuning/*.asset`, `Tests/EditMode/FleetPhysicsBenchmarkTests.cs`.
- **Config (all Realism-only, 0 = off, defaults keep Legacy/golden parity):** `SheetSeconds` (2–30 s per class, trim slower under load, ease 4x faster), `SailFillTau`/`SailFillWeight`(0.5)/`SailFillStart`(0.6), `addedSurge` 3, `inertia` 1.1–1.2 heavy boats, mass x1.1–1.35 on Hobie/Nacra/AC40/AC50.
- **Found:** speed response to gusts is physically consistent (extra lag/mass barely helps); the snap was instant sheet angle. Heel auto-ease has no latch bug. Hobie 16 base mass 213 kg is low.
- **Unverified:** no Unity tests run (Unity was open). Run `GerstnerGpuParityTests`, `WaveProfileSyncTests`, `FleetPhysicsBenchmarkTests`; no in-game test-sail. `BoatCockpitKit.cs` (untracked, not mine) breaks the generated csproj until Unity regenerates it.
- **Next step:** test-sail Hobie 16, IMOCA, AC75 in Play mode and tune `sheetSeconds` / `sailFillTau` in the presets by feel.
