// CatamaranCrewModel.cs — Pure C# 2D trampoline, rail-hiking, trapeze-wire, fore/aft trim, and smooth tack-crossing model
// for small beach catamarans (Hobie 14, Hobie 16, Nacra 17). Allocates nothing in Step().
using System;

namespace FoilLab.Sim
{
    public enum CatamaranCrewStance { OnTrampoline = 0, Hiking = 1, Trapeze = 2 }

    public struct CatamaranCrewCommand
    {
        /// <summary>+1 forward toward bow (W) on tramp/hike, or pull-in (+W) / lean-out (-S) when RailRelativeTrapeze is set.</summary>
        public double ForeAftInput;
        /// <summary>+1 starboard (D), -1 port (A) on tramp/hike; or facing-inboard rail walk (+D/-A) when RailRelativeTrapeze is set.</summary>
        public double LateralInput;
        /// <summary>Legacy direct toggle (hooks windward wire regardless of rail distance).</summary>
        public bool ToggleTrapeze;
        /// <summary>Contextual interact button (E): hooks when near a hull rail/wire, or unhooks when trapezed.</summary>
        public bool InteractTrapeze;
        /// <summary>Held crouch input (Ctrl): lowers crew on tramp/hike and pulls in from trapeze to unhook.</summary>
        public bool CrouchHeld;
        /// <summary>Single-frame crouch press (Ctrl down): starts pulling in off trapeze until unhooked or cancelled.</summary>
        public bool CrouchPressed;
        /// <summary>True to use facing-inboard A/D rail walk and W/S wire lean while trapezed.</summary>
        public bool RailRelativeTrapeze;
        public bool CrossTrampoline;
        public bool AutoCrossOnTack;
        /// <summary>Rail-locked scheme: hiking and trapeze never leave the rail (W/S slide fore/aft; the trapeze hangs out unless Ctrl crouches
        /// it in), WASD walks the trampoline with snappy acceleration, and E takes / leaves the tiller. Off = the legacy scheme.</summary>
        public bool RailLock;
        /// <summary>Boat speed (kt): from Crew.XMinFastKt the crew may walk back past the trampoline to the corner casting.</summary>
        public double BoatSpeedKt;
        /// <summary>Single-frame: step off the rail onto the trampoline (RailLock, hiking only).</summary>
        public bool StepOffRail;
        /// <summary>Single-frame E on the trampoline: take the tiller when standing at it, or let go (RailLock).</summary>
        public bool TillerInteract;
        /// <summary>The player is looking at the tiller (or, with no model to look at, standing at its station): E may grab it.</summary>
        public bool TillerTarget;
        /// <summary>Auto-crew lean (RailLock only; UseAutoLean off = the keys decide), 0..1. 0 sat out on the rail (hiked), 1 fully out on the wire. The crew moves to it at once: the caller rate-limits it.</summary>
        public bool UseAutoLean;
        public double AutoLean;
    }

    public sealed class CatamaranCrewModel
    {
        public const double WireHookLateralThreshold = 0.45;

        public double ForeAftSpeed { get; set; } = 1.35;
        public double LateralSpeed { get; set; } = 1.65;
        public double WireExtendSpeed { get; set; } = 1.35;
        public double WireRetractSpeed { get; set; } = 2.60;
        public double OmegaLat { get; set; } = 6.5;
        public double OmegaFore { get; set; } = 7.0;
        public double MaxSpeedLat { get; set; } = 2.6;
        public double MaxSpeedFore { get; set; } = 2.0;

        // Free walking on the trampoline (RailLock scheme): velocity ramps in ~0.1 s and stops in ~0.06 s, and the position follower is stiff,
        // so the crew answers the keys at once rather than gliding (the legacy integrate-then-critically-damp pair lagged ~0.4 s)
        public double WalkOmega { get; set; } = 60.0;
        public double WalkSpeedFore { get; set; } = 3.6;   // m/s along the trampoline (deck walking is 4.3)
        public double WalkSpeedLat { get; set; } = 3.2;    // m/s across it
        public double WalkAccelTime { get; set; } = 0.001;   // keys move you at once
        public double WalkBrakeTime { get; set; } = 0.001;
        public const double TillerForeAftNorm = -0.92;
        public const double TrapezeHangExtension = 0.85;
        /// <summary>The crew's lean now, 0..1: 0 = sat out on the rail (hiked), 1 = fully out on the trapeze wire. Only these two positions.</summary>
        public double LeanLevel => IsCrossing || Stance != CatamaranCrewStance.Trapeze ? 0.0
            : Clamp(TrapezeExtension / TrapezeHangExtension, 0.0, 1.0);

        public bool AtTiller { get; private set; }
        public bool NearTiller { get; private set; }

        public CatamaranCrewStance Stance { get; private set; } = CatamaranCrewStance.OnTrampoline;
        public int ActiveSide { get; private set; } = 1;       // +1 starboard, -1 port
        public double ForeAftNorm { get; private set; }        // [-1 aft, +1 bow]
        public double LateralNorm { get; private set; }        // [-1 port rail, +1 starboard rail]
        public double TrapezeExtension { get; private set; }   // [0 crouched at rail, 1 full outboard wire]
        public double WireBlend { get; private set; }          // [0 stowed, 1 hooked on active trapeze wire]
        public double CrouchBlend { get; private set; }        // [0 upright, 1 crouched]
        // Stepping in off the wire (the player's crew, RailLock): a short keyed move from the crouched wire spot to sat on the rail.
        // StepIn runs 0 -> 1 (-1 = not stepping): crouched still (to StepLegStart), the lead (forward) leg onto the trampoline, then the
        // trailing leg, then down onto the rail. The body follows a fixed path, not a spring, so first person rides it exactly.
        public const double StepInSeconds = 0.9, StepLegStart = 0.25, StepLegTime = 0.25, StepTrailLag = 0.22;
        public double StepIn { get; private set; } = -1;
        public bool SteppingIn => StepIn >= 0;
        /// <summary>Lead / trailing leg progress 0 (on the rail edge, as on the wire) -> 1 (planted on the trampoline).</summary>
        public double StepLeadLeg => SteppingIn ? Smooth01((StepIn - StepLegStart) / StepLegTime) : 0;
        public double StepTrailLeg => SteppingIn ? Smooth01((StepIn - StepLegStart - StepTrailLag) / StepLegTime) : 0;
        /// <summary>Where the feet were on the wire when the step began (boat-local, web frame).</summary>
        public V3 StepFromFeet { get; private set; }
        V3 _stepFrom;
        static double Smooth01(double t) { t = t < 0 ? 0 : t > 1 ? 1 : t; return t * t * (3 - 2 * t); }
        public bool IsCrouching => CrouchBlend > 0.2;
        public bool IsCrossing { get; private set; }
        public bool CanHookTrapeze { get; private set; }
        public int PromptWireSide { get; private set; }        // +1 starboard wire, -1 port wire, 0 hidden
        public bool WirePromptVisible => PromptWireSide != 0;

        public V3 Pos { get; private set; }
        public V3 Vel { get; private set; }
        public V3 FeetLocal { get; private set; }
        public V3 HarnessHookLocal { get; private set; }
        public V3 HoundsLocal { get; private set; }
        public V3 PromptAnchorLocal { get; private set; }

        double _px, _py, _pz, _vx, _vy, _vz;
        double _edgeHoldT, _inboardHoldT, _walkVF, _walkVL;
        int _lastSimTackSide = 1;
        int _crossTargetSide = 1;
        bool _crossReengage;
        bool _pullingInFromTrapeze;
        CatamaranCrewStance _crossResumeStance = CatamaranCrewStance.Hiking;

        public void Reset(BoatParams boat, int tackSide, CrewMode initialMode = CrewMode.Tramp, double initialCrewX = -0.6)
        {
            StepIn = -1;
            ActiveSide = tackSide < 0 ? -1 : 1;
            _lastSimTackSide = ActiveSide;
            ForeAftNorm = Clamp(Finite(initialCrewX, -0.6), -1.0, 1.0);
            IsCrossing = false;
            _pullingInFromTrapeze = false;
            CrouchBlend = 0.0;
            _edgeHoldT = 0.0;
            _inboardHoldT = 0.0;
            AtTiller = false;
            _walkVF = _walkVL = 0.0;

            if (initialMode == CrewMode.Trapeze)
            {
                Stance = CatamaranCrewStance.Trapeze;
                LateralNorm = ActiveSide;
                TrapezeExtension = 0.85;
                WireBlend = 1.0;
            }
            else if (initialMode == CrewMode.Hike)
            {
                Stance = CatamaranCrewStance.Hiking;
                LateralNorm = ActiveSide;
                TrapezeExtension = 0.0;
                WireBlend = 0.0;
            }
            else
            {
                Stance = CatamaranCrewStance.OnTrampoline;
                LateralNorm = ActiveSide * 0.65;
                TrapezeExtension = 0.0;
                WireBlend = 0.0;
            }

            UpdateHounds(boat);
            ComputeTargets(boat, out double tx, out double ty, out double tz);
            _px = tx; _py = ty; _pz = tz;
            _vx = _vy = _vz = 0.0;
            Pos = new V3(_px, _py, _pz);
            Vel = V3.Zero;
            UpdateKinematics(boat);
        }

        /// <summary>Sit the crew on the given rail (hiking, full out) from wherever they are; the follower glides them there.</summary>
        public void SnapToRail(int side)
        {
            IsCrossing = false;
            _pullingInFromTrapeze = false;
            AtTiller = false;
            ActiveSide = side < 0 ? -1 : 1;
            Stance = CatamaranCrewStance.Hiking;
            LateralNorm = ActiveSide;
            _walkVF = _walkVL = 0.0;
        }

        public void SetStance(CatamaranCrewStance stance, int? side = null)
        {
            IsCrossing = false;
            AtTiller = false;
            _pullingInFromTrapeze = false;
            if (side.HasValue && side.Value != 0) ActiveSide = side.Value < 0 ? -1 : 1;
            Stance = stance;
            if (stance == CatamaranCrewStance.Trapeze)
            {
                LateralNorm = ActiveSide;
                if (TrapezeExtension < 0.25) TrapezeExtension = 0.80;
            }
            else if (stance == CatamaranCrewStance.Hiking)
            {
                LateralNorm = ActiveSide * Math.Max(0.75, Math.Abs(LateralNorm));
            }
        }

        public void SetNormalizedPosition(double foreAftNorm, double lateralNorm, double trapezeExt = 0.85)
        {
            ForeAftNorm = Clamp(Finite(foreAftNorm, 0.0), -1.0, 1.0);
            LateralNorm = Clamp(Finite(lateralNorm, 0.0), -1.0, 1.0);
            TrapezeExtension = Clamp(Finite(trapezeExt, 0.85), 0.0, 1.0);
            if (Math.Abs(LateralNorm) > 0.05) ActiveSide = LateralNorm >= 0.0 ? 1 : -1;
        }

        public void BeginCross(int targetSide, bool reengageOnOtherSide = true)
        {
            int tgt = targetSide < 0 ? -1 : 1;
            if (tgt == ActiveSide && !IsCrossing && Stance != CatamaranCrewStance.OnTrampoline) return;
            _crossResumeStance = Stance == CatamaranCrewStance.Trapeze ? CatamaranCrewStance.Trapeze : CatamaranCrewStance.Hiking;
            _crossTargetSide = tgt;
            _crossReengage = reengageOnOtherSide && Stance != CatamaranCrewStance.OnTrampoline;
            IsCrossing = true;
            _pullingInFromTrapeze = false;
            if (Stance == CatamaranCrewStance.Trapeze) Stance = CatamaranCrewStance.Hiking;
            _edgeHoldT = 0.0;
            _inboardHoldT = 0.0;
        }

        public void Step(BoatParams boat, int simTackSide, in CatamaranCrewCommand cmd, double dt)
        {
            if (boat == null) return;
            int tack = simTackSide < 0 ? -1 : 1;

            if (cmd.AutoCrossOnTack && simTackSide != 0 && tack != _lastSimTackSide
                && !(cmd.RailLock && Stance == CatamaranCrewStance.OnTrampoline))   // walking the trampoline, you stay where you stand
            {
                if (Stance == CatamaranCrewStance.Trapeze || (Stance == CatamaranCrewStance.Hiking && ActiveSide != tack))
                    BeginCross(tack, reengageOnOtherSide: true);
                else if (Stance == CatamaranCrewStance.OnTrampoline && Math.Sign(LateralNorm) == _lastSimTackSide)
                    BeginCross(tack, reengageOnOtherSide: false);
            }
            _lastSimTackSide = tack;

            if (cmd.CrossTrampoline)
                BeginCross(-ActiveSide, reengageOnOtherSide: Stance != CatamaranCrewStance.OnTrampoline);

            double fa = Clamp(Finite(cmd.ForeAftInput, 0.0), -1.0, 1.0);
            double lat = Clamp(Finite(cmd.LateralInput, 0.0), -1.0, 1.0);
            bool nearWireNow = !IsCrossing && Stance != CatamaranCrewStance.Trapeze
                && (Stance == CatamaranCrewStance.Hiking || Math.Abs(LateralNorm) >= WireHookLateralThreshold);

            bool railLock = cmd.RailLock;
            if (railLock)
            {
                if (Stance != CatamaranCrewStance.OnTrampoline) AtTiller = false;
                if (AtTiller)
                {
                    if (cmd.TillerInteract || IsCrossing) AtTiller = false;   // E lets go
                }
                else if (cmd.TillerInteract && cmd.TillerTarget && Stance == CatamaranCrewStance.OnTrampoline && !IsCrossing)
                {
                    AtTiller = true;
                    _walkVF = _walkVL = 0.0;
                }
                if (cmd.StepOffRail && Stance == CatamaranCrewStance.Hiking && !IsCrossing)
                {
                    Stance = CatamaranCrewStance.OnTrampoline;
                    LateralNorm = ActiveSide * 0.78;
                    _edgeHoldT = 0.0;
                    _walkVF = _walkVL = 0.0;
                }
                if (AtTiller) { fa = 0.0; lat = 0.0; }
            }
            else AtTiller = false;
            bool walkNow = railLock && Stance == CatamaranCrewStance.OnTrampoline && !IsCrossing && !AtTiller;

            // E hooks the trapeze from the rail only; walking the trampoline, E is the tiller / jib (the controller routes it)
            if (cmd.InteractTrapeze && !(railLock && Stance == CatamaranCrewStance.OnTrampoline && !IsCrossing))
            {
                _pullingInFromTrapeze = false;
                if (IsCrossing)
                {
                    if (_crossReengage || Math.Abs(LateralNorm) >= WireHookLateralThreshold)
                    {
                        _crossReengage = !_crossReengage;
                        _crossResumeStance = _crossReengage ? CatamaranCrewStance.Trapeze : CatamaranCrewStance.Hiking;
                    }
                }
                else if (Stance == CatamaranCrewStance.Trapeze)
                {
                    if (railLock) { StepIn = 0; _stepFrom = new V3(_px, _py, _pz); StepFromFeet = FeetLocal; }   // the player's crew steps in, leg by leg
                    Stance = CatamaranCrewStance.Hiking;
                    LateralNorm = ActiveSide * 0.85;
                    TrapezeExtension = 0.0;
                    _inboardHoldT = 0.0;
                }
                else if (nearWireNow && !SteppingIn)
                {
                    int side = Stance == CatamaranCrewStance.Hiking ? ActiveSide : (LateralNorm >= 0.0 ? 1 : -1);
                    ActiveSide = side;
                    Stance = CatamaranCrewStance.Trapeze;
                    LateralNorm = side;
                    if (TrapezeExtension < 0.25) TrapezeExtension = 0.80;
                    _edgeHoldT = 0.0;
                    _inboardHoldT = 0.0;
                }
            }
            else if (cmd.ToggleTrapeze)
            {
                _pullingInFromTrapeze = false;
                if (IsCrossing)
                {
                    _crossReengage = !_crossReengage;
                    _crossResumeStance = _crossReengage ? CatamaranCrewStance.Trapeze : CatamaranCrewStance.Hiking;
                }
                else if (Stance == CatamaranCrewStance.Trapeze)
                {
                    Stance = CatamaranCrewStance.Hiking;
                    LateralNorm = ActiveSide * 0.85;
                    TrapezeExtension = 0.0;
                    _inboardHoldT = 0.0;
                }
                else
                {
                    int side = Math.Abs(LateralNorm) >= 0.15 ? (LateralNorm >= 0 ? 1 : -1) : tack;
                    ActiveSide = side;
                    Stance = CatamaranCrewStance.Trapeze;
                    LateralNorm = side;
                    if (TrapezeExtension < 0.25) TrapezeExtension = 0.80;
                    _edgeHoldT = 0.0;
                    _inboardHoldT = 0.0;
                }
            }

            // Auto-crew: sat out on the rail (hiked) or out on the trapeze wire. Lean 0..1 is the wire extension: the weight moves out along the wire
            bool autoLean = railLock && cmd.UseAutoLean && !IsCrossing && !SteppingIn && !AtTiller && Stance != CatamaranCrewStance.OnTrampoline;
            double leanCrouch = 0.0;
            if (autoLean)
            {
                double L = Clamp(Finite(cmd.AutoLean, 0.0), 0.0, 1.0);
                if (Stance != CatamaranCrewStance.Trapeze && L >= 0.02)
                {   // hook on
                    Stance = CatamaranCrewStance.Trapeze; LateralNorm = ActiveSide; _inboardHoldT = 0.0;
                }
                else if (Stance == CatamaranCrewStance.Trapeze && L < 0.005)
                {   // unhook back onto the rail
                    Stance = CatamaranCrewStance.Hiking; LateralNorm = ActiveSide; TrapezeExtension = 0.0; _inboardHoldT = 0.0;
                }
                if (Stance == CatamaranCrewStance.Trapeze) TrapezeExtension = L * TrapezeHangExtension;
            }

            if (dt > 0.0)
            {
                bool trapRailRelative = Stance == CatamaranCrewStance.Trapeze && !IsCrossing && cmd.RailRelativeTrapeze;
                double nMin = AftNormMin(boat, cmd.BoatSpeedKt);
                if (ForeAftNorm < nMin) ForeAftNorm = MoveToward(ForeAftNorm, nMin, 0.6 * dt);   // slowed down: step back onto the trampoline
                if (walkNow)
                {   // WASD walk: accelerate to speed fast, brake faster, so the crew follows the keys at once
                    var wprof = SmallCatBuoyancy.ProfileFor(boat.Id);
                    double halfX = Math.Max(0.3, (Clamp(boat.Crew.XMax, -0.2, boat.Hull.HalfLength * 0.70) - Clamp(boat.Crew.XMin, -boat.Hull.HalfLength * 0.85, 0.0)) * 0.5);
                    double halfZ = Math.Max(0.3, wprof != null ? wprof.TrampHalfZ : Math.Max(0.4, boat.Hull.CentreZ - 0.08));
                    double sF = WalkSpeedFore / halfX, sL = WalkSpeedLat / halfZ;   // m/s of walking, as normalised units per second
                    _walkVF = Approach(_walkVF, fa * sF, sF / (Math.Abs(fa) > 1e-3 ? WalkAccelTime : WalkBrakeTime) * dt);
                    _walkVL = Approach(_walkVL, lat * sL, sL / (Math.Abs(lat) > 1e-3 ? WalkAccelTime : WalkBrakeTime) * dt);
                    ForeAftNorm = Clamp(ForeAftNorm + _walkVF * dt, Math.Min(nMin, ForeAftNorm), 1.0);
                    LateralNorm = Clamp(LateralNorm + _walkVL * dt, -1.0, 1.0);
                }
                else
                {
                    _walkVF = _walkVL = 0.0;
                    if (railLock && AtTiller)
                    {   // standing at the tiller: settle on the station
                        ForeAftNorm = MoveToward(ForeAftNorm, TillerForeAftNorm, 1.8 * dt);
                        LateralNorm = MoveToward(LateralNorm, 0.0, 1.8 * dt);
                    }
                    else if (!trapRailRelative && Math.Abs(fa) > 1e-3)
                        ForeAftNorm = Clamp(ForeAftNorm + fa * ForeAftSpeed * dt, Math.Min(nMin, ForeAftNorm), 1.0);
                }

                if (IsCrossing)
                {
                    _pullingInFromTrapeze = false;
                    double tgtLat = _crossTargetSide * 0.80;
                    double dir = Math.Sign(tgtLat - LateralNorm);
                    double step = LateralSpeed * 1.45 * dt;
                    if (Math.Abs(tgtLat - LateralNorm) <= step)
                    {
                        LateralNorm = tgtLat;
                        ActiveSide = _crossTargetSide;
                        IsCrossing = false;
                        if (_crossReengage)
                        {
                            Stance = _crossResumeStance;
                            if (Stance == CatamaranCrewStance.Trapeze)
                            {
                                LateralNorm = ActiveSide;
                                if (TrapezeExtension < 0.25) TrapezeExtension = 0.80;
                            }
                        }
                        else
                        {
                            Stance = CatamaranCrewStance.OnTrampoline;
                        }
                    }
                    else
                    {
                        LateralNorm += dir * step;
                        if (Math.Abs(LateralNorm) > 0.05) ActiveSide = LateralNorm >= 0 ? 1 : -1;
                    }
                }
                else
                {
                    switch (Stance)
                    {
                        case CatamaranCrewStance.OnTrampoline:
                            _pullingInFromTrapeze = false;
                            if (Math.Abs(lat) > 1e-3 && !walkNow)
                                LateralNorm = Clamp(LateralNorm + lat * LateralSpeed * dt, -1.0, 1.0);
                            if (Math.Abs(LateralNorm) > 0.10) ActiveSide = LateralNorm >= 0 ? 1 : -1;
                            bool pushingEdge = !cmd.CrouchHeld && Math.Abs(lat) > 0.25 && Math.Sign(lat) == Math.Sign(LateralNorm) && Math.Abs(LateralNorm) >= 0.995;
                            if (pushingEdge)
                            {
                                _edgeHoldT += dt;
                                if (_edgeHoldT >= 0.12)
                                {
                                    ActiveSide = lat >= 0 ? 1 : -1;
                                    Stance = CatamaranCrewStance.Hiking;
                                    LateralNorm = ActiveSide;
                                    _edgeHoldT = 0.0;
                                }
                            }
                            else _edgeHoldT = 0.0;
                            break;

                        case CatamaranCrewStance.Hiking:
                        {
                            _pullingInFromTrapeze = false;
                            if (railLock) { LateralNorm = ActiveSide; break; }   // sat on the rail, fully out; W/S slide you along it
                            double inb = -ActiveSide * lat;   // positive = pushing inboard toward centerline
                            if (Math.Abs(lat) > 1e-3)
                                LateralNorm = Clamp(LateralNorm + lat * LateralSpeed * dt, -1.0, 1.0);
                            if (inb > 0.1 && LateralNorm * ActiveSide < 0.35)
                            {
                                Stance = CatamaranCrewStance.OnTrampoline;
                                _inboardHoldT = 0.0;
                            }
                            else if (LateralNorm * ActiveSide < 0.35)
                            {
                                LateralNorm = ActiveSide * 0.35;
                            }
                            break;
                        }

                        case CatamaranCrewStance.Trapeze:
                        {
                            LateralNorm = ActiveSide;
                            if (railLock)
                            {   // hung out on the wire; Ctrl crouches (draws you in toward the rail), release to hang out again; E unhooks
                                _pullingInFromTrapeze = false;
                                if (!autoLean)
                                    TrapezeExtension = MoveToward(TrapezeExtension, cmd.CrouchHeld ? 0.0 : TrapezeHangExtension,
                                        (cmd.CrouchHeld ? WireRetractSpeed : WireExtendSpeed) * dt);
                                _inboardHoldT = 0.0;
                                break;
                            }
                            if (cmd.CrouchPressed || cmd.CrouchHeld) _pullingInFromTrapeze = true;

                            if (trapRailRelative)
                            {
                                // Facing inboard across tramp: starboard D (+1) -> bow, A (-1) -> stern; port A (-1) -> bow, D (+1) -> stern
                                double walkDir = ActiveSide * lat;
                                if (Math.Abs(walkDir) > 1e-3)
                                    ForeAftNorm = Clamp(ForeAftNorm + walkDir * ForeAftSpeed * dt, Math.Min(nMin, ForeAftNorm), 1.0);

                                if (fa < -0.25) _pullingInFromTrapeze = false;
                            }
                            else if (ActiveSide * lat > 0.25)
                            {
                                _pullingInFromTrapeze = false;
                            }

                            if (_pullingInFromTrapeze)
                            {
                                TrapezeExtension = Clamp(TrapezeExtension - WireRetractSpeed * dt, 0.0, 1.0);
                                if (TrapezeExtension <= 0.04)
                                {
                                    _pullingInFromTrapeze = false;
                                    TrapezeExtension = 0.0;
                                    Stance = CatamaranCrewStance.OnTrampoline;
                                    LateralNorm = ActiveSide * 0.78;
                                    _inboardHoldT = 0.0;
                                }
                            }
                            else if (trapRailRelative)
                            {
                                // W (+1) pulls in toward rail, S (-1) extends out on wire without unhooking
                                double extDir = -fa;
                                if (Math.Abs(extDir) > 1e-3)
                                    TrapezeExtension = Clamp(TrapezeExtension + extDir * WireExtendSpeed * dt, 0.0, 1.0);
                                _inboardHoldT = 0.0;
                            }
                            else
                            {
                                double outDir = ActiveSide * lat;
                                if (Math.Abs(outDir) > 1e-3)
                                    TrapezeExtension = Clamp(TrapezeExtension + outDir * WireExtendSpeed * dt, 0.0, 1.0);
                                if (outDir < -0.25 && TrapezeExtension <= 0.01)
                                {
                                    _inboardHoldT += dt;
                                    if (_inboardHoldT >= 0.25)
                                    {
                                        Stance = CatamaranCrewStance.Hiking;
                                        LateralNorm = ActiveSide * 0.85;
                                        _inboardHoldT = 0.0;
                                    }
                                }
                                else _inboardHoldT = 0.0;
                            }
                            break;
                        }
                    }
                }

                double wantWire = Stance == CatamaranCrewStance.Trapeze && !IsCrossing ? 1.0 : 0.0;
                double wk = railLock ? 1.0 : 1.0 - Math.Exp(-dt / 0.14);   // the player's crew (RailLock): no easing, the pose is there at once
                WireBlend += (wantWire - WireBlend) * wk;

                double wantCrouch = autoLean ? leanCrouch : (cmd.CrouchHeld || _pullingInFromTrapeze) ? 1.0 : 0.0;
                if (SteppingIn) wantCrouch = Math.Max(wantCrouch, StepIn < StepLegStart ? 1.0 : 1.0 - Smooth01((StepIn - StepLegStart) / (1.0 - StepLegStart)));   // crouched, rising as you sit
                double ck = railLock ? 1.0 : 1.0 - Math.Exp(-dt / 0.08);
                CrouchBlend += (wantCrouch - CrouchBlend) * ck;
            }

            UpdateHounds(boat);
            ComputeTargets(boat, out double tx, out double ty, out double tz);

            if (railLock && dt > 1e-5)
            {   // the player's crew: the body is where the keys put it, no follower lag and no glide between stances (first person rides it)
                if (SteppingIn)
                {   // stepping in off the wire: a fixed path from the crouched wire spot to the rail seat, dipping as the legs come across
                    StepIn = Stance == CatamaranCrewStance.Hiking && !IsCrossing ? StepIn + dt / StepInSeconds : -1;
                    if (StepIn >= 1) StepIn = -1;
                    else if (StepIn >= 0)
                    {
                        double move = Smooth01((StepIn - StepLegStart * 0.5) / (1.0 - StepLegStart * 0.5)), dip = Math.Sin(Math.PI * Math.Min(1.0, StepIn / 0.85));
                        tx = _stepFrom.x + (tx - _stepFrom.x) * move;
                        tz = _stepFrom.z + (tz - _stepFrom.z) * move;
                        ty = _stepFrom.y + (ty - _stepFrom.y) * Smooth01(StepIn) - 0.08 * dip;
                    }
                }
                _vx = (tx - _px) / dt; _vy = (ty - _py) / dt; _vz = (tz - _pz) / dt;
                _px = tx; _py = ty; _pz = tz;
            }
            else if (dt > 1e-5)
            {
                double nextPx = _px, nextPy = _py, nextPz = _pz;
                double omF = walkNow || railLock ? WalkOmega : OmegaFore, omL = walkNow ? WalkOmega : OmegaLat;   // rail slide is as crisp as walking
                CameraModel.CritStep(ref nextPx, ref _vx, tx, omF, dt);
                CameraModel.CritStep(ref nextPy, ref _vy, ty, OmegaFore, dt);
                CameraModel.CritStep(ref nextPz, ref _vz, tz, omL, dt);

                double capF = walkNow || railLock ? Math.Max(MaxSpeedFore, WalkSpeedFore * 1.3) : MaxSpeedFore;   // the legacy 2 m/s cap would clip a real walk
                double capL = walkNow ? Math.Max(MaxSpeedLat, WalkSpeedLat * 1.3) : MaxSpeedLat;
                double dpx = Clamp(nextPx - _px, -capF * dt, capF * dt);
                double dpz = Clamp(nextPz - _pz, -capL * dt, capL * dt);
                _px += dpx; _vx = dpx / dt;
                _py = nextPy;
                _pz += dpz; _vz = dpz / dt;
                _px = Clamp(_px, tx - 0.6, tx + 0.6);
            }
            else
            {
                _px = tx; _py = ty; _pz = tz;
                _vx = _vy = _vz = 0.0;
            }

            Pos = new V3(_px, _py, _pz);
            Vel = new V3(_vx, _vy, _vz);
            UpdateKinematics(boat);
        }

        public DirectCrewInput ToDirectCrewInput(BoatParams boat) => new DirectCrewInput
        {
            Active = true,
            X = _px,
            Y = _py,
            Z = _pz,
            Lever = Math.Abs(_pz),
            Side = Math.Abs(_pz) > 0.05 ? (_pz >= 0 ? 1 : -1) : ActiveSide,
            Mode = Stance == CatamaranCrewStance.Trapeze ? CrewMode.Trapeze : Stance == CatamaranCrewStance.Hiking ? CrewMode.Hike : CrewMode.Tramp,
            Stance = (int)Stance,
            ForeAftNorm = ForeAftNorm,
            LateralNorm = LateralNorm,
            WireExtension = TrapezeExtension,
            Crouch = CrouchBlend,
            TrapezeHooked = Stance == CatamaranCrewStance.Trapeze && !IsCrossing,
            CanHookTrapeze = CanHookTrapeze,
        };

        public V3 StowedWireRingLocal(BoatParams boat, int side)
        {
            UpdateHounds(boat);
            int s = side < 0 ? -1 : 1;
            if (string.Equals(boat.Id, "hobie", StringComparison.OrdinalIgnoreCase))
            {
                // Matches HobieRig.cs Shroud = { -0.15, 0.47, ±1.16 } and 0.78 lerp
                const double t = 0.78;
                double sx = HoundsLocal.x + (-0.15 - HoundsLocal.x) * t;
                double sy = HoundsLocal.y + (0.47 - HoundsLocal.y) * t;
                double sz = HoundsLocal.z + (s * 1.16 - HoundsLocal.z) * t - s * 0.04;
                return new V3(sx, sy, sz);
            }

            var prof = SmallCatBuoyancy.ProfileFor(boat.Id);
            double railZ = prof != null ? prof.RailZ : boat.Hull.CentreZ + 0.08;
            double tramY = boat.Hull.TramY > 0.1 ? boat.Hull.TramY : boat.Hull.DeckY + 0.1;
            double shX = boat.Rig.MastX - 0.65;
            double shY = boat.Hull.DeckY + 0.02;
            double shZ = s * (railZ + 0.04);
            double x = HoundsLocal.x + (shX - HoundsLocal.x) * 0.78;
            double y = Clamp(HoundsLocal.y + (shY - HoundsLocal.y) * 0.78, tramY + 0.85, tramY + 1.25);
            double z = HoundsLocal.z + (shZ - HoundsLocal.z) * 0.78 - s * 0.05;
            return new V3(x, y, z);
        }

        public V3 WireRingLocal(BoatParams boat, int side)
        {
            int s = side < 0 ? -1 : 1;
            V3 stowed = StowedWireRingLocal(boat, s);
            double w = s == ActiveSide ? Clamp(WireBlend, 0.0, 1.0) : 0.0;
            return new V3(
                stowed.x + (HarnessHookLocal.x - stowed.x) * w,
                stowed.y + (HarnessHookLocal.y - stowed.y) * w,
                stowed.z + (HarnessHookLocal.z - stowed.z) * w);
        }

        void UpdateHounds(BoatParams boat)
        {
            double hy = boat.Rig.HoundsY > 0.1 ? boat.Rig.HoundsY : Math.Max(1.0, boat.Rig.MastTopY * 0.80);
            HoundsLocal = new V3(boat.Rig.MastX, hy, 0.0);
        }

        void ComputeTargets(BoatParams boat, out double x, out double y, out double z)
        {
            var prof = SmallCatBuoyancy.ProfileFor(boat.Id);
            double xMin = Clamp(boat.Crew.XMin, -boat.Hull.HalfLength * 0.85, 0.0);
            double xMax = Clamp(boat.Crew.XMax, -0.2, boat.Hull.HalfLength * 0.70);
            x = xMin + (xMax - xMin) * ((ForeAftNorm + 1.0) * 0.5);

            double trampZ = prof != null ? prof.TrampHalfZ : Math.Max(0.4, boat.Hull.CentreZ - 0.08);
            double railZ = prof != null ? prof.RailZ : boat.Hull.CentreZ + 0.08;
            double hikeZ = Math.Max(railZ, boat.Crew.LeverHike);
            double trapZ = Math.Max(hikeZ + 0.35, boat.Crew.LeverTrapeze);
            double tramY = boat.Hull.TramY > 0.1 ? boat.Hull.TramY : boat.Hull.DeckY + 0.1;

            if (Stance == CatamaranCrewStance.OnTrampoline || IsCrossing)
            {
                z = Clamp(LateralNorm, -1.0, 1.0) * trampZ;
                y = tramY + 0.36 - 0.04 * (1.0 - Math.Abs(Clamp(LateralNorm, -1.0, 1.0))) - 0.18 * CrouchBlend;
            }
            else if (Stance == CatamaranCrewStance.Hiking)
            {
                double u = Clamp((Math.Abs(LateralNorm) - 0.35) / 0.65, 0.0, 1.0);
                double hz = trampZ + (hikeZ - trampZ) * u;
                double crouchZ = hz + (trampZ * 0.88 - hz) * CrouchBlend;
                z = ActiveSide * crouchZ;
                y = tramY + 0.34 - 0.04 * u - 0.16 * CrouchBlend;
            }
            else
            {
                double crouchZ = Math.Max(railZ + 0.18, hikeZ + 0.10);
                double ext = Clamp(TrapezeExtension, 0.0, 1.0);
                z = ActiveSide * (crouchZ + (trapZ - crouchZ) * ext);
                y = tramY + 0.38 - 0.16 * ext - 0.10 * CrouchBlend;
            }
        }

        void UpdateKinematics(BoatParams boat)
        {
            var prof = SmallCatBuoyancy.ProfileFor(boat.Id);
            double railZ = prof != null ? prof.RailZ : boat.Hull.CentreZ + 0.08;
            double deckY = Math.Max(boat.Hull.DeckY, boat.Hull.TramY);
            if (Stance == CatamaranCrewStance.Trapeze && !IsCrossing)
            {
                FeetLocal = new V3(_px, deckY, ActiveSide * railZ);
                HarnessHookLocal = new V3(_px, _py - 0.05, _pz - ActiveSide * 0.14);
            }
            else
            {
                double footZ = Math.Abs(_pz) > 0.35 ? _pz - Math.Sign(_pz) * 0.35 : _pz;
                FeetLocal = new V3(_px, deckY - 0.04, footZ);
                HarnessHookLocal = new V3(_px, _py - 0.06, _pz);
            }

            CanHookTrapeze = Stance != CatamaranCrewStance.Trapeze && !IsCrossing
                && (Stance == CatamaranCrewStance.Hiking || Math.Abs(LateralNorm) >= WireHookLateralThreshold);
            if (Stance == CatamaranCrewStance.Trapeze && !IsCrossing)
                PromptWireSide = ActiveSide;
            else if (CanHookTrapeze)
                PromptWireSide = Stance == CatamaranCrewStance.Hiking ? ActiveSide : (LateralNorm >= 0.0 ? 1 : -1);
            else
                PromptWireSide = 0;

            PromptAnchorLocal = PromptWireSide != 0 ? WireRingLocal(boat, PromptWireSide) : Pos;

            NearTiller = Stance == CatamaranCrewStance.OnTrampoline && !IsCrossing
                && ForeAftNorm <= -0.60 && Math.Abs(LateralNorm) <= 0.45;
        }

        /// <summary>The tiller station (boat-local): on the centreline at the aft end of the trampoline.</summary>
        public V3 TillerAnchorLocal(BoatParams boat)
        {
            double xMin = Clamp(boat.Crew.XMin, -boat.Hull.HalfLength * 0.85, 0.0);
            double xMax = Clamp(boat.Crew.XMax, -0.2, boat.Hull.HalfLength * 0.70);
            double x = xMin + (xMax - xMin) * ((TillerForeAftNorm + 1.0) * 0.5);
            double tramY = boat.Hull.TramY > 0.1 ? boat.Hull.TramY : boat.Hull.DeckY + 0.1;
            return new V3(x - 0.15, tramY + 0.75, 0.0);
        }

        /// <summary>The aftmost ForeAftNorm allowed: -1 (Crew.XMin) normally; at Crew.XMinFastKt and up, past -1 to Crew.XMinFast
        /// (the rear corner casting). Fades over the last knot so the limit has no step.</summary>
        public static double AftNormMin(BoatParams boat, double speedKt)
        {
            var c = boat.Crew;
            if (!c.XMinFast.HasValue) return -1.0;
            double xMin = Clamp(c.XMin, -boat.Hull.HalfLength * 0.85, 0.0), xMax = Clamp(c.XMax, -0.2, boat.Hull.HalfLength * 0.70);
            double xFast = Math.Max(c.XMinFast.Value, -boat.Hull.HalfLength * 0.85);
            double ext = 2 * Math.Max(0, xMin - xFast) / Math.Max(0.1, xMax - xMin);
            return -1.0 - ext * Clamp(speedKt - (c.XMinFastKt - 1), 0, 1);
        }

        static double Approach(double v, double target, double maxDelta)
            => target > v ? Math.Min(v + maxDelta, target) : Math.Max(v - maxDelta, target);
        static double MoveToward(double v, double target, double maxDelta) => Approach(v, target, maxDelta);

        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
        static double Finite(double v, double d = 0.0) => double.IsNaN(v) || double.IsInfinity(v) ? d : v;
    }
}
