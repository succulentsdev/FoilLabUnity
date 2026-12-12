// RaceRules.cs — lightweight World Sailing RRS right-of-way (Part 2) between two boats, in the sim's frame. Pure, allocation-free.
//   Rule 10  opposite tacks: port keeps clear of starboard.
//   Rule 11  same tack, overlapped: windward keeps clear of leeward.
//   Rule 12  same tack, not overlapped: clear astern keeps clear of clear ahead.
//   Rule 14  avoid contact: everyone, when contact is imminent (RaceRules.Imminent).
using System;

namespace FoilLab.Sim
{
    public enum RuleKind { None = 0, PortStarboard = 10, WindwardLeeward = 11, ClearAstern = 12, AvoidContact = 14 }

    public struct RightOfWay
    {
        public RuleKind Rule;
        public bool MeKeepClear, OtherKeepClear;
    }

    public static class RaceRules
    {
        /// <summary>Who must keep clear of whom, seen from boat "me" at (mx, mz) heading mpsi and boat "o" at (ox, oz) heading opsi. len = boat length (m).</summary>
        public static RightOfWay Assess(double mx, double mz, double mpsi, double ox, double oz, double opsi, double len)
        {
            var r = new RightOfWay();
            int mt = RaceMath.TackOf(mpsi), ot = RaceMath.TackOf(opsi);
            if (mt != ot)
            {   // Rule 10: starboard tack (+1) has right of way
                r.Rule = RuleKind.PortStarboard; r.MeKeepClear = mt < 0; r.OtherKeepClear = ot < 0; return r;
            }
            double rx = ox - mx, rz = oz - mz;
            double fwd = RaceMath.Ahead(mpsi, rx, rz), lat = RaceMath.Starboard(mpsi, rx, rz);   // other relative to me
            bool overlapped = Math.Abs(fwd) < len * 1.0;
            if (overlapped)
            {
                // wind comes over the tack's side: starboard tack -> windward is to starboard
                bool otherWindward = mt > 0 ? lat > 0 : lat < 0;
                r.Rule = RuleKind.WindwardLeeward; r.MeKeepClear = !otherWindward; r.OtherKeepClear = otherWindward; return r;
            }
            r.Rule = RuleKind.ClearAstern; r.MeKeepClear = fwd > 0; r.OtherKeepClear = fwd < 0;   // other ahead of me -> I am astern
            return r;
        }

        /// <summary>Closest point of approach of o relative to me given velocities (m/s). Returns the time (s, clamped 0..horizon) and the miss distance (m).</summary>
        public static void Cpa(double rx, double rz, double rvx, double rvz, double horizon, out double t, out double miss)
        {
            double v2 = rvx * rvx + rvz * rvz;
            t = v2 < 1e-6 ? 0 : -(rx * rvx + rz * rvz) / v2;
            t = RaceMath.Clamp(t, 0, horizon);
            double cx = rx + rvx * t, cz = rz + rvz * t; miss = Math.Sqrt(cx * cx + cz * cz);
        }

        /// <summary>Rule 14 trigger: contact within about a second unless somebody acts.</summary>
        public static bool Imminent(double dist, double t, double miss, double len) => miss < 0.9 * len && t < 1.6 && dist < 3.2 * len;
    }
}
