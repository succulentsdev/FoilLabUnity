// GhostSkipper.cs — the unseen second sailor of a two-up boat sailed by one player (Mass.Ghost kg; Hobie 16). The ghost sits
// by the tiller (Crew.GhostX, back to Crew.GhostXAft at speed) on the player's side and mirrors the player's stance: on the tramp while the player is, hiking
// off the windward hull while the player hikes or trapezes, and out on the second wire when she is overpowered (the windward
// hull well up). It is real mass at its own position: the CG, the righting moment and the inertia all see it.
// Light air (Crew.GhostXFwd): it sails like a good crew, forward by the shrouds and on the leeward side, so she heels a few
// degrees onto the lee hull, lifts her transoms clear and floats the windward hull light; it walks back and up to windward as
// the breeze builds (gone by LightToKt) or she heels past LeeHeelDeg.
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
        public const double FadeFromKt = 4;   // TwoUp.Auto: no ghost weight up to this wind (Grant 2026-12-17: 4, so the light-air crew work counts),
        public const double FadeToKt = 14;    // all of it from this wind (smoothstep between)
        public const double WindTau = 10;     // s, the wind average that sets it (a gust does not)
        public const double MassTau = 3;      // s, the weight coming on / off (she settles, she does not drop)
        public const double LightFromKt = 6;  // light-air crew work in full up to this wind (kt, averaged),
        public const double LightToKt = 12;   // none from this one (smoothstep between)
        public const double LeeHeelDeg = 4;   // heel to leeward the light-air crew aims for: over it they come back up to windward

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
        public static CrewPos Target(BoatParams b, int side, CrewMode playerMode, double trap, double heelWwDeg, double crewInDeg, double u = 0, double pitch = 0,
            double windKt = 99, int tackSide = 0, double heelLeeDeg = 0)
        {
            var c = b.Crew;
            double light = LightShare(c, windKt);
            double x = c.GhostX + (c.GhostXFwd.HasValue ? (c.GhostXFwd.Value - c.GhostX) * light : 0);
            if (c.GhostXAft.HasValue)
            {   // light air: forward on the tiller extension, lifting the transom clear; as she gets over the hump (Fr 0.5 → 1.2 on
                // the hull length) and whenever the bow drops, back to the rear corner casting (one foot on the hull, one on the casting)
                double fr = Math.Abs(u) / Math.Sqrt(9.81 * b.Hull.Length);
                double t = Clamp((fr - 0.5) / 0.7, 0, 1) + Clamp(-pitch * 180 / Math.PI / 5, 0, 1);
                x += (c.GhostXAft.Value - c.GhostX) * Clamp(t, 0, 1);
            }
            double lever = playerMode == CrewMode.Tramp ? c.LeverTramp
                : playerMode == CrewMode.Hike ? c.LeverHike
                : c.LeverHike + (c.LeverTrapeze - c.LeverHike) * Clamp(trap, 0, 1);
            lever *= Clamp(1 - (heelWwDeg - crewInDeg) / 15, 0.15, 1);
            int s = side < 0 ? -1 : 1;
            double z = s * lever;
            if (light > 0 && tackSide != 0 && playerMode == CrewMode.Tramp)
            {   // to leeward until she has her few degrees of lee heel, then easing back toward the middle and the windward side
                double lee = light * Clamp((LeeHeelDeg + 1 - heelLeeDeg) / 2, 0, 1);
                z += (-Math.Sign(tackSide) * c.GhostZLee - z) * lee;
            }
            return new CrewPos { x = x, y = b.Hull.TramY + SeatAboveTramp, z = z, lever = Math.Abs(z) };
        }

        /// <summary>How much light-air crew work (1 in a drifter, 0 from LightToKt): none for a class without Crew.GhostXFwd.</summary>
        public static double LightShare(CrewParams c, double windKt)
        {
            if (!c.GhostXFwd.HasValue) return 0;
            double t = Clamp((windKt - LightFromKt) / (LightToKt - LightFromKt), 0, 1);
            return 1 - t * t * (3 - 2 * t);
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
