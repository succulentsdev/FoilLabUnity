// LiftingSurface.cs — the pieces of FoilSim.DoSeg that the Realism model adds to the shared lifting-segment routine:
// unsteady lift build-up (a first-order Wagner lag, 30–80 ms), the ventilated-section penalty (CLmax falls to ~40 %, drag ×3)
// and the gain-scheduled ride-height flap PID. Pure arithmetic: no state of its own, no allocation.
using System;

namespace FoilLab.Sim
{
    public static class LiftingSurface
    {
        public const double LagMin = 0.03, LagMax = 0.08;   // s
        public const double LagChords = 2;                  // with Wagner() below: ~90 % of the steady lift after ~3 chords of travel

        /// <summary>Lift lag time constant: LagChords chords of travel at speed u, held within 30–80 ms.</summary>
        public static double LagTau(double chord, double u) => Math.Max(LagMin, Math.Min(LagMax, LagChords * chord / Math.Max(0.5, Math.Abs(u))));

        /// <summary>One step of the first-order lag of the section lift coefficient toward its quasi-steady value.</summary>
        public static double Lag(double state, double target, double dt, double tau) => dt > 0 ? state + (target - state) * (1 - Math.Exp(-dt / tau)) : target;

        /// <summary>Wagner-shaped response: half of a step change in incidence arrives at once, the rest follows the lagged state
        /// (lift after a step ≈ 1 − ½·e^(−t/τ), the usual one-pole fit of Wagner's function).</summary>
        public static double Wagner(double quasiSteady, double lagged) => 0.5 * (quasiSteady + lagged);

        /// <summary>Ventilation at fraction k (0 wetted … 1 fully ventilated): |CL| capped at CLmax·(1 − 0.6k); cdMul = 1 + 2k is the
        /// profile-drag factor (×3 fully ventilated; the induced part already follows CL²).</summary>
        public static double Ventilated(double cl, double clMax, double k, out double cdMul)
        {
            k = Math.Max(0, Math.Min(1, k));
            cdMul = 1 + 2 * k;
            double cap = clMax * (1 - 0.6 * k);
            return cl > cap ? cap : cl < -cap ? -cap : cl;
        }
    }

    /// <summary>Ride-height flap controller (Realism): PID on ride-height error with gains scheduled by 1/q (the same flap angle
    /// makes q-proportional lift, so loop gain stays put from take-off to top speed), a rate limit on the flap and conditional
    /// integration (anti-windup: the integrator holds while the output is saturated in the direction it would push).</summary>
    public static class RideHeightPid
    {
        public const double ScheduleMin = 0.4, ScheduleMax = 2.5;

        public static double Schedule(double q, double qRef) => q > 1 ? Math.Max(ScheduleMin, Math.Min(ScheduleMax, qRef / q)) : ScheduleMax;

        /// <summary>Advance the flap one step. e = target − ride (m), eDot its rate (m/s, usually −Vy), extra = feed-forward terms
        /// already in radians, tau = actuator time constant (s). Returns the new flap angle, lagged and rate-limited from `flap`.</summary>
        public static double Step(double e, double eDot, double extra, double kp, double ki, double kd, double max, double rateMax,
                                  double tau, double sched, double dt, bool integrate, double flap, ref double integ)
        {
            double pd = sched * (kp * e + kd * eDot) + extra;
            double u = pd + integ;
            if (integrate)
            {
                double ni = integ + dt * sched * ki * e;
                double un = pd + ni;
                bool satHi = un > max && e > 0, satLo = un < -max && e < 0;   // only wind up away from a limit
                if (!satHi && !satLo) integ = Math.Max(-max, Math.Min(max, ni));
                u = pd + integ;
            }
            double tgt = Math.Max(-max, Math.Min(max, u));
            double want = (tgt - flap) * (1 - Math.Exp(-dt / tau));   // actuator lag, then its slew limit
            double step = rateMax * dt;
            return flap + Math.Max(-step, Math.Min(step, want));
        }
    }
}
