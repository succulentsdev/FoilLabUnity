# Fantasy bake tools (web build -> Unity)

These two scripts extend the bake tools that live in the web repo's `unity/tools/` (see `../../CLAUDE.md`: never run them inside `foil-lab-src`).
Run them from a scratch copy: `git archive` web `main`, overlay the old `unity/tools/` folder, then drop these two files over it.

- `extract_fantasy_glsl.mjs` - the fantasy shaders' GLSL (core.js / materials.js). `ULTRA` and `STYLIZED` are global shader keywords
  (`FA_ULTRA`, `FA_STYLIZED`), not per-material feature bits: a condition made of only them stays a preprocessor test, a mix with material
  features becomes `FA_U` / `FA_S` run-time tests. Convert with `glsl2hlsl.py` as `build_fantasy_shaders.sh` does and copy to `Shaders/Generated/`.
- `extract_fantasy_look.mjs` - per map `Data/Baked/fantasy/fantasy-<id>-look.json`: the Ultra and Stylized looks' resolved uniforms
  (`ultraOf` / `applyUltra` / `stylizedOf` / `applyStylized` / `applyWaterUltra`). `FantasyMapView` reads it (the `look` slot of the map list;
  `FoilLab > Fill Lake and Map Lists` fills it).

`node --import ./unity/tools/stub/register-terrain.mjs unity/tools/extract_fantasy_look.mjs [id]`

The Dreaming River (`dreaming-river`) has no bake of its own: `FantasyVoyage` / `FantasyMapViewVoyage` play the ten maps' bakes along the river.
