# Downtown skyline: what is missing (from the water, San Diego Bay)

Files here: `labeled_render.png` (data render, labelled), `side_by_side.png` (screenshot on top, render below, same crop), `labels.json` (every label: kind, lat/lon, OSM height).

## Camera (fitted to the screenshot)
Lat 32.70778, Lon -117.17832 (about 190 m N of the `ShoreCameraBookmarks` "Downtown skyline from the bay" bookmark at 32.7060,-117.1780), height about 2-3 m, heading 56.1 deg (the bookmark aims at 55.7 deg), horizontal FOV about 75 deg (= vertical 45 deg at 16:9), horizon at row 530 of the 777 px crop. Four tower tops (Hyatt Harbor/Seaport, Grande N/S) reproject within about 8 px. Marriott/Harbor Club land about 20-50 px off, so treat the pose as good to roughly 1 deg.

## How the render was made
Sources: `sandiego-heroes.bytes` (FLHS, 92 heroes, 76.8k tris), `sandiego-detail.bytes` (FLDT, OSM2World meshes, 31.5k of the 36.5k OSM boxes are replaced by these), `sandiego.bytes` (FLSK boxes, only 5k remain), DEM from `areas/sandiego-mid`. Runtime hero keep-out boxes are applied to both OSM layers. Colours: BLUE = hero, GREEN = OSM2World detail mesh, ORANGE = bare FLSK box, grey = low box. Names come from an Overpass query of OSM `name` tags matched to footprints within 70 m.

**Key finding:** in this view almost nothing is an orange "generic box". The plain, crownless towers are the GREEN OSM2World meshes: 5 m-granular extrusions with the box palette and no crowns. Only hero towers (blue) have crowns and facades. Most of the "plain OSM box" look therefore comes from the detail layer, so the fix is crowns and colour on specific detail buildings, not new boxes.

## Ranked to-do list (visible from the bay, 1 km+ away, big stuff only)
Hero budget: 76.8k of the 80k cap, so about 3k tris free. New heroes must be cheap (600-1,000 tris) or paid for by trimming the existing ones (Convention 3.6k, Broadway Pier 4.1k, Maritime 3.8k, Hyatt Harbor 3.8k, Bridge 4.2k).

| # | Tower | lat, lon | OSM height | Now | Real building | Effort |
|---|---|---|---|---|---|---|
| 1 | Electra (and its neighbour "Downtown Tower Broadway curved") | 32.71502,-117.16953 | 145 m | Electra is a hero (154 m). The curved neighbour at 32.71526,-117.17053 is a hero, 149 m | Pale cream/tan precast, stepped crown. Colour is already close | Recolour only |
| 2 | Big teal-glass slab "Rise" (the green-glass box at screen x 560-700) | 32.71425,-117.17162 | 93 m (+55 m annex) | OSM2World, colour #7FAAB8 (drawn flat olive-green) | Navy-adjacent glass slab, teal-blue curtain wall. In-game it reads as a huge green box, the largest flat surface in the view | Recolour/glass material (cheap). Add a slim crown plus a podium step if wanted (about 300 tris) |
| 3 | Pacific Gate / Park Place / Meridian / Horizons / Pinnacle Marina cluster (the mid-skyline row between Seaport Village and the Hyatts: screen x 850-1300) | Park Place 32.71185,-117.16952; Meridian 32.71319,-117.16515; Horizons 32.71113,-117.16441; Pinnacle Marina about 32.7134,-117.1695 | 88-114 m | OSM2World, flat dark/tan extrusions with no crowns | Mostly cream/white condo towers with stepped, lit crowns and balconies; Meridian and Horizons are glass-and-masonry | New cheap hero "crown kit": 5 towers x 500-700 tris, or crown add-ons on the detail meshes |
| 4 | Symphony Towers (hero, 152 m) and the One America Plaza / Emerald Plaza / Westin / AT&T cluster behind the Hyatts | One America 32.71614,-117.16870; Symphony 32.71806,-117.15785 | 152 / 161 m | Heroes exist but sit 1.3-2.4 km away, mostly hidden behind the Hyatts, with nothing behind them | One America has a pyramid cap, Symphony has 4 crowns, Emerald is 8 emerald hexagons. At this distance silhouettes matter most | Keep. Check the crowns are not hidden by detail meshes in front |
| 5 | The Grande N/S (hero "DT Pacific Hwy North/South") | 32.71815,-117.17058 / 32.71739,-117.17059 | 128 m | Hero, tan with domes | Real: pale blue-green glass with a rounded top. Colour is wrong | Recolour only |
| 6 | Hilton Bayfront and Convention Center sails | 32.7031,-117.1585 / 32.7063,-117.1619 | 117 m / 31 m | Heroes exist but are off the right edge of this crop | Hilton: dark blue glass. Convention Center: white tensile sails, which are the most recognisable skyline element after the Hyatts | Check sails read white. Convention Center hero zmax is 31 m (sails about 30 m; fine) |
| 7 | Pinnacle on the Park / Spire / Harbor Island towers east of the Hyatts | Pinnacle 32.70972,-117.15078 (146 m); Spire 32.71021,-117.15099 (146 m); Pinnacle Marina | 146 m | OSM2World, flat | Tall slender towers far behind Harbor Club; stepped crowns | Skip, or recolour. They are behind the Harbor Club/Marriott pair |
| 8 | Harbor Club twins and Marriott Marquis | 32.70905,-117.16293 / 32.70834,-117.16579 | 129-138 m / 127 m | Heroes | Real Harbor Club: very dark brown/black glass-and-brick twins. Marriott: blue-grey crescents | Palette: Harbor Club should be near-black, not tan |
| 9 | Hyatt Harbor Tower (168 m incl. mast) | 32.70963,-117.16794 | 151.5 m | Hero. Mast/antenna adds 16 m | Cream precast, correct | Fine |
| 10 | Navy HQ (4 pieces), "? 121 m", "? 63 m", "? 48 m" near the Grande | 32.7132,-117.1718; 32.71913,-117.17054 | 71-121 m | OSM2World, no names, dark glass | Real: Navy HQ is a light-grey 4-wing block; unnamed 121 m is a Savina/Lindley-style condo tower | Recolour |

Sized by hand: items 1, 2, 3 and 8 give the biggest visual gain per tri; 4-7 are fine as they are.

## Waterfront strip: what is missing from this view
- Seaport Village (hero, 1,550 tris, 32.70866,-117.17008): present but tiny and dark in the shot; real one is a bright cream/white village with red-tile roofs and a small lighthouse. Push brightness and the red roofs.
- Convention Center sails: hero present, off the right edge; confirm the white sails.
- Navy Pier / Broadway Pier (hero 4.1k, 32.7157,-117.1755): the grey wall at left is the only pier read; the real Broadway Pier has the white Port Pavilion. Midway is correct.
- Maritime Museum / Star of India (hero 3.8k, 32.72048,-117.17444) and North Embarcadero piers: out of frame to the left; fine.
- Marina: present (white boats); the marina between the Hyatts and Seaport Village is the only moving-looking element on the strip.
- Embarcadero Marina Park, the harbor-front seawall and grass: the strip is a flat dark band; add a bright seawall/promenade line and green park strip (cheap, texture only).

## Colour/material variety problems
- Everything is one warm tan: the whole city takes the box palette per building (OSM2World default tan plaster) plus golden-hour sunlight. Real downtown is a mix: white/cream condo towers, teal/blue glass (Grande, Rise, Hilton, Marriott), near-black (Harbor Club), grey office slabs, green copper roofs (Seaport Tower pyramid is verdigris in the real city, black-grey in game).
- Fix at the palette: write glass-blue / white / dark per building from the OSM `colour` tags and the table above; at 1 km+ a flat tint per tower is enough.
- Rooflines: add a roof-colour contrast (light gravel vs dark) to the detail meshes; crowns add most of the realism.

## Background layers missing behind downtown
- Render shows only sky behind the towers. Real view has Cortez Hill (El Cortez Hotel, white with red-lit sign, 70-80 m) and the Little Italy/Hillcrest ridge 60-100 m above the bay, plus Balboa Park skyline and Mission Hills houses, and the Presidio ridge. These sit at 2-3 km behind the front row and fill the sky between towers.
- Terrain exists in the DEM (mid/far levels) but nothing rises above the front row in the shot except a faint hill at the right edge, so the hills need to read: tint them with atmospheric blue haze and add a thin band of low houses/trees on the ridge.
- Cheap extra layer: a second row of boxes (50-90 m) at 800-1,500 m behind the front row, in lighter haze colour. The OSM2World layer already contains them but they are the same dark tone as the front row; apply distance fog/haze or a lighter palette to the second row.
- Hillcrest/Balboa towers: skip.

## Hero budget
76.8k/80k. Adding 5 crown heroes (item 3) at 600 tris = 3k, which fits only if the 4 k bridge or pier heroes are trimmed.
