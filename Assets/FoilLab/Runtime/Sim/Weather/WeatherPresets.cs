// WeatherPresets.cs — the weather library (Phase 3): a day script for each venue climate and the five fixed weathers
// the F3 panel offers.
//   Inland lake (Coeur d'Alene, Tahoe, Garda, the Gorge): radiation mist at dawn as the air cools to its dew point over
//     warmer water, cumulus from late morning as the land heats, a squall line mid-afternoon, a clearing sky with
//     altocumulus to catch an evening glow.
//   Bay (SF Bay, Golden Gate, Sydney, the Salish Sea): a marine stratus deck under the inversion overnight and at dawn,
//     burning back to the coast by early afternoon, a breezy salt-haze afternoon, the fog bank returning at dusk.
//   Open ocean: trade-wind cumulus all day under a moist maritime haze, squall curtains in the afternoon.
// Temperatures and dew points are what drive mist (spread < ≈2 °C) and the cumulus base (≈125 m per °C of spread),
// so the scripts set the air mass and let the sim derive those.
using System;

namespace FoilLab.Sim.Weather
{
    public static class WeatherPresets
    {
        public static readonly DayScript InlandLakeDay = BuildLake();
        public static readonly DayScript BayDay = BuildBay();
        public static readonly DayScript OpenOceanDay = BuildOcean();

        static readonly WeatherPreset[] FixedLake = BuildFixed(VenueClimate.InlandLake);
        static readonly WeatherPreset[] FixedBay = BuildFixed(VenueClimate.Bay);
        static readonly WeatherPreset[] FixedOcean = BuildFixed(VenueClimate.OpenOcean);

        public static readonly string[] KindNames = { "Auto (day script)", "Clear", "Fair Cumulus", "Overcast", "Squall", "Marine Fog" };

        public static DayScript ScriptFor(VenueClimate c) => c == VenueClimate.Bay ? BayDay : c == VenueClimate.OpenOcean ? OpenOceanDay : InlandLakeDay;

        /// <summary>The fixed preset for a weather kind (Auto has none: null).</summary>
        public static WeatherPreset Fixed(VenueClimate c, WeatherKind k)
        {
            if (k == WeatherKind.Auto) return null;
            var set = c == VenueClimate.Bay ? FixedBay : c == VenueClimate.OpenOcean ? FixedOcean : FixedLake;
            return set[(int)k];
        }

        static WeatherPreset P(string name, AerosolType aer) => new WeatherPreset(name) { Aerosol = aer };

        static DayScript BuildLake()
        {
            const AerosolType a = AerosolType.Continental;
            var night = P("Clear night", a); night.AcCover = 0.08; night.CiCover = 0.12; night.Linke = 2.6; night.AirTempC = 13; night.DewPointC = 9.5; night.WaterTempC = 18; night.Turbulence = 0.05;
            var dawn = P("Morning mist", a); dawn.CiCover = 0.1; dawn.Linke = 2.8; dawn.AirTempC = 9.5; dawn.DewPointC = 9.0; dawn.WaterTempC = 18; dawn.Mist = 0.55; dawn.DryVisibilityKm = 30; dawn.Turbulence = 0.02;
            var morning = P("Mist lifting", a); morning.CuCover = 0.05; morning.CuDensity = 0.5; morning.CuThickM = 500; morning.CiCover = 0.12; morning.Linke = 2.9; morning.AirTempC = 14; morning.DewPointC = 9.5; morning.WaterTempC = 18; morning.Mist = 0.15; morning.Turbulence = 0.15;
            var midday = P("Midday cumulus", a); midday.CuCover = 0.28; midday.CuDensity = 0.62; midday.CuThickM = 900; midday.CiCover = 0.1; midday.Linke = 3.0; midday.AirTempC = 22; midday.DewPointC = 10; midday.WaterTempC = 18.5; midday.Turbulence = 0.45;
            var building = P("Cumulus building", a); building.CuCover = 0.45; building.CuDensity = 0.78; building.CuThickM = 1800; building.AcCover = 0.1; building.CiCover = 0.18; building.Linke = 3.1; building.AirTempC = 25; building.DewPointC = 12; building.WaterTempC = 19; building.Turbulence = 0.55;
            var squall = P("Afternoon squall", a); squall.CuCover = 0.6; squall.CuDensity = 0.92; squall.CuThickM = 2600; squall.StCover = 0.25; squall.StBaseM = 900; squall.CiCover = 0.3; squall.Squall = 0.9; squall.Linke = 3.2; squall.AirTempC = 21; squall.DewPointC = 14; squall.WaterTempC = 19; squall.Turbulence = 0.3;
            var clearing = P("Clearing", a); clearing.CuCover = 0.32; clearing.CuDensity = 0.7; clearing.CuThickM = 1400; clearing.AcCover = 0.3; clearing.CiCover = 0.25; clearing.Squall = 0.15; clearing.Linke = 3.3; clearing.AirTempC = 21; clearing.DewPointC = 13; clearing.WaterTempC = 19; clearing.Turbulence = 0.25;
            var glow = P("Evening glow", a); glow.CuCover = 0.1; glow.CuDensity = 0.5; glow.CuThickM = 700; glow.AcCover = 0.35; glow.AcDensity = 0.55; glow.CiCover = 0.28; glow.Linke = 3.6; glow.AirTempC = 19; glow.DewPointC = 12; glow.WaterTempC = 19; glow.Turbulence = 0.1;
            var late = P("Clear night", a); late.CuCover = 0.03; late.AcCover = 0.15; late.CiCover = 0.15; late.Linke = 2.8; late.AirTempC = 15; late.DewPointC = 11; late.WaterTempC = 18.5; late.Turbulence = 0.05;
            return new DayScript("Inland lake", new[] { 1.0, 5.5, 8.5, 11.5, 14.0, 16.0, 17.75, 19.75, 22.5 },
                new[] { night, dawn, morning, midday, building, squall, clearing, glow, late });
        }

        static DayScript BuildBay()
        {
            const AerosolType a = AerosolType.Maritime;
            var night = P("Marine layer", a); night.StCover = 0.85; night.StDensity = 0.8; night.StBaseM = 260; night.StThickM = 380; night.MarineLayer = 0.85; night.MarineBaseM = 220; night.MarineTopM = 520; night.Linke = 4.2; night.DryVisibilityKm = 25; night.AirTempC = 12.5; night.DewPointC = 11.2; night.WaterTempC = 13; night.Turbulence = 0.03;
            var dawn = P("Marine layer, low", a); dawn.StCover = 0.95; dawn.StDensity = 0.85; dawn.StBaseM = 140; dawn.StThickM = 420; dawn.MarineLayer = 1.0; dawn.MarineBaseM = 70; dawn.MarineTopM = 480; dawn.Mist = 0.2; dawn.Linke = 4.3; dawn.DryVisibilityKm = 20; dawn.AirTempC = 12; dawn.DewPointC = 11.5; dawn.WaterTempC = 13; dawn.Turbulence = 0.02;
            var lifting = P("Marine layer lifting", a); lifting.StCover = 0.6; lifting.StDensity = 0.7; lifting.StBaseM = 380; lifting.StThickM = 300; lifting.MarineLayer = 0.55; lifting.MarineBaseM = 300; lifting.MarineTopM = 550; lifting.Linke = 4.1; lifting.DryVisibilityKm = 25; lifting.AirTempC = 15; lifting.DewPointC = 11; lifting.WaterTempC = 13.5; lifting.Turbulence = 0.15;
            var clearing = P("Afternoon clearing", a); clearing.StCover = 0.08; clearing.StBaseM = 450; clearing.CuCover = 0.06; clearing.CuDensity = 0.5; clearing.CuThickM = 500; clearing.MarineLayer = 0.08; clearing.Linke = 3.8; clearing.DryVisibilityKm = 30; clearing.AirTempC = 19; clearing.DewPointC = 10; clearing.WaterTempC = 14; clearing.Turbulence = 0.3;
            var haze = P("Salt haze", a); haze.StCover = 0.04; haze.CiCover = 0.12; haze.Linke = 4.1; haze.DryVisibilityKm = 22; haze.AirTempC = 18; haze.DewPointC = 11; haze.WaterTempC = 14; haze.Turbulence = 0.25;
            var dusk = P("Fog bank returning", a); dusk.StCover = 0.4; dusk.StDensity = 0.75; dusk.StBaseM = 260; dusk.StThickM = 350; dusk.MarineLayer = 0.4; dusk.MarineBaseM = 220; dusk.MarineTopM = 500; dusk.CiCover = 0.15; dusk.Linke = 4.3; dusk.DryVisibilityKm = 22; dusk.AirTempC = 15; dusk.DewPointC = 11.5; dusk.WaterTempC = 13.5; dusk.Turbulence = 0.05;
            var late = P("Marine layer", a); late.CopyFrom(night); late.StCover = 0.75; late.MarineLayer = 0.75;
            return new DayScript("Bay", new[] { 1.0, 6.5, 10.5, 13.5, 16.0, 19.0, 22.5 },
                new[] { night, dawn, lifting, clearing, haze, dusk, late });
        }

        static DayScript BuildOcean()
        {
            const AerosolType a = AerosolType.Maritime;
            WeatherPreset Trade(string n, double cu, double thick, double linke, double t, double td)
            {
                var p = P(n, a); p.CuCover = cu; p.CuDensity = 0.7; p.CuThickM = thick; p.CuBaseM = -1; p.Linke = linke; p.DryVisibilityKm = 35;
                p.AirTempC = t; p.DewPointC = td; p.WaterTempC = 22; p.Turbulence = 0.1; return p;
            }
            var night = Trade("Trade cumulus", 0.22, 1100, 3.4, 21.5, 17.5);
            var morning = Trade("Trade cumulus", 0.3, 1200, 3.5, 22.5, 17.8);
            var noon = Trade("Trade cumulus, horizon haze", 0.36, 1400, 3.7, 24, 18); noon.CiCover = 0.1; noon.DryVisibilityKm = 28;
            var squall = Trade("Squall curtains", 0.48, 2600, 3.6, 23, 18.5); squall.Squall = 0.75; squall.CuDensity = 0.88; squall.CiCover = 0.25; squall.StCover = 0.1; squall.StBaseM = 700;
            var after = Trade("Trade cumulus", 0.34, 1500, 3.7, 23, 18); after.Squall = 0.15;
            var glow = Trade("Evening glow", 0.28, 1000, 3.9, 22.5, 18); glow.AcCover = 0.18;
            return new DayScript("Open ocean", new[] { 2.0, 8.0, 12.5, 15.25, 17.5, 19.75 },
                new[] { night, morning, noon, squall, after, glow });
        }

        static WeatherPreset[] BuildFixed(VenueClimate c)
        {
            var aer = c == VenueClimate.InlandLake ? AerosolType.Continental : AerosolType.Maritime;
            double linkeBase = c == VenueClimate.InlandLake ? 2.8 : 3.6;
            double water = c == VenueClimate.InlandLake ? 18 : c == VenueClimate.Bay ? 13.5 : 22;
            var set = new WeatherPreset[6];

            var clear = P("Clear", aer); clear.CiCover = 0.05; clear.Linke = linkeBase; clear.DryVisibilityKm = c == VenueClimate.InlandLake ? 60 : 35;
            clear.AirTempC = water + 3; clear.DewPointC = water - 7; clear.WaterTempC = water; clear.Turbulence = 0.3;
            set[(int)WeatherKind.Clear] = clear;

            var fair = P("Fair Cumulus", aer); fair.CuCover = 0.35; fair.CuDensity = 0.65; fair.CuThickM = 1000; fair.CiCover = 0.1; fair.Linke = linkeBase + 0.2;
            fair.DryVisibilityKm = 40; fair.AirTempC = water + 4; fair.DewPointC = water - 6; fair.WaterTempC = water; fair.Turbulence = 0.35;
            set[(int)WeatherKind.FairCumulus] = fair;

            var over = P("Overcast", aer); over.StCover = 0.96; over.StDensity = 0.85; over.StBaseM = 700; over.StThickM = 650; over.AcCover = 0.4; over.CuCover = 0.15; over.CuDensity = 0.6;
            over.Linke = linkeBase + 0.5; over.DryVisibilityKm = 20; over.AirTempC = water - 1; over.DewPointC = water - 4; over.WaterTempC = water; over.Turbulence = 0.05;
            set[(int)WeatherKind.Overcast] = over;

            var sq = P("Squall", aer); sq.CuCover = 0.55; sq.CuDensity = 0.92; sq.CuThickM = 2800; sq.StCover = 0.25; sq.StBaseM = 900; sq.CiCover = 0.3; sq.Squall = 1.0;
            sq.Linke = linkeBase + 0.3; sq.DryVisibilityKm = 30; sq.AirTempC = water + 2; sq.DewPointC = water - 3; sq.WaterTempC = water; sq.Turbulence = 0.3;
            set[(int)WeatherKind.Squall] = sq;

            var fog = P("Marine Fog", AerosolType.Maritime); fog.StCover = 0.92; fog.StDensity = 0.8; fog.StBaseM = 90; fog.StThickM = 380; fog.MarineLayer = 1.0; fog.MarineBaseM = 0; fog.MarineTopM = 320; fog.Mist = 0.45;
            fog.Linke = 4.5; fog.DryVisibilityKm = 15; fog.AirTempC = water; fog.DewPointC = water - 0.4; fog.WaterTempC = water; fog.Turbulence = 0.0;
            set[(int)WeatherKind.MarineFog] = fog;
            return set;
        }
    }
}
