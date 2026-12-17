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

Pass 1-3 (2026-12-16, `edit_hull_wings.py`, run on `InternationalMoth_master.prev.blend`):
- Hull relofted (96 stations): slab sides, flat sheer z 0.30-0.33, keel
  -0.08 at 60 % from transom rising to +0.07 at the transom and into a spoon
  bow; hard transom. Bow_Pod removed. LOA/beam/depth unchanged (3.355 / 0.35 / 0.41).
- Stations from the bow: mast 0.95 m (was 1.23), main foil 1.50 m (was 1.57).
  Basis: Grant's 4 photos + a Mach2 owner's forum figures (mast stump ~0.90 m,
  main foil ~1.60 m; boatdesign.net "International Moth Design"). Not class data.
- Wings: straight bars, root x +0.48 .. -1.00, outer tube x +0.15 .. -0.72,
  tip 0.67 m above deck (~36 deg). Tramps, straps, shrouds, forestay (now to
  the hull bow), wand linkage, control lines, bridle rebuilt to suit.
- Wand now trails aft-down (Pivot_Wand rot Y 76 deg); still too short (~0.6 m vs ~1.1 m).
- Open: no profile gate / pipeline lint run; under-wing struts unverified and
  omitted; foils still dark (photos show white); spec pivots updated to match.
  Side-by-sides: ArtSource/captures/international-moth/pass3_*.png. Awaiting
  Grant sign-off before export.

Pass 4-7 (2026-12-16, camera-matched to photo 4; Grant: "stop using grids, not side-on shots"):
- Method: fit a pinhole camera to photo 4 (hull silhouette, then 5 hull keypoints:
  forefoot, stem top, transom top/bottom, bowsprit tip; 5.6 px rms) and overlay model
  silhouettes and per-plane outlines (side / bottom / deck / ends, by face normal).
  Scripts were scratch-only; boards in ArtSource/captures/international-moth/pass7_*.
- Hull type: photos 1+4 (deep white hull). Photos 2/3 are shallower boats, not matched.
- Hull: dreadnought stem (forefoot forward-most, deck edge set back 0.11 m), keel
  -0.134 (deepest ~45 % from bow) to -0.105 at transom, flat deck edge 0.43-0.44,
  foredeck crown up to 0.115 at centreline ~0.5 m from bow, rounder bilge.
- Stations from bow: mast 0.96, main foil 1.48 (at hull bottom), rudder stock
  0.52 m aft of transom (x -2.20). Main + rudder struts raked 12 deg tips-forward
  about the hull bottom / gantry head; horizontal foils kept level.
- Wings: forward-swept trapezoid, root x +0.86 .. -1.00, outer tube x +1.08 .. 0.00,
  tip 1.32 (~43 deg). Wand 1.52 m, -5 deg. Foils/board/rudder white (all photos).
- Open: mast rake (photo 4 suggests far more than the reference rig), hull beam
  and deadrise unverified (volume 0.56 m3 looks high), far-wing visibility suggests
  the photo-4 camera height is still uncertain. No export/commit; awaiting sign-off.
- Pass 8 (photos 6 + 7, Grant): strut rake reverted to 0 - the apparent strut lean is
  tips-forward in photos 2/3/4 but tips-aft in photos 6/7, so it is viewpoint/heel, not
  geometry. Wand rest pose 25 deg trailing (driven node). Photos 2/3/6/7 show shallower
  hulls with a near-plumb stem and the bottom sweeping up to a shallow bow; only
  photos 1/4 show the deep dreadnought hull now modelled. Design choice pending Grant.
- Pass 9 (2026-12-16): Grant ruled "shallow plumb bow" (photos 2/3/6/7). Hull rebuilt:
  flat deck 0.33 with light camber, max depth 0.43 near mid-length, keel rising from
  ~70 % to a ~0.21 m near-plumb stem with 3 cm top-forward overhang (photo 7 Swift).
  Wings/appendages kept. Open: wing station (photos 6/7 hint it sits further aft),
  hull beam. Boards: captures/international-moth/pass9_*; older passes in old/.
- Pass 10 (2026-12-16): Grant: wings aft, keep fixing the bow chine against photo 7.
  Sections rebuilt with an explicit deck-edge bevel (chine) that grows from 2 cm aft
  to 6 cm at the stem, sharp edges at chine and deck edge. Keel/stem fitted to the
  Swift via a camera match on the red topsides (IoU 0.90): stem ~0.27 m deep, forefoot
  1.5 cm ahead of the deck edge, keel rising from ~45 % LOA. Wings now start just aft
  of the mast (root x +0.08, swept aft) and run to near the transom (photo 6).
- Pass 11 (2026-12-16): Grant: hull signed off as "in a good place"; wings from photo 8 (AUS boats).
  Wing root now x -0.20..-1.14 (~56-84 % LOA from the bow), tip -0.63..-1.50: near-constant ~0.9 m
  chord, swept aft ~0.4 m. Shroud lands on the front outer corner (lime line in photo 8); no forward
  brace visible, none modelled. Dihedral (~40 deg, tip 0.82 m above deck) unchanged - consistent with
  photo 8 at ~20 deg heel, not camera-fitted.
- Pass 12 (2026-12-16): Grant: "forward dip" not on the real boat. Cause: the deck-edge bevel grew
  2->6 cm toward the bow, pulling the sheer down. Bevel now a constant 2 cm; keel/stem lines unchanged.
  Wing dihedral: no published figure (IMCA class rules 2024 only cap overall beam at 2250 mm; Mach2,
  WASZP, class sites give none). Measured from photos: photo 3 (side-on, long lens) ~41 deg (tip 0.82 m
  over deck at 0.93 m reach), photo 4 camera fit ~45 deg (heel poorly constrained). Set 41 deg.
- Pass 13 (2026-12-16): Grant: divot in the bottom. Cause: keel table had a knuckle at ~70 % LOA
  (slope 0.07 -> 0.30) and a flat at the stem. Keel is now one fair cubic through the photo-7
  camera-matched points (max deviation 0.8 cm; photo-7 residual still <= ~1 cm on the better fit).
- Pass 14 (2026-12-16): rudder gantry rebuilt from photos 4/8. Per side a closed triangle in profile:
  upper arm aft at deck level, lower arm rising from just above the transom bottom, both landing on a
  vertical rudder-head cheek (Gantry_Head_Port/Stbd, either side of the blade) plus a small cross
  bridge aft of the blade (Gantry_Head_Cross). Arms converge in plan. Rudder stock station unchanged
  (x -2.20). Photo 8's gantry looks shorter (~0.35 m vs our 0.52 m) - left as is pending Grant.
- Pass 15 (2026-12-16): Grant: shorten the gantry. Rudder stock now 0.35 m aft of the transom
  (x -2.027, photo 8); gantry, rudder blade/foil and tiller follow. Spec pivots updated.
