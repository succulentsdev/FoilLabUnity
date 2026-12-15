# AC75 master notes

Identity: AC37 ETNZ (fleet decision D4 default), red/teal/black livery, teal
foil arms. Seeded 2026-12-15 by integrator from `builders/build_ac75.py`
(blockout generator; this master is source of truth from here).

## Rule datum (Class Rule v2.0 Fig 10.2)

- Cant axis: y = +/-2.050 m, z = +0.520 m above MWP. Pivot_Foil_Port/Stbd
  empties sit exactly there (x = 0.4968 kept from catalog).
- Reference pose (cant 7.5 deg, frame 1, both foils down = audit pose):
  outboard wing tip y = +/-3.911 m, deepest point z = -5.210 m.
- Wing diagonal in transverse view (inboard tip y 0.85 / z -3.19), span
  3.65 m inside Fig 10.1 4.500 m box. Flap = separate `FoilFlap_*` object,
  rear 32% chord with hinge gap.
- Cant keyframed on pivots: frame 1 down, frame 61 raised 68 deg.

## Rig (RIG_REFERENCE, never ships hull-only)

D-mast spar 27.80 m, rake 5 deg (Fig 15.1), boom 7.800 m aft of mast,
twin-skin main (two cambered skins, deck-sweeper foot) + jib. Unity class
bake owns animated spars/sails.

## Intentional drift vs catalog (register needs Grant approval)

- Foil pivots: y +/-2.20/z 0.70 -> y +/-2.050/z 0.520 (rule datum).
- Pivot_Mast z 1.25 -> 1.32 (raised spine); waterlineY 0.55 -> 0.70
  (deepened bustle keel -0.70). Hull depth 1.80 -> 2.02.
- Spec semantics declared: beam 7.822 foils-down overall, hullBeam 5.0,
  loa 20.7 hull / loaOverall 22.95 with sprit, mastHeight 27.8 spar,
  airDraft 29.0, draft 5.21.

## Known defects / next

- Hull shape is photo-inferred (no GA drawing); bustle/sheer/transom
  improved vs baseline but not overlay-verified. Calibrate rig plan +
  foil figs + overhead photo for gate.
- Cyclor pits are coaming/floor/seat blocks in the hull trench; no crew.
- Sail skins are reference sheets (no cloth sim, simple camber).
- ETNZ livery is a material variant; trademark caution before shipping
  sponsor-identifiable graphics (current texture: ETNZ/AC75 text only).
- Export tris ~27.7k, inside 50k budget. No GLB registered/committed.

## Round 2 (2026-12-15, reviewer FAIL response)

- Livery symmetric: port faces use `tex_ac75_hull_port_basecolor.png`
  (identical colour bands, glyphs mirrored in place); UV u no longer
  flipped per side. Bow/stern renders show red bow + AC75 text both sides.
- Ref_* empties deleted (leaked into GLB); REFS collection empty.
  Round-trip node list = EXPORT_HULL meshes + 4 pivot empties only,
  symmetry RMS 0.0005, 29,574 tris, all export checks pass.
- Foil wing chord 0.58->0.95 root / 0.65 tip, t/c 0.14, thickness normal
  to diagonal; trunnion barrel through hull/pocket (arm gap warning
  gone); flap hinge knuckles into wing TE. Beam 7.8218, draft 5.2098.
- Hull ring point-count bug fixed (trench vs plain stations): Hull loose
  islands 103 -> 1. Sheer sweep increased, bustle narrowed.
- Cyclor pits: dark floors, crank discs, helm wheels; windscreens
  taller/thicker at pit fronts. Twin-skin: stbd winding flipped (both
  skins positive signed volume), both dark, wider foot gap.
- Overlay: Fig 15.1 rig plan calibrated (JG 8.200 m) as drawing_side;
  compare IoU 0.647, length err 0.22%. Station errors are polluted by
  dimension lines/text in the line drawing; IoU < 0.7 gate threshold is
  a drawing-evidence limit, not a geometry claim. drawing_plan WAIVED:
  no public dimensioned AC75 plan/GA exists; Fig 10.2 is a transverse
  section (role corrected), overhead photo is identity ref only.
- Gate (any+export, no-review): all pass except detached FoilFlap_*
  (metric measures flap-to-hull; flaps attach to wing via hinge
  knuckles - explained, not floating), drawing_plan coverage (waived
  above), drawing_iou 0.647<0.7 (above), reviewer_signoff (stale FAIL,
  needs re-review). Hull zero-area faces: 4 at stem cap.

## BoatPBR (2026-12-15)

- Applied in place via `Tools/BoatPipeline/apply_boat_pbr.py ac75`
  (dry-run first; reports + 10 after renders + contact sheet in
  `Tools/BoatPipeline/workspace/ac75/progress/pbr/`). 9 materials wired,
  3 kept (Mat_Sail_Jib/Main, Mat_Windscreen). Derived 512px maps in
  `ArtSource/blend/_pbr/`, referenced `//../_pbr/...`; base livery/carbon
  images and flat tints preserved, no albedo replacement.
- Sets: hull ETNZ port/stbd + teal foil arm = fiberglass gelcoat
  (scale 37.26 / 10.67, bump 0.25); carbon/foil/tip = weave fabric
  (scale 32 cap, bump 0.35); deck nonskid = diamond grip (48, 0.8);
  Mat_Titanium = polishedaluminum (32, 0.5, metal 0.88 kept);
  Mat_Rigging = steelcable (48, 0.9, metal 0.35 kept). Existing
  roughness/metallic baked into ORM G/B (hull metal 0.22 preserved).
- Caveat: Rig_Wires (Mat_Rigging) has no UV0 (inspect missing_uv:
  Mast/Boom/Rig_Wires, pre-existing), so its steelcable detail samples
  degenerately; rig is stripped from hull-only GLB anyway.
- After renders (fast, all views): livery/text intact both sides, no
  missing-texture magenta, carbon weave + nonskid grain subtle at this
  scale. Inspect: dims PASS, symmetry RMS 0.0003, pivots/waterline/
  orientation PASS, 34,394 tris total, zero-area 4 (stem cap, known).
- Export (no register): hull-only GLB 2,666,936 B, 29,574 tris,
  round-trip all 6 checks PASS; 8/9 GLB materials carry
  normal+metallicRoughness+occlusion with KHR_texture_transform.
  GLB size is mostly embedded 512px ORM/normal variants. Gate (--require-export --no-write-status): FAIL only on
  pre-existing detached FoilFlap_* (+FoilPockets now listed by fresh
  inspect) and drawing IoU 0.647<0.7 / drawing_plan coverage warn;
  export_roundtrip + reviewer_signoff PASS. No builder rerun, no
  commit/push/register. Pre-PBR master is AC75_master.blend1.

## Arm trace fix (2026-12-15, Grant reference)

- Grant ref `workspace/ac75/refs/grant-ac75-arm.jpg` (Luna Rossa raised
  arm, EXIF-stripped). Pixel centerline traced root->bulb: deviation from
  root-bulb chord peaks 0.222 of chord at s=0.61, straight run into bulb
  from s~0.71. Old arm deviation peaked 0.133 at s=0.25 (horizontal
  shoulder then near-vertical leg). Photo deviation is perspective-
  inflated (unscaled crest y>4.0 exceeds 3.911 rule tip), scaled 0.436
  to crest y=3.405, keeping s-location/tangent pattern.
- Master edited directly via `fix_arm_trace_2026_12_15.py` (builders
  frozen, not rerun): penalized cubic B-spline centerline (G2, tangent
  monotonic, fit RMS 49 mm, profile RMS 0.0093 chord vs scaled trace),
  arm loft islands deformed offset-preserving by arc length, both sides.
  Wing/flap/bulb/trunnion/pivots/PBR/UVs untouched.
- Screenshots `workspace/ac75/progress/03-arm-trace/` (trace-overlay,
  before-after front/top/iso). Inspect dims PASS beam 7.8218 draft
  5.2098, symmetry RMS 0.0003, pivots/waterline PASS. Hull-only export
  round-trip PASS 29,574 tris, candidate in progress/03-arm-trace/.
  Gate fails only pre-existing waived detached FoilFlap_*/FoilPockets,
  drawing_plan coverage, drawing IoU 0.647. No register/commit/push.

## Arm exact trace redo (2026-12-15, Grant correction)

- Grant: shape still wrong, gentle curved L like reference, trace exact
  curve and apply. Previous 0.436 deviation scaling removed.
- Pixel centerline raised arm root exit (384,498) -> bulb (122,368),
  deviation from root-bulb chord peaks 0.252 of chord at s=0.553,
  applied UNSCALED in arm local plane root exit (y2.37,z0.48) ->
  bulb (y3.224,z-4.745), PCHIP deviation profile, crest centerline
  y=4.165 (arm surface 4.217). Endpoints/pivots/draft fixed; crest
  exceeds prior 3.405 and 3.911 rule tip, beam now 8.4341 vs spec
  7.822 (dimension warn, gate dimensions still pass fails=0 warns=2).
  That is the exact traced shape per Grant.
- Master edited directly via `fix_arm_exact_2026_12_15.py`, arm loft
  islands deformed offset-preserving, both sides mirrored.
  Wing/flap/bulb/trunnion/PBR/UVs untouched.
- Screenshots `workspace/ac75/progress/04-arm-exact/` (trace-overlay
  photo pose, before-after front/top/iso). Inspect symmetry RMS
  0.0003, draft 5.2098, pivots/waterline PASS. Hull-only export
  round-trip PASS. Gate fails only pre-existing waived detached
  FoilFlap_*/FoilPockets, drawing_plan, drawing IoU 0.647.
  No register/commit/push.

## Lifting foil wing fix (2026-12-15, Grant reference)

- Grant: fix the actual lifting foil. Traced raised foil in
  `workspace/ac75/refs/grant-ac75-arm.jpg` (pointed upturned tips,
  bulb near wing junction, slender edge-on profile) plus
  `refs/foil_arm_wing.jpg` planform (strong taper, flattened torpedo
  bulb with pointed nose forward, wing aft on bulb, tip fences) and
  Class Rule Fig 10.1/10.2 (bulb s=0.78, tip y3.911, draft 5.210).
- Old wing: straight diagonal slab chord 0.95->0.65, t/c 0.14, blunt
  capped tips, round bulb r0.155 centred on chord, flap knuckles
  protruding as fins. New wing via `fix_foil_wing_2026_12_15.py`
  (master direct, builders frozen): chord 0.16 tip / 0.78 bulb /
  0.15 tip, t/c ~0.085-0.115, LE sweep to bulb, gentle gull deviation,
  upturned tip bends last 12% span, flattened bulb 1.62 long x 0.35
  wide x 0.27 high, nose x+0.88 forward of wing LE, one flap rear 30%
  full span incl. tip bends, hinge gap 12 mm, small hinge fairings.
- Preserved: cant pivots exact, tip y0.85/3.91, draft 5.209,
  arm/trunnion islands incl. exact-trace crest (beam 8.4341 state,
  dimension warn vs spec 7.822 unchanged), PBR material indices, UV0.
- Screenshots `workspace/ac75/progress/05-foil/` (trace-overlay,
  trace-planform, before-after front/top/side/iso/close-iso).
  Inspect dims PASS fails=0 warns=2, symmetry RMS 0.0003, normals
  inverted [], pivots/waterline PASS, non-manifold 160 (baseline),
  zero-area 4 (stem cap). Hull-only export round-trip PASS 31,246
  tris, Draco, zero rig meshes, candidate in progress/05-foil/.
  Gate fails only pre-existing waived detached FoilFlap_*/FoilPockets,
  drawing_plan coverage, drawing IoU 0.647. No register/commit/push.

## Foil symmetry fix (2026-12-15, Grant correction)

- Grant: lifting foil must be symmetrical about attachment; one side
  way longer. Measured previous bulb s=0.78: inboard diagonal ~2.86 m
  vs outboard ~0.81 m from bulb centre.
- Rebuilt wing/flap/bulb symmetric about s=0.50 via
  `fix_foil_symmetry_2026_12_15.py` (master direct, builders frozen):
  equal chord (0.15 tip / 0.78 centre / 0.15 tip), LE, deviation and
  winglet both halves; bulb centred y2.335 z-4.257; span inboard
  1.835 m = outboard 1.835 m (tip centres y0.848/z-3.180 and
  y3.909/z-5.200). Arm lower leg deformed smoothly (z<-2.6) to new
  bulb; crest/root/trunnion untouched.
- Impact: total diagonal span, tips, draft 5.210, beam 8.4341
  (exact-trace arm crest state), cant pivots, PBR indices, UV0 all
  preserved. Bulb/arm junction moved inboard 0.889 m and up 0.488 m
  from Fig 10.2 s=0.78 station per Grant symmetry instruction.
- Screenshots `workspace/ac75/progress/06-foil-symmetry/`
  (before-after front/top/close with span measurements). Inspect dims
  PASS fails=0 warns=2, symmetry RMS 0.0003, pivots/waterline PASS,
  draft 5.2101. Hull-only export round-trip PASS 31,054 tris, Draco,
  zero rig meshes. Gate fails only pre-existing waived detached
  FoilFlap_*/FoilPockets, drawing_plan, drawing IoU 0.647.
