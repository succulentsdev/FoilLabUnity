# Builders are frozen seed generators. Do not rerun them over the masters.

Freeze date: 2026-12-15, after the BoatPBR pass over the fleet.

The sole source of truth for every boat is its authored master:

```
ArtSource/blend/<slug>/<name>_master.blend
```

All 17 masters carry BoatPBR material wiring (`BoatPBR_*` nodes,
`boatpbr_*` custom properties on tagged materials, applied by
`Tools/BoatPipeline/apply_boat_pbr.py`) and reference the shared derived
maps in `ArtSource/blend/_pbr/` by relative path (`//../_pbr/...`).
Hand finishing, integrator fixes, and that PBR wiring live only in the
masters. None of it is in these builders.

## Rules

- Do not rerun a `build_<slug>.py` over an existing master, and do not
  copy a builder output over one. That regenerates blockout geometry and
  flat materials, and silently discards hand finishing plus the BoatPBR
  wiring. There is no undo path in the builder.
- Builders are blockout generators only (see the master contract in
  `ArtSource/blend/README.md`): they seeded each master once. The only
  remaining uses are seeding a brand new boat that has no master yet, or
  running into a scratch scene or scratch file for comparison. Check the
  output path in the script before any run; several builders still
  default to a `master.blend` path.
- Never leave a `Tools/BoatPipeline/workspace/<slug>/master.blend` in
  place. Pipeline master discovery prefers the workspace file over the
  tracked ArtSource master, and the masters' relative `//../_pbr/...`
  texture paths do not resolve from `workspace/<slug>/`, so a shadow copy
  both hides the real master and breaks its PBR maps.
- To change a boat, edit its ArtSource master, or add an idempotent
  scripted edit next to it (`fix_*.py` / `edit_*.py`, the F27 pattern).
  To refresh PBR wiring, rerun `apply_boat_pbr.py <slug>`; it replaces
  its own `BoatPBR_*` wiring instead of stacking it.
- Nothing here changes the export rules: no export over a shipped GLB,
  registration, commit, or push without Grant's approval for that boat.

## Cleanup record, 2026-12-15

Removed stale workspace shadows where an ArtSource master exists
(workspace is gitignored, so these deletions do not show in git status):

- `Tools/BoatPipeline/workspace/hobie-14-turbo/master.blend`
  (2,259,932 bytes, byte-identical copy of `H14_master.blend`)
- `Tools/BoatPipeline/workspace/hobie-16/master.blend`
  (3,459,651 bytes, byte-identical copy of `H16_master.blend`)
- `Tools/BoatPipeline/workspace/j-class/master.blend`
  (781,943 bytes, pre-PBR stale; `JClass_master.blend` is 789,906 bytes)
- `Tools/BoatPipeline/workspace/persico-69f/master.blend`
  (620,087 bytes, pre-PBR stale; `persico-69f_master.blend` is 628,310 bytes)

No other `workspace/<slug>/master.blend` existed fleet-wide. The two
remaining `workspace/<slug>/master.blend1` backups (hobie-16, j-class)
were left in place; pipeline discovery does not pick up `.blend1` files.
