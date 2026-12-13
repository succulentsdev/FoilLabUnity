# HANDOFF_SD_MOUNTAINS (San Diego far ridges / fog cap)
Uncommitted, written by the San Diego terrain session (found on disk, not authored by the audit session).
- `Runtime/Presentation/TerrainGroundView.cs:103` sets `uFogMax` = 0.78 for sandiego, 1 elsewhere.
- `Shaders/Generated/TerrainGroundFS.hlsl` (generated, hand-edited): `uniform float uFogMax;` (L17), haze `ext` floor (L368), `terFogF` cap (L383). Source generator is `unity/tools/build_terrain_shaders.sh` in foil-lab-src (do not edit it): regenerating wipes these three lines.
- `Tools/VenueBake/bake_venue_ground.py` and `Data/Baked/terrain-ground-sandiego.bytes` (rebaked).
- Left alone: `TerrainQueries.HeightAt` (only change if props float or bury on Point Loma); `VenueProps.cs` (props session, Phase 2).
Pending Play-mode shots (need Unity free and `VenueProps.cs` compiling): 1) sunset east, 2) midday east, 3) Ballast Point to Point Loma. Use `Tools/CaptureSanDiego.ps1` (`-Sun 7` / `-Sun 42`) into new output folders.
Next: make `uFogMax` survive regeneration (not done), then run the three shots.
