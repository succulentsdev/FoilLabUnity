# Hobie 14 Turbo master — notes

Identity: Grant's personal Hobie 14 Turbo (photos in gitignored
`Tools/BoatPipeline/workspace/hobie-14-turbo/refs/grant-personal/`, 9 photos,
2026-12-15). No wing bench fitted. Exclude trailer/truck/neighbouring boats.

Livery: white hulls, single blue outboard stripe, solid orange vinyl
trampoline (centre + rear lacing), silver sidebars/black padding, black
mast/boom, rainbow main (blue/yellow/orange/red/blue head-to-foot, Hobie 14
insignia, sail number 39010), yellow roller-furling jib with window, white
rudder blades, black castings.

Contract: collections EXPORT_HULL / RIG_REFERENCE / PIVOTS / REFS / SCRATCH
(ArtSource/blend/README.md). Hull-only GLB bake; Unity HobieSails/HobieRig
own animated rig. Builder `build_hobie-14-turbo.py` is blockout seed only;
this master is source of truth once hand-finishing starts.

Round-2 (2026-12-15): collections renamed to contract, Mat_* material names,
stripe solidified (closed 4 mm prism), tramp lowered z 0.36 -> 0.32 vs afloat
photo 07, sail texture 2048px with seams/insignia/show-through ghost numbers
(`textures/tex_hobie-14-turbo_main_basecolor.png`).

Known defects / unverified: hull asymmetry direction (legacy flat-inboard,
builder parameter, bow photo does not settle it); hullDepth/hullBeam/draft/
waterlineOffsetY/rudder pivots are estimates; `replace` bake names
unconfirmed; Unity loader change needed before GLB can load for classId
`hobie`; sail cloth is reference-only single-surface (non-manifold by
design, excluded from export).

Fix pass (2026-12-15, reviewer FAIL follow-up):
- Trampoline orange deepened (0.88,0.30,0.03) -> (0.80,0.07,0.008) linear,
  rough 0.42, sampled from Grant photos 06/08/09 saturated vinyl
  (median sRGB ~(0.94,0.42,0.22)); old value rendered pale/yellow.
- drawing_side calibrated on hull LOA 4.27 m (transom x36 to bow x431 in
  433x774 illustration), waterline y710 estimated from keel depth/freeboard.
  Marketing illustration, IoU indicative only.
- drawing_plan WAIVED: no public dimensioned Hobie 14 plan exists (IHCA
  profile plans held by ISAF/IHCA, not public). Plan evidenced by Grant
  top photos 02/08/09 + beam 2.34 m. Waiver lifts if a real plan lands.
- Asymmetry direction UNRESOLVED: refs search found no section evidence;
  secondary sources conflict both ways. Model keeps legacy
  flat-inboard/rounded-outboard, NOT flipped on a guess. Grant risk
  acceptance in writing needed before registration, or a bow-on section
  photo / IHCA source to settle it (one-line builder flip if wrong).
- Overlay result: IoU 0.569 vs 0.70 gate min, length err -3.09%, station
  top median err 1.18 m / bottom 0.26 m. Divergence is aloft: illustration
  main is fuller/taller than the class sail (drawing top 7.67 m at mast
  station vs model 7.16 m) and hull bottoms align at the estimated
  waterline. IoU waiver requested on that evidence; do not deform a
  class-correct rig to match marketing art.

BoatPBR (2026-12-15): applied in place via
`Tools/BoatPipeline/apply_boat_pbr.py hobie-14-turbo` (dry-run + apply
reports, before/after inspection, gate, side/iso_bow/top renders in
`Tools/BoatPipeline/workspace/hobie-14-turbo/progress/pbr/`). Derived 512px
normal/ORM maps in `ArtSource/blend/_pbr/`, referenced `//../_pbr/`; base
colours preserved (orange tramp tint kept, no scan albedo imposed). Sets:
`fiberglass` hull gelcoat/deck/blue stripe/rudder blades, `mattemetal`
aluminium + black anodized frame/hardware, `steelcable` rigging wire,
`alttrampolinefabric` orange trampoline. Kept untouched: main, yellow jib,
jib window. 8 materials applied, 3 kept. Geometry unchanged: tris 21,710,
verts 11,030, bounds/measured identical before/after (LOA 4.2696 m, beam
2.358 m), dimension audit PASS. Export (hull-only, from ArtSource master,
not registered): 20,048 round-trip tris, all 7 round-trip checks PASS, GLB
3,520,628 bytes (512px PBR maps embedded; was ~71 KB). Gate
(`--require-export`, no status write): all PASS except the pre-existing
drawing_side IoU 0.569 < 0.7 (waiver requested above; plan coverage warn).
Caveat: workspace `master.blend` copy synced byte-identical, but its
`//../_pbr/` paths only resolve from `ArtSource/blend/hobie-14-turbo/`;
render/export from the ArtSource master.
