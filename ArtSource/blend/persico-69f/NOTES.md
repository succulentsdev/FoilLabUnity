# Persico 69F master notes

Identity: strict one-design Persico 69F (Wilson-Marquinez / Persico Marine), black hull/deck/racks/foils. Reference library: `Tools/BoatPipeline/workspace/persico-69f/refs/` (14 images, reference-only).

Master: `persico-69f_master.blend`, seeded by `Tools/BoatPipeline/builders/build_persico-69f.py` (blockout generator; do not regenerate over hand edits). Collections per `ArtSource/blend/README.md`: EXPORT_HULL / RIG_REFERENCE / PIVOTS / REFS / SCRATCH (root empty in SCRATCH). Pivot empties; appendages parented under pivots; Boom under Pivot_Boom; exact `Tiller` under Pivot_Rudder with stock/drop link through transom cassette; exact `Furler_Drum` empty at bowsprit tip with `Deck_FurlerDrum` mesh child and tack line to stem. Rig (Mast/Boom/Boom_Vang/Rig_Wires/MainSail/JibSail/Gennaker) is RIG_REFERENCE only, hull-only export default.

Dimensions: hull LOA 6.90, hullBeam 2.10, beam 3.58 rack-to-rack, loaOverall 8.50 (transom to sprit tip datum), hullDepth 0.70, draft 1.70 (daggerboard T-foil tip), side foil span ~4.13 tip-to-tip chord 0.27 root, daggerboard chord 0.32 root T span 1.00, rudder T span 1.00. Mast 11.0 m spar unverified vs official sheet.

Round 2 (2026-12-15, reviewer FAIL response): bow stations reworked to pointed wedge (tip half-beam 0.10, was 0.57 m blunt face), hard chine (bilge radius/flare cut), near-vertical topsides, flatter bottom; side foils thicker (chord 0.27, thickness 16%), tip curl reduced, heads capped below deck, root case fairings enlarged; dagger case enlarged; tiller drop link closes detached failure honestly; sails + Furler_Drum added; WeightedNormals modifier removed. Fresh inspect: non-empty dimension checks all pass, waterline evaluated pass (delta 0.0), detached 0, pivots exact.

Drawing waiver (named): no public dimensioned side+plan drawing exists for the 69F (refs-library). `--require-drawings both` cannot pass without fabrication. Substitute evidence: exploded render + class-rule dimensions + photo comparison board (`compare` output). Waiver scoped to drawings only.

Known defects / open: mast height unverified; foil span and T spans photo-inferred (no public foil drawing); daggerboard projection datum reconciled to draft datum, verify; spec mast/boom/rudder pivots +0.09 m vs catalog until Grant-approved register (registration blocker, not model defect); livery plain black, no team graphics; rack seat pads/foredeck detail still simple.

BoatPBR (2026-12-15): `apply_boat_pbr.py persico-69f` dry-run then
apply (reports in `workspace/persico-69f/progress/pbr/`). 5 materials
wired to derived 512px maps in `ArtSource/blend/_pbr/` (relative
`//../_pbr/`): Hull_Gelcoat fiberglass scale 12.42, Carbon weave
27.88, Foil_Carbon weave 13.41, Deck_NonSkid diamondgrip 48 (cap),
Rack_Net alttrampolinefabric 48 (cap). Mat_Sail kept. Black livery
and rough/metal bases preserved (ORM absolute, factors 1.0).
Caveat: `workspace/persico-69f/master.blend` is a stale pre-PBR copy
(byte-identical to the old ArtSource master) and shadows the ArtSource
master in slug resolution, so render/inspect/export were run against
the ArtSource master explicitly; gate still names the workspace copy.
Sync or delete that copy before relying on slug-only commands (its
`//../_pbr/` texture paths would not resolve from the workspace).
After renders (fast, side/top/iso_bow/iso_stern/full_rig_iso) in
`progress/pbr/`; iso checked, deck nonskid grain visible, no magenta.
Inspect: dims PASS, 35,736 tris, detached 0. Hull-only export
round-trip PASS (32,892 tris); GLB carries normal+metallicRoughness+
occlusion on all 5 exported materials + KHR_texture_transform. Gate
FAIL only on drawing overlay/coverage (waiver above). Pre-PBR master
preserved as persico-69f_master.blend1. No builder rerun, register,
commit, or push.
