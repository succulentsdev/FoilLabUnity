// LunarPosition.cs — the Moon: Meeus, Astronomical Algorithms ch. 47, with the larger terms of tables 47.A / 47.B
// (accurate to about 0.01° in longitude, 0.005° in latitude), the topocentric parallax correction (up to ≈1° near the
// horizon) and refraction. The phase comes from the Sun–Moon elongation (ch. 48): the illuminated fraction, the
// phase angle, the position angle of the bright limb and the place in the synodic month.
using System;

namespace FoilLab.Sim.Weather
{
    public struct MoonState
    {
        public double AzimuthDeg;
        /// <summary>Apparent topocentric elevation (parallax and refraction applied), degrees.</summary>
        public double ElevationDeg;
        /// <summary>Geocentric geometric elevation, degrees.</summary>
        public double GeocentricElevationDeg;
        public double RightAscensionDeg, DeclinationDeg;
        public double EclipticLongitudeDeg, EclipticLatitudeDeg;
        public double DistanceKm;
        /// <summary>Sun–Earth–Moon phase angle i, degrees: 0 full, 180 new.</summary>
        public double PhaseAngleDeg;
        /// <summary>Illuminated fraction of the disc, 0..1.</summary>
        public double IlluminatedFraction;
        /// <summary>Place in the synodic month, 0 new, 0.25 first quarter, 0.5 full, 0.75 last quarter.</summary>
        public double SynodicPhase;
        public bool Waxing;
        /// <summary>Position angle of the bright limb's midpoint, degrees east of north (Meeus 48.5).</summary>
        public double BrightLimbAngleDeg;
        /// <summary>Angular diameter, degrees.</summary>
        public double AngularDiameterDeg;
    }

    public static class LunarPosition
    {
        // Table 47.A: D, M, M', F, Σl (1e-6 deg), Σr (1e-3 km)
        static readonly int[] LrArg =
        {
            0,0,1,0, 2,0,-1,0, 2,0,0,0, 0,0,2,0, 0,1,0,0, 0,0,0,2, 2,0,-2,0, 2,-1,-1,0, 2,0,1,0, 2,-1,0,0,
            0,1,-1,0, 1,0,0,0, 0,1,1,0, 2,0,0,-2, 0,0,1,2, 0,0,1,-2, 4,0,-1,0, 0,0,3,0, 4,0,-2,0, 2,1,-1,0,
            2,1,0,0, 1,0,-1,0, 1,1,0,0, 2,-1,1,0, 2,0,2,0, 4,0,0,0, 2,0,-3,0, 0,1,-2,0, 2,0,-1,2, 2,-1,-2,0,
            1,0,1,0, 2,-2,0,0, 0,1,2,0, 0,2,0,0, 2,-2,-1,0, 2,0,1,-2, 2,0,0,2, 4,-1,-1,0, 0,0,2,2, 3,0,-1,0,
        };
        static readonly double[] LCoef =
        {
            6288774, 1274027, 658314, 213618, -185116, -114332, 58793, 57066, 53322, 45758,
            -40923, -34720, -30383, 15327, -12528, 10980, 10675, 10034, 8548, -7888,
            -6766, -5163, 4987, 4036, 3994, 3861, 3665, -2689, -2602, 2390,
            -2348, 2236, -2120, -2069, 2048, -1773, -1595, 1215, -1110, -892,
        };
        static readonly double[] RCoef =
        {
            -20905355, -3699111, -2955968, -569925, 48888, -3149, 246158, -152138, -170733, -204586,
            -129620, 108743, 104755, 10321, 0, 79661, -34782, -23210, -21636, 24208,
            30824, -8379, -16675, -12831, -10445, -11650, 14403, -7003, 0, 10056,
            6322, -9884, 5751, 0, -4950, 4130, 0, -3958, 0, 3258,
        };
        // Table 47.B: D, M, M', F, Σb (1e-6 deg)
        static readonly int[] BArg =
        {
            0,0,0,1, 0,0,1,1, 0,0,1,-1, 2,0,0,-1, 2,0,-1,1, 2,0,-1,-1, 2,0,0,1, 0,0,2,1, 2,0,1,-1, 0,0,2,-1,
            2,-1,0,-1, 2,0,-2,-1, 2,0,1,1, 2,1,0,-1, 2,-1,-1,1, 2,-1,0,1, 2,-1,-1,-1, 0,1,-1,-1, 4,0,-1,-1, 0,1,0,1,
            0,0,0,3, 0,1,-1,1, 1,0,0,1, 0,1,1,1, 0,1,1,-1, 0,1,0,-1, 1,0,0,-1, 0,0,3,1, 4,0,0,-1, 4,0,-1,1,
        };
        static readonly double[] BCoef =
        {
            5128122, 280602, 277693, 173237, 55413, 46271, 32573, 17198, 9266, 8822,
            8216, 4324, 4200, -3359, 2463, 2211, 2065, -1870, 1828, -1794,
            -1749, -1565, -1491, -1475, -1410, -1344, -1335, 1107, 1021, 833,
        };

        /// <summary>The Moon at Julian date <paramref name="jd"/> (UT) from latitude / longitude (east positive); the Sun's
        /// state at the same instant gives the phase.</summary>
        public static void Compute(double jd, double latDeg, double lonDeg, in SunState sun, out MoonState m)
        {
            double t = Astro.Centuries(jd + Astro.DeltaTSeconds / 86400.0);
            Ecliptic(t, out double lam, out double beta, out double distKm);

            double eps = Astro.Obliquity(t);
            double sl = Astro.SinD(lam), cl = Astro.CosD(lam), se = Astro.SinD(eps), ce = Astro.CosD(eps);
            double ra = Astro.Wrap360(Math.Atan2(sl * ce - Astro.TanD(beta) * se, cl) * Astro.R2D);
            double dec = Math.Asin(Astro.SinD(beta) * ce + Astro.CosD(beta) * se * sl) * Astro.R2D;

            double lst = Astro.Wrap360(Astro.Gmst(jd) + lonDeg);
            Astro.EquatorialToHorizontal(ra, dec, lst, latDeg, out double az, out double alt);
            double par = Math.Asin(6378.14 / distKm) * Astro.R2D;     // equatorial horizontal parallax
            double altTopo = alt - par * Astro.CosD(alt);

            m.AzimuthDeg = az;
            m.GeocentricElevationDeg = alt;
            m.ElevationDeg = altTopo + Astro.Refraction(altTopo);
            m.RightAscensionDeg = ra; m.DeclinationDeg = dec;
            m.EclipticLongitudeDeg = lam; m.EclipticLatitudeDeg = beta;
            m.DistanceKm = distKm;
            m.AngularDiameterDeg = 2.0 * Math.Asin(1737.4 / distKm) * Astro.R2D;

            // phase (Meeus 48.2 / 48.3)
            double dLam = lam - sun.EclipticLongitudeDeg;
            double cosPsi = Astro.CosD(beta) * Astro.CosD(dLam);
            double psi = Math.Acos(Astro.Clamp(cosPsi, -1, 1));
            double rSun = sun.DistanceAu * Astro.AuKm;
            double i = Math.Atan2(rSun * Math.Sin(psi), distKm - rSun * Math.Cos(psi));
            m.PhaseAngleDeg = i * Astro.R2D;
            m.IlluminatedFraction = 0.5 * (1.0 + Math.Cos(i));
            m.SynodicPhase = Astro.Wrap360(dLam) / 360.0;
            m.Waxing = m.SynodicPhase < 0.5;

            // bright limb position angle (48.5)
            double a0 = sun.RightAscensionDeg * Astro.D2R, d0 = sun.DeclinationDeg * Astro.D2R, a = ra * Astro.D2R, d = dec * Astro.D2R;
            m.BrightLimbAngleDeg = Astro.Wrap360(Math.Atan2(Math.Cos(d0) * Math.Sin(a0 - a),
                Math.Sin(d0) * Math.Cos(d) - Math.Cos(d0) * Math.Sin(d) * Math.Cos(a0 - a)) * Astro.R2D);
        }

        /// <summary>Geocentric ecliptic longitude / latitude (degrees, mean equinox of date) and distance (km) at T (TT centuries).</summary>
        public static void Ecliptic(double t, out double lamDeg, out double betaDeg, out double distKm)
        {
            double t2 = t * t, t3 = t2 * t, t4 = t3 * t;
            double lp = Astro.Wrap360(218.3164477 + 481267.88123421 * t - 0.0015786 * t2 + t3 / 538841.0 - t4 / 65194000.0);
            double d = Astro.Wrap360(297.8501921 + 445267.1114034 * t - 0.0018819 * t2 + t3 / 545868.0 - t4 / 113065000.0);
            double ms = Astro.Wrap360(357.5291092 + 35999.0502909 * t - 0.0001536 * t2 + t3 / 24490000.0);
            double mm = Astro.Wrap360(134.9633964 + 477198.8675055 * t + 0.0087414 * t2 + t3 / 69699.0 - t4 / 14712000.0);
            double f = Astro.Wrap360(93.2720950 + 483202.0175233 * t - 0.0036539 * t2 - t3 / 3526000.0 + t4 / 863310000.0);
            double a1 = Astro.Wrap360(119.75 + 131.849 * t), a2 = Astro.Wrap360(53.09 + 479264.290 * t), a3 = Astro.Wrap360(313.45 + 481266.484 * t);
            double e = 1 - 0.002516 * t - 0.0000074 * t2;

            double sl = 0, sr = 0, sb = 0;
            for (int k = 0; k < LCoef.Length; k++)
            {
                int j = 4 * k;
                int cm = LrArg[j + 1];
                double arg = LrArg[j] * d + cm * ms + LrArg[j + 2] * mm + LrArg[j + 3] * f;
                double ef = cm == 0 ? 1 : (cm == 1 || cm == -1 ? e : e * e);
                sl += LCoef[k] * ef * Astro.SinD(arg);
                sr += RCoef[k] * ef * Astro.CosD(arg);
            }
            for (int k = 0; k < BCoef.Length; k++)
            {
                int j = 4 * k;
                int cm = BArg[j + 1];
                double arg = BArg[j] * d + cm * ms + BArg[j + 2] * mm + BArg[j + 3] * f;
                double ef = cm == 0 ? 1 : (cm == 1 || cm == -1 ? e : e * e);
                sb += BCoef[k] * ef * Astro.SinD(arg);
            }
            sl += 3958 * Astro.SinD(a1) + 1962 * Astro.SinD(lp - f) + 318 * Astro.SinD(a2);
            sb += -2235 * Astro.SinD(lp) + 382 * Astro.SinD(a3) + 175 * Astro.SinD(a1 - f) + 175 * Astro.SinD(a1 + f)
                  + 127 * Astro.SinD(lp - mm) - 115 * Astro.SinD(lp + mm);

            lamDeg = Astro.Wrap360(lp + sl / 1e6);
            betaDeg = sb / 1e6;
            distKm = 385000.56 + sr / 1000.0;
        }
    }
}
