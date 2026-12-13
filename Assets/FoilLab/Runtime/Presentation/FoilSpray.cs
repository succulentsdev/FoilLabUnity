// FoilSpray.cs — the CPU half of wake.js createFoilSpray: a ring buffer of ballistic droplets emitted at the
// surface-piercing struts above ~10 kt and in ventilation bursts (the GPU flies them: FineSpray.shader). Plain C#,
// web frame, Float32 storage as wake.js, randoms drawn in wake.js's order from an injected source, so a trace with
// the same generator matches emission for emission (FoilSprayParityTests). No allocation per frame once every
// source key has its accumulator.
using System;
using System.Collections.Generic;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class FoilSpray
    {
        const double KT = 0.514444;
        public readonly int Max;
        public readonly float[] Pos, Vel, Prm;   // xyz, xyz, (birth t, life, size m, brightness)
        /// <summary>Dirty range since the last upload ([DirtyLo, DirtyHi], DirtyHi &lt; 0: nothing).</summary>
        public int DirtyLo = int.MaxValue, DirtyHi = -1;
        public int Emitted, Live;
        public bool Visible = true;
        /// <summary>Apparent-wind air velocity (web frame, m/s, relative to the boat) and how much of it new droplets pick up
        /// (mist more than drops). AirK 0 (default) leaves emission exactly the web build's.</summary>
        public double AirX, AirZ, AirK;

        readonly bool _small;
        readonly double _sprayRate;
        readonly IRandom _rand;
        int _head;
        sealed class Acc { public double v; }
        readonly Dictionary<int, Acc> _acc = new Dictionary<int, Acc>(64);

        // this frame (Begin)
        double _dt, _t, _fast, _flight, _rateMax;
        int _cap;
        bool _emit;
        V3 _fwd, _stb, _vel;

        public FoilSpray(bool small, IRandom rand, double sprayRate)
        {
            _small = small; _rand = rand; _sprayRate = sprayRate;
            Max = small ? 900 : 2400;
            Pos = new float[Max * 3]; Vel = new float[Max * 3]; Prm = new float[Max * 4];
            for (int i = 0; i < Max; i++) { Prm[i * 4] = -1e6f; Prm[i * 4 + 1] = 1; }
        }

        static double Clamp(double x, double a, double b) => x < a ? a : x > b ? b : x;
        static double Smooth(double a, double b, double x) { double t = Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

        void Emit(double px, double py, double pz, double vx, double vy, double vz, double t, double life, double size, double bright)
        {
            if (AirK > 0) { double wk = AirK * Clamp(size / 0.03, 0.3, 1.6); vx += AirX * wk; vz += AirZ * wk; }
            int i = _head; _head = (i + 1) % Max;
            Pos[i * 3] = (float)px; Pos[i * 3 + 1] = (float)py; Pos[i * 3 + 2] = (float)pz;
            Vel[i * 3] = (float)vx; Vel[i * 3 + 1] = (float)vy; Vel[i * 3 + 2] = (float)vz;
            Prm[i * 4] = (float)t; Prm[i * 4 + 1] = (float)life; Prm[i * 4 + 2] = (float)size; Prm[i * 4 + 3] = (float)bright;
            if (i < DirtyLo) DirtyLo = i;
            if (i > DirtyHi) DirtyHi = i;
            Emitted++;
        }

        int Count(int key, double rate, double dt, int cap)
        {
            if (!_acc.TryGetValue(key, out var e)) { e = new Acc(); _acc[key] = e; }
            double a = e.v + rate * dt;
            double n = Math.Floor(a);
            e.v = a - n;
            return (int)Math.Min(n, cap);
        }

        /// <summary>wake.js update(dt, t, ctx), part 1: the frame's context (fwd / stb horizontal, vel the boat's).</summary>
        public void Begin(double dt, double t, double speed, double flight, bool under, V3 fwd, V3 stb, V3 vel)
        {
            _dt = dt; _t = t;
            _fast = Smooth(10 * KT, 24 * KT, speed);
            _flight = Clamp(flight, 0, 1);
            _cap = Math.Max(4, Max / 6);
            _rateMax = (_small ? 150 : 400) * _sprayRate;
            _emit = !under;
            _fwd = fwd; _stb = stb; _vel = vel;
            Visible = !under;
        }

        /// <summary>Part 2, once per piercing in env.js's order: pos on the surface, strength s, rudder, vent flash.</summary>
        public void Pierce(int key, V3 pos, double s, bool rud, double vf)
        {
            if (!_emit) return;
            double rate = _rateMax * s * (_fast * (rud ? 0.35 : 1) * (0.35 + 0.65 * _flight) + vf * 1.6);
            int n = Count(key, rate, _dt, _cap);
            for (int k = 0; k < n; k++)
            {
                double sgn = _rand.Next() < 0.5 ? -1 : 1;
                double kick = _fast + vf;
                double lat = sgn * (0.3 + (1.2 + 1.8 * vf) * kick * _rand.Next());
                double up = 0.8 + (1.6 + 2.6 * vf) * kick * (0.35 + 0.65 * _rand.Next());
                double keep = 0.62 + 0.3 * _rand.Next();
                bool mist = _rand.Next() < 0.12;
                // arguments in JS evaluation order (each rand() call in turn)
                double px = pos.x - _fwd.x * 0.03 + (_rand.Next() - 0.5) * 0.05;
                double py = Math.Max(pos.y, -0.02) + 0.02;
                double pz = pos.z - _fwd.z * 0.03 + (_rand.Next() - 0.5) * 0.05;
                double vx = _stb.x * lat + _vel.x * keep + (_rand.Next() - 0.5) * 0.25;
                double vz = _stb.z * lat + _vel.z * keep + (_rand.Next() - 0.5) * 0.25;
                double life = mist ? 0.8 + 0.7 * _rand.Next() : 0.35 + 0.7 * _rand.Next();
                double size = mist ? 0.02 + 0.03 * _rand.Next() : 0.004 + 0.008 * _rand.Next();
                double bright = mist ? 0.55 : 0.9 + 0.2 * _rand.Next();
                Emit(px, py, pz, vx, up, vz, _t, life, size, bright);
            }
        }

        /// <summary>Between Begin and End: whisker spray torn off one side of a bow wave at pos. (outX, outZ) is the horizontal unit
        /// vector away from the hull, s the bow wave's 0…1 strength, speedK speed / hull speed, u the hull's speed (m/s). Droplets
        /// fly outward and up and keep only part of the boat's velocity, so they arc aft along the bow wave; the apparent wind
        /// (AirK) then carries the mist. Not in the web build (its trace never calls it).</summary>
        public void BowWhisker(int key, V3 pos, double outX, double outZ, double s, double speedK, double u)
        {
            if (!_emit) return;
            double rate = _rateMax * 0.45 * s * Clamp(speedK, 0, 1.6);
            int n = Count(key, rate, _dt, _cap / 2);
            double kick = Clamp(0.4 + 0.6 * speedK, 0.4, 1.6);
            for (int k = 0; k < n; k++)
            {
                bool mist = _rand.Next() < 0.3;
                double lat = (0.5 + 0.12 * u) * kick * (0.5 + 0.5 * _rand.Next());
                double up = (0.7 + 0.16 * u) * kick * (0.45 + 0.55 * _rand.Next());
                double keep = 0.45 + 0.35 * _rand.Next();
                double px = pos.x + (_rand.Next() - 0.5) * 0.08, pz = pos.z + (_rand.Next() - 0.5) * 0.08;
                double vx = outX * lat + _vel.x * keep + (_rand.Next() - 0.5) * 0.3;
                double vz = outZ * lat + _vel.z * keep + (_rand.Next() - 0.5) * 0.3;
                double life = mist ? 0.7 + 0.8 * _rand.Next() : 0.35 + 0.5 * _rand.Next();
                double size = mist ? 0.015 + 0.03 * _rand.Next() : 0.004 + 0.008 * _rand.Next();
                Emit(px, Math.Max(pos.y, -0.02) + 0.02, pz, vx, up, vz, _t, life, size, mist ? 0.55 : 0.95);
            }
        }

        /// <summary>Between Begin and End: a one-off burst of n droplets thrown up from pos (a hull slam, a splash, a foil
        /// breaking the surface), up at `up` m/s, out to the sides at `lateral` m/s, carrying `keep` of the boat's velocity.</summary>
        public void Burst(V3 pos, int n, double up, double lateral, double keep)
        {
            if (!_emit) return;
            n = Math.Min(n, Max / 3);
            for (int k = 0; k < n; k++)
            {
                double sgn = _rand.Next() < 0.5 ? -1 : 1;
                double lat = sgn * lateral * (0.25 + 0.75 * _rand.Next());
                double fwdK = (_rand.Next() - 0.3) * lateral * 0.5;
                bool mist = _rand.Next() < 0.25;
                double px = pos.x + (_rand.Next() - 0.5) * 0.6, pz = pos.z + (_rand.Next() - 0.5) * 0.6, py = pos.y + 0.03;
                double vx = _stb.x * lat + _fwd.x * fwdK + _vel.x * keep;
                double vz = _stb.z * lat + _fwd.z * fwdK + _vel.z * keep;
                double vy = up * (0.45 + 0.55 * _rand.Next());
                double life = mist ? 1.0 + 0.9 * _rand.Next() : 0.6 + 0.8 * _rand.Next();
                double size = mist ? 0.03 + 0.05 * _rand.Next() : 0.006 + 0.012 * _rand.Next();
                Emit(px, py, pz, vx, vy, vz, _t, life, size, mist ? 0.6 : 1.0);
            }
        }

        /// <summary>Between Begin and End: wind-blown spray torn off a breaking crest at pos (Open Ocean / Heavy Swell): n droplets thrown up a little
        /// and carried downwind at a share of the wind (windX, windZ: m/s), half of them fine mist.</summary>
        public void CrestSpray(V3 pos, int n, double windX, double windZ, double up)
        {
            if (!_emit) return;
            n = Math.Min(n, Max / 6);
            for (int k = 0; k < n; k++)
            {
                bool mist = _rand.Next() < 0.5;
                double sc = 0.35 + 0.5 * _rand.Next();
                double vx = windX * sc + (_rand.Next() - 0.5) * 1.2, vz = windZ * sc + (_rand.Next() - 0.5) * 1.2;
                double vy = up * (0.4 + 0.8 * _rand.Next());
                double life = mist ? 1.2 + 1.0 * _rand.Next() : 0.7 + 0.8 * _rand.Next();
                double size = mist ? 0.04 + 0.06 * _rand.Next() : 0.008 + 0.014 * _rand.Next();
                Emit(pos.x + (_rand.Next() - 0.5) * 1.5, pos.y + 0.1 + 0.3 * _rand.Next(), pos.z + (_rand.Next() - 0.5) * 1.5, vx, vy, vz, _t, life, size, mist ? 0.55 : 0.9);
            }
        }

        /// <summary>Part 3: the live count (the view uploads [DirtyLo, DirtyHi] and resets it).</summary>
        public void End()
        {
            int live = 0;
            for (int i = 0; i < Max; i++) { double age = _t - Prm[i * 4]; if (age >= 0 && age <= Prm[i * 4 + 1]) live++; }
            Live = live;
        }

        public void Clear()
        {
            for (int i = 0; i < Max; i++) Prm[i * 4] = -1e6f;
            DirtyLo = 0; DirtyHi = Max - 1; _acc.Clear();
        }
    }
}
