// Illuminance.cs — how much light reaches the water, in lux, and the colour temperature of the beam.
//   Sun, clear sky: the ESRA clear-sky model (Rigollier, Bauer & Wald 2000) driven by the Linke turbidity factor, with
//   Kasten & Young's (1989) relative optical air mass and Kasten's (1996) Rayleigh optical thickness. The model is
//   written for irradiance; scaling it by the extraterrestrial illuminance (133.1 klx at 1 AU) treats the luminous
//   efficacy of beam and sky as equal, which holds to about ±10 % for a clear daytime sky.
//   Twilight: a log-linear fit of measured sky illuminance between sunset (≈400 lx) and astronomical night.
//   Moon: 0.267 lx at full moon at mean distance (Allen), the Krisciunas & Schaefer (1991) phase law, the same
//   atmospheric extinction as sunlight.
//   Clouds: the beam is multiplied by the cloud transmittance above the point; diffuse light is raised by thin cloud
//   and lowered by thick cloud (Kasten & Czeplak 1980: G/G0 = 1 − 0.75 N^3.4).
//   Exposure: an incident-light meter, EV100 = log2(E · 100 / C) with C = 250.
using System;

namespace FoilLab.Sim.Weather
{
    public struct LightState
    {
        /// <summary>Sun beam illuminance on a surface facing the Sun, at the surface, lux (cloud shading not applied).</summary>
        public double SunNormalLux;
        /// <summary>Sun beam illuminance at the top of the atmosphere, lux (what HDRP's physically based sky expects
        /// on its directional light: the sky attenuates it).</summary>
        public double SunTopOfAtmosphereLux;
        /// <summary>Diffuse sky illuminance on a horizontal surface, lux, clear sky.</summary>
        public double SkyDiffuseLux;
        /// <summary>Moon beam illuminance at the surface, lux.</summary>
        public double MoonNormalLux;
        public double MoonTopOfAtmosphereLux;
        /// <summary>Global horizontal illuminance (sun + sky + moon + night sky) with the scene's mean cloud cover, lux.</summary>
        public double GlobalHorizontalLux;
        /// <summary>Beam correlated colour temperature, kelvin.</summary>
        public double SunKelvin, MoonKelvin;
        public double AirMass;
        /// <summary>Exposure an incident meter would set for <see cref="GlobalHorizontalLux"/>.</summary>
        public double TargetEV100;
    }

    public static class Illuminance
    {
        public const double SolarConstantLux = 133100.0;   // 1361 W/m² × 97.8 lm/W: ≈129 klx at the June aphelion, ≈137 klx in January
        public const double FullMoonLux = 0.267;
        public const double NightSkyLux = 0.0012;          // starlight + airglow, moonless clear night
        public const double MeterCalibration = 250.0;
        public const double MoonKelvin = 4100.0;           // sunlight reflected by lunar regolith is slightly redder

        /// <summary>Kasten & Young (1989) relative optical air mass for an elevation in degrees (geometric).</summary>
        public static double AirMass(double elevDeg)
        {
            double h = Math.Max(elevDeg, -2.0);
            double z = 90.0 - h;
            return 1.0 / (Astro.CosD(z) + 0.50572 * Math.Pow(Math.Max(96.07995 - z, 0.5), -1.6364));
        }

        /// <summary>Kasten (1996) Rayleigh optical thickness integrated over the spectrum, for air mass m.</summary>
        public static double RayleighThickness(double m)
        {
            if (m > 20) return 1.0 / (10.4 + 0.718 * m);
            return 1.0 / (6.6296 + m * (1.7513 + m * (-0.1202 + m * (0.0065 - m * 0.00013))));
        }

        /// <summary>Fraction of the beam that survives the atmosphere at elevation h for Linke turbidity TL.</summary>
        public static double BeamTransmittance(double elevDeg, double linke)
        {
            if (elevDeg < -1.0) return 0;
            double m = AirMass(elevDeg);
            double t = Math.Exp(-0.8662 * linke * m * RayleighThickness(m));
            return elevDeg < 0 ? t * (1.0 + elevDeg) : t;   // fade out over the last degree below the horizon
        }

        /// <summary>ESRA diffuse horizontal illuminance, clear sky, plus the twilight fit below the horizon.</summary>
        public static double SkyDiffuse(double elevDeg, double linke, double e0)
        {
            if (elevDeg <= 0.0)
            {
                // measured twilight: ≈400 lx at sunset, ≈3 lx at −6°, ≈0.01 lx at −12°
                double tw = 400.0 * Math.Pow(10.0, 0.37 * Math.Max(elevDeg, -20.0));
                return tw * (e0 / SolarConstantLux);
            }
            double tl = linke;
            double trd = -1.5843e-2 + 3.0543e-2 * tl + 3.797e-4 * tl * tl;
            double a0 = 0.26463 - 0.061581 * tl + 0.0031408 * tl * tl;
            if (a0 * trd < 0.0022) a0 = 0.0022 / trd;
            double a1 = 2.04020 + 0.018945 * tl - 0.011161 * tl * tl;
            double a2 = -1.3025 + 0.039231 * tl + 0.0085079 * tl * tl;
            double sh = Astro.SinD(elevDeg);
            double fd = a0 + a1 * sh + a2 * sh * sh;
            double day = e0 * trd * Math.Max(fd, 0.0);
            // continuous with the twilight branch at the horizon
            return Math.Max(day, 400.0 * (e0 / SolarConstantLux));
        }

        /// <summary>Correlated colour temperature of the direct beam (kelvin): ≈1900 K on the horizon, ≈5800 K high up,
        /// a little warmer in hazier air.</summary>
        public static double SunKelvinAt(double elevDeg, double linke)
        {
            double h = Math.Max(elevDeg, -1.0) + 1.0;
            double k = 5850.0 - 3950.0 * Math.Exp(-h / 11.0);
            return Math.Max(1800.0, k - 120.0 * (linke - 3.0) * Math.Exp(-h / 25.0));
        }

        /// <summary>Krisciunas & Schaefer phase law: full-Moon-normalised brightness for phase angle i (degrees).</summary>
        public static double MoonPhaseFactor(double phaseAngleDeg)
        {
            double a = Math.Abs(phaseAngleDeg);
            return Math.Pow(10.0, -0.4 * (0.026 * a + 4e-9 * a * a * a * a));
        }

        public static double EV100(double lux) => Math.Log(Math.Max(lux, 1e-6) * 100.0 / MeterCalibration, 2.0);

        /// <summary>
        /// Lighting from the Sun and Moon. <paramref name="cloudCover"/> is the mean sky cover 0..1 and
        /// <paramref name="cloudOpacity"/> how dense that cover is (0 thin cirrus, 1 thick stratus).
        /// </summary>
        public static void Compute(in SunState sun, in MoonState moon, int dayOfYear, double linke, double cloudCover, double cloudOpacity, out LightState l)
        {
            double e0 = SolarConstantLux * (1.0 + 0.033 * Math.Cos(2.0 * Math.PI * dayOfYear / 365.25));
            double hs = sun.TrueElevationDeg;
            double tb = BeamTransmittance(hs, linke);
            l.AirMass = AirMass(hs);
            l.SunTopOfAtmosphereLux = hs > -2.0 ? e0 : 0.0;
            l.SunNormalLux = e0 * tb;
            l.SkyDiffuseLux = SkyDiffuse(hs, linke, e0);
            l.SunKelvin = SunKelvinAt(hs, linke);

            double hm = moon.GeocentricElevationDeg;
            double distScale = 384400.0 / moon.DistanceKm; distScale *= distScale;
            double moonToa = FullMoonLux * MoonPhaseFactor(moon.PhaseAngleDeg) * distScale;
            l.MoonTopOfAtmosphereLux = hm > -2.0 ? moonToa : 0.0;
            l.MoonNormalLux = moonToa * BeamTransmittance(hm, linke);
            l.MoonKelvin = MoonKelvin;

            // cloud: beam blocked in proportion to cover × opacity; diffuse follows Kasten & Czeplak
            double n = Astro.Clamp(cloudCover, 0, 1), op = Astro.Clamp(cloudOpacity, 0, 1);
            double beamK = 1.0 - n * (0.35 + 0.65 * op);
            double globalK = 1.0 - 0.75 * Math.Pow(n, 3.4) * (0.4 + 0.6 * op);
            double beamH = l.SunNormalLux * Math.Max(Astro.SinD(hs), 0) + l.MoonNormalLux * Math.Max(Astro.SinD(hm), 0);
            double clear = beamH + l.SkyDiffuseLux + 0.1 * l.MoonNormalLux + NightSkyLux;
            double cloudy = Math.Max(clear * globalK, beamH * beamK + 0.0);
            l.GlobalHorizontalLux = Math.Max(cloudy, NightSkyLux);
            l.TargetEV100 = EV100(l.GlobalHorizontalLux);
        }
    }
}
