# AC50 master notes

Identity: Emirates Team New Zealand AC50, fleet decision D2 (polyhedral
daggerboards, cyclor trenches, red/black livery). Oracle 17 builder identity
retired 2026-12-15 integrator pass; audit:
`Tools/BoatPipeline/workspace/ac50/audit-notes/02-model-audit.md`.

Master: `AC50_master.blend`, seeded by `builders/build_ac50.py` (blockout
generator; hand-finish here, do not regenerate over hand work).
Collections per `ArtSource/blend/README.md`: EXPORT_HULL ships hull-only,
wing/jib/wires in RIG_REFERENCE, pivot empties in PIVOTS (incl. true
Mast_Flap_1..3 hinge pivots and driven Tiller on port rudder stock).

Key numbers: LOA 15.00, beam 8.47 (hull_deck), hullBeam 0.864,
draft 2.40 (polyhedral board tip), wing span 23.6 spar / air draft 24.9,
wing planform ~104 m2, slot 50 mm, rudder elevators flush with hull beam
at -1.95 m.

Round-2 fixes (2026-12-15, reviewer FAIL response):
- Daggerboard meshes renamed Board_* -> DaggerboardBlade_*: pipeline
  classifier keys appendages on "dagger", so boards no longer poison
  hull_depth (3.74 -> 1.363 measured) or waterline_offset_est.
  Waterline gate now actually checks: target 0.35, actual 0.35, delta 0.0.
- Detached Spine_Pod identified: centreline pod vs hull-only clearance
  metric (gap 3.06 m to hulls) plus a real spine-tube shortfall. Spine
  tube extended into pod tail; beam object renamed Platform_Beams -> Beams
  so clearance anchors on it. Detached warnings now 0.
- Board slot (x 0.795, y +/-3.5489) verified photo-consistent vs
  cockpit_trampoline_foilcase.jpg + top_stern_quarter_oracle.jpg; see spec
  designNotes.boardSlot. Photo-consistent, not measured.
- Drawing evidence: Groupama profile illustration calibrated as
  drawing_side (LOA 15.0 m, waterline from air draft) in refs manifest;
  drawing_plan WAIVED by name in spec designNotes.drawingWaiver (no
  official AC50 plan exists); plan evidence is photo overlay.
- AC50_master.blend1 removed; do not commit .blend1 backups.

Known defects / unverified:
- No official side+plan drawing; illustration overlay is indicative
  (hull drawn ~1.56 m deep vs model 1.38 spec / 1.363 measured).
- Hull depth 1.38 spec = crown +1.03 minus keel -0.35; published value
  unverified. See spec designNotes.hullDepthBasis.
- Jib area/shape approximate (~36 m2 target, not gated).
- Catalog Mast_Flap pivots still at mast point; spec/master hinge pivots
  will drift on register (deliberate, needs --accept-drift + Grant approval).
- Sponsor text trademark caution for shipped livery.
- No export/register/push without Grant approval.

## BoatPBR (2026-12-15)

Applied in place via `Tools/BoatPipeline/apply_boat_pbr.py ac50` (dry-run
first; packing per `workspace/boatpbr/PACKING.md`, derived 512px maps in
`ArtSource/blend/_pbr/`, referenced `//../_pbr/...`). Builder not re-run;
pre-PBR master preserved as `AC50_master.blend1` (sha256 `9eca13e7...`).
8 materials wired: fiberglass gelcoat on hull (scale 27) and wing flap,
weave carbon on carbon/foil carbon, foam nonskid EVA deck (scale 48),
mattemetal hardware, steelcable rig wire, alttrampolinefabric
trampoline (scale 48). Kept untouched: jib, screen, wing. Livery/carbon
basecolor images preserved. Master sha256 `af08865b...`.

Evidence in `Tools/BoatPipeline/workspace/ac50/progress/pbr/`: dry-run +
apply reports, 10 after renders (fast/transparent, visually checked:
ETNZ livery intact, trampoline weave visible, no missing-texture
magenta), inspection, gate, hull-only candidate GLB. Inspect: dims
0 fails, symmetry RMS 0.0103, pivots max diff 0.0, waterline delta 0.0,
non-manifold 0, zero-area 0, detached 0. Export round-trip PASS:
29,488 tris, Draco, zero rig meshes; candidate GLB 3,860,548 bytes
(14 embedded images; 512px PBR maps embedded). Gate
(`--require-drawings both --require-export --no-write-status`): every
check passes except the two pre-existing waived drawing items
(drawing_plan waived; Groupama illustration IoU 0.488 indicative).
Not registered/committed/pushed.
