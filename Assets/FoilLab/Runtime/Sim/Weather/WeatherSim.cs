// WeatherSim.cs — the weather for one venue: clock, Sun and Moon, light levels, air mass, wind aloft, cloud decks and
// squalls, eased toward the active preset (a day script by default, or a fixed weather from the F3 panel).
//
// Tick once per rendered frame with the real frame time and the sailing sim's mean surface wind. The surface wind comes
// in, never goes out, except through SampleSurfaceGust, which the presentation applies to the sailing sim only under the
// Realism physics model (Legacy keeps the web build's wind bit for bit, so the golden parity tests are untouched).
// Pure C#: no UnityEngine, no allocation in Tick or any query.
using System;

namespace FoilLab.Sim.Weather
{
    /// <summary>The weather's state this frame in a flat form for the renderer and the HUD (web-frame vectors).</summary>
    public struct WeatherSnapshot
    {
        public double LocalHours; public int DayOfYear; public int Year;
        public SunState Sun; public MoonState Moon; public LightState Light;
        /// <summary>Unit vectors toward the Sun / Moon, web frame.</summary>
        public double SunX, SunY, SunZ, MoonX, MoonY, MoonZ;
        public double SkyCover, CloudOpacity;
        public double VisibilityKm, MeanFreePathM, HazeScaleHeightM;
        public double Rain, Mist, MarineLayer;
        /// <summary>Wind at the cumulus deck, m/s, and the direction it blows toward (compass degrees).</summary>
        public double CloudWindMs, CloudWindToAzDeg;
        public WeatherKind Kind;
        public string PresetName;
    }

    public sealed class WeatherSim
    {
        public readonly SimClock Clock = new SimClock();
        public readonly AtmosphericState Atmosphere = new AtmosphericState();
        public readonly WindAloft Wind = new WindAloft();
        public readonly CloudSystemState Clouds;
        public CompassFrame Frame;
        public double LatitudeDeg = 47.67, LongitudeDeg = -116.78;
        public VenueClimate Climate { get; private set; }
        public WeatherKind Kind { get; private set; }

        public SunState Sun;
        public MoonState Moon;
        public LightState Light;
        public WeatherSnapshot Snapshot;

        /// <summary>Weather-time constant (seconds) the state eases toward the script with.</summary>
        public double EaseSeconds = 180.0;
        /// <summary>Real-time constant (seconds) of the blend after a change from the panel.</summary>
        public double ManualBlendSeconds = 2.5;
        /// <summary>Panel overrides of total cloud cover and density, negative = off.</summary>
        public double CoverageOverride = -1, DensityOverride = -1;
        /// <summary>Surface wind last seen: 10 m speed (m/s) and the direction it blows toward (compass degrees).</summary>
        public double SurfaceSpeedMs = 6.0, SurfaceToAzDeg = 0.0;

        DayScript _script;
        readonly WeatherPreset _target = new WeatherPreset();
        readonly WeatherPreset _current = new WeatherPreset();
        bool _primed;
        double _fastBlendLeft;
        bool _squallArmed;

        public WeatherPreset Current => _current;
        public WeatherPreset Target => _target;
        public DayScript Script => _script;

        public WeatherSim(uint cloudSeed = 20261211u)
        {
            Clouds = new CloudSystemState(CloudSystemState.DefaultPeriodM, cloudSeed);
            Configure(VenueClimate.InlandLake, LatitudeDeg, LongitudeDeg, 0, 0);
        }

        /// <summary>Set the venue: climate, place, map orientation (radians, see CompassFrame) and height above sea level.</summary>
        public void Configure(VenueClimate climate, double latDeg, double lonDeg, double northAngleRad, double elevationM)
        {
            Climate = climate; LatitudeDeg = latDeg; LongitudeDeg = lonDeg;
            Frame = new CompassFrame(northAngleRad);
            Atmosphere.ElevationM = elevationM;
            Atmosphere.RayleighScale = Math.Exp(-Math.Max(elevationM, 0) / 8434.0);
            Wind.SetSurface(false, latDeg);
            if (climate == VenueClimate.InlandLake) { Wind.Alpha = 0.13; Wind.VeerAcrossBoundaryLayerDeg = 20; Wind.BoundaryLayerTopM = 1200; }
            else if (climate == VenueClimate.Bay) { Wind.Alpha = 0.12; Wind.VeerAcrossBoundaryLayerDeg = 15; Wind.BoundaryLayerTopM = 500; }
            else { Wind.Alpha = 0.11; Wind.VeerAcrossBoundaryLayerDeg = 12; Wind.BoundaryLayerTopM = 800; }
            _script = WeatherPresets.ScriptFor(climate);
            SetKind(Kind);
            _primed = false;
        }

        /// <summary>Pick the weather: Auto follows the venue's day script; the others hold a fixed weather.</summary>
        public void SetKind(WeatherKind k)
        {
            Kind = k;
            _fastBlendLeft = 8.0;
        }

        /// <summary>Advance by <paramref name="realDt"/> seconds of real time with the sailing sim's surface wind.</summary>
        public void Tick(double realDt, double surfaceSpeed10, double surfaceToAzDeg)
        {
            if (!(realDt >= 0) || double.IsInfinity(realDt)) realDt = 0;
            SurfaceSpeedMs = Math.Max(surfaceSpeed10, 0); SurfaceToAzDeg = surfaceToAzDeg;
            double dtW = Clock.Advance(realDt);

            // ---- targets --------------------------------------------------------------------------------------
            var fixedP = WeatherPresets.Fixed(Climate, Kind);
            if (fixedP != null) _target.CopyFrom(fixedP); else _script.Evaluate(Clock.LocalHours, _target);
            ApplyOverrides(_target);
            if (!_primed) { _current.CopyFrom(_target); _primed = true; }
            else
            {
                double k;
                if (_fastBlendLeft > 0) { _fastBlendLeft -= realDt; k = 1.0 - Math.Exp(-realDt / ManualBlendSeconds); }
                else k = 1.0 - Math.Exp(-dtW / EaseSeconds);
                if (k > 0) _current.Blend(_current, _target, k);
            }

            // ---- sky bodies ------------------------------------------------------------------------------------
            double jd = Clock.JulianDay;
            SolarPosition.Compute(jd, LatitudeDeg, LongitudeDeg, out Sun);
            LunarPosition.Compute(jd, LatitudeDeg, LongitudeDeg, in Sun, out Moon);

            // ---- air mass and moisture -------------------------------------------------------------------------
            var a = Atmosphere; var c = _current;
            a.AirTempC = c.AirTempC; a.WaterTempC = c.WaterTempC;
            a.RelativeHumidity = AtmosphericState.RelativeHumidityFor(c.AirTempC, Math.Min(c.DewPointC, c.AirTempC));
            a.LinkeTurbidity = c.Linke; a.Aerosol = c.Aerosol; a.DryVisibilityKm = c.DryVisibilityKm;
            a.MarineLayer = c.MarineLayer; a.MarineLayerBaseM = c.MarineBaseM; a.MarineLayerTopM = c.MarineTopM;
            double spread = c.AirTempC - Math.Min(c.DewPointC, c.AirTempC);
            double radiationMist = Astro.Smooth(3.0, 0.6, spread) * Astro.Smooth(7.0, 2.5, SurfaceSpeedMs) * Astro.Smooth(-1.0, 2.0, c.WaterTempC - c.AirTempC);
            a.Mist = Math.Max(c.Mist, radiationMist);
            a.MistTopM = 12.0 + 35.0 * a.Mist;
            a.Turbulence = c.Turbulence * (0.4 + 0.6 * Math.Max(Astro.SinD(Sun.TrueElevationDeg), 0));
            a.UpdateDerived();

            // ---- clouds ----------------------------------------------------------------------------------------
            var cl = Clouds;
            SetLayer(cl.Cumulus, c.CuCover, c.CuDensity, c.CuBaseM > 0 ? c.CuBaseM : Astro.Clamp(a.CondensationLevelM, 400, 2600), c.CuThickM);
            SetLayer(cl.Stratus, c.StCover, c.StDensity, c.StBaseM, c.StThickM);
            SetLayer(cl.Altocumulus, c.AcCover, c.AcDensity, c.AcBaseM, 450);
            SetLayer(cl.Cirrus, c.CiCover, c.CiDensity, c.CiBaseM, 700);
            cl.Advance(dtW, Frame, Wind, SurfaceSpeedMs, SurfaceToAzDeg);
            UpdateSquall(c.Squall);
            cl.Squall.Surface(-cl.Cumulus.OffsetX, -cl.Cumulus.OffsetZ, Wind.Hemisphere, out _, out _, out double rainHere);
            a.Rain = rainHere;
            a.UpdateDerived();

            // ---- light ---------------------------------------------------------------------------------------
            Illuminance.Compute(in Sun, in Moon, Clock.DayOfYear, a.LinkeTurbidity, cl.SkyCover(), cl.MeanOpacity(), out Light);

            FillSnapshot();
        }

        void ApplyOverrides(WeatherPreset p)
        {
            if (CoverageOverride >= 0)
            {
                // scale every deck so the total sky cover matches the override, keeping the preset's mix
                double total = 1.0 - (1.0 - p.CuCover) * (1.0 - p.StCover) * (1.0 - p.AcCover) * (1.0 - p.CiCover);
                if (total < 0.02) { p.CuCover = CoverageOverride; }
                else
                {
                    double s = CoverageOverride / total;
                    p.CuCover = Astro.Clamp(p.CuCover * s, 0, 1); p.StCover = Astro.Clamp(p.StCover * s, 0, 1);
                    p.AcCover = Astro.Clamp(p.AcCover * s, 0, 1); p.CiCover = Astro.Clamp(p.CiCover * s, 0, 1);
                }
            }
            if (DensityOverride >= 0)
            {
                p.CuDensity = DensityOverride; p.StDensity = DensityOverride; p.AcDensity = DensityOverride * 0.8; p.CiDensity = DensityOverride * 0.6;
            }
        }

        static void SetLayer(CloudLayer l, double cover, double density, double baseM, double thickM)
        {
            l.Coverage = Astro.Clamp(cover, 0, 1); l.Density = Astro.Clamp(density, 0, 1);
            l.BaseM = Math.Max(baseM, 0); l.ThicknessM = Math.Max(thickM, 50);
        }

        // lay a squall line upwind of the course when one is wanted; re-lay it after it has passed
        void UpdateSquall(double want)
        {
            var sq = Clouds.Squall; var cu = Clouds.Cumulus;
            double ox = -cu.OffsetX, oz = -cu.OffsetZ;            // the world origin in the cumulus frame
            if (want > 0.05)
            {
                bool passed = _squallArmed && sq.Distance(ox, oz) < -sq.RainWidthM * 3.5;
                if (!_squallArmed || passed)
                {
                    double vx = cu.DriftX, vz = cu.DriftZ, v = Math.Sqrt(vx * vx + vz * vz);
                    if (v < 0.1) Frame.Dir(SurfaceToAzDeg + Wind.VeerAt(cu.MidHeightM), out vx, out vz); else { vx /= v; vz /= v; }
                    sq.AxisX = vx; sq.AxisZ = vz;
                    double along = ox * vx + oz * vz;
                    sq.FrontAlongM = along - 7000.0;                // seven km upwind of the course
                    _squallArmed = true;
                }
            }
            else if (sq.Intensity < 0.01) _squallArmed = false;
            sq.Intensity = Astro.Clamp(want, 0, 1);
        }

        /// <summary>
        /// Surface wind factor (×) and veer (radians, + clockwise looking down) at web-frame point (x, z) from the weather:
        /// the squall's gust front and the downdraughts / lulls under cumulus cells. Apply under Realism physics only.
        /// </summary>
        public void SampleSurfaceGust(double x, double z, out double factor, out double veerRad, out double rain)
        {
            var cu = Clouds.Cumulus;
            double lx = x - cu.OffsetX, lz = z - cu.OffsetZ;
            Clouds.Squall.Surface(lx, lz, Wind.Hemisphere, out double g, out veerRad, out rain);
            // convective cells: deeper cumulus mix stronger gusts down; lulls between the cells
            double depth = Astro.Smooth(600.0, 2200.0, cu.ThicknessM) * cu.Density;
            double cell = cu.Coverage > 0.02 ? cu.LocalCoverage(lx, lz) - cu.Coverage : 0.0;
            factor = Math.Max(g * (1.0 + 0.14 * depth * cell), 0.2);
        }

        /// <summary>Fraction of the direct sunlight reaching web-frame point (x, z).</summary>
        public double SunTransmittanceAt(double x, double z) => Clouds.SunTransmittanceAt(x, z, Snapshot.SunX, Snapshot.SunY, Snapshot.SunZ);

        void FillSnapshot()
        {
            ref var s = ref Snapshot;
            s.LocalHours = Clock.LocalHours; s.DayOfYear = Clock.DayOfYear; s.Year = Clock.Year;
            s.Sun = Sun; s.Moon = Moon; s.Light = Light;
            Frame.Dir3(Sun.AzimuthDeg, Sun.ElevationDeg, out s.SunX, out s.SunY, out s.SunZ);
            Frame.Dir3(Moon.AzimuthDeg, Moon.ElevationDeg, out s.MoonX, out s.MoonY, out s.MoonZ);
            s.SkyCover = Clouds.SkyCover(); s.CloudOpacity = Clouds.MeanOpacity();
            s.VisibilityKm = Atmosphere.VisibilityKm; s.MeanFreePathM = Atmosphere.MeanFreePathM; s.HazeScaleHeightM = Atmosphere.HazeScaleHeightM;
            s.Rain = Atmosphere.Rain; s.Mist = Atmosphere.Mist; s.MarineLayer = Atmosphere.MarineLayer;
            var cu = Clouds.Cumulus;
            s.CloudWindMs = Math.Sqrt(cu.DriftX * cu.DriftX + cu.DriftZ * cu.DriftZ);
            s.CloudWindToAzDeg = s.CloudWindMs > 1e-6 ? Frame.Azimuth(cu.DriftX, cu.DriftZ) : SurfaceToAzDeg;
            s.Kind = Kind; s.PresetName = _current.Name;
        }
    }
}
