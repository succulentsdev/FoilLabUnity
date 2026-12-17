// WaterUniformDriver.cs — the per-frame part of env.js update() that feeds the water and sky shaders, in plain C#
// (no UnityEngine), in the web build's right-handed frame. EnvironmentView pushes the results to the materials.
// Ported: clock, wind and ripple clock, Gerstner and micro-wave tables, glint roughness, noise and detail amplitudes,
// whitecaps, the camera-under-water switch, grid snapping, the boat clear zone and the foam contacts (piercings, hull
// contacts, ventilation flashes) or, with the GPU wake field on (WakeOn), the field's sources instead (env.js: the
// shader contacts go quiet and the field draws that foam). Not here yet: spray, foam trails, collars, the dark patch,
// nav and shore lights (their own systems).
using System;
using System.Collections.Generic;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class WaterUniformDriver
    {
        public const int NW = WaveModel.NW, NC = 10, NM = 12;
        const double G = 9.81, KT = SimMath.KT, D2R = Math.PI / 180;

        /// <summary>env.js GRID_*: 'high' 383² vertices with 0.25 m spacing near the camera; 'low' (phones) 181².</summary>
        public readonly bool Low;
        public double GridH0 => Low ? 0.18 : 0.25;

        // uniform values (web frame), refreshed by Update
        public readonly float[] WaveA = new float[NW * 4], WaveB = new float[NW * 4];
        /// <summary>The Sea spectrum's uniforms (SeaField.FillGpu): uSeaA / uSeaB (NS float4 each) and uSeaCfg0..2. SeaCfg[11] is
        /// 0 when the spectrum is not Sea (the shader then draws the legacy 14 slots).</summary>
        public const int NS = SeaField.MaxSlots;
        public readonly float[] SeaA = new float[NS * 4], SeaB = new float[NS * 4], SeaCfg = new float[SeaField.GpuConfig];
        /// <summary>The time the water is drawn at: the interpolated render time of the boat's pose (SimRunner.RenderTime).</summary>
        public double SeaTime;
        public readonly float[] MicroA = new float[NM * 4], MicroB = new float[NM * 4];
        public readonly float[] Contacts = new float[NC * 4];
        public double Time, WindKt = 14, RippleTime, WindDirX = 1, WindDirZ, Crest = 0.12, BaseVar = 0.0126, NoiseAmp = 1, NoiseVar = 0.011;
        public double DetailAmpX = 0.045, DetailAmpY = 0.04, Whitecap, GridOffX, GridOffZ, BoatPosX, BoatPosZ, BoatFwdX = 1, BoatFwdZ;
        public bool CamUnder;
        /// <summary>Terrain land / water query (web frame); lets a camera standing on a beach never count as underwater.</summary>
        public System.Func<double, double, bool> IsWater;
        /// <summary>This frame's step (sim clock, clamped to 0.1 s), as env.update uses it.</summary>
        public double Dt;
        public int ContactCount;

        /// <summary>env.js useField (wake.supported): build wake-field sources and leave the shader contacts empty.</summary>
        public bool WakeOn;
        /// <summary>Window size of the wake field, m (wake.W): the window centre sits W/4 behind the boat.</summary>
        public double WakeW = 64;
        public readonly WakeSource[] WakeSources = new WakeSource[32];   // env.js wakeSrcPool
        public int WakeCount;
        public double WakeCentreX, WakeCentreZ;

        /// <summary>wake.js foam trails and fine spray, fed here in env.js's order when set (FoamTrailsView /
        /// FineSprayView own and draw them).</summary>
        public FoamTrails Foam;
        public FoilSpray Spray;
        /// <summary>uDrift of the trails: the foam drifts with the wind (env.js: trueDir × 0.015 × tws), web xz.</summary>
        public double FoamDriftX, FoamDriftZ;
        /// <summary>The sim's surface current (m/s, web xz) this frame: the foam trails and the wake field drift with it.</summary>
        public double CurrentX, CurrentZ;
        /// <summary>Set for the frame in which the sim clock went back (env.js drops the wake field, trails and spray).</summary>
        public bool Reset;
        readonly double[] _hullDry = new double[2];

        // env st
        double? _lastT;
        double _rippleT, _waveScale = 1;
        bool _waveScaleInit;
        readonly bool[] _ventPrev = new bool[2];
        readonly double[] _ventFlash = new double[2];

        struct Micro { public double lam, k, om, spread, ph; }
        readonly Micro[] _micro = new Micro[NM];
        static readonly double[] SPREAD = { 0, 38, -31, 64, -57, 14, -22, 49, -71, 27, -44, 8 };

        /// <summary>LOOK.waterChop.detailGain (look.js): 1 unless the look says otherwise.</summary>
        public double DetailGain = 1;

        public WaterUniformDriver(bool low = false)
        {
            Low = low;
            for (int i = 0; i < NM; i++)
            {
                double lam = 1.6 * Math.Pow(0.09 / 1.6, (double)i / (NM - 1)), k = 2 * Math.PI / lam;
                _micro[i] = new Micro { lam = lam, k = k, om = Math.Sqrt(G * k + 0.074 / 1000 * k * k * k), spread = SPREAD[i] * D2R, ph = (i * 2.399) % 6.283 };
            }
            for (int i = 0; i < NC; i++) SetContact(i, 0, 0, 1, 0);
            ApplyMicro(1, 0);   // env.js: applyMicro(1) runs at creation, while st.waveBase is still 0
        }

        /// <summary>env.js applyMicro: short wind waves for the fragment shader, steeper for the short ones, scaled by the wind.</summary>
        public void ApplyMicro(double windScale, double waveBase)
        {
            for (int i = 0; i < NM; i++)
            {
                var m = _micro[i];
                double ang = waveBase + m.spread;
                double ak = (0.035 + 0.05 * Math.Pow((double)i / (NM - 1), 0.7)) * SimMath.Clamp(Math.Sqrt(windScale), 0.35, 1.5);
                MicroA[i * 4] = (float)Math.Cos(ang); MicroA[i * 4 + 1] = (float)Math.Sin(ang); MicroA[i * 4 + 2] = (float)m.k; MicroA[i * 4 + 3] = (float)m.om;
                MicroB[i * 4] = (float)(Low ? (i % 2 != 0 ? 0 : ak * Math.Sqrt(2)) : ak); MicroB[i * 4 + 1] = (float)m.ph; MicroB[i * 4 + 2] = (float)m.lam; MicroB[i * 4 + 3] = 0;
            }
        }

        void SetContact(int i, double x, double z, double r, double k)
        {
            Contacts[i * 4] = (float)x; Contacts[i * 4 + 1] = (float)z; Contacts[i * 4 + 2] = (float)r; Contacts[i * 4 + 3] = (float)k;
        }

        static double Smooth(double a, double b, double x) { double t = SimMath.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

        // boat attitude as app.js builds it: euler (roll, heading, pitch) order 'YZX' -> R = Ry(ψ)·Rz(θ)·Rx(φ)
        static V3 Rotate(V3 v, double roll, double heading, double pitch)
        {
            double c = Math.Cos(roll), s = Math.Sin(roll);
            var a = new V3(v.x, v.y * c - v.z * s, v.y * s + v.z * c);
            c = Math.Cos(pitch); s = Math.Sin(pitch);
            var b = new V3(a.x * c - a.y * s, a.x * s + a.y * c, a.z);
            c = Math.Cos(heading); s = Math.Sin(heading);
            return new V3(b.x * c + b.z * s, b.y, -b.x * s + b.z * c);
        }
        static V3 RotateInv(V3 v, double roll, double heading, double pitch)
        {
            double c = Math.Cos(heading), s = Math.Sin(heading);
            var b = new V3(v.x * c - v.z * s, v.y, v.x * s + v.z * c);
            c = Math.Cos(pitch); s = Math.Sin(pitch);
            var a = new V3(b.x * c + b.y * s, -b.x * s + b.y * c, b.z);
            c = Math.Cos(roll); s = Math.Sin(roll);
            return new V3(a.x, a.y * c + a.z * s, -a.y * s + a.z * c);
        }

        struct Pierce { public V3 pos; public double s, lz; public char side, station; public int keyN, keyPlus; }
        struct HullE { public V3 pos; public double depth, lx; public bool set; }

        /// <summary>Whisker spray off every wet bow (BowSpray), scaled by that hull's bow-wave strength. Not in the web build: 0
        /// gives back its spray exactly.</summary>
        public double BowSprayGain = 1;
        /// <summary>Scales SprayFromEvents burst counts (slam / splash / foil breach). 1 = legacy; EnvironmentView
        /// sets 0.5 while bow-splash particles carry the droplets, so events do not double-throw.</summary>
        public double EventSprayGain = 1;
        /// <summary>Scales the piercing-appendage spray strength (Spray.Pierce: struts / rudders). 1 = legacy;
        /// EnvironmentView sets 0.3 while bow-splash particles carry the droplets, so piercings do not
        /// double-throw against the splash pool's own pierce emitters.</summary>
        public double PierceSprayGain = 1;
        public bool GpuBowLanding;
        public bool BowFilmEnabled = true;
        public double BowIncomingFlow { get; private set; }
        public double BowFilmFlow { get; private set; }
        public double BowDropletFlow { get; private set; }
        public double BowRetainedFlow { get; private set; }
        public double BowIncomingPower { get; private set; } // W in the boat-relative incoming flow
        readonly List<Pierce> _pierce = new List<Pierce>(16);
        readonly double[] _ax = new double[NW], _az = new double[NW], _ak = new double[NW], _aom = new double[NW];
        readonly double[] _ba = new double[NW], _bha = new double[NW], _bph = new double[NW], _blam = new double[NW];
        readonly List<(double x, double z, double r, double k)> _list = new List<(double, double, double, double)>(16);

        /// <summary>One frame. camWeb: camera position in the web frame (SimToUnity.ToSim of the Unity position).</summary>
        public void Update(FoilSim sim, WaveModel waves, V3 camWeb) => Update(sim, waves, camWeb, double.NaN);

        /// <summary>renderTime: the sim time the boat is drawn at (between the last two fixed steps); NaN = the sim's time.</summary>
        public void Update(FoilSim sim, WaveModel waves, V3 camWeb, double renderTime)
        {
            _evSim = sim; _evWaves = waves;
            CurrentX = sim.CurrentX; CurrentZ = sim.CurrentZ;
            var o = sim.Out;
            double t = o.T;
            double dt = SimMath.Clamp(_lastT == null ? 1.0 / 60 : t - _lastT.Value, 0, 0.1);
            Reset = _lastT != null && t < _lastT.Value - 1e-6;
            if (Reset)   // sim time reset: env.js clearSpray(); foam.clear(); fine.clear(); wake.clear(); hullDry = 0
            {
                _ventFlash[0] = _ventFlash[1] = 0; _ventPrev[0] = _ventPrev[1] = false;
                Foam?.Clear(); Spray?.Clear(); _hullDry[0] = _hullDry[1] = 0; _evT = double.NegativeInfinity;
            }
            _lastT = t; Time = t; Dt = dt;

            // wind -> ripple clock, waves, glint roughness, noise
            double tws = o.Tws;   // app.js S.wind.tws: the true wind the sim sees (puffs included), m/s
            double kt = tws / KT, wf = SimMath.Clamp((kt - 4) / 16, 0, 1);
            WindKt = kt;
            _rippleT += dt * (0.45 + 0.9 * wf);
            RippleTime = _rippleT;
            double waveBase = waves != null ? waves.Base : -Math.PI / 2;
            WindDirX = Math.Cos(waveBase); WindDirZ = Math.Sin(waveBase);
            double target = SimMath.Clamp(Math.Pow(tws / (14 * KT), 1.5), 0.15, 2.0);
            if (!_waveScaleInit) { _waveScale = target; _waveScaleInit = true; }
            _waveScale += (target - _waveScale) * (1 - Math.Exp(-dt / 2.5));
            double chop = waves != null ? waves.Mix : 0;
            double crest = 0;
            if (waves != null)
            {
                double[] ax = _ax, az = _az, ak = _ak, aom = _aom, ba = _ba, bha = _bha, bph = _bph, blam = _blam;
                waves.FillUniforms(ax, az, ak, aom, ba, bha, bph, blam);
                for (int i = 0; i < NW; i++)
                {
                    WaveA[i * 4] = (float)ax[i]; WaveA[i * 4 + 1] = (float)az[i]; WaveA[i * 4 + 2] = (float)ak[i]; WaveA[i * 4 + 3] = (float)aom[i];
                    WaveB[i * 4] = (float)ba[i]; WaveB[i * 4 + 1] = (float)bha[i]; WaveB[i * 4 + 2] = (float)bph[i]; WaveB[i * 4 + 3] = (float)blam[i];
                }
                crest = waves.Crest();
            }
            ApplyMicro(_waveScale * (1 + 0.8 * chop), waveBase);
            Crest = Math.Max(0.02, crest * 0.95);
            BaseVar = (0.004 + 0.0012 * tws) * (1 + 0.6 * chop);
            double na = SimMath.Clamp(Math.Sqrt(tws / (14 * KT)), 0.35, 1.5);
            NoiseAmp = na; NoiseVar = 0.011 * na * na;
            DetailAmpX = 0.045 * DetailGain * na * (1 + 0.4 * chop); DetailAmpY = 0.04 * DetailGain * na * (1 + 0.6 * chop);
            if (Low) DetailAmpX = SimMath.Hypot(DetailAmpX, DetailAmpY);
            Whitecap = Math.Max(0.55 * Smooth(15 * KT, 21 * KT, tws), 0.4 * chop * Smooth(8 * KT, 14 * KT, tws));

            // under water?
            // not when the camera stands on dry land / a beach: there is no water body above it to look up through
            CamUnder = waves != null && camWeb.y < waves.HeightAt(camWeb.x, camWeb.z, t) - 0.01 && (IsWater == null || IsWater(camWeb.x, camWeb.z));

            // water grid follows the camera in whole cells
            GridOffX = Math.Round(camWeb.x / GridH0) * GridH0; GridOffZ = Math.Round(camWeb.z / GridH0) * GridH0;

            // Sea: phases in double at the render time, relative to the grid's own origin (the shader's local coordinates)
            SeaTime = double.IsNaN(renderTime) ? t : renderTime;
            if (waves != null && waves.Sea != null) waves.FillSea(SeaTime, GridOffX, GridOffZ, SeaA, SeaB, SeaCfg);
            else SeaCfg[11] = 0;

            // boat frame
            double roll = o.Roll, heading = o.Heading, pitch = o.Pitch;
            var boatPos = new V3(o.Px, o.Ride, o.Pz);
            var f = Rotate(new V3(1, 0, 0), roll, heading, pitch);
            double fl = SimMath.Hypot(f.x, f.z);
            if (fl * fl < 1e-6) { BoatFwdX = 1; BoatFwdZ = 0; } else { BoatFwdX = f.x / fl; BoatFwdZ = f.z / fl; }
            BoatPosX = boatPos.x; BoatPosZ = boatPos.z;
            double speed = Math.Abs(o.U);

            // piercings (app.js: world position on the wave surface, strength by speed; rudders 0.6)
            _pierce.Clear();
            double strength = Math.Min(1, o.U / 7);
            foreach (var p in o.Piercings)
            {
                var w = Rotate(p.Local, roll, heading, pitch) + boatPos;
                if (waves != null) w = new V3(w.x, waves.HeightAt(w.x, w.z, t), w.z);
                var loc = RotateInv(w - boatPos, roll, heading, pitch);
                _pierce.Add(new Pierce
                {
                    pos = w, s = SimMath.Clamp(strength * (p.Seg.Rudder ? 0.6 : 1), 0, 1),
                    side = loc.z >= 0 ? 'S' : 'P', station = loc.x < -1.0 ? 'R' : 'M', lz = Math.Abs(loc.z),
                });
            }
            // stable sort by distance from the centreline (Array.prototype.sort is stable)
            for (int i = 1; i < _pierce.Count; i++)
            {
                var x = _pierce[i]; int j = i - 1;
                while (j >= 0 && _pierce[j].lz > x.lz) { _pierce[j + 1] = _pierce[j]; j--; }
                _pierce[j + 1] = x;
            }
            // keys follow where on the boat a piercing is: 'p' + side + station + round(lz / 0.3), '+' until unique
            for (int i = 0; i < _pierce.Count; i++)
            {
                var p = _pierce[i];
                p.keyN = (int)Math.Floor(p.lz / 0.3 + 0.5);
                p.keyPlus = 0;
                for (int j = 0; j < i; j++)
                {
                    var q = _pierce[j];
                    if (q.side == p.side && q.station == p.station && q.keyN == p.keyN && q.keyPlus == p.keyPlus) { p.keyPlus++; j = -1; }
                }
                _pierce[i] = p;
            }
            // hull contacts: bow-most and stern-most wet point per side
            HullE pBow = default, pStern = default, sBow = default, sStern = default;
            foreach (var c in o.Contacts)
            {
                if (!(c.Depth > 0.003)) continue;
                var w = Rotate(c.Local, roll, heading, pitch) + boatPos;
                var loc = RotateInv(w - boatPos, roll, heading, pitch);
                var e = new HullE { pos = w, depth = c.Depth, lx = loc.x, set = true };
                if (loc.z >= 0) { if (!sBow.set || e.lx > sBow.lx) sBow = e; if (!sStern.set || e.lx < sStern.lx) sStern = e; }
                else { if (!pBow.set || e.lx > pBow.lx) pBow = e; if (!pStern.set || e.lx < pStern.lx) pStern = e; }
            }

            _list.Clear();
            foreach (var p in _pierce) _list.Add((p.pos.x, p.pos.z, 0.35 + 0.45 * p.s, 0.55 * p.s));
            AddHull(pBow, pStern, speed);
            AddHull(sBow, sStern, speed);
            // ventilation flashes
            var vent = o.Ventilating;
            for (int i = 0; i < 2; i++)
            {
                bool on = vent[i];
                char sideKey = i == 0 ? 'P' : 'S';
                if (on && !_ventPrev[i]) _ventFlash[i] = 1;
                _ventPrev[i] = on;
                _ventFlash[i] = Math.Max(0, _ventFlash[i] - dt / 1.5);
                if (_ventFlash[i] > 0)
                {
                    V3 pos; bool found = false; pos = default;
                    foreach (var q in _pierce) if (q.side == sideKey && q.station == 'M') { pos = q.pos; found = true; break; }
                    if (!found) pos = Rotate(new V3(0.55, 0, sideKey == 'S' ? 0.8 : -0.8), roll, heading, pitch) + boatPos;
                    _list.Add((pos.x, pos.z, 0.6 + 1.2 * (1 - _ventFlash[i]), _ventFlash[i]));
                }
            }
            int shown = WakeOn ? 0 : _list.Count;   // env.js shaderContacts = useField ? [] : contactList
            for (int i = 0; i < NC; i++)
            {
                if (i < shown) SetContact(i, _list[i].x, _list[i].z, _list[i].r, _list[i].k); else SetContact(i, 0, 0, 1, 0);
            }
            ContactCount = Math.Min(NC, shown);

            BuildHullFx(o, waves, boatPos, roll, heading, pitch, SeaTime);
            WakeCount = 0;
            FeedTrailsAndSpray(o, t, dt, tws, speed, pStern, sStern, camWeb);
            if (WakeOn) BuildWakeSources(o, boatPos, speed, roll, heading, pitch);
            BuildWakeEmitters(o, waves);   // after PartitionBowFlow (inside FeedTrailsAndSpray) has settled film/breaking
        }

        // env.js: long soft foam trails (with or without the field) at wet hull sterns and piercing struts, then the fine
        // foil spray. Hull keys stand for 'hP' / 'hS', strut keys are the piercing keys.
        void FeedTrailsAndSpray(SimOutput o, double t, double dt, double tws, double speed, HullE pStern, HullE sStern, V3 camera)
        {
            double flight = SimMath.Clamp(double.IsNaN(o.Flight) || double.IsInfinity(o.Flight) ? 0 : o.Flight, 0, 1);
            // app.js S.velocity: u along the heading, w to starboard (both horizontal)
            double ch = Math.Cos(o.Heading), sh = Math.Sin(o.Heading);
            var vel = new V3(ch * o.U + sh * o.W, 0, -sh * o.U + ch * o.W);
            double vlen = SimMath.Hypot(vel.x, vel.z);
            double vdx = vlen > 0.2 ? vel.x / vlen : BoatFwdX, vdz = vlen > 0.2 ? vel.z / vlen : BoatFwdZ;
            if (Foam != null)
            {
                double wetFade = 1 - flight;
                double white = SimMath.Clamp(WhiteWater, 0, 1);
                double whiteGate = white > 0 ? Math.Min(1.25, FoilLab.WhiteWater.BoatVisible(Hulls, HullFxCount)) : 0;
                for (int i = 0; i < 2; i++)
                {
                    var h = i == 0 ? pStern : sStern;
                    int key = (4 << 24) | i;
                    if (!h.set)
                    {
                        // a hull that has left the water (no contact deeper than 3 mm for 0.2 s) fades its trail over 0.8 s
                        _hullDry[i] += dt;
                        if (_hullDry[i] >= 0.2 && _hullDry[i] - dt < 0.2) Foam.Release(key, t, 0.8);
                        continue;
                    }
                    _hullDry[i] = 0;
                    if (speed < 0.4) continue;
                    double gate = Smooth(0.4, 4, speed);
                    gate += white * (whiteGate - gate);   // breaking power: calm when slow, heavier fast (Feed caps at 1)
                    double a = 0.8 * SimMath.Clamp(h.depth * 5, 0, 1) * gate * (0.25 + 0.75 * wetFade);
                    Foam.Feed(key, true, h.pos.x - BoatFwdX * 0.12, h.pos.z - BoatFwdZ * 0.12, vdx, vdz, a, speed, t);
                }
                if (speed > 0.8)
                    foreach (var p in _pierce)
                    {
                        double a = (p.station == 'R' ? 0.4 : 0.65) * p.s * Smooth(0.8, 5, speed) * (1 - (1 - EnvLookData.FoamFlyingScale) * flight);
                        Foam.Feed(KeyOfPierce(p), false, p.pos.x - vdx * 0.05, p.pos.z - vdz * 0.05, vdx, vdz, a, speed, t);
                    }
                FoamDriftX = CurrentX; FoamDriftZ = -0.015 * tws + CurrentZ;      // app.js: S.wind.trueDir = (0, 0, -1); plus the water's own drift
                Foam.Build(t);
            }
            var fwd = new V3(BoatFwdX, 0, BoatFwdZ);
            if (Spray != null)
            {
                // the apparent wind blows the mist aft and to leeward (boat frame x bow, z starboard → web frame)
                Spray.AirK = SprayWindGain; Spray.AirX = fwd.x * o.AirFlowX - fwd.z * o.AirFlowZ; Spray.AirZ = fwd.z * o.AirFlowX + fwd.x * o.AirFlowZ;
                Spray.Begin(dt, t, speed, flight, CamUnder, fwd, new V3(-fwd.z, 0, fwd.x), vel);
                foreach (var p in _pierce)
                    Spray.Pierce(KeyOfPierce(p), p.pos, p.s * PierceSprayGain, p.station == 'R', p.station == 'M' ? _ventFlash[p.side == 'S' ? 1 : 0] : 0);
            }
            PartitionBowFlow(dt, camera);
            if (Spray != null)
            {
                SprayFromEvents(_evSim, _evWaves, fwd, t);
                SprayFromCrests(_evWaves, dt);
                Spray.End(_evWaves, SeaTime, GpuBowLanding);
                if (WakeOn)
                    for (int i = 0; i < Spray.LandingCount; i++)
                    {
                        var p = Spray.Landings[i];
                        AddWakeSource((6 << 24) | i, 1.7 * i, p.x, p.z, 0.17, 0, 1.1, 0, 0, transient: true);
                    }
            }
        }

        // Open Ocean / Heavy Swell: wind-blown spray torn off the breaking crests around the camera. The crests are where the CPU wave field's crest factor
        // (1 - Jacobian, the same value CrestFoam accumulates and the whitecaps read) is high, so spray, foam and the ridden surface agree. Budgeted: 24 probes
        // and at most 18 droplets a frame, only on the Ocean regime in a strong wind; nothing runs in a calm venue.
        readonly System.Random _crestRng = new System.Random(8731);
        const double CrestSprayMin = 0.5;
        void SprayFromCrests(WaveModel waves, double dt)
        {
            if (waves == null || waves.Ocean == null || waves.Ocean.Params.Regime != SeaRegime.Ocean) return;
            double k = SimMath.Clamp((WindKt - 14) / 10, 0, 1); if (k <= 0) return;
            double wx = WindDirX * WindKt * SimMath.KT, wz = WindDirZ * WindKt * SimMath.KT;
            int budget = 18;
            for (int i = 0; i < 24 && budget > 0; i++)
            {
                double x = GridOffX + (_crestRng.NextDouble() - 0.5) * 120, z = GridOffZ + (_crestRng.NextDouble() - 0.5) * 120;
                waves.SampleWave(x, z, SeaTime, false, out var s);
                if (s.CrestFactor < CrestSprayMin || _crestRng.NextDouble() > k) continue;
                int n = Math.Min(budget, 2 + (int)(3 * (s.CrestFactor - CrestSprayMin) / (1 - CrestSprayMin) + 0.5));
                Spray.CrestSpray(new V3(x, s.Height, z), n, wx, wz, 1.2 + 1.5 * s.CrestFactor);
                budget -= n;
            }
        }

        // env.js "wakes": the field keeps the churn by the boat (FIELD_FOAM of it); wake.js draws the long foam trail
        void BuildWakeSources(SimOutput o, V3 boatPos, double speed, double roll, double heading, double pitch)
        {
            const double FIELD_FOAM = 0.6;
            double sp = SimMath.Clamp(speed / 4, 0, 1.2), sf = SimMath.Clamp(speed / 8.5, 0, 1.2);
            Span<char> id = stackalloc char[24];
            if (BowWaveGain > 0) BowWaveSources(o, id);   // first, so the 24-source cap never drops it
            foreach (var p in _pierce)
            {
                bool rud = p.station == 'R';
                int len = PierceId(id, p);
                AddWakeSource(KeyOfPierce(p), WakeFieldStepper.PhaseOf(id.Slice(0, len)), p.pos.x, p.pos.z, rud ? 0.13 : 0.17,
                    (rud ? 15 : 24) * p.s * sp, FIELD_FOAM * (rud ? 9 : 22) * p.s * sf, (rud ? 5 : 12) * p.s * sf, 0.65);
            }
            int ci = 0;
            foreach (var c in o.Contacts)
            {
                int i = ci++;
                if (!(c.Depth > 0.004)) continue;
                var w = Rotate(c.Local, roll, heading, pitch) + boatPos;
                var loc = RotateInv(w - boatPos, roll, heading, pitch);
                double dep = SimMath.Clamp(c.Depth * 4, 0, 1);
                bool stern = loc.x < -1.0, bow = loc.x > 1.0;
                int len = HullId(id, i + 1);
                AddWakeSource((2 << 24) | (i + 1), WakeFieldStepper.PhaseOf(id.Slice(0, len)), w.x, w.z, 0.34, 16 * dep * SimMath.Clamp(speed / 3, 0.15, 1.2),
                    FIELD_FOAM * (stern ? 14 : bow ? 7 : 2) * dep * SimMath.Clamp((speed - 0.6) / 6, 0, 1.2),
                    (stern ? 8 : 2) * dep * SimMath.Clamp(speed / 6, 0, 1.2), 0.25);
            }
            for (int i = 0; i < 2; i++)
            {
                if (_ventFlash[i] <= 0) continue;
                char sideKey = i == 0 ? 'P' : 'S';
                V3 pos = default; bool found = false;
                foreach (var q in _pierce) if (q.side == sideKey && q.station == 'M') { pos = q.pos; found = true; break; }
                if (!found) pos = Rotate(new V3(0.55, 0, sideKey == 'S' ? 0.8 : -0.8), roll, heading, pitch) + boatPos;
                double fl = _ventFlash[i];
                id[0] = 'v'; id[1] = (char)('0' + i);
                AddWakeSource((3 << 24) | i, WakeFieldStepper.PhaseOf(id.Slice(0, 2)), pos.x, pos.z, 0.35 + 0.5 * (1 - fl), 30 * fl, 30 * fl, 22 * fl, 0.2);
            }
            double back = WakeW * 0.25;
            WakeCentreX = boatPos.x - BoatFwdX * back; WakeCentreZ = boatPos.z - BoatFwdZ * back;
        }

        /// <summary>Bow-wave strength: 0 turns the stagnation crest / flank crests off (the wake field is then the web build's).</summary>
        public double BowWaveGain = 1;
        /// <summary>Share of the apparent wind new spray droplets pick up (0 = the web build's still-air spray).</summary>
        public double SprayWindGain = 0.3;

        /// <summary>A displacement hull's own wave system, per hull / ama (SimOutput.Hulls), as extra wake-field sources the field's
        /// wave equation spreads into the divergent V and the transverse crests: a stagnation crest just ahead of the stem (negative
        /// push lifts the surface), outward flank crests abaft it, a Bernoulli trough abeam mid-hull and a converging crest off the
        /// stern. Each hull scales with its own immersion × saturate(speed / hull speed); a hull that has left the water (Immersion
        /// 0: a flown Hobie hull, a foiling AC75) makes none, leaving the foil-strut and rudder sources. Sources sit on or outside
        /// each hull's side, never inboard.</summary>
        void BowWaveSources(SimOutput o, Span<char> id)
        {
            double slam = 0.5 * SimMath.Clamp(o.SlamIntensity, 0, 1);   // a plunge heaps the water for a moment
            for (int h = 0; h < HullFxCount; h++)
            {
                var e = Hulls[h];
                if (!e.Wet) continue;
                if (e.Entry.Run <= 0) continue;
                double k = (e.Strength + slam * SimMath.Clamp(e.Immersion * 6, 0, 1)) * BowWaveGain
                    * Smooth(0, 0.025 * e.Length, o.Hulls[h].EntryDepth) * Smooth(0, 1, o.Hulls[h].BowSurge);
                // Buried under a wave the crisp bow system softens (never to zero); a broad boil mound replaces it.
                double deep = Math.Exp(-e.Submerge / 0.8);
                double kBoil = k * (1 - e.Pierce) * deep;
                k *= e.Pierce + (1 - e.Pierce) * 0.5 * deep;
                if (k < 0.01) continue;
                double sp = SimMath.Clamp(e.Speed / 4, 0.4, 1.4);
                double full = 1 - 0.3 * e.Sharpness;                     // a fine, piercing bow pushes less water up
                double lk = SimMath.Clamp(e.Length / 4.3, 0.6, 3);        // bigger hulls, wider crests
                double wl = Math.Max(0.3, Hyp(e.Bow.x - e.Stern.x, e.Bow.z - e.Stern.z));
                double fx = e.Fwd.x, fz = e.Fwd.z, rx = e.Right.x, rz = e.Right.z;
                int key = (5 << 24) | (h << 4);
                // stagnation crest at the stem
                double ahead = 0.3 * e.Entry.Width;
                id[0] = 'b'; id[1] = 'c'; id[2] = (char)('0' + h);
                AddWakeSource(key, WakeFieldStepper.PhaseOf(id.Slice(0, 3)), e.Bow.x + fx * ahead, e.Bow.z + fz * ahead,
                    1.15 * e.Entry.Width, -8 * k * sp * full, 1.5 * k, 2 * k, 0.15);
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    // Seed the persistent wake along the receding shoulder.
                    double back = 0.35 * e.Entry.Run, off = sd * e.Entry.CrestOffset(back);
                    double flank = k * SimMath.Clamp(e.Entry.Height(sd) / e.Entry.Width * 2, 0, 1.3);
                    id[0] = 'b'; id[1] = 'f'; id[2] = (char)('0' + h); id[3] = (char)('0' + (sd > 0 ? 1 : 0));
                    AddWakeSource(key | (sd > 0 ? 2 : 1), WakeFieldStepper.PhaseOf(id.Slice(0, 4)),
                        e.Bow.x - fx * back + rx * off, e.Bow.z - fz * back + rz * off, e.Entry.Width, -9 * flank * sp, 5 * flank, 4 * flank, 0.2);
                    if (e.Ama) continue;   // amas keep their budget for the stern crest: 24 sources are shared with the foils
                    // Bernoulli drawdown abeam mid-hull
                    double mid = 0.5 * wl, toff = sd * (e.HalfBeam + 0.30 * lk);
                    id[1] = 't';
                    AddWakeSource(key | (sd > 0 ? 4 : 3), WakeFieldStepper.PhaseOf(id.Slice(0, 4)),
                        e.Bow.x - fx * mid + rx * toff, e.Bow.z - fz * mid + rz * toff, 0.34 * Math.Sqrt(lk), 8 * k * sp, 3 * k, 2 * k, 0.1);
                }
                if (kBoil > 0.01)
                {   // submerged displacement mound + aerated boil over the buried hull
                    id[0] = 'b'; id[1] = 'u'; id[2] = (char)('0' + h);
                    AddWakeSource(key | 6, WakeFieldStepper.PhaseOf(id.Slice(0, 3)), e.Bow.x - fx * 0.35 * wl, e.Bow.z - fz * 0.35 * wl,
                        1.2 + 2.0 * e.HalfBeam + 0.3 * lk, -5 * kBoil * sp, 3.5 * kBoil, 6 * kBoil, 0.35);
                }
                // converging stern crest: the flow closing in behind the run
                double aft = 0.10 + 0.4 * e.HalfBeam;
                id[0] = 'b'; id[1] = 's'; id[2] = (char)('0' + h);
                AddWakeSource(key | 5, WakeFieldStepper.PhaseOf(id.Slice(0, 3)), e.Stern.x - fx * aft, e.Stern.z - fz * aft,
                    (0.24 + 0.5 * e.HalfBeam) * Math.Sqrt(lk), -9 * k * sp, 6 * k, 5 * k, 0.25);
            }
        }

        static double Hyp(double a, double b) => Math.Sqrt(a * a + b * b);

        /// <summary>One hull or ama this frame, web frame: Bow / Stern on the local surface at the waterline entry and exit, Fwd /
        /// Right horizontal unit vectors along the hull and to starboard, Strength the bow wave's 0…1 (immersion × speed / hull
        /// speed). Wet false (Strength 0) for a hull clear of the water.</summary>
        public struct HullFx
        {
            public V3 Bow, Stern, Fwd, Right;
            public double ShoulderBeam, MidBeam, ExitBeam;
            public double Immersion, Speed, HullSpeed, HalfBeam, Sharpness, Length, Strength;
            /// <summary>m²: the widest immersed cross section along the hull this step (from the emitter's sections), 0 dry.
            /// Sets the wide wake's displacement budget.</summary>
            public double SectionArea;
            public double EntryDepth, EntryHalfBeam, BowSurge, EntryDown;
            public double PortFilm, StarboardFilm;
            public double PortLaunchSpeed, StarboardLaunchSpeed;
            public double FilmFlow(int side) => side < 0 ? PortFilm : StarboardFilm;
            public double FilmSpeed(int side) => side < 0 ? PortLaunchSpeed : StarboardLaunchSpeed;
            /// <summary>0..1: the stem pierces the air-water interface (0 airborne or buried under the sea); Submerge: m of sea above the bow deck.</summary>
            public double Pierce, Submerge;
            /// <summary>0..1: a crest slam at the stem, decaying over ~0.3 s (BowCoupling); Fade: 0..1 how far the bow wave is
            /// engaged (eases in as the entry wets, out as the hull lifts clear).</summary>
            public double Slam, Fade;
            public bool Wet, Ama;
            public BowEntry Entry;
            // A launch point on the curved pressure ridge, including the local sea.
            public V3 Lip(int side, double fraction, WaveModel waves, double time)
            {
                double aft = fraction * Entry.Run;
                double across = side * Entry.LipOffset(aft);
                var p = Bow - Fwd * aft + Right * across;
                double y = waves != null ? waves.HeightAt(p.x, p.z, time) : Bow.y;
                return new V3(p.x, y + Entry.RidgeElevation(aft, across), p.z);
            }

            // Vertical launch velocity from the pressure head. Saturate at high
            // speed so the attached spray does not grow into a wall.
            public double ThrowSpeed(int side) => Math.Min(Hyp(BowSurge, EntryDown), Math.Sqrt(2 * 9.81 * Entry.Height(side)));
            public double Breaking(int side) => Entry.Width > 0 ? Smooth(0.06, 0.46, Entry.Height(side) / Entry.Width) : 0;
        }

        // Local, quasi-steady pressure wave. Distances in metres, velocities in m/s.
        // Match the waterplane breadth at 12% of wet length, then let the
        // shoulder diverge from the hull. Keep CrestOffset in sync with FoilLabBow.hlsl.
        public struct BowEntry
        {
            public double Run, Beam, Spread, Width, Port, Starboard, Station, Flow, SideBias;
            // A section moving forward sweeps A*U. Downward entry sweeps a triangular
            // waterplane from the stem to the measured station. Flow is m³/s, both sides.
            public double SideFlow(int side) => 0.5 * Flow * (side < 0 ? 1 - SideBias : 1 + SideBias);
            public double CrestOffset(double aft) => Run <= 0 ? 0 : Beam * (1 - Math.Exp(-4 * aft / Run))
                + Spread * Math.Pow(Math.Max(0, aft - Station), 2) / Math.Max(1e-5, aft);
            public double Height(int side) => side < 0 ? Port : Starboard;

            // Keep these terms in sync with FoilLabBow.hlsl, shared by custom and HDRP Water.
            double RoundedCrest(double aft)
            {
                double stemHalfWidth = Math.Min(0.5 * Width, 0.08 * Run);
                double blend = SimMath.Clamp(0.5 + 0.5 * aft / stemHalfWidth, 0, 1);
                return CrestOffset(Math.Max(aft - stemHalfWidth, 0) + stemHalfWidth * blend * blend);
            }

            internal double LipOffset(double aft)
            {
                if (Run <= 0 || Width <= 0 || aft <= 0) return 0;
                double radius = RoundedCrest(aft);
                return Math.Sqrt(Math.Max(0, radius * radius - 0.01 * Width * Width));
            }

            internal double RidgeElevation(double aft, double across)
            {
                if (Run <= 0 || Width <= 0 || aft <= -Width || aft >= Run ||
                    Math.Abs(across) > Beam + Spread * Run + 3.5 * Width) return 0;
                double radius = Math.Sqrt(across * across + 0.01 * Width * Width);
                double peak = Port + (Starboard - Port) * (0.5 + 0.5 * across / radius);
                double env = Smooth(-Width, 0.16 * Run, aft) * (1 - Smooth(0.16 * Run, Run, aft));
                double q = (radius - RoundedCrest(aft)) / Width;
                return peak * env * (2 * Math.Exp(-q * q) - Math.Exp(-0.25 * q * q));
            }

            public static BowEntry From(HullEmitter hull, double wetLength, double gain)
            {
                if (!hull.Wet || (hull.BowSurge <= 0 && hull.EntryDown <= 0) || hull.EntryDepth <= 0 || wetLength < 0.1 || gain <= 0) return default;
                double u = Math.Max(0, hull.BowSurge), beam = hull.HalfBeam;
                double run = Math.Min(0.68 * wetLength, 0.22 * wetLength + 0.55 * u * u / 9.81);
                double x = 0.12 * wetLength;
                double breadth = hull.EntryHalfBeam;
                double slope = breadth / x;
                double fr = u / Math.Sqrt(9.81 * wetLength);
                double spread = SimMath.Clamp(0.16 / Math.Max(0.3, fr), 0.12, 0.37);
                double width = Math.Min(0.17 * wetLength, 0.085 + 0.32 * beam + 0.028 * run);
                // Fraction of stagnation head recovered at the shoulder. Limit steepness
                // once the crest breaks and unload continuously as the entry dries.
                double incidence = slope / Math.Sqrt(1 + slope * slope);
                double flow = u * hull.EntryArea + hull.EntryDown * breadth * x;
                // Linear gravity-wave estimate Q = 2*x*c*eta. Limit the crest by
                // both available velocity head and water supplied at this station.
                double c = Math.Sqrt(9.81 * Math.Max(width, hull.EntryDepth));
                double supply = flow / (2 * x * c);
                double head = (u * u * (0.06 + 0.52 * incidence) + hull.EntryDown * hull.EntryDown) / 19.62;
                head = Math.Min(head, supply);
                double limit = Math.Min(0.62 * width, 0.95 * hull.EntryDepth);
                double height = gain * limit * (1 - Math.Exp(-head / limit)) * Smooth(0.25, 1, Math.Max(u, hull.EntryDown));
                double bias = 0.65 * Math.Tanh(hull.BowSway / Math.Max(0.1, u * (0.18 + slope)));
                return new BowEntry {
                    Station = x, Flow = flow, SideBias = bias, Run = run, Beam = breadth / (1 - Math.Exp(-4 * x / run)), Spread = spread, Width = width,
                    Port = height * (1 - bias), Starboard = height * (1 + bias)
                };
            }
        }
        public readonly HullFx[] Hulls = new HullFx[FoilSim.MaxHullEmitters];
        /// <summary>Waterline coupling of each hull's bow wave: eased lift-out and crest slams.</summary>
        public readonly BowCoupling Coupling = new BowCoupling(FoilSim.MaxHullEmitters);
        public int HullFxCount;

        /// <summary>Wake-particle emitter snapshot of one hull/ama, web frame, refreshed at the end of every Update
        /// (whether or not WakeOn: particles may replace the field, not only supplement it). Presentation only: nothing
        /// here feeds the sim, the wake field or the existing spray/trails. Every value is continuous in speed and
        /// immersion: there is no hard speed gate in the snapshot; a dry or slow hull simply carries near-zero
        /// Strength/Pierce/film/breaking, and the consumer scales its emission rate by them. Positions sit on the local
        /// sea (LipPort/LipStarboard on the bow ridge at WakeLipFraction of the entry run, the whisker spray's middle
        /// sample; beside the stem at HalfBeam while no entry is engaged). Velocities are finite differences of the
        /// drawn positions at the render clock (SeaTime), so they include heave/pitch/roll and the waterline slide;
        /// on the first frame, after a reset, or on an implausible jump they fall back to the boat's horizontal
        /// velocity. FilmFlow is m³/s of sheet flow per side (PartitionBowFlow), FilmSpeed its launch speed m/s,
        /// Breaking 0..1 crest steepness per side, Pierce/Slam/Fade as in HullFx.</summary>
        public struct WakeHullEmitter
        {
            public int HullIndex;
            public bool Wet, Ama;
            public V3 Bow, Stern, LipPort, LipStarboard, Fwd, Right;
            public V3 BowVelocity, SternVelocity, LipPortVelocity, LipStarboardVelocity;
            public double Strength, Pierce, Slam, Fade, Submerge, Immersion, Speed, HalfBeam, Length;
            public double PortFilmFlow, StarboardFilmFlow, PortFilmSpeed, StarboardFilmSpeed;
            public double PortBreaking, StarboardBreaking;
            public V3 Lip(int side) => side < 0 ? LipPort : LipStarboard;
            public V3 LipVelocity(int side) => side < 0 ? LipPortVelocity : LipStarboardVelocity;
            public double FilmFlow(int side) => side < 0 ? PortFilmFlow : StarboardFilmFlow;
            public double FilmSpeed(int side) => side < 0 ? PortFilmSpeed : StarboardFilmSpeed;
            public double Breaking(int side) => side < 0 ? PortBreaking : StarboardBreaking;
        }

        /// <summary>One appendage piercing the surface (foil strut or rudder, the private _pierce list), web frame:
        /// Position on the sea, Velocity as in WakeHullEmitter (matched across frames by Key, the same stable key the
        /// foam trails and spray use), Strength 0..1 continuous in speed (rudders scaled 0.6, as the contacts are),
        /// Side -1 port / +1 starboard, LateralDistance m from the centreline.</summary>
        public struct WakePierceEmitter
        {
            public int Key, Side;
            public bool Rudder;
            public V3 Position, Velocity;
            public double Strength, LateralDistance;
        }

        /// <summary>Fraction of the bow entry run the snapshot's lip points sit at (the whisker spray's middle sample).</summary>
        public const double WakeLipFraction = 0.16;
        public readonly WakeHullEmitter[] WakeHullEmitters = new WakeHullEmitter[FoilSim.MaxHullEmitters];
        public int WakeHullEmitterCount;
        public readonly WakePierceEmitter[] WakePierceEmitters = new WakePierceEmitter[32];
        public int WakePierceEmitterCount;
        /// <summary>Render-clock time (SeaTime) the emitter snapshot was taken at, and the interval since the previous
        /// snapshot (0 on the first frame or after a reset): the consumer's emission dt, independent of the sim Dt.</summary>
        public double WakeEmitterTime, WakeEmitterDt;
        readonly WakePierceEmitter[] _prevWakePierces = new WakePierceEmitter[32];
        int _prevWakeHullCount, _prevWakePierceCount;
        double _wakeSnapT;
        bool _wakeSnapValid;

        /// <summary>The wake field's wave speed this frame (m/s) matched to the boat so its V opens at Kelvin's 19.5° (c = U sin
        /// 19.47° = U / 3) instead of the fixed-speed Mach cone that narrowed with speed; 0 leaves the field at its own speed.
        /// WakeFieldView clamps it to the scheme's stability limit.</summary>
        public double WakeWaveSpeed;
        /// <summary>Kelvin matching on (1) or the web build's fixed wave speed (0).</summary>
        public double KelvinMatch = 1;
        /// <summary>0..1: the stern foam trails follow the hulls' breaking power (WhiteWater) instead of speed alone. 0 (the web
        /// build's law) unless EnvironmentView sets it from the wave wake's whiteWater.</summary>
        public double WhiteWater;

        V3 _renderHullPosition;
        double _renderHullRoll, _renderHullHeading, _renderHullPitch;
        double[] _prevPose = new double[6], _curPose = new double[6];
        double _poseT = double.NaN, _prevPoseT = double.NaN, _lastRender = double.NaN;
        readonly V3[] _smBow = new V3[FoilSim.MaxHullEmitters], _smStern = new V3[FoilSim.MaxHullEmitters];
        readonly bool[] _smOk = new bool[FoilSim.MaxHullEmitters], _smOk2 = new bool[FoilSim.MaxHullEmitters];
        readonly double[] _smPierce = new double[FoilSim.MaxHullEmitters];

        void BuildHullFx(SimOutput o, WaveModel waves, V3 boatPos, double roll, double heading, double pitch, double t)
        {
            var fwd = new V3(BoatFwdX, 0, BoatFwdZ);
            var right = new V3(-BoatFwdZ, 0, BoatFwdX);
            int n = Math.Min(o.HullCount, Hulls.Length);
            // Pose at the render instant, the same lerp the drawn hull uses (SimRunner.GetInterpolatedPose), not the raw last step.
            if (o.T != _poseT) { (_prevPose, _curPose) = (_curPose, _prevPose); _prevPoseT = _poseT; _curPose[0] = o.Px; _curPose[1] = o.Ride; _curPose[2] = o.Pz; _curPose[3] = o.Roll; _curPose[4] = o.Heading; _curPose[5] = o.Pitch; _poseT = o.T; }
            double stepLen = _poseT - _prevPoseT;
            double al = stepLen > 1e-9 && !double.IsNaN(_prevPoseT) ? SimMath.Clamp(1 + (t - _poseT) / stepLen, 0, 1) : 1;
            var pp = double.IsNaN(_prevPoseT) ? _curPose : _prevPose;
            double ipx = pp[0] + (_curPose[0] - pp[0]) * al, ipr = pp[1] + (_curPose[1] - pp[1]) * al, ipz = pp[2] + (_curPose[2] - pp[2]) * al;
            double iroll = pp[3] + (_curPose[3] - pp[3]) * al, ihead = pp[4] + (_curPose[4] - pp[4]) * al, ipitch = pp[5] + (_curPose[5] - pp[5]) * al;
            boatPos = new V3(ipx, ipr, ipz); roll = iroll; heading = ihead; pitch = ipitch;
            _renderHullPosition = boatPos;
            _renderHullRoll = roll; _renderHullHeading = heading; _renderHullPitch = pitch;
            var f0 = Rotate(new V3(1, 0, 0), roll, heading, pitch);
            double fl0 = SimMath.Hypot(f0.x, f0.z);
            if (fl0 > 1e-3) { fwd = new V3(f0.x / fl0, 0, f0.z / fl0); right = new V3(-fwd.z, 0, fwd.x); }
            // Frame-rate independent smoothing of the waterline slide only (k = 22 /s: ~45 ms, no visible trail).
            double dtR = double.IsNaN(_lastRender) ? 0 : SimMath.Clamp(t - _lastRender, 0, 0.1);
            _lastRender = t;
            double blend = 1 - Math.Exp(-22 * dtR);
            for (int i = 0; i < n; i++)
            {
                var s = o.Hulls[i];
                var bl = s.BowLocal; var sl = s.SternLocal;
                if (s.Wet && waves != null && _evSim != null)
                {   // continuous waterline: secant on (sea - keel) along the keel line at the live pose and sea time
                    double lenK = s.Length / Math.Max(0.1, _evSim.Boat.Hull.Length), yOff = bl.y - _evSim.KeelProfileY(bl.x / lenK);
                    double h = 0.1 * s.Length, x0 = bl.x - h, x1 = bl.x + h;
                    double d0 = Depth(x0), d1 = Depth(x1);
                    if (d0 > 0.003 && d1 < 0.003)
                    {
                        for (int it = 0; it < 3; it++)
                        {
                            double xm = x0 + (x1 - x0) * (d0 - 0.003) / (d0 - d1), dm = Depth(xm);
                            if (dm > 0.003) { x0 = xm; d0 = dm; } else { x1 = xm; d1 = dm; }
                        }
                        bl = new V3(0.5 * (x0 + x1), _evSim.KeelProfileY(0.5 * (x0 + x1) / lenK) + yOff, bl.z);
                    }
                    double Depth(double x)
                    {
                        var w = Rotate(new V3(x, _evSim.KeelProfileY(x / lenK) + yOff, bl.z), roll, heading, pitch) + boatPos;
                        return waves.HeightAt(w.x, w.z, t) - w.y;
                    }
                }
                if (s.Wet && _smOk[i]) { bl = new V3(_smBow[i].x + (bl.x - _smBow[i].x) * blend, _smBow[i].y + (bl.y - _smBow[i].y) * blend, bl.z); sl = new V3(_smStern[i].x + (sl.x - _smStern[i].x) * blend, _smStern[i].y + (sl.y - _smStern[i].y) * blend, sl.z); }
                _smBow[i] = bl; _smStern[i] = sl; _smOk[i] = s.Wet;
                var b = Rotate(bl, roll, heading, pitch) + boatPos;
                var a = Rotate(sl, roll, heading, pitch) + boatPos;
                // Air-water pierce at the stem: 1 between keel and deck, ramps to 0 over 0.2 m as the sea climbs past the deck.
                double pierce = 0, sub = 0;
                if (s.Wet && waves != null && _evSim != null)
                {
                    var hl = _evSim.Boat.Hull;
                    double lenK2 = s.Length / Math.Max(0.1, hl.Length), uu = SimMath.Clamp(bl.x / Math.Max(0.1, hl.HalfLength * lenK2), -1, 1);
                    double yOff2 = bl.y - _evSim.KeelProfileY(bl.x / lenK2);
                    var deck = Rotate(new V3(bl.x, (s.Ama ? Math.Min(hl.Depth, Math.Max(0.12, 2.2 * s.HalfBeam)) : hl.Depth) * (1 + 0.25 * uu * uu) + yOff2, bl.z), roll, heading, pitch) + boatPos;
                    double wy = waves.HeightAt(b.x, b.z, t);
                    sub = Math.Max(0, wy - deck.y);
                    // At the interpolated first wet point the keel is almost exactly at sea
                    // level by definition. Measure engagement at the actual entry section.
                    pierce = Smooth(0, 0.04, s.EntryDepth) * (1 - Smooth(0, 0.15, wy - deck.y));
                }
                if (_smOk2[i]) pierce = _smPierce[i] + (pierce - _smPierce[i]) * blend;
                _smPierce[i] = pierce; _smOk2[i] = s.Wet;
                if (waves != null) { b = new V3(b.x, waves.HeightAt(b.x, b.z, t), b.z); a = new V3(a.x, waves.HeightAt(a.x, a.z, t), a.z); }
                var entry = BowEntry.From(s, Hyp(b.x - a.x, b.z - a.z), BowWaveGain);
                double fr = s.HullSpeed > 0 ? SimMath.Clamp(s.Speed / s.HullSpeed, 0, 1) : 0;
                double strength = s.Wet ? SimMath.Clamp(s.Immersion * 6, 0, 1) * fr * Smooth(0.3, 1.2, s.Speed) : 0;
                // Let detached waves decay in the field. Never move old contact along with a dry hull.
                double availableFlow = entry.Flow;
                var blDraw = bl;
                Coupling.Step(i, s, o.T, dtR, Smooth(0.35, 1.75, s.EntryDown), ref entry, ref strength, ref blDraw, ref pierce);
                entry.Flow = availableFlow;
                if (!s.Wet || !(s.Immersion > 0))
                {
                    entry = default;
                    strength = pierce = 0;
                }
                double sectionArea = 0;
                if (s.Wet)
                    for (int k = 0, first = i * FoilSim.SectionCount; k < FoilSim.SectionCount; k++)
                        sectionArea = Math.Max(sectionArea, o.HullSections[first + k].Area);
                Hulls[i] = new HullFx
                {
                    ShoulderBeam = s.ShoulderBeam, MidBeam = s.MidBeam, ExitBeam = s.ExitBeam,
                    Entry = entry, Bow = b, Stern = a, Fwd = fwd, Right = right, Immersion = s.Immersion, Speed = s.Speed, HullSpeed = s.HullSpeed,
                    HalfBeam = s.HalfBeam, Sharpness = s.Sharpness, Length = s.Length, Strength = strength, Wet = s.Wet, Ama = s.Ama,
                    EntryDepth = s.EntryDepth, EntryHalfBeam = s.EntryHalfBeam, BowSurge = s.BowSurge, EntryDown = s.EntryDown,
                    Pierce = pierce, Submerge = sub, Slam = s.Wet ? Coupling.Slam(i) : 0, Fade = s.Wet ? Coupling.Fade(i) : 0,
                    SectionArea = sectionArea,
                };
            }
            HullFxCount = n;
            // Kelvin-matched wave speed from the fastest wet hull, eased so the field never jumps
            double u = 0;
            for (int i = 0; i < n; i++) if (Hulls[i].Wet && Hulls[i].Speed > u) u = Hulls[i].Speed;
            double target = KelvinMatch > 0 && u > 0.5 ? Math.Max(1.0, u / 3) : 0;
            if (target <= 0) WakeWaveSpeed = 0;
            else WakeWaveSpeed = WakeWaveSpeed <= 0 ? target : WakeWaveSpeed + (target - WakeWaveSpeed) * (1 - Math.Exp(-Dt / 0.6));
        }

        // Wake-particle snapshot (see WakeHullEmitter): a read-only copy of this frame's Hulls/_pierce plus point
        // velocities. Runs after PartitionBowFlow so film flow and the retained crest heights are final. No speed
        // gate and no WakeOn gate: dry/slow hulls are reported with their (near-zero) continuous strengths.
        void BuildWakeEmitters(SimOutput o, WaveModel waves)
        {
            double dtSnap = SeaTime - _wakeSnapT;
            bool hasPrev = _wakeSnapValid && !Reset;
            bool canDiff = hasPrev && dtSnap > 1e-6 && dtSnap <= 0.25;
            WakeEmitterTime = SeaTime;
            WakeEmitterDt = hasPrev ? SimMath.Clamp(dtSnap, 0, 0.25) : 0;
            // fallback point velocity: the boat's horizontal velocity (u along the heading, w to starboard)
            var boatVel = new V3(BoatFwdX * o.U - BoatFwdZ * o.W, 0, BoatFwdZ * o.U + BoatFwdX * o.W);
            int n = Math.Min(HullFxCount, WakeHullEmitters.Length);
            for (int h = 0; h < n; h++)
            {
                var e = Hulls[h];
                var prev = WakeHullEmitters[h];   // last frame's entry for this hull slot, read before overwriting
                bool prevOk = hasPrev && h < _prevWakeHullCount;
                bool lipOk = e.Entry.Run > 0 && e.Entry.Width > 0;
                var lipP = lipOk ? e.Lip(-1, WakeLipFraction, waves, SeaTime) : e.Bow - e.Right * e.HalfBeam;
                var lipS = lipOk ? e.Lip(1, WakeLipFraction, waves, SeaTime) : e.Bow + e.Right * e.HalfBeam;
                WakeHullEmitters[h] = new WakeHullEmitter
                {
                    HullIndex = h, Wet = e.Wet, Ama = e.Ama,
                    Bow = e.Bow, Stern = e.Stern, LipPort = lipP, LipStarboard = lipS, Fwd = e.Fwd, Right = e.Right,
                    BowVelocity = EmitterVelocity(e.Bow, prev.Bow, prev.BowVelocity, prevOk, canDiff, dtSnap, boatVel),
                    SternVelocity = EmitterVelocity(e.Stern, prev.Stern, prev.SternVelocity, prevOk, canDiff, dtSnap, boatVel),
                    LipPortVelocity = EmitterVelocity(lipP, prev.LipPort, prev.LipPortVelocity, prevOk, canDiff, dtSnap, boatVel),
                    LipStarboardVelocity = EmitterVelocity(lipS, prev.LipStarboard, prev.LipStarboardVelocity, prevOk, canDiff, dtSnap, boatVel),
                    Strength = e.Strength, Pierce = e.Pierce, Slam = e.Slam, Fade = e.Fade, Submerge = e.Submerge,
                    Immersion = e.Immersion, Speed = e.Speed, HalfBeam = e.HalfBeam, Length = e.Length,
                    PortFilmFlow = e.PortFilm, StarboardFilmFlow = e.StarboardFilm,
                    PortFilmSpeed = e.PortLaunchSpeed, StarboardFilmSpeed = e.StarboardLaunchSpeed,
                    PortBreaking = e.Breaking(-1), StarboardBreaking = e.Breaking(1),
                };
            }
            WakeHullEmitterCount = n;
            _prevWakeHullCount = n;
            // piercings: copy last frame's out first, since velocities match by Key across the overwrite
            _prevWakePierceCount = Math.Min(WakePierceEmitterCount, _prevWakePierces.Length);
            for (int i = 0; i < _prevWakePierceCount; i++) _prevWakePierces[i] = WakePierceEmitters[i];
            int m = Math.Min(_pierce.Count, WakePierceEmitters.Length);
            for (int i = 0; i < m; i++)
            {
                var p = _pierce[i];
                int key = KeyOfPierce(p);
                V3 prevPos = default, prevVel = default; bool prevOk = false;
                if (hasPrev)
                    for (int j = 0; j < _prevWakePierceCount; j++)
                        if (_prevWakePierces[j].Key == key) { prevPos = _prevWakePierces[j].Position; prevVel = _prevWakePierces[j].Velocity; prevOk = true; break; }
                WakePierceEmitters[i] = new WakePierceEmitter
                {
                    Key = key, Side = p.side == 'S' ? 1 : -1, Rudder = p.station == 'R',
                    Position = p.pos, Strength = p.s, LateralDistance = p.lz,
                    Velocity = EmitterVelocity(p.pos, prevPos, prevVel, prevOk, canDiff, dtSnap, boatVel),
                };
            }
            WakePierceEmitterCount = m;
            _wakeSnapT = SeaTime;
            _wakeSnapValid = true;
        }

        // Finite difference of a drawn point; holds the previous velocity on a repeated render instant, and falls
        // back to the boat velocity with no previous point or on a jump no hull point can make (teleport, boat swap).
        static V3 EmitterVelocity(V3 pos, V3 prevPos, V3 prevVel, bool hasPrev, bool canDiff, double dtSnap, V3 fallback)
        {
            if (!hasPrev) return fallback;
            if (!canDiff) return prevVel;
            double vx = (pos.x - prevPos.x) / dtSnap, vy = (pos.y - prevPos.y) / dtSnap, vz = (pos.z - prevPos.z) / dtSnap;
            return vx * vx + vy * vy + vz * vz <= 1600 ? new V3(vx, vy, vz) : fallback;   // 40 m/s; also rejects NaN
        }

        void AddWakeSource(int key, double phase, double x, double z, double r, double push, double foam, double bub, double osc, bool transient = false)
        {
            if (WakeCount >= WakeSources.Length) return;
            WakeSources[WakeCount++] = new WakeSource { Id = key, Transient = transient, Phase = phase, X = x, Z = z, R = r, Push = push, Foam = foam, Bub = bub, Osc = osc };
        }

        void PartitionBowFlow(double dt, V3 camera)
        {
            BowIncomingFlow = BowFilmFlow = BowDropletFlow = BowRetainedFlow = BowIncomingPower = 0;
            for (int h = 0; h < HullFxCount; h++)
            {
                var e = Hulls[h];
                if (!e.Wet || e.Entry.Flow <= 0) continue;

                double impact = Math.Max(e.Slam, Smooth(0.15, 1.65, e.EntryDown));
                double detail = 1 - Smooth(16, 45, Hyp(e.Bow.x - camera.x, e.Bow.z - camera.z));
                double incomingSpeed = Hyp(e.BowSurge, e.EntryDown);
                BowIncomingPower += 0.5 * 1000 * e.Entry.Flow * incomingSpeed * incomingSpeed;
                for (int side = -1; side <= 1; side += 2)
                {
                    double incoming = e.Entry.SideFlow(side);
                    double breaking = e.Breaking(side) * e.Pierce;
                    double speed = e.ThrowSpeed(side);
                    double film = BowFilmEnabled && !CamUnder && speed > 0.25
                        ? Math.Min(0.55 * incoming * breaking, 0.8 * e.Entry.Width * 0.32 * e.Entry.Run * speed) : 0;
                    double droplets = 0;
                    // Whisker spray tears off the thin sheet climbing the stem, so a fine entry throws it at speed even
                    // when its shoulder crest is too low to break. It launches from the stem's incoming flow, not from
                    // the shoulder crest height, and stays inside that flow's energy budget.
                    double tear = Math.Max(breaking, 0.5 * e.Pierce * Smooth(1.5, 5, incomingSpeed));
                    double dropletSpeed = Math.Max(speed, Math.Min(incomingSpeed, 0.75 * incomingSpeed * (1 + 0.5 * impact)));
                    if (Spray != null && !CamUnder && dt > 0 && dropletSpeed > 0 && tear > 0 && BowSprayGain > 0)
                    {
                        double requested = (incoming - film) * tear
                            * Math.Min(0.20, BowSprayGain * (0.025 + 0.075 * impact)) * (0.25 + 0.75 * detail);
                        int key = (2 << 24) | (h << 1) | (side > 0 ? 1 : 0);
                        // Parcel size follows the pre-gain flow: BowParcelFor(requested) would shrink the beads
                        // as the gain thins the volume, holding the bead count near its cap and defeating the
                        // gain (0.15 in splash-particle mode must mean fewer beads, not smaller ones).
                        float parcel = FoilSpray.BowParcelFor(requested / Math.Min(1.0, BowSprayGain));
                        droplets = Spray.BowWhisker(key, e.Lip(side, 0.045, _evWaves, SeaTime),
                            e.Lip(side, 0.16, _evWaves, SeaTime), e.Lip(side, 0.34, _evWaves, SeaTime),
                            e.Right * side, requested * dt, dropletSpeed, impact, detail, parcel) / dt;
                    }

                    double retained = incoming - film - droplets;
                    double height = Math.Min(e.Entry.Height(side) * retained / incoming,
                        retained / (e.Entry.Station * Math.Sqrt(9.81 * Math.Max(e.Entry.Width, e.EntryDepth))));
                    if (side < 0)
                    {
                        e.PortFilm = film;
                        e.PortLaunchSpeed = speed;
                        e.Entry.Port = height;
                    }
                    else
                    {
                        e.StarboardFilm = film;
                        e.StarboardLaunchSpeed = speed;
                        e.Entry.Starboard = height;
                    }
                    BowIncomingFlow += incoming;
                    BowFilmFlow += film;
                    BowDropletFlow += droplets;
                    BowRetainedFlow += retained;
                }
                Hulls[h] = e;
            }
        }

        static int KeyOfPierce(Pierce p) => (1 << 24) | ((p.side == 'S' ? 1 : 0) << 23) | ((p.station == 'R' ? 1 : 0) << 22) | ((p.keyN & 0x3FFF) << 8) | (p.keyPlus & 0xFF);

        /// <summary>The web build's piercing id: 'p' + side + station + round(lz / 0.3), then a '+' per clash.</summary>
        static int PierceId(Span<char> id, Pierce p)
        {
            int n = 0;
            id[n++] = 'p'; id[n++] = p.side; id[n++] = p.station;
            n += WriteInt(id.Slice(n), p.keyN);
            for (int k = 0; k < p.keyPlus && n < id.Length; k++) id[n++] = '+';
            return n;
        }

        static int HullId(Span<char> id, int k) { id[0] = 'h'; return 1 + WriteInt(id.Slice(1), k); }

        static int WriteInt(Span<char> dst, int v)
        {
            if (v == 0) { dst[0] = '0'; return 1; }
            int n = 0, t = v;
            while (t > 0) { n++; t /= 10; }
            for (int i = n - 1; i >= 0; i--) { dst[i] = (char)('0' + v % 10); v /= 10; }
            return n;
        }

        void AddHullPoint(HullE e, double speed)
        {
            if (!e.set) return;
            double k = SimMath.Clamp(e.depth * 5, 0, 1) * SimMath.Clamp(speed / 3, 0.15, 1);
            _list.Add((e.pos.x, e.pos.z, 0.55 + e.depth * 2, 0.6 * k));
        }

        void AddHull(HullE bow, HullE stern, double speed)
        {
            AddHullPoint(bow, speed);
            AddHullPoint(stern, speed);
            // one wet point is both bow-most and stern-most: env.js pushes it twice, then pops one
            if (bow.set && stern.set && bow.pos.x == stern.pos.x && bow.pos.z == stern.pos.z && bow.depth == stern.depth) _list.RemoveAt(_list.Count - 1);
        }

        double _evT = double.NegativeInfinity;
        FoilSim _evSim; WaveModel _evWaves;   // this frame's, for the event spray inside FeedTrailsAndSpray

        /// <summary>FoilSim.Events (Realism) → spray: a slam throws a sheet off the bow, a hull re-entry splashes round the boat, a
        /// foil breaking the surface throws a plume on its side (its ventilation flash is drawn by the foam). Reads every event
        /// newer than the last one seen (the ring is shared with the camera; nothing here clears it). Allocates nothing.</summary>
        void SprayFromEvents(FoilSim sim, WaveModel waves, V3 fwd, double t)
        {
            var ev = sim != null ? sim.Events : null;
            if (ev == null) return;
            double half = sim.Boat != null && sim.Boat.Hull != null ? 0.5 * sim.Boat.Hull.Length : 3;
            var stb = new V3(-fwd.z, 0, fwd.x);
            double newest = _evT;
            for (int i = 0; i < ev.Count; i++)
            {
                var e = ev[i];
                if (e.T <= _evT) continue;
                if (e.T > newest) newest = e.T;
                switch (e.Kind)
                {
                    case SimEventKind.Slam:
                    case SimEventKind.Splash:
                    {
                        bool slam = e.Kind == SimEventKind.Slam;
                        // On reentry the same fixed step can report both a splash and a slam.
                        // Keep the slam profile for that impact.
                        bool pairedSlam = false;
                        if (!slam)
                            for (int j = i + 1; j < ev.Count && ev[j].T == e.T; j++)
                                pairedSlam |= ev[j].Kind == SimEventKind.Slam;
                        if (pairedSlam) break;
                        double x = e.X, z = e.Z;
                        double strongest = 0;
                        int hitSection = -1;
                        double contactHalfBeam = 0;
                        // The event is boat-wide. Place its burst at the wet section with the
                        // strongest closing flow, which can be aft or on just one hull.
                        var output = sim.Out;
                        if (output.HullSections != null)
                            for (int j = 0; j < output.HullCount * FoilSim.SectionCount; j++)
                            {
                                var section = output.HullSections[j];
                                double strength = section.Area * (0.1 + Math.Max(0, section.Down));
                                if (strength <= strongest) continue;
                                strongest = strength;
                                contactHalfBeam = section.HalfBeam;
                                hitSection = j;
                            }
                        if (hitSection >= 0)
                        {
                            var hull = output.Hulls[hitSection / FoilSim.SectionCount];
                            double lenK = hull.Length / sim.Boat.Hull.Length;
                            double station = hitSection % FoilSim.SectionCount / (double)(FoilSim.SectionCount - 1) - 0.5;
                            double localX = hull.Length * station;
                            double offsetY = hull.SternLocal.y - sim.KeelProfileY(hull.SternLocal.x / lenK);
                            var local = new V3(localX, sim.KeelProfileY(localX / lenK) + offsetY, hull.CentreZ);
                            var world = _renderHullPosition + Rotate(local, _renderHullRoll, _renderHullHeading, _renderHullPitch);
                            x = world.x;
                            z = world.z;
                        }
                        else
                        {
                            // With contact telemetry available, a dry render pose should not
                            // respawn a burst at last tick's hull position.
                            if (output.HullCount > 0 && output.HullSections != null) break;
                            if (slam) { x += fwd.x * half * 0.7; z += fwd.z * half * 0.7; }
                        }
                        double y = waves != null ? waves.HeightAt(x, z, SeaTime) : 0;
                        double m = SimMath.Clamp(e.Magnitude, slam ? 0.5 : 0.3, slam ? 3 : 4);
                        double up = slam ? 1.15 + 0.9 * m : 0.8 + 0.6 * m;
                        double lateral = slam ? 1.0 + 0.65 * m : 0.75 + 0.55 * m;
                        // Truncation, not rounding: at gain 1 the count is the legacy count exactly.
                        if (EventSprayGain > 0) Spray.Burst(new V3(x, y, z), (int)((slam ? 26 : 22) * m * EventSprayGain), up, lateral, 0.65, atWaterline: true, contactHalfBeam: contactHalfBeam);
                        break;
                    }
                    case SimEventKind.FoilBreach:
                    {
                        double sd = e.Side == 1 ? 1 : e.Side == 0 ? -1 : 0;
                        double x = e.X + stb.x * sd * half * 0.35, z = e.Z + stb.z * sd * half * 0.35;
                        double y = waves != null ? waves.HeightAt(x, z, t) : 0;
                        double u = SimMath.Clamp(Math.Abs(e.Magnitude) / 10, 0.3, 2.5);
                        if (EventSprayGain > 0) Spray.Burst(new V3(x, y, z), (int)(45 * u * EventSprayGain), 1.6 + 1.4 * u, 1.0 + 0.8 * u, 0.7);
                        break;
                    }
                }
            }
            _evT = newest;
        }

        /// <summary>The web build's water grid (env.js waterGeo): vertex coordinate per index, and the spacing at it.</summary>
        public static void GridAxis(bool low, double extent, out double[] coord, out double[] spacing)
            => GridAxis(low ? 0.18 : 0.25, low ? 24 : 48, low ? 90 : 191, extent, out coord, out spacing);

        /// <summary>The HDRP build's water grid: 0.25 m cells out to 28 m from the camera, so the boat in a chase view sits on mesh
        /// fine enough to carry the shortest ridden wave (1.5 m) and the drawn waterline stays within the 2 cm sync; then cells
        /// grow geometrically by DenseGrowth per cell (≈ 2.5 m at 150 m, 10 m at 650 m, 40 m at 2.6 km) to the extent. The
        /// shader keeps a wave while the cells are under ~λ/4.5, so the wind chop carries to a few hundred metres and the
        /// Ocean's dominant waves and swell to the horizon (the web grid's quartic stretch flattened everything past ~50 m).
        /// About 1180 vertices per axis at a 20 km extent with DenseGrowth; GrowthFor gives the lighter quality tiers (the fine
        /// core, and so the 2 cm sync under the boat, is the same in every tier).</summary>
        public static void GridAxisDense(double extent, out double[] coord, out double[] spacing) => GridAxisDense(extent, DenseGrowth, out coord, out spacing);

        public static void GridAxisDense(double extent, double growth, out double[] coord, out double[] spacing)
        {
            const double H0 = 0.25; const int I0 = 112;
            double r = Math.Max(1.001, growth), x = H0 * I0, h = H0;
            int half = I0;
            while (x < extent && half < 4000) { h *= r; x += h; half++; }
            var X = new double[half + 1];
            h = H0;
            for (int i = 1; i <= half; i++) { if (i > I0) h *= r; X[i] = X[i - 1] + h; }
            if (half > I0) X[half] = Math.Min(X[half], extent);   // land the last ring on the extent
            Mirror(X, half, out coord, out spacing);
        }

        /// <summary>Cell-to-cell growth of the dense grid past its fine core (the Ultra tier).</summary>
        public const double DenseGrowth = 1.015;

        /// <summary>Water mesh quality ladder at a 20 km extent: Ultra 1.39 M vertices (2.1 m cells at 150 m, 9.5 m at 650 m),
        /// High 0.83 M (2.9 m, 14 m), Medium 0.56 M (3.9 m, 19 m), SteamDeck 0.36 M (5.7 m, 28 m).</summary>
        public static double GrowthFor(int tier) => tier <= 0 ? DenseGrowth : tier == 1 ? 1.022 : tier == 2 ? 1.03 : 1.045;

        static void Mirror(double[] X, int HALF, out double[] coord, out double[] spacing)
        {
            int n = HALF * 2 + 1;
            coord = new double[n]; spacing = new double[n];
            for (int i = -HALF; i <= HALF; i++)
            {
                int a = Math.Abs(i);
                coord[i + HALF] = Math.Sign(i) * X[a];
                double s1 = a < HALF ? X[a + 1] - X[a] : X[a] - X[a - 1];
                double s0 = a > 0 ? X[a] - X[a - 1] : s1;
                spacing[i + HALF] = Math.Max(s0, s1);
            }
        }

        static void GridAxis(double H0, int I0, int HALF, double extent, out double[] coord, out double[] spacing)
        {
            double A = (extent - H0 * HALF) / Math.Pow(HALF - I0, 4);
            var X = new double[HALF + 1];
            for (int i = 0; i <= HALF; i++) X[i] = H0 * i + (i > I0 ? A * Math.Pow(i - I0, 4) : 0);
            int n = HALF * 2 + 1;
            coord = new double[n]; spacing = new double[n];
            for (int i = -HALF; i <= HALF; i++)
            {
                int a = Math.Abs(i);
                coord[i + HALF] = Math.Sign(i) * X[a];
                double s1 = a < HALF ? X[a + 1] - X[a] : X[a] - X[a - 1];
                double s0 = a > 0 ? X[a] - X[a - 1] : s1;
                spacing[i + HALF] = Math.Max(s0, s1);
            }
        }
    }
}
