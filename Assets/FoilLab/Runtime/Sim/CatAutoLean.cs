// CatAutoLean.cs — the small cats' auto-crew weight: pure C#, no Unity types.
// The crew stays locked to the rail (or the wire). Lean is one continuous number: 0 = sat out on the rail (hiked), 1 = fully out on the trapeze wire.
// Those are the only two positions; the auto-crew sits hiked and only trapezes out when the windward hull is flying or right on the edge of it
// (or she is heeled hard to leeward); it moves slowly, and a player lean (hold out / in) overrides it and is held for a few seconds, so a gust you
// can see coming can be met before the hull lifts. Fore / aft trim is a slow creep along the rail.
using System;

namespace FoilLab.Sim
{
    public struct CatLeanInput
    {
        /// <summary>Heel to leeward, degrees (+ = leeward down), and its rate (deg/s).</summary>
        public double HeelLeeDeg, RollRateLeeDegS;
        /// <summary>Windward hull immersion 0..1 (1 = well in the water, 0 = clear of it).</summary>
        public double WindwardWet01;
        public bool PlayerOut, PlayerIn;
    }

    public sealed class CatAutoLean
    {
        public const double OutRate = 0.40, InRate = 0.60;                // per second: autopilot lean (full range in 2.5 s out)
        public const double PlayerOutRate = 0.55, PlayerInRate = 0.90;    // per second: the player's own lean
        public const double HoldSeconds = 2.5;                            // a player lean is held this long after the key is let go
        public const double EdgeWetStart = 0.70, EdgeWetFull = 0.25;      // windward hull immersion where the auto-crew starts / is fully on
        public const double HeelStartDeg = 6.0, HeelFullDeg = 10.0;       // leeward heel that calls for lean whatever the hull is doing

        /// <summary>The lean the crew is at now, 0..1.</summary>
        public double Lean { get; private set; }
        /// <summary>Where the lean should be to counter the heel, 0..1 (what the HUD marker shows).</summary>
        public double Need { get; private set; }
        /// <summary>The auto-crew's own target, 0 when the hull is not near flying.</summary>
        public double AutoTarget { get; private set; }
        /// <summary>0..1 how close the windward hull is to flying (or how far over she is heeled).</summary>
        public double Activation { get; private set; }

        double _hold, _held;

        public void Reset(double lean) { Lean = Clamp(lean, 0, 1); _hold = 0; _held = Lean; }

        public static double Smooth01(double t) { t = Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

        /// <summary>0 with the windward hull well down, 1 with it clear; grows over the last stretch of immersion, or with heel to leeward.</summary>
        public static double ActivationOf(double windwardWet01, double heelLeeDeg)
        {
            double wetAct = Smooth01((EdgeWetStart - windwardWet01) / (EdgeWetStart - EdgeWetFull));
            double heelAct = Smooth01((heelLeeDeg - HeelStartDeg) / (HeelFullDeg - HeelStartDeg));
            return Math.Max(wetAct, heelAct);
        }

        /// <summary>-1..1: how much more righting moment the heel (with a roll-rate lead) is asking for. 0 near upright.</summary>
        public static double DemandOf(double heelLeeDeg, double rollRateLeeDegS)
            => Clamp((heelLeeDeg + 0.35 * rollRateLeeDegS - 1.0) / 9.0, -1, 1);

        /// <param name="drive">false: the weight is being moved by something else (the player's manual crew): only the target is computed and Lean follows leanNow.</param>
        public void Step(in CatLeanInput i, double dt, bool drive, double leanNow)
        {
            double act = ActivationOf(i.WindwardWet01, i.HeelLeeDeg);
            double dem = DemandOf(i.HeelLeeDeg, i.RollRateLeeDegS);
            double lead = act * Clamp(0.45 + 0.55 * dem, 0, 1);
            Activation = act;
            AutoTarget = act > 0.02 ? lead : 0.0;
            Need = Clamp(lead + (1 - act) * 0.55 * Math.Max(0, dem), 0, 1);
            if (!drive) { Lean = Clamp(leanNow, 0, 1); _held = Lean; _hold = 0; return; }
            if (!(dt > 0)) return;

            double target;
            if (i.PlayerOut && !i.PlayerIn) { target = 1; _hold = HoldSeconds; }
            else if (i.PlayerIn && !i.PlayerOut) { target = 0; _hold = HoldSeconds; }
            else if (_hold > 0) { _hold -= dt; target = Math.Max(AutoTarget, _held); }
            else target = AutoTarget;

            double rate = target > Lean
                ? (i.PlayerOut && !i.PlayerIn ? PlayerOutRate : OutRate)
                : (i.PlayerIn && !i.PlayerOut ? PlayerInRate : InRate);
            double step = rate * dt;
            Lean = Math.Abs(target - Lean) <= step ? target : Lean + Math.Sign(target - Lean) * step;
            Lean = Clamp(Lean, 0, 1);
            if (i.PlayerOut != i.PlayerIn) _held = Lean;   // a player lean is held where it was let go
        }

        /// <summary>The fore / aft spot the auto-crew likes (ForeAftNorm, -1 aft .. +1 bow): well forward in light going, aft as the bows bury.</summary>
        public static double ForeAftTarget(double speedKt, double bowImmersion)
        {
            double slow = 1 - Smooth01((speedKt - 3.0) / 5.0);     // under ~3 kt: forward, to lift the sterns; gone by ~8 kt
            double bury = Clamp(bowImmersion * 6.0, 0, 1);          // bows going under: aft
            return Clamp(-0.40 + 0.35 * slow - 0.45 * bury, -1, 1);
        }

        /// <summary>Slow creep toward the target (CatamaranCrewCommand.ForeAftInput units): about 0.3 normalised units a second at most, with a dead band.</summary>
        public static double ForeAftInput(double current, double target)
        {
            double e = target - current;
            if (Math.Abs(e) < 0.04) return 0;
            return Clamp(e * 1.2, -0.22, 0.22);
        }

        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
