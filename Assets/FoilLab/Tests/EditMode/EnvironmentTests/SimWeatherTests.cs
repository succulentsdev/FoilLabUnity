// SimWeatherTests.cs — Phase 4 tests for the pure C# weather sim (Runtime/Sim/Weather): solar and lunar positions
// against an independent ephemeris (PyEphem 4.1, VSOP87 / ELP2000), sunrise / sunset and twilight times, Meeus'
// worked lunar example, light levels, cloud cover statistics, wind-to-cloud advection with shear and veer, shadow
// parallax, squall gust fronts, the Realism-only gust coupling, and a zero-allocation tick.
// No UnityEngine: these also run outside the editor (the dotnet harness used to develop them).
using System;
using FoilLab.Sim;
using FoilLab.Sim.Weather;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class SimWeatherTests
    {
        // ---- reference positions (PyEphem, UT; apparent alt includes refraction at 1010 hPa, 10 °C) ------------------
        // name, lat, lon, Y, M, D, UT hours, sun az, sun alt, moon az, moon alt (topocentric, refracted), moon illuminated
        static readonly object[] Ephem =
        {
            new object[] { "CdA solstice", 47.67, -116.78, 2026, 6, 21, 20.0, 186.1276, 65.6745, 94.7549, 1.1085, 0.4950 },
            new object[] { "CdA winter morning", 47.67, -116.78, 2026, 12, 21, 16.5, 135.9747, 6.6011, 348.8122, -18.2339, 0.9165 },
            new object[] { "SF equinox", 37.87, -122.31, 2026, 3, 20, 23.25, 238.2249, 34.3146, 225.5380, 57.8419, 0.0494 },
            new object[] { "Sydney summer", -33.86, 151.21, 2026, 1, 15, 2.0, 4.6592, 77.2512, 267.0756, 50.6711, 0.1295 },
            new object[] { "Ocean night", 36.0, -128.0, 2026, 9, 26, 8.0, 349.8055, -54.8762, 178.8927, 55.2525, 0.9980 },
            new object[] { "Garda dawn", 45.65, 10.70, 2026, 7, 4, 5.1666667, 71.6611, 14.2631, 221.8353, 21.8529, 0.8412 },
        };

        static double AngDiff(double a, double b) => Math.Abs(Astro.Wrap180(a - b));

        [TestCaseSource(nameof(Ephem))]
        public void SunMatchesEphemeris(string name, double lat, double lon, int y, int m, int d, double ut,
            double sunAz, double sunAlt, double moonAz, double moonAlt, double illum)
        {
            double jd = Astro.JulianDay(y, m, d, ut);
            SolarPosition.Compute(jd, lat, lon, out var s);
            Assert.Less(AngDiff(s.AzimuthDeg, sunAz), 0.05, name + " sun azimuth");
            if (sunAlt > -1) Assert.AreEqual(sunAlt, s.ElevationDeg, 0.05, name + " sun elevation");
            else Assert.AreEqual(sunAlt, s.TrueElevationDeg, 0.05, name + " sun elevation (below the horizon)");
        }

        [TestCaseSource(nameof(Ephem))]
        public void MoonMatchesEphemeris(string name, double lat, double lon, int y, int m, int d, double ut,
            double sunAz, double sunAlt, double moonAz, double moonAlt, double illum)
        {
            double jd = Astro.JulianDay(y, m, d, ut);
            SolarPosition.Compute(jd, lat, lon, out var s);
            LunarPosition.Compute(jd, lat, lon, in s, out var mo);
            double alt = mo.ElevationDeg;
            Assert.Less(AngDiff(mo.AzimuthDeg, moonAz) * Math.Cos(moonAlt * Astro.D2R), 0.25, name + " moon azimuth");
            Assert.AreEqual(moonAlt, alt, 0.25, name + " moon elevation");
            Assert.AreEqual(illum, mo.IlluminatedFraction, 0.01, name + " illuminated fraction");
        }

        [Test]
        public void MeeusExample47a()
        {
            // 1992 April 12, 0h TD: λ = 133.162655°, β = −3.229126°, Δ = 368409.7 km
            double t = Astro.Centuries(2448724.5);
            LunarPosition.Ecliptic(t, out double lam, out double beta, out double dist);
            Assert.AreEqual(133.162655, lam, 0.01);
            Assert.AreEqual(-3.229126, beta, 0.01);
            Assert.AreEqual(368409.7, dist, 30);
        }

        [Test]
        public void MoonPhasesAtKnownFullAndNew()
        {
            // full Moon 2026-06-29 23:57 UT, new Moon 2026-06-15 02:54 UT (PyEphem)
            double jdFull = Astro.JulianDay(2026, 6, 29, 23.95), jdNew = Astro.JulianDay(2026, 6, 15, 2.9);
            SolarPosition.Compute(jdFull, 0, 0, out var s1); LunarPosition.Compute(jdFull, 0, 0, in s1, out var full);
            SolarPosition.Compute(jdNew, 0, 0, out var s2); LunarPosition.Compute(jdNew, 0, 0, in s2, out var nw);
            Assert.Greater(full.IlluminatedFraction, 0.995);
            Assert.AreEqual(0.5, full.SynodicPhase, 0.003);
            Assert.Less(nw.IlluminatedFraction, 0.005);
            Assert.Less(Math.Min(nw.SynodicPhase, 1 - nw.SynodicPhase), 0.003);
            // a week after new it is waxing, near first quarter
            double jdQ = jdNew + 7.4;
            SolarPosition.Compute(jdQ, 0, 0, out var s3); LunarPosition.Compute(jdQ, 0, 0, in s3, out var q);
            Assert.IsTrue(q.Waxing);
            Assert.AreEqual(0.5, q.IlluminatedFraction, 0.1);
        }

        // name, lat, lon, Y, M, D, sunrise UT h, sunset UT h, civil dawn UT h, civil dusk UT h (relative to 0h of the date).
        // PyEphem, Sun centre at −0°50′ (refraction + semidiameter, the USNO convention) and at −6°.
        static readonly object[] RiseSetCases =
        {
            new object[] { "CdA solstice", 47.67, -116.78, 2026, 6, 21, 11.818205, 27.815176, 11.137513, 28.495803 },
            new object[] { "SF winter solstice", 37.87, -122.31, 2026, 12, 21, 15.355389, 24.893702, 14.864020, 25.385070 },
            new object[] { "Sydney equinox", -33.86, 151.21, 2026, 3, 20, -4.034016, 8.115663, -4.449550, 8.530500 },
        };

        [TestCaseSource(nameof(RiseSetCases))]
        public void SunriseSunsetAndCivilTwilightWithinAMinute(string name, double lat, double lon, int y, int m, int d,
            double rise, double set, double dawn, double dusk)
        {
            int doy = Astro.DayOfYear(y, m, d);
            Assert.IsTrue(SolarPosition.RiseSet(y, doy, lat, lon, SolarPosition.SunriseDepressionDeg, out double r, out double s), name);
            Assert.AreEqual(rise, r, 1.0 / 60, name + " sunrise");
            Assert.AreEqual(set, s, 1.0 / 60, name + " sunset");
            Assert.IsTrue(SolarPosition.RiseSet(y, doy, lat, lon, 6.0, out double cr, out double cs), name);
            Assert.AreEqual(dawn, cr, 1.0 / 60, name + " civil dawn");
            Assert.AreEqual(dusk, cs, 1.0 / 60, name + " civil dusk");
        }

        [Test]
        public void TwilightPhasesAndPolarDay()
        {
            Assert.AreEqual(TwilightPhase.Day, SolarPosition.PhaseOf(5));
            Assert.AreEqual(TwilightPhase.Day, SolarPosition.PhaseOf(-0.5));
            Assert.AreEqual(TwilightPhase.Civil, SolarPosition.PhaseOf(-3));
            Assert.AreEqual(TwilightPhase.Nautical, SolarPosition.PhaseOf(-9));
            Assert.AreEqual(TwilightPhase.Astronomical, SolarPosition.PhaseOf(-15));
            Assert.AreEqual(TwilightPhase.Night, SolarPosition.PhaseOf(-25));
            // midsummer at 70° N: the Sun never sets
            Assert.IsFalse(SolarPosition.RiseSet(2026, 172, 70, 20, SolarPosition.SunriseDepressionDeg, out _, out _));
            // the clock walks through the phases in order at Coeur d'Alene on the equinox
            var clock = new SimClock(); clock.Set(2026, 79, 4.0, -7);
            var seen = TwilightPhase.Night; int changes = 0;
            for (int i = 0; i < 240; i++)
            {
                clock.AddHours(1.0 / 60);
                SolarPosition.Compute(clock.JulianDay, 47.67, -116.78, out var s);
                if (s.Phase != seen) { Assert.AreEqual((int)seen - 1, (int)s.Phase, "dawn steps one phase at a time"); seen = s.Phase; changes++; }
            }
            Assert.AreEqual(4, changes);
            Assert.AreEqual(TwilightPhase.Day, seen);
        }

        [Test]
        public void LightLevelsArePhysical()
        {
            var moon = new MoonState { GeocentricElevationDeg = -30, DistanceKm = 384400, PhaseAngleDeg = 180 };
            var sun = new SunState { TrueElevationDeg = 65, ElevationDeg = 65 };
            Illuminance.Compute(in sun, in moon, 172, 3.0, 0, 0, out var noon);
            Assert.That(noon.SunNormalLux, Is.InRange(85000, 115000), "clear midsummer noon beam");
            Assert.That(noon.SkyDiffuseLux, Is.InRange(7000, 20000), "clear-sky diffuse");
            Assert.That(noon.TargetEV100, Is.InRange(14.5, 15.8), "sunny-16 exposure");
            Assert.That(noon.SunKelvin, Is.InRange(5500, 6000));

            Illuminance.Compute(in sun, in moon, 172, 3.0, 1.0, 1.0, out var overcast);
            Assert.That(overcast.GlobalHorizontalLux, Is.InRange(10000, 40000), "overcast noon");

            var low = new SunState { TrueElevationDeg = 2, ElevationDeg = 2.3 };
            Illuminance.Compute(in low, in moon, 172, 3.0, 0, 0, out var sunset);
            Assert.Less(sunset.SunNormalLux, noon.SunNormalLux * 0.4);
            Assert.That(sunset.SunKelvin, Is.InRange(2000, 3400), "a low sun is warm");

            var full = new MoonState { GeocentricElevationDeg = 60, DistanceKm = 384400, PhaseAngleDeg = 0 };
            var night = new SunState { TrueElevationDeg = -40, ElevationDeg = -40 };
            Illuminance.Compute(in night, in full, 172, 3.0, 0, 0, out var moonlit);
            Assert.That(moonlit.MoonNormalLux, Is.InRange(0.1, 0.3), "full moon, high");
            Assert.That(moonlit.TargetEV100, Is.InRange(-4.5, -1.5), "moonlight exposure");
            Illuminance.Compute(in night, in moon, 172, 3.0, 0, 0, out var dark);
            Assert.Less(dark.GlobalHorizontalLux, 0.01);

            // the twilight sky dims steadily
            double prev = double.MaxValue;
            for (double h = 5; h >= -18; h -= 1)
            {
                var s = new SunState { TrueElevationDeg = h, ElevationDeg = h };
                Illuminance.Compute(in s, in moon, 172, 3.0, 0, 0, out var l);
                Assert.Less(l.GlobalHorizontalLux, prev, "monotonic at " + h);
                prev = l.GlobalHorizontalLux;
            }
        }

        [Test]
        public void CloudCoverMatchesRequestedCoverage()
        {
            var cs = new CloudSystemState();
            foreach (CloudGenus g in new[] { CloudGenus.Cumulus, CloudGenus.Altocumulus })
            {
                var l = cs.Layers[(int)g];
                foreach (double cover in new[] { 0.1, 0.3, 0.5, 0.7, 0.9 })
                {
                    l.Coverage = cover;
                    int n = 0, hit = 0;
                    for (int j = 0; j < 120; j++)
                        for (int i = 0; i < 120; i++) { n++; if (l.LocalCoverage(i * 331.0 + 7, j * 347.0 + 3) > 0.5) hit++; }
                    Assert.AreEqual(cover, hit / (double)n, 0.06, g + " " + cover);
                }
            }
        }

        [Test]
        public void CloudFieldTilesSeamlessly()
        {
            var l = new CloudSystemState().Cumulus; l.Coverage = 0.4;
            double p = l.PeriodM;
            for (int k = 0; k < 50; k++)
            {
                double x = k * 913.7, z = k * 271.3;
                Assert.AreEqual(l.LocalCoverage(x, z), l.LocalCoverage(x + p, z - 2 * p), 1e-9);
            }
        }

        [Test]
        public void CloudsDriftDownwindFasterAndVeeredAloft()
        {
            var w = new WeatherSim();
            w.Configure(VenueClimate.InlandLake, 47.67, -116.78, 0, 650);
            w.SetKind(WeatherKind.FairCumulus);
            w.Clock.Set(2026, 172, 12.0, -7);
            const double speed = 6.0, toAz = 0.0;                 // a southerly: blowing toward north (web −z)
            w.Tick(0.016, speed, toAz);
            var cu = w.Clouds.Cumulus;
            double x0 = cu.OffsetX, z0 = cu.OffsetZ;
            for (int i = 0; i < 600; i++) w.Tick(0.1, speed, toAz);     // one minute
            double dx = cu.OffsetX - x0, dz = cu.OffsetZ - z0;
            if (Math.Abs(dx) > cu.PeriodM / 2) dx -= Math.Sign(dx) * cu.PeriodM;
            if (Math.Abs(dz) > cu.PeriodM / 2) dz -= Math.Sign(dz) * cu.PeriodM;
            double v = Math.Sqrt(dx * dx + dz * dz) / 60.0;
            Assert.Greater(v, speed * 1.3, "the cumulus deck runs faster than the surface wind");
            Assert.Less(v, speed * 3.0);
            double az = w.Frame.Azimuth(dx, dz);
            double veer = Astro.Wrap180(az - toAz);
            Assert.That(veer, Is.InRange(5.0, 30.0), "northern hemisphere: the wind veers with height");
            Assert.Less(dz, 0, "drifts toward north (web −z)");

            // southern hemisphere backs
            w.Configure(VenueClimate.Bay, -33.86, 151.21, 0, 0);
            w.SetKind(WeatherKind.FairCumulus);
            Assert.Less(w.Wind.VeerAt(1500), 0);

            // cirrus outruns cumulus
            Assert.Greater(w.Wind.SpeedAt(speed, 8500), w.Wind.SpeedAt(speed, 1500));
        }

        [Test]
        public void ShadowsFallDownSun()
        {
            var cs = new CloudSystemState();
            var cu = cs.Cumulus; cu.Coverage = 0.3; cu.Density = 1; cu.BaseM = 1000; cu.ThicknessM = 1000;
            // find a dense cloud cell over the origin of the layer frame
            double cx = 0, cz = 0, best = 0;
            for (int j = 0; j < 40; j++) for (int i = 0; i < 40; i++)
                {
                    double c = cu.LocalCoverage(i * 200.0, j * 200.0);
                    if (c > best) { best = c; cx = i * 200.0; cz = j * 200.0; }
                }
            Assert.Greater(best, 0.95);
            // overhead sun: the shadow is under the cloud
            Assert.Less(cs.SunTransmittanceAt(cx, cz, 0, 1, 0), 0.3);
            // sun 45° up toward +x: the water lit through that cloud lies 1500 m to −x of it (down-sun)
            double s = Math.Sqrt(0.5);
            Assert.Less(cs.SunTransmittanceAt(cx - 1500, cz, s, s, 0), 0.3);
            Assert.AreEqual(cs.SunTransmittanceAt(cx - 1500, cz, s, s, 0), cs.SunTransmittanceAt(cx, cz, 0, 1, 0), 1e-9);
        }

        [Test]
        public void SquallGustFrontLeadsTheRain()
        {
            var sq = new SquallFront { Intensity = 1, AxisX = 0, AxisZ = -1, FrontAlongM = 0 };
            // along = −z: ahead of the front (downwind) is −z
            sq.Surface(0, -900, 1, out double gFront, out double veerFront, out double rainFront);
            sq.Surface(0, 1500, 1, out double gRain, out double veerRain, out double rainCore);
            sq.Surface(0, -6000, 1, out double gClear, out _, out double rainClear);
            Assert.Greater(gFront, 1.3, "gust front");
            Assert.Greater(veerFront, 0, "veers (NH)");
            Assert.AreEqual(1.0, gClear, 1e-6, "calm ahead of the outflow");
            Assert.Less(rainFront, 0.2);
            Assert.Greater(rainCore, 0.6, "rain curtain behind the front");
            Assert.AreEqual(0, rainClear, 1e-6);
            Assert.Greater(sq.Cloud(0, 1500), 0.8);
        }

        [Test]
        public void SquallPassesTheCourseAndGustsTheBoat()
        {
            var w = new WeatherSim();
            w.Configure(VenueClimate.InlandLake, 47.67, -116.78, 0, 650);
            w.Clock.Set(2026, 172, 15.0, -7);
            w.SetKind(WeatherKind.Squall);
            double maxG = 0, maxRain = 0;
            for (int i = 0; i < 20 * 60 * 10; i++)               // 20 minutes at 10 Hz
            {
                w.Tick(0.1, 7.0, 0.0);
                w.SampleSurfaceGust(0, 0, out double g, out _, out double r);
                maxG = Math.Max(maxG, g); maxRain = Math.Max(maxRain, r);
            }
            Assert.Greater(maxG, 1.3, "the gust front reaches the course");
            Assert.Greater(maxRain, 0.5, "then the rain");
        }

        [Test]
        public void WeatherGustOnlyUnderRealism()
        {
            var c = new SimControls { Tws = 14, Twa = 100, MainSheet = 80, JibSheet = 80, CrewMode = CrewMode.Trapeze, Foil = FoilType.J };
            SimOutput Run(PhysicsModel model, double gust, double veer)
            {
                var s = new FoilSim("nacra17", c, null, new ResetOptions { Model = model });
                s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 6 });
                s.WeatherGust = gust; s.WeatherVeer = veer;
                SimOutput o = null;
                for (int i = 0; i < 240; i++) o = s.Step(1.0 / 120);
                return o;
            }
            var a = Run(PhysicsModel.Legacy, 1.0, 0.0);
            var b = Run(PhysicsModel.Legacy, 1.5, 0.3);
            Assert.AreEqual(a.Px, b.Px, 0.0, "Legacy ignores the weather: bit-identical");
            Assert.AreEqual(a.SpeedKt, b.SpeedKt, 0.0);
            var r1 = Run(PhysicsModel.Realism, 1.0, 0.0);
            var r2 = Run(PhysicsModel.Realism, 1.5, 0.0);
            Assert.AreNotEqual(r1.SpeedKt, r2.SpeedKt, "Realism feels the gust");
        }

        [Test]
        public void DayScriptsAreContinuous()
        {
            var p = new WeatherPreset(); var q = new WeatherPreset();
            foreach (VenueClimate c in new[] { VenueClimate.InlandLake, VenueClimate.Bay, VenueClimate.OpenOcean })
            {
                var s = WeatherPresets.ScriptFor(c);
                s.Evaluate(0, p);
                for (double h = 0.05; h <= 24.0001; h += 0.05)
                {
                    s.Evaluate(h, q);
                    Assert.Less(Math.Abs(q.CuCover - p.CuCover), 0.05, c + " cumulus at " + h);
                    Assert.Less(Math.Abs(q.StCover - p.StCover), 0.06, c + " stratus at " + h);
                    Assert.Less(Math.Abs(q.AirTempC - p.AirTempC), 0.6, c + " temperature at " + h);
                    p.CopyFrom(q);
                }
            }
        }

        [Test]
        public void LakeMorningMistBurnsOffAndBayMarineLayerClears()
        {
            var w = new WeatherSim();
            w.Configure(VenueClimate.InlandLake, 47.67, -116.78, 0, 650);
            w.Clock.Set(2026, 172, 5.5, -7);
            w.Tick(0.016, 1.5, 0);
            Assert.Greater(w.Atmosphere.Mist, 0.4, "dawn mist on a calm lake");
            Assert.Less(w.Atmosphere.VisibilityKm, 5);
            w.Clock.Set(2026, 172, 13.0, -7); w.SetKind(WeatherKind.Auto);
            for (int i = 0; i < 100; i++) w.Tick(0.1, 4, 0);
            Assert.Less(w.Atmosphere.Mist, 0.1, "gone by early afternoon");
            Assert.Greater(w.Clouds.Cumulus.Coverage, 0.25, "cumulus by then");

            w.Configure(VenueClimate.Bay, 37.87, -122.31, 0, 0);
            w.Clock.Set(2026, 200, 7.0, -7); w.SetKind(WeatherKind.Auto);
            for (int i = 0; i < 100; i++) w.Tick(0.1, 5, 0);
            Assert.Greater(w.Atmosphere.MarineLayer, 0.8, "marine layer at dawn");
            w.Clock.Set(2026, 200, 14.0, -7); w.SetKind(WeatherKind.Auto);
            for (int i = 0; i < 100; i++) w.Tick(0.1, 8, 0);
            Assert.Less(w.Atmosphere.MarineLayer, 0.2, "afternoon clearing");
            Assert.AreEqual(AerosolType.Maritime, w.Atmosphere.Aerosol);
        }

        [Test]
        public void HdrpCloudMapPlacementPutsEachTexelOverItsWorldPoint()
        {
            var w = new WeatherSim();
            w.Configure(VenueClimate.InlandLake, 47.67, -116.78, 0.3, 650);
            w.SetKind(WeatherKind.FairCumulus);
            w.Clock.Set(2026, 196, 13.0, -7); w.Clock.TimeScale = 600;
            for (int i = 0; i < 300; i++) w.Tick(0.1, 8, 70);            // drift the decks well off the origin
            var cu = w.Clouds.Cumulus;
            Assert.That(Math.Abs(cu.OffsetX) + Math.Abs(cu.OffsetZ), Is.GreaterThan(100), "the deck should have drifted");
            const int res = 64;
            var map = new float[4 * res * res];
            w.Clouds.FillCloudMapRows(map, res, 0, res, 900, 3200);
            double n = CloudSystemState.HdrpNormalization(900, 3200);
            w.Clouds.HdrpCloudMapPlacement(n, out double tx, out double ty, out double ox, out double oy);
            var rng = new Random(7);
            for (int k = 0; k < 200; k++)
            {
                int i = rng.Next(res), j = rng.Next(res);
                double p = cu.PeriodM, wrap = rng.Next(-3, 4) * p;
                // the texel centre's point in the deck frame, then in the web frame (plus whole periods), then Unity
                double lx = (i + 0.5) / res * p, lz = (j + 0.5) / res * p;
                double xw = lx + cu.OffsetX + wrap, zw = lz + cu.OffsetZ - wrap;
                double xu = xw, zu = -zw;
                double u = xu / n * tx + ox + 0.5, v = zu / n * ty + oy + 0.5;
                u -= Math.Floor(u); v -= Math.Floor(v);
                Assert.AreEqual((i + 0.5) / res, u, 1e-6, "u of texel " + i);
                Assert.AreEqual((j + 0.5) / res, v, 1e-6, "v of texel " + j);
                // and the texel holds that point's cumulus cover (the map takes the max with stratus / squall)
                Assert.That(map[4 * (j * res + i)], Is.GreaterThanOrEqualTo(cu.CoverageAt(xw, zw) * Math.Min(1.0, 0.35 + cu.Density) - 1e-5));
            }
        }

        [Test]
        public void SkyLayerMapFollowsTheDriftAndHdrpLatLong()
        {
            var w = new WeatherSim();
            w.Configure(VenueClimate.Bay, 37.86, -122.345, 0.2, 0);
            w.SetKind(WeatherKind.FairCumulus);
            w.Clouds.Cirrus.Coverage = 0.5; w.Clouds.Cirrus.Density = 0.6;
            var ci = w.Clouds.Cirrus;
            ci.OffsetX = 1234; ci.OffsetZ = -567;
            const int W = 64, H = 32;
            var sky = new float[4 * W * H];
            double cx = 300, cz = -800;
            w.Clouds.FillSkyLayerRows(sky, W, H, 0, H, CloudGenus.Cirrus, 1, cx, cz);
            // near the zenith the ray meets the deck almost overhead
            double zenith = sky[4 * ((H - 1) * W + 5) + 1];
            Assert.AreEqual(ci.CoverageAt(cx, cz), zenith, 0.25, "zenith texel ≈ the cover overhead");
            // a texel low in the east: Unity lat-long u = atan2(x, z)/2π + 0.5 → web direction (−sin 2πu, cos 2πu)
            int jr = H / 4, ir = W / 3;
            double elev = (jr + 0.5) / H * 0.5 * Math.PI, phi = (ir + 0.5) / W * 2 * Math.PI;
            double reach = Math.Min(ci.MidHeightM / Math.Tan(Math.Max(elev, 0.04)), 60000.0);
            double expect = ci.CoverageAt(cx - Math.Sin(phi) * reach, cz + Math.Cos(phi) * reach) * Math.Min(1.0, elev / 0.05);
            Assert.AreEqual(expect, sky[4 * (jr * W + ir) + 1], 1e-5);
            // and that is the direction HDRP's GetLatLongCoords maps back to this texel (Unity z = −web z)
            double dxU = -Math.Sin(phi), dzU = -Math.Cos(phi);
            double u = Math.Atan2(dxU, dzU) / (2 * Math.PI) + 0.5;
            Assert.AreEqual((ir + 0.5) / W, u - Math.Floor(u), 1e-9);
            // drifting the deck moves the baked pattern with it
            var before = (float[])sky.Clone();
            ci.OffsetX += 2000;
            w.Clouds.FillSkyLayerRows(sky, W, H, 0, H, CloudGenus.Cirrus, 1, cx + 2000, cz);
            for (int k = 1; k < sky.Length; k += 4) Assert.AreEqual(before[k], sky[k], 1e-5);
        }

        [Test]
        public void TickAndQueriesAllocateNothing()
        {
            var w = new WeatherSim();
            w.Configure(VenueClimate.OpenOcean, 36.0, -128.0, 0, 0);
            w.Clock.Set(2026, 180, 14.0, -8);
            w.Clock.TimeScale = 120;
            var map = new float[64 * 64 * 4]; var shadow = new float[32 * 32]; var sky = new float[32 * 16 * 4];
            for (int i = 0; i < 50; i++) w.Tick(0.016, 7, 45);   // warm up (first-call JIT, statics)
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++)
            {
                w.Tick(0.016, 7, 45);
                w.SampleSurfaceGust(i, -i, out _, out _, out _);
                w.SunTransmittanceAt(i * 3.0, i * 5.0);
                if (i % 100 == 0) { w.SetKind((WeatherKind)(i / 100 % 6)); w.Clouds.FillCloudMapRows(map, 64, 0, 8, 1000, 4000); w.Clouds.FillShadowRows(shadow, 32, 0, 32, 0, 0, 8000, 0.3, 0.8, 0.5); w.Clouds.FillSkyLayerRows(sky, 32, 16, 0, 16, CloudGenus.Cirrus, 1, i, -i); }
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, allocated, "bytes allocated by 2000 weather ticks");
        }
    }
}
