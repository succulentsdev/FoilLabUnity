// AiSailorController.cs — a tactical sailor for one AI boat. Reads the boat's own FoilSim and commands only what the player has:
// the built-in helmsman's target TWA (Ctl.Twa) and tack side, main / jib sheets (at the player's Full-assist trim table and the same
// 60 %/s sheet rate), crew position, jib furl and auto-rake — real physics, no speed boosts, no rail-following.
//   Pre-start : reach back and forth below the line, then one timed run-in that reaches the line right as the gun fires (never early).
//   Upwind    : VMG angle with an online hill climb, tack on the laylines (starboard layline for the port-rounded windward mark),
//               hysteresis (minimum gap + distance) so it never oscillates.
//   Downwind  : VMG gybe angle, gybe on the laylines to the leeward gate.
//   Rules     : Rule 10 / 11 / 12 keep-clear manoeuvres and a Rule 14 last-resort turn-away (RaceRules).
//   Recovery  : in-irons escape, capsize reset.
// Pure C#, no engine dependency, no allocation per tick (preallocated patch / buffers, no LINQ, no closures).
using System;

namespace FoilLab.Sim
{
    public enum AiMode { PreStart, Upwind, Downwind, Maneuver, Recover, Capsized, Parked }

    public sealed class AiSailorController
    {
        const double SheetRate = 60;                 // %/s: ManualHelm's auto-trimmers (r = 60 * dt)
        public const double SheetSeconds = 100.0 / SheetRate;   // full sheet travel, the player's time
        const int DecideEvery = 6;                   // ticks (20 Hz at 120 Hz)
        const int RingN = 96;

        readonly RaceBoat B; readonly RaceDirector D; readonly FoilSim Sim; readonly AiSkillProfile S;
        RaceRng _rng;
        readonly ControlPatch _patch = new ControlPatch();
        readonly ResetOptions _reset = new ResetOptions { Controls = new ControlPatch() };

        // exposed for the HUD / tests
        public AiMode Mode { get; private set; } = AiMode.PreStart;
        public RuleKind LastRule { get; private set; }
        public int Tacks, Gybes, IronsRecoveries, Capsizes, RuleActions;
        public double UpAngle, DnAngle;

        // commands
        double _cmdTwa = 90, _tgtTwa = 90, _cmdMain = 70, _cmdJib = 70;
        CrewMode _cmdCrew = CrewMode.Hike;
        double _wander;                               // slow trim error (percent)
        int _tick;

        // ring of (twa, puff) for the trim lag and the gust reaction delay
        readonly double[] _twaRing = new double[RingN], _puffRing = new double[RingN]; int _ringI;

        // maneuvers
        enum Man { None, Tack, Gybe }
        Man _man; int _manStage, _manTo; double _manPost, _manT, _manSpeed0;
        double _lastManT = -1e9, _lastManX, _lastManZ; bool _planned; double _planAt; int _planKind;   // 1 tack, 2 gybe
        double _planPost; int _planTo;

        // sensing
        double _vzF, _lowSpeedT, _capT, _recoverT; int _recoverSide;
        double _avoidTwa, _avoidEase;                 // smoothed Rule offsets
        double _gustSeen;
        bool _rounding; double _layJit;
        double _adaptT, _adaptV, _adaptN, _adaptLast = -1e9, _adaptDir = 1;

        // start
        double _startAim, _holdZOff, _xTarget; bool _approach;

        public AiSailorController(RaceBoat boat, RaceDirector director, AiSkill skill, uint seed)
        {
            B = boat; D = director; Sim = boat.Sim; S = AiSkillProfile.For(skill); _rng = new RaceRng(seed * 2654435761u + 17u);
            double tws = Sim.Ctl.Tws; AiPolar.Prior(Sim.Boat.Id, tws, out UpAngle, out DnAngle);
            UpAngle += _rng.Gauss() * 0.5; DnAngle += _rng.Gauss() * 0.5; _upPrior = UpAngle; _dnPrior = DnAngle;
            _startAim = S.StartMarginSec + _rng.Gauss() * S.StartJitterSec;
            if (_startAim < 0.3) _startAim = 0.3;
            _holdZOff = 34 + 8 * (boat.Index % 3) + _rng.Range(0, 8);
            _xTarget = _rng.Next();
            _apSide = (boat.Index & 1) == 0 ? 1 : -1;
            _cmdTwa = _tgtTwa = 90; _cmdMain = _cmdJib = 70;
        }

        // ------------------------------------------------------------------ per tick
        public void Update(double dt)
        {
            var st = Sim.St; var o = Sim.Out; double now = D.Clock;
            if (st.Capsized)
            {
                Mode = AiMode.Capsized; _capT += dt;
                if (_capT > 3.0) { Capsizes++; ResetUpright(); _capT = 0; }
                return;
            }
            _capT = 0;
            if (Mode == AiMode.Capsized) Mode = AiMode.Upwind;
            if (B.Finished(D.Course)) { Mode = AiMode.Parked; Park(dt); Send(); return; }

            _vzF += (B.Vz - _vzF) * Math.Min(1, dt * 2);
            if (_tick % DecideEvery == 0)
            {
                _ringI = (_ringI + 1) % RingN; _twaRing[_ringI] = RaceMath.TwaDeg(B.Psi); _puffRing[_ringI] = o.Puff;
                Decide(DecideEvery * dt);
            }
            _tick++;
            Execute(dt);
            Send();
        }

        // ------------------------------------------------------------------ decisions (20 Hz)
        void Decide(double dt)
        {
            double now = D.Clock; var C = D.Course;
            double w = RaceMath.WrapPi(B.Psi + Math.PI / 2), twa = Math.Abs(w) * RaceMath.R2D;
            int side = RaceMath.TackOf(B.Psi);

            // in irons: slow and head to wind (not on purpose)
            bool deliberate = Mode == AiMode.PreStart && _approach;
            if (Mode != AiMode.Recover && !(_man == Man.Tack && _manStage == 0) && !deliberate)
            {
                if (twa < 32 && Sim.St.U < 0.9) _lowSpeedT += dt; else _lowSpeedT = Math.Max(0, _lowSpeedT - dt);
                if (_lowSpeedT > 2.6) { BeginRecover(side); }
            }
            if (Mode == AiMode.Recover) { RecoverStep(dt, twa); return; }

            UpdateAdapt(dt, twa);
            Avoid(out double aTwa, out double aEase, out bool aTack);
            _avoidTwa += (aTwa - _avoidTwa) * Math.Min(1, dt * 6); _avoidEase += (aEase - _avoidEase) * Math.Min(1, dt * 6);

            if (_man != Man.None) { ManeuverStep(dt, twa); return; }

            int stage = B.NavStage;
            if (B.Start == StartStatus.Ocs || (stage < 0 && now >= 0 && B.Z > C.LineZ)) { OcsReturn(dt, twa, side); return; }   // over early, or started round the end: back below the line
            if (stage < 0 && now < 0.5 && !(now >= 0 && B.Start == StartStatus.PreStart && B.Z > C.LineZ)) { PreStart(dt, twa, side, aTack); return; }
            bool upwind = stage < 0 || (stage & 1) == 0 || stage >= C.FinishStage;
            Mode = upwind ? AiMode.Upwind : AiMode.Downwind;
            if (upwind) UpwindPlan(dt, twa, side, stage, aTack); else DownwindPlan(dt, twa, side, stage);
            ShoreGuard(side);
        }

        // ---- upwind: VMG angle + layline logic
        void UpwindPlan(double dt, double twa, int side, int stage, bool avoidTack)
        {
            var C = D.Course; double now = D.Clock;
            C.StageTarget(stage < 0 ? C.FinishStage : stage, out double tx, out double tz);
            double ang = Math.Max(24, UpAngle + S.AngleErrorDeg * Math.Sign(_wander + 1e-9) * 0.5);
            double t = Math.Tan(ang * RaceMath.D2R), dz = tz - B.Z;
            double lo, hi; bool port = stage >= 0 && stage < C.FinishStage && (stage & 1) == 0;
            if (port && B.Progress >= 2) { _tgtTwa = Math.Min(DnAngle, 150); _rounding = true; return; }   // clear above and to windward of the mark: bear away round it
            _rounding = false;
            double sd = S.LaylineStandoffM, corr = Math.Max(30, Math.Min(0.22 * C.Length, dz * t * 0.9));
            bool tackNow = false; int to = -side;
            if (dz < 8)
            {   // at the target height: aim straight at it
                _tgtTwa = ang; return;
            }
            double As = B.X + dz * t, Ap = B.X - dz * t;
            if (port)
            {   // windward mark left to port: fetch on starboard tack along the starboard layline
                double xt = tx - Math.Max(10, B.Length * 1.4);
                if (side < 0) tackNow = As <= xt - sd - 6;
                else tackNow = (B.X >= tx + corr && dz > 80) || (As > xt + 30 && dz < 70 && dz > 20);
            }
            else
            {   // the line: tack when the other tack would fetch its middle (a lead for the turn), else at the sailing corridor's edge
                double lead = 8 + _layJit;
                if (side > 0) tackNow = (Ap >= tx - lead && dz > 20) || B.X >= C.CenterX + corr + dz * t * 0.25;
                else tackNow = (As <= tx + lead && dz > 20) || B.X <= C.CenterX - corr - dz * t * 0.25;
            }
            bool gapOk = now - _lastManT > S.MinTackGapSec && Dist(B.X, B.Z, _lastManX, _lastManZ) > 25;
            if (avoidTack && now - _lastManT > 6 && _man == Man.None) { tackNow = true; gapOk = true; }
            _tgtTwa = ang;
            if (tackNow && gapOk) Plan(1, to, ang, now);
            else _planned = false;
            if (_planned && now >= _planAt) { _planned = false; BeginTack(_planTo, _planPost); }
        }

        void DownwindPlan(double dt, double twa, int side, int stage)
        {
            var C = D.Course; double now = D.Clock;
            C.StageTarget(stage, out double tx, out double tz);
            double ang = Math.Min(176, DnAngle - S.AngleErrorDeg * 0.5 * Math.Sign(_wander + 1e-9));
            double t = Math.Tan((180 - ang) * RaceMath.D2R), dz = B.Z - tz;
            double lo = C.GateX0 + 8, hi = C.GateX1 - 8, sd = S.LaylineStandoffM;
            double corr = Math.Max(30, Math.Min(0.22 * C.Length, dz * t * 0.9));
            if (dz < 8) { _tgtTwa = ang; return; }
            double As = B.X + dz * t, Ap = B.X - dz * t;
            double lead = 8 + _layJit; bool gybeNow;
            if (side > 0) gybeNow = Ap >= tx - lead || B.X >= tx + corr;
            else gybeNow = As <= tx + lead || B.X <= tx - corr;
            if (dz < 110)
            {   // the last stretch: steer straight at the middle of the gate (a gybe first if she is pointing across it)
                double rx = tx - B.X, rz = tz - B.Z, psiD = Math.Atan2(-rz, rx);
                double twaD = Math.Abs(RaceMath.WrapPi(psiD + Math.PI / 2)) * RaceMath.R2D;
                _tgtTwa = RaceMath.Clamp(twaD, 100, 178); gybeNow = false;
                if (RaceMath.TackOf(psiD) != side && Math.Abs(rx) > 14 && dz > 25 && now - _lastManT > 6) gybeNow = true;
                if (!(gybeNow && now - _lastManT > 6)) { return; }
            }
            bool gapOk = dz < 110 || (now - _lastManT > S.MinTackGapSec && Dist(B.X, B.Z, _lastManX, _lastManZ) > 30);
            if (dz >= 110) _tgtTwa = ang;
            if (gybeNow && gapOk) Plan(2, -side, ang, now); else _planned = false;
            if (_planned && now >= _planAt) { _planned = false; BeginGybe(_planTo, _planPost); }
        }

        void Plan(int kind, int to, double post, double now)
        {
            if (_planned && _planKind == kind) return;
            _planned = true; _planKind = kind; _planTo = to; _planPost = post; _layJit = _rng.Gauss() * S.LaylineStandoffM * 0.25;
            _planAt = now + Math.Abs(_rng.Gauss()) * S.ManeuverJitterSec;
        }

        void ShoreGuard(int side)
        {
            if (_man != Man.None || D.Clearance == null) return;
            double dx, dz; RaceMath.Dir(B.Psi, out dx, out dz);
            double look = 28 + 4 * B.Speed;
            if (D.Clearance(B.X + dx * look, B.Z + dz * look) < D.ShoreSafe && D.Clock - _lastManT > 5)
            {
                bool up = Mode == AiMode.Upwind;
                if (up) { _planned = false; BeginTack(-side, UpAngle); } else if (Mode == AiMode.Downwind) { _planned = false; BeginGybe(-side, DnAngle); }
            }
        }

        // ---- maneuvers
        void BeginTack(int to, double post)
        {
            _man = Man.Tack; _manStage = 0; _manTo = to; _manPost = post; _manT = 0; _manSpeed0 = Sim.St.U; Mode = AiMode.Maneuver;
        }
        void BeginGybe(int to, double post)
        {
            _man = Man.Gybe; _manStage = 0; _manTo = to; _manPost = post; _manT = 0; _manSpeed0 = Sim.St.U; Mode = AiMode.Maneuver;
        }
        void EndManeuver(bool tack)
        {
            if (tack) Tacks++; else Gybes++;
            _man = Man.None; _lastManT = D.Clock; _lastManX = B.X; _lastManZ = B.Z; Mode = AiMode.Upwind; _adaptLast = -1e9;
        }
        void ManeuverStep(double dt, double twa)
        {
            _manT += dt;
            if (_man == Man.Tack)
            {
                if (_manStage == 0)
                {
                    _tgtTwa = 12;
                    if (twa < 22) { Sim.SetTackSide(_manTo); _manStage = 1; }
                    else if (_manT > 7) { _man = Man.None; BeginRecover(RaceMath.TackOf(B.Psi)); }
                }
                else
                {
                    _tgtTwa = _manPost;
                    int cur = RaceMath.TackOf(B.Psi);
                    if ((cur == _manTo && twa >= _manPost - 5) || _manT > 14) EndManeuver(true);
                }
            }
            else
            {
                if (_manStage == 0)
                {
                    _tgtTwa = 179;
                    if (twa > 166) { Sim.SetTackSide(_manTo); _manStage = 1; }
                    else if (_manT > 14) { Sim.SetTackSide(_manTo); _manStage = 1; }
                }
                else
                {
                    _tgtTwa = _manPost;
                    int cur = RaceMath.TackOf(B.Psi);
                    if ((cur == _manTo && twa <= _manPost + 6) || _manT > 14) EndManeuver(false);
                }
            }
        }

        // ---- pre-start
        void PreStart(double dt, double twa, int side, bool avoidTack)
        {
            Mode = AiMode.PreStart; var C = D.Course; double tg = -D.Clock;   // seconds to the gun
            double d = C.LineZ - B.Z;                                           // + below the line
            double ang = Math.Max(26, UpAngle), tn = Math.Tan(ang * RaceMath.D2R);
            double xLo = C.CommX + 14, xHi = C.PinX - 14;
            if (B.Speed > _vMax && D.Clock < -2) _vMax = B.Speed;
            double xT = RaceMath.Lerp(xLo + 0.15 * (xHi - xLo), xHi - 0.15 * (xHi - xLo), _xTarget);
            if (!_approach)
            {
                // reach slowly back and forth around the point from which a straight close-hauled run crosses the line at xT
                double hz = C.LineZ - _holdZOff, dHold = _holdZOff;
                double xStart = xT - _apSide * dHold * tn;
                _tgtTwa = RaceMath.Clamp(90 + RaceMath.Clamp((B.Z - hz) * -0.25, -12, 12), 70, 112);   // too high -> bear away; too low -> head up
                if (tg > D.PreStartSeconds - 9) _holdScale = 1;     // the first seconds at full power teach her the boat's speed
                else
                {
                    double vHold = Math.Max(1.6, 0.34 * _vMax);
                    _holdScale = RaceMath.Clamp(_holdScale + RaceMath.Clamp((vHold - B.Speed) * 0.05, -0.04, 0.04), 0.15, 1);
                }
                _preSheetScale = _holdScale;
                double vzClose = Math.Max(1.0, 0.45 * _vMax);
                double accel = B.Length > 10 ? 9 : 4, tackPad = side != _apSide ? 6 : 0;
                double tcEst = Math.Max(0, d) / vzClose;
                if (tg <= tcEst + accel + tackPad + _startAim)
                {
                    _approach = true; _approachT = 0;
                    if (side != _apSide && D.Clock - _lastManT > 3) { _lastManT = D.Clock; BeginTack(_apSide, ang); }
                    return;
                }
                bool wrongWay = (side > 0 && B.X > xStart + 38) || (side < 0 && B.X < xStart - 38);
                if (D.Clearance != null)
                {
                    double dx, dz; RaceMath.Dir(B.Psi, out dx, out dz);
                    if (D.Clearance(B.X + dx * 50, B.Z + dz * 50) < D.ShoreSafe) wrongWay = true;
                }
                if ((wrongWay || (avoidTack && tg > 14)) && D.Clock - _lastManT > 8 && tg > tcEst + accel + tackPad + 6) { _lastManT = D.Clock; BeginTack(-side, 90); }
                return;
            }
            // final run-in: aim to cross at gun + aim
            _approachT += dt;
            double vz = Math.Max(0.35, _vzF), vzClose2 = Math.Max(1.0, 0.45 * _vMax);
            if (_approachT < 6) { double k0 = _approachT / 6; vz = Math.Max(vz, 0.7 * vzClose2 * (1 - k0) + vz * k0); }
            double tc = Math.Max(0, d) / vz, tAim = tg + _startAim, e = tc - tAim;
            double u = Math.Max(0, Sim.St.U), stop = u * u / 2.0 + 3.5;
            _tgtTwa = ang; _preSheetScale = 1.0;
            if (_vzF > 0.8)
            {   // steer the crossing point toward the chosen spot on the line (head up to shed sideways drift, bear away to gain it)
                double xcNow = B.X + (B.Vx / Math.Max(0.3, B.Vz)) * Math.Max(0, d);
                double over = RaceMath.TackOf(B.Psi) * (xcNow - xT);
                _tgtTwa = ang - RaceMath.Clamp(0.12 * over, -6, 8);
            }
            if (e < -0.8)
            {
                double k = RaceMath.Clamp(-e / 6, 0, 1);
                _tgtTwa = Math.Max(30, ang - 9 * k); _preSheetScale = 1 - 0.8 * k;
            }
            else if (e > 1.5) _tgtTwa = ang + 4;
            if (tg > 0.3 && d < stop) { _tgtTwa = Math.Max(ang - 4, 36); _preSheetScale = 0.5; }          // inside the stopping distance: stall her
            if (tg > 0.3 && d < 2.0) { _tgtTwa = Math.Max(ang - 6, 34); _preSheetScale = 0.4; }
        }
        double _preSheetScale = 1, _holdScale = 1, _vMax, _approachT; int _apSide = 1;

        void OcsReturn(double dt, double twa, int side)
        {   // bear away to a reach and head for the middle of the line's pre-start side
            Mode = AiMode.PreStart; _approach = false; _preSheetScale = 0.9;
            var C = D.Course; double toCenter = C.CenterX - B.X;
            _tgtTwa = 118;
            if (Math.Abs(toCenter) > 8 && Math.Sign(toCenter) != side && D.Clock - _lastManT > 8 && B.Z > C.LineZ - 5) { _lastManT = D.Clock; if (twa < 100) BeginTack(-side, 118); else BeginGybe(-side, 118); }
        }

        // ---- recovery
        void BeginRecover(int side) { Mode = AiMode.Recover; _recoverT = 0; _recoverSide = side; _man = Man.None; _planned = false; IronsRecoveries++; _lowSpeedT = 0; Sim.SetTackSide(side); }
        void RecoverStep(double dt, double twa)
        {
            _recoverT += dt; _tgtTwa = 78; _preSheetScale = 0.35;
            if (Sim.St.U > 1.8 && twa > 60 || _recoverT > 8) { Mode = AiMode.Upwind; _preSheetScale = 1; _lastManT = D.Clock; }
        }
        void ResetUpright()
        {
            var c = _reset.Controls; c.Twa = 90; c.MainSheet = 60; c.JibSheet = 60; c.CrewMode = CrewMode.Trapeze; c.AutoRake = true;
            _reset.U0 = 2; _reset.Px = B.X; _reset.Pz = B.Z; _reset.TackSide = RaceMath.TackOf(B.Psi);
            double t = Sim.St.T; Sim.Reset(_reset); Sim.St.T = t;
            _cmdTwa = _tgtTwa = 90; _cmdMain = _cmdJib = 60; _man = Man.None; _planned = false; Mode = AiMode.Upwind; _lastManT = D.Clock;
        }
        void Park(double dt)
        {   // after the finish: sail off gently on a reach with eased sheets
            _tgtTwa = 95; _preSheetScale = 0.5;
            _cmdTwa = RaceMath.Approach(_cmdTwa, _tgtTwa, 20 * dt);
            RaceMath.Trim(_cmdTwa, out double m, out double j); _cmdMain = RaceMath.Approach(_cmdMain, m * 0.6, SheetRate * dt); _cmdJib = RaceMath.Approach(_cmdJib, j * 0.6, SheetRate * dt);
            if (D.Course != null && D.Clearance != null) { double dx, dz; RaceMath.Dir(B.Psi, out dx, out dz); if (D.Clearance(B.X + dx * 80, B.Z + dz * 80) < D.ShoreSafe) _tgtTwa = 140; }
        }

        // ---- online VMG-angle adaptation (Pro / Grand Prix only): a slow, bounded hill climb around the class prior
        double _upPrior, _dnPrior;
        void UpdateAdapt(double dt, double twa)
        {
            if (S.AdaptStepDeg <= 0 || (Mode != AiMode.Upwind && Mode != AiMode.Downwind) || _man != Man.None || _rounding) { _adaptT = 0; _adaptV = 0; _adaptN = 0; return; }
            if (D.Clock - _lastManT < 8 || D.Clock < 0) { _adaptT = 0; _adaptV = 0; _adaptN = 0; return; }
            _adaptT += dt; _adaptV += (Mode == AiMode.Upwind ? _vzF : -_vzF) * dt; _adaptN += dt;
            if (_adaptT < 16) return;
            double v = _adaptV / Math.Max(1e-3, _adaptN); bool up = Mode == AiMode.Upwind;
            if (_adaptMode == up && _adaptLast > 0.5)
            {
                if (v < _adaptLast * 0.97) _adaptDir = -_adaptDir;      // clearly worse: turn round
                else if (v < _adaptLast * 1.01) _adaptDir = 0;          // flat: leave it
                else if (_adaptDir == 0) _adaptDir = 1;
            }
            else _adaptDir = 1;
            _adaptMode = up; _adaptLast = v;
            if (up) UpAngle = RaceMath.Clamp(UpAngle + _adaptDir * S.AdaptStepDeg, _upPrior - 7, _upPrior + 7);
            else DnAngle = RaceMath.Clamp(DnAngle + _adaptDir * S.AdaptStepDeg, _dnPrior - 9, Math.Min(172, _dnPrior + 6));
            _adaptT = 0; _adaptV = 0; _adaptN = 0;
        }
        bool _adaptMode;

        // ---- Rules 10 / 11 / 12 / 14
        void Avoid(out double dTwa, out double ease, out bool wantTack)
        {
            dTwa = 0; ease = 0; wantTack = false;
            var fleet = D.Boats; int n = D.Count; int s = RaceMath.TackOf(B.Psi);
            RuleKind worst = RuleKind.None; double worstU = 0;
            for (int j = 0; j < n; j++)
            {
                var o = fleet[j]; if (o == B || o.Finished(D.Course)) continue;
                double rx = o.X - B.X, rz = o.Z - B.Z, dist = Math.Sqrt(rx * rx + rz * rz);
                double len = Math.Max(B.Length, o.Length);
                if (dist > 14 * len + 30) continue;
                double rvx = o.Vx - B.Vx, rvz = o.Vz - B.Vz;
                RaceRules.Cpa(rx, rz, rvx, rvz, 10, out double t, out double miss);
                double clear = (1.5 * len + 3) * S.SeparationScale;
                double closing = dist > 1e-3 ? -(rx * rvx + rz * rvz) / dist : 0;
                if (miss > clear * 1.5 && dist > clear * 1.3) continue;
                if (closing < 0.15 && dist > clear * 1.3) continue;
                double urgency = RaceMath.Clamp(1 - miss / (clear * 1.5), 0, 1) * RaceMath.Clamp(1.15 - t / 9, 0.15, 1);
                var row = RaceRules.Assess(B.X, B.Z, B.Psi, o.X, o.Z, o.Psi, len);
                if (row.MeKeepClear)
                {
                    switch (row.Rule)
                    {
                        case RuleKind.PortStarboard:
                        {   // does she cross ahead of him? then duck astern (bear away) or, upwind with room, tack away
                            double ax = -(rx + rvx * t), az = -(rz + rvz * t);
                            double aheadOfHim = RaceMath.Ahead(o.Psi, ax, az);
                            double duck = aheadOfHim > -0.5 * len ? 38 * urgency + 6 : 8 * urgency;
                            double twaNow = RaceMath.TwaDeg(B.Psi);
                            dTwa += twaNow < 168 ? duck : -duck;
                            ease += 12 * urgency;
                            if (Mode == AiMode.Upwind && t > 6.5 && dist > 6 * len && _rng.Next() < S.TackAvoidProb * 0.05 && aheadOfHim > 0) wantTack = true;
                            break;
                        }
                        case RuleKind.WindwardLeeward: dTwa -= 14 * urgency; ease += 22 * urgency; break;
                        case RuleKind.ClearAstern: dTwa -= 9 * urgency; ease += 10 * urgency; break;
                    }
                    if (urgency > worstU) { worstU = urgency; worst = row.Rule; }
                }
                if (RaceRules.Imminent(dist, t, miss, len))
                {   // Rule 14: whoever, turn away (starboard turn lowers the TWA on starboard tack, raises it on port)
                    double lat = RaceMath.Starboard(B.Psi, rx, rz); double turnStbd = lat > 0 ? -1 : 1;
                    dTwa += -s * turnStbd * 28; ease += 25; worst = RuleKind.AvoidContact; worstU = 1;
                }
            }
            LastRule = worst; if (worst != RuleKind.None && worstU > 0.35) RuleActions++;
            dTwa = RaceMath.Clamp(dTwa, -26, 42); ease = RaceMath.Clamp(ease, 0, 40);
        }

        // ------------------------------------------------------------------ per-tick execution

        void Execute(double dt)
        {
            var st = Sim.St; var o = Sim.Out;
            bool man = _man != Man.None;
            double target = _tgtTwa;
            if (!man && Mode != AiMode.Recover && Mode != AiMode.PreStart) target += _avoidTwa;
            else if (Mode == AiMode.PreStart) target += _avoidTwa * 0.8;
            target = RaceMath.Clamp(target, man && _man == Man.Tack && _manStage == 0 ? 3 : 14, 179.5);
            double agile = TurnRate();
            double rate = man ? agile * ManeuverRateK : (Mode == AiMode.Recover ? agile : agile * (_rounding ? 0.3 : 0.55));
            if (Mode == AiMode.Upwind && !man && _tgtTwa < 100) rate = agile * 0.45;     // small corrections off the wind
            _cmdTwa = RaceMath.Approach(_cmdTwa, target, rate * dt);

            // sheets: the player's trim table at the (lagged) true wind angle, same rate
            double twaTrim = LagTwa(S.TrimLagSec);
            RaceMath.Trim(twaTrim, out double tm, out double tj);
            double twNow = RaceMath.TwaDeg(B.Psi);
            bool tacking = _man == Man.Tack;
            if (twNow < 35 && !tacking) tm = 20 + (tm - 20) * Math.Max(0, (twNow - 20) / 15);
            if (tacking) { tm = Math.Max(tm, 90); tj = Math.Max(tj, 90); }   // sheets stay hard in through a tack: easing them is what stalls her in irons
            if (_tick % DecideEvery == 0) _wander += (_rng.Gauss() * S.TrimErrorPct * 0.45 - _wander) * 0.05;
            double scale = Mode == AiMode.PreStart || Mode == AiMode.Recover ? _preSheetScale : 1;
            double gust = GustEase();
            double ease = _avoidEase + gust + (_man == Man.Gybe ? 30 : 0);
            if (tacking) { scale = 1; ease = 0; }
            tm = RaceMath.Clamp(tm * scale + _wander - ease, 0, 100); tj = RaceMath.Clamp(tj * scale + _wander * 0.8 - ease, 0, 100);
            _cmdMain = RaceMath.Approach(_cmdMain, tm, SheetRate * dt); _cmdJib = RaceMath.Approach(_cmdJib, tj, SheetRate * dt);

            // crew placement by feel (CourseAutopilot.CrewByFeel): tramp / hike / trapeze from the side force, heel error and roll rate
            _crewDwell += dt;
            if (_crewDwell > 0.4)
            {
                int sd = st.TackSide; double heelLee = -o.Roll * sd * RaceMath.R2D, rateLee = -st.P * sd * RaceMath.R2D;
                double heelTgt = RaceMath.Lerp(4, -1, RaceMath.Clamp((twNow - 100) / 75, 0, 1));
                var cr = Sim.Boat.Crew; double arm = Sim.Boat.Rig.MainCE.y + 1.0, wt = Math.Max(30, Sim.Boat.Mass.Crew) * 9.81;
                double want = Math.Max(0, o.SideF) * arm / wt + 0.08 * (heelLee - heelTgt) + 0.04 * rateLee;
                int k = (int)_cmdCrew;
                if (k < 2 && want > (cr.Lever((CrewMode)k) + cr.Lever((CrewMode)(k + 1))) / 2 + 0.12) { k++; _crewDwell = 0; }
                else if (k > 0 && want < (cr.Lever((CrewMode)(k - 1)) + cr.Lever((CrewMode)k)) / 2 - 0.12) { k--; _crewDwell = 0; }
                if (k != (int)_cmdCrew) { _cmdCrew = (CrewMode)k; _crewDirty = true; }
            }
        }
        double _crewDwell;
        bool _crewDirty = true;

        public double ManeuverRateK = 0.9;
        double TurnRate()
        {
            // degrees per second the helm may slew the target: foilers and big boats turn their target slower
            double len = B.Length; double k = len > 12 ? 9 : len > 6 ? 16 : 28;
            return k * S.TurnRateScale;
        }
        double LagTwa(double lagSec)
        {
            int back = (int)Math.Round(lagSec / (DecideEvery / 120.0)); if (back >= RingN) back = RingN - 1;
            return _twaRing[((_ringI - back) % RingN + RingN) % RingN];
        }
        double GustEase()
        {
            int back = (int)Math.Round(S.GustReactionSec / (DecideEvery / 120.0)); if (back >= RingN) back = RingN - 1;
            double puff = _puffRing[((_ringI - back) % RingN + RingN) % RingN];
            return Math.Max(0, puff) * 22;
        }

        void Send()
        {
            var p = _patch;
            p.Twa = _cmdTwa; p.MainSheet = _cmdMain; p.JibSheet = _cmdJib; p.JibFurl = Mode == AiMode.Recover ? 0.6 : 1.0; p.AutoRake = true;
            p.CrewMode = _crewDirty ? (CrewMode?)_cmdCrew : null; _crewDirty = false;
            Sim.SetControls(p);
        }

        public double CommandedTwa => _cmdTwa;
        public double CommandedMain => _cmdMain;
        public bool InManeuver => _man != Man.None;
        static double Dist(double ax, double az, double bx, double bz) => Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
    }
}
