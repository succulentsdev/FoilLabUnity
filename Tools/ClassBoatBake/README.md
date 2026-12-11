# Class boat bakes (web build -> Unity)

`extract_class_boats.mjs` bakes the web build's `classBoats.js` procedural class models into
`Assets/FoilLab/Data/Baked/boat/class-<id>.bytes` (FLTB v2, read by `TerrainBake.cs` / `ClassBoatView`). It stands in for the web
repo's old `unity/tools/extract_class_boats.mjs`, which is no longer in either repo: run on `classBoats.js` / `constants.js` from
foil-lab `988008f` it gives back the Dec 9 bakes (every mesh, node, track and tau; material colours agree to the last float digit).

Run it from a scratch folder, never inside the web checkout:

    mkdir -p bake/web && cd bake && npm i three@0.160.0 @napi-rs/canvas
    git -C <foil-lab> show main:classBoats.js > web/classBoats.js; git -C <foil-lab> show main:constants.js > web/constants.js
    node extract_class_boats.mjs web out            # all fifteen classes, or name ids after `out`
    for f in out/class-*.bytes; do id=${f#out/class-}; id=${id%.bytes}; python3 golden_class_bake.py $f $id > Golden/ClassBake-$id.txt; done

Copy `out/class-*.bytes` over `Assets/FoilLab/Data/Baked/boat/` (keep the `.meta` files: `ClassBoatBakesWiredTests` looks the GUIDs
up in the scene) and the goldens over `Assets/FoilLab/Tests/EditMode/Golden/` (`TerrainParityTests.ClassBakeReadsAsWritten`).

- Sail cloth: `sailMat`'s canvases are drawn with `@napi-rs/canvas` and baked as 512x1024 sRGB RGBA textures (row 0 = v 0). A
  two-sided sail becomes a front and a back mesh entry (`"face": 0 / 1`); `"swapAt"` is the sail node's z-scale sign on which the
  two faces trade maps so the lettering reads right from either side (`ClassBoatView.SetTack`, like `classBoats.js` `setTack`).
  Fonts come from the machine that bakes: Arial falls back to a metric match (Liberation Sans) and the AC40's brush script to
  whatever cursive font is installed. `NO_CANVAS=1` bakes flat-colour sails.
- Crew are posed with the crew lever held at 0.6 m and the side smoothing `tau` is the Dec 9 bakes' measured value per class
  (classBoats.js has not changed either since); `LEVER=class` and `TAU_JSON=<file>` override them.
- Only visible meshes are baked, so `createClassBoats`' hidden non-helm crew stay out.
