# F50 master notes

Identity: SailGP F50, current titanium T-foil era (2025+), 24 m wing.
L-foil references are banned for appendage shape. No dimensioned official
drawing is public; overlay evidence is photo-proportion only.

Integrator pass 2026-12-15 (audit-notes/02-model-audit.md):
- Three cockpit wells per hull (helm/grinder/forward), recessed, flush lips.
  Boolean must use FAST solver; EXACT leaves raised port well walls.
- Appendage beam 8.8 m overall: T-foil outboard tip 4.34, rudder elevator
  tip 4.36, hull outer 4.40 (half-beam). Long inboard arms, swept plan.
- Flat aero front/rear beams, solid foredeck panels, spine flat deck + V
  underside, rear beam TE near transoms.
- Wing 24.0 m span foot->tip; air draft 25.80 m. Rig in RIG_REFERENCE.
- Raked rudders, gull elevator, driven `Tiller` empty + Tiller_Arm/tiebar.
- Collections per master contract; pivots are empties; EXPORT_HULL 37.8k tris.

Known drift vs catalog (not registered): waterlineY spec 0.28 vs catalog 0;
Mast_Flap_2/3 pivot heights moved with 24.0 m span. Register only with
Grant approval and --accept-drift named.

Round-2 2026-12-15 (review.md FAIL items):
- Workspace shadow killed: workspace/f50/master.blend byte-identical to
  ArtSource master (md5 bc4a325a…), workspace spec.json synced from
  specs/f50.json. Gate evidence now describes the tracked master.
- Hull-only export on record: exports/model.glb + export_validation.json,
  all 7 round-trip checks pass, 37,960 tris vs 50k, zero rig meshes,
  Tiller survives.
- Symmetry max 0.1662 m was grinder crank phase (same rotational phase
  both hulls); cranks now mirrored per hull. Fresh inspect: RMS 0.0005,
  max 0.005 m. Tiller_Arm detached fixed with stock sleeves + gudgeon
  straps into transoms; detached=[].
- Mast gate: spec mastHeightBasis spar (explicit, not legacy_closest),
  measured wing/flap z-length 24.3356 vs 24.0 PASS; wingSpan 24.0
  foot->tip recorded separately. Pipeline has no wing_span basis.
- Livery mirror verified visually round-2 contact sheet: FOIL LAB/FLB
  read correctly on both hull outer sides and wing side_full.
- Overlay waiver: no dimensioned F50 GA drawing is public. Calibrated
  drawing_side (Wikimedia line drawing, LOA calibration in refs
  manifest) IoU 0.456 vs 0.7 min, length err -3.21%; drawing is
  vertically compressed and pre-T-foil, so IoU is indicative only.
  drawing_plan has no public source; plan evidence is deck_overhead
  photo-proportion board in progress/02-round2. Gate provisional:
  all checks pass except drawing IoU (waiver above), drawing_plan
  coverage (warn), reviewer sign-off (awaiting re-review).
- Builder requires Blender 4.2.x: boolean solver FAST enum does not
  exist in Blender 5.0.1 (FLOAT/EXACT/MANIFOLD); EXACT leaves raised
  port well walls. Rebuild with blender-4.2.9.

## BoatPBR (2026-12-15)

- Applied in place via `Tools/BoatPipeline/apply_boat_pbr.py f50`
  (dry-run first; reports + 10 after renders + contact sheet in
  `Tools/BoatPipeline/workspace/f50/progress/pbr/`). 11 materials wired,
  2 kept (Mat_Screen_Smoked, Mat_Wing_Livery). Derived 512px maps in
  `ArtSource/blend/_pbr/`, referenced `//../_pbr/...`; livery/net/carbon
  base images and tints preserved, no albedo replacement.
- Sets: hull livery = fiberglass gelcoat (scale 27, bump 0.25);
  cockpit/flap/foil/gloss-black/jib-panel/satin/wing-rib carbon = weave
  fabric (scale 29.26-32 cap, bump 0.35); deck nonskid = diamond grip
  (48, 0.8); trampoline net = alttrampolinefabric (48, 0.9);
  Mat_Rigging_PBO = steelcable (48, 0.9) - classifier rigging rule fires
  before the PBO/rope rule; PBO is fibre, standardrope may read better,
  flagged not hand-changed. Existing roughness/metallic baked into ORM.
- Workspace shadow removed: `workspace/f50/master.blend` copy broke the
  relative `//../_pbr/` paths (160 missing-image errors, first render
  set invalid) and the pipeline resolver prefers it over ArtSource.
  Deleted the copy; ArtSource master is now the only master, matching
  the Gitana round-2 precedent. Re-render from ArtSource: 0 errors.
  Do not re-copy the master into workspace without also fixing paths.
- After renders (fast, all views): FOIL LAB/FLB livery intact both
  hulls, tramp net + nonskid grain visible, no magenta. Inspect: dims
  PASS, symmetry RMS 0.0005, detached 0, missing UV none, 48,988 tris.
- Export (no register): hull-only GLB 3,740,664 B, 37,960 tris,
  round-trip all 6 checks PASS; 7/8 GLB materials carry
  normal+metallicRoughness+occlusion with KHR_texture_transform.
  Gate (--require-export --no-write-status): FAIL only on pre-existing
  drawing IoU 0.456<0.7 (waived, compressed pre-T-foil drawing) +
  drawing_plan coverage warn; everything else incl. export_roundtrip
  and reviewer_signoff PASS. No builder rerun, no commit/push/register.
  Pre-PBR master is F50_master.blend1.
