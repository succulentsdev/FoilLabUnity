# J-Class master notes

Identity: **Rainbow JKZ1 (2012, Dykstra)** — D9 default, Grant may override.
Seeded 2026-12-15 by `Tools/BoatPipeline/builders/build_j-class.py` (blockout
generator only; this master is source of truth once hand-finishing starts).

## Dimensions adopted

- LOA 39.89 m, LWL 26.87 m, beam 6.42 m (JCA Rainbow page)
- Draft 4.90 m (Dykstra/Holland Jachtbouw); keel bottom z = -4.90,
  `waterlineOffsetY = 4.90`
- Air draft 53.64 m (176 ft reported); mast spar 51.7 m derived from air
  draft minus step height — **unverified**, published "mast 55.5 m"
  conflicts and was not adopted
- Origin X keeps legacy catalog mast datum (`Pivot_Mast` x = +2.4); hull
  spans x -21.59 (counter tip) to +18.30 (stem). Bake alignment in Unity
  unverified.

## Form sources

- Sheer/counter/spoon bow/plan: Dykstra GA side + deck plan
  (`workspace/j-class/refs/drawing_ga_side_plan.jpg`), station table in builder
- Section fullness: 1934 lines body plan, form only, scaled to 2012 dims
- Keel/rudder: classmate Js (Velsheda/Endeavour haul-outs), labeled
  substitution; no Rainbow underwater reference exists
- Livery: near-black navy topsides, gold cove stripe, teak deck, mahogany
  deckhouse (refs `side.jpg`, `top_aerial.jpg`)

## Known defects / open items

- Catalog `waterlineY` 1.30 vs spec 4.90 (3.60 m): catalog stale;
  registration must accept drift deliberately. Not registered.
- Spec `replace: []` — class-bake hide list undecided; double-geometry
  risk until set with Unity contract.
- Winch/track layout representative only (refs thin).
- Deck is material-only teak (no plank geometry/texture yet); no sail
  numbers/insignia on reference rig.
- Tri budget: blockout is light; deck detail at hero quality may exceed
  50k — flag before decimation, do not silently collapse hardware.
- No dead-on bow/stern reference; sections photo/drawing-inferred.
- Blockout verification (2026-12-15): EXPORT_HULL measures
  39.89 x 6.422 m, keel z=-4.90, 26,520 tris; Hull object alone is
  7.292 m sheer-to-keel. Inspector reports hullDepth 8.675 m because its
  hull/deck bound includes the helm wheel top, so that one dimension check
  fails on measurement basis, not hull geometry. LOA, beam, draft, mast
  spar, waterline, pivots, symmetry, orientation, normals, and UV presence
  pass. Its 13 detached warnings are clearance-to-Hull checks for parts
  mounted on the deckhouse/deck or through the rudder stock; review them
  visually before export. The 88 non-manifold edges are the two open
  RIG_REFERENCE sails, which do not ship in hull-only export.
- Gate is not passed: calibrated drawing comparison, export round-trip,
  and independent reviewer sign-off remain. Screenshots and inspection are
  in `Tools/BoatPipeline/workspace/j-class/progress/01-blockout/`.

## Round-2 integrator (2026-12-15, review response)

- Re-lofted immersed body: piecewise-linear centreline profile, waterline
  crossings x -15.38..+11.53 = **LWL 26.92 m** (spec 26.87; round-1 was
  31.80). Wineglass sections: half-breadth at x=-5 is 0.33 m at z=-4.0,
  0.75 at -3.0, 1.20 at -2.0, 1.89 at -1.0, 3.00 at waterline.
- Rudder forms the keel trailing edge aft of the hinge face (x ~-11.1),
  pintle straps fitted; 55% of rudder verts outside hull volume (rest is
  stock/straps/blade top inside counter). Hinge line visible in side render.
- SheetTrack_Port/Stbd renamed out of rig classifier; Helm wheel transform
  applied and joined into Deck_Cockpit_Helm; root empty in SCRATCH; sails
  parented; deckhouse/cockpit moved to GA stations (deckhouse x -10.3..-5.7,
  cockpit aft). Furler_Drum driven empty + mesh at forestay tack (decision:
  present; no Tiller, wheel steering). Spec `hullDepthBasis` declared,
  `replace: [hull_jclass]` (bake name unverified, LFS).
- Inspect: LOA 39.89, beam 6.4228 (hull, not stripe), hullDepth 7.2916,
  draft 4.90, dim_fails 0, symmetry RMS 0, pivots diff 0, waterline exact,
  detached 0, total 42,704 tris. Hull-only candidate GLB round-trip PASS:
  41,228 tris, Draco, zero rig meshes, Furler_Drum survives
  (`workspace/j-class/progress/02-round2/`).
- Calibrated GA drawing overlays: side IoU 0.688, plan IoU 0.690, length
  errors -1.31% / -0.18%. **IoU waiver requested**: GA is a cutaway
  arrangement drawing (interior furniture inside silhouette, plan beam
  reads 6.78 m at LOA scale vs spec 6.42, side silhouette top capped by
  boom/crop), not a lines plan; no public dimensioned lines exist.
  Provisional gate passes every check except the two IoU thresholds and
  the stale round-1 reviewer FAIL.
- Still blocked for registration: catalog waterlineY/pivot drift acceptance,
  replace bake-name confirmation, Unity orientation/waterline screenshot.
  Not registered/committed/pushed.

## BoatPBR pass 2026-12-15

Applied in place via `Tools/BoatPipeline/apply_boat_pbr.py j-class`
(dry-run first; packing per `workspace/boatpbr/PACKING.md`, derived 512px
maps in `ArtSource/blend/_pbr/`, referenced `//../_pbr/...`). 5 materials
wired: fiberglass gelcoat on hull navy (scale 40) and deck light;
mattemetal black hardware + spar; polished-aluminum stainless. **Kept
untouched (no BoatPBR set for wood): teak deck and mahogany**, plus cove
gold, glass, cream sails — verified in master (no `boatpbr_*` tags/nodes)
and in the exported GLB (teak/mahogany carry no normal/ORM/occlusion
textures). Master sha256 `5c0d4397…` (was `95c7c2ad…`).

Evidence in `Tools/BoatPipeline/workspace/j-class/progress/pbr/`: dry-run +
apply reports, 10 after renders (fast/transparent, visually checked: teak
deck and mahogany deckhouse unchanged, navy hull smooth, no
missing-texture magenta), inspection-after, gate-after, hull-only
candidate GLB. Inspect (explicit tracked-master path): LOA 39.89, beam
6.4228, hullDepth 7.2916, draft 4.90, dims 0 fails/0 warns, symmetry RMS 0,
pivots/waterline exact, detached 0, 42,704 tris. Export round-trip PASS:
41,228 tris, Draco, zero rig meshes, `Furler_Drum` survives, bounds delta
0.0002 m; candidate GLB 1.96 MB (7 embedded 512px PBR images;
texture-size decision owed before registration). Gate
(`--require-drawings both --require-export --no-write-status`): every
check passes except the two pre-existing waived GA IoU items
(0.688 side / 0.690 plan vs 0.70).

**Stale shadow warning:** `workspace/j-class/master.blend` still holds the
pre-PBR master (`95c7c2ad…`) and slug-based render/inspect/export/gate
resolve it before the tracked master, so this pass rendered/inspected/
exported via the explicit `ArtSource/blend/j-class/JClass_master.blend`
path; `gate.json`'s `master_blend` field still names the shadow. Remove
or refresh the shadow before any slug-based run. Not
registered/committed/pushed; builder not re-run.
