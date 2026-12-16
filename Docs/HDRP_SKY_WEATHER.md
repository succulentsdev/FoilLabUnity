# HDRP sky, clouds and physical lighting

The sky, clouds, fog and lighting on the HDRP branch come from one pure C# weather sim and one controller that
writes it into HDRP every frame. Nothing here needs a paid asset or a scene edit: the system installs itself when a
`SimRunner` is in the scene (fantasy maps are skipped and keep their baked palettes).

## Layout

| Part | Where | What it does |
|---|---|---|
| Weather sim | `Assets/FoilLab/Runtime/Sim/Weather/` | Pure C# (no UnityEngine). Clock, sun and moon position, illuminance, air mass, cloud decks, squall front, wind aloft, presets. Ticks without allocating. |
| WeatherDriver | `Runtime/Presentation/Weather/WeatherDriver.cs` | Configures the sim for the venue (GeoFrame + map profile), ticks it, and under Realism physics only feeds gusts and veer to `FoilSim`. |
| SkyWeatherController | `Runtime/Presentation/Weather/SkyWeatherController.cs` | Builds a runtime Volume (PB sky, VolumetricClouds, CloudLayer, Fog, Exposure, ACES, IndirectLightingController) and two LocalVolumetricFog slabs, drives the sun and moon lights, bakes the cloud map, LUT, sky layer and cloud shadow, and sets the shader globals. |
| SkyWeatherPanel | `Runtime/Presentation/Weather/SkyWeatherPanel.cs` | F3 controls, drawn on the right while the debug HUD is open. |
| Shader bridge | `Shaders/Include/FoilLabHDRP.hlsl`, `FoilLabGlslCompat.hlsl` | Lets the custom water, boat and terrain shaders read HDRP exposure, the sky ambient and the cloud shadow. |
| Tests | `Tests/EditMode/EnvironmentTests/` | `SimWeatherTests` (31, pure C#) and `SkyWeatherControllerTests` (editor only). |

## Units

- Sun illuminance in lux: extraterrestrial 133 100 / (Earth–Sun distance)², with HDRP's PB sky doing the
  atmospheric extinction. Clear-sky noon at sea level lands near 100–120 klx.
- Moon in lux at the top of the atmosphere (about 0.1–0.3 lx at full moon), with phase and earthshine.
- Colour temperature in kelvin for the main light the custom shaders read.
- Exposure in EV100, eased over 1.5 s, clamped to −2.5…16, with +0.5 EV compensation by default.
- Distances in metres, wind in m/s in the sim (HDRP's VisualEnvironment wants km/h; the controller converts).

## How the wind moves the clouds

The sim's 10 m true wind goes through `WindAloft` (power-law profile with Ekman veer) to a wind at each deck height,
so higher decks move faster and turn right (northern hemisphere). Each deck keeps its own offset. The controller places
HDRP's cloud map with `CloudSystemState.HdrpCloudMapPlacement`, so every texel sits over the world point the sim holds
(tested in `HdrpCloudMapPlacementPutsEachTexelOverItsWorldPoint`). The cirrus and altocumulus decks go into a
CloudLayer lat-long baked around the camera with the same offsets (`SkyLayerMapFollowsTheDriftAndHdrpLatLong`).
Cloud shadows on the custom shaders come from the same field, so shadows line up with the clouds overhead.

## Physics coupling

Gusts and veer from squall fronts and cumulus downdraughts reach the boat only under **Realism** physics
(`FoilSim.WeatherGust` and `WeatherVeer`). Legacy physics is left bit-identical, so the web parity tests hold.
The F3 wind-direction scrub is Realism-only for the same reason.

## Presets

| Climate | Venues | Day cycle |
|---|---|---|
| Inland Lake | Coeur d'Alene, Tahoe, Garda, Hood River | morning mist, midday cumulus, afternoon squall chance, evening glow |
| Bay | SF Bay, Golden Gate, Sydney, R2AK | marine layer, afternoon clearing, salt haze |
| Open Ocean | Open Ocean template | trade cumulus, squall curtains, horizon haze |

Each map profile (`Resources/MapProfiles/*.asset`) now has a "Sky and weather" block: `useSkyWeather`, `climate`,
`utcOffsetHours` (−99 means work it out from longitude), `dayOfYear` (0 means midsummer), `startHour` and `elevationM`.

## F3 panel

Physical sky on or off, cloud shadows, time of day (00–24) with Pause / 1× / 60× / 600× / 3600×, weather
(Auto, Clear, Fair Cumulus, Overcast, Squall, Marine Fog), coverage and density (Auto or a slider), wind direction
±90° (Realism only), wind speed 0–30 kt, cloud gusts, quality tier, and a readout of sun and moon angles, lux and EV.

## Quality tiers

| | High PC | Mid PC / Steam Deck |
|---|---|---|
| Cloud map | 256² | 128² |
| Cloud shadow map | 128², 4 km | 96², 3 km |
| Sky layer | 256×64 | 128×32 |
| Cloud steps (primary / light) | 64 / 8, micro-erosion | 32 / 4 |
| Fog depth slices | 512 | 160 |
| CloudLayer resolution | 1024 | 512 |

The tier is picked at start (Steam Deck's "Custom GPU" / "Van Gogh", or under 3 GB VRAM, goes to Mid) and can be
changed in F3. Bakes are spread over frames (a few rows each frame), so there is no hitch when a bake finishes.

## Default sky: volumetric clouds and light shafts (Dec 15)

The Dec 14 HDRI change made the HDRI library the default sky and switched volumetric clouds off. They're back as the
default:

- **Volumetric clouds** use HDRP's own Simple presets (Quality mode on High, Performance on Mid), picked from the
  weather: squall → Stormy, overcast or marine fog → Overcast, a cumulus field → Cloudy, fair weather → Sparse. A new
  preset waits 8 s of steady weather so a threshold can't flicker. They drift in real time along the wind aloft (at most
  40 km/h); they aren't sped up with the clock. `cloudSource = WeatherSimMap` brings back the sim's own wind-coupled
  map, with the matching cloud shadows on the FoilLab water, boat and terrain shaders.
- **Volumetric lighting**: the volumetric fog keeps a thin sunlit haze (mean free path at most 16 km, up to 1.2 km, forward
  scattering 0.7), so the sun throws shafts past cloud edges, masts and the shore; HDRP's cloud shadows cut them. The
  froxel grid reaches 1.5 km on High and 800 m on Mid (same slice count, so the same cost spread further).
  `volumetricLighting` turns it off.
- **F2** cycles volumetric clouds → each HDRI sky → back to volumetric clouds.
- The planar mirror still skips volumetric clouds and volumetric fog (`HdrpCameraSetup.StripForCapture`), so the
  San Diego mirror saving holds.

Expected cost in the main view, 1080p: about 1–2 ms for the clouds on High (48 primary / 6 light steps) and 0.5–1 ms on
Mid (32 / 3); the fog pass was already running, so the light shafts add little. `Tests/PlayMode/CloudFrameTime`
measures clouds off vs on on the machine (Logs/cloudtime.txt).

## Known limits

- The custom water shader fogs with HDRP's height fog, not the volumetric fog buffer, so it doesn't show fog
  shafts on the water itself.
- The moon's bright-limb rotation ignores the parallactic angle, so its tilt can be off by up to a few tens of degrees.
- Unlit, display-referred passes (HUD, debug lines) aren't exposure-compensated, by design.
- Bloom's threshold was tuned for the web look; with physical exposure it may need a lower threshold or intensity.
- No extra reflection probe: the custom shaders read HDRP's sky cubemap and the planar mirror directly.

## Editor checklist (not run here: Unity isn't available in the build environment)

1. Open the project and check it compiles with no errors (new files under `Runtime/Sim/Weather`,
   `Runtime/Presentation/Weather` and `Tests/EditMode/EnvironmentTests`).
2. Run the EditMode tests: `SimWeatherTests` and `SkyWeatherControllerTests` (zero-allocation frame on both tiers).
3. Check Project Settings > Graphics > HDRP: Volumetrics and Volumetric Clouds are on in `FoilLabHDRP.asset`, and
   the camera's Frame Settings have Atmospheric Scattering, Volumetrics and Volumetric Clouds on.
4. Play each venue at noon, dusk and night (F3 time slider). Look for: water, boat and terrain neither blown out at
   noon nor crushed at night; a visible moon at night; stars and a dark sky after astronomical dusk.
5. Set Fair Cumulus at 600× and watch the cloud shadows on the water line up with the clouds overhead.
6. Look at the planar mirror (water reflection) at noon and dusk: its brightness should match the sky.
7. Switch to Mid tier (or run on Steam Deck) and check the frame time.
8. Turn physical sky off in F3: the web look should come back unchanged.
