// AtmosphericState.cs — the air between the camera and the sky: Rayleigh scattering, aerosols (Linke turbidity and
// type), ozone, temperature and humidity, visibility, mist / fog and the marine layer, and optical turbulence.
// Values are physical; WeatherSim eases them toward the active preset and SkyWeatherController maps them onto
// HDRP's PhysicallyBasedSky, Fog and LocalVolumetricFog.
using System;

namespace FoilLab.Sim.Weather
{
    public enum AerosolType { Continental, Maritime, Urban, Desert }

    public sealed class AtmosphericState
    {
        // ---- scattering -------------------------------------------------------------------------------------------
        /// <summary>Multiplier on standard-atmosphere air density (Rayleigh): 1 at sea level, ≈0.78 at Tahoe's 1900 m.</summary>
        public double RayleighScale = 1.0;
        /// <summary>Linke turbidity: 2 very clean, 3 clear, 4–5 hazy / humid marine, 6+ heavy haze or smoke.</summary>
        public double LinkeTurbidity = 3.0;
        public AerosolType Aerosol = AerosolType.Continental;
        /// <summary>Ozone column relative to the standard 300 DU.</summary>
        public double OzoneScale = 1.0;

        // ---- thermodynamics ---------------------------------------------------------------------------------------
        public double AirTempC = 20.0;
        public double WaterTempC = 16.0;
        /// <summary>Relative humidity at the surface, 0..1.</summary>
        public double RelativeHumidity = 0.55;
        /// <summary>Venue height above sea level, metres.</summary>
        public double ElevationM;

        // ---- visibility and fog -----------------------------------------------------------------------------------
        /// <summary>Visibility in dry air at this turbidity, km (the meteorological range before humidity and fog).</summary>
        public double DryVisibilityKm = 40.0;
        /// <summary>Density of ground mist / radiation fog over the water, 0..1 (WeatherSim's mist model writes it).</summary>
        public double Mist;
        /// <summary>Top of the mist layer, metres above the water.</summary>
        public double MistTopM = 25.0;
        /// <summary>Marine stratus layer: 0 none, 1 a full deck.</summary>
        public double MarineLayer;
        /// <summary>Top of the marine layer / inversion height, metres.</summary>
        public double MarineLayerTopM = 450.0;
        /// <summary>Base of the marine layer above the water, metres (0 = fog on the water).</summary>
        public double MarineLayerBaseM = 180.0;
        /// <summary>Rain intensity 0..1 (squall curtains lower visibility).</summary>
        public double Rain;

        // ---- turbulence -------------------------------------------------------------------------------------------
        /// <summary>Optical turbulence (heat shimmer / scintillation) 0..1.</summary>
        public double Turbulence = 0.2;

        // ---- derived (UpdateDerived) ------------------------------------------------------------------------------
        public double DewPointC { get; private set; }
        /// <summary>Lifting condensation level ≈ 125 m per °C of dew-point spread: the cumulus base.</summary>
        public double CondensationLevelM { get; private set; }
        /// <summary>Horizontal visibility near the surface (km) with humidity swelling, mist, marine fog and rain.</summary>
        public double VisibilityKm { get; private set; }
        /// <summary>Extinction coefficient at the surface, 1/m (Koschmieder: 3.912 / visibility).</summary>
        public double SurfaceExtinction { get; private set; }
        /// <summary>HDRP fog's attenuation distance (mean free path), metres.</summary>
        public double MeanFreePathM { get; private set; }
        /// <summary>Scale height of the hazy layer above the surface, metres.</summary>
        public double HazeScaleHeightM { get; private set; }
        /// <summary>Aerosol optical depth at 550 nm implied by the turbidity.</summary>
        public double AerosolOpticalDepth { get; private set; }
        /// <summary>Henyey–Greenstein anisotropy for the aerosol type.</summary>
        public double AerosolAnisotropy { get; private set; }

        public static double DewPoint(double tempC, double rh)
        {
            const double a = 17.62, b = 243.12;   // Magnus (WMO)
            double g = Math.Log(Math.Max(rh, 0.01)) + a * tempC / (b + tempC);
            return b * g / (a - g);
        }

        public static double RelativeHumidityFor(double tempC, double dewC)
        {
            const double a = 17.62, b = 243.12;
            return Math.Exp(a * dewC / (b + dewC) - a * tempC / (b + tempC));
        }

        /// <summary>Recompute the derived quantities; no allocation.</summary>
        public void UpdateDerived()
        {
            double rh = Astro.Clamp(RelativeHumidity, 0.05, 1.0);
            DewPointC = DewPoint(AirTempC, rh);
            CondensationLevelM = Math.Max(125.0 * (AirTempC - DewPointC), 150.0);

            // aerosol optical depth from Linke turbidity (Ineichen 2008 inverts TL ≈ 3.91·AOD·e^(0.689/p) + 0.376·ln(w)
            // + 2 + … ; this keeps the leading AOD term with 1.5 cm of water vapour)
            AerosolOpticalDepth = Math.Max((LinkeTurbidity - 2.0 - 0.376 * Math.Log(1.5)) / (3.91 * Math.Exp(0.689)), 0.01);
            switch (Aerosol)
            {
                case AerosolType.Maritime: AerosolAnisotropy = 0.78; break;
                case AerosolType.Urban: AerosolAnisotropy = 0.70; break;
                case AerosolType.Desert: AerosolAnisotropy = 0.75; break;
                default: AerosolAnisotropy = 0.72; break;
            }

            // hygroscopic growth (Hänel): haze extinction rises as (1 − RH)^−γ
            double gamma = Aerosol == AerosolType.Maritime ? 0.63 : 0.5;
            double grow = Math.Pow((1.0 - Math.Min(rh, 0.985)) / 0.4, -gamma);
            double baseExt = 3.912 / (Math.Max(DryVisibilityKm, 0.5) * 1000.0);
            double ext = baseExt * Math.Max(grow, 1.0);
            ext += Mist * 3.912 / 400.0;                                         // dense mist: ≈400 m visibility
            if (MarineLayerBaseM < 30.0) ext += MarineLayer * 3.912 / 600.0;      // marine fog sitting on the water
            ext += Rain * 3.912 / 3000.0;                                         // heavy rain: ≈3 km
            SurfaceExtinction = ext;
            VisibilityKm = 3.912 / ext / 1000.0;
            MeanFreePathM = 1.0 / ext;
            HazeScaleHeightM = Aerosol == AerosolType.Maritime ? 700.0 : 1200.0;
            if (MarineLayer > 0.2) HazeScaleHeightM = Math.Min(HazeScaleHeightM, MarineLayerTopM);
        }
    }
}
