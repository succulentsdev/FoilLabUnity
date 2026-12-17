# San Diego Bay map audit (offline, from the baked files)

Sources read: `Skylines/sandiego.bytes` (36,519 OSM boxes, 31,503 covered by OSM2World detail), `sandiego-houses.bytes` (6,704), `sandiego-heroes.bytes` (61 heroes, 37,229 tris), roads/parks, near/mid/far DEM water mask, VenueCatalog routes, VenueProps marinas, `bay.osm` (45,929 buildings >= 40 m2).
Coordinates are lat,lon (N-up renders). Hero tri budget: 37.2k of 40k, so only about 2.8k tris of headroom.

## Method: visibility from the playable water
- Playable water = DEM water within 1.8 km of any of the 3 routes (786 sample "eyes", 240 m grid, eye height 3 m).
- Ray test from every eye to every waterline building (within 320 m of water), roof aimed at 85% of height, blockers = terrain + OSM + bake heights (so buildings hidden behind taller nearer ones or by shoreline are dropped).
- Result per building: number of eyes that see it and the compass side it is seen from (the "face" that matters).
- Visibility map is `01_overview_visibility.png`. Yellow = seen from many eyes, dark purple = never seen.
- Caveat: Pacific-side Coronado (Shores towers 1-10), the Silver Strand ocean side and Ocean Beach are NOT in the playable region (more than 1.8 km from any route), so they are scored as hidden. If the ocean should be sailable, re-run with a wider water mask.

## Images (all in this folder)
- `00_overview_map.png`: full map by source (red hero, grey box with detailed/undetailed outline, tan houses, yellow marinas, cyan piers/routes)
- `01_overview_visibility.png`: buildings coloured by how many playable-water eyes see them
- `02_overview_gaps.png`: gap map (red = in OSM but not in bake and visible, orange = tall/big box without detail and visible, green = hero)
- `tile_<zone>_map.png` / `tile_<zone>_gap.png` for downtown, coronado_bay, shelter_pointloma, northisland, southbay, loma_mouth

## Headline
The bake matches OSM almost everywhere. Only 177 visible OSM buildings (89k m2) are missing, and 99 of those are in one Coronado Cays block. The real gaps are shoreline stretches where OSM (and so the bake) has nothing within about 250 m of the water: naval bases, wharves, piers, airport, shipyards. The map there is bare ground. Those are the biggest visible holes.

## Top 10 waterline areas (ranked by visibility-weighted score)
Face = the side seen from the playable water. Build only that side; the rest is never seen.

1. **Naval Base San Diego waterfront**, 32.6864,-117.1355 to 32.6597,-117.1559 and 32.676,-117.126 (about 6 km of shore, seen from SW/W/NE; score about 20k). Real: Piers 1-14, destroyers/frigates alongside, drydocks, warehouses, wharf sheds. Bake: nothing within 250-300 m of the water (OSM only names "Building NNNN" 250+ m inland); only the frigate set piece at Pier 3/4. Fix: 6 to 10 instanced long-low pier sheds and gantry cranes on the real pier outlines, plus 2 to 3 moored grey ships (reuse the frigate). Only the water-facing long side and roof matter. Effort: medium, about 1 day, around 1.5k tris if instanced.
2. **Barrio Logan / Tenth Ave Marine Terminal / NASSCO and BAE shipyards**, 32.687,-117.164 and 32.6876,-117.1367 (seen from E/SW, under the Coronado Bridge). Real: container cranes, drydock, shipyard sheds, wharf. Bake: generic boxes only. Fix: 3 crane/gantry props plus a drydock slab and a few hull boxes. Face = the bay side only. Effort: small to medium.
3. **Point Loma bay shore: Naval Base Point Loma / Cabrillo / Fort Rosecrans**, 32.6762,-117.2394 and 32.6697,-117.2393 (seen from SE, near the Point Loma route; score about 6k). Real: Cabrillo National Monument buildings, sub base piers, Ballast Point, Old Point Loma Lighthouse (hero, but the visitor center and coast-defence structures are missing). Bake: lighthouse hero plus sparse boxes. Fix: pier and pier-shed props at Ballast Point and the sub base piers (32.686,-117.22 to 32.689,-117.215), plus 5 to 6 boxes for the Cabrillo visitor buildings and batteries. East face only. Effort: small.
4. **NAS North Island, west and south bay shore**, 32.6862,-117.1947, 32.6869,-117.2138, 32.6874,-117.2103, 32.6876,-117.1977 (seen from SW; score about 7.5k). Real: carrier piers (the set piece uses a carrier), wharf sheds, Navy Lodge and Quarters (only OSM named boxes inland), seawall. Bake: hangars 1-12 are heroes but the waterline is bare. Fix: a long pier or wharf slab plus 4 to 6 pier-shed boxes along the NW and SW shore. Effort: small.
5. **South bay shore: National City Marine Terminal and Chula Vista Bayfront**, 32.6644,-117.1145, 32.6664,-117.1225, 32.6511,-117.1204, 32.6407,-117.1132 (seen from NW; score about 8k). Real: National City port wharves and auto-import yard, Sweetwater marsh, Living Coast Discovery Center. Bake: OSM boxes, orange undetailed blocks. Fix: 2 or 3 long-low warehouse props and a few ship-loading cranes; leave the marsh empty. NW face. Effort: small.
6. **Gaylord Pacific Resort, Chula Vista Bayfront**, 32.6283,-117.1042, 81 m tall, 8.9k m2 box with no OSM2World detail (seen from NW). A new landmark and the tallest un-heroed visible box on the venue. Fix: one hero (roughly 600 tris), NW (bay) face only. Effort: small.
7. **Coronado Cays / Loews Coronado block**, 32.6285,-117.1352 (101 OSM buildings and 43.5k m2 missing, face N). Real: Loews Coronado Bay Resort, fire station, Crown Cove, townhouses. This is the cluster of "OSM but not in bake": it sits at the edge of the venue zones (zone ends at lat 32.62/-117.125, the area is classified "skip"). Fix: extend the venues.json zones and re-run `bake_venue_buildings.py` and `bake_venue_houses.py`; no new art. Effort: trivial.
8. **Harbor Island and Lindbergh Field north shore**, 32.7137,-117.2072 and 32.7165,-117.2375 (22 OSM buildings, 8.6k m2, face E) and the airport apron and terminals at 32.7287,-117.2135, 32.73,-117.19 (seen from S/SE). Real: terminals 1/2, parking, FedEx/UPS sheds, plus Liberty Station hotels on the north shore. Bake: nothing within 190-310 m of water at the airport frontage. Fix: extend the zone (32.715,-117.235 to 32.73,-117.215 exists as town but the filter drops them) or add 3 low terminal-box props; bay face only. Effort: small.
9. **NAS North Island Commissary / Navy Exchange**, 32.7032,-117.1830 (14 OSM buildings, 15k m2, face N, seen from the downtown side) and Coronado Ferry area 32.6802,-117.1577. Fix: rebake after widening the zone (same effect as #7). Effort: trivial.
10. **Generic tall boxes that deserve detail**: 32.7157,-117.1753 (41 m, 3.3k m2 at the Broadway/B Street pier, W/SW face, seen by many eyes), 32.6744,-117.1597 and 32.6786,-117.1579 (Coronado Naval Amphibious Base boxes 11-14 m but 11k m2), 32.7251,-117.2179 (5.1k m2, E face), 32.6957,-117.2514 (8.5k m2, Point Loma; S face). Fix: OSM2World detail pass on these footprints or one repeated shed prop. Effort: small.

(Boxes inside hero keep rects, e.g. the 152 m and 136 m boxes at the Manchester Grand Hyatt, are skipped at runtime by the keep-outs and were not counted as gaps.)

## Budget lever (hero tris 37.2k of 40k)
Ten heroes are never seen from the playable water: Downtown Tower Pacific Hwy at Broadway (94), Ash and Kettner (132), Pacific Hwy North (132), Pacific Hwy South (132), Downtown Stepped Tower (211), Omni San Diego Hotel (828), Emerald Plaza (1,014), Harbor Club West (760), Harbor Club East (760), Symphony Towers (436). Together about 4,500 tris. Replace them with their OSM2World detail or box and spend the tris on items 1 to 6. Nearly invisible too: One America Plaza (7 eyes), Downtown Slab Kettner and Hawthorn (13), Coronado Shores Tower 6 (10); the other nine Shores towers are hidden from the bay routes.
Cheapest route: new piers and sheds as instanced props (VenuePropLibrary) rather than new heroes, so the 40k hero budget is barely touched.

## Data not rendered
- OSM2World detail meshes (`sandiego-detail.bytes`): only the covered-footprint list was read, so detailed buildings appear as outlines, not roof geometry.
- Hero meshes drawn as their keep rectangles, not triangles.
- Set pieces (cruise ship, frigate, carrier) and the Navy Pier box are not drawn (positions only in code); OSM has only 1 `man_made=pier` way, so real piers cannot be compared from bay.osm and rely on the real-world notes above.
- bay.osm covers only the detail bbox (32.62-32.75 N, -117.255 to -117.10 E) and has no multipolygon relations, so buildings mapped as relations are not counted.
