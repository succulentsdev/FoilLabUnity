// GhostSkipper.cs — the unseen second sailor of a two-up boat sailed by one player (Mass.Ghost kg; Hobie 16). The ghost sits
// aft by the tiller (Crew.GhostX) on the player's side and mirrors the player's stance: on the tramp while the player is, hiking
// off the windward hull while the player hikes or trapezes, and out on the second wire when she is overpowered (the windward
// hull well up). It is real mass at its own position: the CG, the righting moment and the inertia all see it.
using System;

namespace FoilLab.Sim
{
    public static class GhostSkipper
    {
        public const double TrapOnDeg = 5;     // heel to leeward (windward hull flying high) at which the ghost goes out on the wire
        public const double TrapOffDeg = 1;   // and below which it comes back to hiking
        public const double TrapTau = 1.2;    // s, getting out on / in off the wire
        public const double MoveTau = 0.6;    // s, moving across the boat (tacks, stance changes)
        const double SeatAboveTramp = 0.3;    // body CG above the tramp / deck when seated or hiking
        public const double FadeFromKt = 8;   // TwoUp.Auto: no ghost weight up to this wind,
        public const double FadeToKt = 14;    // all of it from this wind (smoothstep between)
        public const double WindTau = 10;     // s, the wind average that sets it (a gust does not)
        public const double MassTau = 3;      // s, the weight coming on / off (she settles, she does not drop)

        /// <summary>The ghost's weight for a wind (kt, already averaged).</summary>
        public static double MassTarget(double max, TwoUp mode, double windKt)
        {
            if (max <= 0 || mode == TwoUp.Off) return 0;
            if (mode == TwoUp.Always) return max;
            double t = Clamp((windKt - FadeFromKt) / (FadeToKt - FadeFromKt), 0, 1);
            return max * t * t * (3 - 2 * t);
        }

        /// <summary>Where the ghost wants to be. side: +1 starboard, -1 port (the player's side); trap: 0 hiking .. 1 on the wire;
        /// heelWwDeg: heel to windward of that side (the ghost comes in with the crew when she heels onto them).</summary>
        public static CrewPos Target(BoatParams b, int side, CrewMode playerMode, double trap, double heelWwDeg, double crewInDeg)
        {
            var c = b.Crew;
            double lever = playerMode == CrewMode.Tramp ? c.LeverTramp
                : playerMode == CrewMode.Hike ? c.LeverHike
                : c.LeverHike + (c.LeverTrapeze - c.LeverHike) * Clamp(trap, 0, 1);
            lever *= Clamp(1 - (heelWwDeg - crewInDeg) / 15, 0.15, 1);
            int s = side < 0 ? -1 : 1;
            return new CrewPos { x = c.GhostX, y = b.Hull.TramY + SeatAboveTramp, z = s * lever, lever = lever };
        }

        /// <summary>The wire share: out while the player is on the wire and she heels to leeward past TrapOnDeg, in below
        /// TrapOffDeg (hysteresis between), each over TrapTau.</summary>
        public static double StepTrap(double trap, double heelLeeDeg, bool playerOnWire, double dt)
        {
            double target = !playerOnWire ? 0 : heelLeeDeg > TrapOnDeg ? 1 : heelLeeDeg < TrapOffDeg ? 0 : trap > 0.5 ? 1 : 0;
            return dt > 0 ? trap + (target - trap) * (1 - Math.Exp(-dt / TrapTau)) : target;
        }

        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
    }
}
