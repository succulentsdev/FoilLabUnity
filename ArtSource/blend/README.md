# Boat master contract — `.blend` master → baked GLB

Decision: Grant, 2026-12-15. Every boat in Sailborne gets an authored Blender
master as its source of truth, and ships as a baked GLB. Procedural builders
(`Tools/BoatPipeline/builders/build_<slug>.py`) are **blockout generators
only**: they may seed a master once, and may be re-run into a scratch scene for
comparison, but they never regenerate over hand-finished master geometry.
Variants are material/texture swaps on one master, never separate models.

This file is the contract. `Tools/BoatPipeline/SKILL.md` is the workflow;
`BOAT_AUDIT_STATUS.md` is per-boat state; spec numbers live in
`Tools/BoatPipeline/specs/<slug>.json`; the Unity manifest is
`Assets/FoilLab/Data/Baked/boat/glb-boats.json`.

## Folder layout (one folder per slug)

```
ArtSource/blend/<slug>/
  <slug>_master.blend        the master (F27 keeps its existing F27_master.blend name)
  export_glb.py              thin wrapper, see Export below (optional if pipeline export is used)
  fix_*.py / edit_*.py       scripted, repeatable master edits (F27 pattern), each idempotent
  textures/                  source textures the master references (relative paths)
  NOTES.md                   variant identity, livery target, known defects, decision refs (D1-D9)
```

Rules:

- Slug is the pipeline slug (`hobie-16`, `corsair-f27`, `18ft-skiff`, …),
  identical in spec, workspace, catalog, and `StreamingAssets/boats/<slug>/`.
- Reference photos do **not** live here. They stay in the gitignored
  `Tools/BoatPipeline/workspace/<slug>/refs/` with `refs_manifest.json`
  (reference-only, not redistributable). Only refs with clear rights and a
  recorded license may be tracked under `ArtSource/refs/`.
- Progress screenshots live in `Tools/BoatPipeline/workspace/<slug>/progress/`
  (gitignored); curated captures Grant approves may go to
  `ArtSource/captures/<slug>/`.
- `.blend1` backups are never committed. `*.blend` must be Git LFS before the
  fleet migration adds 16 more masters (it is not in `.gitattributes` yet;
  F27's 3 MB master is currently tracked raw). Adding that LFS rule is a
  prerequisite task, done once, with Grant's approval for the history touch
  it implies for the existing F27 file — or grandfather F27 and apply LFS to
  new masters only. Either way, decide before boat #2 lands.
- One integrator edits a master at a time. Parallel agents audit, render, and
  write notes; they do not edit the same `.blend`.

## Collections (exact names)

Every master has these top-level collections, in this order:

| Collection | Contents | Exported to shipped GLB? |
|---|---|---|
| `EXPORT_HULL` | Hull(s), deck, platform/beams/trampoline, appendages (foils, boards, rudders, keel), hardware (castings, blocks, travellers, furler, tiller) | **Yes — this is the shipped boat** |
| `RIG_REFERENCE` | Mast, boom, sails, standing/running rigging, wing elements, crew stand-ins | **No** (hull-only default, below) |
| `PIVOTS` | `Pivot_*` empties and driven-node empties (`Tiller`, `Furler_Drum`) | Yes, as empties/nodes |
| `REFS` | Reference image planes, drawing overlays, measurement empties, waterline/centreline guides | No |
| `SCRATCH` | Blockout remnants, boolean cutters, spare parts, WIP | No |

Sub-collections inside `EXPORT_HULL` are free (`Hull`, `Appendages`, `Deck`,
`Hardware` recommended, matching `boat_cad.py`), but an object may live in
exactly one collection, and collection membership — not name substrings —
decides export. Name-based rig stripping (`--hull-only` classifier) is the
fallback for legacy builders, not the master contract.

Why rig is reference-only: the Unity class bake owns the animated mast, boom,
main, jib/wing, and crew for all 15 catalog classes. A GLB that also carries
spars/sails renders a second static rig (fleet-wide today; see
`workspace/hobie-16/audit-notes/06-unity-contract.md`). The master still
models the full rig — overlays, sail-plan checks, studio renders, and a
future no-bake class all need it — it just does not ship until the Unity
contract changes. A class with no bake must export `--no-hull-only` and say
so in the manifest; there are currently none.

## Axes, units, waterline, origin

- Blender: **1 unit = 1 m**, `+X` bow, `-X` stern, `+Y` port, `-Y` starboard,
  `+Z` up, **`Z = 0` static waterline**. Hull bottom rests at
  `Z = -waterlineOffsetY` from the spec.
- GLB/glTF: `+X` bow, `+Y` up, `+Z` starboard, `Y = 0` static waterline
  (`y_gltf = z_blender`, `z_gltf = -y_blender`). Export with
  `export_yup=True`; never hand-rotate the master to compensate.
- Origin X must match the bake/sim origin: Unity raises the GLB by manifest
  `waterlineY` and applies no X/Z offset. If the master origin moves, the
  spec pivots, manifest, and bake alignment move in the same change.
- All transforms applied (`Ctrl+A` scale/rotation) on export objects; object
  scale is `(1,1,1)` in the master. Modifiers that define shape are applied
  in the master or applied on export (`export_apply=True`) — never left
  half-applied so Blender and GLB disagree.
- Dimension semantics (fleet-wide, from `FLEET_SPEC_DECISIONS.md`): `beam` =
  overall width as modeled incl. racks/wings/foils, `hullBeam` separate;
  `loa` = hull, `loaOverall` where sprit/wand/gantry extends past it;
  `mastHeight` = spar/wing length, `airDraft` separate; `draft` = deepest
  appendage below static waterline, boards/foils down. Specs declare
  `loaIncludes`/`beamIncludes`/`mastHeightBasis`; inspection gates the
  declared basis, never the candidate closest to spec.

## Pivots and driven nodes

- Pivots are **empties** in `PIVOTS`, never meshes. (Legacy builders that
  named the spar mesh `Pivot_Mast` are the double-rig bug; masters must not
  repeat it.) Pivot empties export even under hull-only export.
- Names, exact and case-sensitive: `Pivot_Mast`, `Pivot_Boom`,
  `Pivot_Rudder` or `Pivot_Rudder_Port`/`_Stbd`, `Pivot_Foil_Port`/`_Stbd`,
  `Pivot_Centerboard`, `Pivot_Keel`, `Daggerboard_Port`/`_Stbd`,
  `Pivot_Fold_Port`/`_Stbd`, `Pivot_Rudder_Kickup`, `Mast_Flap_<n>` as
  applicable. Spec `pivots` are authored in glTF `[x, y_up, z_stbd]`;
  place Blender empties via `boat_cad.place_pivots()` or the equivalent
  conversion, and keep spec, master, and manifest in sync — re-registering
  from a stale spec moves the rig (Hobie 16, AC40).
- Appendage meshes are parented under their pivot empty (blade + casting +
  tiller arm under `Pivot_Rudder_*`), so Unity can drive the subtree when
  appendage driving lands. Kick-up is a separate pivot from steering.
- Driven hardware names, exact: **`Tiller`** (child of the rudder pivot, on
  the stock axis; yaw about local Y) and **`Furler_Drum`** (local Y = forestay
  axis after import). Unity's `GlbHardwareDriver` finds the first descendant
  with each name; renaming silently reverts to procedural stand-ins. F27 is
  the exemplar. Menu copies do not attach the driver — menu hardware is
  static by design until that changes.
- Manifest `pivots` are a QA/register contract only; runtime does not read
  them. They still must match the GLB, because the gate checks them.

## Naming

- Objects: `PascalCase_Part[_Port|_Stbd]`, e.g. `Hull_Port`, `Rudder_Stbd`,
  `FoilArm_Port`, `Trampoline`, `FrontBeam`, `Mast`, `Boom`, `MainSail`.
  No `.001` suffixes, no `Cube`/`Cylinder` leftovers in `EXPORT_HULL`.
- The classifier substrings still matter for inspection bounds: objects with
  `mast/sail/boom/spreader/shroud/stay/jib/genoa/spinnaker/halyard/vang/
  wingsail` in the name are treated as rig. Keep those words out of
  hull/platform part names (`MastStep` is hardware — name it `Step_Casting`
  or accept rig classification deliberately).
- Materials: `Mat_<Surface>[_Variant]`, e.g. `Mat_Hull_Gelcoat`,
  `Mat_Trampoline`, `Mat_Carbon`, `Mat_Sail_Main`. One material slot per
  surface intent; no duplicate near-identical materials per part.
- Textures: `tex_<slug>_<surface>_<map>.png` (`_basecolor`, `_roughness`,
  `_normal`, `_ao`), stored in the slug's `textures/`, referenced by
  relative path, packed only in release copies if at all.

## Materials and UVs

- Principled BSDF only, values that survive glTF export: base color (sRGB),
  metallic, roughness, normal (OpenGL convention), AO. Procedural shader
  detail does not reach Unity unless baked (`--bake-textures`); Unity swaps
  to FoilLab/BoatLit at load, so master materials are for identity, livery,
  and render review — keep them honest, not fancy.
- Every `EXPORT_HULL` mesh has a non-overlapping `UVMap` (UV0) sized for its
  livery/texture role. Livery text/stripes must read correctly on **both**
  hulls (no mirrored text — check port and starboard renders; the unverified
  Unity 180° Y-rotation makes this a runtime check too, see Gate).
- No destructive remeshing that destroys UVs, vertex groups, or material
  slots. Decimation happens on the export copy only, never in the master,
  and small hardware (castings, furler, tiller, blocks) is exempt from
  hull-ratio collapse.
- Variant-by-material: livery, sail number, team colors, and tramp color are
  material/texture variants on the same geometry (`Mat_Hull_Gelcoat__Grant`,
  `tex_..._basecolor__39010.png`), selected at bake/manifest level. Geometry
  variants (different rig, foil era, generation) are identity decisions
  (D1–D9) — pick one target boat per master and record it in `NOTES.md`;
  do not average two variants into one hull.

## LOD and tri budget

- Default shipped budget: **50,000 tris** for `EXPORT_HULL` + pivots
  (pipeline default; one number fleet-wide unless a boat's spec overrides).
  Count is post-decimation, round-trip verified from the GLB, not base-mesh
  arithmetic.
- Master may exceed budget (it is the high-detail source); the export copy
  decimates to budget. If decimation visibly damages silhouette, chines, or
  foil sections at budget, that is a gate failure to fix in topology, not a
  budget to quietly raise.
- LOD1/LOD2 are optional and only when a boat is used at distance in fleets:
  `LOD1_<part>`/`LOD2_<part>` collections or suffix-named objects, same
  pivots/materials, roughly 40% / 15% of LOD0. No LOD work before LOD0
  passes the gate.

## Export (hull-only default)

```bash
python3 Tools/BoatPipeline/boat_pipeline.py export <slug> --tri-budget 50000 --register-unity
# hull-only is the default; --no-hull-only only for studio/full-rig GLBs or a no-bake class
```

- Shipped GLB = `EXPORT_HULL` + `PIVOTS` only. `RIG_REFERENCE`, `REFS`,
  `SCRATCH` never ship. Draco on; round-trip re-import validation on
  (`--skip-round-trip` is for debugging, never for a registered export).
- Per-boat `export_glb.py` wrappers (F27 pattern) must implement the same
  collection filter and Draco/round-trip settings, or be replaced by the
  pipeline export. F27's current wrapper exports everything with Draco off —
  it does not meet this contract yet.
- Registration refuses waterline/`replace`/pivot drift vs the manifest
  unless `--accept-drift` is passed deliberately, with the drift named in
  the commit/status update. `replace` names **bake** meshes Unity hides;
  spec and manifest must agree (18ft/49er specs are currently empty against
  non-empty manifest lists — fix the spec).
- Nothing is exported over the shipped GLB, registered, committed, or pushed
  without Grant's approval for that boat, until he sets a standing rule.

## Gate checklist (per boat, before export/registration)

Run: `python3 Tools/BoatPipeline/boat_pipeline.py gate <slug> --require-drawings both --require-export`
(`--no-review` is provisional only). All boxes, or a named waiver in review:

- [ ] Identity pinned: variant/team/generation recorded in `NOTES.md`
      (D1–D9 defaults apply until Grant overrides); refs match that identity
- [ ] Spec verified against primary source; semantics above; tolerances set
- [ ] Refs: side/front/front-quarter/stern/stern-quarter/top + cockpit +
      appendages + rig; official side/plan drawing tagged
      `drawing_side`/`drawing_plan` with calibration, or gap recorded
- [ ] Baseline renders before edits; after renders at same fixed
      `--px-per-m`/`--ortho-scale` (side/top/bow/stern/iso_bow/iso_stern/
      side_full/top_full/full_rig_iso, clay + textured)
- [ ] Drawing overlay at calibrated true scale (no bbox auto-fit): IoU +
      station errors reported per drawing; reviewer accepts remaining error
- [ ] Dimensions within tolerance on the declared basis; symmetry RMS within
      spec tol (intentional asymmetry, e.g. Hobie hull sections, documented);
      inverted normals = none; detached parts = none or explained
- [ ] Pivots present as empties, diffs ≤ 0.02 m; waterline offset verified;
      bow = +X; `Tiller`/`Furler_Drum` exact names/hierarchy where fitted
- [ ] Collections/naming/materials/UVs per this contract; livery reads
      correctly both sides; no towing straps/trailer/storage gear modeled
- [ ] Export round-trip: tris ≤ budget, bounds/pivots match master, Draco as
      intended, hull-only contents verified (no spars/sails in shipped GLB)
- [ ] Manifest diff reviewed (waterline/pivots/`replace` drift explicit);
      Unity screenshot check for orientation/livery (180° assumption) on
      first registration of an asymmetric boat
- [ ] Independent reviewer sign-off in `workspace/<slug>/review.md`
      (`Verdict: PASS`, remaining defects listed); `BOAT_AUDIT_STATUS.md`
      updated by the gate

## Screenshot milestones (Grant, 2026-12-15)

Send Grant progress screenshots **as features complete**, not at the end.
Per milestone, one contact sheet (front-quarter, side, front, top,
stern-quarter) plus matched-angle overlay vs drawing/reference where
available, before/after when a fix lands. Save under
`workspace/<slug>/progress/`:

| Milestone | Trigger | Sheet |
|---|---|---|
| M0 Baseline | Before any master edit | Current model, clay + textured |
| M1 Hull/platform | Hull, deck, beams/tramp, appendage placement done | Contact sheet + side/plan overlay |
| M2 Rig/appendages | Rig reference + foils/boards/rudders/hardware done | Contact sheet + full-rig iso + detail views |
| M3 Materials/livery | Materials/UV/livery done | Textured sheet, both sides for text/stripes |
| M4 Gate | Gate run | Blueprint + comparison board + gate summary |
| M5 In Unity | Registered GLB loaded in game | Unity screenshot (orientation, waterline, no double rig) |

