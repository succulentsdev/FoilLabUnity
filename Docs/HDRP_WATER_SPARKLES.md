# Water sparkles (specular anti-aliasing)

Single white pixels flashed on dark water, mostly in the troughs near the boat. The ripple, capillary and wake slopes can swing the water normal a long way inside one pixel. A pixel that happened to land on the sun's exact mirror angle got the glint's full peak (the tight GGX lobe, up to the shoulder of about 5 pre-exposed units), and the next pixel got nothing.

## What changed

`FoilLab/WaterRealistic` now measures how much the final normal changes between neighbouring pixels (`ddx(N)`, `ddy(N)`) and adds that variance to the GGX width (Kaplanyan 2016, Tokuyoshi and Kaplanyan 2019). The added alpha² is capped at 0.18. It goes into:

- the sun glint lobe (`a2`), so a sub-pixel spike spreads over the pixels around it
- the sky probe's mip (`SampleProbe`), since in physical mode the probe holds the sun's own disc

Smooth water barely moves between pixels, so it keeps its crisp mirror and the broad glitter path stays. Fresnel, the planar mirror, foam and physics are unchanged.

New material property, declared in both `WaterRealistic.shader` and `Water.shader` (its UsePass needs the declaration): **Specular AA** (`_SpecularAA`, 0 to 2, default 1). 0 is the old look, for an A/B check.

## How the four usual fixes map onto Foil Lab

| Usual fix | In this project | Action |
|---|---|---|
| TAA with low sharpening | Off on purpose. `SkyWeatherController.FindCamera` switches TAA to SMAA because the custom water and foliage shaders write no motion vectors, so TAA ghosts the water and trees. SMAA can't filter sub-pixel sparkles. | Left as is. The shader-side specular AA does this job instead. |
| Lower water smoothness, calmer ripples | The HDRP Water Surface component isn't used. The equivalent is the glint width in `WaterRealistic`. | Done: specular AA above. `_SubPixelRough`, `_DistRough` and `_GlintSharpness` are untouched. |
| Wider sun angular diameter | The light is set to the real sun (0.53°) by `SkyWeatherController` every frame. The water's glint doesn't read the light's diameter; its lobe floor (alpha² 0.000022) already matches the real disc. | Left as is. Widening the light would only soften highlights on boats and buildings. |
| SSR and Bloom | SSR is off for opaque objects and never runs on the water (an unlit custom pass with its own planar mirror). Bloom threshold is 1.15 to 1.8 with intensity 0.085 to 0.15 (sky volume and map profiles). | Left as is. Not low enough to flare stray pixels. |

## Play-mode checklist

1. Pull: `git pull --rebase --autostash origin hdrp-migration`. Check the Console for shader errors on `FoilLab/WaterRealistic` and `FoilLab/Water`.
2. San Diego, low sun (Sun 7) and daylight (Sun 42), 15 kt. Look toward the sun from the cockpit and the chase camera.
3. Dark troughs near the boat: isolated white dots should be gone and should not shimmer while orbiting.
4. The sun's glitter path should still read as a broad, sparkling band.
5. A/B: select the water in Play mode and set **Specular AA** to 0 (old look), then back to 1. Try 2 if a few dots remain; lower it if the glitter path looks too soft.
6. Check the wake and bow wave: their highlights should soften, not vanish.
7. Recheck Coeur d'Alene (calm water should still mirror cleanly).

## Second pass: hidden ripple facets (Dec 14)

Grant's San Diego sunset shot still had white and pale pink-blue dots, also on the side away from the sun. Their colour is the sky's, not the sun's. From a low camera the ripple normal often tilts away from the viewer (N.V at or below 0). That facet sits behind its own crest and can't really be seen, but the shader still gave it Fresnel 1 (a full sky mirror) and a glint whose view term blows up as N.V goes to 0. Specular AA can't catch that, because the pixel isn't bright from a narrow lobe but from the Fresnel and visibility terms.

`WaterRealistic` now blends any pixel whose ripple normal faces away or edge-on (N.V below 0.15, or half the flat sea's N.V near the horizon) toward the reflection normal it already uses for the planar mirror (resolved waves plus a share of the ripples), then keeps N.V at 0.05 or more (less near the horizon, where the flat sea is edge-on itself). Pixels facing the camera are unchanged.

New material property, in both shaders: **Hidden ripple facets** (`_HiddenFacetFix`, 0 to 1, default 1). 0 is the previous look.

Tonemapping: ACES is already on in physical mode. `SkyWeatherController`'s runtime volume (priority 100) sets it, over the legacy FoilLabHDRPVolume's None. ACES rolls bright pixels off to white rather than clipping their colour, but it can't remove a pixel that is too bright to begin with.

### Extra Play-mode checks

1. Same San Diego sunset view, low chase camera. Dots on the dark side away from the sun should be gone.
2. Set **Hidden ripple facets** to 0 and back to 1 to compare. Then try **Specular AA** at 0 and 1 for the sun-side dots.
3. Far water near the horizon should still read as a bright sky sheen, not a dark band.

Not compiled or rendered in the cloud; checked by reading only.

## Third pass: folding crests (Dec 14, 8 PM)

Grant's top-down shot (Nacra on open water) still showed single cool-white pixels, about one per 4,000 pixels, with no sun in the reflection and the camera looking almost straight down. Hidden facets can't explain that, since from above every facet faces the camera.

The wave normal is `cross(B, T)` of the displaced surface, and its height component is the Jacobian. Where a choppy crest folds over itself (Jacobian at or below 0, the same spots that make whitecaps) the normal pointed down, and just short of the fold it lay nearly flat. Those pixels drew Fresnel 1 (a full sky mirror) and a broken glint. All three wave paths had it: the spectral ocean (`FL_FftShadeEx`, both the shading and the mirror normal), the Sea bands (`seaShade`) and the Gerstner fallback (`waveShade`).

`FL_FoldSafeNormal` in `Include/FoilLabFft.hlsl` now hands over to the slope normal `(-Sx, 1, -Sz)`, which always points up, as the Jacobian drops from 0.35 to 0.05. Above 0.35 the normal is exactly as before. A CPU check over 20,000 random choppy samples: normals with N.y under 0.2 went from 2,572 to 1, and none changed where the Jacobian is above 0.35.

New material property, in both shaders: **Folding crests** (`_FoldSafe`, 0 to 1, default 1). 0 is the previous look.

### Extra Play-mode checks

1. Top-down camera over open water in San Diego at 15 kt: the scattered single white pixels should be gone. Set **Folding crests** to 0 and back to 1 to compare.
2. Whitecaps should still appear on the same crests (the foam reads the Jacobian, which is unchanged).
3. The swell should keep its shape and crest highlights; only the folding tips change.

Not compiled or rendered in the cloud; checked by reading and the CPU sample only.
