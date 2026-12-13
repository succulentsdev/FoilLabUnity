// MapEnvironmentProfile.cs — per-map water optics, sea state, atmosphere and post, as data.
// MapEnvironmentController applies the profile whose mapIds contains the active lake id (FoilLabLaunch.Lake).
// Fantasy maps have no profile on purpose: they keep their baked palettes.
using System;
using FoilLab.Sim;
using FoilLab.Sim.Weather;
using UnityEngine;

namespace FoilLab
{
    public enum MapArchetype { AlpineLake, CoastalBay, OpenOcean, WarmInlandSea, RiverGorge, Stylized }

    [CreateAssetMenu(menuName = "Foil Lab/Map Environment Profile", fileName = "MapProfile")]
    public sealed class MapEnvironmentProfile : ScriptableObject
    {
        [Tooltip("FoilLabLaunch.Lake ids this profile serves (cda, tahoe, sfbay, garda, hoodriver).")]
        public string[] mapIds = Array.Empty<string>();
        public MapArchetype archetype;

        [Header("Water optics (FoilLab/WaterRealistic; absent properties are skipped)")]
        public Color shallowTint = new Color(0.12f, 0.62f, 0.58f);
        public Color deepTint = new Color(0.008f, 0.07f, 0.115f);
        [Range(0.5f, 40f), Tooltip("Metres to 1/e extinction scale. Bigger = clearer.")] public float clarity = 7f;
        [Tooltip("Per-metre absorption of R,G,B at clarity 1 (Beer-Lambert). Turbid water absorbs green and blue sooner.")]
        public Vector3 absorbRGB = new Vector3(1.6f, 0.32f, 0.2f);
        [Range(0f, 4f), Tooltip("Extinction per metre on every colour from suspended sediment and plankton (WaterRealistic _Turbidity). "
            + "Sets how fast a submerged foil fades into the water colour: murky bay ~1.8, coastal ~0.9, clear lake ~0.3, open ocean ~0.2.")]
        public float turbidity = 0.9f;
        public Color sssColor = new Color(0.02f, 0.62f, 0.45f);
        [Range(0f, 4f)] public float sssIntensity = 1.2f;
        [Range(0f, 4f)] public float glintIntensity = 1f;
        [Range(0f, 1f)] public float glintSharpness = 0.8f;
        [Range(0f, 3f)] public float foamAmount = 1f;
        public Color foamColor = new Color(0.93f, 0.96f, 0.97f);

        [Tooltip("Select the FoilLab/Water realistic pass (Beer-Lambert, Schlick, SSS, ripples, foam). Off keeps the original pass.")]
        public bool useRealisticWater = true;
        [Range(0f, 0.25f)] public float refractStrength = 0.07f;
        [Range(0f, 1.5f)] public float reflStrength = 1f;
        [Range(0.01f, 0.08f), Tooltip("Schlick F0 at normal incidence (water ~0.02).")] public float fresnelF0 = 0.02f;
        [Range(2f, 8f), Tooltip("Schlick exponent (5 = standard).")] public float fresnelPower = 5f;
        [Range(1f, 12f), Tooltip("Backlit SSS lobe tightness: higher = only straight into the sun.")] public float sssPower = 4f;
        [Range(0f, 2f)] public float detailStrength = 0.7f;
        [Range(40f, 2000f), Tooltip("Capillary ripples fade out by this distance (m), so the horizon never shimmers.")] public float detailFadeDist = 120f;
        [Range(0f, 1f), Tooltip("Jacobian whitecap threshold: lower = whitecaps appear sooner.")] public float foamThreshold = 0.38f;
        [Range(0.05f, 2f), Tooltip("Depth band (m) of hull / shore intersection foam.")] public float foamDepth = 0.45f;

        [Header("Sea state (CPU physics and GPU vertex read the same WaveModel)")]
        [Tooltip("Sea spectrum: the band layout (Lake = wind chop only, Bay = chop + short swell, Ocean = chop + long swell). Wind, fetch and depth size it.")]
        public SeaRegime seaRegime = SeaRegime.Lake;
        [Range(-1f, 4f), Tooltip("Sea spectrum: swell height Hs (m); -1 = the regime's own (Bay 0.5, Ocean 1.6).")] public float swellHsOverride = -1f;
        [Range(-1f, 20f), Tooltip("Sea spectrum: swell peak period (s); -1 = the regime's own (Bay 5.2, Ocean 11).")] public float swellTpOverride = -1f;
        [Tooltip("Sea spectrum: also apply waveAmplitude / wavelengthScale (debug only: the drawn and ridden surface still match, but Hs no longer follows the wind law).")]
        public bool seaDebugScales;
        [Range(0f, 4f), Tooltip("WaveModel amplitude scale. Legacy spectra; the Sea spectrum only with seaDebugScales.")] public float waveAmplitude = 1f;
        [Range(0.4f, 3f), Tooltip("Wavelength multiplier. Legacy spectra; the Sea spectrum only with seaDebugScales.")] public float wavelengthScale = 1f;
        public WaveMode waveMode = WaveMode.Chop;
        [Range(0.5f, 1000f), Tooltip("Sea spectrum: open-water fetch (km) the wind works over. Sets the JONSWAP peak and height.")] public float fetchKm = 8f;
        [Range(1f, 4000f), Tooltip("Sea spectrum: reference water depth (m) for dispersion and depth-limited waves.")] public float waterDepthM = 30f;
        [Range(0f, 6f), Tooltip("Surface current (kt): tide or river. Carries the boat over the ground, adds to the apparent wind, and "
            + "steepens the waves when it runs against the wind (wind against tide).")] public float currentKt;
        [Range(0f, 360f), Tooltip("Compass direction the current flows TOWARD (degrees; 0 = north, the scene's −z).")] public float currentTowardDeg;

        /// <summary>The current as a web-frame vector (m/s).</summary>
        public void Current(out double x, out double z)
        {
            new CompassFrame(0).Dir(currentTowardDeg, out x, out z);
            double u = currentKt * FoilLab.Sim.SimMath.KT; x *= u; z *= u;
        }

        [Header("Atmosphere (relative to the look EnvironmentView produces)")]
        public bool overrideFog = true;
        [Range(0.1f, 4f), Tooltip("Multiplier on the fog density the environment sets. <1 crisp alpine air, >1 marine layer.")] public float fogDensityScale = 1f;
        public Color fogTint = Color.white;
        [Range(0f, 1f), Tooltip("How far the fog colour is pulled toward fogTint.")] public float fogTintAmount;

        [Header("Sun (off by default: the sky shader is driven by the existing sun, so moving it needs the sky to follow)")]
        public bool overrideSun;
        [Range(2f, 85f)] public float sunElevationDeg = 40f;
        [Range(0f, 360f)] public float sunAzimuthDeg = 200f;
        [Range(1500f, 12000f)] public float sunColorTemperatureK = 5800f;
        [Range(0f, 4f)] public float sunIntensity = 1.2f;

        [Header("Shadows")]
        [Range(0f, 0.2f)] public float shadowBias = 0.03f;
        [Range(0f, 3f)] public float shadowNormalBias = 0.6f;

        [Header("Post (URP Volume Bloom)")]
        public bool overrideBloom = true;
        [Range(1f, 3f), Tooltip("Above 1.0 so only sun glints on wave facets bloom.")] public float bloomThreshold = 1.8f;
        [Range(0f, 2f)] public float bloomIntensity = 0.15f;

        [Header("Sky and weather (HDRP physical sky: WeatherDriver / SkyWeatherController)")]
        [Tooltip("Start this map in the HDRP physical sky (lux lighting, volumetric clouds, fog). F3 can switch it off.")]
        public bool useSkyWeather = true;
        [Tooltip("The weather script: Inland Lake (morning mist, midday cumulus, afternoon squall, evening glow), Bay (marine layer, afternoon clearing, salt haze), Open Ocean (trade cumulus, squall curtains, horizon haze).")]
        public VenueClimate climate = VenueClimate.InlandLake;
        [Tooltip("Local clock offset from UTC, hours (summer time included). Below -12 = from the longitude.")]
        public float utcOffsetHours = -99f;
        [Range(0, 366), Tooltip("Day of the year the session starts on (sun and moon paths); 0 = midsummer (172).")]
        public int dayOfYear;
        [Range(0f, 24f), Tooltip("Local hour the session starts at.")]
        public float startHour = 10f;
        [Tooltip("Water surface height above sea level, m (thinner air: deeper blue sky, stronger sun).")]
        public float elevationM;

        [Tooltip("Open-Ocean / Heavy Swell sea state (Ocean regime only): a 3 m, 12 s ground swell under a 20+ kt wind sea. Opt-in: every other venue keeps its own scale.")]
        public bool heavySwell;
        /// <summary>Force Heavy Swell on or off for every Ocean-regime map (shot tool, debug); null = each profile's own flag.</summary>
        public static bool? HeavySwellOverride;

        /// <summary>The Ocean regime with a larger, longer, steeper swell. Same 1013 / 157 / 25 m patches (the swell stays inside the 1013 m patch: lambda 90-290 m),
        /// so CPU and GPU still read one field. Steepness Hs/lambda stays ~1.4 % and the Sigma k.a cap (MaxKH 0.8) is untouched, so no fold and no NaN.</summary>
        public static SeaStateParams HeavySwell(SeaStateParams p)
        {
            p.SwellHs = 3.2; p.SwellTp = 12; p.SwellGamma = 5; p.SwellLamMin = 90; p.SwellLamMax = 290; p.SwellSpreadDeg = 12;
            p.WindGamma = 2.6; p.CrossSwellEnergy = 0.3; p.GroupAmp = 0.2; p.Choppiness = 1.1;
            return p;
        }

        /// <summary>The Sea spectrum's band layout for this map: the regime preset with the profile's swell overrides.</summary>
        public SeaStateParams SeaState()
        {
            var p = SeaStateParams.For(seaRegime);
            if (p.Regime == SeaRegime.Ocean && (HeavySwellOverride ?? heavySwell)) p = HeavySwell(p);
            if (p.SwellSlots > 0 && swellHsOverride >= 0) p.SwellHs = swellHsOverride;
            if (p.SwellSlots > 0 && swellTpOverride > 0) p.SwellTp = swellTpOverride;
            return p;
        }

        public bool Serves(string id)
        {
            if (mapIds == null || string.IsNullOrEmpty(id)) return false;
            foreach (var m in mapIds) if (m == id) return true;
            return false;
        }
    }
}
