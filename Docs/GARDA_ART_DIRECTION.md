# Lake Garda: art direction (2026-12-17)

Goal: from the boat, mid-lake, it should feel like the real Lake Garda. The towering pre-Alpine walls and Monte Baldo look real and high fidelity, but sit at 5-35 km so they frame the sailing instead of dominating it.

## Shot we are building
- **Spawn (revised 2026-12-17, Grant: 'the sheerest part of the cliffs'):** northern fjord, 45.8657 N, 10.8494 E, 1.1 km off the Monte Rocchetta / Ponale wall (about 1050 m of relief, compass ~300), picked from the DEM by exposed rock and relief. Frame bearing 100 (sim wind from 190, the Ora up the fjord); the boat starts heading west (compass 280) facing the wall, Riva ahead to starboard. Default start 10:00 so the morning sun is on the wall. The mid-lake framing below was the first brief; the mountains are now the main subject. A render-only wide ring (±22 km, 21.5 m) sharpens the walls beyond the mid ring.
- **Looking N/NE:** the lake narrows into the fjord toward Riva (about 32 km). Layered ridges get bluer and paler with distance. Monte Baldo (Punta Telegrafo 2218 m, about 15 km NE) forms a long, steep, forested wall with bare limestone bands and alpine meadow on its crest.
- **Looking W:** Monte Pizzocolo (1581 m, about 8 km) and the Gargnano / Tignale cliffs: steep limestone over dark holm-oak forest, villages at the waterline.
- **Looking S:** the basin opens wide; low morainic hills, Isola del Garda and the Manerba headland, Sirmione on the horizon. Low and soft, a deliberate contrast.

## Visual rules
1. Silhouettes and ridgelines must be accurate (real DEM, 25-40 m or finer on anything within 35 km).
2. Every mountain face shows gullies and ridges: per-pixel normal and curvature from the DEM, not 150 m facets.
3. Colour follows real altitude and slope zoning (lake surface 65 m a.s.l.):
   - 65-400 m: olive grey-green, terraces, villages (cream / ochre walls, terracotta roofs, campanili), cypress spikes.
   - 300-1400 m: dense dark broadleaf / holm oak / beech forest, darkest in gullies (curvature), slightly lighter on convex spurs.
   - Steep faces (> about 40°) at any height: pale grey-cream limestone with horizontal bedding and dark vertical water streaks (Limone, Tremosine, Baldo's west face).
   - Above about 1500-1700 m: alpine meadow (pale yellow-green), bare rock crest. No snow by default.
4. Aerial perspective does the "far enough": about 35-45 % veil at 15 km, about 70 % at 30 km, bluish-grey and warmer near the sun. Summits are clearer than the hazy bases (height fog). Never flat grey.
5. Water mid-lake is deep (Garda is about 350 m deep): dark blue-green, no visible bed.

## Work split (one owner per file set)
- **A, data bake** (Tools/VenueBake, Data/Baked/areas|terrain*garda*, GeoFrame garda origin, tests): venues.json `garda`, higher-res DEM levels for Garda, Garda palette, denser grids, macro textures, rebake, test goldens, offline preview renders.
- **B, ground shader and loader** (Shaders/TerrainGround.shader, the loader / SetTerrainLook in ShoreBoulders.cs's `SetTerrainLook` only): macro normal / curvature sampling, pre-Alpine look, spawn heading.
- **C, shore dressing** (ShoreBoulders.cs `Garda(...)` method, TownMesh and the Garda-only prop builders): towns, campanili, Isola del Garda, Torri castle, limonaie, hillside forest belt.
- **D, atmosphere** (MapProfileGenerator Garda entry + Resources/MapProfiles/Mediterranean_Garda.asset): haze / height fog for the 10-35 km range.

## Macro texture contract (A writes, B reads)
`Assets/FoilLab/Resources/TerrainMacro/garda-mid-macro.bytes` and `garda-far-macro.bytes` (TextAssets, so player builds ship them): RGBA8 PNG, same extent, size and pixel convention as that level's DEM (`<id>-mid|far.png.bytes`, pixel (i, j) centre = (-half + (i+.5)*px, -half + (j+.5)*px) geo m in the web frame, i along +x, j along +z).
- R, G: surface normal web-frame x and z components, encoded n*0.5+0.5 (y = sqrt(1-x²-z²)).
- B: curvature, 0.5 = planar, > 0.5 convex ridge, < 0.5 concave gully (normalised over about a 60-120 m kernel, clamped).
- A: sky-view ambient occlusion 0..1 (1 = open).
Water pixels: flat normal, B = 0.5, A = 1.

## Rock texture contract (F writes via Tools/VenueBake/bake_venue_rock.py, FoilLabTerrainMacro.hlsl reads)
`Resources/TerrainMacro/garda-mid-rock.bytes` and `garda-far-rock.bytes` (TextAssets, bound as `_FlRockMid` / `_FlRockFar` by TerrainMacro.cs; same extent, size, pixel convention and sampling as the macro maps). RGBA8 PNG:
- R: exposed-rock mask 0..1 (soft; the shader sharpens it). From DEM slope with tier ledges (altitude phase, period 35-95 m, gently dipping; ledge band ~10-24 % of a tier where the threshold rises ~10 deg) and wall-relaxation breaks, so tree-covered ledge stripes cross the walls. Bare crest above ~1700 m.
- G: scree / talus 0..1, deposited along the steepest descent from rock for ~90-310 m (longer under big walls), on 14-40 deg ground, patchy, suppressed on ledge bands.
- B: rock tone, 0 weathered grey .. 0.5 normal .. 1 fresh warm scar (scars ~3.5 % of rock, clustered, fall-line elongated, favoured on big walls).
- A: streak potential 0..1, log-scaled D8 flow accumulation on steep rock (the dark water streaks follow the fall line).
Water: all zero. The vertex colour (bake_venue_ground.py alpine_land) now carries only the vegetated base plus a soft weathered grey where rock covers most of a cell; steep pixels the texture does not call rock render as dark ledge forest.
