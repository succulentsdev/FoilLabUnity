// CameraModel.cs — Pure C# camera profiles, per-boat helm eye geometry, low-water / foil / free-orbit framing,
// speed-based FOV, horizon leveling, and wave-slam micro-shake (no UnityEngine dependency, shared by runtime & tests).
using System;
using System.Collections.Generic;

namespace FoilLab.Sim
{
    public enum CameraPoseMode { Sit, Pod, Stand }

    [Serializable]
    public sealed class BoatCameraProfile
    {
        public string ClassId;
        public CameraPoseMode PoseMode;
        public bool HasWire;
        public double HullLength, BeamOverall;
        public double HelmX, HelmRailZ, HelmDeckY, HelmEyeH;
        public double HelmHFov, HelmDipDeg, HelmLeeDeg;
        public double HelmRollShare, HelmPitchShare;
        public double ChaseScale;
        public double SpeedFovSpanKt;
        public double LowWaterX, LowWaterZ, LowWaterClearance, LowWaterMinClearance;
        public double FoilX, FoilMountZ, FoilTipY, FoilCamRadius;
        public double OrbitInitFwd, OrbitInitUp, OrbitInitSide, OrbitInitTgtY;
        public double MinOrbitDist, MaxOrbitDist;
    }

    public readonly struct HelmEyeResult
    {
        public readonly V3 EyeLocal;
        public readonly double DipDeg, LeeDeg, HFovDeg, RollShare, PitchShare;

        public HelmEyeResult(V3 eyeLocal, double dipDeg, double leeDeg, double hFovDeg, double rollShare, double pitchShare)
        {
            EyeLocal = eyeLocal;
            DipDeg = dipDeg;
            LeeDeg = leeDeg;
            HFovDeg = hFovDeg;
            RollShare = rollShare;
            PitchShare = pitchShare;
        }
    }

    public sealed class HorizonLeveler
    {
        public double OmegaRoll { get; set; } = 6.5;
        public double OmegaPitch { get; set; } = 7.5;
        public double RollRad { get; private set; }
        public double PitchRad { get; private set; }

        double _rollVel, _pitchVel;
        bool _init;

        public void Reset()
        {
            RollRad = PitchRad = 0.0;
            _rollVel = _pitchVel = 0.0;
            _init = false;
        }

        public void Step(double targetRollRad, double targetPitchRad, double dt)
        {
            double r = Finite(targetRollRad), p = Finite(targetPitchRad);
            if (!_init || dt <= 0.0)
            {
                RollRad = r; PitchRad = p;
                _rollVel = _pitchVel = 0.0;
                _init = true;
                return;
            }
            double cr = RollRad, cv = _rollVel;
            CameraModel.CritStep(ref cr, ref cv, r, OmegaRoll, dt);
            RollRad = Clamp(cr, -1.35, 1.35);
            _rollVel = cv;

            double cp = PitchRad, pv = _pitchVel;
            CameraModel.CritStep(ref cp, ref pv, p, OmegaPitch, dt);
            PitchRad = Clamp(cp, -0.75, 0.75);
            _pitchVel = pv;
        }

        public double EffectiveRollRad(int presetIndex, BoatCameraProfile profile)
        {
            if (profile == null) return 0.0;
            switch (presetIndex)
            {
                case CameraModel.PresetFpv: return RollRad * profile.HelmRollShare;
                case CameraModel.PresetFollow: return RollRad * 0.08;
                case CameraModel.PresetLowWater: return RollRad * 0.10;
                default: return 0.0;
            }
        }

        public double EffectivePitchRad(int presetIndex, BoatCameraProfile profile)
        {
            if (profile == null) return 0.0;
            return presetIndex == CameraModel.PresetFpv ? PitchRad * profile.HelmPitchShare : 0.0;
        }

        static double Finite(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0.0 : v;
        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }

    public sealed class WaveSlamShake
    {
        public double Trauma { get; private set; }
        public V3 Offset { get; private set; }
        public double PitchDeg { get; private set; }
        public double RollDeg { get; private set; }
        public double YawDeg { get; private set; }

        double _prevRide, _prevVy, _prevDepth, _prevFlight;
        bool _havePrev;
        double _dipY, _dipV;   // impact heave: a damped spring the slam kicks downward (the camera "lands" with the hull)

        /// <summary>A physics event (FoilSim.Events slam / splash): adds trauma (0–1) and kicks the impact heave spring down by
        /// up to `heave` m/s. Damped out in about half a second.</summary>
        public void Kick(double trauma, double heave)
        {
            Trauma = Clamp(Trauma + Math.Max(0, trauma), 0.0, 1.0);
            _dipV -= Clamp(heave, 0, 1.5);
        }

        public void Reset()
        {
            Trauma = 0.0;
            Offset = V3.Zero;
            PitchDeg = RollDeg = YawDeg = 0.0;
            _dipY = _dipV = 0.0;
            _prevRide = _prevVy = _prevDepth = _prevFlight = 0.0;
            _havePrev = false;
        }

        public void Step(SimOutput o, double dt, double t, int presetIndex, double intensity = 1.0)
        {
            if (o == null || dt <= 1e-5 || intensity <= 0.0)
            {
                Offset = V3.Zero;
                PitchDeg = RollDeg = YawDeg = 0.0;
                return;
            }

            double gain = ModeGain(presetIndex);
            double ride = Finite(o.Ride);
            double u = Math.Abs(Finite(o.U));
            double depth = Math.Max(0.0, Finite(o.HullDepthMax));
            double flight = Clamp(Finite(o.Flight), 0.0, 1.0);

            if (!_havePrev)
            {
                _prevRide = ride;
                _prevVy = 0.0;
                _prevDepth = depth;
                _prevFlight = flight;
                _havePrev = true;
                Trauma = 0.0;
                Offset = V3.Zero;
                PitchDeg = RollDeg = YawDeg = 0.0;
                return;
            }

            double dr = ride - _prevRide;
            double vy = Math.Abs(dr) < 1.5 ? dr / dt : _prevVy;
            double ay = (vy - _prevVy) / dt;
            double dDepth = depth - _prevDepth;

            // Detect hard wave slams or foil touchdowns (rapid upward deceleration or sudden hull impact at speed)
            bool wetOrNearSurface = depth > 0.03 || flight < 0.80;
            if (wetOrNearSurface && ay > 3.5 && u > 2.5)
            {
                double kick = (ay - 3.5) * 0.055 * Clamp(u / 7.5, 0.35, 1.35);
                Trauma = Clamp(Trauma + kick, 0.0, 1.0);
            }
            if (dDepth > 0.06 && u > 3.5)
            {
                double kick = (dDepth - 0.06) * 2.4 * Clamp(u / 8.0, 0.4, 1.3);
                Trauma = Clamp(Trauma + kick, 0.0, 1.0);
            }
            if (_prevFlight > 0.45 && depth > 0.05 && vy < -0.4 && u > 3.5)
            {
                Trauma = Clamp(Trauma + 0.32 * Clamp(-vy / 2.0, 0.3, 1.0), 0.0, 1.0);
            }

            _prevRide = ride;
            _prevVy = vy;
            _prevDepth = depth;
            _prevFlight = flight;

            // Continuous skim rumble while fast & hull-wet or ventilating
            bool vent = o.Ventilating != null && o.Ventilating.Length >= 2 && (o.Ventilating[0] || o.Ventilating[1]);
            double skimAmp = 0.028 * Clamp((u - 4.5) / 5.0, 0.0, 1.0) * (1.0 - flight) + (vent ? 0.025 : 0.0);

            // impact heave spring (ω 9 rad/s, ζ 0.55), semi-implicit; capped at 12 cm
            _dipV += (-81.0 * _dipY - 2 * 0.55 * 9.0 * _dipV) * dt;
            _dipY = Clamp(_dipY + _dipV * dt, -0.12, 0.12);

            // Exponential decay on slam trauma
            Trauma *= Math.Exp(-dt / 0.32);
            if (Trauma < 1e-4) Trauma = 0.0;

            if (gain <= 0.0)
            {
                Offset = V3.Zero;
                PitchDeg = RollDeg = YawDeg = 0.0;
                return;
            }

            double slamSq = Trauma * Trauma;
            double transAmp = Math.Min(0.07, (skimAmp + 0.062 * slamSq) * gain * intensity);
            double rotScale = Math.Min(1.2, 1.15 * slamSq * gain * intensity);

            double sx = Math.Sin(t * 13.1) * 0.6 + Math.Sin(t * 23.7 + 1.3) * 0.4;
            double sy = Math.Sin(t * 17.3 + 0.7) * 0.6 + Math.Sin(t * 29.9) * 0.4;
            double sz = Math.Sin(t * 11.7 + 2.1) * 0.6 + Math.Sin(t * 31.3 + 0.4) * 0.4;
            Offset = new V3(transAmp * sx, transAmp * sy + _dipY * gain * Math.Min(intensity, 1.5), transAmp * sz);

            double rp = Math.Sin(t * 19.3 + 0.4) * 0.65 + Math.Sin(t * 33.1) * 0.35;
            double rr = Math.Sin(t * 15.7 + 1.9) * 0.65 + Math.Sin(t * 27.9 + 0.8) * 0.35;
            double ry = Math.Sin(t * 14.1 + 2.6) * 0.65 + Math.Sin(t * 25.3 + 1.2) * 0.35;
            PitchDeg = Clamp(rotScale * rp, -1.2, 1.2);
            RollDeg = Clamp(rotScale * 0.7 * rr, -1.2, 1.2);
            YawDeg = Clamp(rotScale * 0.55 * ry, -1.2, 1.2);
        }

        static double ModeGain(int presetIndex)
        {
            switch (presetIndex)
            {
                case CameraModel.PresetFollow: return 1.00;
                case CameraModel.PresetLowWater: return 1.15;
                case CameraModel.PresetBow: return 0.85;
                case CameraModel.PresetFpv: return 0.55;
                default: return 0.0;
            }
        }

        static double Finite(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0.0 : v;
        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }

    public static class CameraModel
    {
        public const int PresetFollow = 0;
        public const int PresetBow = 1;
        public const int PresetFpv = 2;
        public const int PresetOrbit = 3;
        public const int PresetIntro = 4;
        public const int PresetLowWater = 5;

        const double D2R = Math.PI / 180.0;
        public const double HelmMaxYawDeg = 120.0;
        public const double HelmMinPitchDeg = -70.0;
        public const double HelmMaxPitchDeg = 60.0;

        sealed class HelmSpec
        {
            public CameraPoseMode Pose;
            public bool Wire;
            public double X, RailZ, DeckY, EyeH;
            public double HFov, Dip, Lee, RollShare, PitchShare;
        }

        static readonly Dictionary<string, HelmSpec> HelmSpecs = new Dictionary<string, HelmSpec>(StringComparer.OrdinalIgnoreCase)
        {
            // Small beach cats, dinghies & skiffs: dynamic sit / hike / trapeze captain station with open forward view
            ["hobie"]      = new HelmSpec { Pose = CameraPoseMode.Sit,   Wire = true,  X = -0.75, RailZ = 0.92,  DeckY = 0.58, EyeH = 0.82, HFov = 100, Dip = 7.0, Lee = 10.0, RollShare = 0.32, PitchShare = 0.55 },
            ["hobie16"]    = new HelmSpec { Pose = CameraPoseMode.Sit,   Wire = true,  X = -1.15, RailZ = 1.08,  DeckY = 0.76, EyeH = 0.82, HFov = 100, Dip = 7.0, Lee = 10.0, RollShare = 0.32, PitchShare = 0.55 },
            ["nacra17"]    = new HelmSpec { Pose = CameraPoseMode.Sit,   Wire = true,  X = -1.35, RailZ = 1.22,  DeckY = 0.51, EyeH = 0.82, HFov = 98,  Dip = 7.0, Lee = 10.0, RollShare = 0.32, PitchShare = 0.55 },
            ["ilca"]       = new HelmSpec { Pose = CameraPoseMode.Sit,   Wire = false, X = -0.85, RailZ = 0.62,  DeckY = 0.34, EyeH = 0.82, HFov = 100, Dip = 7.0, Lee = 10.0, RollShare = 0.34, PitchShare = 0.55 },
            ["49er"]       = new HelmSpec { Pose = CameraPoseMode.Sit,   Wire = true,  X = -1.10, RailZ = 1.38,  DeckY = 0.51, EyeH = 0.82, HFov = 100, Dip = 7.0, Lee = 11.0, RollShare = 0.32, PitchShare = 0.55 },
            ["skiff18"]    = new HelmSpec { Pose = CameraPoseMode.Sit,   Wire = true,  X = -1.55, RailZ = 1.95,  DeckY = 0.72, EyeH = 0.82, HFov = 102, Dip = 7.0, Lee = 12.0, RollShare = 0.32, PitchShare = 0.55 },
            ["moth"]       = new HelmSpec { Pose = CameraPoseMode.Sit,   Wire = false, X = -0.70, RailZ = 1.05,  DeckY = 1.15, EyeH = 0.82, HFov = 98,  Dip = 7.0, Lee = 10.0, RollShare = 0.32, PitchShare = 0.55 },   // sat on the wing edge, no trapeze
            ["persico69f"] = new HelmSpec { Pose = CameraPoseMode.Sit,   Wire = false, X = -2.20, RailZ = 1.72,  DeckY = 0.64, EyeH = 0.82, HFov = 96,  Dip = 6.5, Lee = 10.0, RollShare = 0.30, PitchShare = 0.55 },
            ["corsairF27"] = new HelmSpec { Pose = CameraPoseMode.Sit,   Wire = false, X = -2.15, RailZ = 0.62,  DeckY = 1.15, EyeH = 0.82, HFov = 92,  Dip = 6.0, Lee = 9.0,  RollShare = 0.30, PitchShare = 0.52 },
            // Offshore & big-boat helm wheels (more enclosed/sheltered sightlines behind coachroof / cuddy / coamings)
            ["imoca"]      = new HelmSpec { Pose = CameraPoseMode.Stand, Wire = false, X = -7.95, RailZ = 1.15,  DeckY = 1.65, EyeH = 1.45, HFov = 86,  Dip = 5.0, Lee = 7.0,  RollShare = 0.35, PitchShare = 0.58 },
            ["gitana17"]   = new HelmSpec { Pose = CameraPoseMode.Stand, Wire = false, X = -6.80, RailZ = 0.90,  DeckY = 3.07, EyeH = 1.65, HFov = 88,  Dip = 4.5, Lee = 6.0,  RollShare = 0.26, PitchShare = 0.50 },
            ["jclass"]     = new HelmSpec { Pose = CameraPoseMode.Stand, Wire = false, X = -15.4, RailZ = 0.72,  DeckY = 2.24, EyeH = 1.62, HFov = 88,  Dip = 5.0, Lee = 6.0,  RollShare = 0.32, PitchShare = 0.52 },
            // America's Cup / SailGP cockpit pods & aft helm pedestals
            ["ac40"]       = new HelmSpec { Pose = CameraPoseMode.Pod,   Wire = false, X = -4.10, RailZ = 0.95,  DeckY = 0.73, EyeH = 0.82, HFov = 90,  Dip = 5.5, Lee = 7.0,  RollShare = 0.28, PitchShare = 0.55 },
            ["ac75"]       = new HelmSpec { Pose = CameraPoseMode.Pod,   Wire = false, X = -8.30, RailZ = 1.31,  DeckY = 0.98, EyeH = 1.25, HFov = 90,  Dip = 5.0, Lee = 7.0,  RollShare = 0.28, PitchShare = 0.55 },
            ["ac50"]       = new HelmSpec { Pose = CameraPoseMode.Pod,   Wire = false, X = -5.00, RailZ = 3.80,  DeckY = 0.83, EyeH = 1.28, HFov = 90,  Dip = 5.0, Lee = 7.0,  RollShare = 0.26, PitchShare = 0.52 },
            ["f50"]        = new HelmSpec { Pose = CameraPoseMode.Pod,   Wire = false, X = -7.07, RailZ = 3.94,  DeckY = 0.26, EyeH = 1.25, HFov = 90,  Dip = 5.0, Lee = 7.0,  RollShare = 0.26, PitchShare = 0.52 },
            ["ac72"]       = new HelmSpec { Pose = CameraPoseMode.Stand, Wire = false, X = -9.80, RailZ = 6.30,  DeckY = 0.97, EyeH = 1.52, HFov = 92,  Dip = 5.0, Lee = 6.0,  RollShare = 0.26, PitchShare = 0.50 },
        };

        public static BoatCameraProfile ProfileFor(BoatParams boat)
        {
            string id = boat != null && !string.IsNullOrEmpty(boat.Id) ? boat.Id : "hobie";
            double len = boat?.Hull != null && boat.Hull.Length > 0.5 ? boat.Hull.Length : 4.27;
            double beam = boat?.Hull != null && boat.Hull.BeamOverall > 0.3 ? boat.Hull.BeamOverall : 2.34;
            double deckY = boat?.Hull != null ? Math.Max(boat.Hull.DeckY, boat.Hull.TramY) : 0.58;
            bool isFoilingClass = boat != null && !string.IsNullOrEmpty(boat.Mode) && boat.Mode.IndexOf("foil", StringComparison.OrdinalIgnoreCase) >= 0;

            HelmSpec hs;
            if (!HelmSpecs.TryGetValue(id, out hs))
            {
                double lever = boat?.Crew != null ? boat.Crew.LeverHike : beam * 0.45;
                hs = new HelmSpec
                {
                    Pose = len > 9.0 ? CameraPoseMode.Stand : CameraPoseMode.Sit,
                    Wire = len < 6.0 && (boat?.Hull?.Count ?? 1) >= 1,
                    X = -len * 0.28,
                    RailZ = Clamp(lever, 0.55, beam * 0.5),
                    DeckY = deckY,
                    EyeH = len > 9.0 ? 1.50 : 0.82,
                    HFov = len > 9.0 ? 90.0 : 96.0,
                    Dip = len > 9.0 ? 5.0 : 7.0,
                    Lee = len > 9.0 ? 7.0 : 10.0,
                    RollShare = 0.32,
                    PitchShare = 0.55,
                };
            }

            // Foil station extraction from boat's physical foil polyline
            double foilX = Foils.MAIN_FOIL_X;
            double foilMountZ = Foils.MOUNT_Z;
            double foilTipY = -0.85;
            double maxAnyZ = Foils.MOUNT_Z;
            var mainFoil = boat?.Foil?.Main;
            if (mainFoil != null && mainFoil.Segments != null && mainFoil.Segments.Count > 0)
            {
                foilX = boat.Foil.X;
                double maxStrutZ = 0.0, minY = double.PositiveInfinity;
                maxAnyZ = 0.0;
                foreach (var s in mainFoil.Segments)
                {
                    if (s.Kind == FoilKind.Strut)
                        maxStrutZ = Math.Max(maxStrutZ, Math.Max(Math.Abs(s.A.z), Math.Abs(s.B.z)));
                    maxAnyZ = Math.Max(maxAnyZ, Math.Max(Math.Abs(s.A.z), Math.Abs(s.B.z)));
                    minY = Math.Min(minY, Math.Min(s.A.y, s.B.y));
                }
                foilMountZ = mainFoil.Centre ? 0.0 : (maxStrutZ >= 0.4 * maxAnyZ && maxStrutZ > 1e-3 ? maxStrutZ : 0.65 * maxAnyZ);
                if (!double.IsInfinity(minY)) foilTipY = minY;
            }
            else if (string.Equals(id, "hobie", StringComparison.OrdinalIgnoreCase))
            {
                foilX = Foils.MAIN_FOIL_X;
                foilMountZ = Foils.MOUNT_Z;
                maxAnyZ = Foils.MOUNT_Z;
                foilTipY = -0.85;
            }

            double outerZ = Math.Max(beam * 0.5, Math.Max(foilMountZ, maxAnyZ));
            double foilCamR = Math.Max(3.0, (outerZ + Math.Max(1.2, 0.14 * len)) / Math.Sin(52.0 * D2R));
            double chaseScale = Math.Pow(Math.Max(1.0, len / 4.27), 0.86);

            return new BoatCameraProfile
            {
                ClassId = id,
                PoseMode = hs.Pose,
                HasWire = hs.Wire,
                HullLength = len,
                BeamOverall = beam,
                HelmX = hs.X,
                HelmRailZ = hs.RailZ,
                HelmDeckY = hs.DeckY,
                HelmEyeH = hs.EyeH,
                HelmHFov = hs.HFov,
                HelmDipDeg = hs.Dip,
                HelmLeeDeg = hs.Lee,
                HelmRollShare = hs.RollShare,
                HelmPitchShare = hs.PitchShare,
                ChaseScale = chaseScale,
                SpeedFovSpanKt = isFoilingClass ? 26.0 : 16.0,
                LowWaterX = len * 0.28,
                LowWaterZ = beam * 0.5 + Math.Max(0.75, len * 0.08),
                LowWaterClearance = Clamp(0.40 + 0.012 * len, 0.42, 0.82),
                LowWaterMinClearance = 0.26,
                FoilX = foilX,
                FoilMountZ = foilMountZ,
                FoilTipY = foilTipY,
                FoilCamRadius = foilCamR,
                OrbitInitFwd = 9.5 * chaseScale,
                OrbitInitUp = 4.4 * chaseScale,
                OrbitInitSide = 10.4 * chaseScale,
                OrbitInitTgtY = 1.35 * chaseScale,
                MinOrbitDist = Math.Max(2.8, len * 0.55),
                MaxOrbitDist = Math.Max(110.0, len * 6.5),
            };
        }

        public static HelmEyeResult ComputeHelmEye(BoatCameraProfile p, BoatParams boat, SimOutput o, double sideS)
        {
            double s = Clamp(sideS, -1.0, 1.0);
            if (p.PoseMode == CameraPoseMode.Sit)
            {
                // Sit / hike / trapeze posture offsets matching classBoats.js POSTURE: [outboard of rail, height above deck]
                double ozFull = -0.15, oyFull = 0.82;
                var mode = o != null ? o.CrewMode : CrewMode.Tramp;
                if (mode == CrewMode.Trapeze)
                {
                    if (p.HasWire) { ozFull = 1.50; oyFull = 0.50; }
                    else { ozFull = 0.55; oyFull = 0.55; }
                }
                else if (mode == CrewMode.Hike)
                {
                    ozFull = 0.55; oyFull = 0.55;
                }

                // Auto-hiking classes (ILCA, 49er, skiffs) blend outward from sitting by actual lever / mode lever
                double hikeFrac = 1.0;
                if (o != null && boat?.Crew?.AutoHike != null)
                {
                    double modeLev = boat.Crew.Lever(mode);
                    if (modeLev > 1e-4) hikeFrac = Clamp(o.CrewLever / modeLev, 0.0, 1.0);
                }
                double ozTarget = -0.15 + (ozFull - (-0.15)) * hikeFrac;
                double oyTarget = 0.82 + (oyFull - 0.82) * hikeFrac;

                // Tack crossing crouch toward centreline when |sideS| < 1
                double w = Math.Abs(s);
                double oz = -0.25 + (ozTarget - (-0.25)) * w;
                double oy = 0.85 + (oyTarget - 0.85) * w;
                double z = s * (p.HelmRailZ + oz);
                return new HelmEyeResult(new V3(p.HelmX, p.HelmDeckY + oy, z), p.HelmDipDeg, p.HelmLeeDeg, p.HelmHFov, p.HelmRollShare, p.HelmPitchShare);
            }

            // Pod / Stand stations sit at fixed helm cockpit coordinates on the active hull/side, ducking slightly while crossing on wide cats
            double wPod = Math.Abs(s);
            double eyeOffset = p.PoseMode == CameraPoseMode.Pod ? p.HelmEyeH : p.HelmEyeH * (0.86 + 0.14 * wPod);
            return new HelmEyeResult(new V3(p.HelmX, p.HelmDeckY + eyeOffset, s * p.HelmRailZ), p.HelmDipDeg, p.HelmLeeDeg, p.HelmHFov, p.HelmRollShare, p.HelmPitchShare);
        }

        public static void ComputeLowWaterHorizontal(BoatCameraProfile p, double sideS, out double camX, out double camZ, out double tgtX, out double tgtZ)
        {
            double s = Clamp(sideS, -1.0, 1.0);
            double cross = 1.0 - Math.Abs(s);
            camX = p.LowWaterX + p.HullLength * 0.42 * cross;   // arcs smoothly ahead of bow tip during tack crossing
            camZ = -s * p.LowWaterZ;
            double ahead = Math.Max(28.0, p.HullLength * 2.5);
            tgtX = camX + ahead;
            tgtZ = camZ * 0.65;
        }

        public static void ComputeLowWaterRel(BoatCameraProfile p, double sideS, double waterSurf, double waterFar, double ride, out V3 relCam, out V3 relTgt)
        {
            ComputeLowWaterHorizontal(p, sideS, out double camX, out double camZ, out double tgtX, out double tgtZ);
            double wSurf = Finite(waterSurf);
            double camY = wSurf + p.LowWaterClearance;
            double farSurf = Math.Max(wSurf, Finite(waterFar));
            double tgtY = farSurf + p.LowWaterClearance + 0.30;

            relCam = new V3(camX, camY, camZ);
            relTgt = new V3(tgtX, tgtY, tgtZ);
        }

        public static void ComputeFoilRel(BoatCameraProfile p, double sideS, double ride, out V3 relCam, out V3 relTgtLocal)
        {
            double lee = -sideS;
            double az = lee * 52.0 * D2R;
            double lx = p.FoilX + p.FoilCamRadius * Math.Cos(az);
            double lz = p.FoilCamRadius * Math.Sin(az);
            double camY = 0.34 + 0.03 * Math.Max(0.0, p.HullLength - 4.3) + 0.65 * Math.Max(0.0, Finite(ride) + 0.1);
            double aimTipY = Math.Max(p.FoilTipY, -1.6);
            double aimY = (Finite(ride) + aimTipY) * 0.5 + 0.05;

            relCam = new V3(lx, camY, lz);
            relTgtLocal = new V3(p.FoilX, aimY - Finite(ride), lee * p.FoilMountZ * 0.95);
        }

        public static double ComputeTargetFov(int presetIndex, BoatCameraProfile p, double speedKt, double aspect)
        {
            double span = p != null && p.SpeedFovSpanKt > 1.0 ? p.SpeedFovSpanKt : 20.0;
            double speedK = Clamp((Finite(speedKt) - 6.0) / span, 0.0, 1.0);
            double a = Clamp(Finite(aspect, 1.6), 0.3, 4.0);

            switch (presetIndex)
            {
                case PresetFollow:
                    return 54.0 + 5.0 * speedK;
                case PresetLowWater:
                    return 62.0 + 8.0 * speedK;
                case PresetBow:
                    return 58.0 + 4.0 * speedK;
                case PresetFpv:
                {
                    double hfov = p != null ? p.HelmHFov : 96.0;
                    double baseVfov = 2.0 * Math.Atan(Math.Tan(hfov * 0.5 * D2R) / a) / D2R;
                    return Clamp(baseVfov, 46.0, 88.5) + 3.5 * speedK;
                }
                case PresetOrbit:
                case PresetIntro:
                default:
                    return 50.0;
            }
        }

        public static void AccumulateHelmLook(ref double yawDeg, ref double pitchDeg, double deltaX, double deltaY, double sensitivity = 0.45, double maxYawDeg = HelmMaxYawDeg, double minPitchDeg = HelmMinPitchDeg, double maxPitchDeg = HelmMaxPitchDeg)
        {
            double sens = Finite(sensitivity, 0.45);
            double maxYaw = Math.Abs(Finite(maxYawDeg, HelmMaxYawDeg));
            double loPitch = Finite(minPitchDeg, HelmMinPitchDeg);
            double hiPitch = Finite(maxPitchDeg, HelmMaxPitchDeg);
            if (loPitch > hiPitch)
            {
                double tmp = loPitch;
                loPitch = hiPitch;
                hiPitch = tmp;
            }
            yawDeg = Clamp(Finite(yawDeg) + Finite(deltaX) * sens, -maxYaw, maxYaw);
            pitchDeg = Clamp(Finite(pitchDeg) - Finite(deltaY) * sens, loPitch, hiPitch);
        }

        public static void CritStep(ref double x, ref double v, double target, double omega, double dt)
        {
            double y0 = x - target;
            double e = Math.Exp(-omega * dt);
            double k = v + omega * y0;
            x = target + (y0 + k * dt) * e;
            v = (v - omega * k * dt) * e;
        }

        static double Finite(double v, double d = 0.0) => double.IsNaN(v) || double.IsInfinity(v) ? d : v;
        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
