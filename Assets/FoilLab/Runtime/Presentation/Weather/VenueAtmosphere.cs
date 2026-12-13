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
        public VenueAtmosphere(float hazeMul, float minTop, Color albedo, float? middayLift) { HazeMul = hazeMul; MinHazeTop = minTop; Albedo = albedo; MiddayLift = middayLift; }

        public static readonly VenueAtmosphere Default = new VenueAtmosphere(1f, 0f, Color.white, null);

        public static VenueAtmosphere For(string lake)
        {
            switch (lake)
            {
                case "sandiego": return new VenueAtmosphere(1.8f, 380f, new Color(0.84f, 0.91f, 1.0f), 0.1f);
            }
            return Default;
        }
    }
}
