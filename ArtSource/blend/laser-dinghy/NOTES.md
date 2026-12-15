# ILCA 7 (Laser) master notes

Identity: ILCA 7 / Laser Standard, Mk II sail era. Refs: ILCA class rules
eff. 2026-08-10 (D.4.3 plan/fittings, E.3 appendages, F.6 spars, G.3.3 sail)
in pipeline workspace refs (reference-only).

Dimensions adopted 2026-12-15: LOA 4.23, beam 1.37, draft 0.787 board-down
(published ILCA figures); transom ~1.00 (D.4.3 MAX 1067/MIN 965); cockpit
aft end 0.684-0.796 fwd of transom; mast step ~2.925 fwd of transom
(Pivot_Mast x +0.80, moved from catalog +0.75 — drift to accept at register);
daggerboard chord 0.341/max thick 0.033, rudder chord 0.203/max thick 0.020 (E.3).
Mast spar assembled 6.32 (maxima 3.600+2.865 incl. plugs), air draft ~6.60.
Hull depth spec 0.43 (keel -0.118 to bow sheer/crown ~0.32, round-2 sheer rise).

Collections: EXPORT_HULL (hull, deck gear, board, rudder, Tiller driven node),
RIG_REFERENCE (mast, level boom, Boom_Vang, Mk II Sail_Main; never ships
hull-only), PIVOTS (empties), REFS, SCRATCH.
Livery: white gelcoat, red stripe just below gunwale flange, grey-blue nonskid,
pale blue-grey foil blades (Mat_Foil_Blade).

Round 2 (2026-12-15, reviewer FAIL fixes): sheer rise to bow + deeper forefoot,
pronounced flange lip, cockpit narrowed (half-width 0.27) and deepened
(sole -0.035) with centreboard case, foil tip taper/sweep, rudder stock
bridging blade to transom (zero detached), boom level with separate vang,
solidified Mk II sail in RIG_REFERENCE, workspace master.blend shadow removed
(ArtSource master is sole source; pipeline build writes workspace copy first,
copy over and delete it after each build).
Calibrated overlays: D.4.3 plan rotated crop scaled bow-tip-to-transom = LOA
(schematic: max beam reads 1.42 vs 1.37 published); dealer side profile scaled
by hull LOA (schematic: sail height compressed vs 6.60 air draft, so side IoU
has a low ceiling — named waiver, not a model fault).

Known defects: hull sections photo-inferred (no lines plan, no bottom ref);
draft measures 0.798 vs 0.787 spec (foil tip rounding, within tolerance);
catalog mast/boom pivot drift unaccepted until registration.
Candidate GLB in progress/02-round2, not registered/committed/pushed.

BoatPBR (2026-12-15, `Tools/BoatPipeline/apply_boat_pbr.py laser-dinghy`,
dry-run first; reports in workspace `progress/pbr/{dry-run,apply}.json`):
7 materials applied at 512px derived maps in `ArtSource/blend/_pbr/`
(`//../_pbr/` relative): Mat_Anodized_Spar + Mat_Black_Hardware =
mattemetal (scale 22.66/6.48), Mat_Stainless = polishedaluminum (11.03),
Mat_Hull_Gelcoat + Mat_Hull_Stripe + Mat_Foil_Blade = fiberglass
(7.61/7.61/2.0), Mat_Deck_Nonskid = diamondshapedgriptexture (48.0
clamp). Mat_Sail_Cloth kept untouched; tints/livery preserved (no scan
albedo imposed). After renders (10 views + contact_sheet) in workspace
`progress/pbr/`, visually clean, no missing textures. Inspect clean
(pivots 0.0 m, waterline -0.002 m, 0 non-manifold/zero-area/detached).
Hull-only export round-trip PASS (25,168 tris, Draco, Tiller survives, 10
embedded images; spar material correctly absent hull-only). Gate 14/15:
only pre-existing drawing_side IoU 0.569 schematic-waiver fails. No
builder rerun, no register/commit/push.
