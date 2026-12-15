# Hull waterline bake

`bake_hull_waterlines.py` measures each boat model's hull and writes
`Assets/FoilLab/Runtime/Sim/HullWaterlines.Generated.cs`. The wake emitter (`FoilSim.Emitters.cs`) reads those tables, so the
wake, bow wave and local hull water push the water the model on screen displaces. Hydrostatics and handling keep the class's
section law in `BoatClasses.cs`; `HullWaterlineTests.ModelWaterlinesLeaveHandlingAlone` checks that the boat moves identically
with the tables on or off.

Classes: every class up to the IMOCA's length (Hobie 14 Turbo, ILCA, 49er, Hobie 16, Nacra 17, 18ft skiff, Persico 69F,
Corsair F27 and its ama, AC40, AC50, F50, IMOCA). Gitana 17, AC75, AC72 and J-Class have no table and keep the section law.

Run from the repo root after a model, its `waterlineY` in `Data/Baked/boat/glb-boats.json`, or the class list changes:

    git lfs pull --include "Assets/StreamingAssets/boats/*/model.glb,Assets/FoilLab/Data/Baked/boat/boat-hobie.bytes"
    python3 -I Tools/HullWaterlineBake/bake_hull_waterlines.py

Needs Python 3 and numpy.

Each table holds 25 stations along the hull and 16 heights from the keel up, in the class frame (keel line at y 0, the model
raised by its manifest `waterlineY`, as `GlbBoatView` places it). For each station it keeps the hull's lowest point, the
half-breadth at each height and the section area below it. Catamarans keep the starboard hull; the Corsair F27 also bakes
`Ama_Stbd`.

`KEEL_ON_LINE` (AC40, F50): these two manifests place the model with `waterlineY` 0, so on screen the hull sits 0.36 m and
0.28 m below the keel line. The bake measures them as if their keel were on the line, like every other class. Take a class
out of the set once its `waterlineY` is fixed, then rebake.

`HullWaterlines.Enabled = false` switches the tables off at runtime, for comparing against the old section law.
