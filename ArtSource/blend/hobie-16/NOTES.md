# Hobie 16 master notes

Master: `H16_master.blend` (seeded by `Tools/BoatPipeline/builders/build_hobie-16.py`,
round-2 integrator pass 2026-12-15 after independent review FAIL).
Source textures: `textures/tex_hobie-16_*_basecolor.png`, referenced by
relative path, not packed.

## Identity / variant

- Class/US standard rig (IHCA hull 5.04 m, beam 2.41 m, mast spar 8.08 m,
  boom, no spinnaker). EU listing figures (5.11 m, mast height 7.92 m) are a
  different convention; do not mix.
- Livery target is Grant's own Hobie 16 (six reference photos in the
  gitignored pipeline workspace, `refs/grant-personal/`): white hulls,
  blue/navy/magenta triple stripe stepped at the bow, HOBIE 16 aft, black
  trampoline/frame/spars/rudder blades. **No towing straps, trailer, or
  storage gear** (explicit Grant instruction).
- Asymmetric banana-rocker hulls, flat/vertical outboard, curved inboard,
  deck flange lip, no daggerboards. Twin kick-up transom rudders.

## Structure (master contract)

- Collections: `EXPORT_HULL` (ships), `RIG_REFERENCE` (mast/boom/main/jib/
  rigging; never ships, Unity class bake owns animated spars/sails),
  `PIVOTS` (pivot empties only), `REFS`, `SCRATCH`.
- Pivots are empties: `Pivot_Mast`, `Pivot_Boom` (child of mast pivot),
  `Pivot_Rudder_Port/Stbd`, plus `Pivot_Rudder_Kickup_Port/Stbd` so kick-up
  is separate from steering. Blade + casting parented under the rudder
  pivot; `TillerBar` (crossbar + both tiller arms + root bosses, one
  connected linkage) parented under `Pivot_Rudder_Port`; driven node
  `Tiller` is its child, origin on the crossbar centreline.
- Materials are `Mat_*`; hull livery uses separate port/starboard textures
  so HOBIE 16 reads correctly on both sides.

## Known defects / honesty flags

- `hullBeam` 0.384 m and `hullDepth` ~0.60 m are estimates; no primary
  source. Modeled hull depth (bbox) is ~0.64 m after the round-2 bow
  upsweep; within spec tolerance, still flagged.
- Spec `draft` 0.735 m is rudder-tip depth, not published draft
  (0.25 m rudder-up). No authoritative rudder-down figure exists.
- No public dimensioned plan drawing or hull lines exist (IHCA drawings are
  held by World Sailing / Hobie Cat Co.), so `drawing_plan` overlay cannot
  be calibrated honestly; gate `--require-drawings both` will fail on plan
  until a source lands or a waiver is recorded. `drawing_side` is calibrated
  from the official Hobie side illustration using hull LOA; the illustration
  is not a measured drawing and is vertically compressed, so overlay IoU is
  indicative, not factory truth.
- Manifest pivots in `glb-boats.json` are stale vs spec/master (mast/boom/
  rudder heights). Registration will drift-block; drift must be named and
  accepted deliberately with Grant approval. Unity 180-degree Y-rotation /
  livery orientation screenshot still owed on first registration.
- Sail reference geometry (main/jib camber, batten layout) is proportioned
  from published areas and the official illustration, not a sailmaker plan.
- Deck nonskid was a flat material; BoatPBR detail added 2026-12-15 (below).

## BoatPBR (2026-12-15)

Applied in place via `Tools/BoatPipeline/apply_boat_pbr.py hobie-16`
(dry-run + apply reports, before/after inspection, gate, and side/iso_bow/top
renders in `Tools/BoatPipeline/workspace/hobie-16/progress/pbr/`). Derived
512px normal/ORM maps in `ArtSource/blend/_pbr/`, referenced `//../_pbr/`;
base colours/livery preserved, no scan albedo imposed. Sets by material:
`fiberglass` hull livery port/stbd, `diamondshapedgriptexture` deck nonskid,
`mattemetal` hardware + spar anodized, `alttrampolinefabric` trampoline,
`standardrope` trampoline lacing, `steelcable` rigging wire,
`weavepatterntrampolinefabric` rudder blades (carbon class). Kept untouched:
sails, batten, comptip. 9 materials applied, 4 kept.

Geometry unchanged: tris 42,980, verts 21,978, bounds/measured identical
before/after (LOA 5.0398 m, beam 2.4063 m), dimension audit PASS. Export
(hull-only, from ArtSource master, not registered): 32,816 round-trip tris,
all 7 round-trip checks PASS, GLB 4,562,284 bytes (512px PBR maps embedded;
was ~138 KB). Gate (`--require-export`, no status write): PASS except
drawing_plan coverage warn (waived, see above). Caveat: the workspace
`master.blend` copy was synced byte-identical, but its `//../_pbr/` relative
paths only resolve from `ArtSource/blend/hobie-16/`; render/export from the
ArtSource master.
