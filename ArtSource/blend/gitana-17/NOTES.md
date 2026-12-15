# Gitana 17 master notes

Identity: Gitana 17 / Maxi Edmond de Rothschild only. Gitana 18 (2026,
Y-foils) excluded. Livery: navy topsides, white Cleon Peterson-style line
art, white decks/beams, small yellow accents, GITANA 17 on beam tops and
hull sides, 17 + Edmond de Rothschild on topsides.

Master: `Gitana17_master.blend`, seeded by
`Tools/BoatPipeline/builders/build_gitana-17.py` (blockout generator;
hand-finish here, do not regenerate over hand work).
Collections: EXPORT_HULL / RIG_REFERENCE / PIVOTS / REFS / SCRATCH.
Hull-only bake default; mast/boom/sails/bowsprit/rigging are
RIG_REFERENCE (Unity class bake owns animated rig).

Integrator pass 2026-12-15: beam 23.0 m (ama centres ±10.40, half-width
1.10), flat-bottom hard-chine inverted-bow hulls, straight rectangular
beams, open lattice nets, low angular white cuddy, low ama rudder
housings, L-foil legs through ama cases at ±10.40, plain central board
(invented skate wing removed), bowsprit + main/jib reference sails,
UV0 on all meshes, pivot empties synced to spec.

Round-2 2026-12-15 (review.md): stale workspace master.blend removed so
gate resolves this tracked master; stray `Pivots` collection deleted
(exact five collections); beam-top GITANA 17 is now single-sided decal
ribbons on each beam half, rotated per side so text reads correctly
from both sides and never mirrored (sail text still single-texture,
reference-only); spec gained masterBlend/exportCollections/tolerances.

Detached warnings explained (metric is clearance to the central Hull
object only): Foil/FoilCase/RudderHousing attach to the amas, decals sit
12 mm above their beams, Cuddy is embedded in the deck. BVH overlap
proof on the tracked master: FrontBeam-Ama 40, FrontBeam-Hull 60,
AftBeam-Ama 70, Foil-FoilCase 117, FoilCase-Ama 67, RudderHousing-Ama
31 intersecting face pairs. No part floats.

Drawing waiver: no public Gitana 17 lines plan/GA exists in the ref
library, so calibrated drawing_side/drawing_plan overlay is waived
until a real drawing lands; photo comparison board is the evidence.
Do not fabricate calibration from perspective photos.

No `Tiller` node: wheel steering, named N/A.

Known defects / unverified: stations photo-inferred;
hullDepth 3.2 / draft 4.65 / waterlineOffsetY 0.78 builder-derived;
foil elbow/dihedral, rudder elevator sizes, board tip unverified;
replace list adds pattern-inferred beam_/net_/pod_gitana17 candidates
(bake bytes are an LFS pointer in the VM; verify node names on Grant's
machine before registration); catalog pivots stale vs master/spec
(boom, foils, ama rudders) and need deliberate drift acceptance;
Unity 180-degree orientation screenshot owed at registration.
No register/commit/push without Grant approval.

## BoatPBR (2026-12-15)

- Applied in place via `Tools/BoatPipeline/apply_boat_pbr.py gitana-17`
  (dry-run first; reports + 10 after renders + contact sheet in
  `Tools/BoatPipeline/workspace/gitana-17/progress/pbr/`). 7 materials
  wired, 4 kept (Mat_Accent_Yellow, Mat_Beam_Decal, Mat_Cuddy_Glass,
  Mat_Sail_Main). Derived 512px maps in `ArtSource/blend/_pbr/`,
  referenced `//../_pbr/...`; navy livery/beam decal images and tints
  preserved, no albedo replacement.
- Sets: hull livery + beam white = fiberglass gelcoat (scale 40 cap,
  bump 0.25), deck white fiberglass (11.33); foil + hardware carbon =
  weave fabric (32 cap, 0.35; hardware classified carbon by name, not
  metal); net charcoal = alttrampolinefabric (48, 0.9); rig wire =
  steelcable (48, 0.9, metal 0.35 kept). Existing roughness/metallic
  baked into ORM G/B.
- After renders (fast, all views): navy/white livery, beam GITANA 17
  decals and yellow accents intact, net texture reads, no magenta.
  Inspect: dims PASS, symmetry RMS 0.0003, pivots/waterline/orientation
  PASS, missing UV none, 29,862 tris, zero-area 22 (pre-existing).
- Export (no register): hull-only GLB 2,790,088 B, 23,718 tris,
  round-trip all 6 checks PASS; 5/8 GLB materials carry
  normal+metallicRoughness+occlusion with KHR_texture_transform
  (hardware-carbon/rig-wire materials are on stripped rig objects).
  Gate (--require-export --no-write-status): FAIL only on the known
  detached-metric list (decals/cuddy/foils/housings, BVH-attached per
  round-2 note) and drawing overlay (waived, no public lines plan);
  export_roundtrip + reviewer_signoff PASS. No builder rerun, no
  commit/push/register. Pre-PBR master is Gitana17_master.blend1.
