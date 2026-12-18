# F50 master notes
Master: `F50_master.blend` (seed: `Tools/BoatPipeline/builders/build_f50.py` -> `make_master.py`, 2026-12-18).
Target: current F50 standard config (LOA 15.0, beam 8.8, 24 m wing, Ti T-foils), refs in `ArtSource/boat-reference-packs/f50`.
Collections per ArtSource/blend/README.md; wing/jib/wires in RIG_REFERENCE (class bake owns rig). Pivots are empties.
2026-12-18 pass: aft beam now a wide flat deck panel (1.6 m chord, was a thin tube), central spine widened to a 1.0 m platform
with the trampoline split either side, forward beam slimmed. Staged HQ export (not registered): workspace/f50/exports/model.glb, 36k tris, gate checks pass.
Pass 2: forward beam straightened (flare 0.30->0.06), third pit per hull added ahead of the forward beam. Known gaps: jib size unverified; L-foil-era refs not used for foil shape.
