// VisualPresets.cs — twenty-two realistic whole-scene looks for the HDRP build, switched with F7 in play mode. Every look runs
// on SkyWeatherController's physical sky (HDRP physically based sky, volumetric clouds, fog, lux sun, EV exposure, ACES):
//    1 Clear Midday           6 Sunset Afterglow        11 Squall Line             16 Broken Cloud, Soft Light
//    2 Cumulus Afternoon      7 High Summer Noon        12 Marine Layer Morning    17 Coastal Daytime Haze
//    3 Golden Hour            8 Hazy Summer Afternoon   13 Clearing After Rain     18 Hazy Coastal Sunset
//    4 Morning Glass          9 Building Cumulus        14 Bright Overcast         19 Silver Afternoon
//    5 Sunrise               10 Overcast Grey           15 Thin High Cloud         20 June Gloom Burn-off
//   21 Blue Hour Dusk        22 City Night
//   San Diego skyline sunsets (Shift+F7 cycles them), graded for the skyline run: the camera looks southeast down the bay at
//   downtown (northeast) and the Coronado Bridge, so they are dated mid-December, when the sun sets in the WSW right behind the
//   lens: it lights the towers face-on and the anti-twilight arch (pink Belt of Venus over the blue earth shadow) rises over the city.
//   23 Skyline Gold          24 Belt of Venus          25 Fire Sky                26 Amber Haze              27 Violet Twilight
// F7 toggles the two shipped skies (Combos: volumetric Golden Hour / HDRI 5/12 + Coastal Daytime Haze), Ctrl+F7 back to the map's own look. The pick is kept between runs (PlayerPrefs, by name).
//
// Each look sets every piece of state that decides the picture, so nothing left over from the map or the F2 / F3 / F8 panels
// leaks in:
//   * SkyWeatherController.physical (on) and its exposure compensation
//   * the weather sim: weather kind, cloud cover and density, date and time of day (solved for the sun elevation), clock at
//     real time so the clouds keep drifting
//   * EnvironmentView day, and the realistic water pass if the map was on the original FoilLab water
//   * a runtime HDRP Volume at priority 200 over SkyWeatherController's (100): a grade (contrast, saturation, white balance,
//     vignette), film grain pinned to 0, and for the hazy and rain-washed looks the fog's mean free path. Exposure,
//     tonemapping, sky and the rest of the fog stay SkyWeatherController's; bloom stays the scene volume's (it has no Bloom
//     here, because FirewatchView, the F2 panel and the map profiles each drive the first Volume they find with one).
// A look is applied once when picked, and again whenever the venue or map profile is reconfigured (WeatherDriver resets
// the clock and SkyWeatherController resets `physical` then). Between those, F2 / F3 / F8 changes are left alone.
// Installed beside WeatherDriver (any map with a SimRunner, not the fantasy maps), into every loaded scene.
using FoilLab.Sim.Weather;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    [DefaultExecutionOrder(410)]   // LateUpdate after SkyWeatherController (400) and MapEnvironmentController (300)
    public sealed class VisualPresets : MonoBehaviour
    {
        public sealed class Look
        {
            public string Name, Blurb;
            public WeatherKind Weather;
            public double Coverage = -1;          // -1 = the weather preset's own cover
            public double Density = -1;           // -1 = the weather preset's own cloud density
            public double SunElevationDeg;
            public bool Morning;                  // solve the time on the morning side of solar noon (else the afternoon)
            public float ExposureComp;            // SkyWeatherController.exposureCompensation (EV; higher = brighter)
            public float Contrast, Saturation, Temperature, Tint, Vignette;
            // Colour grade beyond ColorAdjustments / WhiteBalance. Every default is neutral, so a look that sets none of these is unchanged.
            public Color ShadowTint = Color.gray, HighlightTint = Color.gray;   // SplitToning (grey = no tint)
            public float SplitBalance;                                         // SplitToning balance, -100 (shadows) .. +100 (highlights)
            public Color LiftTint = Color.white, GammaTint = Color.white, GainTint = Color.white;   // LiftGammaGain (white = no change)
            public float AerosolMul = 1f;         // the sky's aerosol density scale (< 1: cleaner air, a crisper horizon)
            public float AnisotropyCap = 0.95f;   // ceiling on the haze's forward scattering: lower shrinks the milky glow round the sun
            public float HazeM;                   // > 0: the fog's mean free path in metres (2500 thick haze, 30000 rain-washed); 0 = the sim's
            public int DayOfYear;                 // > 0: the date (it sets the sun's azimuth); 0 = the clock's own
            public double TimeScale = 1.0;        // the sim clock while the look is up: < 1 holds a sunset's light for longer (and slows the cloud drift)
        }

        // the San Diego skyline sunsets (see the header), cycled by Shift+F7
        public static readonly string[] Sunsets = { "Skyline Gold", "Belt of Venus", "Fire Sky", "Amber Haze", "Violet Twilight" };
        const int SkylineDay = 350;   // 16 December: sunset azimuth ~241 deg, so the anti-solar point (~61 deg) stands over downtown

        public static readonly Look[] Looks =
        {
            new Look { Name = "Clear Midday", Weather = WeatherKind.FairCumulus, Coverage = 0.12, SunElevationDeg = 58, ExposureComp = 0.4f,
                Contrast = 12, Saturation = 8, Temperature = -3, Vignette = 0.15f,
                ShadowTint = new Color(0.42f, 0.50f, 0.62f), HighlightTint = new Color(0.55f, 0.53f, 0.50f), SplitBalance = 0,
                GainTint = new Color(1f, 0.99f, 0.97f),
                Blurb = "High sun, deep blue sky with a few small volumetric cumulus, crisp far shore, bright sparkle on the water." },
            new Look { Name = "Cumulus Afternoon", Weather = WeatherKind.FairCumulus, SunElevationDeg = 36, ExposureComp = 0.5f,
                AerosolMul = 0.8f, AnisotropyCap = 0.62f,   // was a milky band on the sun's side of the horizon (aerosol g 0.72, fog g 0.72)
                Contrast = 14, Saturation = 6, Temperature = 2, Vignette = 0.18f,
                ShadowTint = new Color(0.44f, 0.50f, 0.60f), HighlightTint = new Color(0.57f, 0.53f, 0.47f), SplitBalance = 10,
                GainTint = new Color(1f, 0.98f, 0.95f),
                Blurb = "Fair-weather cumulus, cloud shadows sliding over the water and hills, afternoon sun." },
            new Look { Name = "Golden Hour", Weather = WeatherKind.FairCumulus, Coverage = 0.22, SunElevationDeg = 6, ExposureComp = 0.3f,
                Contrast = 14, Saturation = 12, Temperature = 12, Vignette = 0.25f,
                ShadowTint = new Color(0.34f, 0.44f, 0.62f), HighlightTint = new Color(0.78f, 0.55f, 0.30f), SplitBalance = 15,
                LiftTint = new Color(0.94f, 0.97f, 1f), GammaTint = new Color(1f, 0.99f, 0.97f), GainTint = new Color(1f, 0.92f, 0.80f),
                Blurb = "Low evening sun, orange light on the shore, long shadows, a gold path on the water." },
            new Look { Name = "Morning Glass", Weather = WeatherKind.Clear, SunElevationDeg = 18, Morning = true, ExposureComp = 0.4f,
                Contrast = 10, Saturation = 4, Temperature = -6, Vignette = 0.15f, HazeM = 9000,
                ShadowTint = new Color(0.38f, 0.48f, 0.66f), HighlightTint = new Color(0.50f, 0.55f, 0.60f), SplitBalance = -20,
                GainTint = new Color(0.96f, 0.98f, 1f),
                Blurb = "Cool, still morning: soft blue light, a little haze over the far shore, the sun low in the east." },
            new Look { Name = "Sunrise", Weather = WeatherKind.FairCumulus, Coverage = 0.1, SunElevationDeg = 2, Morning = true, ExposureComp = 0.2f,
                Contrast = 12, Saturation = 14, Temperature = 8, Tint = 4, Vignette = 0.3f,
                ShadowTint = new Color(0.45f, 0.40f, 0.62f), HighlightTint = new Color(0.80f, 0.58f, 0.45f), SplitBalance = 10,
                LiftTint = new Color(0.97f, 0.95f, 1f), GainTint = new Color(1f, 0.92f, 0.86f),
                Blurb = "The sun just up: pink and gold sky, a few lit clouds, a bright road of light across the water." },
            new Look { Name = "Sunset Afterglow", Weather = WeatherKind.FairCumulus, Coverage = 0.3, SunElevationDeg = 1, ExposureComp = 0.1f,
                Contrast = 10, Saturation = 16, Temperature = 14, Tint = 3, Vignette = 0.3f,
                ShadowTint = new Color(0.50f, 0.36f, 0.58f), HighlightTint = new Color(0.84f, 0.48f, 0.28f), SplitBalance = 20,
                LiftTint = new Color(0.97f, 0.94f, 1f), GainTint = new Color(1f, 0.87f, 0.78f),
                Blurb = "Sun on the horizon, cloud undersides glowing orange, warm dim light on the boats." },
            new Look { Name = "High Summer Noon", Weather = WeatherKind.FairCumulus, Coverage = 0.1, SunElevationDeg = 70, ExposureComp = 0.2f,
                Contrast = 16, Saturation = 10, Temperature = 0, Vignette = 0.12f,
                ShadowTint = new Color(0.46f, 0.49f, 0.55f), HighlightTint = new Color(0.55f, 0.54f, 0.50f), SplitBalance = 0,
                Blurb = "Midsummer sun almost overhead, hard bright light, short shadows, glare on the water." },
            new Look { Name = "Hazy Summer Afternoon", Weather = WeatherKind.FairCumulus, Coverage = 0.14, SunElevationDeg = 42, ExposureComp = 0.4f,
                Contrast = 6, Saturation = -6, Temperature = 6, Vignette = 0.15f, HazeM = 2500,
                ShadowTint = new Color(0.55f, 0.50f, 0.45f), HighlightTint = new Color(0.66f, 0.60f, 0.46f), SplitBalance = 10,
                LiftTint = new Color(1f, 0.98f, 0.94f), GainTint = new Color(1f, 0.97f, 0.90f),
                Blurb = "Warm, milky air: the far hills fade into haze, soft shadows, a pale sky near the horizon." },
            new Look { Name = "Building Cumulus", Weather = WeatherKind.FairCumulus, Coverage = 0.55, Density = 0.9, SunElevationDeg = 48, ExposureComp = 0.5f,
                Contrast = 14, Saturation = 6, Temperature = 0, Vignette = 0.18f,
                ShadowTint = new Color(0.38f, 0.45f, 0.58f), HighlightTint = new Color(0.55f, 0.53f, 0.50f), SplitBalance = -5,
                Blurb = "Big piled-up cumulus with dark bases, patches of sun and shade racing over the water." },
            new Look { Name = "Overcast Grey", Weather = WeatherKind.Overcast, SunElevationDeg = 35, ExposureComp = 0.8f,
                Contrast = 6, Saturation = -8, Temperature = -4, Vignette = 0.2f,
                ShadowTint = new Color(0.45f, 0.50f, 0.55f), HighlightTint = new Color(0.52f, 0.52f, 0.52f), SplitBalance = -10,
                GainTint = new Color(0.97f, 0.98f, 1f),
                Blurb = "Full grey cloud deck, flat soft light, steel-coloured water." },
            new Look { Name = "Squall Line", Weather = WeatherKind.Squall, SunElevationDeg = 30, ExposureComp = 0.7f,
                Contrast = 18, Saturation = -4, Temperature = -6, Vignette = 0.3f,
                ShadowTint = new Color(0.36f, 0.50f, 0.45f), HighlightTint = new Color(0.50f, 0.55f, 0.42f), SplitBalance = -10,
                GammaTint = new Color(0.96f, 1f, 0.97f), GainTint = new Color(0.93f, 1f, 0.95f),
                Blurb = "A dark storm front with rain shafts, gusty water and the last sun breaking through behind it." },
            new Look { Name = "Marine Layer Morning", Weather = WeatherKind.MarineFog, SunElevationDeg = 12, Morning = true, ExposureComp = 0.7f,
                Contrast = 4, Saturation = -10, Temperature = -5, Vignette = 0.2f,
                ShadowTint = new Color(0.46f, 0.52f, 0.56f), HighlightTint = new Color(0.53f, 0.55f, 0.58f), SplitBalance = -20,
                LiftTint = new Color(0.97f, 0.99f, 1f),
                Blurb = "Low sea fog over the water, the shore fading in and out, a pale sun through the grey." },
            new Look { Name = "Clearing After Rain", Weather = WeatherKind.FairCumulus, Coverage = 0.45, Density = 0.8, SunElevationDeg = 22, ExposureComp = 0.4f,
                Contrast = 16, Saturation = 12, Temperature = -2, Vignette = 0.2f, HazeM = 30000,
                ShadowTint = new Color(0.35f, 0.50f, 0.60f), HighlightTint = new Color(0.60f, 0.58f, 0.46f), SplitBalance = 5,
                GainTint = new Color(0.98f, 1f, 0.96f),
                Blurb = "Rain-washed air, every hill sharp, bright clouds breaking up, deep colours on the water." },

            // ---- soft-light looks: cloud or haze diffuses the sun, so the water shows sky gradients instead of a hard glare
            new Look { Name = "Bright Overcast", Weather = WeatherKind.Overcast, SunElevationDeg = 50, ExposureComp = 1.0f,
                AnisotropyCap = 0.7f, HazeM = 14000,
                Contrast = 10, Saturation = 2, Temperature = -2, Vignette = 0.15f,
                ShadowTint = new Color(0.44f, 0.50f, 0.56f), HighlightTint = new Color(0.53f, 0.53f, 0.52f), SplitBalance = -5,
                GainTint = new Color(0.99f, 1f, 1f),
                Blurb = "A high, bright cloud deck: shadowless soft light, silver-white sky mirrored in the water, true colours on the boats." },
            new Look { Name = "Thin High Cloud", Weather = WeatherKind.FairCumulus, Coverage = 0.85, Density = 0.3, SunElevationDeg = 40, ExposureComp = 0.7f,
                AerosolMul = 1.2f, AnisotropyCap = 0.75f, HazeM = 11000,
                Contrast = 10, Saturation = 2, Temperature = 1, Vignette = 0.15f,
                ShadowTint = new Color(0.45f, 0.50f, 0.57f), HighlightTint = new Color(0.55f, 0.54f, 0.51f), SplitBalance = 0,
                Blurb = "A veil of thin cloud over the whole sky: the sun a soft disc, faint shadows, a pearly sheen across the water." },
            new Look { Name = "Broken Cloud, Soft Light", Weather = WeatherKind.FairCumulus, Coverage = 0.72, Density = 0.7, SunElevationDeg = 32, ExposureComp = 0.7f,
                AnisotropyCap = 0.7f, HazeM = 11000,   // light coastal distance haze
                Contrast = 12, Saturation = 4, Temperature = -4, Vignette = 0.18f,
                ShadowTint = new Color(0.42f, 0.49f, 0.58f), HighlightTint = new Color(0.55f, 0.54f, 0.50f), SplitBalance = -5,
                Blurb = "Mostly cloudy with gaps: light shifting on the water, grey-blue swell with bright patches where the sun breaks through." },
            new Look { Name = "Coastal Daytime Haze", Weather = WeatherKind.FairCumulus, Coverage = 0.08, SunElevationDeg = 45, ExposureComp = 0.5f,
                AerosolMul = 1.6f, AnisotropyCap = 0.7f, HazeM = 4500,
                Contrast = 8, Saturation = -2, Temperature = -1, Vignette = 0.15f,
                ShadowTint = new Color(0.46f, 0.51f, 0.57f), HighlightTint = new Color(0.56f, 0.56f, 0.54f), SplitBalance = -5,
                LiftTint = new Color(0.98f, 0.99f, 1f),
                Blurb = "Bright sea haze: a pale blue-white band on the horizon, the far headlands fading out, soft sun on the water." },
            new Look { Name = "Hazy Coastal Sunset", Weather = WeatherKind.FairCumulus, Coverage = 0.2, Density = 0.5, SunElevationDeg = 5, ExposureComp = 0.3f,
                AerosolMul = 1.7f, AnisotropyCap = 0.8f, HazeM = 6000,
                Contrast = 8, Saturation = 2, Temperature = 6, Vignette = 0.22f,
                ShadowTint = new Color(0.46f, 0.48f, 0.56f), HighlightTint = new Color(0.64f, 0.56f, 0.46f), SplitBalance = 5,
                GainTint = new Color(1f, 0.96f, 0.91f),
                Blurb = "A Pacific sunset through sea haze: a soft peach-gold sun sinking into a pale horizon, muted rather than pink, a dim gold path on the water." },
            // ---- Claude's picks
            new Look { Name = "Silver Afternoon", Weather = WeatherKind.Overcast, Coverage = 0.9, Density = 0.55, SunElevationDeg = 16, ExposureComp = 0.9f,
                AerosolMul = 1.2f, AnisotropyCap = 0.85f, HazeM = 12000,
                Contrast = 12, Saturation = 0, Temperature = -3, Vignette = 0.2f,
                ShadowTint = new Color(0.42f, 0.48f, 0.56f), HighlightTint = new Color(0.56f, 0.56f, 0.55f), SplitBalance = -5,
                GainTint = new Color(0.99f, 1f, 1f),
                Blurb = "A low sun glowing through a thinner patch of the cloud deck: a silver band of glare across dark, steel-blue water." },
            new Look { Name = "June Gloom Burn-off", Weather = WeatherKind.FairCumulus, Coverage = 0.88, Density = 0.4, SunElevationDeg = 52, Morning = true, ExposureComp = 0.8f,
                AerosolMul = 1.4f, AnisotropyCap = 0.7f, HazeM = 7000,
                Contrast = 9, Saturation = 3, Temperature = -2, Vignette = 0.15f,
                ShadowTint = new Color(0.44f, 0.51f, 0.56f), HighlightTint = new Color(0.55f, 0.55f, 0.53f), SplitBalance = -5,
                LiftTint = new Color(0.98f, 1f, 1f),
                Blurb = "Late-morning marine layer starting to thin: a bright white sky, soft shadows, hazy headlands, pale green-blue water." },
            // the San Diego night pair (Coronado refs): sun under the horizon, so the volumetric sky (the HDRI is switched off: its sun is the photo's); the city's
            // lights come from _FlCityNight (SkyWeatherController): blue hour ~40 % of the tower bays lit, full night ~60 %, crowns and the waterline band on
            new Look { Name = "Blue Hour Dusk", Weather = WeatherKind.Clear, SunElevationDeg = -5, ExposureComp = 0.6f,
                AerosolMul = 1.2f, AnisotropyCap = 0.8f, HazeM = 14000,
                Contrast = 10, Saturation = 10, Temperature = -10, Tint = 12, Vignette = 0.15f,
                ShadowTint = new Color(0.50f, 0.46f, 0.60f), HighlightTint = new Color(0.58f, 0.52f, 0.48f), SplitBalance = -10,
                Blurb = "Twenty minutes after sunset: a violet sky, the bay a soft lavender mirror, the towers lighting up floor by floor." },
            new Look { Name = "City Night", Weather = WeatherKind.Clear, SunElevationDeg = -18, ExposureComp = 0.4f,
                AerosolMul = 0.8f, AnisotropyCap = 0.8f, HazeM = 24000,
                Contrast = 18, Saturation = 14, Temperature = -6, Vignette = 0.22f,
                ShadowTint = new Color(0.44f, 0.48f, 0.60f), HighlightTint = new Color(0.60f, 0.54f, 0.46f), SplitBalance = -15,
                Blurb = "Full night: a deep navy starry sky, the skyline ablaze with warm windows, long gold and red streaks across black water." },

            // ---- San Diego skyline sunsets (Shift+F7). All held at a quarter of real time so a run keeps its light.
            new Look { Name = "Skyline Gold", Weather = WeatherKind.FairCumulus, Coverage = 0.16, Density = 0.45, SunElevationDeg = 6, ExposureComp = 0.25f,
                DayOfYear = SkylineDay, TimeScale = 0.25, AerosolMul = 0.85f, AnisotropyCap = 0.75f, HazeM = 16000,
                Contrast = 16, Saturation = 14, Temperature = 16, Tint = 2, Vignette = 0.26f,
                ShadowTint = new Color(0.30f, 0.42f, 0.64f), HighlightTint = new Color(0.82f, 0.56f, 0.28f), SplitBalance = 18,
                LiftTint = new Color(0.93f, 0.96f, 1f), GammaTint = new Color(1f, 0.99f, 0.96f), GainTint = new Color(1f, 0.90f, 0.76f),
                Blurb = "Low gold sun behind you, full on the towers: glass flaring copper, long blue shadows on the water, a few lit clouds." },
            new Look { Name = "Belt of Venus", Weather = WeatherKind.Clear, SunElevationDeg = 0.3, ExposureComp = 0.45f,
                DayOfYear = SkylineDay, TimeScale = 0.25, AerosolMul = 1.1f, AnisotropyCap = 0.8f, HazeM = 14000,
                Contrast = 12, Saturation = 18, Temperature = 6, Tint = 10, Vignette = 0.24f,
                ShadowTint = new Color(0.40f, 0.42f, 0.66f), HighlightTint = new Color(0.84f, 0.56f, 0.54f), SplitBalance = 8,
                LiftTint = new Color(0.95f, 0.95f, 1f), GammaTint = new Color(1f, 0.98f, 0.99f), GainTint = new Color(1f, 0.90f, 0.86f),
                Blurb = "The sun on the horizon behind you: a rose band over a blue earth shadow above downtown, the last pink light on the towers, a pastel bay." },
            new Look { Name = "Fire Sky", Weather = WeatherKind.FairCumulus, Coverage = 0.48, Density = 0.5, SunElevationDeg = -0.8, ExposureComp = 0.55f,
                DayOfYear = SkylineDay, TimeScale = 0.25, AerosolMul = 0.9f, AnisotropyCap = 0.8f, HazeM = 18000,
                Contrast = 15, Saturation = 22, Temperature = 12, Tint = 8, Vignette = 0.3f,
                ShadowTint = new Color(0.42f, 0.34f, 0.60f), HighlightTint = new Color(0.90f, 0.46f, 0.30f), SplitBalance = 22,
                LiftTint = new Color(0.96f, 0.93f, 1f), GammaTint = new Color(1f, 0.97f, 0.97f), GainTint = new Color(1f, 0.84f, 0.74f),
                Blurb = "Just after sunset: broken cloud over the city lit from below in orange and magenta, mirrored in the bay; dusky violet shadows." },
            new Look { Name = "Amber Haze", Weather = WeatherKind.FairCumulus, Coverage = 0.1, Density = 0.4, SunElevationDeg = 3.5, ExposureComp = 0.35f,
                DayOfYear = SkylineDay, TimeScale = 0.25, AerosolMul = 1.8f, AnisotropyCap = 0.82f, HazeM = 5500,
                Contrast = 9, Saturation = 6, Temperature = 18, Tint = 3, Vignette = 0.24f,
                ShadowTint = new Color(0.50f, 0.42f, 0.50f), HighlightTint = new Color(0.84f, 0.58f, 0.32f), SplitBalance = 15,
                LiftTint = new Color(1f, 0.96f, 0.92f), GammaTint = new Color(1f, 0.98f, 0.94f), GainTint = new Color(1f, 0.88f, 0.72f),
                Blurb = "Warm coastal haze: the towers in layered amber silhouettes fading toward the bridge, soft honeyed light on the sails." },
            new Look { Name = "Violet Twilight", Weather = WeatherKind.FairCumulus, Coverage = 0.22, Density = 0.35, SunElevationDeg = -3.5, ExposureComp = 0.75f,
                DayOfYear = SkylineDay, TimeScale = 0.25, AerosolMul = 1.1f, AnisotropyCap = 0.8f, HazeM = 16000,
                Contrast = 13, Saturation = 16, Temperature = -2, Tint = 14, Vignette = 0.24f,
                ShadowTint = new Color(0.36f, 0.38f, 0.66f), HighlightTint = new Color(0.80f, 0.52f, 0.62f), SplitBalance = 5,
                LiftTint = new Color(0.95f, 0.94f, 1f), GammaTint = new Color(0.99f, 0.97f, 1f), GainTint = new Color(1f, 0.92f, 0.92f),
                Blurb = "Ten minutes after sunset: violet sky with pink-edged clouds, the first windows coming on downtown, the bridge in silhouette." },
        };

        const string PrefKey = "FoilLab.VisualLook";   // the look's name (the old index key held the Firewatch looks at 0 and 1)

        /// <summary>The look in force (index into <see cref="Looks"/>), or -1 for the map's own look.</summary>
        public int Current { get; private set; } = -1;

        WeatherDriver _driver; SkyWeatherController _sky; MapEnvironmentController _maps;
        FirewatchView _fw; EnvironmentView _env; WaterStyleControls _water;
        int _nextBind, _seenConfig = int.MinValue;
        MapEnvironmentProfile _seenProfile;
        bool _pending;

        Volume _volume; VolumeProfile _profile;
        Fog _fog; ColorAdjustments _ca; WhiteBalance _wb; Vignette _vig; FilmGrain _grain;
        SplitToning _split; ShadowsMidtonesHighlights _smh; LiftGammaGain _lgg;

        // what the scene had before the first pick, for Ctrl+F7
        bool _saved; string _fwPreset; bool _fwWater, _envDay = true; WaterStyleControls.Style _waterStyle; float _expComp = 0f; double _timeScale = 1.0;
        float _baseContrast, _baseSaturation, _baseHazeM;
        float _contrastBias, _saturationBias, _fogMul = 1f;

        string _toast; float _toastUntil; GUIStyle _guiStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => Build();

        // the menu -> race and restart paths load the scene again: install into every loaded scene, as WeatherDriver does
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void HookSceneLoads() { SceneManager.sceneLoaded -= SceneLoaded; SceneManager.sceneLoaded += SceneLoaded; }

        static void SceneLoaded(Scene s, LoadSceneMode m)
        {
            var go = Build();
            if (go != null && go.scene != s) SceneManager.MoveGameObjectToScene(go, s);
        }

        static GameObject Build()
        {
#if !(UNITY_EDITOR || DEVELOPMENT_BUILD)
            return null;   // F7 looks and the shore camera bookmarks are look-dev tools: not installed in release players
#else
            if (FoilLabLaunch.DeferWorldForMenu) return null;
            if (FindFirstObjectByType<VisualPresets>() != null || FindFirstObjectByType<SimRunner>() == null) return null;
            if (FoilLabLaunch.InGame && FoilLabLaunch.Game == "fantasy") return null;   // fantasy maps keep their baked palettes
            var go = new GameObject("FoilLab Visual Presets");
            go.AddComponent<VisualPresets>();
            go.AddComponent<ShoreCameraBookmarks>();
            return go;
#endif
        }

        void Start()
        {
            // Test Mode and San Diego always open on the low evening sun (Golden Hour): the saved F7 pick is global, so an old Overcast Grey
            // pick would otherwise flatten the water there. F7 still switches looks in the session; the pick is kept for the other venues.
            bool pinned = FoilLabLaunch.TestMode || FoilLabLaunch.Lake == "sandiego" || FoilLabLaunch.Lake == "cda";
            if (pinned) { SelectCombo(DefaultCombo, false); return; }   // the default is not saved as a pick
            string name = PlayerPrefs.GetString(PrefKey, "");
            for (int c = 0; c < Combos.Length; c++) if (Combos[c].look == name) { SelectCombo(c, false); return; }   // any other saved look: the map's own
        }

        // The two skies the game offers, which F7 toggles: Golden Hour (look 3/22) on the volumetric clouds, and Coastal Daytime Haze
        // (look 17/22) under HDRI sky 5/12 ("Cloudy, yellow light"). That HDRI is the only one left in Resources/FoilLabHdriSky, so the other
        // eleven 64 MB cubemaps never load. Test Mode, San Diego and Coeur d'Alene open on the haze combo.
        static readonly (string look, bool hdri)[] Combos = { ("Golden Hour", false), ("Coastal Daytime Haze", true) };
        const int DefaultCombo = 1;
        int _combo = -1;

        int _sunset = -1;
        /// <summary>Shift+F7: the next San Diego skyline sunset (physical sky, no HDRI).</summary>
        public void NextSunset()
        {
            _sunset = (_sunset + 1) % Sunsets.Length;
            if (!SelectByName(Sunsets[_sunset], false)) return;
            _combo = -1;
            if (_sky != null) _sky.useHdriSky = false;
            Toast($"Sunset {_sunset + 1}/{Sunsets.Length}: {Sunsets[_sunset]}\n{Looks[Current].Blurb}");
        }

        void SelectCombo(int c, bool persist)
        {
            if (!SelectByName(Combos[c].look, persist)) return;
            _combo = c;
            if (_sky == null) return;
            if (Combos[c].hdri) _sky.SetHdriSky(0); else _sky.useHdriSky = false;
        }

        void OnDestroy()
        {
            if (_volume != null) Destroy(_volume.gameObject);
            if (_profile != null) Destroy(_profile);
        }

        /// <summary>Switch to look <paramref name="i"/> (0-based) and keep it between runs.</summary>
        public void Select(int i, bool persist = true)
        {
            if (i < 0 || i >= Looks.Length) return;
            Bind(true);
            SaveScene();
            Current = i;
            if (persist) { PlayerPrefs.SetString(PrefKey, Looks[i].Name); PlayerPrefs.Save(); }
            _pending = true;
            Toast($"Look {i + 1}/{Looks.Length}: {Looks[i].Name}\n{Looks[i].Blurb}");
        }

        /// <summary>Switch to the look called <paramref name="name"/>; false when there is none.</summary>
        public bool SelectByName(string name, bool persist = true)
        {
            for (int i = 0; i < Looks.Length; i++) if (Looks[i].Name == name) { Select(i, persist); return true; }
            return false;
        }

        /// <summary>Back to the map's own look: the saved palette, water style, the day script and the profile's sky.</summary>
        public void Off()
        {
            Current = -1;
            PlayerPrefs.DeleteKey(PrefKey); PlayerPrefs.Save();
            if (_volume != null) _volume.gameObject.SetActive(false);
            Bind(true);
            if (_sky != null) { _sky.presetAerosolMul = 1f; _sky.presetAnisotropyCap = 0.95f; }
            if (_saved)
            {
                if (_fw != null && _fw.P != null) { _fw.SetSky(_fwPreset ?? "morning"); _fw.SetWaterMode(_fwWater); }
                if (_water != null) _water.style = _waterStyle;
                if (_env != null && _env.Day != _envDay) _env.Day = _envDay;
                if (_sky != null) _sky.exposureCompensation = _expComp;
            }
            if (_driver != null)
            {   // Configure(true) resets the clock to the profile's start hour; SkyWeatherController then takes the profile's physical
                var w = _driver.Weather;
                w.SetKind(WeatherKind.Auto); w.CoverageOverride = -1; w.DensityOverride = -1; w.Clock.Paused = false;
                if (_saved) w.Clock.TimeScale = _timeScale;
                _driver.Configure(true);
            }
            Toast("Look: the map's own (F7 for the presets)");
        }

        void SaveScene()
        {
            if (_saved) return;
            _saved = true;
            if (_fw != null && _fw.P != null) { _fwPreset = _fw.P.Preset; _fwWater = _fw.P.FwWater; }
            if (_water != null) _waterStyle = _water.style;
            if (_env != null) _envDay = _env.Day;
            if (_sky != null) _expComp = _sky.exposureCompensation;
            if (_driver != null) _timeScale = _driver.Weather.Clock.TimeScale;
        }

        void LateUpdate()
        {
            Keys();
            if (Current < 0) return;
            Bind(false);
            // WeatherDriver.Configure (a new venue or profile) resets the clock, and SkyWeatherController then resets `physical`
            int cv = _driver != null ? _driver.ConfigVersion : 0;
            var prof = _maps != null ? _maps.Active : null;
            if (cv != _seenConfig || !ReferenceEquals(prof, _seenProfile)) { _seenConfig = cv; _seenProfile = prof; _pending = true; }
            if (_pending)
            {
                _pending = false;
                ApplyRealistic(Looks[Current]);
            }
            // the clock can leave the look's hour (F3 time slider, 60x time, a capture rig): keep the cast tied to the real sun
            if (_volume != null && _driver != null)
            {
                float k = GradeWeight(Looks[Current], _driver.Weather.Sun.ElevationDeg);
                if (Mathf.Abs(k - _gradeK) > 0.01f) ApplyGrade(Looks[Current], k);
            }
        }

        /// <summary>How much of a look's colour cast (white balance, split tones, lift / gamma / gain) applies with the sun at
        /// <paramref name="sunElevationDeg"/>: all of it within 5° of the height the look was graded for, none 20° away. Contrast,
        /// saturation and the vignette stay. A sunset grade over a 40° sun was the yellow sky, clouds and water of the look-dev captures.</summary>
        public static float GradeWeight(Look look, double sunElevationDeg)
        {
            float t = Mathf.Clamp01(((float)System.Math.Abs(sunElevationDeg - look.SunElevationDeg) - 5f) / 15f);
            return 1f - t * t * (3f - 2f * t);
        }
        float _gradeK = -1f;

        void Keys()
        {
#if FOILLAB_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || !kb.f7Key.wasPressedThisFrame) return;
            if (kb.ctrlKey.isPressed) { Off(); return; }
            if (kb.shiftKey.isPressed) { NextSunset(); return; }
            SelectCombo(_combo < 0 ? 0 : (_combo + 1) % Combos.Length, true);   // only the two combos (see Combos); Shift+F7 cycles the skyline sunsets
#endif
        }

        void Bind(bool now)
        {
            if (!now && Time.frameCount < _nextBind) return;
            _nextBind = Time.frameCount + 30;
            if (_driver == null) _driver = FindFirstObjectByType<WeatherDriver>();
            if (_sky == null) _sky = FindFirstObjectByType<SkyWeatherController>();
            if (_maps == null) _maps = FindFirstObjectByType<MapEnvironmentController>();
            if (_fw == null) _fw = FindFirstObjectByType<FirewatchView>();
            if (_env == null) _env = FindFirstObjectByType<EnvironmentView>();
            if (_water == null) _water = FindFirstObjectByType<WaterStyleControls>();
        }

        // ---- realistic: SkyWeatherController's physical sky, a held time and weather, a light grade ------------------------
        void ApplyRealistic(Look look)
        {
            if (_sky == null || _driver == null)
            {
                Toast($"{look.Name}: this map has no physical sky (WeatherDriver), so this look can't be shown here.");
                return;
            }
            _sky.physical = true;
            _sky.exposureCompensation = look.ExposureComp;
            _sky.presetAerosolMul = look.AerosolMul; _sky.presetAnisotropyCap = look.AnisotropyCap;
            if (_env != null && !_env.Day) _env.Day = true;

            var w = _driver.Weather;
            w.SetKind(look.Weather);
            w.CoverageOverride = look.Coverage;
            w.DensityOverride = look.Density;
            if (look.DayOfYear > 0) w.Clock.DayOfYear = System.Math.Min(look.DayOfYear, Astro.DaysInYear(w.Clock.Year));
            SetSunElevation(w, look.SunElevationDeg, look.Morning);
            if ((look.SunElevationDeg < 0 || look.DayOfYear > 0) && _sky != null) _sky.useHdriSky = false;   // dusk / night / a dated sunset: the HDRI's sun is pinned to its photo, so the physical sky
            w.Clock.Paused = false; w.Clock.TimeScale = look.TimeScale;   // real time: the light holds for minutes and the clouds still drift

            if (_water != null && _water.style == WaterStyleControls.Style.OriginalFoilLab)
                _water.SetStyleFromProfile(WaterStyleControls.Style.Realistic_Tropical);   // the physically lit pass (F8 still cycles)

            BuildVolume();
            _baseContrast = look.Contrast; _baseSaturation = look.Saturation; _baseHazeM = look.HazeM;
            var lk = _sky != null ? _sky.look : GraphicsLook.Baseline;
            _contrastBias = lk.contrast; _saturationBias = lk.saturation; _fogMul = lk.fogMul;
            _ca.contrast.Override(Mathf.Clamp(_baseContrast + _contrastBias, -100f, 100f));
            _ca.saturation.Override(Mathf.Clamp(_baseSaturation + _saturationBias, -100f, 100f));
            _vig.intensity.Override(look.Vignette);
            ApplyGrade(look, GradeWeight(look, w.Sun.ElevationDeg));
            // haze: only the global fog's mean free path; SkyWeatherController keeps the colour, height, anisotropy and
            // the mist / marine-layer slabs
            _fog.active = _baseHazeM > 0f;
            if (_baseHazeM > 0f) _fog.meanFreePath.Override(_baseHazeM / Mathf.Max(_fogMul, 0.05f));
            _volume.gameObject.SetActive(true);
        }

        // the per-look grade: split toning carries the shadow / highlight colours, a half-strength copy of them goes through
        // ShadowsMidtonesHighlights (multiplicative, so it follows the exposure), and lift / gamma / gain add the overall cast
        void ApplyGrade(Look look, float k)
        {
            _gradeK = k;
            Color sh = Color.Lerp(Color.gray, look.ShadowTint, k), hl = Color.Lerp(Color.gray, look.HighlightTint, k);
            _wb.temperature.Override(look.Temperature * k);
            _wb.tint.Override(look.Tint * k);
            _split.shadows.Override(sh);
            _split.highlights.Override(hl);
            _split.balance.Override(look.SplitBalance * k);
            _smh.shadows.Override(Mult(sh));
            _smh.highlights.Override(Mult(hl));
            _lgg.lift.Override(Wheel(Color.Lerp(Color.white, look.LiftTint, k)));
            _lgg.gamma.Override(Wheel(Color.Lerp(Color.white, look.GammaTint, k)));
            _lgg.gain.Override(Wheel(Color.Lerp(Color.white, look.GainTint, k)));
        }

        static Vector4 Wheel(Color c) => new Vector4(c.r, c.g, c.b, 0f);
        // grey (0.5) is neutral for split toning; map it to (1,1,1) and halve the distance for the multiplicative wheels
        static Vector4 Mult(Color c) => new Vector4(Mathf.Lerp(1f, c.r * 2f, 0.5f), Mathf.Lerp(1f, c.g * 2f, 0.5f), Mathf.Lerp(1f, c.b * 2f, 0.5f), 0f);

        /// <summary>Apply F4 GraphicsTuningPanel contrast/saturation/fog adjustments on top of the active F7 preset volume (priority 200).</summary>
        public void ApplyLookBias(float contrastBias, float saturationBias, float fogMul)
        {
            _contrastBias = contrastBias;
            _saturationBias = saturationBias;
            _fogMul = fogMul;
            if (Current < 0 || _volume == null) return;
            if (_ca != null)
            {
                _ca.contrast.Override(Mathf.Clamp(_baseContrast + _contrastBias, -100f, 100f));
                _ca.saturation.Override(Mathf.Clamp(_baseSaturation + _saturationBias, -100f, 100f));
            }
            if (_fog != null && _baseHazeM > 0f)
                _fog.meanFreePath.Override(_baseHazeM / Mathf.Max(_fogMul, 0.05f));
        }

        /// <summary>Set the sim clock so the sun stands at <paramref name="targetDeg"/>: the first time on the chosen side of
        /// solar noon where it is at or below that. A date whose noon sun is too low moves to midsummer.</summary>
        public static void SetSunElevation(WeatherSim w, double targetDeg, bool morning)
        {
            var c = w.Clock;
            double noon = NoonLocal(w);
            if (Elevation(w, noon) < targetDeg + 2.0)
            {
                c.DayOfYear = System.Math.Min(w.LatitudeDeg >= 0 ? 172 : 355, Astro.DaysInYear(c.Year));
                noon = NoonLocal(w);
            }
            double h = noon, step = morning ? -0.02 : 0.02;
            for (int i = 0; i < 600 && Elevation(w, h) > targetDeg; i++) h += step;   // 600 × 0.02 h = 12 h
            c.SetLocalHours(h);
        }

        static double NoonLocal(WeatherSim w) =>
            SolarPosition.SolarNoonUtcHours(w.Clock.Year, w.Clock.DayOfYear, w.LongitudeDeg) + w.Clock.UtcOffsetHours;

        static double Elevation(WeatherSim w, double localHours)
        {
            var c = w.Clock;
            SolarPosition.Compute(Astro.JulianDayFromDoy(c.Year, c.DayOfYear, localHours - c.UtcOffsetHours), w.LatitudeDeg, w.LongitudeDeg, out SunState s);
            return s.ElevationDeg;
        }

        // ---- the look volume ---------------------------------------------------------------------------------------------
        void BuildVolume()
        {
            if (_volume != null) return;
            var go = new GameObject("FoilLab Look Volume");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true; _volume.priority = 200;   // above the scene volume (0) and SkyWeatherController's (100)
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "FoilLab Look (runtime)";
            // overrides = false: only the parameters set below override; the rest fall through to the volumes underneath
            _fog = _profile.Add<Fog>(false);
            _ca = _profile.Add<ColorAdjustments>(false);
            _wb = _profile.Add<WhiteBalance>(false);
            _vig = _profile.Add<Vignette>(false);
            _grain = _profile.Add<FilmGrain>(false);
            _split = _profile.Add<SplitToning>(false);
            _smh = _profile.Add<ShadowsMidtonesHighlights>(false);
            _lgg = _profile.Add<LiftGammaGain>(false);
            // `profile`, not `sharedProfile`: other scripts read Volume.profile while searching the scene for a Bloom, and on a
            // volume that only has a shared profile that getter swaps in a copy, which would leave the edits below unseen
            _volume.profile = _profile;

            // no depth of field: the far-only blur that was here smeared the San Diego skyline far beyond "subtle"
            _grain.intensity.Override(0f);
            _vig.smoothness.Override(0.45f);
        }

        // ---- on-screen note ------------------------------------------------------------------------------------------------
        void Toast(string s) { _toast = s; _toastUntil = Time.unscaledTime + 4f; Debug.Log("[FoilLab] " + s.Replace('\n', ' ')); }

        void OnGUI()
        {
            if (string.IsNullOrEmpty(_toast) || Time.unscaledTime > _toastUntil) return;
            if (_guiStyle == null) _guiStyle = new GUIStyle(GUI.skin.box) { fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            GUI.Box(new Rect(Screen.width * 0.5f - 280f, 16f, 560f, 58f), _toast, _guiStyle);
        }
    }
}
