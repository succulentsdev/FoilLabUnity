# Gaussian-hybrid fallback layer (M1)

Code: `Assets/FoilLab/Runtime/Venue/SectorManifest.cs`, `VenueSectorReplacement.cs`. Tests: `Assets/FoilLab/Tests/EditMode/VenueSectorReplacementTests.cs`. Plan refs: 7.1 (stable IDs), 9 (opt-in replacement, hide only after valid), 12 M1 (fallback).

## Contract
- **Manifest**: `SectorManifest` is JsonUtility JSON with the same snake_case fields as `Tools/VenueCapture/sector.schema.json`. `Validate()` enforces the schema's required rules (schema 1, slug venue/sector, `range_m` [min,max], unique non-empty `surface_ids`, non-empty `fallback`). `outputs` is free-form in the schema; only `mode_b_atlas`, `mode_c_atlas`, `proxy_mesh` are typed.
- **Component**: `VenueSectorReplacement` is keyed by surface ID. It is inert: `optIn=false` and `mode=A_Existing` by default, no scene edits, nothing runs until a loader calls `Configure`, `RegisterOriginals`, `SetCell`, then `Apply()`.
- **Modes**: A existing (restore all), B direct (`meshB`/`textureB`), C hybrid (`meshC`/`textureC`), D live (not implemented here; behaves as A, isolated per plan 9).

## Fail-safe rules
- A surface is swapped only when its cell has a mesh (vertices, UV per vertex, finite bounds) and a texture (non-zero size). Missing or invalid cell, missing shared material, invalid manifest, or opt-out: originals are not touched. Status per ID: `Original / Replaced / MissingCell / InvalidCell`.
- Replacement renderer is created and configured before the original is disabled. Only renderers this layer disabled are re-enabled by `Restore()`.
- One shared material per sector; per-surface texture goes through a `MaterialPropertyBlock` (no per-building clone, batching-friendly).
- `OnDestroy` runs `Restore()` and destroys meshes/textures of cells flagged `owned`, and the material only if `ownsMaterial`. Loader-owned assets are never destroyed.

## Not done (deliberately)
Loading from disk/StreamingAssets, hooking into the venue lifecycle, atlas UV assignment, reflection-proxy sharing between main and mirror camera, shadow-caster handling of the replacement, streaming and per-frame upload budgets. These need the real bake output (M2+) and venue-lifecycle review before wiring in.
