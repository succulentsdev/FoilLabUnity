# HDRP visual presets and shore views

Thirteen realistic whole-scene looks you can flip through in play mode, plus fixed camera views toward the shore in San
Diego and Coeur d'Alene so the looks can be compared from the same spots. The two Firewatch (stylized) looks from the
first round were taken out on Dec 11; the map's own Firewatch look is still there on Ctrl+F7 where a map uses it.

| Key | Does |
| --- | --- |
| F7 | Next look (the first press picks look 1) |
| Shift+F7 | Previous look |
| Ctrl+F7 | Back to the map's own look (saved palette, water style, day script, the profile's sky) |
| F10 | Next shore view for the current venue (San Diego or Coeur d'Alene) |
| Shift+F10 | Previous shore view |
| Ctrl+F10 | Camera back to the game rig |

The picked look is kept between runs, by name (PlayerPrefs key `FoilLab.VisualLook`); Ctrl+F7 clears it. A note at the top of
the screen names the look or view for a few seconds, and the same line goes to the Console.

Code: `Assets/FoilLab/Runtime/Presentation/Look/VisualPresets.cs` and `ShoreCameraBookmarks.cs`. Both install themselves
beside WeatherDriver on any map with a SimRunner (not the fantasy maps), into every loaded scene.

One existing file changed: `WeatherDriver.cs`. It installed the physical sky (WeatherDriver, SkyWeatherController and the
F3 panel) only on the first scene load of a run (`AfterSceneLoad`). Starting a race from the menu and restarting both load
the scene again, so in a race the physical sky was never there and every map fell back to the legacy look. It now also
installs on `SceneManager.sceneLoaded`, the same way FoilLabGame does. Expect races on maps whose profile has
`useSkyWeather` on to start in the physical sky now, as SkyWeatherController intended.

## Fixes in this round (Dec 11)

**Clouds drawn over the sail.** The sail (`BoatSail.shader`), the hull, rig and class-boat sails (`BoatLit.shader`) and
the DEM hills (`TerrainGround.shader`) had only a ForwardOnly pass. HDRP builds its depth prepass and depth pyramid from
DepthOnly / DepthForwardOnly passes, and volumetric clouds, volumetric fog and the screen-space effects composite against
that, so to them the sail was sky. Each of the three now has a `DepthOnly` pass that puts the surface where the lit pass
draws it: the sail with the same camber and leech motion (moved into a shared `FL_SailDisplace`), the hills with the
same curvature drop. `Terrain.shader` already had one; it was the model.

**Blocky, smeared clouds** (`SkyWeatherController.cs`):
- Cloud map 512² on High PC (was 256²) and 256² on the other tiers (was 128²). The map holds one 40.96 km period, so a
  texel is now 80 m: a 1 km cumulus spans 12 texels, not 6, and HDRP's bilinear lookup no longer draws it as a diamond.
  Fewer rows per frame keep the CPU cost per frame as it was; a full rebake takes about 2 s.
- Shape noise scale 16 (was 5) and erosion scale 220 (was 107). HDRP tiles the shape noise every 100 km / scale. At 5
  the noise hardly changed across one of the sim's small cumulus, so each cloud came out as its map footprint pushed
  straight up, flat walls and a flat top. Micro-erosion (High PC) at scale 600.
- Temporal accumulation 0.85 / 0.9 (was 0.95 / 0.97), so the follow camera smears the clouds less.

These are the first knobs to turn if the clouds still look wrong: `shapeScale` and `erosionScale` in `BuildVolume`, and
`mapRes` and the accumulation factor in `BuildBakes`.

**Lighting.** Each look now sets a stronger grade (contrast up to +18, white balance and tint), and the hazy and
rain-washed looks set the fog's mean free path (2.5 km and 30 km; the sim's clear air is about 15 km), which gives the
far shore real depth. Bloom stays the scene volume's, since FirewatchView, the F2 panel and the map profiles each drive
the first Volume they find with a Bloom.

Not fixed: the boats, hills and buildings use hand-written shaders that don't read HDRP's sun shadow atlas, so they get
cloud shadows but no sun shadows (no shadow of the sail on the deck, of a building on the beach). That is the largest
remaining reason the light looks flat, and a bigger shader job of its own.

## The twenty looks

Every look uses SkyWeatherController's physical sky. Elevations are where the sun is set on the venue's date; a date
whose noon sun is too low moves to midsummer, and a sun higher than the venue's midsummer noon (High Summer Noon in Coeur
d'Alene, about 66°) stops at noon.

| # | Name | Weather | Sun | Exposure comp | Grade (contrast / sat / temp / tint / vignette) | Haze |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | Clear Midday | Clear | 58° afternoon | +0.4 | 12 / 8 / -3 / 0 / 0.15 | sim |
| 2 | Cumulus Afternoon | Fair Cumulus | 36° afternoon | +0.5 | 14 / 6 / 2 / 0 / 0.18 | sim |
| 3 | Golden Hour | Fair Cumulus, 22% cover | 6° evening | +0.3 | 14 / 12 / 12 / 0 / 0.25 | sim |
| 4 | Morning Glass | Clear | 18° morning | +0.4 | 10 / 4 / -6 / 0 / 0.15 | 9 km |
| 5 | Sunrise | Fair Cumulus, 10% cover | 2° morning | +0.2 | 12 / 14 / 8 / 4 / 0.3 | sim |
| 6 | Sunset Afterglow | Fair Cumulus, 30% cover | 1° evening | +0.1 | 10 / 16 / 14 / 3 / 0.3 | sim |
| 7 | High Summer Noon | Clear | 70° (or noon) | +0.2 | 16 / 10 / 0 / 0 / 0.12 | sim |
| 8 | Hazy Summer Afternoon | Clear | 42° afternoon | +0.4 | 6 / -6 / 6 / 0 / 0.15 | 2.5 km |
| 9 | Building Cumulus | Fair Cumulus, 55% cover, density 0.9 | 48° afternoon | +0.5 | 14 / 6 / 0 / 0 / 0.18 | sim |
| 10 | Overcast Grey | Overcast | 35° afternoon | +0.8 | 6 / -8 / -4 / 0 / 0.2 | sim |
| 11 | Squall Line | Squall | 30° afternoon | +0.7 | 18 / -4 / -6 / 0 / 0.3 | sim |
| 12 | Marine Layer Morning | Marine Fog | 12° morning | +0.7 | 4 / -10 / -5 / 0 / 0.2 | sim |
| 13 | Clearing After Rain | Fair Cumulus, 45% cover, density 0.8 | 22° afternoon | +0.4 | 16 / 12 / -2 / 0 / 0.2 | 30 km |
| 14 | Bright Overcast | Overcast | 50° afternoon | +1.0 | 10 / 2 / -2 / 0 / 0.15 | 14 km |
| 15 | Thin High Cloud | Fair Cumulus, 85% cover, density 0.3 | 40° afternoon | +0.7 | 10 / 2 / 1 / 0 / 0.15 | 11 km |
| 16 | Broken Cloud, Soft Light | Fair Cumulus, 72% cover, density 0.7 | 32° afternoon | +0.7 | 12 / 4 / 0 / 0 / 0.18 | 16 km |
| 17 | Coastal Daytime Haze | Fair Cumulus, 8% cover, aerosol x1.6 | 45° afternoon | +0.5 | 8 / -2 / -1 / 0 / 0.15 | 4.5 km |
| 18 | Hazy Coastal Sunset | Fair Cumulus, 20% cover, density 0.5, aerosol x1.7 | 5° afternoon | +0.3 | 8 / 2 / 6 / 0 / 0.22 | 6 km |
| 19 | Silver Afternoon | Overcast, 90% cover, density 0.55 | 16° afternoon | +0.9 | 12 / 0 / -3 / 0 / 0.2 | 12 km |
| 20 | June Gloom Burn-off | Fair Cumulus, 88% cover, density 0.4, aerosol x1.4 | 52° morning | +0.8 | 9 / 3 / -2 / 0 / 0.15 | 7 km |

### What each look sets

- `SkyWeatherController.physical = true` and its exposure compensation; `EnvironmentView.Day = true`
- The weather sim: weather kind, cover and density, then the time of day solved for the sun elevation. The clock runs at
  real time, so the light holds for minutes while the clouds still drift.
- Water style `Realistic_Tropical` if it was on `OriginalFoilLab` (F8 still cycles the realistic styles)
- A runtime Volume at priority 200: contrast, saturation, white balance (temperature, tint), vignette, film grain 0, and
  for looks 4, 8 and 13 the fog's mean free path. Exposure, tonemapping, sky and the rest of the fog stay with
  SkyWeatherController (priority 100).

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

1. Open the HDRP project on `hdrp-migration` with this branch, let it compile (shaders too), and check the Console is
   clean.
2. Coeur d'Alene, Follow camera, look 2 (Cumulus Afternoon): clouds must sit behind the sail and hull, and behind the
   hills. If they still draw over the sail, open Window > Analysis > Rendering Debugger > Rendering > Fullscreen Debug
   Mode "Depth Pyramid" and check the sail shows up there.
3. Look 9 (Building Cumulus): clouds should have broken, turreted tops rather than flat slabs. If they are too wispy or
   vanish, lower `erosionScale` (220) or `shapeScale` (16) in `SkyWeatherController.BuildVolume`; if still blocky, raise them.
4. Play San Diego. Press F10 to view 1, then F7 through all 13 looks, taking a screenshot at each. Repeat at F10 views 2 to 4.
5. Same in Coeur d'Alene.
6. Check the sun height reads right for each look and that no fog slab sits on the water outside look 12.
7. Watch the frame time on High PC as a new cloud map bakes after a look change (it now spreads over about 2 s).
8. Ctrl+F7 and Ctrl+F10 should hand back the map's own look and the game camera.
9. If a shore view lands somewhere odd, or outside the area the map draws, adjust its lat / lon.
