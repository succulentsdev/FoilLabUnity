# Embarcadero Marina Park South + Rady Shell (id marina-park-south)
Build: `D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P build_marina_park_south.py [-- nopreview | view=<name>] [--retex]`. Anchor 32.7045, -117.1650. Master: marina_park_south_master.blend. Previews: scratchpad blendassets/marina-park-south/prev_*.png (views shellW, shellW2, westshore, south, pier, inlet, wide, shellF = front of the shell from the lawn).
Shared palms: ../_shared/palms.py (API at the top; fan / fan2 / date templates, linked duplicates).

## Method
- Shoreline traced from the game's DEM land mask (2 m grid, smoothed marching squares, clipped to two rois: main peninsula x -135..215, y -200..118; north tongue x -300..-112, y 82..205), then swept: pale cap + vertical face (wall) near the shell and in ~30% of 80 m blocks, riprap (base wedge + convex-hull boulders) elsewhere, steel rail on wall stretches, promenade, lamps, benches, axial spine path, lawn (constrained Delaunay over land, heights = smoothed DEM blended to cap level at the shore), 26 broadleaf park trees, ~60 palms.
- Shell: parametric bowl (arch ellipses growing from the stage back to the lip, nested inner ring bands, forward-leaning rolled lip), stage deck + apron, stage house, two video-screen pylons. Faces compass 130 (SE, along the peninsula axis toward the lawn; the brief said NE but the land is SE of the shell).
- Pier: 52 m timber fishing pier NE from the east shore at (144, 0), T-head, shade shelter, benches, lamps, piles (replaces the old restaurant hero).
- Refs: Wikimedia Commons "Symphony in Rady Shell at Jacobs Park 1", "Eric Lu performing at the Rady Shell", "The Rady Shell at Jacobs Park", "Embarcadero Marina Park South viewed from North (00109)", "San diego embarcadero marina park" (riprap + lawn + Coronado Bridge), "Marina Park, San Diego sfijh" (coral trees).

## Replaces
The Rady Shell; Marina Park Pier Restaurant; HL 1075932500, HL 1075932499, HL 617118426; Shoreline wall 325 330 333 335 337 338 339 340 341 352; timber 331 336 342; riprap 324 344 345 347 349; beach 350 351 353.
Not replaced: Docks: Embarcadero Marina South*, SBI 276668130/131 (not HL/shoreline), shoreline 355-358 (east of the park), SBI.

## Known gaps
No beach sand (beach heroes become riprap/wall); shell is a simplified parametric bowl (no rigging/lighting trusses, no seats); no baked AO; wall face reads as sheet-pile panels.
