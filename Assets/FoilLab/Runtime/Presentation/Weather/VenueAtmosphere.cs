// VenueAtmosphere.cs — per-venue nudges to the physical sky / fog / exposure that SkyWeatherController drives from the weather sim.
// San Diego Bay: a cool marine haze (denser, bluer aerosol scatter, a deeper layer) so the downtown skyline 2-3 km off separates from the
// piers and water in front of it, and a smaller midday exposure lift so sunlit sandstone and glass sit in the mid-tones, not at white.
using UnityEngine;

namespace FoilLab
{
    public readonly struct VenueAtmosphere
    {
        /// <summary>Fog extinction multiplier (1 = the sim's), minimum haze-layer top (m), fog albedo (the scatter tint), midday EV lift (null = the controller's).</summary>
        public readonly float HazeMul, MinHazeTop; public readonly Color Albedo; public readonly float? MiddayLift;
        /// <summary>Far-range aerial perspective (0 / white = the sim's own): TargetMfpM is the fog's mean free path at the surface in world metres (replaces the
        /// sim's value, and the cap that keeps shafts visible); MaxFogDistM raises HDRP's fog distance clamp (default 20 km); FogTint multiplies the sky-colour fog.</summary>
        public readonly float TargetMfpM, MaxFogDistM; public readonly Color FogTint;
        public VenueAtmosphere(float hazeMul, float minTop, Color albedo, float? middayLift, float targetMfpM = 0f, float maxFogDistM = 0f, Color? fogTint = null)
        { HazeMul = hazeMul; MinHazeTop = minTop; Albedo = albedo; MiddayLift = middayLift; TargetMfpM = targetMfpM; MaxFogDistM = maxFogDistM; FogTint = fogTint ?? Color.white; }

        public static readonly VenueAtmosphere Default = new VenueAtmosphere(1f, 0f, Color.white, null);

        public static VenueAtmosphere For(string lake)
        {
            switch (lake)
            {
                case "sandiego": return new VenueAtmosphere(1.8f, 380f, new Color(0.84f, 0.91f, 1.0f), 0.1f);
                // Garda: mountains 3.5-25 km away (world m). Surface mfp 20 km -> veil 1-exp(-d/20 km): 7 % at 1.4 km, 41 % at 10.5 km (15 km geo), 65 % at 21 km
                // (30 km geo), plus the PB sky's own share. Haze layer 5 km deep (scale height ~720 m) so summits at ~1 km are clearer than the bases.
                case "garda": return new VenueAtmosphere(1f, 5000f, new Color(0.88f, 0.92f, 1.0f), null, 20000f, 42000f, new Color(0.90f, 0.95f, 1.0f));
            }
            return Default;
        }
    }
}
