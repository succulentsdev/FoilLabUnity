# Corsair F27 master notes

- Variant identity: **Formula** (fixed bowsprit + screecher stay to sprit tip;
  working jib on stem forestay/furler). Sprit stays. Unity-side sail head
  shape must be square-top to match; verify in class bake.
- Blender: master originally saved 5.0.3; integrator edits applied headless
  with 5.0.1 (`~/workspace/.boat-tools/blender-5.0.1-linux-x64/blender`).
  Blender 4.2.9 cannot open this file.
- Collections (2026-12-15 integrator pass): `EXPORT_HULL` (74 objects),
  `RIG_REFERENCE` (10: mast/boom/mainsheet/standing+screecher/running
  rigging), `PIVOTS` (15 empties incl. root, `Tiller`, `Furler_Drum`),
  `REFS`/`SCRATCH` empty. `export_glb.py` exports EXPORT_HULL+PIVOTS with
  Draco by default; `--full` is studio-only.
- Decals: neutral `F-27` both amas (was another boat's MAHANA/28).
- Known defects / flags:
  - **Aka stations unverified**: fwd x≈1.46 / aft x≈−2.30 kept unchanged.
    Workspace deck-plan pixel scaling suggests ≈1.30/−2.57, but Grant's
    `ArtSource/refs/f27/plan_profile.png` is still an LFS pointer in the
    audit clone. Do not move akas/tramps/struts/hinges until that drawing
    is pulled and measured.
  - Folding pivots are assembly roots, not a linkage mechanism; do not
    animate fold by rotating `Pivot_Fold_*`.
  - Daggerboard profile near-rectangular vs drawing taper; rudder tip
    square vs rounded (audit 04 P2, not in integrator scope).
  - Master ~114k+ faces; export decimation/LOD still required to meet
    50k tri budget, protecting small hardware.
  - `.blend1` backup tracked in git; template rule is gitignore it
    (needs Grant approval / repo hygiene change, not done here).

## Round-2 (2026-12-15, review FAIL response)

Script: `fix_round2_2026_12_15.py` (idempotent, double-run verified same
98 objects / 125,846 export tris in master).
- Export: `export_glb.py` now decimates the in-memory hull-only copy
  iteratively to budget, protecting <500-tri and named hardware
  (tiller/furler/winches/cleats/clutches/hinges/chainplates/traveler/
  step/decals). 125,846 -> **49,977 tris**, Draco, 354 KB candidate at
  `workspace/corsair-f27/exports/model.glb`; round-trip validation on
  record (`exports/export_validation.json`, all 7 checks pass, pivots
  0.0005 m, zero rig meshes, Tiller/Furler_Drum survive). Note: pipeline
  `export_boat.py` decimation alone reached 55,189 tris; wrapper is the
  F27 export path until pipeline decimation iterates.
- Normals: ama hatches + joined assemblies recalculated outward; gate
  normals PASS. Detached: PASS (was 8). Foredeck hatch/nonskid/window
  assembly got coaming/bulkhead mounting structure into the hull;
  tiller parts joined as `Tiller_Assembly` under `Tiller` with a stock
  collar to the transom. ForwardCabin reveal+windows joined.
- Sails in `RIG_REFERENCE`: square-head `MainSail`, `Jib`, `Screecher`
  (cambered, double-sided, reference-only; hull-only export excludes).
- Naming: materials `Mat_*`, mesh datablocks = object names (no .001),
  `Mast_Step` -> `Step_Casting`, PIVOTS holds only Pivot_*/Tiller/
  Furler_Drum (root/FoldStrut_*/Traveler_Car moved to EXPORT_HULL).
  Texture sources in `textures/tex_corsair-f27_*_basecolor.png`,
  relative paths.
- Nets: open weave regenerated (~65% open), alpha-clip, double-sided,
  UV repeat coarsened 0.55x; renders show open mesh, not solid slabs.
- Spec semantics: loaIncludes hull, loaOverall 9.12, beamIncludes
  hull_deck, hullBeam 2.20 (measured trunk width, flagged),
  mastHeightBasis spar, airDraft 12.5; designNotes corrected
  (straight akas, fixed mast, Formula square-head, daggerboard
  translate-not-rotate).
- Drawing overlays calibrated from workspace drawings (sailplan
  750px=8.25m hull, waterline y1137; deck plan 690px=5.82m beam):
  gate drawing IoU **0.755 side / 0.755 plan** (min 0.7). Length err
  side -13.8% / plan +11.3% reflects silhouette extents incl.
  sprit/screecher vs drawing, recorded not hidden.
- **Waivers (named, gate still reports orientation FAIL):** bow is +X
  manually verified (stem x4.12, sprit tip x5.065, transom x-4.05);
  inspect width heuristic misreads the trimaran platform (5.566 vs
  5.534 m). Do not rotate master. Aka stations unchanged pending
  Grant's `plan_profile.png` (LFS pointer); overlay calibration does
  not settle aka stations.
- Gate after round-2: all checks PASS except orientation (waived
  above) and reviewer_signoff (awaiting re-review).

## BoatPBR (2026-12-15)

Applied in place via `Tools/BoatPipeline/apply_boat_pbr.py corsair-f27`
(dry-run + apply reports, before/after inspection, gate, side/iso_bow/top
renders in `Tools/BoatPipeline/workspace/corsair-f27/progress/pbr/`). Derived
512px normal/ORM maps in `ArtSource/blend/_pbr/`, referenced `//../_pbr/`;
base colours/decals preserved, no scan albedo imposed. Sets: `fiberglass`
hull gelcoat + white foil, `weavepatterntrampolinefabric` carbon,
`mattemetal` brushed/black-anodized metal + painted-alloy spar,
`diamondshapedgriptexture` grey nonskid, `alttrampolinefabric` trampoline
nets (open-weave alpha kept), `standardrope` braided lines (5 colours),
`steelcable` dark wire. Kept untouched: cabin interior, decals, tinted
glass, antifoul, sails, varnished wood. 14 materials applied, 8 kept.
Known approximation: gelcoat tiling scale 2.87 is low because the tool
scales by median object size across all gelcoat parts; bump is only 0.25,
renders show no visible artefacts, but hull detail density is below the
1.8 tiles/m gelcoat target. Geometry unchanged: tris 136,206, verts 72,768,
bounds/measured identical before/after (LOA 8.17 m, beam 5.8157 m),
dimension audit PASS. Export via `export_glb.py` wrapper (not registered):
125,846 -> 49,977 tris, round-trip validation all 7 checks PASS, GLB
5,282,160 bytes (512px PBR maps embedded; was ~362 KB). Gate
(`--require-export`, no status write): all PASS except the waived
orientation heuristic above.
