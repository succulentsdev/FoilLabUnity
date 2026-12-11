// SolarPosition.cs — the Sun's place in the sky: NOAA's solar calculator (Meeus' low-precision theory), good to about
// 0.01° in position and a minute in sunrise / sunset for latitudes inside the polar circles. Elevations are apparent
// (refracted) unless named "True". Twilight phases follow the usual −6° / −12° / −18° solar depressions.
using System;

namespace FoilLab.Sim.Weather
{
    public enum TwilightPhase { Day, Civil, Nautical, Astronomical, Night }

    public struct SunState
    {
        /// <summary>Compass azimuth, degrees clockwise from north.</summary>
        public double AzimuthDeg;
        /// <summary>Apparent elevation (with refraction), degrees.</summary>
        public double ElevationDeg;
        /// <summary>Geometric elevation, degrees.</summary>
        public double TrueElevationDeg;
        public double DeclinationDeg;
        public double RightAscensionDeg;
        /// <summary>Apparent ecliptic longitude, degrees (the Moon's phase is measured from it).</summary>
        public double EclipticLongitudeDeg;
        /// <summary>Equation of time, minutes (true solar time − mean solar time).</summary>
        public double EquationOfTimeMin;
        public double HourAngleDeg;
        public double DistanceAu;
        public TwilightPhase Phase;
    }

    public static class SolarPosition
    {
        public const double SunriseDepressionDeg = 0.833;   // refraction at the horizon + the Sun's semi-diameter

        /// <summary>The Sun at Julian date <paramref name="jd"/> (UT) seen from latitude / longitude (east positive).</summary>
        public static void Compute(double jd, double latDeg, double lonDeg, out SunState s)
        {
            double t = Astro.Centuries(jd);
            Core(t, out double decl, out double eot, out double appLong, out double eps, out double dist);
            double utMinutes = ((jd + 0.5) % 1.0) * 1440.0;
            double tst = utMinutes + eot + 4.0 * lonDeg;            // true solar time, minutes
            double ha = tst / 4.0 - 180.0;
            ha = Astro.Wrap180(ha);

            double p = latDeg * Astro.D2R, d = decl * Astro.D2R, h = ha * Astro.D2R;
            double cosZen = Math.Sin(p) * Math.Sin(d) + Math.Cos(p) * Math.Cos(d) * Math.Cos(h);
            double elev = Math.Asin(Astro.Clamp(cosZen, -1, 1)) * Astro.R2D;
            double az = Astro.Wrap360(Math.Atan2(Math.Sin(h), Math.Cos(h) * Math.Sin(p) - Math.Tan(d) * Math.Cos(p)) * Astro.R2D + 180.0);

            s.TrueElevationDeg = elev;
            s.ElevationDeg = elev + Astro.Refraction(elev);
            s.AzimuthDeg = az;
            s.DeclinationDeg = decl;
            s.RightAscensionDeg = Astro.Wrap360(Math.Atan2(Astro.CosD(eps) * Astro.SinD(appLong), Astro.CosD(appLong)) * Astro.R2D);
            s.EclipticLongitudeDeg = appLong;
            s.EquationOfTimeMin = eot;
            s.HourAngleDeg = ha;
            s.DistanceAu = dist;
            s.Phase = PhaseOf(elev);
        }

        public static TwilightPhase PhaseOf(double trueElevDeg)
        {
            if (trueElevDeg >= -SunriseDepressionDeg) return TwilightPhase.Day;
            if (trueElevDeg >= -6.0) return TwilightPhase.Civil;
            if (trueElevDeg >= -12.0) return TwilightPhase.Nautical;
            if (trueElevDeg >= -18.0) return TwilightPhase.Astronomical;
            return TwilightPhase.Night;
        }

        /// <summary>
        /// UT hours of the Sun's centre crossing <paramref name="depressionDeg"/> below the horizon (0.833 for sunrise / sunset,
        /// 6 / 12 / 18 for the twilights) on the given UT day. False when the Sun never reaches it (polar day or night).
        /// Two refinement passes evaluate the declination at the event itself, so the times hold to well under a minute.
        /// </summary>
        public static bool RiseSet(int year, int doy, double latDeg, double lonDeg, double depressionDeg, out double riseUtcH, out double setUtcH)
        {
            riseUtcH = setUtcH = double.NaN;
            double jd0 = Astro.JulianDayFromDoy(year, doy, 0);
            double noon = SolarNoonUtcHours(year, doy, lonDeg);
            double rise = noon - 6, set = noon + 6;
            for (int pass = 0; pass < 3; pass++)
            {
                if (!HalfArc(jd0 + rise / 24.0, latDeg, lonDeg, depressionDeg, out double haR, out double noonR)) return false;
                if (!HalfArc(jd0 + set / 24.0, latDeg, lonDeg, depressionDeg, out double haS, out double noonS)) return false;
                rise = noonR - haR / 15.0;
                set = noonS + haS / 15.0;
            }
            riseUtcH = rise; setUtcH = set;
            return true;
        }

        /// <summary>UT hours of local solar noon.</summary>
        public static double SolarNoonUtcHours(int year, int doy, double lonDeg)
        {
            double jd0 = Astro.JulianDayFromDoy(year, doy, 0);
            double noon = 12.0 - lonDeg / 15.0;
            for (int i = 0; i < 2; i++)
            {
                Core(Astro.Centuries(jd0 + noon / 24.0), out _, out double eot, out _, out _, out _);
                noon = (720.0 - 4.0 * lonDeg - eot) / 60.0;
            }
            return noon;
        }

        // hour angle (degrees) of the crossing and the solar noon (UT hours) evaluated at Julian date jd
        static bool HalfArc(double jd, double latDeg, double lonDeg, double depressionDeg, out double haDeg, out double noonUtcH)
        {
            Core(Astro.Centuries(jd), out double decl, out double eot, out _, out _, out _);
            noonUtcH = (720.0 - 4.0 * lonDeg - eot) / 60.0;
            double c = (Astro.CosD(90.0 + depressionDeg) - Astro.SinD(latDeg) * Astro.SinD(decl)) / (Astro.CosD(latDeg) * Astro.CosD(decl));
            haDeg = 0;
            if (c > 1.0 || c < -1.0) return false;
            haDeg = Math.Acos(c) * Astro.R2D;
            return true;
        }

        // NOAA spreadsheet core: declination (deg), equation of time (min), apparent longitude (deg), true obliquity (deg), distance (AU)
        static void Core(double t, out double decl, out double eot, out double appLong, out double eps, out double distAu)
        {
            double l0 = Astro.Wrap360(280.46646 + t * (36000.76983 + t * 0.0003032));
            double m = 357.52911 + t * (35999.05029 - 0.0001537 * t);
            double e = 0.016708634 - t * (0.000042037 + 0.0000001267 * t);
            double c = Astro.SinD(m) * (1.914602 - t * (0.004817 + 0.000014 * t)) + Astro.SinD(2 * m) * (0.019993 - 0.000101 * t) + Astro.SinD(3 * m) * 0.000289;
            double trueLong = l0 + c, trueAnom = m + c;
            double omega = 125.04 - 1934.136 * t;
            appLong = trueLong - 0.00569 - 0.00478 * Astro.SinD(omega);
            eps = Astro.Obliquity(t);
            decl = Math.Asin(Astro.SinD(eps) * Astro.SinD(appLong)) * Astro.R2D;
            double y = Astro.TanD(eps / 2); y *= y;
            double l0r = l0 * Astro.D2R, mr = m * Astro.D2R;
            eot = 4.0 * Astro.R2D * (y * Math.Sin(2 * l0r) - 2 * e * Math.Sin(mr) + 4 * e * y * Math.Sin(mr) * Math.Cos(2 * l0r)
                                     - 0.5 * y * y * Math.Sin(4 * l0r) - 1.25 * e * e * Math.Sin(2 * mr));
            distAu = 1.000001018 * (1 - e * e) / (1 + e * Astro.CosD(trueAnom));
        }
    }
}
