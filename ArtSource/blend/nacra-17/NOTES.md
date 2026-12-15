# Nacra 17 master notes

Identity: post-2017 fully foiling boat, Z-foil daggerboards + T-rudders.
No team livery picked; white/grey gelcoat, black carbon foils, black tramp.

Seeded 2026-12-15 by `Tools/BoatPipeline/builders/build_nacra-17.py`
(blockout generator only; hand-finish here, never regenerate over hand work).
Shipped GLB salvage test still owed (LFS pointer in VM); if the GLB proves
better than the blockout, import it to SCRATCH and compare before adopting.

Hull centres resolved: hullBeam 0.40 m, centres +/-1.095 m (spacing 2.19 m)
from 3-view plan pixel measure + class tuning 2.178/2.191 m. Spec pivots
moved inboard from +/-1.115 (rudders) and +/-1.132 (boards); catalog drift
at registration is intentional and must be accepted deliberately.
`replace` now hull/frame/tramp_nacra17 (catalog still hull-only).

Known defects / unverified: hull sections photo-inferred (no body plan;
3-view pre-foiling), hullDepth 0.53 + waterline 0.12 provisional,
spreader/diamonds simple, sail shapes area-targeted only, no calibrated
drawing overlay yet (class-rules §J is isometric, not a plan).
Progress: `Tools/BoatPipeline/workspace/nacra-17/progress/01-blockout/`.
No export-over-shipped, register, commit, or push without Grant approval.

Round-2 (2026-12-15, review FAIL fixes; master was still pure seed, so
builder regenerated): Tiller + tie bar parented under Pivot_Rudder_Port
with origin on port stock axis (twin-rudder scheme; Option C drives both
pivots equally). Hull sheer/crown flattened and bow made plumb
wave-piercing: measured depth 0.528 vs spec 0.53, hull LOA 5.25 on
declared hull basis (Hardware subcollection renamed DeckHardware so the
inspect classifier stops counting spi pole/bridle as hull). Sail areas
measured: main 15.98 / jib 4.11 / spi 17.51 m2 vs 16 / 4.05 / 17.83.
No Furler_Drum: class jib is not on a furler (recorded, verify at rig
hand-finish). Dagger case trunks added, pads/castings seated, tramp
Solidify applied, elevator span 0.50 m. Calibrated drawing_side/plan
crops from the pre-foiling 3-view in refs manifest: hull silhouette
only, never appendages; plan beam in drawing is not to scale.
Inspect dimension_audit now non-empty, all PASS; hull-only export
round-trip passes (16,120 tris, Tiller survives). Detached warnings
remain a hull-distance metric artifact for platform/appendage parts
legitimately far from hull surface; verify visually at re-review.
Still owed: shipped GLB salvage (LFS), catalog drift acceptance at
registration, hull section hand-finish vs photos.
Progress: `Tools/BoatPipeline/workspace/nacra-17/progress/02-round2/`.

Overlay recalibration (2026-12-15, re-review narrow FAIL; no geometry
change): round-2 crops were misregistered -- side waterline_y_px was
690 (the plan inset in the crop) vs the drawn waterline rule at sheet
y589, and the plan crop clipped the top hull band with centreline
85 vs sheet centreline 757. Recropped from drawing_3view.jpg: side
(0,0,400,665) excluding the plan inset, waterline-rule extensions
erased; plan (0,665,400,854) with hull-band margins. Calibration both
views: hull bow x57 to transom x376 = 5.25 m (60.76 px/m), side
waterline y589, plan centreline y92 in crop (sheet 757).
Compare re-run: side IoU 0.456 -> 0.644, plan IoU 0.432 -> 0.483,
mean drawing IoU 0.564. Hull station agreement at calibrated scale:
side deck drawing 0.395 m above waterline vs model 0.408 (err
0.013 m), hull bottom 0.115 below vs model 0.120 (err 0.005 m);
plan outer half-beam drawing 1.300 m vs model 1.295 (err 0.005 m),
hull centre spacing drawing 2.205 m vs model 2.190 (err 0.015 m),
hull width drawing 0.395 m vs model 0.400. Bow/transom exact by
calibration. Compare station medians remain polluted by sails/tramp
silhouette, so the hull numbers above are the measured evidence.

Drawing IoU waiver (recorded, tolerance not lowered): IoU < 0.70 is
the pre-foiling 3-view ceiling, not misalignment -- hulls/waterline/
centreline now coincide in both overlays. The drawing shows spi +
jib + main together with a larger spi and C-board-era appendages;
the plan forward triangle is spi/tramp outline while the model
tramp net does not fill the render silhouette. No dimensioned
official side/plan drawing exists in the library (class-rules §J is
a labeled isometric). Waiver lifts when a foiling-era dimensioned
drawing lands. Screenshots: progress/03-overlay-fix/.

BoatPBR (2026-12-15): `apply_boat_pbr.py nacra-17` dry-run then apply
(reports in `workspace/nacra-17/progress/pbr/{dry-run,apply}.json`).
7 materials wired to derived 512px maps in `ArtSource/blend/_pbr/`
(relative `//../_pbr/`): Hull_Gelcoat fiberglass scale 5.07,
Carbon weave 10.91, Trampoline alttrampolinefabric 29.44,
DeckPad foamornonslip 13.8, Beam_Aluminum/Hardware_Black mattemetal
2.84/2.0, Wire steelcable 48 (cap). Sail_Main/Spi kept. Base colours
and rough/metal bases preserved (ORM absolute, factors 1.0).
After renders (fast, side/top/iso_bow/iso_stern/full_rig_iso) in
`progress/pbr/`; iso checked visually, no missing-texture magenta,
PBR subtle at boat scale. Inspect: dims PASS, 18,870 tris, detached
14 (pre-existing artifact, above). Hull-only export round-trip PASS
(16,120 tris); GLB carries normal+metallicRoughness+occlusion on all
7 exported materials + KHR_texture_transform. Gate FAIL only on
pre-existing detached_parts + drawing IoU 0.644/0.483 (waiver above).
Pre-PBR master preserved as Nacra17_master.blend1. No builder rerun,
register, commit, or push.
