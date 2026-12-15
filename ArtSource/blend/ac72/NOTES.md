# AC72 master notes

Identity: ETNZ 2013 final (fleet decision D3 default), integrated 2026-12-15,
round-2 integrator pass same day after independent review FAIL.
Livery: red wing/flaps with Fly Emirates, dark-red jib with Fly Emirates
plaques, black hulls, large Nespresso / New Zealand hull text, Camper +
Omega bow wrap, NZ ensign + stylised fern, Skyy lower-wing panel, CAMPER
wing plaque. Oracle livery removed. Textures: `textures/tex_ac72_*_basecolor.png`.

Collections per master contract: EXPORT_HULL (hulls, frame, trampoline incl.
forward nets, wing fairing, pod, fittings, foils, rudders), RIG_REFERENCE
(Wing_Main, Wing_Flap_1..4, Jib, Rig_Wires), PIVOTS (empties incl.
Mast_Flap_1..4 and Furler_Drum at sprit tack), REFS, SCRATCH. Hull-only GLB
export; class bake owns animated rig. No `Tiller` node: AC72 steers by twin
helm wheels (modelled in Deck_Fittings), so the driven-tiller contract is
waived for this boat; `Furler_Drum` is present.

Round-2 evidence (Blender 5.0.1, ArtSource master, workspace shadow removed):
- Inspect with tracked spec loaded: dimension checks enumerated, all PASS
  (LOA 22.0, beam 14.0, depth 2.0677, draft 4.3947, mast spar basis 1.42%);
  waterline PASS (0.4199 vs 0.42); pivots diff 0.0; symmetry PASS RMS 0.0288
  vs spec tolerance 0.04 (max 0.2963 from asymmetric fittings/decals/rig
  sampling, p95 0.0); non-manifold 0; zero-area faces 1 (Hull boolean rim);
  detached warnings 0. Loose islands are intentional separate hardware/
  decal/rib/wire parts merged per object, listed in inspection.json.
- Hull-only export round-trip PASS: 42,773 tris vs 50k budget, bounds delta
  0.0004 m, pivots delta 0.0, Draco used, zero rig meshes, Furler_Drum
  survives. Candidate GLB in workspace exports/, not registered.
- Appendix C overlay calibrated on stern/bow ticks (22.0 m) + MWP line;
  silhouette is the minimum-height envelope only. Appendix C has profile +
  body plan, NO plan view: drawing_plan waived, not fabricated. Appendix D
  wing girth has no dimensions: wing chord remains photo-inferred.
- Mast datum: 37.75 m wing span + 0.10 foot, pivot z 2.16, rake 2 deg,
  tip/air draft 40.0 m. Inspect mast_length_z 38.29 includes boom underside.

Round-3 topology fix (2026-12-15, after re-review narrow FAIL): the
round-2 "non-manifold 0" claim above was false against that master —
fresh inspect found Hull 93 boundary edges + 1 zero-area face, all on
the starboard cockpit-tub rims. Root cause: EXACT boolean left raised
cutter-rim walls on that hull and the builder then deleted verts above
z=1.80, cutting the rim open. Fixes in builder: MANIFOLD boolean
solver (EXACT fallback), rim-vert delete removed, hull weld 3e-4 to
collapse the degenerate bow-tip cap triangle. Fresh inspect on the
rebuilt master: non-manifold 0, zero-area 0, detached 0, dims PASS,
waterline delta -0.0001, pivots diff 0.0004. Symmetry RMS 0.0288 vs
0.04 tolerance and geometry hash identical across two consecutive
builds (EXACT boolean nondeterminism was the 0.0288-0.0399 spread);
max deviation 0.2963 m is the pedestal crank handles, rotationally
asymmetric by design (opposite crank phase per side), not hull error.
Hull-only export round-trip PASS: 42,964 tris vs 50k, Draco, zero rig
meshes, Furler_Drum survives. Jib Fly Emirates plaques UV-flipped both
axes: text now reads correctly top-to-bottom on both faces, matching
ETNZ refs (wing text reads bottom-to-top). Gate passes everything
except the two waived drawing items (no Appendix C plan view; IoU
0.181 hull-minima envelope vs full side render) and reviewer sign-off.
Screenshots: workspace/ac72/progress/03-topology/.

Known limits: hull sections/foil shapes photo-inferred (no public lines
plan); deck above Appendix C minima (+28% stern, +41% at 13 m station) per
ETNZ refs, minima are a floor not a target; cockpit pod kept at proven
boolean-safe dimensions; shipped GLB/Unity unverified here (LFS pointer).
No register/commit/push without Grant.

## BoatPBR (2026-12-15)

Applied in place via `Tools/BoatPipeline/apply_boat_pbr.py ac72` (dry-run
first; packing per `workspace/boatpbr/PACKING.md`, derived 512px maps in
`ArtSource/blend/_pbr/`, referenced `//../_pbr/...`). Builder not re-run;
pre-PBR master preserved as `AC72_master.blend1` (sha256 `69e8dc7f...`).
12 materials wired: fiberglass gelcoat on bow red (scale 39.6) and flap
red, weave carbon on hull/cockpit/foil/hardware/wing-lower/rib/tip,
diamond nonskid (scale 48), steelcable PBO rigging,
alttrampolinefabric trampoline net (scale 48). Kept untouched: jib,
livery decals, screen, wing red. Decal/carbon/trampoline basecolor
images preserved. Master sha256 `129da136...`.

Evidence in `Tools/BoatPipeline/workspace/ac72/progress/pbr/`: dry-run +
apply reports, 10 after renders (fast/transparent, visually checked:
ETNZ livery/decals intact, no missing-texture magenta), inspection,
gate, hull-only candidate GLB. Inspect: dims 0 fails, symmetry RMS
0.0288 vs 0.04 tol, pivots max diff 0.0004, waterline delta -0.0001,
non-manifold 0, zero-area 0, detached 0. Export round-trip PASS:
42,964 tris (unchanged from round 3), Draco, zero rig meshes,
Furler_Drum survives; candidate GLB 3,715,660 bytes (14 embedded
images; 512px PBR maps embedded). Gate (`--require-drawings both
--require-export --no-write-status`): every check passes except the two
pre-existing waived drawing items (no Appendix C plan view; IoU 0.181
hull-minima envelope). Not registered/committed/pushed.
