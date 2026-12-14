// BowCoupling.cs — ties each hull's bow wave to the live waterline from frame to frame, in plain C# (no UnityEngine), web
// frame. WaterUniformDriver.BuildHullFx asks it, per hull, how far the bow wave is engaged and how hard the stem is slamming:
//  - Fade eases the shoulder in as the entry wets and out as the hull lifts clear, from the last wet shape, instead of
//    dropping it in one frame when Wet flips.
//  - Slam is a short transient (rises at once, decays over SlamDecay s) from a sudden rise of the entry depth while the
//    stem drives into the water (the sim's BowSurge, hull velocity minus the wave's orbital velocity), plus the sim's own
//    SlamIntensity while the bow is in. It spikes the curl and its breakup for a moment.
// No allocation per frame: all state lives in fixed arrays.
using System;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class BowCoupling
    {
        /// <summary>Seconds for the shoulder to ease in when the entry wets, and out when the hull lifts clear.</summary>
        public double RiseTime = 0.08, FallTime = 0.16;
        /// <summary>Seconds for a slam to settle back (1/e).</summary>
        public double SlamDecay = 0.3;
        /// <summary>Entry-depth rise rate (m/s) where a slam starts, and the span over which it reaches full strength.</summary>
        public double SlamRate = 0.35, SlamSpan = 1.4;
        /// <summary>Into-the-water speed (m/s, BowSurge) a slam needs: a slow bow settling into a swell is no slam.</summary>
        public double SlamSurgeLo = 1.2, SlamSurgeHi = 4.5;

        readonly double[] _fade, _slam, _prevDepth, _prevT;
        readonly V3[] _bowLocal;
        readonly WaterUniformDriver.BowEntry[] _entry;
        readonly double[] _strength, _pierce;
        readonly bool[] _have;

        public BowCoupling(int hulls)
        {
            _fade = new double[hulls]; _slam = new double[hulls]; _prevDepth = new double[hulls]; _prevT = new double[hulls];
            _bowLocal = new V3[hulls]; _entry = new WaterUniformDriver.BowEntry[hulls]; _strength = new double[hulls];
            _pierce = new double[hulls]; _have = new bool[hulls];
            for (int i = 0; i < hulls; i++) _prevT[i] = double.NaN;
        }

        public void Reset()
        {
            for (int i = 0; i < _fade.Length; i++)
            {
                _fade[i] = 0; _slam[i] = 0; _prevDepth[i] = 0; _prevT[i] = double.NaN; _have[i] = false;
                _entry[i] = default; _strength[i] = 0; _pierce[i] = 0;
            }
        }

        public double Fade(int i) => _fade[i];
        public double Slam(int i) => _slam[i];

        /// <summary>One hull at render time. simT is the sim step time of this output (entry depth only changes per step);
        /// dtRender the render frame's dt (s). entry / strength / bowLocal come in as the live values and go out as the ones to
        /// draw: while the hull is wet with a live entry they pass through (heights eased in); once it lifts clear they hold the
        /// last wet shape (and the stem's last pierce), scaled down by the fade, so the shoulder and the breaker ebb rather than vanish.</summary>
        public void Step(int i, in HullEmitter s, double simT, double dtRender, double simSlam,
            ref WaterUniformDriver.BowEntry entry, ref double strength, ref V3 bowLocal, ref double pierce)
        {
            bool live = s.Wet && entry.Run > 0;
            // ---- slam: a sudden rise in entry depth while the stem drives forward into the water
            if (!double.IsNaN(_prevT[i]) && simT > _prevT[i] + 1e-9)
            {
                double rate = (s.EntryDepth - _prevDepth[i]) / (simT - _prevT[i]);
                double kick = s.Wet ? Clamp01((rate - SlamRate) / SlamSpan) * Smooth(SlamSurgeLo, SlamSurgeHi, s.BowSurge) : 0;
                if (kick > _slam[i]) _slam[i] = kick;
            }
            if (double.IsNaN(_prevT[i]) || simT != _prevT[i]) { _prevDepth[i] = s.EntryDepth; _prevT[i] = simT; }
            if (s.Wet) { double k = Clamp01(simSlam) * Clamp01(s.Immersion * 6); if (k > _slam[i]) _slam[i] = k; }
            if (dtRender > 0) _slam[i] *= Math.Exp(-dtRender / SlamDecay);

            // ---- fade in and out
            double target = live ? 1 : 0;
            double tau = target > _fade[i] ? RiseTime : FallTime;
            if (dtRender > 0) _fade[i] = target + (_fade[i] - target) * Math.Exp(-dtRender / tau);
            if (_fade[i] < 1e-3 && !live) { _fade[i] = 0; _have[i] = false; _slam[i] = 0; }

            if (live)
            {
                _entry[i] = entry; _strength[i] = strength; _bowLocal[i] = bowLocal; _pierce[i] = pierce; _have[i] = true;
            }
            else if (_have[i] && _fade[i] > 0)
            {
                entry = _entry[i]; strength = _strength[i]; bowLocal = _bowLocal[i]; pierce = Math.Max(pierce, _pierce[i]);
            }
            else return;

            // ---- apply: eased heights; a slam lifts the shoulder up to 70% for a moment
            double k2 = _fade[i] * (1 + 0.7 * _slam[i]);
            entry.Port *= k2; entry.Starboard *= k2;
            strength *= _fade[i];
        }

        static double Clamp01(double x) => x < 0 ? 0 : x > 1 ? 1 : x;
        static double Smooth(double a, double b, double x) { double t = Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
    }
}
