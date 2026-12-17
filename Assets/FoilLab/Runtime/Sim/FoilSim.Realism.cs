// FoilSim.Realism.cs — PhysicsModel.Realism (Phase 2 of PHYSICS_REFACTOR_PLAN.md): rigid-body inertia from a per-class mass
// split, hydrodynamic added mass from the immersed hull strips and foil segments, and a 6-DOF integrator (Kirchhoff terms with
// added mass, Munk moment, gyroscopic coupling, implicit damping, coupled sway–roll, Euler-rate kinematics, adaptive substeps,
// impulse clamp). The force model (hull points, foils, sails) is FoilSim.StepCore's, shared with Legacy; Legacy never runs
// any of this file. Everything is preallocated: the step allocates nothing.
using System;
using static FoilLab.Sim.SimMath;

namespace FoilLab.Sim
{
    public sealed partial class FoilSim
    {
        const int MaxParts = 8;
        const double ClampG = 6;          // impulse clamp: no more than 6 g (or its angular equivalent) per step
        const double SubstepPhase = 0.35; // max ω·h per substep

        // mass parts (boat frame, before the centroid shift); fractions are of Mass.Boat less the cant arms
        readonly double[] _pf = new double[MaxParts], _px = new double[MaxParts], _py = new double[MaxParts], _pz = new double[MaxParts];
        readonly double[] _sx = new double[MaxParts], _sy = new double[MaxParts], _sz = new double[MaxParts], _shellK = new double[MaxParts];
        int _nParts; double _rawCx, _rawCy;

        double _ixx, _iyy, _izz;                                                  // rigid inertia about the CG (roll, yaw, pitch)
        double _aSurge, _aHeave, _aSway, _aRoll, _aYaw, _aPitch, _aSwayRoll;      // raw added mass this step
        double _cHeave, _cSway, _cRoll, _cYaw, _cPitch;                           // linear damping coefficients (implicit)
        double _kHeave, _kRoll, _kPitch;                                          // hydrostatic stiffness (substep estimate)
        int _clampHits, _substeps = 1;

        public double Ixx => _ixx;
        public double Iyaw => _iyy;
        public double Ipitch => _izz;

        // ---------------------------------------------------------------- dispatch
        SimOutput StepRealism(double dt)
        {
            _rz = true;
            _clampHits = 0;
            if (!(dt > 0)) { _substeps = 1; return StepCore(dt); }
            if (!StateFinite()) Restore();   // poisoned between steps (a tool or test wrote the state): back to the last good one
            int n = (int)Math.Ceiling(dt * St.OmegaMax / SubstepPhase);
            double lk = _outValid ? Out.LiftVert : 0;
            if (_outValid && Math.Abs(lk - St.LiftVertPrev) > 0.5 * Boat.Mass.Total * G) n = Math.Max(n, 2);   // foil load spike
            n = n < 1 ? 1 : n > 4 ? 4 : n;
            _substeps = n;
            double h = dt / n;
            SimOutput o = Out;
            for (int i = 0; i < n; i++)
            {
                o = StepCore(h);
                if (!StateFinite()) { Restore(); _substeps = 1; o = StepCore(0); break; }   // NaN / runaway: roll back, recompute the outputs
            }
            St.LiftVertPrev = lk;
            if (StateFinite()) Snapshot();
            return o;
        }

        // ---------------------------------------------------------------- set-up (Reset / BuildSegs; may allocate)
        /// <summary>Added mass of each foil segment fully immersed: a plate of its board's mean chord and doubled span (the
        /// surface / hull mirror), ρπa²b/4 with a ≤ b, a finite-aspect factor AR/√(1+AR²), half of it real (one half-space).</summary>
        void ComputeSegmentAddedMass()
        {
            for (int pass = 0; pass < 2; pass++)
            {
                var list = pass == 0 ? _segsMain : _segsRud;
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i];
                    double lg = 0, ca = 0;
                    for (int j = 0; j < list.Count; j++)
                    {
                        var t = list[j];
                        if (t.Side != s.Side || t.IsWing != s.IsWing || t.Elevator != s.Elevator) continue;
                        lg += t.LenFull; ca += t.Chord * t.LenFull;
                    }
                    if (lg < 1e-6) { s.MaFull = 0; continue; }
                    double cbar = ca / lg, span = 2 * lg;
                    double a = Math.Min(cbar, span), b = Math.Max(cbar, span), ar = b / a;
                    double kappa = ar / Math.Sqrt(1 + ar * ar);
                    double mg = 0.5 * kappa * RHO_WATER * Math.PI / 4 * a * a * b;
                    s.MaFull = mg * s.LenFull / lg;
                }
            }
        }

        /// <summary>Place the class's mass split on its geometry (hulls, platform, mast, sails, appendages, ballast).</summary>
        void BuildMassModel()
        {
            var R = Boat.Realism; var h = Boat.Hull; var rig = Boat.Rig;
            _nParts = 0;
            bool cat = h.SpringPointsZ == null;
            double lh = h.Length * R.HullMassLengthK;
            if (cat)
            {
                double hb = Math.Max(2 * h.MaxHalfWidth, 0.075 * h.Length);
                AddPart(R.FHull / 2, 0, h.Depth * 0.45, -h.CentreZ, lh, h.Depth, hb, true);
                AddPart(R.FHull / 2, 0, h.Depth * 0.45, h.CentreZ, lh, h.Depth, hb, true);
            }
            else AddPart(R.FHull, 0, h.Depth * 0.45, 0, lh, h.Depth, 0.85 * h.BeamOverall, true);
            double pw = R.PlatformWidth ?? (cat ? 2 * h.CentreZ : 0.7 * h.BeamOverall);
            AddPart(R.FPlatform, 0, h.DeckY, 0, 0.5 * h.Length, 0.08, pw, false);
            double mh = Math.Max(0.5, rig.MastTopY - rig.MastBaseY);
            AddPart(R.FMast, rig.MastX, (rig.MastBaseY + rig.MastTopY) / 2, 0, 0.15, mh, 0.15, false);
            AddPart(R.FSail, rig.MainCE.x, rig.MainCE.y, 0, Math.Max(0.5, 2 * rig.MainArea / mh), 0.8 * mh, 0.05, false);
            // appendages: area-weighted centroid of the boards / keel / rudders as built (uncanted)
            double wSum = 0, ax = 0, ay = 0, minY = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                var list = pass == 0 ? _segsMain : _segsRud;
                for (int i = 0; i < list.Count; i++)
                {
                    var s = list[i]; double w = s.Chord * s.LenFull;
                    var mid = (s.A0 + s.B0) * 0.5;
                    ax += w * mid.x; ay += w * mid.y; wSum += w;
                    if (pass == 0) minY = Math.Min(minY, Math.Min(s.A0.y, s.B0.y));
                }
            }
            if (wSum > 0) { ax /= wSum; ay /= wSum; }
            AddPart(R.FAppend, ax, ay, 0, 0, 0, 0, false);
            if (R.FBallast > 0)
            {
                double bx = Boat.Foil != null ? Boat.Foil.X : ax;
                AddPart(R.FBallast, bx, R.BallastDepthK * minY, 0, 0.3 * h.Length, 0.6 * Math.Abs(minY) * (1 - R.BallastDepthK) * 2 + 0.3, 0.5, false);
            }
            double fs = 0, cx = 0, cy = 0;
            for (int i = 0; i < _nParts; i++) { fs += _pf[i]; cx += _pf[i] * _px[i]; cy += _pf[i] * _py[i]; }
            if (fs > 0) { for (int i = 0; i < _nParts; i++) _pf[i] /= fs; cx /= fs; cy /= fs; }
            _rawCx = cx; _rawCy = cy;
        }

        void AddPart(double f, double x, double y, double z, double sx, double sy, double sz, bool shell)
        {
            if (!(f > 0) || _nParts >= MaxParts) return;
            int i = _nParts++;
            _pf[i] = f; _px[i] = x; _py[i] = y; _pz[i] = z; _sx[i] = sx; _sy[i] = sy; _sz[i] = sz;
            _shellK[i] = shell ? 2.0 / 12 : 1.0 / 12;   // thin-walled section: twice a solid section's own inertia
        }

        // ---------------------------------------------------------------- per step
        /// <summary>Rigid inertia about the current CG: the parts (moved so their centroid is the class CG), crew, cant arms.</summary>
        void ComputeInertia()
        {
            var cr = Boat.Crew; var cg = St.CgB;
            var C = Boat.Foil?.Cant;
            double ma = C != null && C.ArmMass != 0 ? C.ArmMass : 0;
            double mb = Boat.Mass.Boat - 2 * ma;
            double dx = cr.CgBoatX - _rawCx, dy = cr.CgBoatY - _rawCy;
            double ixx = 0, iyy = 0, izz = 0;
            for (int i = 0; i < _nParts; i++)
            {
                double mi = mb * _pf[i], k = mi * _shellK[i];
                double x = _px[i] + dx - cg.x, y = _py[i] + dy - cg.y, z = _pz[i] - cg.z;
                double sx2 = _sx[i] * _sx[i], sy2 = _sy[i] * _sy[i], sz2 = _sz[i] * _sz[i];
                // a thin shell doubles only its cross-section terms; along its length mass spreads as a rod (L²/12)
                ixx += mi * (y * y + z * z) + k * (sy2 + sz2);
                iyy += mi * (x * x + z * z) + mi * sx2 / 12 + k * sz2;
                izz += mi * (x * x + y * y) + mi * sx2 / 12 + k * sy2;
            }
            {
                double mc = Boat.Mass.Crew, x = St.Crew.x - cg.x, y = St.Crew.y - cg.y, z = St.Crew.z - cg.z;
                ixx += mc * (y * y + z * z); iyy += mc * (x * x + z * z); izz += mc * (x * x + y * y);
            }
            if (Boat.Mass.Ghost > 0)
            {
                double mg = Boat.Mass.Ghost, x = St.Ghost.x - cg.x, y = St.Ghost.y - cg.y, z = St.Ghost.z - cg.z;
                ixx += mg * (y * y + z * z); iyy += mg * (x * x + z * z); izz += mg * (x * x + y * y);
            }
            if (ma != 0)
                for (int side = 0; side < 2; side++)
                {
                    double sg = side != 0 ? 1 : -1;
                    var p = CantPose(C, side, St.Cant != null ? St.Cant[side] : 0, new V3(Boat.Foil.X, C.ArmCgY, sg * C.ArmCgZ));
                    double x = p.x - cg.x, y = p.y - cg.y, z = p.z - cg.z;
                    ixx += ma * (y * y + z * z); iyy += ma * (x * x + z * z); izz += ma * (x * x + y * y);
                }
            double K = Boat.Realism.InertiaK;
            _ixx = ixx * K; _iyy = iyy * K; _izz = izz * K;
        }

        void BeginAccumulate()
        {
            _aSurge = _aHeave = _aSway = _aRoll = _aYaw = _aPitch = _aSwayRoll = 0;
            _cHeave = _cSway = _cRoll = _cYaw = _cPitch = 0;
            _kHeave = _kRoll = _kPitch = 0;
        }

        /// <summary>One wet hull station: heave (displaced-mass share) and sway (ρπT²/2) strips, its damping and stiffness.</summary>
        void AccStation(V3 cL, double vol, double T, double dx, double cHeave, double cSway, double kHeave)
        {
            var R = Boat.Realism;
            var r = cL - _cgPos;
            double a33 = R.HeaveCv * RHO_WATER * vol;
            double a22 = R.SwayCh * 0.5 * RHO_WATER * Math.PI * T * T * dx;
            _aHeave += a33; _aRoll += a33 * r.z * r.z; _aPitch += a33 * r.x * r.x;
            _aSway += a22; _aRoll += a22 * r.y * r.y; _aSwayRoll += a22 * r.y; _aYaw += a22 * r.x * r.x;
            _cHeave += cHeave; _cRoll += cHeave * r.z * r.z + cSway * r.y * r.y; _cPitch += cHeave * r.x * r.x;
            _cSway += cSway; _cYaw += cSway * r.x * r.x;
            _kHeave += kHeave; _kRoll += kHeave * r.z * r.z; _kPitch += kHeave * r.x * r.x;
        }

        /// <summary>One immersed foil segment: plate added mass m·n·nᵀ projected on every axis (and the sway–roll coupling).</summary>
        void AccSegment(FoilSegment s, double immLen, V3 midL)
        {
            if (!(s.LenFull > 0)) return;
            double ma = s.MaFull * immLen / s.LenFull;
            var n = V3.Rot(s.N, _cth, _sth, _cph, _sph);
            var r = midL - _cgPos;
            double rollD = -r.z * n.y + r.y * n.z, yawD = r.z * n.x - r.x * n.z, pitchD = -r.y * n.x + r.x * n.y;
            _aSurge += ma * n.x * n.x; _aHeave += ma * n.y * n.y; _aSway += ma * n.z * n.z;
            _aRoll += ma * rollD * rollD; _aYaw += ma * yawD * yawD; _aPitch += ma * pitchD * pitchD;
            _aSwayRoll += ma * n.z * rollD;
        }

        void UpdateAddedMass(double dt, double wetArea)
        {
            var R = Boat.Realism; var st = St;
            double surge = R.SurgeK * Boat.Mass.Total * Clamp(wetArea / _wetRest, 0, 1) + _aSurge;
            double K = R.AddedMassK, kf = dt > 0 ? 1 - Math.Exp(-dt / R.AddedTau) : 1;
            st.MaSurge += (K * R.AddedSurgeK * surge - st.MaSurge) * kf;
            st.MaHeave += (K * R.AddedHeaveK * _aHeave - st.MaHeave) * kf;
            st.MaSway += (K * R.AddedSwayK * _aSway - st.MaSway) * kf;
            st.MaRoll += (K * R.AddedRollK * _aRoll - st.MaRoll) * kf;
            st.MaYaw += (K * R.AddedYawK * _aYaw - st.MaYaw) * kf;
            st.MaPitch += (K * R.AddedPitchK * _aPitch - st.MaPitch) * kf;
            st.MaSwayRoll += (K * Math.Sqrt(R.AddedSwayK * R.AddedRollK) * _aSwayRoll - st.MaSwayRoll) * kf;
        }

        double ClampD(double d, double lim)
        {
            if (d > lim) { _clampHits++; return lim; }
            if (d < -lim) { _clampHits++; return -lim; }
            return d;
        }

        /// <summary>(M_RB + M_A)·ν̇ + C(ν)·ν = τ, semi-implicit: linear damping solved implicitly, sway and roll coupled.</summary>
        void IntegrateRealism(double dt, bool dyn, double m, double wetArea)
        {
            var st = St; var H = Boat.Hydro; var R = Boat.Realism;
            ComputeInertia();
            double heave0 = st.MaHeave;
            UpdateAddedMass(dt, wetArea);
            double mx = m + st.MaSurge, my = m + st.MaHeave, mz = m + st.MaSway;
            double Ix = _ixx + st.MaRoll, Iy = _iyy + st.MaYaw, Iz = _izz + st.MaPitch, cz = st.MaSwayRoll;
            double u = st.U, vy = st.Vy, w = st.W, p = st.P, q = st.Q, r = dyn ? st.R : 0;

            double Fx = _F.x, Fy = _F.y, Fz = _F.z, Mx = _M.x, My = _M.y, Mz = _M.z;
            // the heading frame turns at r: Kirchhoff terms with the added masses
            Fx -= mz * r * w; Fz += mx * r * u;
            // Munk moment: sideslip turns the bow across the flow (destabilising)
            if (dyn) My += R.MunkK * (st.MaSway - st.MaSurge) * u * w;
            // gyroscopic coupling (ω = (p, r, q) on x, y, z)
            Mx += (_iyy - _izz) * r * q; My += (_izz - _ixx) * q * p; Mz += (_ixx - _iyy) * p * r;
            if (!dyn) Mx += H.TurnHeelGain * m * u * OrElse(st.R, 0) * st.CgB.y;
            // slam: water entrained as a hull re-enters pushes back (−dM_A/dt·v), entry only
            double dA = st.MaHeave - heave0;
            if (dA > 0 && vy < 0) { double fs = Math.Min(dA / dt * -vy, 3 * m * G); Fy += fs; _slamF = Math.Max(_slamF, fs); }

            double u1 = u + dt * Fx / mx;
            double vy1 = (vy + dt * (Fy + _cHeave * vy) / my) / (1 + dt * _cHeave / my);
            double a11 = mz + dt * _cSway, a22 = Ix + dt * _cRoll;
            double b1 = mz * w + cz * p + dt * (Fz + _cSway * w);
            double b2 = cz * w + Ix * p + dt * (Mx + _cRoll * p);
            double det = a11 * a22 - cz * cz;
            double w1, p1;
            if (det > 1e-9 * a11 * a22) { w1 = (b1 * a22 - cz * b2) / det; p1 = (a11 * b2 - cz * b1) / det; }
            else { w1 = b1 / a11; p1 = b2 / a22; }
            double q1 = (q + dt * (Mz + _cPitch * q) / Iz) / (1 + dt * _cPitch / Iz);
            double r1 = dyn ? (r + dt * (My + _cYaw * r) / Iy) / (1 + dt * _cYaw / Iy) : r;

            // impulse clamp: a spike (foil load, steep crest) cannot inject more than ClampG per step
            double aLin = ClampG * G * dt;
            st.U = u + ClampD(u1 - u, aLin);
            st.Vy = vy + ClampD(vy1 - vy, aLin);
            st.W = w + ClampD(w1 - w, aLin);
            st.P = p + ClampD(p1 - p, aLin / Math.Max(0.3, Math.Sqrt(_ixx / m)));
            st.Q = q + ClampD(q1 - q, aLin / Math.Max(0.3, Math.Sqrt(_izz / m)));
            if (dyn) st.R = r + ClampD(r1 - r, aLin / Math.Max(0.3, Math.Sqrt(_iyy / m)));

            st.U = dyn ? Math.Max(st.U, -3) : Math.Max(st.U, 0);
            st.Yc += st.Vy * dt;
            // Euler-rate kinematics for R = Rz(θ)·Rx(φ) under heading ψ: ω = (φ̇ cos θ, ψ̇ + φ̇ sin θ, θ̇)
            double cth = Math.Max(0.2, Math.Cos(st.Th)), tth = Math.Sin(st.Th) / cth;
            st.Ph += st.P / cth * dt;
            double thDot = st.Q;
            if (dyn)
            {
                st.Psi = WrapPi(st.Psi + (st.R - st.P * tth) * dt);
                CrossOver();
            }
            else
            {
                double dpsi = WrapPi(st.PsiTarget - st.Psi);
                double yr = H.YawRateMax * dt, dps = Clamp(dpsi, -yr, yr);
                st.Psi += dps; st.R = dps / dt;
            }
            st.Th += thDot * dt;
            double cps = Math.Cos(st.Psi), sps = Math.Sin(st.Psi);
            st.Px += (st.U * cps + st.W * sps + CurrentX) * dt;   // U / W through the water; the current carries her
            st.Pz += (-st.U * sps + st.W * cps + CurrentZ) * dt;
            st.T += dt;
            // knock-down / capsize: flagged with the rig near the water, cleared once she is back up; the dynamics never stop
            st.Ph = WrapPi(st.Ph);
            double ah = Math.Abs(st.Ph);
            if (ah > 80 * D2R) st.Capsized = true; else if (st.Capsized && ah < 30 * D2R) st.Capsized = false;

            st.OmegaMax = Math.Max(Math.Sqrt(_kHeave / my), Math.Max(Math.Sqrt(_kRoll / Ix), Math.Sqrt(_kPitch / Iz)));
        }

        void FillRealismOut(SimOutput o, double dt, double wetArea)
        {
            if (!(dt > 0)) { ComputeInertia(); UpdateAddedMass(0, wetArea); }
            var st = St;
            o.Ixx = _ixx; o.Iyaw = _iyy; o.Ipitch = _izz;
            o.AddedSurge = st.MaSurge; o.AddedHeave = st.MaHeave; o.AddedSway = st.MaSway;
            o.AddedRoll = st.MaRoll; o.AddedYaw = st.MaYaw; o.AddedPitch = st.MaPitch; o.AddedSwayRoll = st.MaSwayRoll;
            o.Substeps = _substeps; o.ClampHits = _clampHits;
            o.ResidDrag = _residDrag; o.CeHeight = _ceForce > 1e-6 ? _ceMoment / _ceForce : 0; o.FrictionDrag = _fricDrag; o.WetArea = wetArea;
            o.CeX = Math.Abs(_ceXF) > 1 ? _ceXM / _ceXF : 0; o.ClrX = Math.Abs(_clrF) > 1 ? _clrM / _clrF : 0;   // centres of pressure of the side forces (0 when there is none)
            o.Gz = _gzM * (st.Ph > 0 ? 1 : st.Ph < 0 ? -1 : 0) / (Boat.Mass.Total * G); o.RudderStall = _rudStall;
            o.Regime = o.Flight > 0.5 ? 3 : o.PlaneLift > 0.3 * Boat.Mass.Total * G ? 2 : o.Fr > 0.4 ? 1 : 0;
        }

        static void ClearRealismOut(SimOutput o)
        {
            o.Ixx = o.Iyaw = o.Ipitch = 0;
            o.AddedSurge = o.AddedHeave = o.AddedSway = o.AddedRoll = o.AddedYaw = o.AddedPitch = o.AddedSwayRoll = 0;
            o.Substeps = 0; o.ClampHits = 0;
            o.ResidDrag = o.FrictionDrag = o.WetArea = o.CeHeight = o.CeX = o.ClrX = o.Gz = 0; o.Regime = 0; o.RudderStall = false;
        }
    }
}
