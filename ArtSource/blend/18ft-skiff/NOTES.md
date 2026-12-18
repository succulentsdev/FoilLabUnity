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

## Grant's rulings (hard rules: every brief starts from these, and none may contradict them)
- Racks are a SINGLE flat layer per side: gunwale tube, outer rail and crossbars in one plane, one net sheet, thin struts
  underneath. No box, lattice, skirt panel or second rail (2026-12-16, ref grant_rack_single_layer.png).
- Bow (supersedes the earlier swept-up-keel ruling, 2026-12-16): match Grant's Honda Marine bow drawing
  (refs grant_honda_drawing.jpg; drawn ~5 deg bow-up). Levelled: near-plumb stem (~2 deg), 0.70 m from bow deck to the
  forefoot, a small rounded forefoot (~0.07 m), keel nearly flat right up to it, knuckle ~0.3 m above the keel. Not knife-sharp.
- Stem rake (2026-12-18): no fixed angle. It must match the real boats, measured off camera-matched photos (side scan / profile
  traces), not the ~2 deg figure above. The current hull fails the profile gate and side scan at the bow (0.11-0.16 m), so the bow
  is refitted to the photos; the other bow rulings (0.70 m deck to forefoot, small rounded forefoot, knuckle) still stand unless a photo shows otherwise.
  Fitted 2026-12-18 (camera-solved side scans of grant_side_honda_marine.jpg and sb2022_IMG_0172.jpg, plus the Honda drawing):
  stem rake 3.5 deg (photos scatter 2-6 deg), 0.50 m deck to forefoot (photos 0.45 / 0.52, drawing 0.57; the 0.70 m figure
  contradicts all three and is replaced), forefoot radius ~4-5 cm, keel rising ~3 deg into it. Sheer unchanged. Royal Oak
  trace: bow_tip corrected off the bowsprit end; its sheer points moved to sheer_not_checked (photo heeled 12-16 deg, which
  the profile gate cannot solve); heel-solved check in refs/side_scan_royal_oak.json. Captures: upgrade/stemfit/.
- Hull versions (2026-12-18): the committed 18ft-skiff_master.blend (12-16) is still the v1 hull (sheer hump 0.708 m at
  x 2.3). edit_hull.py has built the v2 lines since commit 06af0cc5, which was never built into the master. The 12-18
  rebuild ships the v2 hull with the fitted bow, which needs Grant's side-by-side sign-off.
- Deck: mostly flat on top (crown ~1 cm) with a straight sheer rising to the bow. No deck step or lip (v7's was rejected).
  Start hull work from hull v2 v5 lines (hull_v2_lines.json), not v6/v7.
- Topsides are flat, clean panels with no lumps or rounded shoulders. The chine is a crisp line rising toward the bow.
- Livery: plain white fiberglass.
- Grant signs off on a side-by-side image (render beside the matching photo) before any rebuild that changes the hull
  is exported or committed.

## How changes are checked (stops briefs written from memory)
- Briefs quote the photo they come from, by file, and say what in the photo shows it. No shape claims from memory.
- Every critique and every image sent to Grant puts the render beside the matching reference photo.
- Profile gate (`profile_dump.py` + `profile_gate.py`, run by `build_master.ps1`): the hull's side silhouette is checked
  against each hand-traced photo in `refs/profile_trace_*.json`. Photo pitch and height are fitted (pitch held to +-3 deg,
  since a free pitch hides rocker errors), then every traced deck-edge and keel point must be within `tolerance_m`
  (0.08 m; uncertain points 2x). Overlays (`*_overlay.png`) draw the model outline on the photo; look at them.
  `-AllowProfileFail` overrides it, and the reason goes in this file.
- Side scan (`boat_pipeline.py side-scan 18ft-skiff`, also run by `build_master.ps1`): fits the hull to each
  `refs/side_scan_*.json` traced photo by solving heel, pitch and yaw, renders the boat in Blender from that camera
  over the photo, and fails points off by more than 5 cm. This replaces guessing pitch/heel by eye: the Honda Marine
  photo fits at heel ~2 deg, pitch ~9 deg bow-up, rms ~4 px. Prefer it to the profile gate when judging shape.
- Prefer side-on photos with the whole hull visible, and note each one's pitch and heel. Sailing photos are pitched and
  heeled, so a trace from one is good to a few cm only. Add more traces (refs/) to tighten it.
- Reference traces: `refs/profile_trace_royal_oak.json` (sb2022_IMG_0172, Royal Oak, near side-on, 88 px/m).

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
