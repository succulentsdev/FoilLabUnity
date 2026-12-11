// SimClock.cs — the weather's calendar and clock: year, day of year and local solar-zone time at the venue, advanced
// by real (or accelerated) seconds. The sailing sim keeps its own time; this clock only drives sky, light and weather.
using System;

namespace FoilLab.Sim.Weather
{
    public sealed class SimClock
    {
        public int Year = 2026;
        /// <summary>1 = 1 January.</summary>
        public int DayOfYear = 172;
        /// <summary>Local clock time at the venue, hours in [0, 24).</summary>
        public double LocalHours = 12.0;
        /// <summary>Local time − UTC, hours (standard or daylight time, whichever the venue's clock shows).</summary>
        public double UtcOffsetHours;
        /// <summary>Weather seconds per real second: 1 = real time; 60 = a day in 24 minutes.</summary>
        public double TimeScale = 1.0;
        public bool Paused;
        /// <summary>Weather seconds since the clock was set (for scripts that run on elapsed time).</summary>
        public double Elapsed;

        public double UtcHours => LocalHours - UtcOffsetHours;
        public double JulianDay => Astro.JulianDayFromDoy(Year, DayOfYear, UtcHours);

        public void Set(int year, int dayOfYear, double localHours, double utcOffsetHours)
        {
            Year = year; DayOfYear = Math.Max(1, Math.Min(dayOfYear, Astro.DaysInYear(year))); UtcOffsetHours = utcOffsetHours;
            LocalHours = 0; AddHours(localHours); Elapsed = 0;
        }

        /// <summary>Advance by <paramref name="realSeconds"/> of real time; returns the weather seconds that passed.</summary>
        public double Advance(double realSeconds)
        {
            if (Paused || !(realSeconds > 0)) return 0;
            double ws = realSeconds * TimeScale;
            AddHours(ws / 3600.0);
            Elapsed += ws;
            return ws;
        }

        /// <summary>Jump the clock (the F3 time slider); a negative value goes back.</summary>
        public void AddHours(double h)
        {
            LocalHours += h;
            while (LocalHours >= 24.0) { LocalHours -= 24.0; if (++DayOfYear > Astro.DaysInYear(Year)) { DayOfYear = 1; Year++; } }
            while (LocalHours < 0.0) { LocalHours += 24.0; if (--DayOfYear < 1) { Year--; DayOfYear = Astro.DaysInYear(Year); } }
        }

        /// <summary>Set the time of day without changing the date.</summary>
        public void SetLocalHours(double h)
        {
            h %= 24.0; if (h < 0) h += 24.0;
            LocalHours = h;
        }
    }
}
