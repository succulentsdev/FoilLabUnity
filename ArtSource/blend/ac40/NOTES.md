# AC40 master notes

Identity: one-design AC40 (McConaghy), generic launch livery kept deliberately
(white bow, black aft, halftone fade, AC40 text reads correctly both sides);
team paint is a material variant later. LEQ12 geometry excluded. Refs in
pipeline workspace (reference-only): front studio rendering, foil close-up,
twin-skin side photo, class rule v2.11. No public lines plan exists; hull and
foil shape calls are photo/render-based.

Integrator pass 2026-12-15 (audit: workspace/ac40/audit-notes/02-model-audit.md):

- Spec pivots synced to builder/catalog exactly, geometry did not move; wheel
  and jib-car pivots added; dimension bases declared (`loaIncludes: hull`,
  `beamIncludes: hull_deck`, `mastHeightBasis: spar`, airDraft 18.84).
  Inspect pivot diffs now populate, max diff 0.0.
- Hull depth/waterline datum measured: keel -0.357, deck ~1.00, hullDepth
  1.42, waterlineOffsetY 0.357 (replaces unverified 1.56/0.0).
- Foil arms: S-curve in front view per studio rendering (shoulder out, bow
  outboard to y~2.68 mid-depth, back in to bulb y 2.518), black carbon full
  length, swept T-wing with dihedral break at bulb and separate flap, outer
  tip at draft 3.50. Cant pivot unchanged.
- Bustle deepened/narrowed with concave undercut per front rendering.
- Bowsprit shortened/thickened (tip 0.32 m past bow), forestay/jib tack at
  sprit tip. Mast D-section 250x394 mm, renamed `Mast`; boom + twin-skin
  main + jib modeled in RIG_REFERENCE.
- Foredeck pad grid removed; windscreens lowered/tightened; pod seat backs
  and footrest bars added; hull/detail density cut for tri budget.
- Collections EXPORT_HULL/RIG_REFERENCE/PIVOTS/REFS/SCRATCH; Mat_* materials;
  hull hardware renamed clear of rig-name substrings (StepCollar,
  SelfTackingTrack/Car, ControlLines) so hull-only export keeps it.
  FoilPockets UVs added; no missing-UV objects.

Known defects: foil span/cant and hull sections photo-estimated (no drawing);
mast rake/spreader geometry unverified; sail shapes approximate reference
only; non-manifold edges remain in small detail (see inspection.json);
Unity appearance (180-degree rotation, waterline) unverified. Candidate GLB
in workspace progress/01-integrator, not registered/committed/pushed.

## Round 2 (2026-12-15, reviewer FAIL fixes)
- Workspace `master.blend` shadow removed (identical copy in workspace checkpoints); builder default output is this tracked master.
- Foil arm thickness ratio 0.11 -> 0.14 (root ~119 mm; front studio rendering arm ~90-110 mm at 3.38 m beam scale).
- Topology: Hull triangulated + zero-area faces deleted (1807 -> 16), ControlLines weld removed (356 -> 0 non-manifold there), TelemetryScreens solidified. Remaining 83 non-manifold edges are Hull holes-fill seams; hull boundary is closed.
- Hull station density trimmed so hull-only export decimates under the 50k contract budget: round-trip 49,824 tris, all export checks pass.
- Waterline gate now checks: delta -0.0001 m vs spec 0.357. Catalog `waterlineY: 0` drift remains named for Grant at registration, not accepted here.
- No public AC40 lines plan: drawing overlay is a named waiver + calibrated side-photo overlay (IoU 0.256, foiling photo vs side_full render; indicative only). No calibrated drawing_plan exists.

## Round 3 (2026-12-15, re-review FAIL fixes)
- Topology claim corrected: round-2 "hull boundary is closed" was wrong. Fresh dump found 80 Hull wire edges (zero linked faces, holes-fill seams) plus boundary loops. Builder cleanup now welds seam duplicates (tube meshes excluded), deletes wire edges, applies Hull bevel before cleanup (its slivers only showed in evaluated mesh), and collapses the collinear transom-bottom seam fill. Verified fresh: non-manifold 0, zero-area 0 across the whole master; inspect dim/symmetry/pivots/waterline/detached pass; hull-only export round-trip passes all checks at 46,264 tris.
- Overlay recalibrated on hull basis: hull polygon traced in side_alinghi foiling photo (stern tip x92 to bow tip x638 = hull LOA 11.808 m, bowsprit excluded; old calibration wrongly used sprit tip x695 against side_full rig render, IoU 0.256). Matched against new hull-only ortho render `side_hull` (progress/03-fix/render_side_hull.py; only Hull visible). Result: IoU 0.780 (clears 0.70), length err -0.25%, station bottom median err 0.043 m, top median err 0.195 m. Bottoms align; model deck/pods read high forward vs the photo. Waterline_y_px estimated by centring model hull depth on the photo hull band; heave/heel/perspective unknown, so station tops are indicative.
- Waiver: `drawing_plan` waived. No public AC40 lines plan or dimensioned plan drawing exists; hull-basis side photo evidence above (IoU 0.780, bottom stations 0.043 m) is the substitute, not a fabricated plan calibration. Waiver lifts if a real drawing lands.
- Screenshots: progress/03-fix/ (overlay, comparison board, side_hull render, hull grid).

## Round 4 (2026-12-15, Grant photo fixes: arm squiggle + top outline)
- Foil arm centerline deepened per Grant's foiling photo (refs/grant-ac40-foil-arm.jpg, EXIF-stripped, reference only) + front studio/crane refs: old shallow C (max y 2.68 at 52% of drop, lower leg near-vertical) -> shoulder arch out of topsides, upper leg held inboard longer, bow max y 2.816 at z -2.28 (~75% of drop), long inward diagonal into bulb y 2.518 with visible elbow. Pivot/bulb/wing/flap/draft unchanged.
- Top-view plan indents fixed per Grant screenshot (refs/grant-ac40-top.jpg): foil pocket depth PK_D 0.05 -> 0.012 (outline dip at foil station 1.688 -> 1.647 m removed; now smooth taper 1.688 -> 1.672 -> 1.661) and FoilHousing blister tucked inside outline (ymax 1.737 -> 1.677, hull max 1.688).
- Verified: inspect dims fails=0 (LOA 11.800, beam 3.3753, depth 1.4237, draft 3.4587), symmetry RMS 0.0022, pivots max diff 0.0001, waterline delta 0.0, detached [], topology non-manifold 0 / zero-area 0. Hull-only export round-trip all checks pass, 46,504 tris vs 50k, Draco, zero rig meshes (progress/04-arm-curve/ac40_hull-only_candidate.glb). Gate: all pass except waived drawing_plan coverage, as round 3.
- Screenshots: progress/04-arm-curve/ before-after front/top/top-crop/photo-iso-side. Nothing registered/committed/pushed.

## Round 5 (2026-12-15, Grant top-view dent + arm squiggle trace)
- Top-view indent root cause was NOT the foil pocket (round-4 fix insufficient): the
  HB->HB_R forward-table blend (x=1.0..1.6) dipped plan half-breadth to 1.589 m at
  x=1.0 then bulged back to 1.627 m at x=1.5, both sides. Replaced with one
  monotonic HB outline table (max 1.690 at x=-0.5, smooth steepening taper to bow);
  edge_hb reads the single table, HB_R=HB. Pocket depth PK_D 0.012 -> 0.005.
  After mesh bins: 1.688 @x=-0.6, 1.674 @0.5, 1.654 @1.0, 1.628 @1.5, 1.596 @2.0 --
  monotonic, no local indent, both sides identical.
- Foil arm centerline re-traced from Grant's canted-up crop
  (refs/grant-ac40-arm-squiggle.jpg, EXIF-stripped): normalized root-to-bulb
  deviation peaks 0.289 of chord at s=0.575, crest s~0.57-0.67, long run to bulb.
  Mapped onto deployed pivot->bulb chord, deviation scaled 0.92 (crest max y
  2.80 ctrl / ~2.84 smoothed, as round-4/studio). Exits hull low, steep concave
  rise, rounded crest, long diagonal run into bulb. Pivot/bulb/draft/beam unchanged.
- Verified: inspect dims fails=0 (LOA 11.800, beam 3.3753, depth 1.4237, draft
  3.4587), symmetry RMS 0.0022, waterline delta 0.0, detached [], topology
  non-manifold 0 / zero-area 0. Hull-only export round-trip all checks pass,
  46,074 tris, Draco, zero rig meshes. Gate all pass except waived
  drawing_plan coverage, as rounds 3-4.
- Screenshots: progress/05-outline/ before-after top crop/full/front, arm trace
  overlay + mapping plot, outline plot + numbers. Nothing registered/committed/pushed.

## Round 6 (2026-12-15, Grant: rematch S foil curve to picture)
- Round-5 trace was off because its endpoints were wrong: root 36 px too low
  inside the hull, bulb 22 px too low, crest/long-run points 13-25 px under
  the arm. That inflated deviation to 0.289 of chord and, mapped onto the
  pivot->bulb chord, put the crest too early (deviation peak s=0.41 of the
  visible arm vs photo s=0.58), exit tangent 7 deg off chord (photo 20 deg),
  bulb approach 25 deg (photo 36 deg). Deviation RMS error vs the photo
  centerline was 0.048 of chord.
- Pixel centerline re-extracted (darkness-weighted column centroids):
  deviation peaks 0.239 of chord at s=0.58 hull-exit->bulb, steep concave
  rise, rounded crest, long run still descending into the bulb. New ctrl
  maps that profile unscaled onto the deployed hull-exit (y 1.58, z -0.10)
  -> bulb chord, pre-exit points bending from the cant pivot to meet the
  exit tangent. Deviation RMS error now 0.0013 of chord; crest max y 2.885
  (round-5 smoothed path 2.800). Pivot/bulb/beam/draft/outline unchanged.
- Verified: inspect dims fails=0 (LOA 11.800, beam 3.3753, depth 1.4237,
  draft 3.4587), symmetry RMS 0.0022, pivots max diff 0.0001, waterline
  delta 0.0, detached [], topology non-manifold 0 / zero-area 0. Hull-only
  export round-trip all checks pass, 47,754 tris vs 50k, Draco, zero rig
  meshes. Gate all pass except waived drawing_plan coverage, as rounds 3-5.
- Screenshots: progress/06-arm-rematch/ trace overlay aligned root-bulb,
  profile compare, before-after front/side/iso. Nothing
  registered/committed/pushed.

## Round 7 (2026-12-15, Grant: fix the top squiggle)
- Round-6 arm was fair in front view but dead straight in plan (x
  constant, 0.85 m root chord by path index), so from above it read as
  a broad rectangular paddle meeting the hull at sharp corners, with a
  kink/notch at the housing. Hinge caps also sat at ymax 1.725, 37 mm
  proud of the 1.688 hull outline (black tab in Grant's top crop).
- Fix is plan-only; round-6 Y/Z ctrl untouched, so front S profile,
  pivot, bulb, beam, draft and hull outline are preserved. Centreline
  gains a smooth aft sweep (zero slope at both ends, peaks 0.17 m aft
  around crest/lower leg, returns to bulb station), chord tapers by
  spanwise station (0.80 inside hull -> ~0.59 at exit -> 0.44 bulb,
  thickness ratio 0.15 keeps root ~120 mm), housing shortened to the
  root chord (ymax ~1.65), pocket lips seated 14 mm inside the hull
  side (ymax 1.674), hinge/clevis seated inside the pocket
  (ymax 1.620). No sharp bend at housing; arm edges fair into hull.
- Verified: inspect dims fails=0 (LOA 11.800, beam 3.3753, depth
  1.4237, draft 3.4587), symmetry RMS 0.0022, pivots max diff 0.0001,
  waterline delta 0.0, detached [], topology non-manifold 0 /
  zero-area 0. Hull-only export round-trip all checks pass, 47,754
  tris vs 50k, Draco, zero rig meshes. Gate all pass except waived
  drawing_plan coverage, as rounds 3-6. Master md5 8d73229e...
- Screenshots: progress/07-top-squiggle/ before-after top full/crop,
  front, iso. Nothing registered/committed/pushed.

## Round 8 (2026-12-15, Grant: smooth S chord, arms straight out top-down)
- Bend diagnosis: round-6/7 centreline was Catmull-Rom through the photo
  trace -- only C1. Tangent angle reversed 23.3 deg in total along the
  arm, curvature peaked 2.66 /m with jumps up to 1.47 /m between rings,
  and ring spacing varied 0.058-0.156 m. That is the visible elbow.
- Fix: G2 penalized cubic B-spline fit to the same trace
  (`fair_bspline_path`, 12 control points, third-difference
  curvature-variation penalty, exit/crest/bulb weighted, endpoints
  exact), resampled at uniform 86 mm arc length, 60 rings. Tangent
  rotation now monotonic (0.00 deg reversal), curvature max 1.35 /m,
  max curvature jump 0.30 /m, crest max y 2.868 (was 2.885), trace
  residual RMS 31 mm / max 59 mm. Smooth S, no elbow/kink.
- Plan correction: round-7 aft sweep reverted. Centreline x constant,
  arms go straight out top-down as Grant specified; round-7 chord
  taper (0.80 -> 0.44) and root/housing seating kept.
- Verified: inspect dims fails=0 (LOA 11.800, beam 3.3753, depth
  1.4237, draft 3.4587), symmetry RMS 0.0022, pivots max diff 0.0001,
  waterline delta 0.0, detached [], topology non-manifold 0 /
  zero-area 0. Hull-only export round-trip all checks pass, 48,394
  tris vs 50k, Draco, zero rig meshes. Gate all pass except waived
  drawing_plan coverage, as rounds 3-7. Master md5 741e0d59...
- Screenshots: progress/08-smooth-s/ before-after front/top full/top
  crop/iso, trace overlay, curvature-tangent plot, numbers.txt.
  Nothing registered/committed/pushed.

## BoatPBR (2026-12-15)

Applied in place via `Tools/BoatPipeline/apply_boat_pbr.py ac40` (dry-run
first; packing per `workspace/boatpbr/PACKING.md`, derived 512px maps in
`ArtSource/blend/_pbr/`, referenced `//../_pbr/...`). Builder NOT re-run:
round-8 geometry survives untouched (pre-PBR master md5 `741e0d59...`
preserved as `ac40_master.blend1`; hull-only export tris unchanged at
48,394). 9 materials wired: fiberglass gelcoat on hull/deck livery
(scale 21.24), weave carbon on carbon/foil/trim, mattemetal
hardware/metal, standardrope lines, diamond nonskid (scale 48).
Kept untouched: glass, sail, screen. Livery basecolor preserved.
Master sha256 `ae71d8ff...` (was `0d96cd88...`).

Evidence in `Tools/BoatPipeline/workspace/ac40/progress/pbr/`: dry-run +
apply reports, 10 after renders (fast/transparent, visually checked:
livery intact, no missing-texture magenta, smooth S arms), inspection,
gate, hull-only candidate GLB. Inspect: dims 0 fails, symmetry RMS
0.0022, pivots max diff 0.0001, waterline delta 0.0, non-manifold 0,
zero-area 0, detached 0. Export round-trip PASS: 48,394 tris, Draco,
zero rig meshes; candidate GLB 5,006,844 bytes (16 embedded images;
512px PBR maps embedded). Gate (`--require-drawings both
--require-export --no-write-status`): every check passes except the
pre-existing waived drawing_plan coverage (drawing_side IoU 0.78
passes). Not registered/committed/pushed.
