# HDRP realism polish pass

A targeted pass on the five issues seen in the in-engine screenshots (clouds, black water, X-ray foils, the IMOCA
sail, wake and horizon). The sim core (`Assets/FoilLab/Sim`), the vertex wave displacement (so the < 2 cm CPU/GPU
waterline sync) and the parity-tested CPU halves (FoamTrails, FoilSpray, WakeFieldStepper) are untouched. No new assets.

Nothing here was compiled or rendered when it was written (no Unity in that environment). Run the EditMode tests,
`WaveProfileSyncTests` included, and look at each item below in Play mode.

## Root causes (Phase 0)

| Issue | Root cause |
|---|---|
| Airbrushed / cross-shaped clouds | The cloud map is the sim's thresholded fbm sampled at texel centres with no prefilter, so its fine octaves aliased into 80 m texel steps that HDRP's bilinear lookup drew as crosses and diamonds. 64 / 32 primary steps through a 1-2 km deck gave vertical banding; low density and erosion 0.8 let the sky through every cloud. |
| Black "oil slick" water | The HDRP colour buffer was R11G11B10, which has no alpha. The planar reflection capture clears to (0,0,0,0) and uses alpha as coverage, so with no alpha every texel read back as covered and the water mirrored a black sky out to 900-5000 m. No capillary band, and a small mirror distortion, so the boat mirrored crisply. |
| X-ray foils | Extinction was only colour absorption over clarity (green and blue ~0.03-0.05 per m), so a foil stayed visible through metres of water. |
| Plastic sail, "FOIL LAE" | BoatLit gave sails one smooth sheen (roughness from the bake, no weave). On the IMOCA main the lettering runs to u 0.86 of the chord and the sail number starts at the luff, with no margin at either edge. |
| Thin wake, horizon band | WaterRealistic used only the wake field's height (R) for displacement and ignored its foam (B) and bubbles (A), its slopes and the contact blobs. Intersection foam on a gently shelving far shore drew a bright line out to 1200 m. Bow spray particles did not exist (`BoatVfx` is not wired into any scene). |

## Changes

**Fix 1, clouds** (`Weather/SkyWeatherController.cs`)
- Cloud map 768 texels on High PC, 384 on Mid (was 512 / 256): 53 m and 107 m texels.
- Primary steps 96 / 48 (was 64 / 32), light steps 10 / 6 (was 8 / 4).
- Micro erosion on both tiers (scale 600 / 450, factor 0.6 / 0.45).
- Erosion factor 0.9 (was 0.8), multi scattering 0.65 (was 0.5), powder 0.4 (was 0.25).
- Density multiplier 0.3 + 0.55 x density (was 0.2 + 0.45 x density).

**Fix 2, water colour and reflections**
- `Assets/Settings/FoilLabHDRP.asset`: colour buffer R16G16B16A16 (48, was 74). Post-process buffer stays R11G11B10.
- `WaterRealistic.shader`: the planar mirror only replaces the sky where the capture holds something brighter than
  about 1.5-8 % of the sky (guards against any empty texel even if the buffer format is changed back).
- Capillary ripples: two fine normal bands that grow with the wind (none at 2 kt, full at 15 kt), more mirror
  distortion and blur with them, and a matching roughness term so the sky reflection widens with the wind.
- OpenOcean deep tint moved to cobalt (0.004, 0.03, 0.13).

**Fix 3, foil depth** (`WaterRealistic.shader`, `MapEnvironmentProfile.turbidity`)
- New `_Turbidity`: a grey extinction per metre added to the colour absorption, and to how fast the water colour
  takes over. Per map: Tahoe 0.25, Open Ocean 0.2, Garda 0.35, Coeur d'Alene 0.55, Sydney 0.7, San Diego 0.8,
  Auckland and R2AK 0.9, Newport 1.1, Kiel 1.2, Golden Gate 1.6, SF Bay 1.8, Hood River 1.9, Solent 2.0.

**Fix 4, sails** (`BoatLit.shader`, `ClassBoatView.cs`)
- `_Cloth` on sail materials: woven micro-relief (90 cycles per m, fades with distance), roughness floor 0.6 with
  variation, batten pockets on the tallest sail (5), soft creases, and backlit translucency from the sun.
- Lettering margin: the sail texture is drawn inside a 6 % inset at the luff and the leech (u scale and offset,
  edge texels clamped), so FOIL LAB now spans about 10-82 % of the chord.

**Fix 5, wake, contact, spray, horizon**
- `WaterRealistic.shader`: wake-field foam (B) with lace noise, aerated pale-turquoise water from bubbles (A), wake
  slopes in the normal, contact blobs when the wake field is off, a thin foam collar where hulls, struts and foils
  pierce the surface.
- Horizon band: intersection foam and the collar fade out between 80 and 400 m and at grazing angles; shore-break
  foam fades between 250 and 900 m.
- `WaterUniformDriver.cs`: bow spray from the bow-most wet hull point per side through the existing foil spray
  particles (same 10-24 kt speed ramp), scaled by bow depth and fading out as the boat flies. `BowSprayGain = 0`
  gives back the web build's spray exactly.

## Inspector values to sanity-check in Play mode

- **Water material (FoilLab/WaterRealistic):** `_Turbidity` (set per map at runtime), `_CapillaryStrength` 1,
  `_WakeFoam` 1.2, `_ContactFoam` 1. The water material must have the `_FL_WAKE` keyword on for wake foam.
- **Map profiles (Resources/MapProfiles):** `turbidity`. If foils vanish too soon, lower it; if they still read
  through clear water, raise it.
- **ClassBoatView:** `sailEdgeInset` 0.06 (raise to 0.08-0.1 if FOIL LAB still clips), `sailCloth`
  (90, 0.6, 0.25), `mainBattens` 5.
- **WaterUniformDriver.BowSprayGain** 0.5 (code field, not serialized).
- **SkyWeatherController quality tier:** High PC vs Mid. The first full cloud map rebake takes about 3 s on High.
- **HDRP asset colour buffer:** R16G16B16A16. This costs more memory bandwidth than R11G11B10; if it is too slow on
  Deck-class hardware, setting it back to 74 keeps the black mirror away through the shader's coverage guard, but very
  dark things in the reflection (a shaded shore) may then drop out of it.
