// WakeWavePlanner.cs — the CPU half of the wave-equation wake (WakeWaveSimulator / WakeWaveSim.compute): the world-anchored
// window that follows the boat in whole texels, the fixed 90 Hz substeps at a Courant number of at most 0.5, and the impulses
// stamped into each substep. Plain C# (no UnityEngine), web frame (x, z), no allocation per frame.
//
// Impulses: every wet hull or ama is an elliptical pressure dipole (the water heaps up at the bow and drops into a trough
// behind it), scaled by its immersion and speed, so a hull that lifts clear of the water (a flown Hobie hull, a foiling AC75)
// stamps nothing. Foil struts, rudders and ventilation flashes come in as round point sources from the driver's wake
// sources. The wave equation spreads each into its own V; neighbouring hulls' Vs cross and interfere on the GPU.
using System;
using FoilLab.Sim;

namespace FoilLab
{
    /// <summary>One impulse this frame, web frame metres. Accel lifts the surface (m/s², negative presses it down); Foam and
    /// Bub are deposits per second at the centre; Osc is the pulsing share of Accel (0 steady) at OscRate rad/s from Phase.</summary>
    public struct WakeImpulse
    {
        public double X, Z, DirX, DirZ, RAlong, RAcross, Accel, AcrossAccel, Foam, Bub, Osc, OscRate, Phase;
    }

    public sealed class WakeWavePlanner
    {
        public const int MaxStamps = 32;
        public const int MaxSubsteps = 4;
        /// <summary>float4s per stamp in the stamp buffer: (cx, cz, rAlong, rAcross) texels, (dirX, dirZ, lift m/step², 0),
        /// (foam, bubbles per step, 0, 0).</summary>
        public const int Vec4PerStamp = 3;
        public const double HZ = 90, DT = 1 / HZ;
        /// <summary>Courant number held at or under this (c dt / dx): the explicit 9-point scheme is stable to about 0.61.</summary>
        public const double MaxCourant = 0.5;

        public readonly int N;
        public readonly double W, Dx;

        // ---- tunables (WakeWaveSimulator exposes them) ----
        /// <summary>Hull dipole strength; 1 gives crests of about 0.25 m off a 10 m monohull at 8 m/s.</summary>
        public double HullGain = 1;
        /// <summary>Foil strut / rudder / ventilation sources.</summary>
        public double PointGain = 1;
        /// <summary>Pulsing share of a hull's dipole: rings of crests inside the V, like a Kelvin wake's transverse waves.</summary>
        public double HullOsc;
        /// <summary>Diagnostics (WakeDiagnostics, 1 = no change): the BowMound mound/trough height forcing alone, and the flank
        /// AcrossAccel push alone. Neither touches the foam or bubbles the hull stamps lay.</summary>
        public double BowMoundGain = 1, AcrossAccelGain = 1;
        /// <summary>0..1 blend from the original hull push laws (0) to the displaced-section budget (1): the mound pair and
        /// the flank pushes each total a fixed multiple of the hull's displacement load (BowMound.DisplacementLoad), so a
        /// wide shallow hull and a slim deep one part water for the section they actually sink.</summary>
        public double DisplacementBudget = 1;
        /// <summary>Flank push (m/s² · m², all six stamps) per unit displacement load, set so the Hobie 14 keeps its old
        /// flank push across Fr 0.35-0.5.</summary>
        public const double FlankPerLoad = 200;
        /// <summary>The field's far-wake reply to the flank pushes grows with the gap between the two sides' pushes, about
        /// half-beam^0.87 (measured on a CPU copy of the wave step over 3.5-6.6 m hulls with 0.2-0.9 m half-beams). The budget
        /// divides it out about a Hobie 14's half-beam, so a wide flat hull makes no bigger wake than a slim deep one of the
        /// same displacement. (The reply also grows about U^0.76 with speed; that is kept, as a real wake grows with speed
        /// up to the hump.)</summary>
        public const double FlankBeamRef = 0.17, FlankBeamExp = 0.87;
        /// <summary>0..1 blend from the speed-gated hull foam (0: foam from a slow walk, full by Fr 0.48) to white water driven
        /// by the hull's breaking power (1, WhiteWater.Power): next to none below Fr 0.3, the old amount at Fr 0.5, up to three
        /// times it fast, plus a churned wash behind each stern (a faint aerated one even slow, WhiteWater.SlowWash). Only foam and bubbles change; no stamp's push does.</summary>
        public double WhiteWater = 1;
        /// <summary>Last BuildImpulses: impulses written for BowMound, for the hull flanks, for foil / point sources and for the
        /// stern washes (foam and bubbles only, written last so they are the first left out when the stamps run short).</summary>
        public int MoundImpulses, FlankImpulses, PointImpulses, SternImpulses;
        readonly BowMound _pressure = new BowMound(FoilSim.MaxHullEmitters);

        // ---- outputs of the last Plan ----
        public int Substeps, StampCount;
        /// <summary>Squared Courant number for this frame's substeps (≤ MaxCourant²).</summary>
        public double C2;
        /// <summary>Stamp data, substep k at float4 index k · MaxStamps · Vec4PerStamp (4 floats each).</summary>
        public readonly float[] Stamps = new float[MaxSubsteps * MaxStamps * Vec4PerStamp * 4];
        /// <summary>Whole-texel window move applied at substep 0 (the field reads its previous state at texel + shift).</summary>
        public int ShiftX, ShiftZ;
        /// <summary>All targets must be cleared before the substeps run (set by Clear, reset by the simulator).</summary>
        public bool ClearPending;
        /// <summary>World web-frame xz of texel (0, 0)'s corner, m.</summary>
        public double OriginX, OriginZ;
        public bool Published;
        /// <summary>The wave speed used, m/s (Kelvin-matched to the boat: U / 3, so each V opens at 19.5°).</summary>
        public double WaveSpeed;

        long _ox, _oz;
        bool _haveOrigin, _cleared, _havePrev;
        double _acc, _t, _prevX, _prevZ, _speed, _driftX, _driftZ;

        /// <summary>120 m over 512 texels (23 cm) by default; small devices 384 texels over the same window.</summary>
        public WakeWavePlanner(bool small, double size = 120)
        {
            N = small ? 384 : 512;
            W = size;
            Dx = W / N;
        }

        /// <summary>The fastest wave this grid carries at MaxCourant, m/s.</summary>
        public double MaxWaveSpeed => MaxCourant * Dx / DT;

        public void Clear() { ClearPending = true; _haveOrigin = false; _havePrev = false; _acc = 0; _cleared = true; _driftX = _driftZ = 0; }

        static long Round(double v) => (long)Math.Floor(v + 0.5);
        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        static double Smooth(double a, double b, double x) { double t = Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

        /// <summary>One frame. centre: where the window should be centred (a quarter of it behind the boat); kelvinSpeed: the
        /// driver's Kelvin-matched wave speed (0 when no hull is wet: the planner then matches the boat's own speed);
        /// cur: the surface current, m/s, which carries the field's content in whole texels.</summary>
        public void Plan(double dt, double centreX, double centreZ, double kelvinSpeed, ReadOnlySpan<WakeImpulse> impulses,
            double curX = 0, double curZ = 0)
        {
            if (!_cleared) Clear();
            dt = Math.Max(dt, 0);
            long tox = Round((centreX - W / 2) / Dx), toz = Round((centreZ - W / 2) / Dx);
            if (!_haveOrigin) { _ox = tox; _oz = toz; _haveOrigin = true; }
            long shx = tox - _ox, shz = toz - _oz;
            if (Math.Abs(shx) > N / 2 || Math.Abs(shz) > N / 2) { Clear(); _ox = tox; _oz = toz; _haveOrigin = true; shx = shz = 0; }
            if (curX != 0 || curZ != 0)
            {   // content carried +d texels looks like the window moving −d
                _driftX += curX * dt / Dx; _driftZ += curZ * dt / Dx;
                long ddx = (long)Math.Floor(_driftX), ddz = (long)Math.Floor(_driftZ);
                _driftX -= ddx; _driftZ -= ddz; shx -= ddx; shz -= ddz;
            }
            _ox = tox; _oz = toz;

            // boat speed from the window centre (which rides with the boat), eased; a jump is a teleport
            double mx = 0, mz = 0;
            if (_havePrev)
            {
                mx = centreX - _prevX; mz = centreZ - _prevZ;
                if (mx * mx + mz * mz > 100) { mx = mz = 0; }
                else if (dt > 1e-4) _speed += (Math.Sqrt(mx * mx + mz * mz) / dt - _speed) * (1 - Math.Exp(-dt / 0.5));
            }
            _prevX = centreX; _prevZ = centreZ; _havePrev = true;
            double c = kelvinSpeed > 0 ? kelvinSpeed : Math.Max(1.0, _speed / 3);
            WaveSpeed = Math.Min(c, MaxWaveSpeed);
            double courant = WaveSpeed * DT / Dx;
            C2 = courant * courant;

            _acc = Math.Min(_acc + dt, MaxSubsteps * DT);
            int n = (int)Math.Floor(_acc / DT);
            _acc -= n * DT;
            if (n == 0 && (shx != 0 || shz != 0)) n = 1;   // the window must still move
            Substeps = n;
            ShiftX = (int)shx; ShiftZ = (int)shz;
            int count = Math.Min(impulses.Length, MaxStamps);
            StampCount = count;
            double inv = 1 / Dx, dt2 = DT * DT;
            for (int k = 0; k < n; k++)
            {
                double back = 1 - (double)(k + 1) / n;   // substeps before the last sit back along the frame's motion
                _t += DT;
                for (int i = 0; i < count; i++)
                {
                    var s = impulses[i];
                    double x = s.X - mx * back, z = s.Z - mz * back;
                    double ra = Math.Max(s.RAlong * inv, 1.2), rc = Math.Max(s.RAcross * inv, 1.2);
                    // a source narrower than the grid is widened: keep its total push (the Gaussian's area) the same
                    double area = Math.Max(s.RAlong * inv, 0) * Math.Max(s.RAcross * inv, 0) / (ra * rc);
                    double pulse = s.Osc > 0 ? (1 - s.Osc) + s.Osc * 1.6 * Math.Sin(s.OscRate * _t + s.Phase) : 1;
                    double dl = Math.Sqrt(s.DirX * s.DirX + s.DirZ * s.DirZ);
                    double dxn = dl > 1e-6 ? s.DirX / dl : 1, dzn = dl > 1e-6 ? s.DirZ / dl : 0;
                    int b = ((k * MaxStamps) + i) * Vec4PerStamp * 4;
                    Stamps[b] = (float)(x * inv - _ox); Stamps[b + 1] = (float)(z * inv - _oz);
                    Stamps[b + 2] = (float)ra; Stamps[b + 3] = (float)rc;
                    Stamps[b + 4] = (float)dxn; Stamps[b + 5] = (float)dzn;
                    Stamps[b + 6] = (float)(s.Accel * area * pulse * dt2); Stamps[b + 7] = (float)(s.AcrossAccel * area * dt2);
                    Stamps[b + 8] = (float)(s.Foam * DT); Stamps[b + 9] = (float)(s.Bub * DT); Stamps[b + 10] = 0; Stamps[b + 11] = 0;
                }
            }
            OriginX = _ox * Dx; OriginZ = _oz * Dx; Published = true;
        }

        /// <summary>The frame's impulses from the driver's hulls and wake sources. Each wet hull becomes a dipole; foil struts,
        /// rudders and ventilation flashes keep their point sources. The driver's own hull stand-ins (the bow-wave crests,
        /// key 5, and the hull contact blobs, key 2) are left out: the dipole is the hull here. Returns the count written.</summary>
        public int BuildImpulses(WaterUniformDriver.HullFx[] hulls, int hullCount, WakeSource[] sources, int sourceCount,
            Span<WakeImpulse> output)
        {
            _pressure.Reset(); // only the current wet footprint can source a new wave
            _pressure.Budget = DisplacementBudget;
            int n = _pressure.Build(hulls, hullCount, HullGain, HullOsc, output);
            if (BowMoundGain != 1) for (int i = 0; i < n; i++) output[i].Accel *= BowMoundGain;   // its stamps carry no foam
            MoundImpulses = n;
            for (int h = 0; h < hullCount; h++)
            {
                var e = hulls[h];
                if (!e.Wet || !(e.Immersion > 0) || !(e.Speed > 0.3)) continue;
                double dx = e.Stern.x - e.Bow.x, dz = e.Stern.z - e.Bow.z;
                double length = Math.Sqrt(dx * dx + dz * dz);
                if (!(length > 0.05)) continue;
                double fr = e.Speed / Math.Sqrt(9.81 * length);
                double wetK = Smooth(0, 0.15, e.Immersion) * HullGain;
                double shear = Math.Min(e.Speed, 14) * Smooth(0.08, 0.48, fr) * wetK;
                double white = Clamp(WhiteWater, 0, 1);
                if (white > 0)
                {   // the old law's full strength (it reaches it by Fr 0.48) scaled by the breaking power relative to Fr 0.5
                    double atRef = Math.Min(FoilLab.WhiteWater.FrRef * Math.Sqrt(9.81 * length), 14) * wetK;
                    double energy = atRef * FoilLab.WhiteWater.Visible(FoilLab.WhiteWater.Power(e.Speed, length, e.Immersion));
                    shear += white * (energy - shear);
                }
                double load = BowMound.DisplacementLoad(Math.Min(e.Speed, 12), e.Immersion, e.SectionArea, length);
                double budget = load > 0 ? Clamp(DisplacementBudget, 0, 1) : 0;
                double residual = BowMound.ResidualFraction(e.AttachedPressureFraction);
                for (int j = 0; j < 3 && n + 2 <= output.Length; j++)
                {
                    double beam = j == 0 ? e.ShoulderBeam : j == 1 ? e.MidBeam : e.ExitBeam;
                    if (!(beam > 0.005)) continue;
                    double t = j == 0 ? 0.25 : j == 1 ? 0.52 : 0.81;
                    // Push out from each wetted flank. Dynamic head saturates at the
                    // immersed depth, so fast, barely touching hulls cannot drive a full wake.
                    double depth = Math.Min(e.Immersion, 2 * beam);
                    double speed2 = e.Speed * e.Speed;
                    double pressure = 9.81 * depth * speed2 / (speed2 + 2 * 9.81 * depth);
                    double width = Math.Max(1.2 * Dx, Math.Min(0.48, 0.30 + 0.18 * beam));
                    double weight = j == 0 ? 1.25 : j == 1 ? 0.65 : 0.35;
                    double push = pressure / width * weight;
                    // Budget: the six stamps share FlankPerLoad x the load in the same 1.25/0.65/0.35 station weights
                    // (sum 2.25); each stamp covers sqrt(pi) x RAlong x RAcross.
                    if (budget > 0)
                    {
                        double gap = Math.Max(0.06, Math.Max(e.MidBeam, e.ShoulderBeam));
                        double reply = Math.Pow(FlankBeamRef / gap, FlankBeamExp);
                        push += budget * (FlankPerLoad * reply * load * weight / 2.25 / (2 * Math.Sqrt(Math.PI) * 0.16 * length * width) - push);
                    }
                    double outward = residual * HullGain * AcrossAccelGain * push * Smooth(0.3, 1.2, e.Speed);
                    double rate = shear * Smooth(0, 0.18, beam) * (j == 0 ? 1 + e.Slam : j == 1 ? 0.38 : 0.16);
                    for (int side = -1; side <= 1; side += 2)
                        output[n++] = new WakeImpulse
                        {
                            X = e.Bow.x + t * dx - side * beam * dz / length,
                            Z = e.Bow.z + t * dz + side * beam * dx / length,
                            DirX = dx / length, DirZ = dz / length,
                            RAlong = 0.16 * length, RAcross = width, AcrossAccel = side * outward,
                            Foam = rate * 1.6, Bub = rate * 2.1
                        };
                }
            }
            FlankImpulses = n - MoundImpulses;
            for (int i = 0; i < sourceCount && n < output.Length; i++)
            {
                var s = sources[i];
                int kind = (s.Id >> 24) & 0xFF;
                if (kind == 5 || kind == 2) continue;
                if (!(Math.Abs(s.Push) > 1e-6) && !(s.Foam > 0) && !(s.Bub > 0)) continue;
                output[n++] = new WakeImpulse
                {
                    X = s.X, Z = s.Z, DirX = 1, DirZ = 0, RAlong = s.R, RAcross = s.R,
                    Accel = -s.Push * PointGain,          // the driver's push presses the surface down
                    Foam = s.Foam, Bub = s.Bub, Osc = Clamp(s.Osc, 0, 1), OscRate = 22, Phase = s.Phase,
                };
            }
            PointImpulses = n - MoundImpulses - FlankImpulses;
            if (WhiteWater > 0)
                for (int h = 0; h < hullCount && n < output.Length; h++)
                {   // the churned wash behind each stern: foam and bubbles, no push (the dipole and flanks already make the waves);
                    // never under the slow boat's aerated lane (WhiteWater.SlowWash)
                    var e = hulls[h];
                    if (!e.Wet || !(e.Immersion > 0) || !(e.Speed > 0.3) || !(e.ExitBeam > 0.005)) continue;
                    double dx = e.Stern.x - e.Bow.x, dz = e.Stern.z - e.Bow.z;
                    double length = Math.Sqrt(dx * dx + dz * dz);
                    if (!(length > 0.05)) continue;
                    double fr = e.Speed / Math.Sqrt(9.81 * length);
                    double atRef = Math.Min(FoilLab.WhiteWater.FrRef * Math.Sqrt(9.81 * length), 14) * Smooth(0, 0.15, e.Immersion) * HullGain;
                    double churn = FoilLab.WhiteWater.Visible(FoilLab.WhiteWater.Power(e.Speed, length, e.Immersion)) * FoilLab.WhiteWater.SternWash(fr);
                    double rate = Clamp(WhiteWater, 0, 1) * atRef * Math.Max(churn, FoilLab.WhiteWater.SlowWash(fr))
                        * Smooth(0, 0.18, e.ExitBeam) * 0.3;
                    if (!(rate > 1e-3)) continue;
                    output[n++] = new WakeImpulse
                    {
                        X = e.Stern.x + 0.2 * dx, Z = e.Stern.z + 0.2 * dz, DirX = dx / length, DirZ = dz / length,
                        RAlong = 0.22 * length, RAcross = Math.Max(1.5 * e.ExitBeam, 0.25),
                        Foam = rate * 1.2, Bub = rate * 3.2,
                    };
                }
            SternImpulses = n - MoundImpulses - FlankImpulses - PointImpulses;
            return n;
        }
    }
}
