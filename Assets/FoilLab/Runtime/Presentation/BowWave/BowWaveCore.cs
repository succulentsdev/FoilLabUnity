// BowWaveCore.cs — the CPU half of the layered bow wave. Plain C# in the web frame (no UnityEngine), so it is tested outside
// Unity (BowWaveCoreTests). Per hull it keeps:
//   - the bow sheet's eased height and strength (Layer 1; the formula BowSheetView used, moved here unchanged) and the
//     sheet's shape (BowSheetFrame), which BowSheetView meshes and the emitters sample along the breaking lip;
//   - a slam detector (the bow driving into a swell: immersion rising fast), which spikes the spray;
//   - the hull soak level (Layer 4: rises while the sheet runs up the topsides, dries over a few seconds).
// (The foam the bow wave leaves on the water behind it belongs to the trailing wake, which has its own task.)
// And three ring buffers the GPU flies (gravity, drag toward the air, turbulence in the vertex shader): crest foam sheets
// (Layer 2), droplets and mist (Layer 3). Randoms come from an injected source. Nothing is allocated per frame.
using System;
using FoilLab.Sim;

namespace FoilLab
{
    /// <summary>One wet hull as the bow wave sees it (web frame). Bow sits on the water surface at the stem.</summary>
    public struct BowHull
    {
        public V3 Bow, Fwd, Right;
        public double Immersion, Speed, HullSpeed, HalfBeam, Sharpness, Length;
        public bool Live, Wet;
    }

    /// <summary>The shape of one wing of the bow sheet: u runs aft from the stem (0 … 1), v up the sheet from the waterline root
    /// to the breaking lip (0 … 1). The section is an arc leaving the hull ~20° off vertical and curling outward past vertical,
    /// swept aft as it rises, its height a hump along u that returns to the surface where the sheet rejoins the bow wave.</summary>
    public readonly struct BowSheetFrame
    {
        public readonly double H, Len, EntryLen, Flare, Sweep, Curl, HalfBeam;
        public readonly V3 Bow, F, R;
        public readonly int Side;

        BowSheetFrame(double h, double len, double entryLen, double flare, double sweep, double curl, double halfBeam, V3 bow, V3 f, V3 r, int side)
        {
            H = h; Len = len; EntryLen = entryLen; Flare = flare; Sweep = sweep; Curl = curl; HalfBeam = halfBeam; Bow = bow; F = f; R = r; Side = side;
        }

        public bool Valid => H > 0;

        /// <summary>side -1 port, +1 starboard; h the sheet height (m).</summary>
        public static BowSheetFrame For(in BowHull e, int side, double h)
        {
            if (h <= 0) return default;
            double len = Math.Max(0.35, Math.Min(0.22 * e.Length, 0.5 + 3.2 * h));   // sheet length along the hull
            double entryLen = Math.Max(0.25, 0.3 * e.Length);                         // stem to full beam
            return new BowSheetFrame(h, len, entryLen, (0.55 + 0.5 * e.Sharpness) * h, 0.9 * h, 1.25 + 0.35 * (1 - e.Sharpness),
                e.HalfBeam, e.Bow, e.Fwd, e.Right * side, side);
        }

        /// <summary>The sheet point at (u, v). along: metres aft of the stem; arc: metres up the sheet from the root.</summary>
        public V3 At(double u, double v, out double along, out double arc)
        {
            along = u * Len;
            double hb = HalfBeam * Math.Min(1, Math.Sqrt(along / EntryLen)) + 0.01;
            var root = Bow - F * along + R * hb;
            double hu = H * Math.Sin(Math.PI * Math.Pow(u, 0.62));   // hump: peaks ~a third aft
            const double a0 = 0.35;
            double kap = Curl / Math.Max(hu, 1e-3);
            arc = v * hu;
            double a = a0 + kap * arc;
            // closed-form integral of (sin a, cos a) ds along the arc: outward, up
            double outv = hu > 1e-4 ? (Math.Cos(a0) - Math.Cos(a)) / kap : 0;
            double upv = hu > 1e-4 ? (Math.Sin(a) - Math.Sin(a0)) / kap : 0;
            outv += Flare * v * v * Math.Sin(Math.PI * Math.Min(1, u * 1.3));
            return root + R * outv + new V3(0, upv, 0) - F * (Sweep * v * (0.4 + u));
        }

        public V3 At(double u, double v) => At(u, v, out _, out _);
    }

    /// <summary>A ring of GPU-flown particles: birth state only (the shader integrates the motion).</summary>
    public sealed class BowParticleRing
    {
        public readonly int Max;
        /// <summary>Pos, Vel: xyz per particle (web frame). P: birth time, life (s), size (m), seed 0…1. Q: per class
        /// (crest foam: crest tangent xyz, signed so tangent × up points away from the hull, spin rad/s; spray: kind 0 droplet / 1 mist, 0, 0, 0).</summary>
        public readonly float[] Pos, Vel, P, Q;
        /// <summary>Dirty range since the last upload ([DirtyLo, DirtyHi], DirtyHi &lt; 0: nothing).</summary>
        public int DirtyLo = int.MaxValue, DirtyHi = -1;
        public int Emitted;
        int _head;

        public BowParticleRing(int max)
        {
            Max = max;
            Pos = new float[max * 3]; Vel = new float[max * 3]; P = new float[max * 4]; Q = new float[max * 4];
            for (int i = 0; i < max; i++) { P[i * 4] = -1e6f; P[i * 4 + 1] = 1; }
        }

        public void Emit(V3 p, V3 v, double birth, double life, double size, double seed, double q0, double q1, double q2, double q3)
        {
            int i = _head; _head = (i + 1) % Max;
            Pos[i * 3] = (float)p.x; Pos[i * 3 + 1] = (float)p.y; Pos[i * 3 + 2] = (float)p.z;
            Vel[i * 3] = (float)v.x; Vel[i * 3 + 1] = (float)v.y; Vel[i * 3 + 2] = (float)v.z;
            P[i * 4] = (float)birth; P[i * 4 + 1] = (float)life; P[i * 4 + 2] = (float)size; P[i * 4 + 3] = (float)seed;
            Q[i * 4] = (float)q0; Q[i * 4 + 1] = (float)q1; Q[i * 4 + 2] = (float)q2; Q[i * 4 + 3] = (float)q3;
            if (i < DirtyLo) DirtyLo = i;
            if (i > DirtyHi) DirtyHi = i;
            Emitted++;
        }

        public int LiveAt(double t)
        {
            int n = 0;
            for (int i = 0; i < Max; i++) { double age = t - P[i * 4]; if (age >= 0 && age <= P[i * 4 + 1]) n++; }
            return n;
        }

        public void Clear()
        {
            for (int i = 0; i < Max; i++) P[i * 4] = -1e6f;
            DirtyLo = 0; DirtyHi = Max - 1; _head = 0;
        }
    }

    public sealed class BowWaveCore
    {
        public const int MaxHulls = FoilSim.MaxHullEmitters;
        public const int MaxFoam = 1024, MaxDrops = 4096, MaxMist = 768;
        const double G = 9.81;

        // ---- tunables (code fields; 0 turns a layer off) ----
        /// <summary>Scales the sheet height (1 = tuned); 0 hides the sheet and everything fed by it.</summary>
        public double SheetGain = 1;
        /// <summary>Crest foam sheets per second per wing at full strength (Layer 2).</summary>
        public double FoamRate = 70;
        /// <summary>Droplets per second per wing at full strength (Layer 3).</summary>
        public double DropRate = 900;
        /// <summary>Mist puffs per second per wing at full strength (Layer 3).</summary>
        public double MistRate = 55;
        /// <summary>How much a slam multiplies the spray (1 + SlamGain × spike, spike up to 2.5).</summary>
        public double SlamGain = 1.6;
        /// <summary>Soak time constants (s): wetting, drying.</summary>
        public double SoakRise = 0.15, SoakDry = 4.0;
        /// <summary>Velocity the spray keeps from the hull (Layer 3 spec: 0.4 … 0.7).</summary>
        public double InheritMin = 0.4, InheritMax = 0.7;

        // ---- per hull state, read by the views ----
        public readonly BowHull[] Hulls = new BowHull[MaxHulls];
        public int HullCount;
        /// <summary>Eased sheet height (m) and strength (0 … 1).</summary>
        public readonly double[] H = new double[MaxHulls], Amp = new double[MaxHulls];
        /// <summary>Hull soak 0 … 1 and the soak band's reach (m aft of the stem, m up from the waterline).</summary>
        public readonly double[] Soak = new double[MaxHulls], SoakLength = new double[MaxHulls], SoakHeight = new double[MaxHulls];
        /// <summary>Slam spike 0 … 2.5 (decays in ~0.3 s).</summary>
        public readonly double[] Slam = new double[MaxHulls];
        public readonly BowParticleRing Foam = new BowParticleRing(MaxFoam), Drops = new BowParticleRing(MaxDrops), Mist = new BowParticleRing(MaxMist);
        public bool Visible = true;
        public double Time;

        readonly IRandom _rand;
        readonly double[] _prevImm = new double[MaxHulls], _soakTarget = new double[MaxHulls];
        readonly bool[] _hasPrev = new bool[MaxHulls];
        readonly double[] _acc = new double[MaxHulls * 2 * 3];

        public BowWaveCore(IRandom rand)
        {
            _rand = rand ?? throw new ArgumentNullException(nameof(rand));
        }

        static double Clamp(double x, double a, double b) => x < a ? a : x > b ? b : x;
        static double Smooth(double a, double b, double x) { double t = Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

        /// <summary>Smooth 1-D value noise in 0 … 1 (deterministic): the Perlin-style variation along the bow.</summary>
        public static double Noise1(double x)
        {
            double i = Math.Floor(x), f = x - i, u = f * f * (3 - 2 * f);
            return Hash(i) + (Hash(i + 1) - Hash(i)) * u;
        }

        static double Hash(double i)
        {
            unchecked
            {
                uint h = (uint)(long)i * 0x9E3779B1u;
                h ^= h >> 15; h *= 0x85EBCA77u; h ^= h >> 13; h *= 0xC2B2AE3Du; h ^= h >> 16;
                return h / 4294967296.0;
            }
        }

        int Count(int key, double rate, double dt, int cap)
        {
            double a = _acc[key] + Math.Max(0, rate) * dt;
            double n = Math.Floor(a);
            _acc[key] = a - n;
            return (int)Math.Min(n, cap);
        }

        /// <summary>The sheet height the hull is driving toward this frame (before easing): the stagnation head U²/2g, scaled
        /// down to the thin sheet that peels off the stem, by how deep the bow is for its size, less for a fine piercing bow, capped
        /// by the hull's size. Unchanged from BowSheetView.</summary>
        public static double TargetHeight(in BowHull e, double gain)
        {
            if (!e.Live) return 0;
            double immK = e.Wet ? Clamp(e.Immersion / (0.04 * e.Length + 0.05), 0, 1.5) : 0;
            double head = e.Speed * e.Speed / (2 * G);
            double fr = e.HullSpeed > 0 ? Smooth(0.25, 0.9, e.Speed / e.HullSpeed) : 0;
            double target = 0.4 * head * immK * fr * (1 - 0.4 * e.Sharpness) * Math.Sqrt(Math.Max(e.Length, 1) / 4.3) * gain;
            return Math.Min(target, 0.1 * e.Length);   // arc length: the sheet stands ~0.4 of it
        }

        /// <summary>The wing to draw or emit from, or an invalid frame when the hull throws no sheet.</summary>
        public BowSheetFrame Wing(int h, int side)
        {
            if (h >= HullCount || !Hulls[h].Live || H[h] <= 0.008 || Amp[h] <= 0.02) return default;
            return BowSheetFrame.For(Hulls[h], side, H[h]);
        }

        /// <summary>One frame. hulls: this frame's hulls (count of them); hidden: the camera is under water (no emission).</summary>
        public void Step(double dt, double t, BowHull[] hulls, int count, bool hidden)
        {
            Time = t;
            Visible = !hidden;
            HullCount = Math.Min(count, MaxHulls);
            dt = Clamp(dt, 0, 0.1);
            for (int h = 0; h < MaxHulls; h++)
            {
                var e = h < HullCount ? hulls[h] : default;
                if (hidden) e.Live = false;
                Hulls[h] = e;
                // Layer 1: eased sheet height and strength (rise quickly, settle more slowly)
                double target = TargetHeight(e, SheetGain);
                double k = dt > 0 ? 1 - Math.Exp(-dt / (target > H[h] ? 0.18 : 0.35)) : 0;
                H[h] += (target - H[h]) * k;
                Amp[h] += ((target > 0.01 ? 1 : 0) - Amp[h]) * k;

                // slam: the bow driving into a swell (immersion rising faster than ~0.15 m/s)
                double spike = 0;
                if (e.Live && e.Wet && _hasPrev[h] && dt > 1e-4)
                {
                    double rate = (e.Immersion - _prevImm[h]) / dt;
                    spike = Clamp((rate - 0.15) / 0.6, 0, 2.5) * Smooth(0.3, 0.8, e.Speed / Math.Max(0.5, e.HullSpeed));
                }
                _prevImm[h] = e.Immersion; _hasPrev[h] = e.Live && e.Wet;
                Slam[h] = Math.Max(Slam[h] * (dt > 0 ? Math.Exp(-dt / 0.3) : 1), spike);

                // Layer 4: soak follows the sheet up the topsides, quickly wet, slowly dry; a slam soaks fully
                bool sheet = e.Live && H[h] > 0.008 && Amp[h] > 0.02;
                double soakT = sheet ? Clamp(Amp[h] * Math.Min(1, H[h] / 0.12) + 0.4 * Slam[h], 0, 1) : 0;
                _soakTarget[h] = soakT;
                double ks = dt > 0 ? 1 - Math.Exp(-dt / (soakT > Soak[h] ? SoakRise : SoakDry)) : 0;
                Soak[h] += (soakT - Soak[h]) * ks;
                if (sheet)
                {
                    var f = BowSheetFrame.For(e, 1, H[h]);
                    SoakLength[h] = 1.5 * f.Len + 0.3;
                    SoakHeight[h] = 1.8 * H[h] + 0.08;
                }

                if (sheet && !hidden && dt > 0)
                    for (int s = 0; s < 2; s++) EmitWing(h, s, e, BowSheetFrame.For(e, s == 0 ? -1 : 1, H[h]), dt, t);
            }
        }

        // ---- Layer 2 and 3: emission off the breaking lip ----
        void EmitWing(int h, int s, in BowHull e, BowSheetFrame w, double dt, double t)
        {
            double speedK = Clamp(e.Speed / Math.Max(0.5, e.HullSpeed), 0, 2);
            double drive = Amp[h] * Smooth(0.15, 0.9, speedK) * (1 + SlamGain * Slam[h]);
            if (drive <= 1e-4) return;
            double hk = w.H;
            var boatVel = e.Fwd * e.Speed;
            var outward = w.R;
            var up = new V3(0, 1, 0);
            int kb = (h * 2 + s) * 3;
            double seedOff = h * 7.31 + s * 3.17;

            // Layer 2: crest foam sheets, broken into bursts by noise along the bow and in time
            int nf = Count(kb, FoamRate * drive * Math.Min(1.5, hk / 0.12), dt, Foam.Max / 8);
            for (int k = 0; k < nf; k++)
            {
                double u = 0.08 + 0.72 * _rand.Next();
                double burst = Smooth(0.38, 0.72, Noise1(u * 3.0 + t * 1.6 + seedOff));
                double gate = _rand.Next();
                double r1 = _rand.Next(), r2 = _rand.Next(), r3 = _rand.Next(), r4 = _rand.Next(), r5 = _rand.Next(), r6 = _rand.Next(), seed = _rand.Next();
                if (gate > 0.1 + 0.9 * burst) continue;
                var p = w.At(u, 0.97, out double along, out _);
                // the crest line, signed so that tan × up points outward (the views use that to tilt the sheet off the hull)
                var tan = (w.At(Math.Min(1, u + 0.02), 0.97) - w.At(Math.Max(0, u - 0.02), 0.97)).Normalized * -w.Side;
                double nl = Noise1(along * 1.7 + t * 0.9 + seedOff * 2.1);
                double size = (0.10 + 0.9 * hk) * (0.6 + 0.8 * nl) * (0.8 + 0.4 * r1);
                double life = (0.7 + 0.9 * r2) * (0.75 + 0.5 * nl);
                double spin = (r3 - 0.5) * 2 * (1.5 + 3.5 * nl);
                double keep = 0.35 + 0.25 * r4;
                var v = boatVel * keep + outward * ((0.4 + 1.6 * hk * speedK) * (0.6 + 0.6 * r5)) + up * ((0.3 + 1.8 * hk) * (0.5 + 0.8 * r6));
                Foam.Emit(p, v, t, life, size, seed, tan.x, tan.y, tan.z, spin);
            }

            // Layer 3: droplets off the crest, spiking on a slam
            int nd = Count(kb + 1, DropRate * drive * Math.Min(1.5, hk / 0.1 + 0.2), dt, Drops.Max / 6);
            for (int k = 0; k < nd; k++)
            {
                double u = 0.05 + 0.8 * _rand.Next(), v = 0.85 + 0.15 * _rand.Next();
                double r1 = _rand.Next(), r2 = _rand.Next(), r3 = _rand.Next(), r4 = _rand.Next(), r5 = _rand.Next(), r6 = _rand.Next(), r7 = _rand.Next(), seed = _rand.Next();
                var p = w.At(u, v) + new V3((r5 - 0.5) * 0.04, 0, (r6 - 0.5) * 0.04);
                double inherit = InheritMin + (InheritMax - InheritMin) * r1;
                double lat = (0.8 + 0.25 * e.Speed) * (0.4 + 0.6 * r2) * (1 + 0.6 * Slam[h]);
                double vup = (0.6 + 0.22 * e.Speed) * (0.3 + 0.7 * r3) * (1 + 0.8 * Slam[h]);
                var vel = boatVel * inherit + outward * lat + up * vup + e.Fwd * ((r7 - 0.5) * 1.2);
                double life = 0.4 + 0.7 * r4;
                double size = 0.002 + 0.004 * seed;
                Drops.Emit(p, vel, t, life, size, seed, 0, 0, 0, 0);
            }

            // Layer 3: mist billowing off the crest
            int nm = Count(kb + 2, MistRate * drive, dt, Mist.Max / 6);
            for (int k = 0; k < nm; k++)
            {
                double u = 0.08 + 0.75 * _rand.Next();
                double r1 = _rand.Next(), r2 = _rand.Next(), r3 = _rand.Next(), r4 = _rand.Next(), seed = _rand.Next();
                var p = w.At(u, 0.95);
                double inherit = 0.3 + 0.2 * r1;
                var vel = boatVel * inherit + outward * (0.3 + 0.6 * r2) * (1 + 0.5 * Slam[h]) + up * (0.3 + 0.7 * r3);
                double life = 1.8 + 1.7 * r4;
                double size = (0.25 + 0.35 * seed) * (0.6 + Math.Min(1.0, hk));
                Mist.Emit(p, vel, t, life, size, seed, 1, 0, 0, 0);
            }
        }

        public void Clear()
        {
            Foam.Clear(); Drops.Clear(); Mist.Clear();
            Array.Clear(H, 0, H.Length); Array.Clear(Amp, 0, Amp.Length); Array.Clear(Soak, 0, Soak.Length);
            Array.Clear(Slam, 0, Slam.Length); Array.Clear(_hasPrev, 0, _hasPrev.Length); Array.Clear(_acc, 0, _acc.Length);
        }
    }
}
