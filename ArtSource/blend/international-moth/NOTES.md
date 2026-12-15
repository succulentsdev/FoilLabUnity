# International Moth master — notes

Identity: Mach2 (2.4/2.5-era) archetype, D8 default. Generic livery
(white hull, black tramp/carbon), no Mach2 branding pending Grant decision.
Development class: correct = inside class box + Mach2 proportions.

Seeded 2026-12-15 by `Tools/BoatPipeline/builders/build_international-moth.py`
(blockout only; this master is source of truth once hand-finishing starts,
never regenerate over hand work).

Datum: origin hull mid-length, Z=0 static waterline, bow x=+1.678,
transom x=-1.678. `loa` 3.355 hull only; gantry rudder axis x=-2.02,
wand pivot x=+2.02. Beam 2.25 over racks. Spar 6.25.

Known defects / unverified (see spec `unverifiedFields` and
`workspace/international-moth/audit-notes/02-model-audit.md`):
- Hull sections photo-inferred; no dimensioned lines exist publicly.
- Main foil span 0.95 assumed; hull depth/beam, draft, at-rest waterline
  estimated.
- Inspect orientation heuristic reads bow as -X (transom narrower than
  bow section at 12% span); geometry bow is +X by construction.
- Detached warnings on foils/wand/rudder are appendage-to-hull gaps;
  they connect via daggerboard/gantry/bowsprit, not hull surface.
- No catalog/class-bake slot for `classId: moth` yet; Unity integration
  (incl. rudder pivot datum + wand/flap drivers) is separate work.
- No export/register/commit/push without Grant approval.

Round-2 (2026-12-15, reviewer FAIL response):
- Needle bow stations, faired/intersecting bow pod, wing dihedral
  0.30->0.44 root-to-tip, cambered round-corner tramps + lacing,
  rack cross tubes bent along frame diagonals joining frames+hull,
  hiking straps hull-attached lying on tramp, cockpit lines/cleats/
  mainsheet bridle, deck-sweeper sail foot.
- Driven origins on axes: Tiller/Rudder (-2.02,0,0.18), Wand/Paddle
  (2.02,0,0.38), flaps at hinge lines; GLB nodes sit at parent pivot
  (zero local translation) so node yaw rotates about the stock axis.
- Depth reconciled: spec hullDepth 0.40 = deck crown to keel;
  measured hull 0.406, hull beam 0.35 exact, dimension checks
  non-vacuous and PASS. Orientation heuristic now reads bow +X
  (needle bow narrower than transom section); no waiver needed and
  geometry was never flipped.
- Overlay (round-3 fix): class sail-plan drawing tagged
  drawing_side on a mast+waterline basis, not hull length. Scale
  from the dimensioned overall mast height above deck 6.250 m
  (588 px, 94.08 px/m); origin aligns model mast station x=0.45 m
  and waterline z=0. Matched render `side_hull_sail.png` is
  hull+pod+case+step+mast+boom+mainsail only (wand/gantry/rudder/
  foils/racks/stays hidden at render, no geometry change), so the
  silhouette extent is hull+sail like the drawing; explicit
  silhouette polygon excludes insignia/dimension text. Result:
  IoU 0.621 (was 0.08 on the mismatched wand-to-rudder-foil vs
  hull basis), length err -6.15% (model 3.531 m vs drawing
  3.763 m), station bottom median err 0.159 m, top median
  1.180 m. drawing_iou WAIVED with measured evidence: the drawing
  is internally inconsistent, so IoU 0.70 is unreachable for a
  correct boat. At mast scale its hull spans 3.75 m vs class
  3.355 m (+12%), bow sits at world x=0.96 vs model 1.678, clew
  at x=-2.46 vs its own dimensioned boom foot 2.439 m from the
  mast (x=-1.99), sail polygon measures 11.7 m2 vs class
  8.25 m2, and drawn hull depth is 0.26 m vs 0.406 m. The top
  station error is the old fuller leech/foot, not model error;
  mast, head height, and hull bottom align on the overlay
  (progress/03-overlay-fix/). Waiver lifts if a dimensioned
  modern sailplan/lines drawing lands. drawing_plan WAIVED: no
  dimensioned plan/lines exist publicly; overhead Mach2 photo is
  perspective, not orthographic.
- Detached warnings remaining are explained, not geometry gaps:
  foils/flaps/rudder/wand connect via daggerboard/gantry/bowsprit,
  tramp lacing connects tramp-to-hull; detector measures vertex gap
  to hull surface only.
- Still blocked for registration (not model defects): no Unity
  catalog/class slot, replace: [], rudder-pivot datum + wand/flap
  driver decisions, Grant approval. No register/commit/push.

BoatPBR (2026-12-15): `apply_boat_pbr.py international-moth` dry-run
then apply (reports in `workspace/international-moth/progress/pbr/`).
6 materials wired to derived 512px maps in `ArtSource/blend/_pbr/`
(relative `//../_pbr/`): Hull_Gelcoat fiberglass scale 3.56,
Carbon weave 3.32, Foil_Carbon weave 7.6, Trampoline
alttrampolinefabric 27.44, Metal mattemetal 8.85, Rigging_Wire
steelcable 48 (cap). Sail_Main and Hiking_Strap kept. Base colours
and rough/metal bases preserved (ORM absolute, factors 1.0).
After renders (fast, side/top/iso_bow/iso_stern/full_rig_iso) in
`progress/pbr/`; iso checked visually, no missing-texture magenta.
Inspect: dims PASS, 8,204 tris, detached 9 (explained above).
Hull-only export round-trip PASS (7,492 tris, new exports/model.glb);
GLB carries normal+metallicRoughness+occlusion on 6 of 7 exported
materials (Hiking_Strap intentionally plain) + KHR_texture_transform.
Gate FAIL only on pre-existing detached_parts + drawing IoU/coverage
(waivers above). Pre-PBR master preserved as
InternationalMoth_master.blend1. No builder rerun, register, commit,
or push.
