# San Diego Bay hero coverage map

Source: the FINAL installed Assets/StreamingAssets/baked/landmarks/sandiego-heroes.bytes (255 heroes, 283,779 tris, includes hero_K_last6). Module attribution by name (prior merge tags + hero_K names).

## Hero slots and triangles
- **255 heroes** (u8 limit 255: **0 slots left**), **283,779 tris**. Earlier heroes (blue): 97 / 135,189 tris; new hero_A..K (orange): 158 / 148,590 tris. No tri cap for San Diego.

| module | heroes | tris |
|---|---|---|
| hero_A_b01_b08.py | 12 | 21,771 |
| hero_B_b03_b10.py | 12 | 10,475 |
| hero_D_b02_b05.py | 14 | 17,192 |
| hero_D_b04_b07.py | 15 | 14,155 |
| hero_E_b06_b09.py | 8 | 7,732 |
| hero_F_harbor.py | 16 | 13,149 |
| hero_G_coronado.py | 15 | 15,842 |
| hero_H_south.py | 15 | 10,960 |
| hero_I_embarcadero.py | 18 | 15,069 |
| hero_J_backdrop.py | 27 | 13,486 |
| hero_K_last6.py | 6 | 8,759 |
| (base script) | 15 | 43,825 |
| other earlier modules (barrio_logan, condo_cluster, coronado_*, county_admin, downtown_infill, harbor_island, hilton_bayfront, intercontinental, navbase_sd, north_island*, omni, point_loma*, south_bay_shore, wyndham) | 82 | 91,364 |

## Coverage of buildings >= 45 m (OSM FLSK footprints >=100 m2)
Covered = centroid in a hero keep-out (or >=20% overlap) or a hero anchor within 30 m. Water-visible = roof seen from >=8 of 150 bay viewpoints (>=150 m from shore), mean score >=0.03. 'Before' = the earlier 97-hero bake.

| set | n | before | now |
|---|---|---|---|
| bay-wide water-visible | 108 | 44 (41%) | **108 (100%)** |
| downtown water-visible | 87 | 31 (36%) | **87 (100%)** |
| bay-wide all >=45 m (incl. inland) | 192 | 46 (24%) | 143 (74%) |
| downtown all >=45 m | 160 | 33 (21%) | 117 (73%) |

Strict check (hero at least 55% of building height) also gives 108/108 water-visible. 49 buildings >=45 m remain uncovered, none water-visible.

## Top 10 uncovered >=45 m buildings (by visibility score; none pass the water-visible threshold)
| # | name (OSM) | H m | area m2 | lat, lon | water-visible | viewpoints |
|---|---|---|---|---|---|---|
| 1 | ? | 52 | 2387 | 32.70809, -117.15508 | no | 1/150 |
| 2 | Icon Condominiums | 55 | 1154 | 32.70891, -117.15597 | no | 6/150 |
| 3 | ? | 47 | 1850 | 32.72466, -117.16417 | no | 4/150 |
| 4 | Fifth Ave Financial Center | 47 | 2928 | 32.73207, -117.16076 | no | 4/150 |
| 5 | Omni San Diego Hotel (OSM footprint) | 50 | 694 | 32.70707, -117.15860 | no | 4/150 |
| 6 | Tenth Avenue Arts Center | 63 | 1715 | 32.71529, -117.15627 | no | 5/150 |
| 7 | Alma San Diego (Tribute Portfolio) | 77 | 937 | 32.71624, -117.15988 | no | 7/150 |
| 8 | Smart Corner Residential Tower | 70 | 1508 | 32.71645, -117.15409 | no | 11/150 |
| 9 | Vantage Pointe Condominium | 90 | 487 | 32.71802, -117.15625 | no | 13/150 |
| 10 | San Diego Lions Manor | 52 | 946 | 32.71179, -117.16161 | no | 3/150 |

West (Broadway tower) and Neyensch Printers, the two previously uncovered water-visible items, are now covered by hero_K.

## Files
- map_downtown.png, map_bay.png: plan maps (blue = previous heroes, orange = new hero_A..K, dark green = uncovered >=45 m labeled, light green = uncovered >=15 m or >=1200 m2)
- skyline_bay_NE.png: bay camera 32.70778,-117.17832 h=2 m hdg 56 hfov 75 (blue heroes, green uncovered boxes)
- skyline_coronado_NE.png: Coronado-side camera 32.7035,-117.1775 hdg 45
- heroes.csv: every hero with module, lat/lon, heading, keep-out, tris, height