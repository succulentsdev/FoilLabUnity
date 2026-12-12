// Actuator.cs — rate-limited, eased motion for hardware the crew or hydraulics move (jib furler, foil cant, rake / flap trim).
// A symmetric trapezoid velocity profile: it accelerates at a fixed rate, cruises, and brakes so it arrives at the target with
// zero speed (soft start, soft stop at the mechanical end). `fullTime` is the time a full 0→1 travel takes from rest.
// Pure C#, no UnityEngine, no allocations: state is the caller's (value, vel) pair.
using System;

namespace FoilLab.Sim
{
    public static class Actuator
    {
        /// <summary>Share of a full travel's time spent speeding up (and the same again slowing down).</summary>
        public const double EaseShare = 0.3;

        /// <summary>Move v toward target by dt, easing at both ends. vel is carried between calls (units per second).
        /// A full 0→1 travel from rest takes fullTime seconds; span scales the travel (1 = a 0..1 control).</summary>
        public static void Ease(ref double v, ref double vel, double target, double dt, double fullTime, double span = 1)
        {
            if (!(dt > 0)) return;
            if (!(fullTime > 1e-6)) { v = target; vel = 0; return; }
            double vmax = span / (fullTime * (1 - EaseShare));
            double a = vmax / (EaseShare * fullTime);
            double dist = target - v, ad = Math.Abs(dist);
            if (ad < 1e-9 && Math.Abs(vel) < 1e-6) { v = target; vel = 0; return; }
            double dir = dist >= 0 ? 1 : -1;
            // the fastest speed from which a stops at the target: v² = 2·a·d
            double want = dir * Math.Min(vmax, Math.Sqrt(2 * a * ad));
            double dv = want - vel, step = a * dt;
            vel += dv > step ? step : dv < -step ? -step : dv;
            double nv = v + vel * dt;
            if ((target - v) * (target - nv) <= 0) { v = target; vel = 0; }   // reached or crossed the target
            else v = nv;
        }

        /// <summary>The same step with the whole travel measured in a control's own units (e.g. rake −2..6 → span 8).</summary>
        public static bool AtRest(double v, double vel, double target, double tol = 1e-4) => Math.Abs(target - v) <= tol && Math.Abs(vel) <= tol;
    }
}
