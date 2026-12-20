// FirstPersonSailorCamera.cs — physically grounded first-person (Helm/Fpv) viewpoint layered on CameraRig.
// Runs after CameraRig (order 60) and only while the Helm view is live. It replaces the camera position with a
// posture-blended eye anchor (seated / hiking / trapeze, either side) smoothed with critically damped springs, relaxes the
// roll toward the world horizon (vestibulo-ocular reflex), anticipates turns, and adds breathing / wire sway.
// The sim, WaveModel and boat physics are only read, never written.
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FoilLab
{
    public enum SailorPosture { Auto = 0, Seated = 1, Hiking = 2, Trapeze = 3 }

    /// <summary>Pure, testable math for the sailor camera (boat-local web frame: +x bow, +y up, +z starboard).</summary>
    public static class FirstPersonMath
    {
        /// <summary>Eye anchor for a posture, boat-local web frame. side = +1 starboard / -1 port (the windward side the crew is on).</summary>
        public static Vector3 Anchor(SailorPosture p, int side, double centreZ, double railZ, double deckY, double tramY,
            double crewX, double heelDemand01, double wireExt01, double lean01 = -1.0)
        {
            float s = side < 0 ? -1f : 1f;
            switch (p)
            {
                case SailorPosture.Hiking:
                    // sat out on the rail, low, leaning further out as the righting demand rises
                    return new Vector3((float)crewX, (float)(deckY + 0.72), s * (float)(railZ + 0.10 + 0.22 * heelDemand01));
                case SailorPosture.Trapeze:
                {
                    double e = wireExt01 < 0 ? 0 : wireExt01 > 1 ? 1 : wireExt01;
                    // 1.1-1.4 m outboard of the hull centreline, 0.85-1.05 m above the rail; the body arcs aft/up on the wire
                    var wire = new Vector3((float)(crewX - 0.12 * e), (float)(deckY + 0.85 + 0.20 * e), s * (float)(centreZ + 1.10 + 0.30 * e));
                    if (lean01 < 0.0) return wire;
                    // auto-crew: the head moves slowly from the hiked POV out to the trapeze POV as the lean goes out
                    double t = lean01 / 0.35; t = t > 1.0 ? 1.0 : t < 0.0 ? 0.0 : t * t * (3.0 - 2.0 * t);
                    var hike = new Vector3((float)crewX, (float)(deckY + 0.72), s * (float)(railZ + 0.10 + 0.22 * heelDemand01));
                    return Vector3.Lerp(hike, wire, (float)t);
                }
                default:
                    // seated inboard of the windward rail / side-stay, 0.75-0.90 m over the trampoline
                    return new Vector3((float)crewX, (float)(tramY + 0.82), s * (float)(railZ * 0.62));
            }
        }

        /// <summary>Acceleration- and jerk-limited follower for the eye (boat-local metres): it heads for the target at a speed that lets it stop
        /// there, but its acceleration is capped and itself changes at a capped rate, so a sudden move of the target can never snap the view.</summary>
        public static void ComfortStep(ref Vector3 pos, ref Vector3 vel, ref Vector3 acc, Vector3 target, float dt,
            float maxSpeed, float maxAccel, float maxJerk)
        {
            if (dt <= 0f) return;
            Vector3 err = target - pos;
            float d = err.magnitude;
            Vector3 vDes = Vector3.zero;
            if (d > 1e-5f)
            {
                float sp = Mathf.Min(maxSpeed, Mathf.Min(Mathf.Sqrt(Mathf.Max(0.01f, maxAccel) * d), 4.5f * d));   // linear near the target, a braking curve far from it
                vDes = err / d * sp;
            }
            Vector3 aDes = Vector3.ClampMagnitude((vDes - vel) / 0.08f, maxAccel);
            acc += Vector3.ClampMagnitude(aDes - acc, maxJerk * dt);
            acc = Vector3.ClampMagnitude(acc, maxAccel);
            vel += acc * dt;
            pos += vel * dt;
        }

        /// <summary>Camera roll to keep: 1 = hull roll fully followed, 0 = level horizon. share = 1 - HorizonLockStrength.</summary>
        public static float RollShare(float horizonLockStrength) => 1f - Mathf.Clamp01(horizonLockStrength);

        /// <summary>0..1 weight that fades sway out as the boat speeds up.</summary>
        public static float SwaySpeedScale(double speedKt) => 1f / (1f + (float)(speedKt / 12.0) * (float)(speedKt / 12.0));

        /// <summary>0..1 head buffet: the apparent wind above ~14 kt pushes the head about, and a flogging mainsail shakes the whole boat.</summary>
        public static float BuffetScale(double apparentKt, double mainLuff01)
        {
            float wind = Mathf.Clamp01((float)(apparentKt - 14.0) / 22f), flog = Mathf.Clamp01((float)(mainLuff01 - 0.25) / 0.5f);
            return Mathf.Clamp01(wind + 0.6f * flog);
        }
    }

    [DefaultExecutionOrder(60)]
    [DisallowMultipleComponent]
    public sealed class FirstPersonSailorCamera : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [SerializeField] CameraRig rig;
        [SerializeField] Camera cam;

        [Header("Posture")]
        [Tooltip("Auto follows the crew model's stance (trampoline / hiking / trapeze). Otherwise forces an eye anchor.")]
        public SailorPosture postureOverride = SailorPosture.Auto;
        [Tooltip("Cycle the manual posture override (Auto > Seated > Hiking > Trapeze).")]
        public Key postureKey = Key.B;
        [Tooltip("Eye move time between anchors (s). Smaller = snappier body, larger = heavier.")]
        [Range(0.05f, 0.8f)] public float postureSmoothTime = 0.22f;

        [Header("Comfort limit (head movement)")]
        [Tooltip("Cap the eye's acceleration and jerk in the boat, so a fast gust response or a posture change can never snap the view. Off = the old critically damped spring.")]
        public bool comfortLimit = true;
        [Tooltip("Top eye speed (m/s) in the boat frame. Walking the trampoline is ~3 m/s.")]
        [Range(1f, 8f)] public float comfortMaxSpeed = 4f;
        [Tooltip("Eye acceleration cap (m/s^2).")]
        [Range(2f, 30f)] public float comfortMaxAccel = 10f;
        [Tooltip("Eye jerk cap (m/s^3): how fast the acceleration itself may change.")]
        [Range(20f, 400f)] public float comfortMaxJerk = 120f;

        [Header("Horizon / head")]
        [Tooltip("1 = camera roll fully level with the world horizon, 0 = bolted to the hull. ~0.8 keeps 20% of the heel.")]
        [Range(0f, 1f)] public float HorizonLockStrength = 0.8f;
        [Tooltip("Degrees of yaw the head anticipates into a turn (at 60 deg/s).")]
        [Range(0f, 15f)] public float lookIntoTurnDeg = 6f;
        [Range(0.05f, 0.6f)] public float lookSmoothTime = 0.25f;

        [Header("Breathing / wire sway")]
        [Range(0f, 2f)] public float breathing = 1f;
        [Range(0f, 2f)] public float trapezeSway = 1f;

        [Header("Acceleration & slam (comfort vs intensity)")]
        [Tooltip("Head lag from longitudinal/lateral acceleration (gust surge, popping onto the foils). 0 = off.")]
        [Range(0f, 2f)] public float SurgeIntensity = 1f;
        [Tooltip("Vertical/pitch impulse and hull shudder on wave slams and touchdowns. 0 = off.")]
        [Range(0f, 2f)] public float SlamShakeIntensity = 1f;
        [Tooltip("Extra vertical FOV (deg) between 8 and 22 knots.")]
        [Range(0f, 8f)] public float SpeedFovBoost = 6f;
        [Tooltip("Head buffet from strong apparent wind and a flogging mainsail (fractions of a degree). 0 = off.")]
        [Range(0f, 2f)] public float WindBuffet = 1f;

        // --- state ---
        Vector3 _localU, _localVel, _localAcc;       // smoothed eye, boat-local Unity frame
        bool _wasActive;
        float _yawLook, _yawLookVel;
        Vector3 _prevFwd; bool _havePrev;
        int _manualIdx;
        // acceleration / slam state
        Vector3 _prevPosU, _velSm, _accSm, _lag, _lagVel; bool _havePos;
        float _slamY, _slamYV, _slamP, _slamPV, _prevSlam, _shudder, _slamCool, _fovBoost, _fovBoostVel, _lastFov = -1f, _baseFov;

        public SailorPosture CurrentPosture { get; private set; }

        void Awake()
        {
            if (rig == null) rig = GetComponent<CameraRig>();
            if (cam == null) cam = Camera.main;
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
        }

        bool Live => rig != null && cam != null && runner != null && runner.Sim != null
            && rig.Current == CameraRig.Preset.Fpv && !rig.InIntro && !runner.Paused;

        void LateUpdate()
        {
            var kb = Keyboard.current;
            if (kb != null && kb[postureKey].wasPressedThisFrame)
            {
                _manualIdx = ((int)postureOverride + 1) % 4;
                postureOverride = (SailorPosture)_manualIdx;
            }

            if (!Live) { _wasActive = false; _havePrev = false; return; }
            float dt = Mathf.Clamp(Time.deltaTime, 0.0001f, 0.1f);
            var sim = runner.Sim;
            var boat = sim.Boat;
            var o = sim.Out;
            runner.GetInterpolatedPose(out var posU, out var rotU);
            var inv = Quaternion.Inverse(rotU);

            UpdateMotion(o, posU, inv, dt);

            // Only the small cats have the crew stances / hull dimensions the anchors need.
            var prof = SmallCatBuoyancy.IsSmallCat(boat.Id) ? SmallCatBuoyancy.ProfileFor(boat.Id) : null;

            if (!_wasActive)
            {
                _havePos = false; _lag = Vector3.zero; _lagVel = Vector3.zero; _lastFov = -1f; _fovBoost = 0f;   // entering: start the springs where the rig left the camera so the move in is a glide
                _localU = inv * (cam.transform.position - posU); _localVel = Vector3.zero; _localAcc = Vector3.zero; _yawLook = 0; _yawLookVel = 0; _wasActive = true;
            }

            if (prof != null)
            {
                var posture = ResolvePosture(o);
                CurrentPosture = posture;
                int side = o.CrewSide != 0 ? (o.CrewSide < 0 ? -1 : 1) : 1;
                double heelDemand = Mathf.Clamp01((float)(System.Math.Abs(o.Roll) * SimMath.R2D / 12.0));
                var a = FirstPersonMath.Anchor(posture, side, boat.Hull.CentreZ, prof.RailZ, boat.Hull.DeckY, boat.Hull.TramY,
                    o.CrewX, heelDemand, o.TrapezeExtension,
                    CatamaranCrewController.LeanValid ? CatamaranCrewController.LeanNow : -1.0);
                // While crossing the trampoline the crew model's own lateral position drives the eye, so a tack is a walk, not a jump.
                if (posture == SailorPosture.Seated && postureOverride == SailorPosture.Auto)
                    a.z = (float)(Mathf.Clamp((float)o.CrewLateralNorm, -1f, 1f) * prof.RailZ * 0.62);

                Vector3 targetU = new Vector3(a.x, a.y, -a.z);
                targetU += Sway(o, posture, Time.time);
                if (comfortLimit) FirstPersonMath.ComfortStep(ref _localU, ref _localVel, ref _localAcc, targetU, dt, comfortMaxSpeed, comfortMaxAccel, comfortMaxJerk);
                else _localU = Vector3.SmoothDamp(_localU, targetU, ref _localVel, postureSmoothTime, Mathf.Infinity, dt);
                cam.transform.position = posU + rotU * (_localU + MotionOffset(Time.time));
            }
            else cam.transform.position += rotU * MotionOffset(Time.time);

            // --- rotation: horizon relax (VOR) + look into the turn ---
            Quaternion q = cam.transform.rotation;
            Vector3 f = q * Vector3.forward;
            Quaternion level = Quaternion.LookRotation(f, Vector3.up);
            Vector3 hullUp = rotU * Vector3.up;
            Vector3 upProj = Vector3.ProjectOnPlane(Vector3.up, f);
            Vector3 hullProj = Vector3.ProjectOnPlane(hullUp, f);
            float roll = (upProj.sqrMagnitude > 1e-6f && hullProj.sqrMagnitude > 1e-6f) ? Vector3.SignedAngle(upProj, hullProj, f) : 0f;
            q = Quaternion.AngleAxis(roll * FirstPersonMath.RollShare(HorizonLockStrength), f) * level;

            Vector3 fwdBoat = rotU * Vector3.right;
            fwdBoat.y = 0;
            if (_havePrev && fwdBoat.sqrMagnitude > 1e-6f)
            {
                float rate = Vector3.SignedAngle(_prevFwd, fwdBoat, Vector3.up) / dt;   // + = turning right
                float target = Mathf.Clamp(rate / 60f, -1f, 1f) * lookIntoTurnDeg;
                _yawLook = Mathf.SmoothDamp(_yawLook, target, ref _yawLookVel, lookSmoothTime, Mathf.Infinity, dt);
                q = Quaternion.AngleAxis(_yawLook, Vector3.up) * q;
            }
            if (fwdBoat.sqrMagnitude > 1e-6f) { _prevFwd = fwdBoat; _havePrev = true; }

            // breathing roll/pitch nudge
            float bs = FirstPersonMath.SwaySpeedScale(o.SpeedKt) * breathing;
            q *= Quaternion.Euler(0.12f * bs * Mathf.Sin(Time.time * 1.6f), 0f, 0.15f * bs * Mathf.Sin(Time.time * 1.1f + 1.3f));
            q *= Quaternion.Euler(_slamP * SlamShakeIntensity, 0f, (Mathf.PerlinNoise(Time.time * 40f, 3.1f) - 0.5f) * 0.6f * _shudder * SlamShakeIntensity);
            float bf = FirstPersonMath.BuffetScale(o.Aws / SimMath.KT, o.MainLuff) * WindBuffet;
            if (bf > 0.001f)
            {
                float t = Time.time;
                q *= Quaternion.Euler((Mathf.PerlinNoise(t * 7.3f, 11.7f) - 0.5f) * 0.35f * bf, (Mathf.PerlinNoise(t * 5.9f, 23.1f) - 0.5f) * 0.45f * bf, (Mathf.PerlinNoise(t * 9.1f, 37.3f) - 0.5f) * 0.3f * bf);
            }
            cam.transform.rotation = q;
            ApplyFov(o, dt);
        }

        // Boat-local acceleration (dv/dt from the interpolated pose), smoothed; drives head lag and slam impulses.
        void UpdateMotion(SimOutput o, Vector3 posU, Quaternion inv, float dt)
        {
            if (_havePos)
            {
                Vector3 v = inv * ((posU - _prevPosU) / dt);
                if (v.sqrMagnitude < 3600f)   // ignore teleports (reset / boat swap)
                {
                    Vector3 prevV = _velSm;
                    _velSm = Vector3.Lerp(_velSm, v, 1f - Mathf.Exp(-dt / 0.12f));
                    Vector3 a = (_velSm - prevV) / dt;
                    _accSm = Vector3.Lerp(_accSm, a, 1f - Mathf.Exp(-dt / 0.2f));
                }
                else { _velSm = Vector3.zero; _accSm = Vector3.zero; }
            }
            _prevPosU = posU; _havePos = true;

            // head lag: hard acceleration pulls the head back, braking / a trough throws it forward
            // and the body gives under heave: the eye sinks as the hull is thrown up by a wave and floats as it drops away
            Vector3 lagT = new Vector3(Mathf.Clamp(-_accSm.x * 0.012f, -0.06f, 0.06f), Mathf.Clamp(-_accSm.y * 0.0035f, -0.03f, 0.03f), Mathf.Clamp(-_accSm.z * 0.008f, -0.04f, 0.04f)) * SurgeIntensity;
            _lag = Vector3.SmoothDamp(_lag, lagT, ref _lagVel, 0.14f, Mathf.Infinity, dt);

            // slam trigger: a rising bow-plunge spike or a vertical G spike (foil touchdown)
            _slamCool -= dt;
            float edge = (float)o.SlamIntensity - _prevSlam; _prevSlam = (float)o.SlamIntensity;
            float gSpike = Mathf.Clamp01((Mathf.Abs(_accSm.y) - 6f) / 18f);
            float m = Mathf.Max(edge > 0.04f ? Mathf.Clamp01((float)o.SlamIntensity) : 0f, gSpike);
            if (m > 0.05f && _slamCool <= 0f)
            {
                _slamYV -= m * 1.4f; _slamPV += m * 55f; _shudder = Mathf.Max(_shudder, m); _slamCool = 0.15f;
            }
            const float w = 20f, zeta = 0.6f;   // ~0.2-0.3 s damped recovery
            _slamYV += (-w * w * _slamY - 2f * zeta * w * _slamYV) * dt; _slamY += _slamYV * dt;
            _slamPV += (-w * w * _slamP - 2f * zeta * w * _slamPV) * dt; _slamP += _slamPV * dt;
            _shudder *= Mathf.Exp(-dt / 0.18f);
        }

        Vector3 MotionOffset(float t)
        {
            float hf = (Mathf.PerlinNoise(t * 45f, 0.7f) - 0.5f) * 2f * 0.004f * _shudder;
            return _lag + new Vector3(0f, (_slamY * 0.35f + hf) * SlamShakeIntensity, 0f);
        }

        void ApplyFov(SimOutput o, float dt)
        {
            if (cam == null) return;
            float rigFov = cam.fieldOfView;
            if (_lastFov > 0f && Mathf.Abs(rigFov - _lastFov) < 1e-4f) rigFov = _baseFov;   // rig did not rewrite it this frame
            _baseFov = rigFov;
            float s = Mathf.Clamp01(((float)o.SpeedKt - 8f) / 14f); s = s * s * (3f - 2f * s);
            float surge = Mathf.Clamp(_accSm.x * 0.15f, -1f, 1.5f) * SurgeIntensity;
            float target = SpeedFovBoost * s + Mathf.Max(0f, surge);
            _fovBoost = Mathf.SmoothDamp(_fovBoost, target, ref _fovBoostVel, 0.6f, Mathf.Infinity, dt);
            _lastFov = rigFov + _fovBoost;
            cam.fieldOfView = _lastFov;
        }

        SailorPosture ResolvePosture(SimOutput o)
        {
            if (postureOverride != SailorPosture.Auto) return postureOverride;
            int stance = runner.Sim.DirectCrew.Active ? o.CrewStance
                : o.CrewMode == CrewMode.Trapeze ? 2 : o.CrewMode == CrewMode.Hike ? 1 : 0;
            return stance == 2 ? SailorPosture.Trapeze : stance == 1 ? SailorPosture.Hiking : SailorPosture.Seated;
        }

        // Low-amplitude organic sway, boat-local Unity frame; fades with speed so it never feels floaty at pace.
        Vector3 Sway(SimOutput o, SailorPosture p, float t)
        {
            float k = FirstPersonMath.SwaySpeedScale(o.SpeedKt);
            float amp = p == SailorPosture.Trapeze ? 0.025f * trapezeSway : 0.008f * breathing;
            float breathe = 0.004f * breathing * Mathf.Sin(t * 1.7f);
            return new Vector3(amp * 0.6f * Mathf.Sin(t * 0.9f), breathe + amp * 0.5f * Mathf.Sin(t * 1.3f + 0.7f), amp * Mathf.Sin(t * 0.7f + 2.1f)) * k;
        }
    }
}
