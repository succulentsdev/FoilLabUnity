# FoilLab HDRP maritime rendering pass

## 1. Six trailer tells in impact order

SD is 2026-12-13 12-33-33.mkv. CDA is 2026-12-13 12-35-05.mkv. Both are 2560 ? 1440 screen recordings at approximately 30 fps. The CSVs cover every decoded frame. Visual review concentrated on the intervals below. Y and MAD are image-space brightness and mean absolute frame difference, including editor chrome, menus and movement. Band averages mix geometry and sky. These are display samples, unsuitable for recovering EV100, lux, linear radiance, GPU time or actual wave height.

1. **Reflections hold their silhouettes through chop.** SD 00:43.767?00:45.000 shows a bright wavering line across the left of the bay as the camera pulls out. At 00:51.000 the reflected sail remains legible almost to the bottom. CDA 00:27.000 shows inverted MAHANA lettering beneath the float. Small slopes should spread the reflected radiance over a range of directions. The planar path previously used only a quarter of the fine slope and a narrow filter. Its transition to the sky probe is a candidate for the line. A capture with planar disabled is needed to separate that seam from the reflected cloud edge.
2. **The clouds look solid.** At SD 00:18.000?00:18.767 the dark bottoms repeat behind the sail. At CDA 00:18.000 bright rims outline dark columns when the camera looks up. Long paths through dense droplets extinguish the direct beam. Abrupt column tops and weak internal fill give adjacent clouds the same apparent thickness. HDRP rejects samples above map alpha. Its density LUT also controls the noise threshold and occlusion. The weather field itself can stay intact.
3. **Water contact drops out.** SD 00:27.000 shows a concentrated stern patch. At 00:31.267 the red foil meets the water at a hard edge. CDA 00:27.000 shows little separation between hull and reflection. Partial sky occlusion should darken the contact region, while entrained air scatters the incident light over a wider angle. A quiet boat can legitimately have no prominent wake. These clips do not demonstrate a full-speed slam.
4. **Specular highlights merge into sheets.** Compare SD 00:18.000 and 00:30.000 as the camera moves away from the deck. The glitter alternates between a broad gold wash and isolated sharp marks. The single direct lobe and hard cutoff limited the distribution of reflected solar energy. A roughness-scaled grazing multiplier also changed how much sky reached the camera. No clear seabed or isolated breaking crest allows a direct absorption or transmission measurement here.
5. **Material response changes too little across the sail.** At SD 00:18.000 the diagonal scrim is prominent over broad brown panels. CDA 00:12.000?00:16.000 shows an even amber field between battens as the view moves onto the deck. Woven film should have a direction-dependent glancing response and optically thicker seams. Direct transmission must follow rigging visibility. The existing laminate branch already sampled shadows, while the fallback did not. The short glints on the deck fittings at CDA 00:16.000 are worth preserving. The footage cannot resolve wire roughness reliably.
6. **Shore detail collapses into a dark band during the orbit.** CDA 00:08.000?00:09.000 and SD 00:24.000?00:25.000 show nearly uniform tree or skyline shadows against the sunset. Long sightlines need in-scattered skylight, while near banks need damp ground and local contrast. The histogram also changes as dark sails replace bright sky. The video does not isolate automatic exposure from camera motion and manual look changes. Do not infer a measured exposure jump or temporal aliasing frequency from this recording.

## 2. Implementation and calibration

The archive contains the actual source at project-relative paths plus a unified patch against the pre-edit working files. The live project already contains the changes. On a matching pre-edit checkout use `git apply --check Maritime.patch` then `git apply Maritime.patch`. Preserve existing .meta files. Never apply both the patch and source replacements. All paths below are relative to Assets/FoilLab. No changes to FoilSim, BoatTuningPreset, wave generation, vertex displacement, wake state, particle random sequence or physics input.

### Water, surface contact and terrain

- Shaders/WaterRealistic.shader is consumed by Water.shader. FL_WaterF uses 0.02037 at normal incidence and converges to 1 at grazing in physical mode. The two FL_WaterLobe calls use correlated Smith visibility and GGX. Wind blends from 2 to 22 kt, broad weight 0.16?0.46, added broad alpha 0.048?0.153 in quadrature. Existing slope variance and footprint still suppress distant sparkles. The RGB highlight shoulder remains. This is an optical approximation without a finite solar disk integration.
- RGB transmittance is exp(?distance ? (absorption / clarity + turbidity)). Existing San Diego inputs are (1.7, 0.38, 0.22), 8, 0.80. Coeur d?Alene uses (1.6, 0.30, 0.22), 12, 0.55. Turbidity now also suppresses shallow saturation. The thin-crest term uses compression, height, view to sun and exp(?0.35 ? turbidity). Preserve the two map assets. The Realistic_Tropical style label selects the pass before MapEnvironmentController supplies venue values.
- Runtime/Presentation/EnvironmentView.cs binds _FLHullTrack in web XZ metres and through-water m/s, including lateral velocity. FL_KelvinAir weights the existing wake texture near a 19.47? half-angle with a 2.8 s half-life estimated from aft distance / speed. It fades in from 1.2?6 m/s. Existing wake history controls actual persistence and turns. This adds aeration where the field already exists. It cannot create missing hull emitters, reconstruct past headings or generate a new divergent wave train.
- Shore foam uses the interpolated sea depth with a 0?8 cm onset and the existing venue cut. The scene-depth collar and contact field darken body light by up to 18%. Shaders/TerrainGround.shader applies 18% diffuse darkening and roughness at most 0.32 at the waterline, tapering from ?0.18 to 0 m and +0.04 to +0.43 m. This is a mean-level wet band on terrain, independent of instantaneous run-up and separate seawall meshes.

### Physical sky and camera

Runtime/Presentation/Weather/SkyWeatherController.cs owns the live Volume. Avoid a competing global Volume. The sun uses 133100 lux at 1 AU above the atmosphere, divided by distance in AU squared and multiplied by look.sunMul. The source stays white with temperature mode disabled (D65 reference around 6500 K). Atmospheric extinction supplies the sunset color. The transmitted surface lux varies with weather. Keep the existing Rayleigh and Mie multipliers at 1 for the neutral reference. Rayleigh extinction is (5.8, 13.5, 33.1) ? 10?? per metre times venue air density with an 8000 m scale height. Mie density uses 1 ? exp(?AOD) and the current look. Fog subtracts sky extinction before computing mean free path. At neutral look and residual extinction 0.0001/m, San Diego uses 5556 m (1.8 multiplier) and CDA 10000 m (1.0 multiplier). Those are worked examples. See validation for sampled overrides.

- Manual volumetrics use shape 0.94 at scale 32, erosion 0.76 ? look multiplier at scale 172, density 0.22 + 0.47 ? active layer density, primary/light steps 36/4 high and 32/3 mid. Micro erosion is 0.46 at 600 high and 0.32 at 450 mid. History is 0.90 with ghost reduction. Cumulus fades over the upper 42?2% below the slab top. Under-cloud LUT occlusion channel rises from 0.64 to 1. No independent cloud animation offsets were added.
- ACES, histogram 45th?94th percentile, progressive speeds 2.5 dark to light and 1.5 light to dark by default. At 7? solar elevation constrain the 10?15.5 EV100 daylight range around the smoothed weather target (?1.5/+1 EV, minimum span 0.5). Bloom intensity 0.085, threshold 1.15, scatter 0.54. No screen-fixed droplets. A lens hit should be triggered by spray reaching the lens.

### Boat and spray

- Shaders/BoatLit.shader keeps BoatMaterialDetails laminate tint floor (0.06, 0.045, 0.03), transmission gain 0.60 and existing reinforcement masks. The fallback now samples directional and cloud visibility. The weave fades from 0.18 to 0.48 cycles/pixel. Shaders/BoatSail.shader keeps its deforming pass and cuts weave relief to 0.28 mm. Both use a directional sheen of 0.055 with exp2(?22 ? projected half-vector squared). The generic sail estimates direction from world up. Class cloth uses the model tow axis. This is thin-sheet shading, without a volumetric diffusion profile.
- Coated paint retains its authored dry smoothness (0.93 for capped white gelcoat, 0.95 for standard coated parts). Wet smoothness reaches 0.975. Film fades from +2 cm to max(12 cm, twice the material wet band) above mean water. Deck masking remains. Uncoated wires retain existing metal properties.
- Runtime/Presentation/FoilSpray.cs and FoamSprayView.cs already supply ballistic quads. Keep their emission logic. Desktop rate scale 400 ? sprayRate per second per source before contact and flight weights. Speed gate 10?24 kt, rudder factor 0.35, inherited velocity 62?92%, foil mist probability 12%, life 0.8?1.5 s and size 20?50 mm. Drops last 0.35?1.05 s at 4?12 mm. Burst mist uses 25%, 1?1.9 s, 30?80 mm. Shaders/FineSpray.shader applies straight-alpha multipliers 0.48 mist and 0.88 drops, extra radial feather over squared radius 0.42?1 and up to 26% more forward light with the existing cosine-power-8 phase. No second particle system or additional draw pass.

## 3. Trailer compositions

Full-frame 36 mm horizontal gate, 16:9. Azimuth is measured from the optical axis toward the sun, positive camera right. Use 7? sun elevation and no HUD. Keep 10% crop clearance around the rig.

| Shot | Lens | Height above mean water | Sun azimuth | Direction |
| --- | --- | --- | --- | --- |
| SD striped offshore monohull, 4 s | 70 mm | 1.1 m | +11? | Track parallel from the leeward quarter. Let the red foil cross the glitter during a smooth bear-away. Hold the mast on the right third with clear sky on the left for capsule text. |
| CDA MAHANA 28 trimaran, 5 s | 35 mm | 1.6 m | ?8? | Pace the windward float as the boat sheets in on a reach. Start with the sun hidden behind the mast and let it emerge through one sail panel against the forest. |
| SD cockpit to foil, 3 s | 24 mm | 2.2 m | +32? | Lock to the leeward rail, aim 20? forward of abeam and pitch down 9?. Accelerate through takeoff. Keep the foil tip, wake and an unobstructed horizon in frame. |


## Validation and remaining work

Unity 6000.3.30f1, DX12 RTX 3080, isolated project copy, high quality, 2560 ? 1440 camera target, 15 kt wind and nominal 7? sun. Both venue profiles loaded with physical sky and planar, refraction and wake keywords. No shader or C# errors reported in the capture runs. Unity Editor SearchDatabase logged an indexing exception during startup. All three runs exited 0. The original editor was open. The SD capture used imoca at 17.3 kt and the CDA capture used gitana17 at 0.3 kt as a trimaran proxy. Capture filenames use the tool's nominal time. These are test views, not matched replays. No visibility test has isolated a rigging shadow, an airborne slam, or a wet shoreline during wave run-up.

Values from the controller's active profile at sample 300 follow. Fog is supplemental to sky extinction. The large mean free paths are the residual-extinction floor in these weather states.

| Venue | Sun elevation at capture | Fog mean free path | Air RGB | Aerosol density / anisotropy | Cloud density |
| --- | --- | --- | --- | --- | --- |
| San Diego | 6.92? | 222222 m | 0.04534, 0.10237, 0.23264 | 0.19203 / 0.78 | 0.59422 |
| CDA | 6.83? | 400000 m | 0.04205, 0.09515, 0.21742 | 0.10312 / 0.72 | 0.52550 |

The temporary batch harness targeted Camera.main at 1440p and recorded HDRP ProfilingSampler.gpuElapsedTime for VolumetricClouds, VolumetricCloudsCombine, VolumetricCloudsShadow, VolumetricCloudMapGeneration and VolumetricCloudsAmbientProbe after 300 frames of warmup. The table sums these markers per sample and uses nearest-rank p95. Nested trace and upscale are excluded. This is an editor diagnostic across active cameras, subject to GPU scheduling and marker overlap. It cannot certify exclusive cloud cost or whole-frame rate.

| Capture | Frames | Median ms | p95 ms | Peak ms |
| --- | ---: | ---: | ---: | ---: |
| opticsSD2 | 180 | 0.85 | 12.06 | 14.77 |
| opticsLake2 | 180 | 4.37 | 22.77 | 24.92 |
| opticsLake3 | 180 | 7.78 | 23.27 | 26.43 |

SD2 and Lake2 are the delivered high settings. Lake3 was a rejected 32/3 trial with micro erosion off and 128 shadow resolution. It did not fix spikes. The 13.5 ms target remains unverified in a player and exceeded in lake editor samples. Profile a standalone build with one active GPU workload, compare cloud on/off at fixed pose and inspect the GPU timeline for overlapping cameras. Repeat at full speed with the trimaran, wide close-up of the foil, and a continuous orbit across the sun. Check cloud edge banding, temporal shimmer, reflection transitions and wake decay in the resulting moving footage before release.
