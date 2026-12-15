# 18ft Skiff master notes

Identity: Australian 18ft Skiff, No.1 rig (D1 default), generic livery.
Seeded 2026-12-15 by integrator pass from `builders/build_18ft-skiff.py`
(blockout generator only; this master is source of truth once hand-finished).

Audit fixes applied at seed (workspace audit-notes 03+04): separate fixed
bowsprit (0.625 m fwd stem) + removable prod (tip 3.775 m fwd stem, bobstay
strut 115 mm above keel line, side stays); racks 4.270 m overall incl. tube
at 6 deg dihedral, coarse tramp net; finer bow plan stations; stem rake
10 deg; deck crown 28 mm; recessed chute; boom shortened (end near gantry)
with gooseneck 0.97 m above heel; chainplates y=+-1.78 on front wing mounts
with caps/lowers/diagonals and two forestay positions; rudder deepened to
~-1.20 m tip, exact `Tiller` node under `Pivot_Rudder` empty; pivot empties;
EXPORT_HULL / RIG_REFERENCE / PIVOTS / REFS / SCRATCH collections, hull-only
export default.

Known defects / unverified: hull beam 1.86 vs published ~2.0; sections and
board/rudder profiles photo-inferred (mould drawings class-controlled, no
public lines plan); livery generic white, no sponsor graphics/UV artwork yet;
catalog pivots (mast/boom) drift vs spec until re-register is approved;
Unity double-rig fix is fleet contract work, not done here.

Round2 (review FAIL fixes): finer bow stations (half-breadth 0.64@x0.9, 0.42@1.5,
0.26@2.0), tramp pitch 220mm straps, No.1 main/jib/spi + trap wires in
RIG_REFERENCE, red/black test livery wrap proving UVs both sides, dark carbon
foils, prod tip z 0.30, zero-area faces 0. LOA basis hull_sprit (hull+prod
9.266 measured, gantry rudder excluded; loaOverall assembly 10.09). Calibrated
League drawing_side (length err 0.7%) + drawing_plan inset (stylized narrow
beam, plan IoU not meaningful). Catalog pivot drift + Unity M5 still owed.

Overlay fix (2026-12-15, review P0-1/P1): comparison rebuilt working.
Side: drawing_side recropped full hull/board/rudder from League graphic
(plan inset whited out), bow_direction=left (was missing: model pasted
mirrored off-canvas, IoU 0.0). Calibrated prod-tip to transom 9.265 m.
Result: IoU 0.407, length err -7.0% (drawing bbox spi luff to rudder vs
model prod to rudder), 9 stations, bottom median err 0.149 m (hull/board
bottoms align), top median err 3.725 m. WAIVER (drawing_side IoU < 0.70):
the League graphic is stylized marketing art, not a lines plan (mould
drawings class-controlled, no public lines plan exists). At hull scale
its masthead sits ~9.7 m over waterline vs model ~10.7 m air draft and
its spinnaker is drawn far larger than the No.1 spi, so full-rig
silhouette IoU cannot reach 0.70 for a dimensionally correct boat; the
hull/prod/board alignment (bottom stations, length) is the meaningful
measurement and it passes. Do not shrink rig to chase graphic IoU.
Plan: inset recalibrated transom to bowsprit tip = hull 5.49 + fixed
bowsprit 0.625 = 6.115 m and matched against hull+bowsprit top render
(top_hull), consistent basis both sides (was hull calibration vs
10.075 m prod-to-rudder assembly, length err 91.94%). Result: IoU 0.703
(clears 0.70), length err -0.99%, 9 stations, top/bottom median errs
0.095/0.127 m. No plan waiver needed.
Contact sheet progress/03-overlay-fix/contact_sheet.png: iso_bow_full,
side_full, bow_full, top_full, top_hull, full_rig_iso, all mastheads
uncropped (verified panel bboxes).

BoatPBR (2026-12-15, `Tools/BoatPipeline/apply_boat_pbr.py 18ft-skiff`,
dry-run first; reports in workspace `progress/pbr/{dry-run,apply}.json`):
6 materials applied at 512px derived maps in `ArtSource/blend/_pbr/`
(`//../_pbr/` relative): Mat_Carbon + Mat_Foil_Carbon =
weavepatterntrampolinefabric (scale 20.88/14.88), Mat_Deck_NonSkid =
diamondshapedgriptexture (33.21), Mat_Grip_Pad = foamornonslipmaterial
(33.21), Mat_Hull_Livery = fiberglass (9.88, HullLivery base image kept),
Mat_Trampoline = alttrampolinefabric (48.0 clamp, tint kept, no scan
albedo). Kept untouched: chute mouth, footstrap, all sails. After renders
(10 views + contact_sheet) in workspace `progress/pbr/`, visually clean,
no missing textures. Inspect clean (pivots 0.0012 m, waterline -0.0004 m,
0 non-manifold/zero-area/detached). Hull-only export round-trip PASS
(25,814 tris, Draco, Tiller survives, 12 embedded images incl. normal/ORM
for all 6 applied materials in the GLB). Gate 14/15: only pre-existing
drawing_side IoU 0.407 waiver above fails. No builder rerun, no
register/commit/push.
