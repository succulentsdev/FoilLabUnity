# HDRP Water toggle (F12)

One key flips the drawn ocean between our own **WaterRealistic** shader (default) and **HDRP's Water System**
(lighting, refraction, shadows on water). Physics never changes: the boat always rides the C# wave core
(SeaField / SpectralOcean). Only the drawing of the sea changes.

Status: written and checked outside Unity only (stub compile of the C#, round-trip test of the graph patcher on a real
Shader Graph file). **Nothing here has been compiled or run in Unity yet.** The HLSL is untested.

## Using it
- **F12** in Play mode flips custom ↔ HDRP water. The choice is remembered (PlayerPrefs `FoilLab.HdrpOcean`).
- Inspector: `HdrpOceanSwitch` on the EnvironmentView object, box **Hdrp Water** (and **Triangle Size**, 15..100 m;
  smaller = finer mesh, slower).
- A short note appears bottom-left when it switches, or says why it couldn't (graph not built, water support off, no HDRP).
- Custom WaterRealistic stays the default. With the box off nothing in the old path runs differently.

## How it is built (no hand wiring)
- `Assets/FoilLab/Resources/FoilLabSeaWater.shadergraph` ships in the repo: HDRP 17.3's own `Water.shadergraph`, rewired in
  code (`FoilLabShaderGraphPatch`). On editor open `FoilLabHdrpWaterGraph` makes `Resources/FoilLabHdrpOcean.mat` from it and
  turns on `supportWater` in the HDRP asset; it copies HDRP's graph again only if the shipped one is missing or from an older
  patch. After an HDRP upgrade, **FoilLab > HDRP > HDRP Water > Build** makes a fresh copy from the package.
- If the material is missing, F12 makes one from the graph at runtime (HDRP's Water graphs need no material set-up).
- Dec 15 fix: the first version expected "Compute/Pack Water Vertex Data" nodes that the real 17.3 graph doesn't have, so the
  build failed and F12 said "no material". The patch is now checked against the real 17.3 graph file (every edge and slot),
  and the custom-function HLSL compiles (vertex and fragment) in glslang. Still not compiled in Unity.
- The patch swaps HDRP's simulated displacement and normals for two custom-function nodes in
  `Shaders/HdrpWater/FoilLabSeaWaterSG.hlsl`: `FoilLabSeaDisplacement` (vertex) and `FoilLabSeaNormal` (fragment).
  They read the same uniforms WaterRealistic reads (FFT textures or SeaField waves, wave-equation wake, bow ridge).
- At runtime `HdrpOceanSwitch` makes a `WaterSurface` (infinite ocean, HDRP's own bands at 0, our material), a global
  volume with `WaterRendering` on, hides the WaterRealistic renderers, and turns on Water/Refraction/Transparent frame
  settings on the main camera. Turning it off restores all of that. EnvironmentView feeds the wave uniforms to the
  HDRP material each frame (`OceanTwin`).

## Play-mode checklist
1. Open the editor; Console should log `[FoilLab] HDRP Water built: ...`. If it shows shader errors for FoilLabSeaWater, copy them to Claude.
2. Play, check the custom sea looks exactly as before.
3. Press F12: the sea switches; the boat should still sit on the drawn waves (no float or sink), wake and bow ridge visible.
4. Press F12 again: the custom sea comes back unchanged.
5. Note FPS both ways (F11 counter).

## What the HDRP path doesn't show yet
- Foam: crest white water, lace/cellular wake foam, wake-mask foam, FFT crest foam (`_FftFoam`). Separate foam/spray
  renderers (foam trails, spray, bow sheet, crest foam layer) still draw on top.
- Local hull fluid (`_FLLocalState`) close to the hull, wake bubbles and the turquoise subsurface trail.
- FoilLab planar reflections, our refraction/tint looks, WaterStyleControls styles, cat's-paws detail.
- Earth curvature, the legacy (non-Sea, non-FFT) spectrum, our shore flattening.
- HDRP caustics, foam and underwater are off (they would follow HDRP's own flat sim, not our sea).
- Water may show inside hulls (no water excluder yet).
- HDRP's CPU height query (`WaterSurface.ProjectPointOnWaterSurface`) won't match; nothing of ours uses it.

## Plan to feed those in
1. Foam: write our crest/wake foam into one texture and drive the graph's Foam / Smoothness inputs with a third
   custom-function node (same patcher, no hand wiring).
2. Hull water: HDRP Water Excluder meshes per boat class (from the hull waterlines already baked).
3. Local fluid + wake colour: sample `_FLLocalState` and the wake mask in the normal node, tint via the graph's
   scattering colour input.
4. Caustics/underwater: HDRP water decals or a custom pass fed from our normals, only if the look is worth the cost.
