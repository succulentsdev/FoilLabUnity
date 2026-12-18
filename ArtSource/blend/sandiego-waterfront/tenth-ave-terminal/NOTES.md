# Tenth Avenue Marine Terminal + Barrio Logan wharf (id tenth-ave-terminal)
Build: `D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P build_tenth_ave_terminal.py [-- nopreview | view=<name> | sun=<az>,<elev> | --retex]`. Textures: `make_textures.py` (numpy, JPEG, cached in textures/). Master: tenth_ave_terminal_master.blend. Anchor 32.6985, -117.1535. Output: Assets/StreamingAssets/landmarks/sandiego-assets/tenth-ave-terminal.glb/.json (~13 MB, ~100k tris incl. 40k of authored rock).
Previews: scratchpad blendassets/tenth-ave-terminal/prev_*.png (mid, nw, se, crane, park, far, sheds, edge, face, silo, bollard; suffix _s215_12 = sun az 215 elev 12).

## Refs (Wikimedia Commons, refs/)
Carnival Cruise Splendor Relocated to the Tenth Avenue Marine Terminal (5187832427) (pale concrete curb, big black hung cylindrical fenders on chains, bollard, dark asphalt apron with blue line, blue gantry, long pale conveyor shed); Dole Honduras in San Diego wide view (low concrete curb, short yellow/black posts, dark apron); Dole Fresh Fruit at Tenth Avenue Marine Terminal (pale low sheds, pier face with fender piles, Coronado Bridge behind); Dole Ecuador at San Diego (riprap + lawn + path park edge, Embarcadero side).

## Method
- Wharf edge: shore traced from the game DEM land mask (mid DEM, 15.6 m px here, so smoothed hard and pushed 8 m seaward; the deck overhangs the terrain edge, the fascia hides the coarse terrain bank). x -575..505 along the run.
- Wharf (x -400..335): asphalt apron 34 m wide, pale curb + cap beam, recessed concrete face (panel joints, pour line, dark algae/barnacle band, rust drips, 8 m x 5.2 m texture), timber fender piles every 4 m, black hung rubber fenders + chains every 12 m, bollards every 18 m, steel ladders, crane rails, painted lines, yellow safety posts, 16 m light masts every 70 m, container stacks (white/blue/grey, ribbed).
- Riprap (x < -400 and > 335): concrete cap path + base wedge + chunks of ArtSource/VenueProps/breakwater_coast.glb (same cut as marina-park-south; decimated 0.16, images 512).
- Sheds (OSM footprints from Tools/VenueBake/sandiego_heroes/barrio_logan.py + hero_D): corrugated pale walls on a plinth, 6.2 m roll-up doors in recessed reveals every ~24 m, loading dock + bumper + canopy on posts, steel pilasters, downspouts, low gable with overhang + gutters, ridge monitor, roof vents, end-wall doors; landward side plain.
- Silo battery: 2 big (r 10.9) + 11 slim (r 4.9) slip-formed concrete silos, plinth, parapet ring, steel cone caps, top gallery, elevator head house (positions/radii from hero_H_south.py).
- 3 blue/grey harbour cranes on the wharf rails (x -296, -171, 6): portal, slewing house + counterweight, cab, A-frame, 40 m lattice boom, stays, hoist ropes, hung container (~44 m tip).
- Park + pier (x 355..500, riprap shore): lawn ribbon, path, lamps, benches, 11 palms (_shared/palms.py), 46 m timber fishing pier with T-head, piles, rails, lamps.

## Replaces (35)
TAMT Transit Shed, TAMT Shed 2, TAMT Shed 3, Barrio Logan Shed, TAMT Wharf Crane, Tenth Ave Marine Terminal Shed, Tenth Ave silo battery; Shoreline riprap 377 380 382 385-389 391 392 394 395 397-403 407 408 409; Shoreline bulk 404 406 411 412 413 415.
Not replaced: Docks: Coronado Tenth Avenue Piers 1-7 (OSM piers sit on/over my wharf at x 100..400; they still draw), SBI / NBS small buildings, NASSCO / BAE sheds and cranes, tank farm, bridge, riprap 372-376 (west of x -575), bulk 416+ (shipyards).

## Known gaps / guesses
- Cesar Chavez Park location is estimated (no coordinates found): park + pier are at the SE end of the covered shore (x 355..500), not verified against Street View.
- Silo battery sits behind the 298 m transit shed (OSM), so from the bay only the tops show from most angles.
- Wharf deck height from the smoothed mid DEM (2.7-3.4 m); terrain seams to the game ground are unverified in-engine (apron inner edge tapers 0.4 m under the terrain).
- No baked AO, no Docks de-dup, no ship, no conveyor galleries / blue shiploader (visible in the Carnival ref), no containers' logos.
