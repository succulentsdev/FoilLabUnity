// HdriSkyManager.cs — the HDRI sky presets (golden hour, dusk, afternoon) that replace the volumetric clouds, and the smoothing between
// them. The library asset (Resources/FoilLabHdriSky, built by FoilLab > Sky > Build HDRI Library) holds each cubemap with the sun's
// direction measured from the HDRI, so the directional light lands on the sun in the picture. SkyWeatherController reads Current* each
// frame and writes the HDRISky override, the sun light and the probe refresh. Swapping fades the sky out, swaps the cubemap, fades it in
// while the sun direction / colour / lux ease across; no allocation after the first frame.
using UnityEngine;

namespace FoilLab
{
    [System.Serializable]
    public sealed class HdriSkyPreset
    {
        public string name;
        public Cubemap cubemap;
        [Tooltip("Sun azimuth (deg, Unity yaw about +Y from +Z) and altitude measured from the HDRI's brightest disc, rotation 0.")]
        public float sunYawDeg, sunElevationDeg;
        [Tooltip("Sun colour temperature (K) and illuminance on a surface facing it (lux).")]
        public float sunKelvin = 5800f, sunLux = 90000f;
        [Tooltip("Upper-hemisphere sky illuminance (lux) the HDRI is scaled to.")]
        public float skyLux = 18000f;
        [Tooltip("Upper-hemisphere cosine-weighted irradiance of the cubemap at multiplier 1, sun disc excluded (measured offline).")]
        public float upperHemisphereIrradiance = 1f;
        [Tooltip("Scene EV100 the auto exposure is centred on for this preset.")]
        public float ev100 = 13f;
    }

    public sealed class HdriSkyManager : MonoBehaviour
    {
        public const string ResourceName = "FoilLabHdriSky";
        public HdriSkyLibrary library;
        [Tooltip("Preset shown at start (index into the library).")] public int startIndex = 0;
        [Tooltip("Seconds a swap takes: half to fade the old sky out, half to fade the new one in.")] public float swapSeconds = 2f;

        int _target = -1, _shown = -1; float _fade = 1f, _swapT = -1f;
        float _yaw, _elev, _kelvin, _sunLux, _ev; bool _init;

        public bool Ready => library != null && library.presets != null && library.presets.Length > 0 && library.presets[Mathf.Clamp(startIndex, 0, library.presets.Length - 1)].cubemap != null;
        public int Index => _target;
        public int Count => library != null && library.presets != null ? library.presets.Length : 0;
        /// <summary>The preset being swapped to (or shown).</summary>
        public HdriSkyPreset Current => _target >= 0 && library != null ? library.presets[_target] : null;
        public HdriSkyPreset Shown => _shown >= 0 ? library.presets[_shown] : null;
        /// <summary>0..1 sky brightness factor while swapping.</summary>
        public float Fade => _fade;
        public float CurrentSunYaw => _yaw; public float CurrentSunElevation => _elev;
        public float CurrentKelvin => _kelvin; public float CurrentSunLux => _sunLux; public float CurrentEV100 => _ev;
        /// <summary>Set by the controller to refresh reflection probes after a swap or a preset change.</summary>
        public bool RefreshProbes { get; private set; }
        public void AckProbes() => RefreshProbes = false;

        public Vector3 SunDirection
        {
            get
            {
                float y = _yaw * Mathf.Deg2Rad, e = _elev * Mathf.Deg2Rad, c = Mathf.Cos(e);
                return new Vector3(c * Mathf.Sin(y), Mathf.Sin(e), c * Mathf.Cos(y));
            }
        }

        public void Init()
        {
            if (library == null) library = Resources.Load<HdriSkyLibrary>(ResourceName);
        }

        public void SetPreset(int i, bool instant = false)
        {
            if (!Ready) return;
            i = ((i % Count) + Count) % Count;
            if (i == _target && _init) return;
            _target = i;
            if (instant || !_init) { Snap(); return; }
            _swapT = 0f;
        }

        public void Next() => SetPreset(_target + 1);

        void Snap()
        {
            var p = library.presets[_target];
            _shown = _target; _yaw = p.sunYawDeg; _elev = p.sunElevationDeg; _kelvin = p.sunKelvin; _sunLux = p.sunLux; _ev = p.ev100;
            _fade = 1f; _swapT = -1f; _init = true; RefreshProbes = true;
        }

        /// <summary>Advance the swap. Call once per frame before reading Current*.</summary>
        public void Tick(float dt)
        {
            if (!Ready) return;
            if (!_init) SetPreset(startIndex, true);
            if (_swapT < 0f) return;
            var p = library.presets[_target];
            _swapT += dt / Mathf.Max(swapSeconds, 0.05f);
            float k = 1f - Mathf.Exp(-dt * 3f / Mathf.Max(swapSeconds, 0.05f));
            _yaw = Mathf.LerpAngle(_yaw, p.sunYawDeg, k); _elev = Mathf.Lerp(_elev, p.sunElevationDeg, k);
            _kelvin = Mathf.Lerp(_kelvin, p.sunKelvin, k); _sunLux = Mathf.Lerp(_sunLux, p.sunLux, k); _ev = Mathf.Lerp(_ev, p.ev100, k);
            if (_swapT < 0.5f) _fade = 1f - _swapT * 2f;
            else
            {
                if (_shown != _target) { _shown = _target; RefreshProbes = true; }
                _fade = Mathf.Min((_swapT - 0.5f) * 2f, 1f);
            }
            if (_swapT >= 1f) { Snap(); }
        }
    }
}
