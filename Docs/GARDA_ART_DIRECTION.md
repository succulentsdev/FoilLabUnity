# Lake Garda: art direction (2026-12-17)

Goal: from the boat, mid-lake, it should feel like the real Lake Garda. The towering pre-Alpine walls and Monte Baldo look real and high fidelity, but sit at 5-35 km so they frame the sailing instead of dominating it.

## Shot we are building
- **Spawn:** open water mid-lake between Toscolano-Maderno (W) and Torri del Benaco (E), about 45.630 N, 10.655 E (move to the nearest point at least 1.5 km from every shore). The new geo origin is here, so spawn = origin. Frame bearing 100, so the sim wind blows from 190 (the Ora, up the lake); the boat starts on a beam reach heading east toward Monte Baldo.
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
