// WeatherDriver.cs — runs the pure C# weather sim (FoilLab.Sim.Weather.WeatherSim) for the loaded venue and couples it
// to the boat. Self-installs with SkyWeatherController on the same object (no scene edit) when a SimRunner exists.
//
//   Update (real time)   ticks the clock, sun / moon, air mass and the cloud decks, which advect with the wind aloft
//                        derived from the sim's own true wind (speed and direction at 10 m) by WindAloft.
//   FixedUpdate (-110)   before SimRunner (-100) steps the boat: under PhysicsModel.Realism only, the squall's gust front
//                        and the cumulus downdraughts at the boat's position scale and veer the true wind
//                        (FoilSim.WeatherGust / WeatherVeer). Legacy is left bit-identical, so the web parity tests hold.
//                        The F3 wind-direction scrub is a Realism-only veer added the same way; the waves keep the base
//                        direction (the sea takes time to swing round, and the wave model has no direction input here).
//
// Venue: GeoFrame gives latitude, longitude and the frame's bearing (north in the sim's web frame); the map profile adds
// the climate (Lake / Bay / Open Ocean), the elevation, the date, the UTC offset and the start hour.
using FoilLab.Sim;
using FoilLab.Sim.Weather;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    [DefaultExecutionOrder(-110)]
    public sealed class WeatherDriver : MonoBehaviour
    {
        [SerializeField] SimRunner runner;

        public WeatherSim Weather { get; } = new WeatherSim();
        /// <summary>The venue the sim is configured for ("" before the first configure).</summary>
        public string Venue { get; private set; } = "";
        public VenueClimate Climate => Weather.Climate;
        /// <summary>The map profile the venue was configured from (null when the map has none).</summary>
        public MapEnvironmentProfile Profile => _profileFor;
        /// <summary>Bumped on every (re)configure, so SkyWeatherController can pick up the profile's useSkyWeather.</summary>
        public int ConfigVersion { get; private set; }

        [Tooltip("Under Realism physics: let the squall gust front and the cumulus cells gust and veer the boat's true wind.")]
        public bool cloudGusts = true;
        /// <summary>F3: extra true-wind direction, degrees clockwise (Realism only).</summary>
        public float WindDirOffsetDeg;

        /// <summary>The surface gust factor and veer applied on the last fixed step (1 and 0 under Legacy).</summary>
        public double LastGust { get; private set; } = 1.0;
        public double LastVeerDeg { get; private set; }
        public double LastRain { get; private set; }

        MapEnvironmentController _maps;
        MapEnvironmentProfile _profileFor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => Build();

        // AfterSceneLoad fires once per run, but starting a race from the menu (FoilLabMenu, SailingSimUIHost) and restarting
        // load the scene again, which would leave the game without the physical sky: install into every loaded scene too
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void HookSceneLoads() { SceneManager.sceneLoaded -= SceneLoaded; SceneManager.sceneLoaded += SceneLoaded; }

        static void SceneLoaded(Scene s, LoadSceneMode m)
        {
            var go = Build();
            if (go != null && go.scene != s) SceneManager.MoveGameObjectToScene(go, s);
        }

        static GameObject Build()
        {
            if (FoilLabLaunch.DeferWorldForMenu) return null;
            if (FindFirstObjectByType<WeatherDriver>() != null || FindFirstObjectByType<SimRunner>() == null) return null;
            if (FoilLabLaunch.InGame && FoilLabLaunch.Game == "fantasy") return null;   // fantasy maps keep their baked palettes
            var go = new GameObject("FoilLab Sky & Weather");
            go.AddComponent<WeatherDriver>();
            go.AddComponent<SkyWeatherController>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            go.AddComponent<SkyWeatherPanel>();   // the F3 weather readout rides on BoatDebugHud, which is dev-only too
#endif
            return go;
        }

        /// <summary>The live driver, or null.</summary>
        public static WeatherDriver Instance { get; private set; }
        void OnDestroy() { if (ReferenceEquals(Instance, this)) Instance = null; }

        void Awake()
        {
            Instance = this;
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
            _maps = MapEnvironmentController.Instance;
            Configure(true);
        }

        /// <summary>Configure for the venue and profile now loaded; with <paramref name="resetClock"/> the date and start hour too.</summary>
        public void Configure(bool resetClock)
        {
            string lake = LakeId;
            var gf = GeoFrame.For(lake) ?? GeoFrame.For("cda") ?? new GeoFrame(47.67251, -116.80418, 100);
            var p = _maps != null ? _maps.Active : null;
            var climate = p != null ? p.climate : ClimateFor(lake);
            double north = (90.0 - gf.BearingDeg) * Mathf.Deg2Rad;   // CompassFrame: north = (sin θ, -cos θ) = GeoFrame.North
            Weather.Configure(climate, gf.Lat, gf.Lon, north, p != null ? p.elevationM : 0.0);
            if (resetClock)
            {
                double utc = p != null && p.utcOffsetHours > -13f ? p.utcOffsetHours : System.Math.Round(gf.Lon / 15.0);
                int doy = p != null && p.dayOfYear > 0 ? p.dayOfYear : 172;
                double start = p != null ? p.startHour : 10.0;
                Weather.Clock.Set(System.DateTime.UtcNow.Year, doy, start, utc);
            }
            // San Diego: the frame's breeze is WNW (292.5); veer it -42.5 deg to a WSW (250) wind so the starboard-tack beam reach (fastest point of sail) heads 160, down the downtown waterfront (the Embarcadero runs ~175 off the cruise piers, bending to ~130 past the Marriott marina)
            if (Venue != lake) WindDirOffsetDeg = lake == "sandiego" && !FoilLabLaunch.TestMode ? -97.5f : 0f;   // wind from 195: beam reach heads 105, the whole skyline (bearings 97-126 from the spawn) sits dead ahead in the frame
            Venue = lake; _profileFor = p; ConfigVersion++;
        }

        static string LakeId => string.IsNullOrEmpty(FoilLabLaunch.Lake) ? "cda" : FoilLabLaunch.Lake;

        static VenueClimate ClimateFor(string lake)
        {
            switch (lake)
            {
                case "ocean": return VenueClimate.OpenOcean;
                case "sfbay": case "goldengate": case "sydney": case "r2ak": return VenueClimate.Bay;
                default: return VenueClimate.InlandLake;
            }
        }

        // the sim's true wind at 10 m: speed (m/s) and the compass direction it blows toward (the web frame's -z)
        void SurfaceWind(out double speed10, out double toAzDeg)
        {
            var sim = runner != null ? runner.Sim : null;
            speed10 = sim != null ? sim.Ctl.Tws * SimMath.KT : 6.0;
            toAzDeg = Weather.Frame.Azimuth(0, -1);
            if (sim != null && sim.Model == PhysicsModel.Realism) toAzDeg += WindDirOffsetDeg;
        }

        void Update()
        {
            if (_maps == null) _maps = MapEnvironmentController.Instance;
            var p = _maps != null ? _maps.Active : null;
            string lake = LakeId;
            if (Venue != lake || !ReferenceEquals(p, _profileFor)) Configure(Venue != lake || _profileFor == null);   // the profile (date, start hour) may arrive a frame after Awake
            SurfaceWind(out double s, out double az);
            Weather.Tick(Time.deltaTime, s, az);
        }

        void FixedUpdate()
        {
            var sim = runner != null ? runner.Sim : null;
            if (sim == null) return;
            if (sim.Model != PhysicsModel.Realism)
            {   // Legacy: untouched (FoilSim ignores these outside Realism anyway)
                sim.WeatherGust = 1.0; sim.WeatherVeer = 0.0; LastGust = 1.0; LastVeerDeg = 0; LastRain = 0;
                return;
            }
            double g = 1.0, veer = 0.0, rain = 0.0;
            if (cloudGusts) Weather.SampleSurfaceGust(sim.St.Px, sim.St.Pz, out g, out veer, out rain);
            veer += WindDirOffsetDeg * Mathf.Deg2Rad;
            sim.WeatherGust = g; sim.WeatherVeer = veer;
            LastGust = g; LastVeerDeg = veer * Mathf.Rad2Deg; LastRain = rain;
        }

        void OnDisable()
        {
            var sim = runner != null ? runner.Sim : null;
            if (sim != null) { sim.WeatherGust = 1.0; sim.WeatherVeer = 0.0; }
        }
    }
}
