# Unmodeled large buildings visible from the water (San Diego Bay)

64 buildings in 10 batches. Source: `sandiego.bytes` (FLSK, 36,519 OSM footprints). Names/roof/colour joined from an Overpass query (nearest OSM name within 90 m; `name_match_m` in json). Heights are FLSK/OSM, not verified on the web (no web lookup done).

**Criteria.** FLSK building with height >= 45 m, or footprint >= 3000 m2 and height >= 25 m, in lat 32.60-32.745 / lon -117.27..-117.10 (254 pass); 59 are inside a hero keep-out by the VenueHeroes rule (centroid inside, or >= 20% of the footprint inside) and dropped. 193 remain with any visibility; those with >=8 viewpoints seeing >0.4 deg of facade and score >= 0.03 deg2 are listed.

**Visibility.** 406 viewpoints on bay water (450 m grid, >= 150 m from land, inside the Point Loma mouth, lat 32.615-32.725), camera 2 m. A 6 m height raster of every OSM footprint plus the DEM is ray-marched to 5 sample points on each building's near footprint; visible height = roof elevation angle minus the highest occluder (other buildings/terrain) or base angle. Score = visible vertical angle x angular width (deg2), averaged over all viewpoints (rank key). Max and viewpoint count are in the table.

**Share still unmodeled.** Downtown (lat 32.700-32.7255, lon -117.185..-117.145): 49% of the visibility-weighted angular area of >= 45 m buildings is outside every hero keep-out (48 of 79 buildings seen from >= 20 viewpoints are unmodeled). Counting every candidate in that box: 49%. Whole bay: 33% (195 of 254 candidates). Note the 'covered' set includes the big front-row heroes, which dominate the weight; most of what is left green is the second row behind the Hyatts plus Little Italy.

Caveat: OSM 'parts' of one building are merged by identical name within 90 m (position/dims are the tallest part; area is summed). 'name_match_m' > 40 means the name is a nearest-neighbour guess. Descriptions are from general knowledge plus OSM colour tags, not photo checked; treat colour as approximate.

Files: `list.json`, `labeled_map.png` (downtown plan view), `labeled_bay.png` (whole bay).


## Batch B01: Embarcadero core / Marina / Seaport (7 buildings, score 2.67)

| # | name | lat, lon | hdg | L x W m | H m | roof | vis mean/max deg2 (vp) | description |
|---|---|---|---|---|---|---|---|---|
| 1 | Rise (Navy Broadway block, two parts) | 32.714291, -117.171735 | 90 | 82x49 (A 7909) | 93 | flat | 1.079/42.6 (122) | Huge slab with a lower annex; teal/blue-grey curtain wall (OSM tags #7faab8 on neighbour 'Core'); biggest flat wall seen from the Embarcadero. |
| 4 | Navy Region Southwest HQ (4 wings) | 32.712976, -117.171796 | 90 | 47x7 (A 884) | 74 | flat | 0.593/15.3 (68) | Four cream/light-grey concrete wings in a row along Pacific Hwy (OSM EFE5D7), flat roofs, ribbon windows, 70-76 m. |
| 12 | Advanced Equities Plaza | 32.71531, -117.168661 | 89 | 55x37 (A 1841) | 126 | flat | 0.25/8.5 (130) | Dark glass-and-stone office tower, stepped flat crown, 126 m, on Broadway at Kettner. |
| 13 | Meridian Condominiums | 32.713191, -117.165047 | 90 | 61x50 (A 1644) | 114 | flat | 0.24/11.6 (108) | 1985 twin-tone tan masonry/glass condo tower, 114 m, stepped top, waterfront side of Pacific Hwy. |
| 14 | Vida | 32.712199, -117.17173 | 90 | 85x41 (A 3343) | 37 | flat | 0.176/19.0 (17) | Mid-rise cream condo block with balconies, 37 m, wide footprint on Pacific Hwy. |
| 15 | Core | 32.713045, -117.172562 | 0 | 72x48 (A 3255) | 26 | flat | 0.17/12.1 (14) | Blue-tinted glass podium block (OSM #7faab8), 26 m, wide, beside Rise. |
| 18 | Carter & Keep Courthouse | 32.715135, -117.166179 | 175 | 98x32 (A 2302) | 102 | flat | 0.16/6.1 (71) | Light stone-clad federal courthouse slab, 102 m, long and narrow, flat roof. |

## Batch B02: East Village / Ballpark / Convention Center east (7 buildings, score 2.66)

| # | name | lat, lon | hdg | L x W m | H m | roof | vis mean/max deg2 (vp) | description |
|---|---|---|---|---|---|---|---|---|
| 2 | unnamed (OSM) | 32.700462, -117.157112 | 129 | 221x124 (A 26695) | 28 | flat | 0.882/80.3 (30) | Huge flat-roofed low hall SE of the Convention Center keep-out (south of Hilton Bayfront); probably Convention Center east hall/expansion or a parking structure, verify in imagery; biggest single surface in the list. |
| 3 | Park 12 (tower + podium) | 32.706596, -117.15498 | 14 | 36x24 (A 3913) | 136 | flat | 0.764/7.4 (246) | White condo tower on a multi-storey podium by Petco Park; balcony stripes, flat roof with small mechanical crown. |
| 5 | Pinnacle on the Park (two towers) | 32.710208, -117.15095 | 91 | 37x29 (A 2009) | 163 | flat | 0.39/3.8 (204) | Slender cream/white condo towers east of Petco Park; stepped crowns, balconies. |
| 16 | Marriott Gaslamp Quarter | 32.70859, -117.158732 | 90 | 61x33 (A 1956) | 81 | flat | 0.163/5.0 (64) | Tan/brown precast hotel block, 81 m, near Petco Park. |
| 17 | K1 San Diego | 32.708768, -117.153222 | 17 | 57x34 (A 1438) | 85 | flat | 0.162/4.0 (127) | Beige/grey residential tower, 85 m, balconies. |
| 19 | Spire | 32.710208, -117.15097 | 93 | 48x29 (A 1093) | 146 | flat | 0.15/3.4 (129) | Slender cream/grey residential tower, 146 m, next to Pinnacle on the Park. |
| 20 | 800 Broadway | 32.715991, -117.156917 | 89 | 49x27 (A 1302) | 147 | flat | 0.148/4.0 (137) | Blue glass (OSM #6d9dca) condo/office slab, 147 m, flat crown. |

## Batch B03: Little Italy / North Embarcadero (8 buildings, score 1.82)

| # | name | lat, lon | hdg | L x W m | H m | roof | vis mean/max deg2 (vp) | description |
|---|---|---|---|---|---|---|---|---|
| 7 | unnamed (OSM) | 32.71914, -117.170567 | 91 | 41x23 (A 851) | 121 | flat | 0.313/28.7 (99) | unnamed tall block (OSM), flat roof assumed; check real use |
| 8 | unnamed (OSM) | 32.717094, -117.171802 | 90 | 97x30 (A 1950) | 59 | flat | 0.292/22.1 (24) | unnamed tall block (OSM), flat roof assumed; check real use |
| 9 | San Diego Central Courthouse | 32.717214, -117.166059 | 0 | 80x47 (A 6535) | 119 | flat | 0.285/9.2 (26) | 2017 tan limestone-and-glass tower with ribbon floors and stepped top, plus low base (five OSM parts). |
| 10 | Savina | 32.71949, -117.16952 | 179 | 36x31 (A 1073) | 126 | flat | 0.269/23.9 (44) | Slim white/cream condo tower, 126 m, sunlit corner balconies, flat roof. |
| 11 | unnamed (OSM) | 32.717533, -117.17182 | 90 | 106x46 (A 2676) | 48 | flat | 0.268/50.8 (14) | unnamed tall block (OSM), flat roof assumed; check real use |
| 22 | Emerald Plaza (name match uncertain) | 32.716512, -117.166848 | 64 | 25x21 (A 1741) | 138 | flat | 0.136/4.1 (36) | Nearest OSM name; real Emerald Plaza (hero) has 8 emerald hexagons; this footprint is a separate tall block. |
| 24 | Ariel Suites | 32.720643, -117.16954 | 90 | 43x28 (A 1167) | 82 | flat | 0.131/12.3 (25) | Cream/tan apartment tower, 82 m, Little Italy side. |
| 25 | Sapphire Tower | 32.718532, -117.169589 | 90 | 34x22 (A 743) | 118 | flat | 0.126/11.3 (25) | Slim blue-tinted glass condo tower, 118 m. |

## Batch B04: Little Italy / North Embarcadero (8 buildings, score 0.65)

| # | name | lat, lon | hdg | L x W m | H m | roof | vis mean/max deg2 (vp) | description |
|---|---|---|---|---|---|---|---|---|
| 29 | Treo@Kettner | 32.71827, -117.168574 | 0 | 91x32 (A 2149) | 82 | flat | 0.099/6.5 (11) | residential tower, stucco/precast with balconies, flat roof |
| 31 | Luma Apartments - LMC | 32.72018, -117.167685 | 0 | 44x31 (A 1352) | 88 | flat | 0.096/12.4 (20) | residential tower, stucco/precast with balconies, flat roof |
| 33 | Harborview Inn & Suites | 32.725864, -117.16866 | 160 | 63x61 (A 2531) | 47 | flat | 0.086/7.5 (13) | residential tower, stucco/precast with balconies, flat roof |
| 36 | Tabac Plus | 32.727886, -117.170625 | 160 | 62x58 (A 2454) | 45 | flat | 0.08/6.9 (15) | unnamed tall block (OSM), flat roof assumed; check real use |
| 37 | Simone | 32.72012, -117.165255 | 90 | 48x31 (A 3598) | 124 | flat | 0.072/6.6 (15) | Modern grey condo tower, 124 m. |
| 38 | Andia | 32.717473, -117.156952 | 90 | 58x55 (A 3117) | 125 | flat | 0.072/2.0 (31) | Cream condo tower, 125 m. |
| 39 | The Broderick | 32.738359, -117.16164 | 0 | 70x62 (A 2616) | 63 | flat | 0.072/2.0 (22) | unnamed tall block (OSM), flat roof assumed; check real use |
| 40 | The Torrey | 32.718155, -117.165011 | 179 | 61x31 (A 6206) | 136 | flat | 0.07/1.9 (39) | Cream/grey condo tower, 136 m, two parts. |

## Batch B05: East Village / Ballpark / Convention Center east (7 buildings, score 0.64)

| # | name | lat, lon | hdg | L x W m | H m | roof | vis mean/max deg2 (vp) | description |
|---|---|---|---|---|---|---|---|---|
| 21 | The Mark | 32.711135, -117.156953 | 90 | 60x22 (A 1330) | 117 | flat | 0.145/3.6 (119) | Cream/grey condo tower, 117 m, in Park & Market cluster. |
| 27 | The Legend | 32.708651, -117.157859 | 179 | 32x29 (A 898) | 85 | flat | 0.101/2.5 (90) | Cream/stucco condo tower, 85 m. |
| 28 | Park & Market | 32.712258, -117.154413 | 179 | 56x31 (A 1662) | 110 | flat | 0.099/2.1 (74) | Cream residential tower, 110 m. |
| 30 | Shift Apartments | 32.710153, -117.149782 | 1 | 49x38 (A 1607) | 77 | flat | 0.096/1.8 (79) | residential tower, stucco/precast with balconies, flat roof |
| 35 | Saint Teresa's of Calcutta 1 | 32.705725, -117.151576 | 180 | 45x35 (A 1538) | 52 | flat | 0.08/1.8 (33) | unnamed tall block (OSM), flat roof assumed; check real use |
| 42 | The Alexan | 32.708672, -117.152206 | 0 | 42x29 (A 1213) | 66 | flat | 0.064/1.4 (33) | residential tower, stucco/precast with balconies, flat roof |
| 45 | Pinnacle Tower I | 32.714937, -117.154137 | 90 | 32x25 (A 790) | 94 | flat | 0.059/1.0 (75) | residential tower, stucco/precast with balconies, flat roof |

## Batch B06: Coronado / Harbor Island / airport shore (3 buildings, score 0.55)

| # | name | lat, lon | hdg | L x W m | H m | roof | vis mean/max deg2 (vp) | description |
|---|---|---|---|---|---|---|---|---|
| 6 | Andrew Mills Hall (NAB Coronado) | 32.703702, -117.188749 | 116 | 127x87 (A 3431) | 26 | flat | 0.33/42.7 (17) | Long low Navy barracks block, pale stucco, flat roof, 26 m but huge footprint. |
| 23 | Neyensch Printers | 32.732181, -117.17337 | 70 | 56x41 (A 4997) | 47 | flat | 0.134/6.9 (17) | office/industrial block, grey-tan concrete and glass, flat roof |
| 32 | unnamed (OSM) | 32.733734, -117.176766 | 145 | 72x28 (A 1979) | 46 | flat | 0.088/7.5 (19) | unnamed tall block (OSM), flat roof assumed; check real use |

## Batch B07: Little Italy / North Embarcadero (8 buildings, score 0.45)

| # | name | lat, lon | hdg | L x W m | H m | roof | vis mean/max deg2 (vp) | description |
|---|---|---|---|---|---|---|---|---|
| 41 | Imperial Bank Tower | 32.717479, -117.157884 | 180 | 60x59 (A 2678) | 109 | flat | 0.067/2.3 (31) | Dark grey glass office tower (OSM #5a5858), 109 m, two OSM parts. |
| 43 | Camden Tuscany | 32.722351, -117.168916 | 0 | 56x31 (A 1705) | 45 | flat | 0.063/7.0 (8) | residential tower, stucco/precast with balconies, flat roof |
| 44 | Allegro Towers | 32.720472, -117.168917 | 0 | 32x18 (A 466) | 87 | flat | 0.063/7.6 (21) | residential tower, stucco/precast with balconies, flat roof |
| 50 | Courtyard by Marriott San Diego Downtown Little Italy | 32.722493, -117.165182 | 91 | 54x26 (A 1415) | 81 | flat | 0.053/2.8 (22) | hotel block, stucco/precast, flat roof |
| 51 | unnamed (OSM) | 32.717082, -117.171751 | 0 | 30x12 (A 346) | 63 | flat | 0.053/3.5 (13) | unnamed tall block (OSM), flat roof assumed; check real use |
| 52 | 525 Olive | 32.734293, -117.159894 | 90 | 57x43 (A 1723) | 74 | flat | 0.051/1.2 (32) | office/industrial block, grey-tan concrete and glass, flat roof |
| 53 | First National Bank Center | 32.718484, -117.166874 | 1 | 43x43 (A 5776) | 116 | flat | 0.049/7.5 (12) | Mid-rise tan/grey glass tower, 116 m, two parts. |
| 54 | Wells Fargo Plaza | 32.717384, -117.160646 | 126 | 73x35 (A 4302) | 101 | flat | 0.049/1.4 (10) | Dark glass office tower, 101 m. |

## Batch B08: Embarcadero core / Marina / Seaport (6 buildings, score 0.41)

| # | name | lat, lon | hdg | L x W m | H m | roof | vis mean/max deg2 (vp) | description |
|---|---|---|---|---|---|---|---|---|
| 26 | CityFront Terrace | 32.711106, -117.166374 | 88 | 139x69 (A 4297) | 44 | flat | 0.112/6.2 (8) | Wide tan stucco mid-rise (44 m), stepped terraces, 139 m long. |
| 34 | AT&T / Pacific Bell Building | 32.715042, -117.164266 | 44 | 63x38 (A 1914) | 107 | flat | 0.084/2.2 (53) | Tan precast office tower, 107 m, flat roof with mechanical screen. |
| 46 | Ralphs | 32.712305, -117.164169 | 90 | 31x21 (A 5830) | 81 | flat | 0.059/0.9 (14) | unnamed tall block (OSM), flat roof assumed; check real use |
| 47 | Koll Center | 32.715249, -117.167757 | 46 | 75x33 (A 5396) | 78 | flat | 0.058/2.2 (8) | Grey stone/glass office block, 78 m. |
| 48 | Metropolitan Correctional Center | 32.713928, -117.166072 | 90 | 31x30 (A 906) | 77 | flat | 0.056/3.0 (31) | Triangular beige concrete federal jail tower, 77 m, narrow slit windows. |
| 60 | The Westin San Diego | 32.716056, -117.166955 | 180 | 26x21 (A 1103) | 100 | flat | 0.041/0.9 (24) | Brown/tan hotel block, 100 m, three parts. |

## Batch B09: East Village / Ballpark / Convention Center east (5 buildings, score 0.22)

| # | name | lat, lon | hdg | L x W m | H m | roof | vis mean/max deg2 (vp) | description |
|---|---|---|---|---|---|---|---|---|
| 49 | Icon | 32.708935, -117.15532 | 178 | 36x21 (A 731) | 78 | flat | 0.054/2.9 (17) | Tan/cream condo tower, 78 m. |
| 55 | Strata | 32.711147, -117.155879 | 179 | 51x23 (A 904) | 85 | flat | 0.047/1.5 (29) | residential tower, stucco/precast with balconies, flat roof |
| 56 | NBC San Diego | 32.715272, -117.162464 | 0 | 49x32 (A 1527) | 93 | flat | 0.045/1.9 (22) | office/industrial block, grey-tan concrete and glass, flat roof |
| 59 | unnamed (OSM) | 32.709936, -117.157697 | 179 | 64x33 (A 2001) | 55 | flat | 0.042/1.9 (9) | unnamed tall block (OSM), flat roof assumed; check real use |
| 62 | Tower 180 | 32.716062, -117.163185 | 179 | 39x31 (A 1145) | 107 | flat | 0.036/1.2 (24) | residential tower, stucco/precast with balconies, flat roof |

## Batch B10: Little Italy / North Embarcadero (5 buildings, score 0.20)

| # | name | lat, lon | hdg | L x W m | H m | roof | vis mean/max deg2 (vp) | description |
|---|---|---|---|---|---|---|---|---|
| 57 | Park Summit | 32.740576, -117.159921 | 90 | 63x31 (A 1920) | 77 | flat | 0.045/1.6 (31) | unnamed tall block (OSM), flat roof assumed; check real use |
| 58 | Vantage Pointe | 32.71849, -117.156264 | 90 | 35x28 (A 7090) | 128 | flat | 0.042/0.6 (28) | Cream condo tower, 128 m, Little Italy. |
| 61 | Union-Tribune Building | 32.718096, -117.158738 | 179 | 39x39 (A 1503) | 104 | flat | 0.038/0.9 (27) | Light concrete office/printing block, 104 m. |
| 63 | La Vita Little Italy | 32.72119, -117.166063 | 90 | 54x26 (A 1282) | 79 | flat | 0.035/3.8 (12) | unnamed tall block (OSM), flat roof assumed; check real use |
| 64 | unnamed (OSM) | 32.731699, -117.169394 | 71 | 60x32 (A 1713) | 46 | flat | 0.035/1.9 (8) | unnamed tall block (OSM), flat roof assumed; check real use |
