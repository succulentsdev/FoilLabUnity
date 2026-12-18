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
        public readonly float[] BowWind; // x/z horizontal equilibrium velocity used for entrainment
        public readonly float[] BowVolume; // represented water volume (m³), independent of billboard size
        public double BowAirborneVolume { get; private set; }
        public double BowCpuLandedVolume { get; private set; }
        public double BowRetiredVolume { get; private set; }
        public double BowLaunchEnergy { get; private set; }
        const float BowParcel = 0.00003f;
        /// <summary>m³ per bow bead. A small flow is split into drop-sized beads (about 2 mL, a 16 mm drop) so a dinghy's
        /// whisker spray reads at all; past about 4 L/s per side beads grow back to the 30 mL parcel.</summary>
        public static float BowParcelFor(double flowPerSecond) =>
            (float)Clamp(flowPerSecond / BowBeadsPerSecond, MinBowParcel, BowParcel);
        const double MinBowParcel = 0.000002, BowBeadsPerSecond = 140;
        readonly Dictionary<int, double> _bowPending = new Dictionary<int, double>();
        public readonly float[] LandingSurface; // base sea height at the current descending bow bead position
        /// <summary>Dirty range since the last upload ([DirtyLo, DirtyHi], DirtyHi &lt; 0: nothing).</summary>
        public int DirtyLo = int.MaxValue, DirtyHi = -1;
        public int Emitted, Live;
        // Share displaced-surface samples among nearby falling beads for this frame only.
        // Cell width is smaller than the foam stamp diameter.
        readonly Dictionary<(int x, int z), double> _landingSurface = new Dictionary<(int, int), double>(512);
        public readonly V3[] Landings = new V3[4];
        public int LandingCount { get; private set; }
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
            Max = small ? 900 : 5600;
            Pos = new float[Max * 3]; Vel = new float[Max * 3]; Prm = new float[Max * 4];
            LandingSurface = new float[Max];
            BowVolume = new float[Max];
            BowWind = new float[Max * 2];
            for (int i = 0; i < Max; i++) { Prm[i * 4] = -1e6f; Prm[i * 4 + 1] = 1; }
        }

        static double Clamp(double x, double a, double b) => x < a ? a : x > b ? b : x;
        static double Smooth(double a, double b, double x) { double t = Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

        void Emit(double px, double py, double pz, double vx, double vy, double vz, double t, double life, double size, double bright, float bowVolume = 0, double windX = 0, double windZ = 0)
        {
            if (AirK > 0 && bowVolume == 0) { double wk = AirK * Clamp(size / 0.03, 0.3, 1.6); vx += AirX * wk; vz += AirZ * wk; }
            int i = _head; _head = (i + 1) % Max;
            BowRetiredVolume += BowVolume[i];
            BowAirborneVolume += (double)bowVolume - BowVolume[i];
            BowVolume[i] = bowVolume;
            BowWind[i * 2] = (float)windX; BowWind[i * 2 + 1] = (float)windZ;
            if (bright < 0) LandingSurface[i] = -1e6f;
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

        // Distribute births over the frame and across the rising and spilling shoulder.
        public double BowWhisker(int key, V3 front, V3 peak, V3 rear, V3 outward, double volume, double speed,
            double impact, double mistDetail, float parcel = BowParcel)
        {
            if (!_emit || _sprayRate <= 0 || volume <= 0 || speed <= 0 || !(parcel > 0)) return 0;
            _bowPending.TryGetValue(key, out double pending);
            double available = pending + volume;
            // Carry only the sub-parcel remainder. Whole parcels rejected by the
            // per-frame cap are available to the attached wave immediately.
            double wholeParcels = Math.Floor(available / parcel);
            int n = (int)Math.Min(wholeParcels, _cap / 2);
            double remainder = available - wholeParcels * parcel;
            _bowPending[key] = remainder;
            double accepted = n * (double)parcel + remainder - pending;
            for (int k = 0; k < n; k++)
            {
                double age = _dt * (k + _rand.Next()) / n;
                double f = _rand.Next() + _rand.Next() - 1;
                var root = peak + ((f < 0 ? front : rear) - peak) * Math.Abs(f) - _vel * age;
                double r = _rand.Next();
                bool mist = _rand.Next() < (0.08 + 0.12 * impact) * mistDetail;
                // A parcel represents several resolving fragments. Reserve the largest highlights
                // for the rare coherent clusters from the crest and pitching impact.
                double size = mist ? 0.027 + 0.055 * r : 0.005 + (0.022 + 0.011 * impact) * r * r;
                double up = speed * (0.33 + (0.82 + 0.30 * impact) * _rand.Next()) * (1 - 0.32 * Math.Abs(f));
                double lateral = speed * (0.58 + 0.93 * _rand.Next());
                double rearward = speed * (0.20 + 0.68 * _rand.Next());
                // The caller supplies the pressure-head speed capped by incoming flow.
                // Keep the combined launch impulse within that energy budget.
                var kick = outward * lateral - _fwd * rearward + new V3(0, up, 0);
                kick *= speed / Math.Max(speed, kick.Length);
                var v = _vel + kick;
                up = kick.y;
                double life = Clamp(0.23 * up + 0.25, 0.28, 0.95);
                // Negative brightness tags water beads for the HDRP spray shader.
                double bright = mist ? 0.13 : 0.48 + 0.72 * _rand.Next();
                // The launch impulse is unchanged. Spray drift picks up after release as air acts on the lightest fragments.
                double windGain = mist ? Clamp(AirK, 0, 1) : 0;
                Emit(root.x, root.y + 0.014, root.z, v.x, up, v.z, _t - age, life, size, -bright, parcel,
                    (AirX + _vel.x) * windGain, (AirZ + _vel.z) * windGain);
                BowLaunchEnergy += 0.5 * 1000 * parcel * kick.Length * kick.Length;
            }
            return accepted;
        }

        /// <summary>Between Begin and End: a one-off burst of n droplets thrown up from pos (a hull slam, a splash, a foil
        /// breaking the surface), up at `up` m/s, out to the sides at `lateral` m/s, carrying `keep` of the boat's velocity.</summary>
        public void Burst(V3 pos, int n, double up, double lateral, double keep, bool atWaterline = false, double contactHalfBeam = 0)
        {
            if (!_emit) return;
            n = Math.Min(n, Max / 3);
            for (int k = 0; k < n; k++)
            {
                double sgn = _rand.Next() < 0.5 ? -1 : 1;
                double lat = sgn * lateral * (0.25 + 0.75 * _rand.Next());
                double fwdK = (_rand.Next() - 0.3) * lateral * 0.5;
                bool mist = _rand.Next() < 0.25;
                double spread = atWaterline ? 0.22 : 0.6;
                double px = pos.x + _stb.x * sgn * contactHalfBeam + (_rand.Next() - 0.5) * spread;
                double pz = pos.z + _stb.z * sgn * contactHalfBeam + (_rand.Next() - 0.5) * spread;
                double py = pos.y + 0.03;
                double vx = _stb.x * lat + _fwd.x * fwdK + _vel.x * keep;
                double vz = _stb.z * lat + _fwd.z * fwdK + _vel.z * keep;
                double vy = up * (0.45 + 0.55 * _rand.Next());
                double life = mist ? 1.0 + 0.9 * _rand.Next() : 0.6 + 0.8 * _rand.Next();
                double size = mist ? 0.03 + 0.05 * _rand.Next() : 0.006 + 0.012 * _rand.Next();
                if (atWaterline)
                {
                    life = mist ? 0.75 : 0.90;
                    size *= 0.72;
                }
                Emit(px, py, pz, vx, vy, vz, _t, life, size,
                    atWaterline ? (mist ? -0.13 : -0.8) : (mist ? 0.6 : 1.0));
            }
        }

        /// <summary>Any time after Begin: a bead torn from a spray sheet along the hull side (ChineSpray.Shed). pos / vel: web
        /// frame, absolute; flight: seconds until it is back at its release height. Drawn as a water bead and retired where it
        /// meets the sea, like the bow's. It carries no volume, so the bow's water ledger is untouched.</summary>
        public void SheetDrop(V3 pos, V3 vel, double flight)
        {
            if (!_emit || _sprayRate <= 0) return;
            double r = _rand.Next();
            bool mist = _rand.Next() < 0.10;
            double size = mist ? 0.02 + 0.03 * r : 0.004 + 0.012 * r * r;
            double life = Clamp(1.25 * flight + 0.12, 0.22, 0.9);
            double bright = mist ? 0.13 : 0.48 + 0.72 * _rand.Next();
            Emit(pos.x, pos.y, pos.z, vel.x, vel.y, vel.z, _t, life, size, -bright);
        }

        /// <summary>A normal deviate (Box-Muller) for the drop-size spread.</summary>
        double Gauss() { double u = Math.Max(_rand.Next(), 1e-9), v = _rand.Next(); return Math.Sqrt(-2 * Math.Log(u)) * Math.Cos(2 * Math.PI * v); }

        /// <summary>Drop diameter (m): log-normal about d50 (sigma 0.55), the usual spread of a breaking sheet; clamped to 0.4 .. 6 d50.</summary>
        double DropSize(double d50) => d50 * Clamp(Math.Exp(0.55 * Gauss()), 0.4, 6);

        /// <summary>Between Begin and End: the spray of a hull slamming into the water (Wagner water entry). vn: closing speed of the hull
        /// into the local water along the surface normal (m/s, orbital motion removed); halfBeam: wetted half beam (m); deadriseRad: the
        /// section's V angle. The jet leaves the spray root along the water surface on each side at about (pi/2) vn / tan(deadrise)
        /// (the wetted width grows pi/2 faster than a flat cut), fanned up 8-35 deg and +-25 deg about the outward normal. The amount goes as
        /// vn^2 times the beam (impact momentum flux); a faster jet breaks into finer drops and more mist (Weber number).</summary>
        public void SlamSpray(V3 pos, double vn, double halfBeam, double deadriseRad, double keep)
        {
            if (!_emit || vn <= 0.2) return;
            double tanB = Math.Tan(Clamp(deadriseRad, 0.12, 0.8));
            double jet = Clamp(Math.PI * 0.5 * vn / tanB, 1.5, 14);
            int n = Math.Min((int)(40 * vn * vn * Clamp(halfBeam / 0.3, 0.3, 2.5)), Max / 3);
            double d50 = Clamp(0.016 * 5.0 / jet, 0.004, 0.02);
            double mistShare = Clamp(0.1 + jet / 30, 0.1, 0.5);
            for (int k = 0; k < n; k++)
            {
                double sgn = _rand.Next() < 0.5 ? -1 : 1;
                double az = (_rand.Next() - 0.5) * 0.87;                      // +-25 deg about the outward normal
                double el = 0.14 + 0.47 * _rand.Next() * _rand.Next();         // 8..35 deg, most low
                double ox = _stb.x * sgn * Math.Cos(az) + _fwd.x * Math.Sin(az) * 0.8;
                double oz = _stb.z * sgn * Math.Cos(az) + _fwd.z * Math.Sin(az) * 0.8;
                bool mist = _rand.Next() < mistShare;
                double sp = jet * (mist ? 0.35 + 0.35 * _rand.Next() : 0.55 + 0.45 * _rand.Next());
                double h = Math.Cos(el) * sp;
                double px = pos.x + _stb.x * sgn * halfBeam + (_rand.Next() - 0.5) * 0.3;
                double pz = pos.z + _stb.z * sgn * halfBeam + (_rand.Next() - 0.5) * 0.3;
                double size = mist ? DropSize(d50 * 2.5) : DropSize(d50);
                double life = mist ? 0.5 + 0.5 * _rand.Next() : 0.7 + 0.7 * _rand.Next();
                Emit(px, pos.y + 0.03, pz, ox * h + _vel.x * keep, Math.Sin(el) * sp, oz * h + _vel.z * keep, _t, life, size, mist ? -0.13 : -0.8);
            }
        }

        /// <summary>Between Begin and End: wind-blown spray torn off a breaking crest at pos (Open Ocean / Heavy Swell): n droplets thrown up a little
        /// and carried downwind at a share of the wind (windX, windZ: m/s), half of them fine mist.</summary>
        public void CrestSpray(V3 pos, int n, double windX, double windZ, double up)
        {
            if (!_emit) return;
            n = Math.Min(n, Max / 3);
            for (int k = 0; k < n; k++)
            {
                bool mist = _rand.Next() < 0.35;
                // carried downwind at 35-85 % of the wind, fanned +-20 deg about it
                double sc = 0.35 + 0.5 * _rand.Next(), ang = (_rand.Next() - 0.5) * 0.7, ca = Math.Cos(ang), sa = Math.Sin(ang);
                double vx = (windX * ca - windZ * sa) * sc, vz = (windX * sa + windZ * ca) * sc;
                double vy = up * (mist ? 0.2 + 0.4 * _rand.Next() : 0.4 + 0.8 * _rand.Next());   // mist hugs the crest, drops fly
                // sizes are what reads at 10-60 m (FineSpray draws a dot of at most 20 px): mist puffs of 0.25-0.6 m, drops of 4-9 cm
                double life = mist ? 0.5 + 0.4 * _rand.Next() : 0.5 + 0.5 * _rand.Next();
                double size = mist ? DropSize(0.03) : DropSize(0.009);   // log-normal: mostly fine drops, a few big ones
                Emit(pos.x + (_rand.Next() - 0.5) * 1.2, pos.y + 0.05 + 0.2 * _rand.Next(), pos.z + (_rand.Next() - 0.5) * 1.2, vx, vy, vz, _t, life, size, mist ? 0.8 : 1.0);
            }
        }

        /// <summary>Part 3: the live count (the view uploads [DirtyLo, DirtyHi] and resets it).</summary>
        public void End(WaveModel waves = null, double seaTime = 0, bool gpuBowLanding = false)
        {
            LandingCount = 0;
            _landingSurface.Clear();
            int live = 0;
            const double drag = 1.6, gravity = 9.81; // FineSpray ballistic trajectory
            for (int i = 0; i < Max; i++)
            {
                int q = i * 4;
                double age = _t - Prm[q];
                if (age < 0) continue;
                if (age > Prm[q + 1])
                {
                    BowRetiredVolume += BowVolume[i];
                    BowAirborneVolume -= BowVolume[i];
                    BowVolume[i] = 0;
                    continue;
                }
                if (Prm[q + 3] < 0 && waves != null && age > 0.065)
                {
                    int j = i * 3;
                    double e = Math.Exp(-drag * age);
                    // Sweep below the moving waterline after the initial launch grace period.
                    if ((Vel[j + 1] + gravity / drag) * e < gravity / drag + 0.4)
                    {
                        double k = (1 - e) / drag;
                        double x = Pos[j] + Vel[j] * k + BowWind[i * 2] * (age - k);
                        double z = Pos[j + 2] + Vel[j + 2] * k + BowWind[i * 2 + 1] * (age - k);
                        double y = Pos[j + 1] + Vel[j + 1] * k + (gravity / drag) * (k - age);
                        var cell = ((int)Math.Floor(x * 5), (int)Math.Floor(z * 5));
                        if (!_landingSurface.TryGetValue(cell, out double surface))
                        {
                            surface = waves.HeightAt((cell.Item1 + 0.5) * 0.2, (cell.Item2 + 0.5) * 0.2, seaTime);
                            _landingSurface.Add(cell, surface);
                        }
                        float baseHeight = (float)surface;
                        if (LandingSurface[i] != baseHeight)
                        {
                            LandingSurface[i] = baseHeight;
                            DirtyLo = Math.Min(DirtyLo, i);
                            DirtyHi = Math.Max(DirtyHi, i);
                        }
                        if ((!gpuBowLanding || BowVolume[i] <= 0) && y < surface)
                        {
                            if (BowVolume[i] > 0 && LandingCount < Landings.Length && Prm[q + 3] < -0.4f && i % 12 == 0)
                                Landings[LandingCount++] = new V3(x, y, z);
                            BowCpuLandedVolume += BowVolume[i];
                            BowAirborneVolume -= BowVolume[i];
                            BowVolume[i] = 0;
                            Prm[q] = -1e6f;
                            DirtyLo = Math.Min(DirtyLo, i);
                            DirtyHi = Math.Max(DirtyHi, i);
                            continue;
                        }
                    }
                }
                live++;
            }
            Live = live;
        }

        public void Clear()
        {
            for (int i = 0; i < Max; i++) Prm[i * 4] = -1e6f;
            Array.Clear(BowVolume, 0, BowVolume.Length);
            BowAirborneVolume = BowCpuLandedVolume = BowRetiredVolume = BowLaunchEnergy = 0;
            DirtyLo = 0; DirtyHi = Max - 1; _acc.Clear(); _bowPending.Clear();
        }
    }
}
