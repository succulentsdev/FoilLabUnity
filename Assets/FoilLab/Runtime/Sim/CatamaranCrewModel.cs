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

        public CatamaranCrewStance Stance { get; private set; } = CatamaranCrewStance.OnTrampoline;
        public int ActiveSide { get; private set; } = 1;       // +1 starboard, -1 port
        public double ForeAftNorm { get; private set; }        // [-1 aft, +1 bow]
        public double LateralNorm { get; private set; }        // [-1 port rail, +1 starboard rail]
        public double TrapezeExtension { get; private set; }   // [0 crouched at rail, 1 full outboard wire]
        public double WireBlend { get; private set; }          // [0 stowed, 1 hooked on active trapeze wire]
        public double CrouchBlend { get; private set; }        // [0 upright, 1 crouched]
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
        double _edgeHoldT, _inboardHoldT;
        int _lastSimTackSide = 1;
        int _crossTargetSide = 1;
        bool _crossReengage;
        bool _pullingInFromTrapeze;
        CatamaranCrewStance _crossResumeStance = CatamaranCrewStance.Hiking;

        public void Reset(BoatParams boat, int tackSide, CrewMode initialMode = CrewMode.Tramp, double initialCrewX = -0.6)
        {
            ActiveSide = tackSide < 0 ? -1 : 1;
            _lastSimTackSide = ActiveSide;
            ForeAftNorm = Clamp(Finite(initialCrewX, -0.6), -1.0, 1.0);
            IsCrossing = false;
            _pullingInFromTrapeze = false;
            CrouchBlend = 0.0;
            _edgeHoldT = 0.0;
            _inboardHoldT = 0.0;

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

        public void SetStance(CatamaranCrewStance stance, int? side = null)
        {
            IsCrossing = false;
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

            if (cmd.AutoCrossOnTack && simTackSide != 0 && tack != _lastSimTackSide)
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

            if (cmd.InteractTrapeze)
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
                    Stance = CatamaranCrewStance.Hiking;
                    LateralNorm = ActiveSide * 0.85;
                    TrapezeExtension = 0.0;
                    _inboardHoldT = 0.0;
                }
                else if (nearWireNow)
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

            if (dt > 0.0)
            {
                bool trapRailRelative = Stance == CatamaranCrewStance.Trapeze && !IsCrossing && cmd.RailRelativeTrapeze;
                if (!trapRailRelative && Math.Abs(fa) > 1e-3)
                    ForeAftNorm = Clamp(ForeAftNorm + fa * ForeAftSpeed * dt, -1.0, 1.0);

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
                            if (Math.Abs(lat) > 1e-3)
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
                            if (cmd.CrouchPressed || cmd.CrouchHeld) _pullingInFromTrapeze = true;

                            if (trapRailRelative)
                            {
                                // Facing inboard across tramp: starboard D (+1) -> bow, A (-1) -> stern; port A (-1) -> bow, D (+1) -> stern
                                double walkDir = ActiveSide * lat;
                                if (Math.Abs(walkDir) > 1e-3)
                                    ForeAftNorm = Clamp(ForeAftNorm + walkDir * ForeAftSpeed * dt, -1.0, 1.0);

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
                double wk = 1.0 - Math.Exp(-dt / 0.14);
                WireBlend += (wantWire - WireBlend) * wk;

                double wantCrouch = (cmd.CrouchHeld || _pullingInFromTrapeze) ? 1.0 : 0.0;
                double ck = 1.0 - Math.Exp(-dt / 0.08);
                CrouchBlend += (wantCrouch - CrouchBlend) * ck;
            }

            UpdateHounds(boat);
            ComputeTargets(boat, out double tx, out double ty, out double tz);

            if (dt > 1e-5)
            {
                double nextPx = _px, nextPy = _py, nextPz = _pz;
                CameraModel.CritStep(ref nextPx, ref _vx, tx, OmegaFore, dt);
                CameraModel.CritStep(ref nextPy, ref _vy, ty, OmegaFore, dt);
                CameraModel.CritStep(ref nextPz, ref _vz, tz, OmegaLat, dt);

                double dpx = Clamp(nextPx - _px, -MaxSpeedFore * dt, MaxSpeedFore * dt);
                double dpz = Clamp(nextPz - _pz, -MaxSpeedLat * dt, MaxSpeedLat * dt);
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
        }

        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
        static double Finite(double v, double d = 0.0) => double.IsNaN(v) || double.IsInfinity(v) ? d : v;
    }
}
