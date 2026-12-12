# Test / Look-Dev mode and the pause-menu boat carousel

**Entry:** start menu -> setup screen -> `Test / Look-Dev` (left of Sail). Sets `FoilLabLaunch.TestMode`, reloads the scene with no venue streaming.
Test Mode skips: TerrainView, EnvironmentView ground/shore/ortho, ShoreBoulders, BuoysView, CourseView. Water = one 150 m patch
(`EnvironmentView.TestPatchHalfExtent`), same `FoilLab/Water` material + live FFT sea, same SkyWeatherController / HDRP volume / BoatLit.

**Pieces:** `LookDevMode` (orbit camera + strip, F9 hides it) · `PauseMenuController.UseCarousel` (FleetUI row) · `SimRunner.SwapBoatClass`
(live swap at the same spot/tack) · `ClassBoatView` (models built on demand, `ReleaseUnused` frees meshes/materials/textures) ·
`FleetStage.DropWhenHidden` (in-game row drops its copies when hidden).

## Play-mode checklist
1. **Launch:** menu -> pick boat -> `Test / Look-Dev`. Console shows no terrain/venue/stream loading; in ~1-2 s you are orbiting a boat on a small water patch. Hierarchy has no TerrainView/Course/Buoys children built.
2. **Camera:** RMB-drag orbits, MMB-drag pans, wheel zooms to deck level (0.5 m). Strip `Helm` / `Deck` switch to CameraRig Helm / DeckWalk (Deck on walkable boats only, else falls back to Helm); `Orbit` returns.
3. **Live sliders:** drag Time of day (sunrise->sunset), Wind/sea (glass -> 15 kt -> 25 kt) while zoomed on the deck; open F4 (strip button or key) and move its sliders at the same time. Sun, sky, water and gelcoat all follow. F7 / F8 buttons cycle looks / water style.
4. **Freeze / Bob:** Frozen holds waves and boat; unticked, the boat bobs, pinned at the origin each step (no resets).
5. **Pause in Test Mode:** Esc or Menu button -> carousel row appears. Pick another boat: new boat is at the origin, camera orbit/zoom, time of day and wind unchanged. Pick several in a row, then Resume. No scene reload, no null refs in the console.
6. **Pause in Normal Mode:** start a normal venue sail, sail somewhere, Esc -> pick another boat -> Resume: new boat is at the same spot on the same tack, controls reset, no reload.
7. **Mode switch:** Pause -> `SWITCH TO TEST MODE` / `SWITCH TO NORMAL MODE` (one reload each way, keeps the current boat); `MAIN MENU` returns to the start menu.
8. **Memory:** Profiler/Memory: after swapping through 4-5 boats and closing the pause menu, built class models drop back to the active one (`ClassBoatView.BuiltCount`).
