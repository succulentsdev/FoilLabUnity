# HDRP visual presets and shore views

Five whole-scene looks you can flip through in play mode, plus fixed camera views toward the shore in San Diego and
Coeur d'Alene so the looks can be compared from the same spots.

| Key | Does |
| --- | --- |
| F7 | Next look (the first press picks look 1) |
| Shift+F7 | Previous look |
| Ctrl+F7 | Back to the map's own look (saved palette, water style, day script, the profile's sky) |
| F10 | Next shore view for the current venue (San Diego or Coeur d'Alene) |
| Shift+F10 | Previous shore view |
| Ctrl+F10 | Camera back to the game rig |

The picked look is kept between runs (PlayerPrefs key `FoilLab.VisualPreset`); Ctrl+F7 clears it. A note at the top of
the screen names the look or view for a few seconds, and the same line goes to the Console.

Code: `Assets/FoilLab/Runtime/Presentation/Look/VisualPresets.cs` and `ShoreCameraBookmarks.cs`. Both install themselves
beside WeatherDriver on any map with a SimRunner (not the fantasy maps), into every loaded scene.

One existing file changed: `WeatherDriver.cs`. It installed the physical sky (WeatherDriver, SkyWeatherController and the
F3 panel) only on the first scene load of a run (`AfterSceneLoad`). Starting a race from the menu and restarting both load
the scene again, so in a race the physical sky was never there and every map fell back to the legacy look. It now also
installs on `SceneManager.sceneLoaded`, the same way FoilLabGame does. Expect races on maps whose profile has
`useSkyWeather` on to start in the physical sky now, as SkyWeatherController intended.

## The five looks

| # | Name | Path | What it should look like |
| --- | --- | --- | --- |
| 1 | Firewatch Golden | stylized, legacy shaders, palette `golden` | Burnt-orange sky glowing amber at the horizon, orange-gold water, hills and trees as deep rust silhouettes. Flat, poster-like. |
| 2 | Firewatch Morning | stylized, legacy shaders, palette `morning` | Soft steel-blue sky fading to cream at the horizon, teal water near and blue-grey far, olive-green trees, cool blue shadows. |
| 3 | Realistic Clear Midday | physical sky, weather Clear, sun about 58° up | Deep blue sky, crisp far shoreline, bright sun sparkle, water blue-green in the shallows and navy offshore. |
| 4 | Realistic Cumulus Afternoon | physical sky, Fair Cumulus, sun about 36° up (afternoon) | Puffy fair-weather cumulus, cloud shadows moving over the water and hills, more texture and contrast. |
| 5 | Realistic Golden Hour | physical sky, Fair Cumulus at 22% cover, sun about 6° up (evening) | Orange light raking the shore and buildings, long shadows, warm cloud undersides, a gold glitter path on the water. |

### What each look sets

Every look sets all of the state that decides the picture, so nothing left from the map, the F2 / F3 panels or HDRP's
default volume profile can leak in.

Stylized (1, 2):
- `SkyWeatherController.physical = false` (the legacy three.js pipeline), `EnvironmentView.Day = true`
- `FirewatchView.SetSky(palette)` and `SetWaterMode(true)` (firewatch water), water style `OriginalFoilLab`
- A runtime Volume at priority 200 that pins Exposure Fixed EV 0, Tonemapping None, Fog off and no HDRP sky, the same as
  `FoilLabHDRPVolume`. HDRP's default profile has Automatic exposure and ACES; if those reach the legacy shaders, which
  apply their own exposure and tone curve, the picture is tone-mapped twice and comes out washed out and grey. The
  priority 200 volume rules that out whatever the scene volume does.
- Film grain pinned to 0.

Realistic (3, 4, 5):
- `SkyWeatherController.physical = true` and its exposure compensation (0.5, 0.6 and 0.3 EV)
- The weather sim: weather kind and cover, then the time of day solved for the sun elevation on the venue's date (a date
  whose noon sun is too low moves to midsummer). The clock runs at real time, so the light holds for minutes while the
  clouds still drift. Fixed Clear and Fair Cumulus weather carry no marine layer or mist, unlike the Bay day script.
- Water style `Realistic_Tropical` if it was on `OriginalFoilLab` (F8 still cycles the realistic styles)
- The priority 200 volume leaves exposure, tonemapping, fog and sky to SkyWeatherController (priority 100) and adds a
  light grade: contrast +8 / +10 / +12, saturation +6 / +4 / +10, white balance -3 / +2 / +10, vignette 0.15 / 0.18 /
  0.25. Film grain pinned to 0.

A look is applied once when picked, and again when the venue or map profile is reconfigured (WeatherDriver resets the
clock and SkyWeatherController resets `physical` then). Between those, F2 / F3 / F8 changes are left alone, so you can
tweak from a look.

## Shore views

Positions are lat / lon through the venue's GeoFrame, so they land where the map draws those places. Heights are metres
above the water; the camera is lifted to 2 m over the terrain DEM if a spot turns out to be on land. Each view aims at a
point on the shore, at a height over the ground there.

San Diego Bay:
1. Downtown skyline from the bay, eye level (3 m)
2. Coronado Bridge from the ferry lane, low drone (25 m)
3. Shelter Island and Point Loma, high drone (120 m)
4. Point Loma cliffs from the channel, low (8 m)

Coeur d'Alene:
1. The resort and City Beach, eye level (3 m)
2. Tubbs Hill, low drone (25 m)
3. City shoreline, high drone (120 m)
4. River mouth and the west shore, low (8 m)

The coordinates are in `ShoreCameraBookmarks.cs` (`SanDiego`, `CoeurDAlene`); edit them there to move a view.

## Editor checklist (not run yet)

1. Open the HDRP project on `hdrp-migration` with this branch, let it compile, and check the Console is clean.
2. Play San Diego. Press F10 to view 1, then F7 five times, taking a screenshot at each look. Repeat at F10 views 2 to 4.
3. Same in Coeur d'Alene.
4. Looks 1 and 2: check the sky and water are not washed out or grey. If they still are, open the Volume debugger
   (Window > Analysis > Rendering Debugger > Volume) and see which volume sets Exposure and Tonemapping.
5. Looks 3 to 5: check the sun height reads right (high, mid, low) and that no fog slab sits on the water.
6. Ctrl+F7 and Ctrl+F10 should hand back the map's own look and the game camera.
7. If a shore view lands somewhere odd, or outside the area the map draws, adjust its lat / lon.
