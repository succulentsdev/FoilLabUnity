# 49er master notes

Identity: Olympic 49er (not 49erFX). Seeded 2026-12-15, round-2 integrator
pass same day against `workspace/49er/review.md` (FAIL). Builder
`Tools/BoatPipeline/builders/build_49er.py` is blockout generator; this
master is source of truth once hand-finished. Workspace
`workspace/49er/master.blend` is a byte-identical copy of this master
(sync by copy after every build; md5 checked in round-2 report).

## Round-2 fixes

- Wings rebuilt as modern solid composite: continuous white surface,
  slight dihedral/camber, black grip on outer and front edges, dark
  underside, aft tips at x=-2.62 (past transom x=-2.495), overall beam
  exactly 2.90 m. Tubes+segmented tramp removed.
- Gennaker launcher: hi-vis sock along foredeck + white hoop at bow +
  cockpit centre spine, per Ovington top/launcher refs.
- Detached = 0 by geometry: board-case collar joined into Centerboard,
  rudder head arm joined into Rudder_Blade, gudgeon pintles seated on
  transom hull vertex, tiller stock link seated likewise.
- Tiller is the driven-node EMPTY in PIVOTS, child of Pivot_Rudder on
  the stock axis; Tiller_Bar (bar + extensions joined) is its mesh
  child, so GlbHardwareDriver yaw carries the extensions. Confirmed
  against GlbHardwareDriver.cs (exact name "Tiller", child of
  Pivot_Rudder; pivot yaw does not double-drive a child tiller).
- Sails modelled in RIG_REFERENCE only: square-top MainSail, JibSail,
  GennakerSail with Mat_Sail_* materials. Hull-only export strips them.
- Materials: Mat_Carbon / Mat_Trampoline pinned dark; wing composite
  white, launcher hi-vis yellow.
- Stem narrowed (half-beam 0.055 at u=0.96, 0.003 at tip).

## Mast datum (evidence)

Spec restored to fleet semantics: `mastHeight=8.40`, basis `spar`,
`airDraft=8.73`, `sparLength=8.40`. Evidence: Ovington lists 49er
"mast length 8.4"; Mackay FX development note says FX top and bottom
tubes are each about 450 mm shorter than the 49er tubes, and FX mast
height is published 7.5 m, consistent with a ~8.4 m 49er spar. The
7.0 m figure is the FX mast copied into 49er secondary sources; 7.55 m
is likewise FX-era/conflicting. Class rules are manufacture-controlled
and publish no spar length, so this is manufacturer-listing evidence,
not class-rule measurement. Model spar measured 8.404 m, tip 8.731 m
above static waterline.

## Drawing comparison and waivers

- Side: `drawing_side_colour.jpg` calibrated at hull scale
  (bow x=319 to transom x=858 px = 4.99 m, waterline y=1029 px).
  It is a colour illustration, not a measured drawing: at hull scale
  its board tip is ~1.19 m deep vs published draft 1.447 m (board
  drawn partially raised/shallow) and its mast is ~5% tall. IoU and
  station errors are therefore indicative evidence, not a hard gate;
  waiver recorded here per contract.
- Plan: no official plan drawing exists (class rules contain none).
  `top_deck_studio.png` (Ovington near-plan photo) is calibrated as a
  photo-plan comparison on wing-tip beam (947 px = 2.90 m). Perspective
  and watermark limit precision; waiver recorded here.
- Hull sections and board/rudder profiles remain photo/drawing
  inferred; no public lines plan.

## Verification (round 2)

Spec'd inspection regenerated from the ArtSource master into
`workspace/49er/inspection.json` (dimensions/waterline checks
non-empty): LOA 4.99, beam 2.90, hullBeam 1.752, draft 1.448,
mast spar 8.404 (basis spar), waterline delta 0.0, pivots diff 0.0,
symmetry RMS 0.0029, detached 0, 0 non-manifold, 0 zero-area.
Hull-only export round-trip passes (see workspace exports/
export_validation.json): no rig meshes, pivot empties at spec
positions, Draco on, Tiller driven node survives, tris under 50k
counted from the GLB. Catalog pivots/waterline/replace match spec,
no drift. No register/commit/push; Unity screenshot (orientation,
waterline, double rig, Tiller drive) still owed at registration.

BoatPBR (2026-12-15, `Tools/BoatPipeline/apply_boat_pbr.py 49er`, dry-run
first; reports in workspace `progress/pbr/{dry-run,apply}.json`):
7 materials applied at 512px derived maps in `ArtSource/blend/_pbr/`
(`//../_pbr/` relative): Mat_Carbon = weavepatterntrampolinefabric
(scale 18.39), Mat_Deck_Nonskid = diamondshapedgriptexture (48.0 clamp),
Mat_Grip = gripmaterial_0020_2k_FMNYNn (48.0 clamp), Mat_Hull_Gelcoat +
Mat_Hull_Stripe + Mat_Wing_Composite = fiberglass (8.98/8.98/5.94),
Mat_Stainless = polishedaluminum (26.48). Kept untouched: launcher sock,
all sails; tints preserved (no scan albedo imposed). Workspace
`master.blend` shadow REMOVED (was byte-identical copy, md5 verified
before deletion): its `//../_pbr/` paths resolved to the nonexistent
`workspace/_pbr/`, so pipeline renders missed every PBR texture; pipeline
now resolves this ArtSource master directly, as with the Laser. Do not
recreate the shadow copy. After renders (10 views + contact_sheet,
re-rendered from ArtSource master, 0 missing-texture errors) in workspace
`progress/pbr/`, visually clean. Inspect clean (pivots 0.0 m, waterline
0.0 m, 0 non-manifold/zero-area/detached). Hull-only export round-trip
PASS (23,920 tris, Draco, Tiller survives, 12 embedded images incl.
normal/ORM for all 7 applied materials). Gate 13/15: only the two
pre-existing drawing IoU waivers above fail (side 0.332, plan 0.414). No
builder rerun, no register/commit/push.
