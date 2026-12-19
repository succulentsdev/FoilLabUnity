// FoilSim.cs — fixed-step rigid-body force model (physics.js createSim), ported expression for expression.
// Level frame: x = boat heading (horizontal), y = up, z = starboard (horizontal). Boat attitude R = Rz(pitch)·Rx(roll).
// World: heading ψ maps local +x to (cosψ, 0, −sinψ) and +z to (sinψ, 0, cosψ) in the web build's right-handed world;
// SimToUnity converts to Unity's left-handed scene once per frame. Nothing here touches UnityEngine.
//
// JS → C# notes: `x ?? d` and `x || d` keep their exact semantics (nullable fields, SimMath.OrElse); state that JS keeps
// across reset() (rollI, the wind field, shiftNow, the previous step's out.flight / out.ride, the cant array cgBoat reads)
// is kept the same way, so a reset run matches the web build step for step. The step allocates nothing.
using System;
using System.Collections.Generic;
using static FoilLab.Sim.SimMath;

namespace FoilLab.Sim
{
    public sealed partial class FoilSim
    {
        public const int Hz = 120;   // constants.SIM.hz

        public BoatParams Boat { get; private set; }
        public readonly SimControls Ctl;
        public readonly SimState St = new SimState();
        public readonly SimOutput Out = new SimOutput();
        public IWaveField Waves { get; private set; }
        /// <summary>Legacy (default): the web build's model, bit-identical. Realism: see FoilSim.Realism.cs. Takes effect at once.</summary>
        public PhysicsModel Model { get; set; }

        /// <summary>Weather coupling (squall gust fronts, cumulus downdraughts): a factor on the true wind speed and a veer
        /// (radians, + clockwise looking down) for the next steps, written by the presentation's weather driver. Applied under
        /// <see cref="PhysicsModel.Realism"/> only, so Legacy keeps the web build's wind bit for bit. 1 and 0 change nothing.</summary>
        public double WeatherGust = 1.0, WeatherVeer = 0.0;
        /// <summary>Surface current (m/s, web world x / z: tide, river). The state's U / W are the boat's velocity through the
        /// water, so the hull and foil forces need no change; the current carries the position and adds to the apparent wind.
        /// Zero (the default) leaves every result bit for bit as before.</summary>
        public double CurrentX, CurrentZ;
        double _cu, _cw;   // the current in the heading frame (as U / W), this step
        public DirectCrewInput DirectCrew;
        /// <summary>s: how fast the player's crew weight (DirectCrew) reaches the physics. The drawn crew and first person use DirectCrew itself, at once.</summary>
        public const double DirectCrewTau = 0.2;
        bool _rz;   // Model == Realism (or SmallCatRealistic) for the step in progress
        bool _lastCtlSmallCatRealistic;

        readonly List<FoilSegment> _segsMain = new List<FoilSegment>(32), _segsRud = new List<FoilSegment>(8);
        public IReadOnlyList<FoilSegment> MainSegments => _segsMain;
        public IReadOnlyList<FoilSegment> RudderSegments => _segsRud;

        bool _outValid;                // physics.js out starts empty: out.flight ?? 1 / ?? 0 read "undefined" before the first step
        Contact[] _contacts = Array.Empty<Contact>();

        // per-step frame (physics.js closures)
        double _cps0, _sps0, _originY, _cth, _sth, _cph, _sph, _ob;
        V3 _origin, _cgPos, _omega, _vCG, _F, _M;
        bool _hasWaves;
        double _liftVert, _liftMain, _liftRudder, _foilDrag, _drive, _sideF, _rakeRad, _lee, _fx, _fz;
        readonly double[] _liftSide = new double[2], _wetSide = new double[2];
        readonly bool[] _ventNow = new bool[2];
        // plain rudder blades: tiller hinge load (Rudder.TillerArm) and ventilation bookkeeping, per step
        double _hingeQ, _trailNum, _trailDen;
        readonly bool[] _rudWet = new bool[2]; readonly double[] _rudDepthN = new double[2];   // blade in the water; top depth / chord

        public FoilSim(string boatClass = "hobie", SimControls initial = null, IWaveField waves = null, ResetOptions reset = null)
        {
            Boat = BoatClasses.Create(boatClass);
            Ctl = initial != null ? initial.Clone() : new SimControls();
            Waves = waves;
            Reset(reset);
        }

        /// <summary>physics.setBoatClass for this sim. Call Reset() afterwards so the foils are rebuilt.</summary>
        public string SetBoatClass(string id) { Boat = BoatClasses.Create(id); return Boat.Id; }

        public void SetWaves(IWaveField w) { Waves = w; Waves?.SetPhysLength(0.6 * Boat.Hull.Length); }

        // ---------------------------------------------------------------- helpers bound to the boat
        double[] _zs = Array.Empty<double>();   // lateral buoyancy points, cached at Reset (the step allocates nothing)
        double[] HullZs() => Boat.Hull.SpringPointsZ ?? new[] { -Boat.Hull.CentreZ, Boat.Hull.CentreZ };
        double ZWeight(int iz, int n) => Boat.Hull.SpringWeightsZ != null ? Boat.Hull.SpringWeightsZ[iz] : 1.0 / n;
        /// <summary>The keel line's height in the boat frame at x (presentation re-solves the waterline against it).</summary>
        public double KeelProfileY(double x) => KeelY(x);
        double KeelY(double x)
        {
            double u = x / Boat.Hull.HalfLength;
            return (x >= 0 ? Boat.Hull.RockerBow : Boat.Hull.RockerStern) * u * u;
        }

        static readonly SailPolar SAIL_SOFT = SailPolar.Soft();

        static void SailCoeffs(double alpha, SailPolar P, out double CL, out double CD, out double luff)
        {
            double la = P.LuffAlpha;
            luff = Clamp((la - alpha) / la, 0, 1);
            double ap = P.AlphaPeak, cm = P.ClMax, cl;
            if (alpha <= 0) cl = 0.15 * Math.Sin(alpha * 3);
            else if (alpha < ap) cl = cm * Math.Sin((alpha / ap) * Math.PI / 2);
            else cl = cm - 0.50 * Clamp((alpha - ap) / (Math.PI / 2 - ap), 0, 1.3);
            double sep = Math.Max(0, alpha - (ap - 0.05)), ss = Math.Sin(sep);
            CD = P.Cd0 + P.KInduced * cl * cl + 1.15 * (ss * ss) + 0.06 * luff;
            CL = cl * (1 - 0.85 * luff);
        }

        /// <summary>Flight-rake schedule: once flying, ease from the sailor's rake toward RAKE_FLY.Min as she speeds up.</summary>
        public static double FlightRake(double baseRake, double flight, double speedKt)
        {
            var RF = RakeFlyParams.Default;
            if (!(flight >= 0.5) || baseRake <= RF.Min) return baseRake;
            double f = Clamp((speedKt - RF.FromKt) / RF.SpanKt, 0, 1);
            return baseRake + (RF.Min - baseRake) * f * f * (3 - 2 * f);
        }

        // ---------------------------------------------------------------- segments
        void AddSide(FoilDef f, int sign, int side, bool rudder, List<FoilSegment> into)
        {
            foreach (var g in Foils.SideSegments(f, sign))
                into.Add(new FoilSegment { A = g.A, B = g.B, Chord = g.Chord, Kind = g.Kind, Elevator = g.Elevator, Flap = g.Flap, Side = side, Rudder = rudder, Line = g.Line, Ar = g.Ar });
        }
        void Both(FoilDef g, bool rudder, List<FoilSegment> into)
        {
            into.Clear();
            if (g.Centre) AddSide(g, 1, 1, rudder, into);
            else { AddSide(g, -1, 0, rudder, into); AddSide(g, 1, 1, rudder, into); }
        }

        void BuildSegs()
        {
            var cf = Boat.Foil;
            var f = cf != null ? cf.Main : Foils.Get(Ctl.Foil);
            var rf = cf != null ? cf.Rudder : Foils.RudderFoil;
            Both(f, false, _segsMain);
            Both(rf, true, _segsRud);
            if (cf == null && Ctl.Foil == FoilType.N) _segsRud.RemoveAll(s => s.Elevator);   // stock rudders: no elevator
            var xAxis = new V3(1, 0, 0);
            foreach (var list in new[] { _segsMain, _segsRud })
                foreach (var s in list)
                {
                    var span = (s.B - s.A).Normalized;
                    var n = V3.Cross(span, xAxis).Normalized;   // perpendicular to span and chord (boat frame)
                    if (n.y < -1e-6 || (Math.Abs(n.y) < 1e-6 && n.z < 0)) n = n * -1;
                    s.N = n; s.Span = span; s.LenFull = (s.B - s.A).Length;
                    s.IsWing = s.Kind == FoilKind.Wing;
                    s.Flat = s.IsWing && n.y > 0.95;
                    s.A0 = s.A; s.B0 = s.B; s.N0 = s.N;
                    s.RollSgn = 0;
                }
            ComputeSegmentAddedMass();
            // helmsman scaling: yaw moment per rad of rudder per (m/s)² (about 60 % of each blade immersed)
            double cgx = Boat.Crew.CgBoatX, sumX = 0, sumK = 0; int nr = 0;
            foreach (var s in _segsRud) if (!s.Elevator) { sumX += Math.Abs(s.A.x - cgx); nr++; }
            St.RudX = nr > 0 ? sumX / nr : 2;
            foreach (var s in _segsRud) if (!s.Elevator) sumK += 0.6 * s.LenFull * s.Chord * Math.Abs(s.A.x - cgx);
            St.RudK = Math.Max(1e-3, 0.5 * RHO_WATER * Boat.Hydro.StrutSlope * sumK);
            // differential (aileron) flap: +1 on the inboard half of each board's wing, −1 on the outboard half
            for (int side = 0; side < 2; side++)
            {
                double zc = 0; int cnt = 0;
                foreach (var g in _segsMain) if (g.Side == side && g.Flap) { zc += Math.Abs(g.A.z + g.B.z) / 2; cnt++; }
                if (cnt == 0) continue;
                zc /= cnt;
                foreach (var g in _segsMain) if (g.Side == side && g.Flap) g.RollSgn = Math.Abs(g.A.z + g.B.z) / 2 < zc ? 1 : -1;
            }
        }

        // ---- class boards: retract up the case (AC50, IMOCA) or cant the arm about its pivot (AC75) ----
        static V3 CantPose(CantParams C, int side, double c, V3 p)
        {
            if (!C.Arms) return new V3(p.x, p.y + C.YOffset * c, p.z);
            double sg = side != 0 ? 1 : -1, a = sg * C.Raise * c, ca = Math.Cos(a), sa = Math.Sin(a);
            double dz = p.z - sg * C.PivotZ, dy = p.y - C.PivotY;
            return new V3(p.x, C.PivotY + dz * sa + dy * ca, sg * C.PivotZ + dz * ca - dy * sa);
        }

        /// <summary>Foil cant / board travel eases in and out at the stops (a trapezoid velocity profile over CantParams.Travel) instead of the
        /// linear ramp. Off by default so the three.js parity tests keep their linear ramp; the game turns it on.</summary>
        public bool EaseCant;

        /// <summary>The main and jib swing across the boat through a tack or gybe (eased, with the sail empty mid-swing and a load jolt when a
        /// gybing boom fetches up) instead of flipping side in one step. Off by default so the parity tests keep the one-step flip.</summary>
        public bool SmoothBoom;

        // ---- tack / gybe: the sails swing across through the centreline ----
        const double TackSwingSec = 0.9, GybeSwingSec = 0.6, JibSwingSec = 0.7, SlamGain = 0.4, SlamTau = 0.15;

        /// <summary>Carry the drawn main and jib angles (signed, + to the side the sail lies on) toward the wind's target. A normal trim follows it
        /// exactly; a flip of side (more than a sheeting angle across) swings eased over TackSwingSec / GybeSwingSec, and until the sail is across
        /// it is empty (fill 0 → 1). A gybing boom that fetches up adds a brief load jolt.</summary>
        // ---- bow immersion / slam / strut telemetry (drives the water deflection, spray and audio; read-only, no allocation) ----
        double _bowPrev = double.NaN, _bowEntry, _slam;
        void FillBowTelemetry(SimOutput o, double dt)
        {
            double flightK = 1 - o.Flight;
            if (!_rz) _wetLen = Boat.Hull.Length * flightK;
            if (dt > 0 && !double.IsNaN(_bowPrev))
            {
                double rate = (_bowImm - _bowPrev) / dt;
                _bowEntry += (rate - _bowEntry) * Clamp(dt / 0.06, 0, 1);   // 60 ms low-pass: the raw rate is noisy
            }
            else if (dt > 0) _bowEntry = 0;
            if (dt > 0)
            {
                _bowPrev = _bowImm;
                double spike = Clamp(_bowEntry / 1.5, 0, 1) * Clamp(Math.Abs(St.U) / 3.0, 0, 1) * flightK;
                _slam = Math.Max(_slam * Math.Exp(-dt / 0.3), spike);
            }
            o.HullWettedLength = _wetLen;
            o.BowVerticalEntrySpeed = Math.Max(_bowEntry, 0) * flightK;
            o.SlamIntensity = _slam;
            double strut = 0;
            foreach (var p in o.Piercings)
            {
                double l = Math.Max((p.Seg.A - p.Local).Length, (p.Seg.B - p.Local).Length);
                if (l > strut) strut = Math.Min(l, p.Seg.LenFull > 0 ? p.Seg.LenFull : l);
            }
            o.FoilStrutImmersion = strut;
            o.FoilStrutSpeed = strut > 0 ? Math.Abs(St.U) : 0;
            o.AirFlowX = -_fx; o.AirFlowZ = -_fz;
        }

        void SwingSails(double dt, double awaAbs, double mainTgt, double jibTgt, out double mainFill, out double jibFill, out bool slamNow)
        {
            var st = St; slamNow = false;
            if (!st.BoomInit) { st.Boom = mainTgt; st.JibBoom = jibTgt; st.BoomVel = st.JibBoomVel = 0; st.BoomInit = true; }
            bool gybe = awaAbs > 1.2;   // wind abaft the beam: the boom comes across hard
            st.SlamT += Math.Max(dt, 0);
            double was = st.Boom; bool wasSwing = st.MainSwing;
            mainFill = Swing(ref st.Boom, ref st.BoomVel, ref st.BoomSpan, ref st.MainSwing, mainTgt, dt, gybe ? GybeSwingSec : TackSwingSec);
            jibFill = Swing(ref st.JibBoom, ref st.JibBoomVel, ref st.JibSpan, ref st.JibSwing, jibTgt, dt, JibSwingSec);
            if (st.MainSwing && !wasSwing) st.Maneuver = gybe ? 2 : 1;
            if (wasSwing && !st.MainSwing)
            {
                if (st.BoomSpan > 1.0) { st.SlamT = 0; slamNow = true; }
                if (!st.JibSwing) st.Maneuver = 0;
            }
            else if (!st.MainSwing && !st.JibSwing) st.Maneuver = 0;
            if (st.SlamT < 1.0) mainFill *= 1 + SlamGain * Math.Exp(-st.SlamT / SlamTau);
        }

        static double Swing(ref double ang, ref double vel, ref double span, ref bool swinging, double tgt, double dt, double seconds)
        {
            if (!swinging)
            {
                if (tgt * ang < 0 && Math.Abs(tgt - ang) > 0.12) { swinging = true; span = Math.Abs(tgt - ang); vel = 0; }
                else { ang = tgt; vel = 0; return 1; }
            }
            Actuator.Ease(ref ang, ref vel, tgt, dt, seconds, span);
            if (Math.Abs(tgt - ang) < 1e-4) { swinging = false; ang = tgt; vel = 0; return 1; }
            double s = 1 - Math.Min(1, Math.Abs(tgt - ang) / Math.Max(span, 1e-6));
            return s * s * (3 - 2 * s);
        }

        // roller-furled jib: tack distance as a multiple of mast-to-CE (HobieSails' geometry), CE drop at full furl (fraction of CE height),
        // peak lift loss of a half-furled sail, roll diameter at full furl for a 3.2 m² jib (m), luff length per sqrt(area)
        const double JibTackK = 2.4, JibFurlCeDrop = 0.10, JibFurlShapeLoss = 0.25, JibRollDiam = 0.12, JibLuffK = 2.2;

        void UpdateCant(double dt)
        {
            var C = Boat.Foil?.Cant;
            if (C == null) return;
            double kt = St.U / KT;
            if (kt < C.DownKt) St.CantDisp = true; else if (kt > C.UpKt) St.CantDisp = false;
            // recovery: hull down and rolled well to windward (the raised arm / board is pulling her over) -> drop it too
            double hlC = -St.Ph * St.TackSide * R2D;
            if ((_outValid ? Out.Flight : 1) < 0.2 && hlC < -8) St.CantDisp = true;
            St.TackT += dt;
            int ww = St.TackSide > 0 ? 1 : 0; double rate = dt / C.Travel;
            for (int side = 0; side < 2; side++)
            {
                double tgt = Ctl.CantHold == CantHold.BothDown ? 0
                    : Ctl.CantHold == CantHold.WindwardUp ? (side == ww && St.TackT > C.BothDownT ? 1 : 0)
                    : side == ww && !St.CantDisp && St.TackT > C.BothDownT ? 1 : 0;
                if (EaseCant && dt > 0 && St.CantVel != null) { double cv = St.Cant[side], cvel = St.CantVel[side]; Actuator.Ease(ref cv, ref cvel, tgt, dt, C.Travel); St.Cant[side] = cv; St.CantVel[side] = cvel; }
                else St.Cant[side] = dt > 0 ? St.Cant[side] + Clamp(tgt - St.Cant[side], -rate, rate) : St.Cant[side];
            }
            foreach (var s in _segsMain)
            {
                if (C.FixedLines != null && Array.IndexOf(C.FixedLines, s.Line) >= 0) continue;   // centreline board halves stay down
                double c = St.Cant[s.Side];
                s.A = CantPose(C, s.Side, c, s.A0); s.B = CantPose(C, s.Side, c, s.B0);
                if (C.Arms)
                {
                    var piv = new V3(0, C.PivotY, (s.Side != 0 ? 1 : -1) * C.PivotZ);
                    var o = CantPose(C, s.Side, c, piv);
                    var q = CantPose(C, s.Side, c, s.N0 + piv);
                    s.N = q - o;
                }
            }
        }

        public void SyncSmallCatConfig() => SyncSmallCatConfigInternal(true);

        bool WantSmallCatRealistic() => Ctl.SmallCatRealistic || SmallCatBuoyancy.AlwaysRealistic(Boat.Id);

        void SyncSmallCatConfigInternal(bool rebuildHullIfDirty)
        {
            if (!SmallCatBuoyancy.IsSmallCat(Boat.Id)) return;
            bool ctlWanted = WantSmallCatRealistic();
            if (ctlWanted && !Boat.Realism.SmallCatRealistic)
            {
                SmallCatBuoyancy.ApplyTo(Boat, null, Ctl.CrewMassOverride);
            }
            else if (_lastCtlSmallCatRealistic && !ctlWanted)
            {
                Boat = BoatClasses.Create(Boat.Id);
                if (Ctl.CrewMassOverride.HasValue)
                    Boat.Mass.SetMassSplit(Boat.Mass.DryMass, Ctl.CrewMassOverride.Value);
            }
            _lastCtlSmallCatRealistic = ctlWanted;

            if (Ctl.CrewMassOverride.HasValue && Math.Abs(Ctl.CrewMassOverride.Value - Boat.Mass.Crew) > 1e-6)
                Boat.Mass.SetMassSplit(Boat.Mass.DryMass, Ctl.CrewMassOverride.Value);

            if (rebuildHullIfDirty && HullParamsDirty())
            {
                BuildMassModel();
                BuildHull();
            }
        }

        bool HullParamsDirty()
        {
            var R = Boat.Realism;
            double hb = R.HalfBeam ?? ((Boat.Hull.SpringPointsZ == null ? 2 : 1) == 2 ? 0.06 * Boat.Hull.Length : 0.45 * Boat.Hull.BeamOverall);
            double dm = R.DesignMass ?? double.NaN;
            bool dmDiff = double.IsNaN(dm) != double.IsNaN(_hullBuiltDesignMass) || (!double.IsNaN(dm) && Math.Abs(dm - _hullBuiltDesignMass) > 1e-6);
            return R.SmallCatRealistic != _hullBuiltSmallCat
                || Math.Abs(R.RestDraft - _hullBuiltRestDraft) > 1e-6
                || Math.Abs(hb - _hullBuiltHalfBeam) > 1e-6
                || dmDiff;
        }

        CrewPos CrewGeom()
        {
            if (DirectCrew.Active)
                return new CrewPos { x = DirectCrew.X, y = DirectCrew.Y, z = DirectCrew.Z, lever = DirectCrew.Lever };
            var cr = Boat.Crew;
            double lever = cr.Lever(Ctl.CrewMode) * (cr.AutoHike != null ? St.Hike : 1);
            int side = St.TackSide;   // +1: starboard is windward
            if (_rz)
            {   // heeling to windward, the crew come in off the wire / rail (reached through CrewTau, so they can be late)
                double ww = St.Ph * side * R2D, wk = Boat.Realism.CrewInDeg;
                lever *= Clamp(1 - (ww - wk) / 15, 0.15, 1);
            }
            double x = Lerp(cr.XMin, cr.XMax, (Ctl.CrewX + 1) / 2);
            // trapeze uses the hiking CG height on purpose (the lever is what changes)
            double y = (Ctl.CrewMode == CrewMode.Trapeze ? 0.75 : Ctl.CrewMode == CrewMode.Hike ? 0.75 : 0.85) + (Boat.Hull.TramY - 0.45);
            return new CrewPos { x = x, y = y, z = side * lever, lever = lever };
        }

        /// <summary>The ghost skipper's live weight (TwoUp): eased toward its target, written into Mass.Ghost / Total so the
        /// dry boat and the player's weight stay as they are (and anything that resets Mass.Ghost is put right here).</summary>
        void StepGhostMass(double dt)
        {
            var M = Boat.Mass; var st = St;
            double target = GhostSkipper.MassTarget(M.GhostMax, Ctl.TwoUp, st.GhostWindKt);
            st.GhostKg = dt > 0 ? st.GhostKg + (target - st.GhostKg) * (1 - Math.Exp(-dt / GhostSkipper.MassTau)) : target;
            M.Total += st.GhostKg - M.Ghost; M.Ghost = st.GhostKg;
        }

        /// <summary>The player's side (+1 starboard): where the ghost skipper sits.</summary>
        int GhostSide() => DirectCrew.Active && DirectCrew.Side != 0 ? DirectCrew.Side : St.TackSide;

        CrewPos GhostTarget()
        {
            int side = GhostSide();
            var mode = DirectCrew.Active ? DirectCrew.Mode : Ctl.CrewMode;
            double crewIn = _rz ? Boat.Realism.CrewInDeg : 90;
            return GhostSkipper.Target(Boat, side, mode, St.GhostTrap, St.Ph * side * R2D, crewIn, St.U, St.Th,
                St.GhostWindKt, St.TackSide, -St.Ph * St.TackSide * R2D);
        }

        V3 CgBoat()
        {
            double m = Boat.Mass.Total, mc = Boat.Mass.Crew;
            var C = Boat.Foil?.Cant;
            double ma = C != null && C.ArmMass != 0 ? C.ArmMass : 0;
            double mb = Boat.Mass.Boat - 2 * ma;
            var c = St.Crew;
            double x = mb * Boat.Crew.CgBoatX + mc * c.x, y = mb * Boat.Crew.CgBoatY + mc * c.y, z = mc * c.z;
            double mg = Boat.Mass.Ghost;
            if (mg > 0) { var g = St.Ghost; x += mg * g.x; y += mg * g.y; z += mg * g.z; }
            if (ma != 0)
                for (int side = 0; side < 2; side++)
                {
                    double sg = side != 0 ? 1 : -1;
                    var p = CantPose(C, side, St.Cant != null ? St.Cant[side] : 0, new V3(Boat.Foil.X, C.ArmCgY, sg * C.ArmCgZ));
                    x += ma * p.x; y += ma * p.y; z += ma * p.z;
                }
            return new V3(x / m, y / m, z / m);
        }

        // Heading for a TWA on the current (commanded) tack; with wind shifts the helmsman holds the TWA
        double PsiForTwa(double twa)
        {
            double b = St.TackCmd < 0 ? Math.PI - (twa - 90) * D2R : (twa - 90) * D2R;
            return b - (Ctl.Yaw != YawMode.Classic ? OrElse(St.ShiftNow, 0) : 0);
        }

        /// <summary>Tack / gybe hook: put the wind on the other side; the helm keeps the same TWA on the new tack.</summary>
        public void SetTackSide(int side)
        {
            int sd = side < 0 ? -1 : 1;
            St.TackCmd = sd;
            if (Ctl.Yaw == YawMode.Classic || Ctl.Helm == HelmMode.Rudder)
            {
                if (sd != St.TackSide) St.TackT = 0;
                St.TackSide = sd;
            }
            St.PsiTarget = PsiForTwa(Ctl.Twa);
        }

        public void SetControls(ControlPatch c)
        {
            if (c == null) return;
            bool foilChanged = c.Foil.HasValue && c.Foil.Value != Ctl.Foil;
            c.ApplyTo(Ctl);
            if (foilChanged) BuildSegs();
            if (c.Twa.HasValue) St.PsiTarget = PsiForTwa(Ctl.Twa);
        }

        public void Reset(ResetOptions opts = null)
        {
            opts = opts ?? new ResetOptions();
            if (opts.Model.HasValue) Model = opts.Model.Value;
            opts.Controls?.ApplyTo(Ctl);
            SyncSmallCatConfigInternal(false);
            BuildSegs();
            var st = St;
            st.T = 0;
            st.U = opts.U0 ?? 0.8;
            st.W = 0; st.Yc = 0; st.Vy = 0;
            st.Th = 0; st.Q = 0; st.Ph = 0; st.P = 0;
            st.TackSide = opts.TackSide == -1 ? -1 : 1;
            st.TackCmd = st.TackSide; st.JibTack = st.TackSide;
            st.Psi = PsiForTwa(Ctl.Twa); st.PsiTarget = st.Psi;
            st.Px = opts.Px.HasValue && IsFinite(opts.Px.Value) ? opts.Px.Value : 0;
            st.Pz = opts.Pz.HasValue && IsFinite(opts.Pz.Value) ? opts.Pz.Value : 0;
            st.Ease = 0; st.EaseI = 0;
            st.Vent = new[] { new VentState(), new VentState() };
            st.VentRud = new[] { new VentState(), new VentState() };
            st.Hike = Boat.Crew.AutoHike != null ? Math.Max(0, Boat.Crew.AutoHike.Min) : 1;   // Min < 0 (may cross to leeward): start on centreline
            st.Crew = CrewGeom();
            st.GhostTrap = 0; st.GhostWindKt = Ctl.Tws; StepGhostMass(0); st.Ghost = GhostTarget();
            st.CgB = CgBoat();
            ResetCrewReaction();
            st.Capsized = false;
            st.ReT = 0; st.WasWet = true; st.WasVent = false;
            st.RakeTrim = 0;
            st.RakeUsed = Ctl.Rake;
            st.Flap = 0; st.FlapI = 0; st.FlapRoll = 0; st.Elev = 0; st.CantUp = 0;
            st.SheetM = st.SheetJ = double.NaN; _loadPrev = 0; _bowPrev = double.NaN; _bowEntry = 0; _slam = 0; st.Cant = new double[2]; st.CantVel = new double[2]; st.BoomInit = false; st.MainSwing = st.JibSwing = false; st.SlamT = 9; st.Maneuver = 0; st.TackT = 99; st.CantDisp = true; st.R = 0;
            st.Delta = 0; st.HelmI = 0;
            UpdateCant(0);
            Waves?.SetPhysLength(0.6 * Boat.Hull.Length);
            // settle: CG height such that the origin starts ~10 cm sunk
            st.Yc = -0.11 + V3.Rot(st.CgB, 1, 0, 1, 0).y;
            st.Accum = 0;
            _zs = HullZs();
            int nPts = Boat.Hull.SpringPointsX.Length * _zs.Length;
            if (_contacts.Length != nPts) _contacts = new Contact[nPts];
            BuildMassModel();
            BuildHull();
            ResetAero();
            st.MaSurge = st.MaHeave = st.MaSway = st.MaRoll = st.MaYaw = st.MaPitch = st.MaSwayRoll = 0; st.OmegaMax = 0; st.LiftVertPrev = 0;
            ResetGuard();
            Step(0);
        }

        static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        // ---------------------------------------------------------------- per-step sampling
        double WorldX(V3 pL) => St.Px + pL.x * _cps0 + pL.z * _sps0;
        double WorldZ(V3 pL) => St.Pz - pL.x * _sps0 + pL.z * _cps0;
        double Surf(V3 pL) => _hasWaves ? Waves.HeightAt(WorldX(pL), WorldZ(pL), St.T, true) : 0;
        V3 VelAt(V3 pL) => _vCG + V3.Cross(_omega, pL - _cgPos);
        V3 WaterVel(V3 pL)
        {
            if (!_hasWaves) return V3.Zero;
            Waves.VelocityAt(WorldX(pL), pL.y, WorldZ(pL), St.T, true, out double ox, out double oy, out double oz);
            return new V3((ox * _cps0 - oz * _sps0) * _ob, oy * _ob, (ox * _sps0 + oz * _cps0) * _ob);
        }
        /// <summary>The sea's water acceleration ∂u/∂t at pL, level frame (full strength: the Froude–Krylov pressure gradient).</summary>
        V3 WaterAcc(V3 pL)
        {
            if (!_hasWaves) return V3.Zero;
            Waves.AccelerationAt(WorldX(pL), pL.y, WorldZ(pL), St.T, true, out double ax, out double ay, out double az);
            return new V3(ax * _cps0 - az * _sps0, ay, ax * _sps0 + az * _cps0);
        }
        /// <summary>Boat-wake height at pL (wakes carry no velocity field, so the hull feels their slope hydrostatically).</summary>
        double WakeAt(V3 pL) => _hasWaves && Waves is WaveModel wm && wm.Wake != null ? wm.Wake.Sample(WorldX(pL), WorldZ(pL), St.T) : 0;
        V3 RelVel(V3 pL) => VelAt(pL) - WaterVel(pL);
        void ApplyAt(V3 pL, V3 f) { _F = _F + f; _M = _M + V3.Cross(pL - _cgPos, f); }
        V3 ToLevel(V3 pB) => _origin + V3.Rot(pB, _cth, _sth, _cph, _sph);

        // ---------------------------------------------------------------- one fixed step
        public SimOutput Step(double dt)
        {
            if (SmallCatBuoyancy.IsSmallCat(Boat.Id) &&
                (WantSmallCatRealistic() != _lastCtlSmallCatRealistic
                || (Ctl.CrewMassOverride.HasValue && Math.Abs(Ctl.CrewMassOverride.Value - Boat.Mass.Crew) > 1e-6)
                || HullParamsDirty()))
            {
                SyncSmallCatConfigInternal(true);
            }
            if (Model == PhysicsModel.Legacy && !Boat.Realism.SmallCatRealistic) { _rz = false; return StepCore(dt); }
            return StepRealism(dt);
        }

        SimOutput StepCore(double dt)
        {
            var st = St; var H = Boat.Hydro; var hull = Boat.Hull; var mass = Boat.Mass;
            StepGhostMass(dt);
            double m = mass.Total;
            _dtStep = dt;
            UpdateCant(dt);
            // dinghy auto-hike: hike out while she heels past the target, come in when she heels to windward
            var AH = Boat.Crew.AutoHike;
            if (AH != null && dt > 0 && !DirectCrew.Active)
            {
                double tgt = Lerp(AH.UpwindDeg, AH.ReachDeg, Clamp((Ctl.Twa - 60) / 50, 0, 1));
                double flyK = Clamp(_outValid ? Out.Flight : 0, 0, 1);
                if (AH.FlyDeg.HasValue) tgt = Lerp(tgt, AH.FlyDeg.Value, flyK);
                double hMin = AH.FlyMin.HasValue ? Lerp(AH.Min, AH.FlyMin.Value, flyK) : AH.Min;
                double hl = -st.Ph * st.TackSide * R2D, hr = -st.P * st.TackSide * R2D;
                st.Hike = Clamp(st.Hike + dt * AH.Rate * (hl - tgt + 1.5 * hr), hMin, 1);
            }
            // crew moves smoothly (≈0.6 s), keeping the origin fixed while the CG shifts
            var cTarget = CrewGeom();
            // the player's crew (DirectCrew) moves at once on screen; its weight reaches the hull over DirectCrewTau, so a stance change is not a jolt
            double kc = dt > 0 ? 1 - Math.Exp(-dt / (DirectCrew.Active ? DirectCrewTau : (_rz ? Boat.Realism.CrewTau : 0.25))) : 1;
            double c0 = Math.Cos(st.Th), s0 = Math.Sin(st.Th), c1 = Math.Cos(st.Ph), s1 = Math.Sin(st.Ph);
            double originY = st.Yc - V3.Rot(st.CgB, c0, s0, c1, s1).y;
            st.Crew = new CrewPos { x = Lerp(st.Crew.x, cTarget.x, kc), y = Lerp(st.Crew.y, cTarget.y, kc), z = Lerp(st.Crew.z, cTarget.z, kc), lever = cTarget.lever };
            if (Boat.Mass.Ghost > 0)
            {
                bool onWire = (DirectCrew.Active ? DirectCrew.Mode : Ctl.CrewMode) == CrewMode.Trapeze;
                st.GhostTrap = GhostSkipper.StepTrap(st.GhostTrap, -st.Ph * GhostSide() * R2D, onWire, dt);
                var gT = GhostTarget();
                double kg = dt > 0 ? 1 - Math.Exp(-dt / GhostSkipper.MoveTau) : 1;
                st.Ghost = new CrewPos { x = Lerp(st.Ghost.x, gT.x, kg), y = Lerp(st.Ghost.y, gT.y, kg), z = Lerp(st.Ghost.z, gT.z, kg), lever = gT.lever };
            }
            StepCrewReaction(dt);
            st.CgB = CgBoat();
            st.Yc = originY + V3.Rot(st.CgB, c0, s0, c1, s1).y;

            // ---- rudder: the tiller or the helmsman's yaw-rate loop, slewed at a speed-sensitive rate ----
            bool dyn = Ctl.Yaw != YawMode.Classic;
            double dMax = H.RudderMaxDeg * D2R;
            if (dyn && dt > 0)
            {
                double dCmd;
                if (Ctl.Helm == HelmMode.Rudder) dCmd = Clamp(Ctl.Rudder * D2R, -dMax, dMax);
                else
                {
                    double Iy = _rz && _iyy > 0 ? _iyy + St.MaYaw : mass.YawInertia;   // Realism: the helmsman feels the real yaw inertia
                    if (OrElse(st.ShiftNow, 0) != 0) st.PsiTarget = PsiForTwa(Ctl.Twa);   // track the shifting wind
                    double rDes = Clamp(H.HelmKpsi * WrapPi(st.PsiTarget - st.Psi), -H.YawRateMax, H.YawRateMax);
                    double uh = Math.Max(Math.Abs(st.U), 2);
                    double per = Iy / (st.RudK * uh * uh);
                    double damp = st.RudX / uh;
                    double e = rDes - st.R;
                    double raw = H.HelmFF * damp * rDes + (H.HelmWc * per + H.HelmKd * damp) * e + st.HelmI;
                    if (Math.Abs(raw) < dMax || raw * e < 0)
                    {
                        double iMax = H.HelmIMaxDeg * D2R;
                        st.HelmI = Clamp(st.HelmI + dt * H.HelmWi * (H.HelmWc * per + H.HelmKd * damp) * e, -iMax, iMax);
                    }
                    double dHelm = Math.Min(dMax, H.StallDeg * D2R * 1.1 + Math.Abs(st.R) * st.RudX / uh);
                    dCmd = Clamp(raw, -dHelm, dHelm);
                    if (st.U < -0.2) { dCmd = -dCmd; st.HelmI = 0; }   // going astern the rudder works reversed
                }
                double rate = H.RudderRateDeg * D2R / (1 + Math.Abs(st.U) / KT / H.RudderRateKt);
                st.Delta += Clamp(dCmd - st.Delta, -rate * dt, rate * dt);
            }
            else if (!dyn) st.Delta = 0;

            _cth = c0; _sth = s0; _cph = c1; _sph = s1;
            V3 cgL = V3.Rot(st.CgB, _cth, _sth, _cph, _sph);
            _originY = originY;
            _origin = new V3(0, originY, 0);
            _cgPos = _origin + cgL;
            _omega = new V3(st.P, dyn ? st.R : 0, st.Q);
            _vCG = new V3(st.U, st.Vy, st.W);
            _cps0 = Math.Cos(st.Psi); _sps0 = Math.Sin(st.Psi);
            _cu = CurrentX * _cps0 - CurrentZ * _sps0; _cw = CurrentX * _sps0 + CurrentZ * _cps0;
            _hasWaves = Waves != null;
            bool sync = _hasWaves && Waves.PhysicsSync;
            _ob = sync ? (_rz ? H.RealismOrbitalBlend : H.OrbitalBlend) : 1;
            _F = new V3(0, -m * G, 0);
            _M = V3.Zero;
            ApplyCrewReaction();   // crew pushing off / diving across shoves the hull back (FoilSim.CrewReaction.cs)

            // ---- hull buoyancy + hull drag ----
            if (_rz) BeginAccumulate();
            var contacts = _rz ? _contactsR : _contacts;
            double buoy = 0, wetArea = 0;
            double Fr = Math.Abs(st.U) / Math.Sqrt(G * hull.Length);
            var zs = _zs; int nX = hull.SpringPointsX.Length, nZ = zs.Length;
            double kSt = hull.WaterplaneStiffness / nX;
            double fyMin = -0.7 * m * G / (nX * nZ), rd = H.RefDraft;
            int nWet = 0, ci = 0;
            bool hullPressure = BeginHullPressure(_rz, dt);
            if (_rz) HullRealism(dyn, hullPressure, ref ci, out buoy, out wetArea, out nWet);
            else
            {
                _bowImm = 0; _sternImm = 0;
                for (int iz = 0; iz < nZ; iz++)
                {
                    double zw = ZWeight(iz, nZ);
                    double kPt = kSt * zw, dmp = H.BuoyDamp;
                    double yOff = hull.SpringPointsY != null ? hull.SpringPointsY[iz] : 0;   // trimaran floats: their keel sits above the main hull's
                    for (int ix = 0; ix < nX; ix++)
                    {
                        double x = hull.SpringPointsX[ix];
                        double xr = x / hull.HalfLength, kx = xr > 0.2 ? 1.45 : xr < -0.2 ? 1.15 : 0.4;
                        var pB = new V3(x, KeelY(x) + yOff, zs[iz]);
                        var pL = ToLevel(pB);
                        double depth = Surf(pL) - pL.y;
                        _contacts[ci++] = new Contact { Local = pB, Depth = depth };
                        if (xr >= 0.4 && depth > _bowImm) _bowImm = depth;
                        if (xr <= -0.4 && depth > _sternImm) _sternImm = depth;
                        if (depth > 0)
                        {
                            var v = RelVel(pL);
                            double d = Math.Min(depth, hull.Depth);
                            double fy = kPt * kx * d * (1 + H.BuoyFrK * Clamp(Fr - 0.35, 0, 1.2)) - dmp * v.y;
                            fy = Math.Max(fy, fyMin);
                            buoy += Math.Max(fy, 0); nWet++;
                            // lateral hull grip: weighted forward, lift-like (scales with the flow speed past the hull)
                            double gw = dyn ? (Ctl.HullLatK ?? H.HullLatK) * Math.Max(0.1, 1 + H.HullClrFwd * xr) * Clamp(Hypot(st.U, st.W) / H.HullGripRefU, H.HullGripMin, 1.5) : 1;
                            ApplyAt(pL, new V3(0, fy, -dmp * 2.5 * gw * v.z * Math.Min(1, depth / rd)));
                            double a = H.HullWetAreaPt * zw * nZ * Math.Pow(Clamp(depth / rd, 0, 3), 0.6);
                            wetArea += a;
                            // friction drag; monohull side points are roll-stiffness stand-ins, so their drag acts on the centreline
                            double qv = 0.5 * RHO_WATER * v.x * Math.Abs(v.x);
                            ApplyAt(hull.SpringPointsZ != null ? ToLevel(new V3(x, KeelY(x), 0)) : pL, new V3(-qv * a * H.HullCf, 0, 0));
                        }
                    }
                }
            }
            // sealed tubes (wing frames, mast): plain displacement, once they reach the water
            double floatBuoy = 0;
            if (hull.Floats != null)
                foreach (var f in hull.Floats)
                    for (int sd = 0; sd < (f.Mirror ? 2 : 1); sd++)
                    {
                        var pB = new V3(f.P.x, f.P.y, sd == 0 ? f.P.z : -f.P.z);
                        var pL = ToLevel(pB);
                        double sub = Clamp((Surf(pL) - pL.y) / (2 * f.R) + 0.5, 0, 1);
                        if (sub <= 0) continue;
                        double fy = RHO_WATER * G * f.Vol * sub - 2e4 * f.Vol * sub * RelVel(pL).y;
                        ApplyAt(pL, new V3(0, fy, 0)); floatBuoy += Math.Max(0, fy);
                    }
            // wave-making: scales with the weight the hulls still carry
            double hq = (Fr - H.WaveHumpFr) / H.WaveHumpW;
            double cw = H.WaveBase * Clamp(Fr / 0.3, 0, 1) + H.WaveHump * Math.Exp(-(hq * hq));
            double waveDrag = _rz ? ResidualDrag(buoy, Fr, originY) : buoy * cw * Sign(st.U);   // Realism applies its own force (per hull for PerHullWave cats)
            if (!_rz) ApplyAt(new V3(_cgPos.x, originY, 0), new V3(-waveDrag, 0, 0));
            // planing lift (ILCA, skiffs, IMOCA)
            double planeLift = 0;
            var PL = H.Planing;
            if (PL != null && nWet > 0)
            {
                double ramp = Clamp((Fr - PL.FrStart) / (PL.FrFull - PL.FrStart), 0, 1);
                double cl = PL.Cl0 + PL.ClPitch * Clamp(st.Th, 0, PL.PitchMax);
                double wetK = _rz ? Math.Pow(Clamp(wetArea / _wetRest, 0, 1), Boat.Realism.PlaneWetPow) : Clamp(wetArea / (H.HullWetAreaPt * nX * nZ), 0, 1);
                planeLift = Math.Min(0.5 * RHO_WATER * st.U * st.U * PL.LiftK * cl * ramp * wetK, 0.9 * m * G);
                double dPlane = planeLift * Math.Max(Math.Tan(st.Th), 0.035);
                ApplyAt(ToLevel(new V3(PL.XCP, 0, 0)), new V3(-dPlane, planeLift, 0));
                _M = new V3(_M.x, _M.y, _M.z + planeLift * OrElse(PL.PitchBias ?? 0, 0) * (1 - st.Th / OrElse(PL.TrimEq ?? 0, 0.07)));
            }

            // ---- foils ----
            _liftVert = 0; _liftMain = 0; _liftRudder = 0; _foilDrag = 0;
            _liftSide[0] = _liftSide[1] = 0; _wetSide[0] = _wetSide[1] = 0;
            if (_rz && Boat.Hydro.HullPlaneLiftK > 0 && Ctl.Yaw != YawMode.Classic) for (int hs = 0; hs < 2; hs++) { _liftSide[hs] = _hlLift[hs]; _wetSide[hs] = _hlWet[hs]; }   // the hull stations' lateral plane stands for the strut
            _ventNow[0] = _ventNow[1] = false;
            _hingeQ = 0; _trailNum = 0; _trailDen = 0; _rudWet[0] = _rudWet[1] = false; _rudDepthN[0] = _rudDepthN[1] = double.PositiveInfinity;
            Out.Piercings.Clear();
            var cf = Boat.Foil; var rc = cf?.RideCtl;
            double flightPrev = _outValid ? Out.Flight : 0, ridePrev = _outValid ? Out.Ride : 0;
            bool rideOn = rc != null && (Ctl.AutoRake || rc.Mechanical);
            if (rc != null) st.RakeUsed = rideOn ? rc.Rake0 : Ctl.Rake;
            else if (Ctl.AutoRake && Ctl.Foil != FoilType.T && Ctl.Foil != FoilType.N)
            {
                var RF = cf?.RakeFly ?? RakeFlyParams.Default; var R0 = RakeFlyParams.Default;
                double fl = flightPrev;
                if (dt > 0 && fl >= 0.5) st.RakeTrim = Clamp(st.RakeTrim + dt * RF.KI * (RF.RideT - ridePrev), -R0.Min, Math.Max(0, Ctl.Rake - R0.Min));
                double rt = fl >= 0.5 ? Clamp(FlightRake(Ctl.Rake, fl, st.U / KT) + st.RakeTrim, 0, Math.Max(Ctl.Rake, R0.Min)) : Ctl.Rake;
                if (dt > 0) st.RakeUsed += (rt - st.RakeUsed) * (1 - Math.Exp(-dt / R0.Tau));
            }
            else st.RakeUsed = Ctl.Rake;
            double kD = cf?.RakeFly?.KD ?? RakeFlyParams.Default.KD ?? 0;
            double rakeD = rc == null && Ctl.AutoRake && Ctl.Foil != FoilType.T && Ctl.Foil != FoilType.N && flightPrev >= 0.5 ? kD * st.Vy : 0;
            _rakeRad = (st.RakeUsed - rakeD) * D2R;
            // ride-height flap (AC75 / AC50 FCS)
            double? rideTarget = null;
            if (rc != null && dt > 0)
            {
                if (rideOn)
                {
                    rideTarget = rc.Target + Clamp((Ctl.Rake - 4) * 0.15, -0.4, 0.5);
                    double e = rideTarget.Value - originY;
                    double heelFf = -OrElse(rc.Kh, 0) * Math.Max(0, st.Ph * st.TackSide);
                    if (_rz)
                    {   // gain-scheduled by 1/q, anti-windup, slew-limited (Hydro/LiftingSurface.cs RideHeightPid)
                        double vt = rc.TuneKt * KT, sched = RideHeightPid.Schedule(0.5 * RHO_WATER * st.U * st.U, 0.5 * RHO_WATER * vt * vt);
                        st.Flap = RideHeightPid.Step(e, -st.Vy, heelFf, rc.Kp, rc.Ki, rc.Kd, rc.Max, rc.RateMaxDeg * D2R, rc.ActuatorTau, sched, dt, flightPrev > 0.5, st.Flap, ref st.FlapI);
                    }
                    else
                    {
                        if (flightPrev > 0.5) st.FlapI = Clamp(st.FlapI + dt * rc.Ki * e, -rc.Max, rc.Max);
                        double tgt = Clamp(rc.Kp * e - rc.Kd * st.Vy + st.FlapI + heelFf, -rc.Max, rc.Max);
                        st.Flap += (tgt - st.Flap) * (1 - Math.Exp(-dt / 0.12));
                    }
                    double hl = -st.Ph * st.TackSide * R2D, hr = -st.P * st.TackSide * R2D;
                    bool flying = flightPrev > 0.3;
                    st.RollI = flying ? Clamp(OrElse(st.RollI, 0) + dt * rc.Kri * (rc.HeelT - hl), 0, rc.RollMax) : 0;
                    double rTgt = flying ? Clamp(rc.Kr * (rc.HeelT - hl) - rc.Krd * hr + st.RollI, 0, rc.RollMax) : 0;
                    st.FlapRoll += (rTgt - st.FlapRoll) * (1 - Math.Exp(-dt / 0.1));
                    double eTgt = Clamp(rc.KpP * (st.Th - rc.PitchT * D2R) + rc.KdP * st.Q, -rc.ElevMax, rc.ElevMax);
                    st.Elev += (eTgt - st.Elev) * (1 - Math.Exp(-dt / 0.1));
                }
                else { st.Flap *= Math.Exp(-dt / 0.3); st.FlapI = 0; st.FlapRoll = 0; st.Elev = 0; }
            }
            st.CantUp = cf?.Cant != null ? st.Cant[st.TackSide > 0 ? 1 : 0] : 0;
            const int upSide = -1;   // boards are moved by UpdateCant: a raised one is simply out of the water
            for (int i = 0; i < _segsMain.Count; i++) if (_segsMain[i].Side != upSide) DoSeg(_segsMain[i], rc != null);
            for (int i = 0; i < _segsRud.Count; i++) DoSeg(_segsRud[i], rc != null);
            // ventilation recovery (horizontal wings: depth + time; piercing: alpha back down)
            for (int side = 0; side < 2; side++)
            {
                RampVent(st.Vent[side], dt); RampVent(st.VentRud[side], dt);
                var v = st.Vent[side];
                if (v.On && st.Cant != null && st.Cant[side] > 0.5) v.On = false;   // board raised clear
                if (v.On)
                {
                    v.T += dt;
                    double deep = FoilTopDepth(side);
                    double flatChord = 0.15;
                    foreach (var g in _segsMain) if (g.Side == side && g.Flat) { flatChord = g.Chord; break; }
                    if (v.Kind == VentKind.Flat) { if (v.T > H.VentExitTime && deep > H.VentExitDepth * flatChord) v.On = false; }
                    else if (v.T > H.VentExitTime && v.Alpha < 6 * D2R) v.On = false;
                    v.Alpha = 0;
                }
                var r = st.VentRud[side];
                if (r.On)
                {
                    r.T += dt;
                    if (Boat.Rudder.VentAlphaDeg > 0 && Boat.Rudder.ElevatorSpan <= 0)
                    {   // plain blade: out of the water, or low alpha for a moment (alpha tracked in DoSeg), or the top well under
                        if (!_rudWet[side]) r.On = false;
                        else if (r.T > H.VentExitTime && (r.Alpha < Boat.Rudder.ReattachDeg * D2R || _rudDepthN[side] > H.VentExitDepth)) r.On = false;
                        r.Alpha = 0;
                    }
                    else
                    {
                    var rL = ToLevel(new V3(Boat.Rudder.X, Boat.Rudder.TipY, (side != 0 ? 1 : -1) * Boat.Rudder.Z));
                    double d = Surf(rL) - rL.y;
                    if (r.T > H.VentExitTime && d > H.VentExitDepth * Boat.Rudder.ElevatorChord) r.On = false;
                    }
                }
            }

            // ---- crest re-entry (a hull touching down again, or a ventilated main foil biting again) ----
            if (sync && dt > 0)
            {
                bool wet = false; for (int i = 0; i < ci; i++) if (contacts[i].Depth > 0) { wet = true; break; }
                bool vent = st.Vent[0].On || st.Vent[1].On;
                if ((wet && !st.WasWet && st.Vy < 0) || (!vent && st.WasVent)) st.ReT = H.ReentryTime;
                st.WasWet = wet; st.WasVent = vent;
                st.ReT = Math.Max(0, st.ReT - dt);
            }

            // ---- sails ----
            double tws = Ctl.Tws * KT, shiftR = 0;
            if (Ctl.Gust > 0 || Ctl.Shift > 0)
            {
                if (st.Wind == null || !(st.WindSeed == Ctl.WindSeed)) { st.Wind = new WindField(WindField.SeedFrom(Ctl.WindSeed)); st.WindSeed = Ctl.WindSeed; }
                st.Wind.Sample(st.Px, st.Pz, st.T, tws, out double wn, out double wsh);
                tws *= 1 + Ctl.Gust * wn; shiftR = Ctl.Shift * D2R * wsh;
                st.WindN = wn;
            }
            if (dt > 0) st.GhostWindKt += (tws / KT - st.GhostWindKt) * (1 - Math.Exp(-dt / GhostSkipper.WindTau));
            else st.WindN = 0;
            if (Model == PhysicsModel.Realism && (WeatherGust != 1.0 || WeatherVeer != 0.0))
            {
                tws *= WeatherGust;
                shiftR += WeatherVeer;   // the sim's shift is a veer: + turns the wind clockwise looking down (from +z toward −x)
            }
            st.TwsNow = tws; st.ShiftNow = shiftR;
            double twa = Ctl.Twa * D2R;
            double twaS = dyn ? WrapPi(st.Psi + Math.PI / 2 + shiftR) : twa * st.TackSide;
            _fx = tws * Math.Cos(twaS) + st.U + _cu; _fz = tws * Math.Sin(twaS) + st.W + _cw;   // over the ground: through the water + current
            double aws = Hypot(_fx, _fz);
            double awa = Math.Atan2(_fz, _fx);
            double awaAbs = Math.Abs(awa);
            _lee = -Sign(OrElse(awa, 1));
            double qa = 0.5 * RHO_AIR * aws * aws;
            double heelCos = Math.Max(0.2, Math.Cos(st.Ph));
            double heelLee = st.Ph * _lee * R2D;
            if (dt > 0)
            {
                double heelRate = st.P * _lee * R2D;
                double e0 = Lerp(H.AutoEaseDispDeg ?? H.AutoEaseStartDeg, H.AutoEaseStartDeg, Clamp(flightPrev, 0, 1));
                bool easeOn = Ctl.AutoEase != AutoEase.Off, late = Ctl.AutoEase == AutoEase.Late;
                double e1 = e0 + (late ? H.EaseLateDeg : 0), kg = late ? H.EaseLateGain : 1;
                st.EaseI = easeOn ? Clamp(OrElse(st.EaseI, 0) + dt * 3.0 * kg * (heelLee - e1), 0, 40) : 0;
                double target = easeOn ? Clamp(kg * ((heelLee - e1) * 2.0 + heelRate * H.EaseRateK) + st.EaseI, 0, 55) * D2R : 0;
                st.Ease += (target - st.Ease) * (1 - Math.Exp(-dt / 0.30));
            }
            var SP = Boat.Rig.Polar ?? SAIL_SOFT;
            double dMain, dJib;
            double mSheet = Ctl.MainSheet, jSheet = Ctl.JibSheet;
            if (Model == PhysicsModel.Realism && Boat.Realism.SheetSeconds > 0 && dt > 0)
            {   // sheets are hauled by hand or winch: they trail the setting (trim in slower against load, ease fast)
                double full = 100 / Boat.Realism.SheetSeconds, slow = 1 / (1 + Boat.Realism.SheetLoadK * _loadPrev);
                st.SheetM = SheetStep(st.SheetM, mSheet, full, slow, dt); st.SheetJ = SheetStep(st.SheetJ, jSheet, full, slow, dt);
            }
            if (Model == PhysicsModel.Realism && Boat.Realism.SheetSeconds > 0 && !double.IsNaN(st.SheetM)) { mSheet = st.SheetM; jSheet = st.SheetJ; }
            if (Boat.Rig.Trim == SailTrim.Awa)
            {
                // foiling classes trim to an angle of attack; the sheet sets how hard (100 = 0.95 of the polar's peak)
                dMain = Clamp(awaAbs - SP.AlphaPeak * (0.95 * Clamp(mSheet, 0, 100) / 100), 2 * D2R, 82 * D2R);
                dJib = Clamp(awaAbs - SP.AlphaPeak * (0.95 * Clamp(jSheet, 0, 100) / 100) + 1 * D2R, 2 * D2R, 80 * D2R);
            }
            else
            {
                // eased right off, the main swings out until it fetches up on the leeward shroud (the wind has to be pushing it there:
                // past the shroud angle, a sheet eased further only lets it luff, which SailCoeffs already makes forceless)
                dMain = Math.Min(SheetToAngle(mSheet) + st.Ease, Boat.Rig.MainStopDeg * D2R);
                dJib = Math.Min(SheetToAngle(jSheet) + 3 * D2R + st.Ease * 0.4, 80 * D2R);
            }
            SailCoeffs(awaAbs - dMain, SP, out double mainCL, out _, out double mainLuff);
            SailCoeffs(awaAbs - dJib, SP, out double jibCL, out _, out double jibLuff);
            double mainFill = 1, jibFill = 1, mainDraw = dMain * _lee, jibDraw = dJib * _lee; bool slamNow = false;
            if (SmoothBoom)
            {
                double jibSide = dyn ? -st.JibTack : _lee;
                SwingSails(dt, awaAbs, dMain * _lee, dJib * jibSide, out mainFill, out jibFill, out slamNow);
                mainDraw = st.Boom; jibDraw = st.JibBoom;
            }
            double furl = Clamp(Ctl.JibFurl, 0, 1);
            // a partly furled jib: the cloth rolls onto the stay, so the luff stays put and the sail shrinks toward it (CE moves forward and a
            // little down), a part-rolled sail sets worse than a cut one (shape loss, worst at half furl), and the roll itself is a cylinder in the wind
            var jibCE = Boat.Rig.JibCE; double jibArea = Boat.Rig.JibArea * furl;
            if (furl < 1)
            {
                double tackX = Boat.Rig.MastX + (jibCE.x - Boat.Rig.MastX) * JibTackK;
                jibCE = new V3(tackX + furl * (jibCE.x - tackX), jibCE.y * (1 - JibFurlCeDrop * (1 - furl)), jibCE.z);
                jibArea *= 1 - JibFurlShapeLoss * 4 * furl * (1 - furl);
            }
            if (Boat.Rig.GennakerArea > 0)
            {   // skiff gennaker: hoisted by the course (true wind angle), it replaces the jib's area and centre downwind
                double gt = Clamp((Math.Abs(twaS) * R2D - Boat.Rig.GennakerFromTwa) / Math.Max(1, Boat.Rig.GennakerSpanDeg), 0, 1), gw = gt * gt * (3 - 2 * gt);
                jibArea = Lerp(jibArea, Boat.Rig.GennakerArea * furl, gw);
                jibCE = new V3(Lerp(jibCE.x, Boat.Rig.GennakerCE.x, gw), Lerp(jibCE.y, Boat.Rig.GennakerCE.y, gw), jibCE.z);
            }
            jibArea *= jibFill;
            _drive = 0; _sideF = 0;
            double twistK = 1 - H.TwistCE * Clamp(st.Ease / (40 * D2R), 0, 1);
            double wingDp = Boat.Rig.Trim == SailTrim.Awa ? Clamp(1 - st.Ease / ((Boat.Rig.DepowerDeg ?? 35) * D2R), 0.1, 1) : 1;
            if (_rz)
            {
                BeginAero(tws, twaS, heelLee, awaAbs);
                SailForceRealism(0, dt, dMain, Boat.Rig.MainArea * mainFill, Boat.Rig.MainCE, Boat.Rig.MastTopY, _lee, twistK, wingDp, SP);
                if (furl > 0.02) SailForceRealism(1, dt, dJib, jibArea, jibCE, Boat.Rig.HoundsY, dyn ? -st.JibTack : _lee, twistK, wingDp, SP);
                EndAero();
            }
            else
            {
                SailForce(dMain, Boat.Rig.MainArea * mainFill, Boat.Rig.MainCE, _lee, dyn, twistK, wingDp, heelCos, SP);
                if (furl > 0.02) SailForce(dJib, jibArea, jibCE, dyn ? -st.JibTack : _lee, dyn, twistK, wingDp, heelCos, SP);
            }
            if (furl < 1 && Boat.Rig.JibArea > 0)
            {   // the furled roll on the stay: a cylinder (Cd ~ 1) as long as the luff, thicker the more is rolled up; no drag when fully out
                double rollD = JibRollDiam * Math.Sqrt(1 - furl) * Math.Sqrt(Boat.Rig.JibArea / 3.2), luffLen = JibLuffK * Math.Sqrt(Boat.Rig.JibArea);
                double Froll = qa * rollD * luffLen;
                ApplyAt(ToLevel(new V3(jibCE.x, jibCE.y, 0)), new V3(-Froll * Math.Cos(awa), 0, -Froll * Math.Sin(awa)));
            }
            // windage of platform / crew along the apparent wind
            {
                double Fw = qa * (H.PlatformCdA + (mass.GhostMax > 0 ? H.GhostCdA * mass.Ghost / mass.GhostMax : 0));
                ApplyAt(ToLevel(new V3(0, 1.0, 0)), new V3(-Fw * Math.Cos(awa), 0, -Fw * Math.Sin(awa)));
            }

            // ---- integrate (semi-implicit Euler) ----
            double crewLever = Math.Abs(st.Crew.z);
            double Iroll = mass.Iroll + mass.Crew * crewLever * crewLever * 0.8 + mass.Ghost * st.Ghost.z * st.Ghost.z * 0.8;
            double Ipitch = mass.Ipitch;
            if (Moor.Active) ApplyMooring(m, dt);   // slip lines and dock fenders (FoilSim.Mooring.cs)
            if (_rz) ApplyGrounding(contacts, ci, m);
            if (_rz) { if (Math.Abs(st.Ph) > 45 * D2R) RigImmersion(); if (dt > 0) { IntegrateRealism(dt, dyn, m, wetArea); EmitEvents(contacts, ci, m); } }
            else if (dt > 0 && !st.Capsized)
            {
                // Kirchhoff form with per-axis added masses: mx·u̇ = Fx − mz·r·w, mz·ẇ = Fz + mx·r·u (Munk yaw moment left out)
                double mx = m * 1.05, mz = m * 1.6;
                double rw = dyn ? mz * st.R * st.W : 0, ru = dyn ? mx * st.R * st.U : 0;
                st.U += ((_F.x - rw) / mx) * dt;
                st.Vy += (_F.y / (m * 1.15)) * dt;
                st.W += ((_F.z + ru) / mz) * dt;
                double Mturn = dyn ? 0 : H.TurnHeelGain * m * st.U * OrElse(st.R, 0) * st.CgB.y;
                st.P += ((_M.x + Mturn) / Iroll) * dt;
                st.Q += (_M.z / Ipitch) * dt;
                if (st.ReT > 0) { st.Vy *= Math.Exp(-H.ReentryHeaveDamp * dt); st.Q *= Math.Exp(-H.ReentryPitchDamp * dt); }
                st.U = dyn ? Math.Max(st.U, -3) : Math.Max(st.U, 0);   // dynamic: she can be blown backwards in irons
                st.Yc += st.Vy * dt;
                st.Ph += st.P * dt;
                st.Th += st.Q * dt;
                if (dyn)
                {
                    st.R += (_M.y / mass.YawInertia) * dt;
                    st.Psi = WrapPi(st.Psi + st.R * dt);
                    CrossOver();
                }
                else
                {
                    double dpsi = WrapPi(st.PsiTarget - st.Psi);
                    double yr = H.YawRateMax * dt, dps = Clamp(dpsi, -yr, yr);
                    st.Psi += dps; st.R = dps / dt;
                }
                double cps = Math.Cos(st.Psi), sps = Math.Sin(st.Psi);
                st.Px += (st.U * cps + st.W * sps + CurrentX) * dt;
                st.Pz += (-st.U * sps + st.W * cps + CurrentZ) * dt;
                st.T += dt;
                if (Math.Abs(st.Ph) > 70 * D2R) st.Capsized = true;
            }

            // ---- diagnostics ----
            double oY = st.Yc - V3.Rot(st.CgB, Math.Cos(st.Th), Math.Sin(st.Th), Math.Cos(st.Ph), Math.Sin(st.Ph)).y;
            double minHullDepth = double.NegativeInfinity;
            for (int i = 0; i < ci; i++) minHullDepth = Math.Max(minHullDepth, contacts[i].Depth);
            var o = Out;
            o.T = st.T; o.Ride = oY; o.U = st.U; o.W = st.W; o.Pitch = st.Th; o.Roll = st.Ph; o.Heading = st.Psi; o.Px = st.Px; o.Pz = st.Pz;
            o.SpeedKt = st.U / KT; o.LeewayDeg = Math.Atan2(-st.W * st.TackSide, Math.Max(st.U, 0.1)) * R2D;
            o.LiftVert = _liftVert; o.LiftMain = _liftMain; o.LiftRudder = _liftRudder;
            o.LiftSide[0] = _liftSide[0]; o.LiftSide[1] = _liftSide[1]; o.WetSide[0] = _wetSide[0]; o.WetSide[1] = _wetSide[1];
            o.Cant[0] = st.Cant != null ? st.Cant[0] : 0; o.Cant[1] = st.Cant != null ? st.Cant[1] : 0;
            o.PlaneLift = planeLift; o.RideTarget = rideTarget; o.LiftPct = (_liftVert / (m * G)) * 100; o.Buoy = buoy + floatBuoy; o.WaveDrag = waveDrag;
            o.FoilDrag = _foilDrag; o.Drive = _drive; o.SideF = _sideF;
            o.Aws = aws; o.Awa = awa; o.Tws = tws; o.MainAngle = mainDraw; o.JibAngle = jibDraw; o.Maneuver = st.Maneuver; o.BoomSwingRate = st.MainSwing ? Math.Abs(st.BoomVel) : 0; o.GybeSlam = slamNow || st.SlamT < 0.1; o.Ease = st.Ease;
            o.MainLuff = mainLuff; o.JibLuff = jibLuff;
            for (int k = 0; k < o.MainFlow.Length; k++)
            {   // telltales: Realism has a real angle per band; Legacy sees the CG-level angle on all of them
                double am = _rz ? _aoaBand[k] : awaAbs - dMain, aj = _rz ? _aoaBand[NBand + k] : awaAbs - dJib;
                o.MainFlow[k] = TelltaleMath.Flow(am, _rz ? _stall[k] : am > SP.AlphaPeak, SP);
                o.JibFlow[k] = furl > 0.02 ? TelltaleMath.Flow(aj, _rz ? _stall[NBand + k] : aj > SP.AlphaPeak, SP) : default;
            }
            o.MainEaseDeg = TelltaleMath.EaseDeg(o.MainFlow); o.JibEaseDeg = TelltaleMath.EaseDeg(o.JibFlow);
            _loadPrev = Clamp(mainCL / SP.ClMax, 0, 1);
            o.MainLoad = Clamp(mainCL / SP.ClMax, 0, 1); o.JibLoad = Clamp(jibCL / SP.ClMax, 0, 1);
            o.JibFurl = furl;
            o.Ventilating[0] = st.Vent[0].On; o.Ventilating[1] = st.Vent[1].On;
            o.VentRudder[0] = st.VentRud[0].On; o.VentRudder[1] = st.VentRud[1].On;
            o.HasTillerModel = Boat.Rudder.TillerArm > 0;
            if (Boat.Rudder.TillerArm > 0)
            {   // tiller load: positive pushes the tiller toward larger RudderDeg (the helmsman's holding force is the opposite)
                o.RudderHingeNm = _hingeQ; o.TillerForceN = _hingeQ / (Boat.Rudder.TillerArm * Math.Max(0.1, Boat.Rudder.TillerRatio));
                o.RudderTrailDeg = _trailDen > 1e-6 ? _trailNum / _trailDen * R2D : double.NaN;
            }
            else { o.RudderHingeNm = 0; o.TillerForceN = 0; o.RudderTrailDeg = double.NaN; }
            o.Contacts = contacts;
            o.Flight = Clamp(-minHullDepth / (0.02 * hull.Length), 0, 1); o.HullDepthMax = minHullDepth;
            o.CrewX = st.Crew.x; o.CrewY = st.Crew.y; o.CrewZ = st.Crew.z; o.CrewLever = st.Crew.lever;
            o.GhostX = st.Ghost.x; o.GhostY = st.Ghost.y; o.GhostZ = st.Ghost.z; o.GhostTrap = st.GhostTrap; o.GhostKg = Boat.Mass.Ghost;
            o.CrewSide = DirectCrew.Active && DirectCrew.Side != 0 ? DirectCrew.Side : st.TackSide;
            o.CrewMode = DirectCrew.Active ? DirectCrew.Mode : Ctl.CrewMode;
            o.CrewForeAftNorm = DirectCrew.Active ? DirectCrew.ForeAftNorm : Ctl.CrewX;
            o.CrewLateralNorm = DirectCrew.Active ? DirectCrew.LateralNorm : Clamp(st.Crew.z / Math.Max(0.2, Boat.Crew.LeverTrapeze), -1, 1);
            o.TrapezeExtension = DirectCrew.Active ? DirectCrew.WireExtension : (Ctl.CrewMode == CrewMode.Trapeze ? 1.0 : 0.0);
            o.TrapezeHooked = DirectCrew.Active ? DirectCrew.TrapezeHooked : (Ctl.CrewMode == CrewMode.Trapeze);
            o.CrewStance = DirectCrew.Active ? DirectCrew.Stance : (int)Ctl.CrewMode;
            o.CrewCrouch = DirectCrew.Active ? DirectCrew.Crouch : 0.0;
            o.CanHookTrapeze = DirectCrew.Active && DirectCrew.CanHookTrapeze;
            o.CrewReactX = _crFx; o.CrewReactY = _crFy; o.CrewReactZ = _crFz;
            o.SmallCatRealisticActive = Boat.Realism.SmallCatRealistic;
            o.BowImmersion = _bowImm; o.SternImmersion = _sternImm;
            FillBowTelemetry(o, dt);
            FillHullEmitters(o);
            o.WindKt = st.TwsNow / KT; o.WindShiftDeg = st.ShiftNow * R2D; o.Puff = st.WindN;
            o.RudderDeg = st.Delta * R2D; o.YawRate = st.R; o.TwaTrue = Math.Abs(twaS) * R2D; o.Myaw = _M.y;
            o.VentK[0] = st.Vent[0].K; o.VentK[1] = st.Vent[1].K;
            o.Capsized = st.Capsized; o.Foil = Ctl.Foil; o.BoatClass = Boat.Id; o.Flap = st.Flap; o.CantUp = OrElse(st.CantUp, 0); o.Fr = Fr; o.Rake = st.RakeUsed;
            o.AutoRake = Ctl.AutoRake && Ctl.Foil != FoilType.T && Ctl.Foil != FoilType.N;
            o.Model = Model; o.Mroll = _M.x;
            if (_rz) FillRealismOut(o, dt, wetArea); else ClearRealismOut(o);
            _outValid = true;
            return o;
        }

        /// <summary>The crew and boards follow the wind: once it is clearly (5°) on the other side they cross over.</summary>
        void CrossOver()
        {
            var st = St; var H = Boat.Hydro;
            double wdir = st.Psi + Math.PI / 2 + OrElse(st.ShiftNow, 0);
            double sw = Math.Sin(wdir);
            if (st.TackSide * sw < -0.087) { st.TackSide = -st.TackSide; st.TackT = 0; }
            // the jib is held aback until the bow is jibHoldDeg past the wind (upwind)
            if (Math.Abs(WrapPi(wdir)) > Math.PI / 2 || st.JibTack * sw < -Math.Sin((Ctl.JibHold ?? H.JibHoldDeg) * D2R)) st.JibTack = st.TackSide;
            if (Ctl.Helm == HelmMode.Rudder)
            {
                st.TackCmd = st.TackSide;
                st.PsiTarget = st.Psi;
                Ctl.Twa = Math.Abs(WrapPi(wdir)) * R2D;   // the TWA she is actually sailing (UI, auto-trim)
            }
        }

        double _loadPrev;   // last step's main sail load (0..1), for the sheet hauling speed
        static double SheetStep(double cur, double target, double fullRate, double slow, double dt)
        {
            if (double.IsNaN(cur)) return target;
            double d = target - cur, r = d > 0 ? fullRate * slow : fullRate * 4;   // + trims in (against load), - eases
            double m = r * dt;
            return Math.Abs(d) <= m ? target : cur + Math.Sign(d) * m;
        }
        static double SheetToAngle(double s) => (4 + (1 - s / 100) * 76) * D2R;

        void RampVent(VentState v, double dt)
        {
            if (dt > 0) v.K += ((v.On ? 1 : 0) - v.K) * (1 - Math.Exp(-dt / (v.On ? Boat.Hydro.VentOnTau : Boat.Hydro.VentOffTau)));
        }

        // ls: the side the sail lies on (+1 stbd / −1 port), normally the leeward side. A backed jib (held on its old side as
        // the bow crosses the wind) has the wind on its wrong face: flat-plate force that pushes the bow onto the new tack.
        void SailForce(double sheetAng, double area, V3 ce, double ls, bool dyn, double twistK, double wingDp, double heelCos, SailPolar SP)
        {
            var st = St;
            area *= wingDp;
            var ceL = ToLevel(new V3(ce.x - (dyn ? OrElse(Boat.Rig.CeAftX, 0) : 0), ce.y * twistK, ce.z));
            // apparent wind at the CE: roll rate swings the rig sideways (aerodynamic roll damping)
            double fzc = _fz + st.P * (ceL.y - _cgPos.y);
            double awsC = OrElse(Hypot(_fx, fzc), 1e-6), awaS = Math.Atan2(fzc, _fx);
            double aoa = -ls * awaS - sheetAng;
            double CL, CD;
            if (aoa > -0.1 || ls == _lee) SailCoeffs(aoa, SP, out CL, out CD, out _);
            else
            {
                double a = Math.Min(-aoa, Math.PI / 2), sa = Math.Sin(a);
                CL = -1.2 * sa * Math.Cos(a); CD = SP.Cd0 + 1.2 * (sa * sa);   // backed: flat plate
            }
            double qc = 0.5 * RHO_AIR * awsC * awsC;
            double L = qc * area * CL * heelCos, D = qc * area * CD * heelCos * (Boat.Rig.CdK ?? 1);
            // drag along the apparent wind, lift square to it, turned toward the sail's side
            double wx = -_fx / awsC, wz = -fzc / awsC;
            double px = ls * wz, pz = -ls * wx;
            double fxs = D * wx + L * px;
            double fzs = D * wz + L * pz;
            _drive += fxs; _sideF += fzs * _lee;
            ApplyAt(ceL, new V3(fxs, -fzs * Math.Sin(st.Ph), fzs));
        }

        void DoSeg(FoilSegment s, bool hasRideCtl)
        {
            var st = St; var H = Boat.Hydro;
            var aL = ToLevel(s.A);
            var bL = ToLevel(s.B);
            double ta = 0, tb = 1;   // immersed parameter range
            double sa = Surf(aL), sb = Surf(bL);
            double ya = aL.y - sa, yb = bL.y - sb;   // heights above the local wave surface
            if (ya >= 0 && yb >= 0) { s.ClLag = 0; return; }   // dry: lift rebuilds from nothing on re-entry (Wagner)
            if (s.Rudder && !s.Elevator) _rudWet[s.Side] = true;
            if (ya < 0 && yb >= 0) { tb = ya / (ya - yb); Out.Piercings.Add(new Piercing { Local = s.A + (s.B - s.A) * tb, Seg = s }); }
            else if (ya >= 0 && yb < 0) { ta = ya / (ya - yb); Out.Piercings.Add(new Piercing { Local = s.A + (s.B - s.A) * ta, Seg = s }); }
            var pa = s.A + (s.B - s.A) * ta; var pb = s.A + (s.B - s.A) * tb;
            var mid = (pa + pb) * 0.5;
            var midL = ToLevel(mid);
            double area = (pb - pa).Length * s.Chord;
            if (area < 1e-5) { s.ClLag = 0; return; }
            // the hulls' lateral plane lives on the Realism hull stations (HullPlaneLiftK): the stand-in strut then makes no force,
            // adds no mass, and only still marks where it pierces the surface
            if (_rz && H.HullPlaneLiftK > 0 && Ctl.Yaw != YawMode.Classic && H.HullStrutArK > 0 && !s.IsWing && !s.Rudder) { s.ClLag = 0; return; }
            if (_rz) AccSegment(s, (pb - pa).Length, midL);
            var vB = V3.RotT(RelVel(midL), _cth, _sth, _cph, _sph);   // boat-frame velocity of the section through the water
            double ux = vB.x;
            if (ux < 0.2)
            {
                // reverse / very slow flow: no lift, flat-plate drag. A turned rudder blade presents its turned face.
                var nn = s.Rudder && !s.Elevator ? new V3(-Math.Sin(st.Delta) * s.N.z, s.N.y, Math.Cos(st.Delta) * s.N.z) : s.N;
                double vn = V3.Dot(vB, nn), k = 0.5 * RHO_WATER * area, cx = H.ReverseCd;
                var fBr = new V3(-k * cx * vB.x * Math.Abs(vB.x) - k * 1.1 * vn * Math.Abs(vn) * nn.x, -k * 1.1 * vn * Math.Abs(vn) * nn.y, -k * 1.1 * vn * Math.Abs(vn) * nn.z);
                var fLr = V3.Rot(fBr, _cth, _sth, _cph, _sph);
                ApplyAt(midL, fLr); _foilDrag += -fLr.x;
                s.ClLag = 0;
                return;
            }
            double wn = -V3.Dot(vB, s.N);   // water velocity along the normal
            double incidence;
            if (!s.Rudder) incidence = _rakeRad * s.N.y + (s.Flap ? H.FlapEff * (st.Flap + st.FlapRoll * s.RollSgn) : 0)
                // asymmetric hull: the strut standing in for it is cambered, lifting toward its curved outboard side
                + (!s.IsWing ? H.HullCamberDeg * D2R * Math.Sign(s.A.z) * s.N.z : 0);
            else if (s.Elevator) incidence = Boat.Rudder.ElevatorRake + st.Elev;
            else incidence = st.Delta * s.N.z;   // rudder blade: the tiller angle
            double alpha = incidence + Math.Atan2(wn, ux);
            double slope = s.IsWing ? (s.Ar > 0 ? Foils.LiftSlope(s.Ar) : H.WingSlope) : H.StrutSlope;
            double stall = H.StallDeg * D2R;
            bool hullBody = H.HullStrutArK > 0 && !s.IsWing && !s.Rudder;
            double CL, cdBody = 0;
            if (hullBody)
            {   // a hull's lateral plane: low-aspect-ratio lift plus crossflow, as a normal force (no stall: a hull sliding sideways
                // keeps its grip, turning to drag). Lift ⟂ flow = CN·cosα, drag = CN·sinα (slender body: no leading-edge suction)
                double arE = H.HullStrutArK * area / (s.Chord * s.Chord);
                slope = 2 * Math.PI * arE / (2 + Math.Sqrt(arE * arE + 4));
                double sAl = Math.Sin(alpha), cAl = Math.Cos(alpha);
                double cn = slope * sAl * cAl + H.HullCrossflowCd * sAl * Math.Abs(sAl);
                CL = cn * cAl; cdBody = Math.Abs(cn * sAl);
                stall = Math.PI / 2;
            }
            else
            {
                CL = (s.IsWing && !s.Rudder ? OrElse(H.WingCL0, 0) * s.N.y : 0) + slope * alpha;
                if (Math.Abs(alpha) > stall) CL = slope * stall * Sign(alpha) * Math.Max(0.55, 1 - (Math.Abs(alpha) - stall) * 3);
            }
            // depth effects
            double sm = sa + (sb - sa) * (ta + tb) / 2;
            double depthMid = sm - midL.y;
            double depthTop = -Math.Max(ya + (yb - ya) * ta, ya + (yb - ya) * tb);
            double fac = 1 - 0.35 * Math.Exp(-Math.Max(0, depthMid) / (s.Chord * 1.2));   // free-surface loss
            // ventilation
            double ventK = 0, cdVent = 1;
            if (s.IsWing && !s.Rudder)
            {
                var v = st.Vent[s.Side];
                if (s.Flat)
                {
                    double enter = Ctl.Foil == FoilType.T || hasRideCtl ? H.VentEnterDepth * s.Chord : 0.005;
                    if (depthTop < enter) { if (!v.On) { v.On = true; v.T = 0; v.Kind = VentKind.Flat; } }
                    ventK = v.K;
                    fac *= 1 - (1 - H.VentLiftFactor) * v.K;
                }
                else if (ta > 0 || tb < 1)
                {
                    if (Math.Abs(alpha) > H.PierceVentAlphaDeg * D2R) { if (!v.On) { v.On = true; v.T = 0; v.Kind = VentKind.Pierce; } }
                    if (v.On && v.Kind == VentKind.Pierce) v.Alpha = Math.Max(v.Alpha, Math.Abs(alpha));
                    fac *= 1 - 0.55 * v.K;
                }
                if (v.On) _ventNow[s.Side] = true;
            }
            if (s.Rudder && s.Elevator)
            {
                var v = st.VentRud[s.Side];
                ventK = v.K;
                if (depthTop < H.VentEnterDepth * s.Chord) { if (!v.On) { v.On = true; v.T = 0; } }
                fac *= 1 - (1 - H.VentLiftFactor) * v.K;
            }
            if (s.Rudder && !s.Elevator && Boat.Rudder.VentAlphaDeg > 0)
            {   // a plain blade near the surface at high incidence draws air down its suction side (like a wing's Pierce branch); it reattaches
                // (FoilSim.cs ventilation recovery) once alpha falls under ReattachDeg or the top is well under
                var v = st.VentRud[s.Side];
                _rudDepthN[s.Side] = Math.Min(_rudDepthN[s.Side], depthTop / s.Chord);
                if (depthTop < H.VentEnterDepth * s.Chord && Math.Abs(alpha) > Boat.Rudder.VentAlphaDeg * D2R) { if (!v.On) { v.On = true; v.T = 0; } }
                if (v.On) v.Alpha = Math.Max(v.Alpha, Math.Abs(alpha));
                ventK = v.K;
                fac *= 1 - 0.5 * v.K;
            }
            CL *= fac;
            if (_rz)
            {
                CL *= Cavitation(CL, depthMid, ux * ux + wn * wn);
                // unsteady lift: the circulation needs a few chords of travel to follow a change in incidence or immersion
                s.ClLag = LiftingSurface.Lag(double.IsNaN(s.ClLag) ? CL : s.ClLag, CL, _dtStep, LiftingSurface.LagTau(s.Chord, ux));
                CL = LiftingSurface.Wagner(CL, s.ClLag);
                if (ventK > 1e-3) CL = LiftingSurface.Ventilated(CL, slope * stall, ventK, out cdVent);
            }
            double q = 0.5 * RHO_WATER * (ux * ux + wn * wn);
            double CD = hullBody ? cdBody * fac
                : H.Cd0 * cdVent + (s.Ar > 0 ? Foils.InducedK(s.Ar) : H.KInduced) * CL * CL + (fac < 0.5 ? 0.03 : 0);   // ventilated: profile drag ×(1 + 2k) (Legacy: cdVent = 1)
            if (s.Rudder && !s.Elevator && Math.Abs(alpha) > stall)
            {
                _rudStall = true;
                double sA = Math.Sin(Math.Abs(alpha)), sS = Math.Sin(stall);
                CD += H.RudderStallCd * (sA * sA - sS * sS);
            }
            // lift ⟂ to the local flow, in the plane of n and x
            var flowDir = new V3(-ux + s.N.x * wn, s.N.y * wn, s.N.z * wn).Normalized;
            var liftDir = (s.N - flowDir * V3.Dot(s.N, flowDir)).Normalized;
            var fB = liftDir * (q * area * CL) + flowDir * (q * area * CD);
            var fL = V3.Rot(fB, _cth, _sth, _cph, _sph);
            ApplyAt(midL, fL);
            if (s.Rudder && !s.Elevator && Boat.Rudder.TillerArm > 0)
            {   // hinge moment about the stock: normal force × (CP − pivot), CP aft of the pivot restores the blade toward its flow (weathervane)
                var RP = Boat.Rudder;
                double cpK = Math.Max(Clamp((Math.Abs(alpha) - 0.7 * stall) / (0.6 * stall), 0, 1), ventK);   // stalled or ventilated: CP aft
                double cp = RP.CpAttached + (RP.CpStalled - RP.CpAttached) * cpK;
                double arm = (cp - RP.PivotFrac) * s.Chord + Math.Max(0, Math.Max(s.A.y, s.B.y) - mid.y) * Math.Tan(RP.RakeDeg * D2R);
                _hingeQ -= V3.Dot(fB, s.N) * s.N.z * arm;   // generalised force on delta (alpha = delta·N.z + flow angle)
                double w = q * area;
                _trailNum += w * (st.Delta - alpha * s.N.z); _trailDen += w;   // delta at which this blade's alpha is zero
            }
            if (s.IsWing) { _liftVert += fL.y; if (s.Rudder) _liftRudder += fL.y; else _liftMain += fL.y; }
            if (!s.Rudder) { _liftSide[s.Side] += fL.y; _wetSide[s.Side] += area; }
            _foilDrag += -fL.x;
            if (_rz) { double fz = fL.z; _clrM += fz * (midL.x - _cgPos.x); _clrF += fz; }
        }

        // shallowest point of the flat wing on this side, below the local surface
        double FoilTopDepth(int side)
        {
            double d = double.PositiveInfinity;
            foreach (var s in _segsMain)
            {
                if (s.Side != side || !s.Flat) continue;
                var aL = ToLevel(s.A); d = Math.Min(d, Surf(aL) - aL.y);
                var bL = ToLevel(s.B); d = Math.Min(d, Surf(bL) - bL.y);
            }
            return d;
        }

        /// <summary>Advance by real time dt using the fixed 120 Hz step (deterministic). onStep runs after every fixed step.</summary>
        public SimOutput Advance(double dt, Action<SimOutput, double> onStep = null)
        {
            const double h = 1.0 / Hz;
            St.Accum += Math.Min(dt, 0.1);
            int n = 0;
            while (St.Accum >= h && n < 24) { Step(h); onStep?.Invoke(Out, h); St.Accum -= h; n++; }
            return Out;
        }
    }
}
