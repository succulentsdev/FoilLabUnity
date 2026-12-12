// DeckInteraction.cs — what the walker is looking at, and what pressing E there does. Stations are spheres in the boat frame;
// the look ray from the eye picks the nearest one in reach. Each station's action is a small pure step on SimControls (or on the
// assist flags the presentation keeps), so the sim responds the same frame. Prompts are constant strings: no per-frame garbage.
using System;

namespace FoilLab.Sim
{
    public static class DeckInteraction
    {
        public const double Reach = 2.5;   // m, eye to station surface

        /// <summary>Index of the station the ray (origin o, unit direction d, boat frame) points at within reach, or −1.</summary>
        public static int Pick(DeckLayout L, double ox, double oy, double oz, double dx, double dy, double dz, double reach, out double dist)
        {
            int best = -1; dist = double.PositiveInfinity;
            if (L == null) return -1;
            for (int i = 0; i < L.Stations.Count; i++)
            {
                var s = L.Stations[i];
                double px = s.X - ox, py = s.Y - oy, pz = s.Z - oz;
                double t = px * dx + py * dy + pz * dz;               // along the ray to the closest approach
                if (t < 0) continue;
                double qx = px - t * dx, qy = py - t * dy, qz = pz - t * dz;
                double r = s.Radius + 0.02 * t;                      // a little more forgiving far away
                double d2 = qx * qx + qy * qy + qz * qz;
                if (d2 > r * r) continue;
                double hit = t - Math.Sqrt(r * r - d2);
                if (hit < 0) hit = 0;
                if (hit > reach || hit >= dist) continue;
                dist = hit; best = i;
            }
            return best;
        }

        // ---------------- station actions ----------------

        /// <summary>Jib furler: toggle between rolled away (0) and fully out (1); the control ramps toward the target.</summary>
        public static double FurlTarget(double jibFurl) => jibFurl > 0.5 ? 0 : 1;

        /// <summary>Full furl / unfurl of the jib, s (eased at both ends by Actuator).</summary>
        public const double FurlSeconds = 2.8;
        /// <summary>Full ride-height / rake travel, s.</summary>
        public const double RakeSeconds = 0.45;

        public static double Ramp(double v, double target, double rate, double dt)
        {
            double d = rate * dt;
            return v < target ? Math.Min(target, v + d) : Math.Max(target, v - d);
        }

        /// <summary>Foil cant hydraulics: Auto → hold the windward foil up → hold both down → Auto.</summary>
        public static CantHold NextCant(CantHold h) => h == CantHold.Auto ? CantHold.WindwardUp : h == CantHold.WindwardUp ? CantHold.BothDown : CantHold.Auto;

        /// <summary>Ride-height setting through Rake (with AutoRake, rake − 4 shifts the flight controller's target by 0.15 m per unit):
        /// Normal (4) → High (6) → Low (2) → Normal.</summary>
        public static double NextRide(double rake) => rake > 5 ? 2 : rake < 3 ? 4 : 6;

        public static string RideName(double rake) => rake > 5 ? "high" : rake < 3 ? "low" : "normal";

        /// <summary>Trimming at a winch: one mouse-wheel notch is this many sheet units (0–100).</summary>
        public const double SheetPerNotch = 3;

        public static double Sheet(double sheet, double notches) => Math.Max(0, Math.Min(100, sheet + notches * SheetPerNotch));

        /// <summary>The prompt for a station (seated: the helm's stand-up prompt). Constant strings only.</summary>
        public static string Prompt(DeckStation s, SimControls c, bool helmManual, bool autoTrim, bool seated)
        {
            if (seated) return "[E] Leave helm";
            if (s == null) return null;
            switch (s.Kind)
            {
                case DeckStationKind.Helm: return s.Label == "Tiller" ? "[E] Take tiller" : "[E] Take helm";
                case DeckStationKind.Autopilot: return helmManual ? "[E] Autopilot on" : "[E] Autopilot off";
                case DeckStationKind.JibFurl: return c != null && c.JibFurl > 0.5 ? "[E] Furl jib" : "[E] Unfurl jib";
                case DeckStationKind.MainSheet: return autoTrim ? "[E] Trim main by hand  ·  wheel to trim" : "[E] Auto-trim on  ·  wheel trims main";
                case DeckStationKind.JibSheet: return autoTrim ? "[E] Trim jib by hand  ·  wheel to trim" : "[E] Auto-trim on  ·  wheel trims jib";
                case DeckStationKind.FoilCant:
                    if (c == null) return "[E] Foil cant";
                    return c.CantHold == CantHold.Auto ? "[E] Cant: auto → hold windward foil up"
                         : c.CantHold == CantHold.WindwardUp ? "[E] Cant: windward up → both foils down"
                         : "[E] Cant: both down → auto";
                case DeckStationKind.RideHeight:
                    if (c == null) return "[E] Ride height";
                    return c.Rake > 5 ? "[E] Ride height: high → low" : c.Rake < 3 ? "[E] Ride height: low → normal" : "[E] Ride height: normal → high";
            }
            return null;
        }
    }
}
