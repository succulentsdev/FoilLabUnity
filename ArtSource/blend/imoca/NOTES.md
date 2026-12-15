# IMOCA 60 master notes

Identity: Charal 2 (2022 Manuard/CDK hull) geometry per D7 default; fictional
black/red livery, **no sponsor text/branding**. 2026 replacement hull excluded.
Master: `IMOCA_master.blend`, seeded by `builders/build_imoca.py` (blockout
generator; hand-finish in master, never regenerate over hand work).
Collections: EXPORT_HULL / RIG_REFERENCE / PIVOTS / REFS / SCRATCH.
Hull-only export default; rig is reference (Unity bake owns animated spars/sails).

Integrator pass 2026-12-15: stations re-authored to 5.0 m beam, flat deck +
redan step, scow bow, low flat-roof doghouse, cockpit hero detail, V-tail
rudders (stocks y ±0.80, 30° cant, tip z −2.10), foils in named deployed
state (exit y ±2.436, tip y ±6.22/z +1.14, lowest z −0.98), keel cant pivot
(local X, upright shipped, draft 4.50), pivot empties, black/red livery.
Export set 34,914 tris.

Known defects / unverified: hull depth unpublished; foil deployed span
unverified; rudder stock position photo-inferred; `replace: []` unresolved
(Unity hide list) — do not register until defined; no calibrated Charal 2
drawing (L'Occitane lines supplementary only); Unity orientation/waterline
screenshot still owed at registration. No register/commit/push without Grant.

Round-2 2026-12-15 (reviewer FAIL response): stale workspace/master.blend shadow
removed and builder default output now writes this tracked master directly;
`.blend1` removed. Detached warning identified as Foil_Slots (82 mm gap) and
fixed by embedding bezel backs 100 mm into hull: detached=0. Cambered
square-top main + jib added to RIG_REFERENCE (Sails_Reference). Bow/plan form:
stations narrowed amidships/forward (less parallel, finer bow plan vs
top_launch_aerial), bow bottom exponent lowered (more V, less flat/full);
foil pivots moved inboard to y ±2.376 with the hull, spec synced. Hull-only
export round-trip on record (34,914 tris, zero rig meshes). Replace proposed
[hull_imoca] from hull_<classId> bake-name convention (empty list already
defaults to hull* hide; verify exact name at first Unity load, revert to []
if different). Drawing: no public Charal 2 plan (drawing_plan WAIVED);
L'Occitane side profile calibrated as supplementary drawing_side (different
hull, same Manuard office, IoU indicative only). Tiller N/A: wheel-steered.
Catalog pivot drift (rudders/foils/mast/boom) still needs Grant-approved
--accept-drift at registration; Unity orientation screenshot still owed.

## BoatPBR pass 2026-12-15

Applied in place via `Tools/BoatPipeline/apply_boat_pbr.py imoca`
(dry-run first; packing per `workspace/boatpbr/PACKING.md`, derived 512px
maps in `ArtSource/blend/_pbr/`, referenced `//../_pbr/...`). 9 materials
wired: fiberglass gelcoat on hull black/livery/red, deck black, appendages;
weave carbon; diamond nonskid (scale 48); polished-aluminum steel;
mattemetal winch. Kept untouched: antifouling, doghouse interior, sails,
window tint. Livery basecolor image preserved. Master sha256
`3c779e0d…` (was `2d12b83f…`).

Evidence in `Tools/BoatPipeline/workspace/imoca/progress/pbr/`: dry-run +
apply reports, 10 after renders (fast/transparent, visually checked:
livery intact, no missing-texture magenta, subtle deck grain),
inspection-after, gate-after, hull-only candidate GLB. Inspect: dims
0 fails/0 warns, symmetry RMS 0.0009 m, pivots/waterline exact, detached 0,
37,858 tris full master. Export round-trip PASS: 34,914 tris, Draco, zero
rig meshes, bounds delta 0.0004 m; candidate GLB 3.59 MB (15 embedded
512px PBR images, up from ~129 KB pre-PBR export; texture-size decision
owed before registration). Gate (`--require-drawings both
--require-export --no-write-status`): every check passes except the two
pre-existing waived drawing items (plan waived; L'Occitane side IoU 0.491
indicative). Not registered/committed/pushed; builder not re-run.
