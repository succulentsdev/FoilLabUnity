# HDRP Water toggle (F12)

One key flips the drawn ocean between our own **WaterRealistic** shader (default) and **HDRP's Water System**
(lighting, refraction, shadows on water). Physics never changes: the boat always rides the C# wave core
(SeaField / SpectralOcean). Only the drawing of the sea changes.

Verified in Unity 6000.3.30f1 and HDRP 17.3 from the Hobie 16 helm in San Diego chop. The native renderer is experimental.

## Using it
- **F12** in Play mode flips custom â†” HDRP water. The choice is remembered (PlayerPrefs `FoilLab.HdrpOcean`).
- Inspector: `HdrpOceanSwitch` on the EnvironmentView object, box **Hdrp Water** (and **Triangle Size**, 15–100 pixels,
  smaller = finer mesh, slower).
- A short note appears bottom-left when it switches, or says why it couldn't (graph not built, water support off, no HDRP).
- Custom WaterRealistic stays the default. With the box off nothing in the old path runs differently.

## How it is built (no hand wiring)
- `Assets/FoilLab/Resources/FoilLabSeaWater.shadergraph` ships in the repo: HDRP 17.3's own `Water.shadergraph`, rewired in
  code (`FoilLabShaderGraphPatch`). On editor open `FoilLabHdrpWaterGraph` makes `Resources/FoilLabHdrpOcean.mat` from it and
  turns on `supportWater` in the HDRP asset; it copies HDRP's graph again only if the shipped one is missing or from an older
  patch. After an HDRP upgrade, **FoilLab > HDRP > HDRP Water > Build** makes a fresh copy from the package.
- If the material is missing or its water passes are unavailable, F12 checks the graph directly. The switch waits for the
  first wave uniform upload before hiding the custom mesh.
- Dec 15 fix: the first version expected "Compute/Pack Water Vertex Data" nodes that the real 17.3 graph doesn't have, so the
  build failed and F12 said "no material". The patch is now checked against the real 17.3 graph file (every edge and slot),
  and the generated graph compiles and renders in Unity.
- The patch supplies displacement, normals, foam, smoothness and subsurface scattering for two custom-function nodes in
  `Shaders/HdrpWater/FoilLabSeaWaterSG.hlsl`: `FoilLabSeaDisplacement` (vertex) and `FoilLabSeaNormal` (fragment).
  They read the same uniforms WaterRealistic reads (FFT textures or SeaField waves, wave-equation wake, bow ridge).
  The normal function also samples FoilLab's broken surface wake and submerged air from the wake field and trail mask.
- At runtime `HdrpOceanSwitch` makes a `WaterSurface` (infinite ocean, HDRP's own bands at 0, our material), a global
  volume with `WaterRendering` on, hides the WaterRealistic renderers, and turns on Water/Refraction/Transparent frame
  settings on the main camera. Turning it off restores all of that. EnvironmentView feeds the wave uniforms to the
  HDRP material each frame (`OceanTwin`).

## Play-mode checklist
1. Open the editor and check the Console for FoilLabSeaWater shader errors.
2. Play, check the custom sea looks exactly as before.
3. Press F12: the sea switches; the boat should still sit on the drawn waves (no float or sink), wake and bow ridge visible.
4. Press F12 again: the custom sea comes back unchanged.
5. Note FPS both ways (F11 counter).

## What the HDRP path doesn't show yet
- The custom surface's crest white water and FFT crest foam (`_FftFoam`). Existing separate spray and bow-sheet renderers still draw.
- Local hull fluid (`_FLLocalState`) close to the hull. Native lighting and refraction differ, including a sharply visible submerged rudder. The native refraction cap is 0.15 m, which removed a distant band and reduced duplicated hull details in the helm comparison.
- FoilLab planar reflections, our refraction/tint looks, WaterStyleControls styles, cat's-paws detail.
- Earth curvature, the legacy (non-Sea, non-FFT) spectrum, our shore flattening.
- HDRP's own simulated foam, caustics and underwater effects are disabled.
- Water may show inside hulls (no water excluder yet).
- HDRP's CPU height query (`WaterSurface.ProjectPointOnWaterSurface`) won't match; nothing of ours uses it.

## Remaining work
1. Transfer open-water crest foam.
2. Evaluate water exclusion at the hulls and a near-hull local fluid overlay.
3. Check reflections, distant water shading and displacement at eye level before changing the default renderer.
