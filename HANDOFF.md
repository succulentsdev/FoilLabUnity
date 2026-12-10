## Handoff — 2026-12-08
- **Scene wiring done:** BoatSailsView.runner → Sim, ManualHelm.Manual → true, Menu sortingOrder → 10; now in this repo (FoilLabUnity). The old foil-lab-src copy is stale: see ../CLAUDE.md.
- **Clouds (1):** `FwClouds.BuildCluster(0, false)` returns `h.Length=0`, expected 28080 — logic bug in `FwClouds.cs`.
- **ClassBake (9):** `ClassTrack.ms` is `float[][]`; `JsonUtility` can't deserialize jagged arrays → null → NullRef at `TerrainParityTests.cs:49`. All bytes/golden files exist.
- **FantasyBake (10):** `fantasy-{id}.json` sidecars exist but are missing `"atmosphere"` key — schema changed or omitted on generation (`TerrainParityTests.cs:86`).
- **LakeQueries (4):** `DistanceToShore` returns values 1–9% off golden for same probe point (1455.49, 35.10) across all four lakes — logic or DEM/golden mismatch in `TerrainQueries.cs`.
- **Next step:** Fix `ClassBake` first (swap `JsonUtility` for `Newtonsoft` or flatten `ms` to `float[]` + stride), then regenerate fantasy JSONs with `atmosphere`, then investigate `DistanceToShore`.
