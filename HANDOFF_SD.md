# HANDOFF_SD (San Diego Harbor POV)
- Branch hdrp-migration, local only (not pushed). Commits: 1e5cc1e (harbor skyline/ground/sky fixes), 4045441 (polish: glass, glow, lights, masts).
- Files: Terrain.shader (glass/_FacadeGlassRemap), HarborLights.shader/.cs, VenueHeroes/VenueProps/SanDiegoWaterfront.cs. Other session's edits (ShotTool, ShoreBoulders, TerrainGround, Terrain depth-pass hunk, CDA files) are unstaged: leave them.
- Tests: San Diego EditMode 11/12, only WiredInSceneLakeLists fails (known). HarborLights.cs was added to the git-ignored FoilLab.Runtime.csproj by hand.
- Next: tiny pass once worktree is clean: raise sunset amber window glow (Terrain.shader litK/lampL, glow only 0.55 of 28% clusters) and lamp visibility (HarborLights Amber alpha/size, _Gain). Stage only own hunks.
