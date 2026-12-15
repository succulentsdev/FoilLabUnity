# Boat Audit Status

Started: 2026-12-15
Base branch: `hdrp-migration` at `7012356` (updated 2026-12-15 after Grant pushed F27 fixes)
Working clone: `~/workspace/foillabunity-boat-audit`
Pipeline: existing `Tools/BoatPipeline/` (`SKILL.md`, procedural builders, specs, inspect/render/blueprint/compare/export). Boat `.blend` masters are generally not tracked, except the new F27 master; tracked models are GLBs under `Assets/StreamingAssets/boats/<slug>/model.glb` (Git LFS), with procedural builders for most boats under `Tools/BoatPipeline/builders/`.

## Pipeline decision

Use the repo's existing BoatPipeline rather than a parallel Blender workflow. Per boat:

1. Parallel fresh-eyes agents split by part: specs/official drawings, builder/model audit, hull/platform, rig/appendages, QA/export contract.
2. One integrator edits the procedural builder (source of truth) or patch file; parallel agents do not edit the same model.
3. Baseline and after renders: side, bow/front, stern, top, front-quarter, stern-quarter, full-rig iso; clay + textured.
4. Overlay official side/plan drawings with model ortho renders at matched scale/angle; log silhouette IoU and station errors where the pipeline supports it.
5. Independent reviewer checks output against references and the Unity contract before the boat is called done.
6. Preserve hierarchy names, pivots, waterline, axes, UVs, vertex groups, and material slots. Export GLB only after review passes.

Acceptance is measurable, not "10000 percent": primary dimensions within spec tolerances, symmetry/normals/pivots pass, no detached parts, reference overlay reviewed, and reviewer sign-off with remaining defects listed honestly.

## Catalog found

Tracked GLB models (15): 18ft Skiff, 49er, AC40, AC50, AC72, AC75, Corsair F27, SailGP F50, Gitana 17, Hobie 16, IMOCA 60, J-Class, Laser/ILCA, Nacra 17, Persico 69F.

Specs (16): the 15 above plus International Moth (spec only; no tracked GLB or builder found).
Procedural builders (13): 18ft Skiff, 49er, AC40, AC50, AC72, AC75, Corsair F27, F50, Gitana 17, Hobie 16, IMOCA, Laser/ILCA, Persico 69F. No builder found for J-Class, Nacra 17, or International Moth.
Hobie 14 Turbo is not in the GLB catalog; it remains procedural elsewhere.

## Order

1. Hobie 16 — in progress
2. Corsair F27 — queued
3. 18ft Skiff — queued
4. Rest of fleet — only after the first three prove the pipeline

## Hobie 16

Status: reference/spec audit and builder audit running in parallel. Baseline render pending Blender + Git LFS setup in this VM.

Current spec on file (`Tools/BoatPipeline/specs/hobie-16.json`, to be verified against primary sources):
- LOA 5.04 m, beam 2.41 m, hull depth 0.57 m, hull beam 0.384 m, mast height 8.08 m, draft 0.735 m, waterline offset 0.245 m.
- Twin kick-up transom rudders, no daggerboards, asymmetric banana-rocker hulls, raised frame/trampoline.
- Catalog pivots: Pivot_Mast, Pivot_Boom, Pivot_Rudder_Port, Pivot_Rudder_Stbd. Note: spec pivot Y values differ from catalog pivot Y values; reconcile before export.

Issues / changes / verification: pending agent reports and baseline renders.

## Corsair F27

Status: queued after Hobie 16, re-baselined to Grant's pushed fixes at `7012356`. `ArtSource/blend/corsair-f27/F27_master.blend` is now the declared source of truth, with edit scripts, refs in `ArtSource/refs/f27/` (incl. plan/profile drawing), and matcap/POV captures in `ArtSource/captures/f27/`. Recent fixes: 6.4 m floats, straight flat wing akas, no bow nets, lower trunk, recessed portlights, thicker molded akas, continuous crowned foredeck skin + framed hatch, bow profile, mast/board moved aft (mast pivot x 1.62 -> 1.07, boom 1.508 -> 0.958, centerboard 1.12 -> 0.47 in spec + catalog). Spec on file: LOA 8.25 m, beam 5.82 m, hull depth 1.83 m, mast 11.0 m, draft 1.5 m. Verify F-27 vs F-27 Formula variants and audit the master .blend, not just the procedural builder, before further edits.

## 18ft Skiff

Status: queued. Spec on file: hull 5.49 m, LOA with sprit 9.25 m, beam over racks 4.25 m, hull beam 1.86 m, mast 10.2 m. Verify current class rules/rig variants before modeling.

## Progress screenshots (Grant, 2026-12-15)

Send Grant progress screenshots of each boat as features are completed: a contact sheet per milestone (front-quarter, side, front, top, stern-quarter) plus matched-angle overlay vs official drawing/reference where available, before/after when a fix lands. Do not wait until the whole boat is done.

## Reference libraries (2026-12-15)

All 17 boats have reference libraries in `Tools/BoatPipeline/workspace/<slug>/refs/` with `refs_manifest.json` (role/source/publisher, reference-only, gitignored): Hobie 16 (incl. Grant's six personal-boat photos in `refs/grant-personal/`, towing straps excluded), Corsair F27, 18ft Skiff, 49er, Laser/ILCA, Nacra 17, Hobie 14 Turbo, AC40, AC50, AC72, AC75, F50, Gitana 17, IMOCA 60 (Charal 2), Persico 69F, J-Class, International Moth. Typically 14-18 refs/boat: official drawing where public, side/front/front-quarter/stern/stern-quarter/top, cockpit, appendages, rig. Gaps and spec conflicts are logged in each `audit-notes/refs-library.md`.

## Standing authorization (Grant, 2026-12-15 05:44 PST)

Keep agents spun up and working on the Blender fleet redesign; token burn is explicitly not a constraint. Grant wants progress and progress screenshots as features complete. Hobie 14 Turbo personal photos (9) added to `workspace/hobie-14-turbo/refs/grant-personal/` (orange tramp, rainbow main 39010, yellow jib). Ten agents launched 05:47 PST: Hobie 16 integrator, pipeline QA, Unity contract, F27 hull, F27 rig, 18ft hull, 18ft rig, Hobie 14 procedural audit, fleet spec decisions, baseline renders (49er/Laser/Nacra/Persico). LFS pull hangs in VM; builders/master .blend are the working source until LFS is fixed.

## Architecture decision (Grant, 2026-12-15 05:54 PST)

Adopt `.blend` master -> baked GLB for every boat. Builders become blockout generators only; hand-finished master in `ArtSource/blend/<slug>/` is source of truth; pipeline gate (dims/pivots/waterline/overlay) before GLB bake + manifest. Hull-only export default per Unity contract audit (class bake owns animated spars/sails) until appendage driving lands. Hobie 14 converts into same system. Variants via materials/textures, not separate models.

## Fleet status (2026-12-15, end of redesign pass)

All 17 boats: **17/17 reviewer PASS, gate-ready** (named drawing/detached-metric waivers where no public dimensioned drawing exists; see each `Tools/BoatPipeline/workspace/<slug>/review.md`). Hobie 14 Turbo passed independent re-review 2026-12-15 with two named drawing waivers (marketing-illustration side IoU 0.569; no public dimensioned plan); the raw gate block below still prints FAIL on those two waived items only, with `reviewer_signoff: verdict=pass`. Nothing registered, committed, or pushed; every registration needs Grant approval plus the per-boat conditions below. Universal condition: Unity first-load screenshot (180-degree Y-rotation assumption, bow/stern + port/starboard livery, waterline, no double rig) — no Unity editor in this VM, and shipped GLBs/bakes are Git LFS pointers here (LFS pull hangs), so in-engine appearance is unverified fleet-wide.

| Boat | Verdict | Registration conditions beyond Grant approval + Unity screenshot |
|---|---|---|
| Hobie 16 | PASS | Catalog pivot drift acceptance (`--accept-drift`, mast/boom/rudder heights vs stale catalog). hullBeam/hullDepth/draft flagged estimates. |
| Corsair F27 | PASS | **Aka stations unverified**: pull `ArtSource/refs/f27/plan_profile.png` from LFS, measure, move platform if ~1.30/-2.57 confirmed, re-gate. Square-top head coherence, tramp alpha sorting. `.blend1` gitignore + `*.blend` LFS decision. No catalog drift. |
| 18ft Skiff | PASS | Catalog boom-pivot drift +0.40 m acceptance. Hull beam 1.86 vs ~2.0 unverified. |
| Laser/ILCA | PASS | Catalog drift: Pivot_Mast x +0.80 / Pivot_Boom x +0.75 vs +0.75/+0.70, `--accept-drift`. |
| 49er | PASS | No catalog drift. Generic livery. |
| Persico 69F | PASS | Catalog pivot drift +0.084..+0.090 m acceptance. Mast/foil spans photo-inferred. |
| Nacra 17 | PASS | Catalog drift (replace hull/frame/tramp, rudder/board pivot z ±1.095). Shipped-GLB salvage/node-dump owed (LFS pointer). |
| AC40 | PASS | Catalog drift waterlineY 0 -> 0.357 acceptance. Generic launch livery deliberate. |
| AC50 | PASS | Catalog drift Mast_Flap_1..3 hinge pivots acceptance. Sponsor-text trademark caution. |
| AC72 | PASS | Sponsor-text trademark caution. Shipped GLB unverified (LFS). |
| AC75 | PASS | Catalog drift (foil pivots rule datum, Pivot_Mast z 1.32, waterlineY 0.55 -> 0.70). ETNZ trademark caution. |
| F50 | PASS | Catalog drift waterlineY 0 -> 0.28, Mast_Flap_2/3 heights. Placeholder FOIL LAB livery decision. Builder needs Blender 4.2.x (FAST boolean). |
| Gitana 17 | PASS | Catalog drift (boom, foils ±10.10 vs ±10.40, ama rudders ±10.35 vs ±10.40). Verify `replace` bake names on Grant machine (`beam_/net_/pod_gitana17` pattern-inferred, bake is LFS pointer; double geometry possible until verified). |
| IMOCA 60 | PASS | Catalog pivot drift `--accept-drift` (rudders ±1.55->±0.80, foils ±2.376, mast/boom). Verify `hull_imoca` replace name at first Unity load. |
| J-Class | PASS | Catalog drift waterlineY 1.30 -> 4.90, pivot drift 0.32/0.20/1.40 m. Verify `replace: [hull_jclass]` bake name (LFS). Mast spar 51.7 vs 55.5 m conflict unresolved. |
| International Moth | PASS (model gate) | No Unity catalog/class-bake slot for `classId: moth`; `replace: []`; rudder datum + wand/flap driver decisions are sim-owner calls before any export/register. |
| Hobie 14 Turbo | PASS | Grant written risk acceptance or section evidence for hull asymmetry direction (legacy flat-inboard kept, not flipped on a guess; one-line builder flip if wrong). Unity GLB loader/catalog integration for `classId: hobie` (not in GLB catalog). Verify `replace` names behind LFS. Draft/waterline/pivots are estimates. |

## Unity contract changes (implemented, static-checked only, uncommitted)

- **Option A** (`GlbBoatView.cs` `HideGlbSpars`): subtree-hide `Mast`, `Boom`, `Wingsail_Main`, `Jib`, `Mast_Flap_*`, `Rig_Stays`, `Rig_Wires`, `Mast_Spreaders`, `Boom_Vang`; own-mesh-only hide `Pivot_Mast`/`Pivot_Boom`/`Mast_Pivot` on every boat (hardware parented under pivots survives); IMOCA special case dropped. Applies to live path and menu `LoadOnto`.
- **Option C rudder proof** (`GlbHardwareDriver.cs`, `ClassBoatView.cs`): driver finds exact `Pivot_Rudder`/`Pivot_Rudder_Port`/`Pivot_Rudder_Stbd` (kick-up hinges excluded), yaws them with the bake R-track angle/clamp/sign; bake R-track meshes hide only when the GLB owns rudder pivots, otherwise bake rudders stay (fallback). Standalone `Tiller` still drives; tiller child of driven pivot not double-yawed.
- Not covered: foil/board/keel driving, menu `LoadOnto` driver attach (menu hardware static), `Rigging*`/`JibLines` name variants, R-track contents per class unverified (bake `.bytes` are LFS pointers). Rudder yaw sign rides on the same 180-degree holder assumption as the livery screenshot.
- Pipeline: master-first discovery, hull-only export default with round-trip validation, calibrated drawing overlay/compare, `gate` command; hull-only export pivot-rename crash fixed with regression test (suite 11 tests OK).

## Repo hygiene decisions owed (Grant)

- `*.blend` not in Git LFS and `.blend1` tracked: decide LFS rule before 17 masters land.
- Blender version pin: F27 master saved 5.0.3 (4.2.9 cannot open it); F50 builder needs 4.2.x FAST boolean. VM has both under `~/workspace/.boat-tools/`.
- Variant defaults D1-D9 (18ft No.1, AC50/AC72/AC75 ETNZ, F27 Formula, F50 24 m T-foil, IMOCA Charal 2 fictional livery, Moth Mach2 generic, J 2012 Rainbow) adopted without individual sign-off; flip any before registration.

<!-- boat-gate:hobie-14-turbo:start -->
### Gate: Hobie 14 Turbo (`hobie-14-turbo`) — FAIL — 2026-12-15T17:05:47Z

- [x] master_blend_present: master=/home/hatch/workspace/foillabunity-boat-audit/Tools/BoatPipeline/workspace/hobie-14-turbo/master.blend (source of truth; GLB is baked from it)
- [x] inspection_present: /home/hatch/workspace/foillabunity-boat-audit/Tools/BoatPipeline/workspace/hobie-14-turbo/inspection.json
- [x] dimensions: fails=0 warns=0 loa_basis=hull beam_basis=hull_deck
- [x] symmetry: rms=0.0054 m tol=0.025 status=PASS
- [x] normals: inverted=[]
- [x] detached_parts: detached=[]
- [x] pivots: missing=[] failed=[] max_diff=0.0 m tol=0.02
- [x] waterline: delta=0.0 m tol=0.02 status=PASS
- [x] orientation: bow_axis=+x expected +x
- [x] comparison_present: /home/hatch/workspace/foillabunity-boat-audit/Tools/BoatPipeline/workspace/hobie-14-turbo/comparison.json
- [ ] drawing_overlay_side_plan: calibrated roles=['drawing_side']
- [ ] drawing_iou:drawing_side: drawing_profile_turbo.jpg IoU=0.569 min=0.7 length_err=-3.09%
- [x] export_roundtrip: tri_budget=ok; bounds_roundtrip=ok; pivots_roundtrip=ok; draco=ok; normals=ok; hull_only_no_rig_meshes=ok; driven_nodes=ok
- [x] reviewer_signoff: verdict=pass
<!-- boat-gate:hobie-14-turbo:end -->

<!-- boat-gate:ac40:start -->
### Gate: AC40 (`ac40`) — FAIL — 2026-12-15T20:13:43Z

- [x] master_blend_present: master=/home/hatch/workspace/foillabunity-boat-audit/ArtSource/blend/ac40/ac40_master.blend (source of truth; GLB is baked from it)
- [x] inspection_present: /home/hatch/workspace/foillabunity-boat-audit/Tools/BoatPipeline/workspace/ac40/inspection.json
- [x] dimensions: fails=0 warns=0 loa_basis=hull beam_basis=hull_deck
- [x] symmetry: rms=0.0022 m tol=0.03 status=PASS
- [x] normals: inverted=[]
- [x] detached_parts: detached=[]
- [x] pivots: missing=[] failed=[] max_diff=0.0001 m tol=0.02
- [x] waterline: delta=0.0 m tol=0.02 status=PASS
- [x] orientation: bow_axis=+x expected +x
- [x] comparison_present: /home/hatch/workspace/foillabunity-boat-audit/Tools/BoatPipeline/workspace/ac40/comparison.json
- [ ] drawing_overlay_side_plan: calibrated roles=['drawing_side']
- [x] drawing_iou:drawing_side: side_alinghi.jpg IoU=0.78 min=0.7 length_err=-0.25%
- [x] export_roundtrip: tri_budget=ok; bounds_roundtrip=ok; pivots_roundtrip=ok; draco=ok; normals=ok; hull_only_no_rig_meshes=ok
- [x] reviewer_signoff: verdict=pass
<!-- boat-gate:ac40:end -->
