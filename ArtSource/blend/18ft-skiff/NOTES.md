# 18ft Skiff master notes

Master: `18ft-skiff_master.blend`, seeded 2026-12-16 from `Tools/BoatPipeline/builders/build_18ft-skiff.py`
by `seed_master.py` (collections per `ArtSource/blend/README.md`, pivots converted from meshes to empties).

## Identity
- Modern Australian 18 Foot Skiff (Sydney 18 Footers League, JJ Giltinan era, 2015-2025 boats:
  Andoo, Yandoo, Appliances Online, Asko). No.1 (big) rig, 3 crew, boards down, rudder down.
- Livery: decided in the materials pass (default white hull, black carbon wings/spars).

## Hard numbers (class rules v2.2, 2018: ArtSource/VenueProps/2018-19-18ft-skiff-design-rules.pdf)
- Hull: one-design mould, 18 ft (5.486 m) hull.
- Bowsprit: <= 0.750 m forward of stem. Jib forestay: <= 0.600 m forward of stem.
- Bobstay joins stem 0.100-0.130 m above the keel line, <= 130 mm wide, parallel-sided.
- Spinnaker pole: fixed length, 3.75-3.80 m forward of stem (separate from the bowsprit).
- Chainplates: <= 1.810 m apart, on the front wing mount.
- Wings: round tubing only; overall width <= 2.135 m from centreline (4.27 m tip to tip).
- Mast No.1: 10.225 m above the sheer line at the mast step.
- Min all-up weight 170 kg. No hydrofoils. One centreboard, one rudder.
- Further sourced numbers: `Tools/BoatPipeline/workspace/18ft-skiff/SOURCES.md`.

## Swarm protocol (2026-12-16)
- One integrator (Opus orchestrator) edits the master. Part agents never write the master.
- Each part agent owns one idempotent script `edit_<part>.py` here:
  `blender -b <in.blend> -P edit_<part>.py -- <out.blend>`. The script deletes only the objects it owns
  (listed in its OWNED tuple), rebuilds them, links them to the right collection, saves to <out.blend>.
- Parts query the hull at runtime (BVH raycast on object `Hull`) for deck height / gunwale, so they
  re-fit automatically when the hull changes. No hard-coded copies of hull tables.
- Agents test on their own copy in `Tools/BoatPipeline/workspace/18ft-skiff-work-<part>/`.
- Integration order: hull -> appendages -> wings -> bow spars/rig.

## Known defects at M0 (baseline renders: workspace/18ft-skiff/progress/M0_baseline)
- Hull reads as a shallow plank: no high fine bow, no flared knuckle topsides, bow section boxy/concave.
- Wings are flat mesh panels on struts; refs show box racks (top + bottom round tubes, end posts, mesh).
- One 3.2 m pole instead of short bowsprit + 3.75-3.8 m spinnaker pole with bobstay/side stays.
- Builder named spar meshes Pivot_* (double-rig bug), fixed by seed_master.py.

## Status 2026-12-16: master v1 built (M1)
- `18ft-skiff_master.blend` = seed + edit_hull (iter4) + edit_appendages (iter3) + edit_wings (iter4, single-layer racks per Grant) + edit_rig (iter3),
  built by `build_master.ps1`; `lint_master.py` PASS (0 fails). EXPORT_HULL 19,642 tris; hull volume 3.195 m3;
  hull 5.486 x 1.696 m, z -0.124..0.708; wings 2.1195 m from CL; bowsprit 0.63 / prod 3.78 fwd of stem.
- Progress renders: Tools/BoatPipeline/workspace/18ft-skiff/progress/M0_baseline, M1_master_v1, M1_master_v1_rig, M1_shaded.
- Pivot drift vs spec/glb-boats.json (must follow at export; needs Grant's OK):
  Pivot_Mast (0.300, 0, 0.490) [was 0.469], Pivot_Boom (0.249, 0, 1.469) [was 0.271, 1.018; gooseneck >= 0.95 m rule],
  Pivot_Rudder (-3.220, 0, 0.440) [was -3.395, 0.400], Pivot_Centerboard (-0.25, 0, -0.124) [was -0.129]. Blender xyz.
- Estimates (no primary source): hull beam/depth/sections (photo-scaled), board/rudder chord and depth, rack bays,
  mast rake/hounds/spreaders. Class-rule items are exact.
- Exported 2026-12-16 (Grant approved; livery stays plain white fiberglass): uncompressed GLB (the hull waterline bake can't read
  Draco), 18,546 tris; glb-boats.json skiff18 replace [hull_skiff18, rack_skiff18], waterlineY 0.124 (keel depth), pivots above;
  HullWaterlines.Generated.cs skiff18 table re-baked. The seed reads the gitignored workspace master.blend from build_18ft-skiff.py.
- Not yet checked in Play mode (shared editor was busy); EditMode skiff tests pass.
