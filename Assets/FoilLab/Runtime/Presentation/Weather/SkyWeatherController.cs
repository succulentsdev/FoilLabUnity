// SkyWeatherController.cs — the WebGL / URP build's weather hook. The HDRP branch drove a physically based sky, volumetric
// clouds, volumetric fog and EV exposure from the pure C# weather sim; none of that exists under URP on WebGL, so this keeps
// the same public surface (the F3 panel, VisualPresets and the F4 tuning panel talk to it) and applies what URP can afford:
// the main light's colour and the scene fog from the sim's snapshot, scaled by the look-dev knobs. The sky and clouds stay
// the legacy palette domes (EnvironmentView / Firewatch); `physical` only gates this light and fog hook.
using FoilLab.Sim;
using FoilLab.Sim.Weather;
using UnityEngine;

namespace FoilLab
{
    public enum SkyQualityTier { HighPC = 0, MidPCSteamDeck = 1 }

    [DefaultExecutionOrder(400)]
    public sealed class SkyWeatherController : MonoBehaviour
    {
        /// <summary>Apply the sim's light and fog (off = the legacy look untouched).</summary>
        public bool physical = false;
        // kept for the F3 panel and for look presets; not used under URP
        public bool cloudShadows = true;
        public bool enableVolumetricClouds = false;
        public SkyQualityTier quality = SkyQualityTier.MidPCSteamDeck;
        public float exposureCompensation = 0f;
        [System.NonSerialized] public GraphicsLook look = GraphicsLook.Baseline;

        public WeatherSim WeatherOverride;
        WeatherDriver _driver;
        int _seenConfig = -1;
        float _ev;
        bool _applied;

        Light _sun; Color _sunColor; float _sunIntensity; bool _sunSaved, _fogSaved, _fogWas; Color _fogColor; float _fogDensity; FogMode _fogMode;

        public WeatherSim Weather => _driver != null ? _driver.Weather : WeatherOverride;
        public float CurrentEV100 => _ev;
        public bool PhysicalApplied => _applied;

        void Awake()
        {
            _driver = GetComponent<WeatherDriver>();
            if (_driver == null) _driver = FindFirstObjectByType<WeatherDriver>();
        }

        void OnDisable() { if (_applied) Restore(); }
        void OnDestroy() => Release();

        /// <summary>Hand the scene back (light, fog).</summary>
        public void Release() { if (_applied) Restore(); }

        void LateUpdate() => Step();

        public void Step()
        {
            var w = Weather;
            if (_driver != null && _driver.ConfigVersion != _seenConfig)
            {
                _seenConfig = _driver.ConfigVersion;
                physical = false;   // opt-in under URP (F3 panel / presets): the legacy fog and light are the default
            }
            if (!(physical && w != null && isActiveAndEnabled)) { if (_applied) Restore(); return; }
            if (_sun == null) _sun = RenderSettings.sun;
            if (_sun == null) return;
            if (!_sunSaved) { _sunColor = _sun.color; _sunIntensity = _sun.intensity; _sunSaved = true; }
            if (!_fogSaved) { _fogWas = RenderSettings.fog; _fogColor = RenderSettings.fogColor; _fogDensity = RenderSettings.fogDensity; _fogMode = RenderSettings.fogMode; _fogSaved = true; }

            ref readonly var s = ref w.Snapshot;
            var L = s.Light;
            // dim and warm the scene's own sun by what the sim says reaches the surface (relative to a clear midday), then
            // the look-dev sun multiplier; the sun's direction stays the scene's own
            double lux = System.Math.Max(L.SunNormalLux, L.MoonNormalLux);
            float rel = Mathf.Clamp01((float)(lux / 100000.0));
            Color k = Mathf.CorrelatedColorTemperatureToRGB((float)(L.SunNormalLux >= L.MoonNormalLux ? L.SunKelvin : L.MoonKelvin));
            _sun.color = Color.Lerp(_sunColor, k, 0.6f);
            _sun.intensity = _sunIntensity * Mathf.Lerp(0.05f, 1f, Mathf.Sqrt(rel)) * look.sunMul;
            _ev = (float)L.TargetEV100;

            // fog: the sim's mean free path (m) -> exp² density
            float mfp = Mathf.Clamp((float)s.MeanFreePathM, 200f, 400000f) / Mathf.Max(look.fogMul, 0.01f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = Mathf.Max(1.2f / mfp, 0.00002f);
            _applied = true;
        }

        void Restore()
        {
            _applied = false;
            if (_sun != null && _sunSaved) { _sun.color = _sunColor; _sun.intensity = _sunIntensity; }
            if (_fogSaved) { RenderSettings.fog = _fogWas; RenderSettings.fogColor = _fogColor; RenderSettings.fogDensity = _fogDensity; RenderSettings.fogMode = _fogMode; }
            _sunSaved = _fogSaved = false;
        }
    }
}
