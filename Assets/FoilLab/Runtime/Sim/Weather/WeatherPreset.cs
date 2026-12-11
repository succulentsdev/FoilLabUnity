// WeatherPreset.cs — one weather state as targets for the sim: cloud decks, squall strength, air mass (temperature,
// dew point, turbidity, aerosol, visibility), mist and marine layer. Presets blend field by field, so a day script is a
// handful of keyed presets interpolated by the hour. Plain fields, copied and blended in place: no allocation.
using System;

namespace FoilLab.Sim.Weather
{
    public enum WeatherKind { Auto = 0, Clear = 1, FairCumulus = 2, Overcast = 3, Squall = 4, MarineFog = 5 }

    public enum VenueClimate { InlandLake = 0, Bay = 1, OpenOcean = 2 }

    public sealed class WeatherPreset
    {
        public string Name = "";
        // cumulus (base ≤ 0: the lifting condensation level from temperature and dew point)
        public double CuCover, CuDensity = 0.7, CuBaseM = -1, CuThickM = 1000;
        public double StCover, StDensity = 0.8, StBaseM = 500, StThickM = 350;
        public double AcCover, AcDensity = 0.6, AcBaseM = 3600;
        public double CiCover, CiDensity = 0.5, CiBaseM = 8500;
        public double Squall;
        // air mass
        public double Linke = 3.0, DryVisibilityKm = 40;
        public AerosolType Aerosol = AerosolType.Continental;
        public double AirTempC = 20, DewPointC = 10, WaterTempC = 17;
        public double Mist, MarineLayer, MarineBaseM = 200, MarineTopM = 500;
        public double Turbulence = 0.2;

        public WeatherPreset() { }
        public WeatherPreset(string name) { Name = name; }

        public void CopyFrom(WeatherPreset o)
        {
            Name = o.Name;
            CuCover = o.CuCover; CuDensity = o.CuDensity; CuBaseM = o.CuBaseM; CuThickM = o.CuThickM;
            StCover = o.StCover; StDensity = o.StDensity; StBaseM = o.StBaseM; StThickM = o.StThickM;
            AcCover = o.AcCover; AcDensity = o.AcDensity; AcBaseM = o.AcBaseM;
            CiCover = o.CiCover; CiDensity = o.CiDensity; CiBaseM = o.CiBaseM;
            Squall = o.Squall;
            Linke = o.Linke; DryVisibilityKm = o.DryVisibilityKm; Aerosol = o.Aerosol;
            AirTempC = o.AirTempC; DewPointC = o.DewPointC; WaterTempC = o.WaterTempC;
            Mist = o.Mist; MarineLayer = o.MarineLayer; MarineBaseM = o.MarineBaseM; MarineTopM = o.MarineTopM;
            Turbulence = o.Turbulence;
        }

        static double L(double a, double b, double t) => a + (b - a) * t;

        /// <summary>this = a + (b − a)·t, field by field (an automatic cumulus base stays automatic unless both are set).</summary>
        public void Blend(WeatherPreset a, WeatherPreset b, double t)
        {
            t = Astro.Clamp(t, 0, 1);
            Name = t < 0.5 ? a.Name : b.Name;
            CuCover = L(a.CuCover, b.CuCover, t); CuDensity = L(a.CuDensity, b.CuDensity, t); CuThickM = L(a.CuThickM, b.CuThickM, t);
            CuBaseM = a.CuBaseM <= 0 || b.CuBaseM <= 0 ? (a.CuBaseM <= 0 && b.CuBaseM <= 0 ? -1 : (t < 0.5 ? a.CuBaseM : b.CuBaseM)) : L(a.CuBaseM, b.CuBaseM, t);
            StCover = L(a.StCover, b.StCover, t); StDensity = L(a.StDensity, b.StDensity, t); StBaseM = L(a.StBaseM, b.StBaseM, t); StThickM = L(a.StThickM, b.StThickM, t);
            AcCover = L(a.AcCover, b.AcCover, t); AcDensity = L(a.AcDensity, b.AcDensity, t); AcBaseM = L(a.AcBaseM, b.AcBaseM, t);
            CiCover = L(a.CiCover, b.CiCover, t); CiDensity = L(a.CiDensity, b.CiDensity, t); CiBaseM = L(a.CiBaseM, b.CiBaseM, t);
            Squall = L(a.Squall, b.Squall, t);
            Linke = L(a.Linke, b.Linke, t); DryVisibilityKm = L(a.DryVisibilityKm, b.DryVisibilityKm, t);
            Aerosol = t < 0.5 ? a.Aerosol : b.Aerosol;
            AirTempC = L(a.AirTempC, b.AirTempC, t); DewPointC = L(a.DewPointC, b.DewPointC, t); WaterTempC = L(a.WaterTempC, b.WaterTempC, t);
            Mist = L(a.Mist, b.Mist, t); MarineLayer = L(a.MarineLayer, b.MarineLayer, t);
            MarineBaseM = L(a.MarineBaseM, b.MarineBaseM, t); MarineTopM = L(a.MarineTopM, b.MarineTopM, t);
            Turbulence = L(a.Turbulence, b.Turbulence, t);
        }
    }

    /// <summary>A day of weather: presets keyed by local hour, blended with a smoothstep and wrapping past midnight.</summary>
    public sealed class DayScript
    {
        public readonly string Name;
        public readonly double[] Hours;
        public readonly WeatherPreset[] Keys;

        public DayScript(string name, double[] hours, WeatherPreset[] keys)
        {
            if (hours == null || keys == null || hours.Length != keys.Length || hours.Length == 0) throw new ArgumentException("DayScript needs matching keys");
            for (int i = 1; i < hours.Length; i++) if (!(hours[i] > hours[i - 1])) throw new ArgumentException("DayScript hours must increase");
            Name = name; Hours = hours; Keys = keys;
        }

        /// <summary>Blend the keys around <paramref name="localHour"/> into <paramref name="into"/>.</summary>
        public void Evaluate(double localHour, WeatherPreset into)
        {
            int n = Hours.Length;
            if (n == 1) { into.CopyFrom(Keys[0]); return; }
            double h = localHour % 24.0; if (h < 0) h += 24.0;
            int i1 = 0;
            while (i1 < n && Hours[i1] <= h) i1++;
            int i0 = i1 - 1;
            double h0, h1;
            if (i0 < 0) { i0 = n - 1; h0 = Hours[i0] - 24.0; } else h0 = Hours[i0];
            if (i1 >= n) { i1 = 0; h1 = Hours[0] + 24.0; } else h1 = Hours[i1];
            double t = (h - h0) / Math.Max(h1 - h0, 1e-6);
            t = t * t * (3 - 2 * t);
            into.Blend(Keys[i0], Keys[i1], t);
        }
    }
}
