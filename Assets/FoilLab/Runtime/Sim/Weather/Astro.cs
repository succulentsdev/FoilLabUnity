// Astro.cs — shared astronomy maths for the weather sim: angles, Julian dates, sidereal time, refraction, the map's
// compass frame. Pure C#, no UnityEngine, no allocation.
using System;

namespace FoilLab.Sim.Weather
{
    public static class Astro
    {
        public const double D2R = Math.PI / 180.0, R2D = 180.0 / Math.PI;
        public const double AuKm = 149597870.7;
        /// <summary>TT − UT (seconds), 2020s value. Matters only for the Moon (≈0.01°).</summary>
        public const double DeltaTSeconds = 69.0;

        public static double Wrap360(double d) { d %= 360.0; return d < 0 ? d + 360.0 : d; }
        public static double Wrap180(double d) { d = Wrap360(d); return d > 180.0 ? d - 360.0 : d; }
        public static double SinD(double d) => Math.Sin(d * D2R);
        public static double CosD(double d) => Math.Cos(d * D2R);
        public static double TanD(double d) => Math.Tan(d * D2R);
        public static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
        public static double Smooth(double e0, double e1, double x) { double t = Clamp((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t); }

        public static bool IsLeap(int y) => (y % 4 == 0 && y % 100 != 0) || y % 400 == 0;
        public static int DaysInYear(int y) => IsLeap(y) ? 366 : 365;

        /// <summary>Julian date of a Gregorian calendar date at <paramref name="utHours"/> UT (Meeus 7.1).</summary>
        public static double JulianDay(int year, int month, int day, double utHours)
        {
            if (month <= 2) { year -= 1; month += 12; }
            int a = year / 100, b = 2 - a + a / 4;
            return Math.Floor(365.25 * (year + 4716)) + Math.Floor(30.6001 * (month + 1)) + day + b - 1524.5 + utHours / 24.0;
        }

        /// <summary>Julian date of day-of-year <paramref name="doy"/> (1 = 1 January) at <paramref name="utHours"/> UT.</summary>
        public static double JulianDayFromDoy(int year, int doy, double utHours) => JulianDay(year, 1, 1, 0) + (doy - 1) + utHours / 24.0;

        /// <summary>Day-of-year of a calendar date.</summary>
        public static int DayOfYear(int year, int month, int day)
        {
            int n = (int)(JulianDay(year, month, day, 0) - JulianDay(year, 1, 1, 0));
            return n + 1;
        }

        /// <summary>Julian centuries since J2000.0.</summary>
        public static double Centuries(double jd) => (jd - 2451545.0) / 36525.0;

        /// <summary>Greenwich mean sidereal time, degrees (Meeus 12.4).</summary>
        public static double Gmst(double jd)
        {
            double t = Centuries(jd);
            return Wrap360(280.46061837 + 360.98564736629 * (jd - 2451545.0) + t * t * (0.000387933 - t / 38710000.0));
        }

        /// <summary>Mean obliquity of the ecliptic with the nutation term in Ω (degrees).</summary>
        public static double Obliquity(double t)
        {
            double seconds = 21.448 - t * (46.8150 + t * (0.00059 - t * 0.001813));
            double eps0 = 23.0 + (26.0 + seconds / 60.0) / 60.0;
            double omega = 125.04 - 1934.136 * t;
            return eps0 + 0.00256 * CosD(omega);
        }

        /// <summary>Horizontal coordinates of an equatorial position: azimuth from north, clockwise; altitude (geometric).</summary>
        public static void EquatorialToHorizontal(double raDeg, double decDeg, double lstDeg, double latDeg, out double azDeg, out double altDeg)
        {
            double h = (lstDeg - raDeg) * D2R, d = decDeg * D2R, p = latDeg * D2R;
            double sinAlt = Math.Sin(p) * Math.Sin(d) + Math.Cos(p) * Math.Cos(d) * Math.Cos(h);
            altDeg = Math.Asin(Clamp(sinAlt, -1, 1)) * R2D;
            azDeg = Wrap360(Math.Atan2(Math.Sin(h), Math.Cos(h) * Math.Sin(p) - Math.Tan(d) * Math.Cos(p)) * R2D + 180.0);
        }

        /// <summary>Atmospheric refraction (degrees) to add to a geometric elevation: the NOAA solar-calculator fit.</summary>
        public static double Refraction(double elevDeg)
        {
            if (elevDeg > 85.0) return 0;
            double te = TanD(elevDeg), r;
            if (elevDeg > 5.0) r = 58.1 / te - 0.07 / (te * te * te) + 0.000086 / (te * te * te * te * te);
            else if (elevDeg > -0.575) r = 1735.0 + elevDeg * (-518.2 + elevDeg * (103.4 + elevDeg * (-12.79 + elevDeg * 0.711)));
            else r = -20.772 / te;
            return r / 3600.0;
        }
    }

    /// <summary>
    /// The map's compass frame in the sim's (web) frame: x right, y up, z toward the viewer. On a map with no geo-reference
    /// north is −z and east is +x; <see cref="NorthAngleRad"/> turns that frame (Coeur d'Alene's terrain is ≈ −10°).
    /// Unity's world is the web frame with z mirrored, so there north is +z.
    /// </summary>
    public struct CompassFrame
    {
        public double NorthAngleRad;

        public CompassFrame(double northAngleRad) { NorthAngleRad = northAngleRad; }

        /// <summary>Unit horizontal web-frame vector (x, z) pointing toward compass azimuth <paramref name="azDeg"/>.</summary>
        public void Dir(double azDeg, out double x, out double z)
        {
            double a = azDeg * Astro.D2R + NorthAngleRad;
            x = Math.Sin(a); z = -Math.Cos(a);
        }

        /// <summary>Compass azimuth (degrees, clockwise from north) of a web-frame horizontal vector.</summary>
        public double Azimuth(double x, double z) => Astro.Wrap360((Math.Atan2(x, -z) - NorthAngleRad) * Astro.R2D);

        /// <summary>Unit web-frame vector toward a body at azimuth / elevation (degrees).</summary>
        public void Dir3(double azDeg, double elevDeg, out double x, out double y, out double z)
        {
            Dir(azDeg, out double hx, out double hz);
            double ce = Astro.CosD(elevDeg);
            x = hx * ce; y = Astro.SinD(elevDeg); z = hz * ce;
        }
    }
}
