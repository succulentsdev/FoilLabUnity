// SkyWeatherPanel.cs — the F3 sky & weather controls, drawn on the right while BoatDebugHud is open:
//   physical sky on / off, local time 00–24, accelerated time (pause, 1×, 60×, 600×, 3600×), the weather (Auto day script,
//   Clear, Fair Cumulus, Overcast, Squall, Marine Fog), cloud coverage and density (Auto or forced), the true-wind direction
//   (Realism only: a veer of the boat's wind, the clouds aloft follow it; the waves keep the map's direction) and speed
//   scrubs, cloud shadows, cloud gusts, and the quality tier (High PC, Mid PC / Steam Deck).
// The readout (5 Hz, allocation-free number formatting like the HUD) shows the sun, the light in lux, the exposure and the
// sky. WeatherDriver installs it.
using System.Text;
using FoilLab.Sim;
using FoilLab.Sim.Weather;
using UnityEngine;

namespace FoilLab
{
    public sealed class SkyWeatherPanel : MonoBehaviour
    {
        const float W = 360, H = 452;
        static readonly string[] SpeedNames = { "Pause", "1×", "60×", "600×", "3600×" };
        static readonly double[] Speeds = { 0, 1, 60, 600, 3600 };
        static readonly string[] TierNames = { "High PC", "Mid PC / Deck" };
        static readonly string[] KindShort = { "Auto", "Clear", "Fair Cu", "Overcast", "Squall", "Fog" };

        WeatherDriver _driver; SkyWeatherController _sky; BoatDebugHud _hud; SimRunner _runner;
        readonly StringBuilder _sb = new StringBuilder(512);
        string _text = "", _time = "", _cov = "", _dens = "", _dir = "", _spd = "";
        float _next;
        GUIStyle _style;
        readonly ControlPatch _twsPatch = new ControlPatch();

        void Awake() => useGUILayout = false;

        void Start()
        {
            _driver = GetComponent<WeatherDriver>(); _sky = GetComponent<SkyWeatherController>();
            _hud = FindFirstObjectByType<BoatDebugHud>(); _runner = FindFirstObjectByType<SimRunner>();
        }

        void OnGUI()
        {
            if (_hud == null) { if ((Time.frameCount & 31) == 0) _hud = FindFirstObjectByType<BoatDebugHud>(); return; }
            if (!_hud.visible || _driver == null) return;
            var w = _driver.Weather;
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { fontSize = 12, richText = false };
            if (Time.unscaledTime >= _next) { _next = Time.unscaledTime + 0.2f; Build(w); }

            float x = Screen.width - W - 12, y = 12;
            GUI.Box(new Rect(x, y, W, H), GUIContent.none);
            x += 8; y += 6; float iw = W - 16;

            if (_sky != null) _sky.physical = GUI.Toggle(new Rect(x, y, 130, 20), _sky.physical, " Physical sky");
            if (_sky != null) _sky.enableVolumetricClouds = GUI.Toggle(new Rect(x + 130, y, 105, 20), _sky.enableVolumetricClouds, " Vol. clouds");
            if (_sky != null) _sky.cloudShadows = GUI.Toggle(new Rect(x + 235, y, 110, 20), _sky.cloudShadows, " Shadows");
            y += 22;

            // time of day and accelerated time
            GUI.Label(new Rect(x, y, 70, 20), _time, _style);
            float h = GUI.HorizontalSlider(new Rect(x + 72, y + 6, iw - 72, 16), (float)w.Clock.LocalHours, 0f, 24f);
            if (Mathf.Abs(h - (float)w.Clock.LocalHours) > 0.01f) w.Clock.SetLocalHours(h);
            y += 22;
            int cur = w.Clock.Paused ? 0 : SpeedIndex(w.Clock.TimeScale);
            int pick = GUI.Toolbar(new Rect(x, y, iw, 20), cur, SpeedNames);
            if (pick != cur) { w.Clock.Paused = pick == 0; if (pick > 0) w.Clock.TimeScale = Speeds[pick]; }
            y += 26;

            // weather
            int k = (int)w.Kind;
            int kp = GUI.SelectionGrid(new Rect(x, y, iw, 42), k, KindShort, 3);
            if (kp != k) w.SetKind((WeatherKind)kp);
            y += 48;

            // coverage / density: Auto or forced
            y = Override(x, y, iw, " Coverage: auto", " Coverage", _cov, ref w.CoverageOverride);
            y = Override(x, y, iw, " Density: auto", " Density", _dens, ref w.DensityOverride);

            // wind: direction (Realism only) and speed
            bool rz = _runner != null && _runner.Sim != null && _runner.Sim.Model == PhysicsModel.Realism;
            GUI.enabled = rz;
            GUI.Label(new Rect(x, y, 120, 20), rz ? "Wind dir" : "Wind dir (Realism)", _style);
            float off = GUI.HorizontalSlider(new Rect(x + 122, y + 6, iw - 182, 16), _driver.WindDirOffsetDeg, -90f, 90f);
            _driver.WindDirOffsetDeg = Mathf.Round(off);
            GUI.Label(new Rect(x + iw - 56, y, 56, 20), _dir, _style);
            GUI.enabled = true;
            y += 22;
            if (_runner != null && _runner.Sim != null)
            {
                var ctl = _runner.Sim.Ctl;
                GUI.Label(new Rect(x, y, 120, 20), "Wind speed (kt)", _style);
                float tws = GUI.HorizontalSlider(new Rect(x + 122, y + 6, iw - 182, 16), (float)ctl.Tws, 0f, 30f);
                tws = Mathf.Round(tws * 2f) / 2f;
                if (Mathf.Abs(tws - (float)ctl.Tws) > 0.01f)
                {
                    _twsPatch.Tws = tws;
                    _runner.Sim.SetControls(_twsPatch);
                    if (_runner.Settings != null) _runner.Settings.controls.Tws = tws;
                }
                GUI.Label(new Rect(x + iw - 56, y, 56, 20), _spd, _style);
            }
            y += 22;
            GUI.enabled = rz;
            _driver.cloudGusts = GUI.Toggle(new Rect(x, y, iw, 20), _driver.cloudGusts, rz ? " Cloud gusts and squall fronts" : " Cloud gusts (Realism only)");
            GUI.enabled = true;
            y += 22;

            if (_sky != null)
            {
                int t = (int)_sky.quality;
                int tp = GUI.Toolbar(new Rect(x, y, iw, 20), t, TierNames);
                if (tp != t) _sky.quality = (SkyQualityTier)tp;
            }
            y += 26;
            GUI.Label(new Rect(x, y, iw, H - (y - 12)), _text, _style);
        }

        float Override(float x, float y, float iw, string autoLabel, string label, string value, ref double v)
        {
            bool auto = v < 0;
            bool a2 = GUI.Toggle(new Rect(x, y, 120, 20), auto, auto ? autoLabel : label);
            if (a2 != auto) v = a2 ? -1 : 0.5;
            if (v >= 0)
            {
                float s = GUI.HorizontalSlider(new Rect(x + 122, y + 6, iw - 182, 16), (float)v, 0f, 1f);
                v = Mathf.Round(s * 100f) / 100f;
                GUI.Label(new Rect(x + iw - 56, y, 56, 20), value, _style);
            }
            return y + 22;
        }

        static int SpeedIndex(double ts)
        {
            int best = 1; double bd = double.MaxValue;
            for (int i = 1; i < Speeds.Length; i++) { double d = System.Math.Abs(System.Math.Log(System.Math.Max(ts, 1e-3) / Speeds[i])); if (d < bd) { bd = d; best = i; } }
            return best;
        }

        void Build(WeatherSim w)
        {
            ref readonly var s = ref w.Snapshot;
            var sb = _sb;
            sb.Clear(); Clock(w.Clock.LocalHours); _time = sb.ToString();
            sb.Clear(); F(w.CoverageOverride, 2); _cov = sb.ToString();
            sb.Clear(); F(w.DensityOverride, 2); _dens = sb.ToString();
            sb.Clear(); if (_driver.WindDirOffsetDeg > 0) sb.Append('+'); F(_driver.WindDirOffsetDeg, 0); sb.Append('°'); _dir = sb.ToString();
            sb.Clear(); if (_runner != null && _runner.Sim != null) F(_runner.Sim.Ctl.Tws, 1); _spd = sb.ToString();

            sb.Clear();
            sb.Append(w.Climate.ToString()).Append("  ·  ").Append(s.PresetName ?? "").Append('\n');
            sb.Append("Day ").Append(s.DayOfYear).Append("   sun "); F(w.Sun.ElevationDeg, 1); sb.Append("° el, "); F(w.Sun.AzimuthDeg, 0); sb.Append("° az\n");
            sb.Append("Moon "); F(w.Moon.ElevationDeg, 1); sb.Append("° el, "); F(w.Moon.IlluminatedFraction * 100, 0); sb.Append("% lit\n");
            sb.Append("Sun beam "); Lux(s.Light.SunNormalLux); sb.Append("  global "); Lux(s.Light.GlobalHorizontalLux); sb.Append('\n');
            sb.Append("Sun "); F(s.Light.SunKelvin, 0); sb.Append(" K   air mass "); F(s.Light.AirMass, 1); sb.Append('\n');
            sb.Append("EV100 target "); F(s.Light.TargetEV100, 1);
            if (_sky != null && _sky.PhysicalApplied) { sb.Append("  now "); F(_sky.CurrentEV100, 1); }
            sb.Append('\n');
            sb.Append("Sky cover "); F(s.SkyCover * 100, 0); sb.Append("%   visibility "); F(s.VisibilityKm, 1); sb.Append(" km\n");
            sb.Append("Clouds drift "); F(s.CloudWindMs, 1); sb.Append(" m/s to "); F(s.CloudWindToAzDeg, 0); sb.Append("°\n");
            if (s.Mist > 0.02) { sb.Append("Mist "); F(s.Mist * 100, 0); sb.Append("%  "); }
            if (s.MarineLayer > 0.02) { sb.Append("Marine layer "); F(s.MarineLayer * 100, 0); sb.Append("%  "); }
            if (s.Rain > 0.02) { sb.Append("Rain "); F(s.Rain * 100, 0); sb.Append('%'); }
            sb.Append('\n');
            sb.Append("Boat gust ×"); F(_driver.LastGust, 2); sb.Append("  veer "); F(_driver.LastVeerDeg, 1); sb.Append('°');
            _text = sb.ToString();
        }

        void Clock(double h)
        {
            int m = (int)System.Math.Round(h * 60.0) % 1440; if (m < 0) m += 1440;
            int hh = m / 60, mm = m % 60;
            if (hh < 10) _sb.Append('0'); _sb.Append(hh).Append(':'); if (mm < 10) _sb.Append('0'); _sb.Append(mm);
        }

        void Lux(double lux)
        {
            if (lux >= 1000) { F(lux / 1000.0, 1); _sb.Append(" klx"); }
            else if (lux >= 1) { F(lux, 0); _sb.Append(" lx"); }
            else { F(lux, 2); _sb.Append(" lx"); }
        }

        void F(double v, int dp)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) { _sb.Append('?'); return; }
            long scale = dp == 0 ? 1 : dp == 1 ? 10 : 100;
            long n = (long)System.Math.Round(System.Math.Abs(v) * scale);
            if (v < 0 && n != 0) _sb.Append('-');
            _sb.Append(n / scale);
            if (dp > 0) { _sb.Append('.'); long f = n % scale; if (dp == 2 && f < 10) _sb.Append('0'); _sb.Append(f); }
        }
    }
}
