// CameraRig.cs — dynamic multi-mode camera rig driven by FoilLab.Sim.CameraModel profiles:
// Chase (Follow), Helm first-person (Fpv), Low Water (LowWater), Foil (Bow), Free orbit (Orbit), and Intro.
// Includes per-boat helm stations, wave-surface-anchored low-water chop skim, speed-scaled FOV,
// critically damped horizon leveling, and wave-slam micro-shake. All rig math runs in the sim/web frame
// and mirrors cleanly via ToUnity; AudioListener & Main Camera remain untouched on the scene object.
using System;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FoilLab
{
    [DefaultExecutionOrder(50)]   // after SimRunner, before EnvironmentView (100), which reads the camera
    public sealed class CameraRig : MonoBehaviour
    {
        public enum Preset { Follow = 0, Bow = 1, Fpv = 2, Orbit = 3, Intro = 4, LowWater = 5 }

        public static readonly Preset[] CycleOrder =
        {
            Preset.Follow,
            Preset.Fpv,
            Preset.LowWater,
            Preset.Bow,
            Preset.Orbit,
        };

        public static string Label(Preset p) => p switch
        {
            Preset.Follow => "Chase",
            Preset.Bow => "Foil",
            Preset.Fpv => "Helm",
            Preset.Orbit => "Free",
            Preset.LowWater => "Low Water",
            Preset.Intro => "Intro",
            _ => p.ToString(),
        };

        [SerializeField] SimRunner runner;
        [SerializeField] Camera cam;
        [SerializeField] Preset preset = Preset.Follow;
        [SerializeField] bool shake;
        [SerializeField] bool manageFov = true;
        [Tooltip("Keep helm optics steady and use a longer lens for chase and waterline views. Scroll zoom remains available.")]
        [SerializeField] bool realisticLenses = true;
        [Tooltip("Degrees the chase lens widens at speed (0 = fixed lens).")]
        [SerializeField] float ChaseSpeedFov = 6f;
        [SerializeField, Range(45f, 55f)] float chaseVerticalFov = 50f;
        [SerializeField, Range(45f, 55f)] float waterlineVerticalFov = 55f;
        [Tooltip("Vertical FOV for promo / cinematic / store-page shots (28-38). The chase distance scales out with it, so the framing holds while the lens tightens.")]
        [SerializeField, Range(28f, 38f)] float promoVerticalFov = 33f;
        /// <summary>Set by capture tools for screenshots, trailers and Steam shots: tightens the vertical FOV to promoVerticalFov and pulls the camera back to match.
        /// Normal sailing stays at 45-55 degrees vertical.</summary>
        public static bool PromoShot;
        double SailFov(double f) => PromoShot ? promoVerticalFov : Clamp(f, 45, 55);
        // the Chase lens is the player's (Options, default 32 deg ~ 38 mm: the skyline reads big); chaseVerticalFov is the inspector's fallback
        double ChaseFov => PromoShot ? promoVerticalFov : (FoilLabSettings.ChaseFov > 1 ? FoilLabSettings.ChaseFov : chaseVerticalFov);
        const double FShoulderAz = 30;   // deg off the stern, toward the crew's side (Chase)
        const double ChaseLookAheadS = 0.12, ChaseLookAheadMaxDeg = 10;   // Chase: the aim leads into a turn by this much of the heading rate (s), capped
        const double ChasePullBack = 1.15;   // a touch further back than the lens alone asks, so the whole boat (bows to rudders, masthead) stays in frame
        [Tooltip("Play cameras.js's opening shot on start (app.js plays it on load)")] [SerializeField] bool introOnLoad = true;
        [Tooltip("Extra clearance (m) above the wave surface for Chase / Foil / Free / Intro. Low Water uses its own chop clearance.")]
        [SerializeField, Range(0f, 1f)] float surfaceClearance = 0.35f;
        [SerializeField] bool waveSlamShake = true;
        [Tooltip("Chase / Free: share of the wave heave under the boat the camera follows (0 = it holds the mean sea level and the "
            + "boat climbs and drops in frame, 1 = it rides every wave with the boat). Foiling ride height is always followed.")]
        [SerializeField, Range(0f, 1f)] float waveHeaveFollow = 0.2f;
        [SerializeField, Range(0f, 2f)] float shakeIntensity = 1f;
        [SerializeField, Range(0.03f, 0.25f)] float helmNearClip = 0.08f;
        [Tooltip("How upright the helm's head stays when the boat heels (1 = the horizon never tilts, 0 = the class's own roll share). The eye still "
            + "moves with the hull; only the head's roll is counter-rotated, as a sailor's neck and inner ear do. Eases off in a knockdown.")]
        [SerializeField, Range(0f, 1f)] float helmUpright = 0.75f;
        [Tooltip("Heel (deg) where the head starts to give way to the hull's roll and where it has fully (a capsize).")]
        [SerializeField] Vector2 helmUprightGiveWay = new Vector2(40f, 75f);
        [Header("Helm Mouse Look")]
        [Tooltip("Continuously follow mouse movement in Helm view without snapping back.")]
        [SerializeField] bool helmFollowMouse = true;
        [Tooltip("Unused: Helm look follows the cursor position without locking it (cameras.js).")]
        [SerializeField] bool lockCursorInHelm = true;
        [SerializeField, Range(0.05f, 2f)] float helmLookSensitivity = 0.45f;
        [SerializeField, Range(45f, 150f)] float helmMaxYawDeg = (float)CameraModel.HelmMaxYawDeg;
        [SerializeField, Range(-89f, -15f)] float helmMinPitchDeg = (float)CameraModel.HelmMinPitchDeg;
        [SerializeField, Range(15f, 89f)] float helmMaxPitchDeg = (float)CameraModel.HelmMaxPitchDeg;

        struct Cfg { public double omega, hOmega, fov, minY; }
        // Indexed by (int)Preset: Follow(0), Bow(1), Fpv(2), Orbit(3), Intro(4), LowWater(5)
        static readonly Cfg[] CFG =
        {
            new Cfg { omega = 4.0,  hOmega = 8.0,  fov = 54, minY = 0.15 },   // Follow (Chase): the heading lags the boat ~0.25 s in a steady turn (2/hOmega), so you see her rotate first; was 30 (locked, the world spun instead) and before that 3 (it swung wide)
            new Cfg { omega = 4.5,  hOmega = 9.0,  fov = 58, minY = 0.25 },   // Bow (Foil)
            new Cfg { omega = 22.0, hOmega = 12.0, fov = 72, minY = 0.08 },   // Fpv (Helm)
            new Cfg { omega = 4.0,  hOmega = 3.0,  fov = 50, minY = 0.15 },   // Orbit (Free)
            new Cfg { omega = 5.0,  hOmega = 2.5,  fov = 50, minY = 0.22 },   // Intro
            new Cfg { omega = 7.5,  hOmega = 5.0,  fov = 62, minY = 0.26 },   // LowWater
        };

        // Chase baseline (scaled per boat by BoatCameraProfile.ChaseScale)
        const double FDist = 7.2, FAz = 42, FCamY = 3.0, FFlyY = 0.6, FTgtAhead = 0.7, FTgtY = 1.8, FTgtLee = 0.35, FFitW = 5.2, FFitFrac = 0.86;
        const double D2R = Math.PI / 180, DefaultGlide = 1.2;

        SimOutput _o;
        Preset _active, _fromPreset;
        BoatCameraProfile _profile;
        BoatRigView _rigView;
        ClassBoatView _classView;
        FoilLabPanel _devPanel;
        float _defaultNearClip = -1f;
        bool _init;
        double _transitionT = 1e9, _glideOmega = 6 / DefaultGlide, _glideTime = DefaultGlide * 1.35, _prevMinY;
        double _scrollZoom;   // log FOV multiplier from the scroll wheel (non-orbit views)
        double _hS, _hV, _sideS = 1, _sideV, _windS = 1, _windV, _fovS = 54, _fovV;
        double _az, _el, _lr, _vaz, _vel, _vlr;              // OffsetSpring
        Vector3 _tgtX, _tgtV;                                // Spring3 (rel target)
        Vector3 _curTarget, _lastBoat; bool _haveLastBoat;
        // wave heave decoupling: the water under the boat (chop-smoothed), its slow mean, and the camera's vertical base from them
        double _etaB, _etaBV, _etaRef, _etaRefV, _camBaseY, _flyAbove, _lastCamY; bool _haveEta;
        // Free orbit
        bool _orbitLive; Vector3? _orbitCamOff, _orbitTgtOff; Vector3 _orbitTarget; double _oAz, _oEl, _oDist, _oVaz, _oVel; double _lastH;
        // Helm glance without auto-return (clamped to anatomical head range)
        double _headYaw, _headPitch;
        /// <summary>First-person head yaw off the bow in degrees (+ = looking to starboard); WASD walking on the small cats moves relative to it.</summary>
        public double HeadYawDeg => _headYaw;
        float _recenterLeft;
        float _trapLook;                                     // 0 = free head, 1 = trapeze neck limits
        const float TrapLookBlendSeconds = 0.6f, TrapNeckYawDeg = 75f, TrapNeckMinPitchDeg = -35f, TrapNeckMaxPitchDeg = 30f;
        bool _fpvHiddenActive;
        bool _cursorLockedByRig;
        bool _freeLookCursorFree;                            // small cats' unlocked first person: the cursor was freed (Esc / M) until you click the view
        const double FreeLookDegPerPixel = 0.13;
        // Small cats, the Rail camera (a second first-person view; C from Helm), sat out on the rail or out on the wire: the head is locked to the boat with a wide lens. The mouse
        // tilts it a little (RailLockPitchDeg) and, sideways, is the tiller with no button (RailMouseSteer -> ManualHelm); LMB + mouse pans it
        // (up to RailLockYawDeg) and it eases back to the bow when LMB is let go. A/D and the arrows steer too.
        [Tooltip("Horizontal FOV (deg) of the locked rail / trapeze first-person view.")]
        [SerializeField, Range(80f, 115f)] float railLockedHFov = 100f;
        const double RailLockPitchDeg = 15, RailLockYawDeg = 35, RailLockPanRate = 30, RailLockReturnRate = 2.5;
        double _railYawT, _railPitchT;
        bool _railCam;   // the second first-person camera (C from Helm on a small cat): locked on the rail / wire; off it, the free look
        /// <summary>The Rail camera is chosen (a second first-person view, small cats only).</summary>
        public bool RailCam => _railCam && preset == Preset.Fpv;
        /// <summary>The Rail camera is on and you are on the rail / wire, so the view is locked.</summary>
        public static bool RailLockedView { get; private set; }
        /// <summary>Locked rail / wire view with the cursor captured and LMB up: the bare mouse is on the tiller (ManualHelm), no click needed.</summary>
        public static bool RailMouseSteer { get; private set; }
        const float FreeLookMaxPitchDeg = 85f;
        // Horizon leveling & wave-slam micro-shake
        readonly HorizonLeveler _horizon = new HorizonLeveler();
        readonly WaveSlamShake _slam = new WaveSlamShake();
        double _prevSimT; bool _haveSimT;
        Vector3 _camWeb;                                     // camera position, web frame
        Quaternion _camRotU = Quaternion.identity;           // camera rotation, Unity frame
        float _dragPx;

        public Preset Current { get => preset; set => preset = value; }
        /// <summary>True while the opening shot plays (no view button lit).</summary>
        public bool InIntro => _intro;
        /// <summary>The dock's camera buttons: pick a view now; it stops the opening shot as cameras.js setPreset does.</summary>
        public void Choose(Preset p) { preset = p; _railCam = false; if (_intro && p != Preset.Intro) SetPreset(p); }

        BoatCameraProfile Profile
        {
            get
            {
                var boat = runner != null && runner.Sim != null ? runner.Sim.Boat : null;
                if (_profile == null || (boat != null && !string.Equals(_profile.ClassId, boat.Id, StringComparison.OrdinalIgnoreCase)))
                    _profile = CameraModel.ProfileFor(boat);
                return _profile;
            }
        }

        double Clearance => (_active == Preset.Fpv || _active == Preset.LowWater) ? 0 : surfaceClearance;

        void Awake()
        {
            if (cam == null) cam = Camera.main;
            if (cam != null && _defaultNearClip <= 0f) _defaultNearClip = cam.nearClipPlane;
            if (GetComponent<FirstPersonSailorCamera>() == null) gameObject.AddComponent<FirstPersonSailorCamera>();
            if (GetComponent<DeckWetnessController>() == null) gameObject.AddComponent<DeckWetnessController>();
            if (GetComponent<LensDropletsController>() == null) gameObject.AddComponent<LensDropletsController>();
            // TrampolineLacingKit is no longer added: its lacing floated above the trampoline on the Hobie 16
        }

        void OnEnable()
        {
            if (runner != null)
            {
                runner.Stepped += OnStep;
                runner.Rebuilt += OnBoatRebuilt;
            }
            RefreshProfileAndViews();
        }

        void OnDisable()
        {
            if (runner != null)
            {
                runner.Stepped -= OnStep;
                runner.Rebuilt -= OnBoatRebuilt;
            }
            SetHelmCursorLock(false);
            ApplyFirstPersonState(false, Vector3.zero);
            if (cam != null && _defaultNearClip > 0f) cam.nearClipPlane = _defaultNearClip;
        }

        void OnDestroy() => SetHelmCursorLock(false);

        void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) SetHelmCursorLock(false);
        }

        void SetHelmCursorLock(bool wantLock)
        {
            if (wantLock)
            {
                if (!_cursorLockedByRig)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                    _cursorLockedByRig = true;
                }
            }
            else if (_cursorLockedByRig)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                _cursorLockedByRig = false;
            }
        }

        void Start()
        {
            if (cam == null) cam = Camera.main;
            if (cam != null && _defaultNearClip <= 0f) _defaultNearClip = cam.nearClipPlane;
            RefreshProfileAndViews();
            _active = preset;
            _fromPreset = preset;
            _prevMinY = GetCfg(_active).minY;
            if (introOnLoad) PlayIntro();
        }

        void RefreshProfileAndViews()
        {
            var boat = runner != null && runner.Sim != null ? runner.Sim.Boat : null;
            _profile = CameraModel.ProfileFor(boat);
            if (runner != null)
            {
                _rigView = runner.GetComponent<BoatRigView>();
                _classView = runner.GetComponent<ClassBoatView>();
            }
            if (_rigView == null) _rigView = FindFirstObjectByType<BoatRigView>();
            if (_classView == null) _classView = FindFirstObjectByType<ClassBoatView>();
            if (_devPanel == null) _devPanel = FindFirstObjectByType<FoilLabPanel>();
        }

        void OnBoatRebuilt()
        {
            RefreshProfileAndViews();
            _orbitLive = false;
            _orbitCamOff = null;
            _orbitTgtOff = null;
            _slam.Reset();
            _horizon.Reset();
            _haveSimT = false;
            _headYaw = _headPitch = 0;
            _init = false;
            ApplyFirstPersonState(false, Vector3.zero);
        }

        void OnStep(SimOutput o)
        {
            _o = o;
            if (o == null) return;
            if (!_haveSimT || o.T < _prevSimT)
            {
                _slam.Reset();
                _horizon.Reset();
                _camEvT = double.NegativeInfinity;
                _prevSimT = o.T;
                _haveSimT = true;
            }
            double stepDt = o.T - _prevSimT;
            _prevSimT = o.T;
            if (stepDt <= 1e-5 || stepDt > 0.1) stepDt = 1.0 / FoilSim.Hz;

            bool shakeEnabled = (waveSlamShake || shake) && FoilLabSettings.CameraShake;
            if (shakeEnabled) KickFromEvents(runner.Sim);
            _slam.Step(o, stepDt, o.T, (int)_active, shakeEnabled ? shakeIntensity : 0.0);
        }

        /// <summary>Set by the UI layer: true while the pointer is over a menu / panel, so camera drags and wheel zoom
        /// only start on the open view (cameras.js listens on the canvas, never on the HUD).</summary>
        public static Func<bool> PointerOverUI;
        static bool OverUI => PointerOverUI != null && PointerOverUI();
        bool _drag;                                          // a left-button drag that began on the view
        double _lookYaw, _lookPitch, _lookYawT, _lookPitchT;  // Follow / Foil drag look (rad)
        double _helmYawT, _helmPitchT;                      // Helm gaze target from the cursor (deg)
        bool Dragging => _drag || (Gamepad.current != null && Gamepad.current.rightStick.ReadValue().sqrMagnitude > 0.09f);

        void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.isPressed) _drag = false;
            else if (mouse.leftButton.wasPressedThisFrame && !OverUI) _drag = true;
            if (FoilLabInput.Pressed(FoilLabInput.K.C))
            {
                Preset cur = _intro ? Preset.Intro : preset;
                bool smallCatNow = runner != null && runner.Sim != null && SmallCatBuoyancy.IsSmallCat(runner.Sim.Boat.Id);
                if (cur == Preset.Fpv && !_railCam && smallCatNow) _railCam = true;   // small cats: Helm -> Rail (the locked rail / wire view) -> next
                else
                {
                    _railCam = false;
                    int idx = Array.IndexOf(CycleOrder, cur);
                    preset = idx < 0 ? CycleOrder[0] : CycleOrder[(idx + 1) % CycleOrder.Length];
                }
            }
            // a real drag (> 6 px) stops the intro and hands the view to Orbit where it is
            if (_intro && Dragging)
            {
                _dragPx += FoilLabInput.MouseDelta.magnitude * 10;
                if (_dragPx > 6) { preset = Preset.Orbit; SetPreset(Preset.Orbit); GoLive(); }
            }
            else _dragPx = 0;
        }

        // ---- intro (cameras.js INTRO / playIntro, scaled by BoatCameraProfile) ----
        static readonly object FoilCam = "foilCam", FoilAim = "foil", FollowCam = "followCam", FollowTgt = "followTgt";
        static double[] K(double a, double y, double c, double k = 0) => new[] { a, y, c, k };
        struct Leg { public double dur; public object[] cam, tgt; }
        static readonly Leg Wide = new Leg { dur = 1.6, cam = new object[] { K(-56, 30, 22), K(-56, 30, 22) }, tgt = new object[] { K(16, 0.4, 0), K(16, 0.4, 0) } };
        static readonly Leg Swoop = new Leg { dur = 10.0,
            cam = new object[] { K(-56, 30, 22), K(-42, 17, 16), K(-27, 7.5, 9), K(-15.5, 3.0, 3.6), K(-10, 2.2, 1.6, 0.6) },
            tgt = new object[] { K(16, 0.4, 0), K(10, 0.6, 0), K(4.5, 0.85, 0), K(1.4, 1.0, 0, 1), K(0.6, 1.0, 0, 1) } };
        const double TakeoffMin = 1.2, TakeoffMax = 12.0, TakeoffFlight = 0.35, HoldFoil = 2.6, ToFollow = 0.8;
        static readonly Leg SternOrbit = new Leg { dur = 6.5,
            cam = new object[] { K(-10, 2.2, 1.6, 0.6), K(-9.6, 1.9, -1.8, 0.6), K(-6.8, 1.4, -6.4, 0.7), K(Foils.MAIN_FOIL_X - 1.2, 0.85, -5.6, 0.75), FoilCam },
            tgt = new object[] { K(0.6, 1.0, 0, 1), K(0.4, 1.0, 0, 1), K(0.4, 0.9, -0.2, 1), K(Foils.MAIN_FOIL_X * 0.6, 0.55, -0.5, 1), FoilAim } };
        static readonly Leg BowPass = new Leg { dur = 6.5,
            cam = new object[] { FoilCam, K(Foils.MAIN_FOIL_X + 4.2, 1.0, -3.6, 0.8), K(7.6, 1.7, -0.4, 0.8), K(5.6, 2.3, 4.8, 0.8) },
            tgt = new object[] { FoilAim, K(0.8, 0.7, -0.9, 1), K(0.5, 1.0, 0, 1), K(0.3, 1.2, 0, 1) } };
        static readonly Leg SideArc = new Leg { dur = 5.5,
            cam = new object[] { K(5.6, 2.3, 4.8, 0.8), K(0.6, 2.7, 7.4, 0.7), K(-3.6, 3.0, 6.8, 0.6), FollowCam },
            tgt = new object[] { K(0.3, 1.2, 0, 1), K(0.4, 1.5, 0, 1), K(0.6, 1.7, 0, 1), FollowTgt } };
        bool _intro; string _iPhase = ""; double _iT;

        /// <summary>cameras.js playIntro: the opening shot from the wide view (snaps there), ending in Follow.</summary>
        public void PlayIntro()
        {
            preset = Preset.Intro; SetPreset(Preset.Intro, 2.0); _init = false;
            _intro = true; _iPhase = "wide"; _iT = 0;
        }

        static double Ease(double u) { u = u < 0 ? 0 : u > 1 ? 1 : u; return u * u * u * (u * (u * 6 - 15) + 10); }
        static Vector3 Catmull(Vector3[] pts, int count, double u)
        {
            int n = count - 1; double f = Math.Min(Math.Max(u, 0), 1) * n; int i = Math.Min((int)Math.Floor(f), n - 1); double t = f - i;
            Vector3 p0 = pts[Math.Max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[Math.Min(i + 2, n)];
            double t2 = t * t, t3 = t2 * t; var o = new Vector3();
            for (int k = 0; k < 3; k++)
                o[k] = (float)(0.5 * ((2 * p1[k]) + (-p0[k] + p2[k]) * t + (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * t2 + (-p0[k] + 3 * p1[k] - 3 * p2[k] + p3[k]) * t3));
            return o;
        }
        Vector3 Key(object k, double ride, BoatCameraProfile p)
        {
            double w = _sideS;
            if (ReferenceEquals(k, FoilAim))
            {
                CameraModel.ComputeFoilRel(p, _sideS, ride, out _, out var rtLocal);
                return new Vector3((float)rtLocal.x, (float)(rtLocal.y + Math.Max(0, ride)), (float)rtLocal.z);
            }
            if (ReferenceEquals(k, FoilCam))
            {
                CameraModel.ComputeFoilRel(p, _sideS, ride, out var rc, out _);
                return new Vector3((float)rc.x, (float)rc.y, (float)rc.z);
            }
            if (ReferenceEquals(k, FollowCam)) { FollowRel(p, ride, out var c, out _); return c; }
            if (ReferenceEquals(k, FollowTgt)) { FollowRel(p, ride, out _, out var t); return t; }
            var a = (double[])k;
            double sc = p.ChaseScale;
            return new Vector3((float)(a[0] * sc), (float)(a[1] * sc + a[3] * Math.Max(0, ride)), (float)(w * a[2] * sc));
        }
        readonly Vector3[] _ip = new Vector3[6], _it = new Vector3[6];
        void IntroPath(Leg P, double u, double ride, Vector3 boat, BoatCameraProfile prof, out Vector3 desPos, out Vector3 desTgt)
        {
            double e = Ease(u); int n = P.cam.Length;
            for (int i = 0; i < n; i++) { _ip[i] = Key(P.cam[i], ride, prof); _it[i] = Key(P.tgt[i], ride, prof); }
            desPos = RelToWorld(Catmull(_ip, n, e), boat, _hS);
            desTgt = RelToWorld(Catmull(_it, n, e), boat, _hS);
        }
        void IntroPose(Vector3 boat, double ride, BoatCameraProfile prof, out Vector3 p, out Vector3 t)
        {
            switch (_iPhase)
            {
                case "wide": IntroPath(Wide, 0, ride, boat, prof, out p, out t); return;
                case "swoop": IntroPath(Swoop, _iT / Swoop.dur, ride, boat, prof, out p, out t); return;
                case "takeoff": IntroPath(Swoop, 1, ride, boat, prof, out p, out t); return;
                case "sternOrbit": IntroPath(SternOrbit, _iT / SternOrbit.dur, ride, boat, prof, out p, out t); return;
                case "holdFoil": IntroPath(SternOrbit, 1, ride, boat, prof, out p, out t); return;
                case "bowPass": IntroPath(BowPass, _iT / BowPass.dur, ride, boat, prof, out p, out t); return;
                default: IntroPath(SideArc, _iT / SideArc.dur, ride, boat, prof, out p, out t); return;
            }
        }
        void StepIntro(SimOutput o, double dt)
        {
            _iT += dt;
            void Next(string p) { _iPhase = p; _iT = 0; }
            switch (_iPhase)
            {
                case "wide": if (_iT >= Wide.dur) Next("swoop"); break;
                case "swoop": if (_iT >= Swoop.dur) Next("takeoff"); break;
                case "takeoff": if ((_iT >= TakeoffMin && o.Flight > TakeoffFlight) || _iT >= TakeoffMax) Next("sternOrbit"); break;
                case "sternOrbit": if (_iT >= SternOrbit.dur) Next("holdFoil"); break;
                case "holdFoil": if (_iT >= HoldFoil) Next("bowPass"); break;
                case "bowPass": if (_iT >= BowPass.dur) Next("sideArc"); break;
                case "sideArc": if (_iT >= SideArc.dur) { _intro = false; _iPhase = ""; preset = Preset.Follow; SetPreset(Preset.Follow, ToFollow); } break;
            }
        }

        static Cfg GetCfg(Preset p) => CFG[ClampIdx((int)p)];
        static int ClampIdx(int idx) => idx >= 0 && idx < CFG.Length ? idx : 0;
        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        static double WrapPi(double a) { a = (a + Math.PI) % (2 * Math.PI); if (a < 0) a += 2 * Math.PI; return a - Math.PI; }

        /// <summary>cameras.js critStep: exact critically damped step toward a fixed target.</summary>
        public static void CritStep(ref double x, ref double v, double target, double omega, double dt)
            => CameraModel.CritStep(ref x, ref v, target, omega, dt);

        // smoothed-heading frame: forward (cos h, 0, -sin h), starboard (sin h, 0, cos h)
        static Vector3 RelToWorld(Vector3 r, Vector3 boat, double h) { float ch = (float)Math.Cos(h), sh = (float)Math.Sin(h); return new Vector3(boat.x + r.x * ch + r.z * sh, r.y, boat.z - r.x * sh + r.z * ch); }
        static Vector3 WorldToRel(Vector3 w, Vector3 boat, double h) { float ch = (float)Math.Cos(h), sh = (float)Math.Sin(h); float dx = w.x - boat.x, dz = w.z - boat.z; return new Vector3(dx * ch - dz * sh, w.y, dx * sh + dz * ch); }

        static void Decompose(Vector3 off, out double az, out double el, out double lr)
        {
            double len = Math.Max(off.magnitude, 0.05);
            az = Math.Atan2(off.z, off.x); el = Math.Asin(Clamp(off.y / len, -1, 1)); lr = Math.Log(len);
        }
        Vector3 OffGet() { double len = Math.Exp(_lr), hz = len * Math.Cos(_el); return new Vector3((float)(hz * Math.Cos(_az)), (float)(len * Math.Sin(_el)), (float)(hz * Math.Sin(_az))); }

        // a boat-local web point -> web world, through the rendered (interpolated) boat pose
        static Vector3 BoatToWeb(Vector3 local, Vector3 posU, Quaternion rotU) => ToWeb(posU + rotU * new Vector3(local.x, local.y, -local.z));
        static Vector3 ToWeb(Vector3 u) => new Vector3(u.x, u.y, -u.z);
        static Vector3 ToUnity(Vector3 w) => new Vector3(w.x, w.y, -w.z);

        // cameras.js windSide: the web's true wind blows toward -z
        static double WindSide(double h)
        {
            double s = -(0 * Math.Sin(h) + -1 * Math.Cos(h));
            return Clamp(1.15 * s, -1, 1);
        }

        double FovTarget(Preset p, BoatCameraProfile prof, double speedKt)
        {
            if (realisticLenses)
            {
                // the chase lens widens up to 6 deg with speed (smoothstep from 6 kt over the class's span); the framing keeps the boat's size,
                // so the camera closes in and the water and shore rush past harder: the main sense-of-speed cue from behind the boat
                if (p == Preset.Follow)
                {
                    double span = prof != null && prof.SpeedFovSpanKt > 1 ? prof.SpeedFovSpanKt : 20;
                    double k = Clamp((speedKt - 6) / span, 0, 1);
                    return ChaseFov + (PromoShot ? 0 : ChaseSpeedFov * k * k * (3 - 2 * k));
                }
                if (p == Preset.LowWater) return PromoShot ? promoVerticalFov : waterlineVerticalFov;
                if (p == Preset.Fpv)
                {   // the player's Helm lens (Options, default 45 deg), widening a little with speed: +4 deg from 6 kt over the class's
                    // SpeedFovSpanKt (FirstPersonSailorCamera adds its own +6 deg from 8 to 22 kt and the surge kick on top). The Rail view overrides it.
                    double span = prof != null && prof.SpeedFovSpanKt > 1 ? prof.SpeedFovSpanKt : 20;
                    double k = Clamp((speedKt - 6) / span, 0, 1);
                    return FoilLabSettings.HelmFov + 4 * k * k * (3 - 2 * k);
                }
            }
            return CameraModel.ComputeTargetFov((int)p, prof, speedKt, cam != null ? cam.aspect : 1.6);
        }

        void SetPreset(Preset p, double dur = DefaultGlide)
        {
            if (_intro && p != Preset.Intro) _intro = false;   // any camera choice stops the intro
            var from = _active;
            _fromPreset = from;
            bool wasLive = from == Preset.Orbit && _orbitLive;
            if (from == Preset.Orbit && _orbitLive && _haveLastBoat) RememberOrbit(_lastBoat, _lastH);
            _orbitLive = false;
            _prevMinY = GetCfg(from).minY;
            _active = p; _transitionT = 0;
            _glideOmega = 6 / dur; _glideTime = dur * 1.35;
            _lookYaw = _lookPitch = _lookYawT = _lookPitchT = 0; _helmYawT = _helmPitchT = 0;   // cameras.js setPreset
            if (p == Preset.Fpv)
            {
                _headYaw = _headPitch = 0;
            }
            else
            {
                SetHelmCursorLock(false);
            }
            if (wasLive && _init && _haveLastBoat)
            {   // the user moved the camera in orbit: restart the springs at rest from where it is
                _tgtX = WorldToRel(_curTarget, _lastBoat, _hS); _tgtV = Vector3.zero;
                Decompose(WorldToRel(_camWeb, _lastBoat, _hS) - _tgtX, out _az, out _el, out _lr); _vaz = _vel = _vlr = 0;
            }
        }

        void RememberOrbit(Vector3 boat, double h)
        {
            float ch = (float)Math.Cos(h), sh = (float)Math.Sin(h);
            float tdx = _orbitTarget.x - boat.x, tdz = _orbitTarget.z - boat.z;
            _orbitTgtOff = new Vector3(tdx * ch - tdz * sh, _orbitTarget.y - (float)HeaveY(boat), tdx * sh + tdz * ch);
            float cdx = _camWeb.x - _orbitTarget.x, cdz = _camWeb.z - _orbitTarget.z;
            _orbitCamOff = new Vector3(cdx * ch - cdz * sh, _camWeb.y - _orbitTarget.y, cdx * sh + cdz * ch);
        }

        double WaterAt(Vector3 w, double t)
        {
            var wm = runner != null ? runner.Waves : null;
            return wm != null ? wm.HeightAt(w.x, w.z, t) : 0;
        }

        double SampleChopEnvelope(Vector3 w, double t)
        {
            double c = WaterAt(w, t);
            double a = WaterAt(new Vector3(w.x + 1.1f, 0f, w.z), t);
            double b = WaterAt(new Vector3(w.x - 1.1f, 0f, w.z), t);
            double l = WaterAt(new Vector3(w.x, 0f, w.z + 0.9f), t);
            double r = WaterAt(new Vector3(w.x, 0f, w.z - 0.9f), t);
            return Math.Max(c, Math.Max(Math.Max(a, b), Math.Max(l, r)));
        }

        void ApplyFirstPersonState(bool fpvOn, Vector3 eyeWorldU)
        {
            if (_rigView != null) _rigView.SetFirstPerson(fpvOn);
            CatamaranCrewController.ActiveInstance?.SetFirstPerson(fpvOn);
            SailorRigController.ActiveInstance?.SetFirstPerson(fpvOn);
            if (_classView != null && (fpvOn || _fpvHiddenActive))
                _classView.SetFirstPersonOcclusion(fpvOn, eyeWorldU);
            _fpvHiddenActive = fpvOn;
        }

        void LateUpdate()
        {
            RailLockedView = false; RailMouseSteer = false;
            if (runner == null || runner.Sim == null || _o == null || cam == null)
            {
                SetHelmCursorLock(false);
                return;
            }
            if (preset != _active) SetPreset(preset);
            double dt = Clamp(Time.deltaTime, 0, 0.1);
            _transitionT += dt;
            var o = _o;
            var prof = Profile;
            runner.GetInterpolatedPose(out var posU, out var rotU);
            var boat = ToWeb(posU);
            double ride = o.Ride, h = o.Heading, t = o.T;
            double side = o.CrewSide != 0 ? Math.Sign(o.CrewSide) : 1;
            var cfg = GetCfg(_active);

            if (!_init)
            {
                _hS = h; _hV = 0; _sideS = side; _sideV = 0; _windS = WindSide(h); _windV = 0;
                _fovS = manageFov ? FovTarget(_active, prof, o.SpeedKt) : cam.fieldOfView; _fovV = 0;
            }
            else
            {
                CritStep(ref _hS, ref _hV, _hS + WrapPi(h - _hS), cfg.hOmega, dt); _hS = WrapPi(_hS);
                CritStep(ref _sideS, ref _sideV, side, 1.8, dt);
                CritStep(ref _windS, ref _windV, WindSide(h), 3.0, dt);
            }

            _horizon.Step(o.Roll, o.Pitch, dt);
            StepHeaveBase(boat, ride, t, dt);

            if (_active == Preset.Orbit && _orbitLive)
            {
                OrbitLive(boat, cfg, prof, t, dt);
                _lastBoat = boat; _haveLastBoat = true; _lastH = h; _init = true;
                SetHelmCursorLock(ManualHelm.MouseSteering);   // RMB + mouse steers: the cursor is held while it does
                ApplyFirstPersonState(false, Vector3.zero);
                Apply(_active, cfg, prof, o, t, dt);
                return;
            }

            if (_active == Preset.Intro && _intro) StepIntro(o, dt);
            if (_active != preset) SetPreset(preset, preset == Preset.Follow && !_intro ? ToFollow : DefaultGlide);
            cfg = GetCfg(_active);

            if (_active == Preset.Fpv && !_intro)
            {
                UpdateHelmFpv(o, prof, boat, posU, rotU, t, dt);
                _lastBoat = boat; _haveLastBoat = true; _lastH = h; _init = true;
                Apply(_active, cfg, prof, o, t, dt);
                return;
            }

            SetHelmCursorLock(ManualHelm.MouseSteering);   // RMB + mouse steers: the cursor is held while it does
            ApplyFirstPersonState(false, Vector3.zero);

            Desired(o, prof, boat, posU, rotU, h, ride, t, out var desPos, out var desTgt);
            var relPos = WorldToRel(desPos, boat, _hS);
            var relTgt = WorldToRel(desTgt, boat, _hS);
            if (!_init)
            {
                _tgtX = relTgt; _tgtV = Vector3.zero;
                Decompose(relPos - relTgt, out _az, out _el, out _lr); _vaz = _vel = _vlr = 0;
            }
            else
            {
                double om = _transitionT < _glideTime ? _glideOmega : cfg.omega;
                for (int k = 0; k < 3; k++) { double x = _tgtX[k], v = _tgtV[k]; CritStep(ref x, ref v, relTgt[k], om, dt); _tgtX[k] = (float)x; _tgtV[k] = (float)v; }
                Decompose(relPos - relTgt, out var az, out var el, out var lr);
                CritStep(ref _az, ref _vaz, _az + WrapPi(az - _az), om, dt); _az = WrapPi(_az);
                CritStep(ref _el, ref _vel, el, om, dt); _el = Clamp(_el, -1.45, 1.45);
                CritStep(ref _lr, ref _vlr, lr, om, dt);
            }
            var pos = RelToWorld(OffGet() + _tgtX, boat, _hS);
            // Chase: aim a little into the turn (the smoothed heading rate x ChaseLookAheadS) so the bow has somewhere to go on screen
            double lead = _active == Preset.Follow && !_intro ? Clamp(_hV * ChaseLookAheadS, -ChaseLookAheadMaxDeg * D2R, ChaseLookAheadMaxDeg * D2R) : 0;
            var tgt = RelToWorld(_tgtX, boat, _hS + lead);

            // cameras.js drag look: the drag turns the gaze in Follow and Foil alike (the camera stays on its path). Drag right looks right, drag up looks up; eased, held until the preset changes.
            if (_active == Preset.Follow || _active == Preset.Bow)
            {
                if (Dragging && !_intro)
                {
                    var md = Mouse.current != null && _drag ? Mouse.current.delta.ReadValue() : FoilLabInput.MouseDelta * 10f;
                    _lookYawT += md.x * 0.0035;
                    _lookPitchT = Clamp(_lookPitchT + md.y * 0.0035, -0.9, 0.9);
                }
                double kl = 1 - Math.Exp(-18 * dt);
                _lookYaw += (_lookYawT - _lookYaw) * kl; _lookPitch += (_lookPitchT - _lookPitch) * kl;
                if (Math.Abs(_lookYaw) > 1e-5 || Math.Abs(_lookPitch) > 1e-5)
                {
                    Vector3 pU = ToUnity(pos), tU = ToUnity(tgt), dir = tU - pU;
                    if (dir.sqrMagnitude > 1e-8f)
                    {
                        var r = Quaternion.AngleAxis((float)(_lookYaw * SimMath.R2D), Vector3.up) * Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler((float)(-_lookPitch * SimMath.R2D), 0, 0);
                        var nd = r * Vector3.forward * dir.magnitude;
                        tgt = ToWeb(pU + nd);   // both views just turn the gaze from where the camera sits (Foil used to swing the camera round the foil)
                    }
                }
            }

            if (_active == Preset.Bow)
            {   // zoom in / out (wheel, - / =): dolly the Foil camera along its line to the foil, 1/3 .. 3 x its distance
                Vector3 pb = ToUnity(pos), tb = ToUnity(tgt);
                pos = ToWeb(tb + (pb - tb) * (float)Math.Exp(_scrollZoom));
            }

            double floorClearance = _active == Preset.LowWater ? prof.LowWaterMinClearance : (_prevMinY > cfg.minY && _transitionT < _glideTime ? _prevMinY : cfg.minY) + Clearance;
            double minY = (_active == Preset.LowWater ? SampleChopEnvelope(pos, t) : WaterAt(pos, t)) + floorClearance;
            if (pos.y < minY) pos.y = (float)minY;

            _camWeb = pos; _curTarget = tgt;
            var look = ToUnity(tgt) - ToUnity(pos);
            if (look.sqrMagnitude > 1e-8f)
            {
                var q = Quaternion.LookRotation(look, Vector3.up);
                if (!_init) _camRotU = q;
                else _camRotU = Quaternion.Slerp(_camRotU, q, 1 - Mathf.Exp(-(float)(_transitionT < _glideTime ? 9 : _active == Preset.Follow ? 40 : 16) * (float)dt));   // Chase: aim locked too
            }
            if (_active == Preset.Orbit && !_orbitLive && _transitionT >= _glideTime) GoLive();
            _lastBoat = boat; _haveLastBoat = true; _lastH = h; _init = true;
            Apply(_active, cfg, prof, o, t, dt);
        }

        void UpdateHelmFpv(SimOutput o, BoatCameraProfile prof, Vector3 boat, Vector3 posU, Quaternion rotU, double t, double dt)
        {
            var kb = Keyboard.current;
            bool altHeld = kb != null && (kb[UnityEngine.InputSystem.Key.LeftAlt].isPressed || kb[UnityEngine.InputSystem.Key.RightAlt].isPressed);
            bool panelOpen = _devPanel != null && _devPanel.IsPanelVisible;
            bool liveLook = helmFollowMouse
                && Application.isFocused
                && Time.timeScale > 0.01f
                && (runner == null || !runner.Paused)
                && !altHeld
                && !panelOpen;

            // cameras.js: the cursor's place on the view maps straight to the gaze (right of centre looks right, up looks
            // up), smoothed, so moving the mouse is enough and the cursor stays free for the HUD (no pointer lock). Over a
            // panel the gaze holds where it was.
            bool smallCat = runner != null && runner.Sim != null && SmallCatBuoyancy.IsSmallCat(runner.Sim.Boat.Id);
            float maxYaw, minPitch, maxPitch;
            bool railLock = _railCam && smallCat && o != null && (o.CrewStance == (int)CatamaranCrewStance.Hiking || o.CrewStance == (int)CatamaranCrewStance.Trapeze)
                && !CatamaranCrewController.PlayerWalking;   // sat out on the rail or out on the wire (the player's crew or the auto-crew)
            if (railLock)
            {   // locked rail / wire view (see RailLockedView): cursor captured as for the free look, so the mouse never leaves the window
                RailLockedView = true;
                if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb[UnityEngine.InputSystem.Key.M].wasPressedThisFrame)) _freeLookCursorFree = true;
                var mouse = Mouse.current;
                if (_freeLookCursorFree && mouse != null && mouse.leftButton.wasPressedThisFrame && Application.isFocused && !panelOpen && !OverUI)
                    _freeLookCursorFree = false;
                bool capture = Application.isFocused && Time.timeScale > 0.01f && (runner == null || !runner.Paused) && !altHeld && !panelOpen && !_freeLookCursorFree;
                SetHelmCursorLock(capture || ManualHelm.MouseSteering);
                if (kb != null && kb[UnityEngine.InputSystem.Key.T].wasPressedThisFrame) { _railYawT = 0; _railPitchT = 0; }   // T: eyes front
                // the bare mouse is the tiller here (sideways; up / down still tilts the head); LMB + mouse pans the head instead, and
                // when LMB is let go the view eases back to the bow. A/D steer, like everywhere else.
                bool lmbPan = capture && mouse != null && mouse.leftButton.isPressed && !OverUI;
                RailMouseSteer = capture && mouse != null && !lmbPan && !ManualHelm.InputBlocked;
                if (capture && mouse != null)
                {
                    var d = mouse.delta.ReadValue();
                    double yaw = _railYawT, sens = helmLookSensitivity * FreeLookDegPerPixel / 0.45;
                    CameraModel.AccumulateHelmLook(ref yaw, ref _railPitchT, lmbPan ? d.x : 0, d.y, sens, RailLockYawDeg, -RailLockPitchDeg, RailLockPitchDeg);
                    if (lmbPan) _railYawT = yaw;
                }
                if (!lmbPan) _railYawT *= Math.Exp(-RailLockReturnRate * dt);   // let go: back to the bow
                double kr = 1 - Math.Exp(-8 * dt);   // eases in from wherever the free look left the head
                _headYaw = (_headYaw + 540.0) % 360.0 - 180.0;
                _headYaw += (_railYawT - _headYaw) * kr;
                _headPitch += (_railPitchT - _headPitch) * kr;
                _helmYawT = _headYaw; _helmPitchT = _headPitch; _trapLook = 0f;
                maxYaw = 1e6f; minPitch = -FreeLookMaxPitchDeg; maxPitch = FreeLookMaxPitchDeg;
            }
            else if (smallCat)
            {   // Small cats: the first-person view is unlocked. The mouse turns the head freely (all the way round, nearly straight up and
                // down) with the cursor captured, trapeze included. Esc / M or holding Alt frees the cursor; a click on the view takes it back.
                if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb[UnityEngine.InputSystem.Key.M].wasPressedThisFrame)) _freeLookCursorFree = true;
                var mouse = Mouse.current;
                if (_freeLookCursorFree && mouse != null && mouse.leftButton.wasPressedThisFrame && Application.isFocused && !panelOpen && !OverUI)
                    _freeLookCursorFree = false;
                bool capture = Application.isFocused && Time.timeScale > 0.01f && (runner == null || !runner.Paused) && !altHeld && !panelOpen && !_freeLookCursorFree;
                SetHelmCursorLock(capture);
                if (kb != null && kb[UnityEngine.InputSystem.Key.T].wasPressedThisFrame) { _headYaw = 0; _headPitch = 0; }   // T: eyes front
                _railYawT = 0; _railPitchT = 0;   // the next time on the rail starts eyes front
                if (capture && mouse != null && !ManualHelm.MouseSteering)
                {
                    var d = mouse.delta.ReadValue();
                    CameraModel.AccumulateHelmLook(ref _headYaw, ref _headPitch, d.x, d.y, helmLookSensitivity * FreeLookDegPerPixel / 0.45, 1e6, -FreeLookMaxPitchDeg, FreeLookMaxPitchDeg);
                    _headYaw = (_headYaw + 540.0) % 360.0 - 180.0;   // wrap, so you can keep turning
                }
                _helmYawT = _headYaw; _helmPitchT = _headPitch; _trapLook = 0f;
                maxYaw = 1e6f; minPitch = -FreeLookMaxPitchDeg; maxPitch = FreeLookMaxPitchDeg;
            }
            else
            {
            SetHelmCursorLock(false);
            var mp = Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(-1, -1);
            bool onView = mp.x >= 0 && mp.y >= 0 && mp.x <= Screen.width && mp.y <= Screen.height && !OverUI;
            if (kb != null && kb[UnityEngine.InputSystem.Key.T].wasPressedThisFrame) _recenterLeft = 0.7f;   // quick-recenter: eyes front for a moment, then the cursor takes the gaze again
            if (_recenterLeft > 0f)
            {
                _recenterLeft -= (float)dt;
                _helmYawT = 0; _helmPitchT = 0;
            }
            else if (liveLook && onView && Screen.width > 0 && Screen.height > 0)
            {
                double nx = Clamp(mp.x / Screen.width * 2 - 1, -1, 1), nyUp = Clamp(mp.y / Screen.height * 2 - 1, -1, 1);
                _helmYawT = nx * 1.25 * SimMath.R2D;
                _helmPitchT = -nyUp * 0.65 * SimMath.R2D;   // Euler x: + looks down
            }
            maxYaw = helmMaxYawDeg; minPitch = helmMinPitchDeg; maxPitch = helmMaxPitchDeg;
            }

            if (smallCat) { /* free look above sets _headYaw / _headPitch directly */ }
            else if (helmFollowMouse)
            {
                double kh = 1 - Math.Exp(-10 * dt);
                _headYaw += (Clamp(_helmYawT, -maxYaw, maxYaw) - _headYaw) * kh;
                _headPitch += (Clamp(_helmPitchT, minPitch, maxPitch) - _headPitch) * kh;
            }
            else if (Dragging)
            {
                var md = FoilLabInput.MouseDelta;
                CameraModel.AccumulateHelmLook(ref _headYaw, ref _headPitch, md.x, md.y, helmLookSensitivity, maxYaw, minPitch, maxPitch);
            }
            // Ease an already-turned head back inside the shrinking neck window while hooking on.
            _headYaw = Clamp(_headYaw, -maxYaw, maxYaw);
            _headPitch = Clamp(_headPitch, minPitch, maxPitch);

            var boatDef = runner != null && runner.Sim != null ? runner.Sim.Boat : null;
            var hr = CameraModel.ComputeHelmEye(prof, boatDef, o, _sideS);
            Vector3 eyeLocalWeb;
            bool walkEye = smallCat && runner != null && runner.Sim != null && runner.Sim.DirectCrew.Active;   // the walking crew's own position: the drawn crew's eye lags ~0.2 s
            if (!walkEye && string.Equals(prof.ClassId, "hobie", StringComparison.OrdinalIgnoreCase) && _rigView != null && _rigView.TryGetCrewEye(out var crewEyeWeb))
                eyeLocalWeb = crewEyeWeb;
            else if (runner != null && runner.Sim != null && runner.Sim.DirectCrew.Active)
                eyeLocalWeb = new Vector3((float)o.CrewX, (float)(o.CrewY + 0.55), (float)o.CrewZ);
            else
                eyeLocalWeb = new Vector3((float)hr.EyeLocal.x, (float)hr.EyeLocal.y, (float)hr.EyeLocal.z);

            if (o.CrewCrouch > 0.001) eyeLocalWeb.y -= 0.18f * (float)o.CrewCrouch;

            Vector3 eyeWeb = BoatToWeb(eyeLocalWeb, posU, rotU);
            double minEyeY = WaterAt(eyeWeb, t) + 0.08;
            if (eyeWeb.y < minEyeY) eyeWeb.y = (float)minEyeY;
            Vector3 eyeWorldU = ToUnity(eyeWeb);

            Vector3 fwdU = rotU * Vector3.right;
            double instHeading = (fwdU.x * fwdU.x + fwdU.z * fwdU.z) > 1e-5f ? Math.Atan2(fwdU.z, fwdU.x) : o.Heading;
            double effRoll = _horizon.EffectiveRollRad(CameraModel.PresetFpv, prof);
            {   // the head stays upright: counter-rotate most of the roll, handing back to the hull's tilt in a knockdown
                double heelDeg = Math.Abs(_horizon.RollRad) * SimMath.R2D;
                double g = Clamp((heelDeg - helmUprightGiveWay.x) / Math.Max(1.0, helmUprightGiveWay.y - helmUprightGiveWay.x), 0, 1);
                double keep = helmUpright * (1 - g * g * (3 - 2 * g));
                effRoll *= 1 - keep;
            }
            double effPitch = _horizon.EffectivePitchRad(CameraModel.PresetFpv, prof);
            Quaternion horRotU = SimToUnity.BoatRotation(effRoll, instHeading, effPitch);

            double maxYawTotal = smallCat ? 720.0 : Math.Abs(helmMaxYawDeg) + 5.0;
            double loPitchTotal = smallCat ? -89.0 : Math.Min(helmMinPitchDeg, helmMaxPitchDeg) - 4.0;
            double hiPitchTotal = smallCat ? 89.0 : Math.Max(helmMinPitchDeg, helmMaxPitchDeg) + 8.0;
            float pitchDeg = (float)Clamp(hr.DipDeg + _headPitch, loPitchTotal, hiPitchTotal);
            float yawDeg = (float)Clamp(-_sideS * hr.LeeDeg + _headYaw, -maxYawTotal, maxYawTotal);
            Quaternion targetRotU = horRotU * Quaternion.LookRotation(Vector3.right, Vector3.up) * Quaternion.Euler(pitchDeg, yawDeg, 0f);

            if (_init && _fromPreset != Preset.Fpv && _transitionT < 0.45)
            {
                float a = 1f - Mathf.Exp(-14f * (float)dt);
                Vector3 blendPosU = Vector3.Lerp(ToUnity(_camWeb), eyeWorldU, a);
                _camWeb = ToWeb(blendPosU);
                _camRotU = Quaternion.Slerp(_camRotU, targetRotU, a);
            }
            else
            {
                _camWeb = eyeWeb;
                _camRotU = targetRotU;
            }

            ApplyFirstPersonState(true, ToUnity(_camWeb));

            Vector3 lookFwdU = _camRotU * Vector3.forward;
            _curTarget = ToWeb(ToUnity(_camWeb) + lookFwdU * 12f);
            _tgtX = WorldToRel(_curTarget, boat, _hS); _tgtV = Vector3.zero;
            Decompose(WorldToRel(_camWeb, boat, _hS) - _tgtX, out _az, out _el, out _lr); _vaz = _vel = _vlr = 0;
        }

        void Desired(SimOutput o, BoatCameraProfile prof, Vector3 boat, Vector3 posU, Quaternion rotU, double h, double ride, double t, out Vector3 desPos, out Vector3 desTgt)
        {
            double flying = Math.Max(0, ride);
            switch (_active)
            {
                case Preset.Follow:
                {
                    FollowRel(prof, ride, out var relCam, out var relTgt);
                    desPos = RelToWorld(relCam, boat, _hS); desTgt = RelToWorld(relTgt, boat, _hS);
                    return;
                }
                case Preset.Intro:
                    IntroPose(boat, ride, prof, out desPos, out desTgt);
                    return;
                case Preset.LowWater:
                {
                    CameraModel.ComputeLowWaterHorizontal(prof, _sideS, out double cx, out double cz, out double tx, out double tz);
                    Vector3 hereW = RelToWorld(new Vector3((float)cx, 0f, (float)cz), boat, _hS);
                    Vector3 aheadW = RelToWorld(new Vector3((float)tx, 0f, (float)tz), boat, _hS);
                    double wSurf = SampleChopEnvelope(hereW, t);
                    double wFar = SampleChopEnvelope(aheadW, t);
                    CameraModel.ComputeLowWaterRel(prof, _sideS, wSurf, wFar, ride, out var rc, out var rt);
                    desPos = RelToWorld(new Vector3((float)rc.x, (float)rc.y, (float)rc.z), boat, _hS);
                    desTgt = RelToWorld(new Vector3((float)rt.x, (float)rt.y, (float)rt.z), boat, _hS);
                    return;
                }
                case Preset.Bow:
                {   // off the leeward bow quarter, pointing backwards at the active leeward foil
                    CameraModel.ComputeFoilRel(prof, _sideS, ride, out var rc, out var rtLocal);
                    desPos = YawLocal(rc.x, rc.y, rc.z, boat, h);
                    desTgt = BoatToWeb(new Vector3((float)rtLocal.x, (float)rtLocal.y, (float)rtLocal.z), posU, rotU);
                    return;
                }
                default:
                {   // free orbit glide-in: remembered offset or scaled leeward front quarter zoomed comfortably out
                    if (_orbitTgtOff == null) _orbitTgtOff = new Vector3(0, (float)prof.OrbitInitTgtY, 0);
                    if (_orbitCamOff == null) _orbitCamOff = new Vector3((float)prof.OrbitInitFwd, (float)(prof.OrbitInitUp + flying * 0.3), (float)(-_sideS * prof.OrbitInitSide));
                    var tx = _orbitTgtOff.Value; var cx = _orbitCamOff.Value;
                    desTgt = YawLocal(tx.x, 0, tx.z, boat, h); desTgt.y = (float)HeaveY(boat) + tx.y;
                    desPos = YawLocal(tx.x + cx.x, 0, tx.z + cx.z, boat, h); desPos.y = desTgt.y + cx.y;
                    return;
                }
            }
        }

        void FollowRel(BoatCameraProfile prof, double ride, out Vector3 relCam, out Vector3 relTgt)
        {
            double s = prof.ChaseScale;
            double flying = Math.Max(0, ride);
            double tanH = Math.Tan(Clamp(_fovS, 20, 100) * D2R / 2) * Clamp(cam != null ? cam.aspect : 1.6, 0.3, 4);
            double lensScale = manageFov && realisticLenses
                ? Math.Tan(27 * D2R) / Math.Tan(ChaseFov * 0.5 * D2R) : 1;
            double d = Math.Max(FDist * s * lensScale * (realisticLenses ? ChasePullBack : 1), (FFitW * s) / (2 * tanH * FFitFrac));
            // over the crew's shoulder: a fixed FShoulderAz off the stern on the crew's (windward) side. It moves only when the crew
            // crosses (_sideS eases over ~1 s on a tack or gybe), never with the heading: the old WindSide(h) x FAz followed cos(heading),
            // so it orbited the boat as she turned.
            double az = Clamp(_sideS, -1, 1) * FShoulderAz * D2R;
            if (_haveEta) flying = _flyAbove;   // live: foil height over the water; the wave heave goes to the base instead
            double baseY = _haveEta ? _camBaseY : 0;
            relCam = new Vector3((float)(-d * Math.Cos(az)), (float)(baseY + FCamY * s + flying * FFlyY), (float)(d * Math.Sin(az)));
            relTgt = new Vector3((float)(FTgtAhead * s), (float)(baseY + FTgtY * s + flying), (float)(-_sideS * FTgtLee * s));
        }

        /// <summary>Chase and Free cameras ride a vertical base that holds the slow mean sea level under the boat plus
        /// waveHeaveFollow of the wave heave, so the boat visibly climbs a face and drops into the trough in frame; the foiling
        /// ride height (the boat over its local water) is followed in full so a foiler stays framed. Critically damped.</summary>
        double _camEvT = double.NegativeInfinity;

        /// <summary>FoilSim.Events (Realism): a slam or a hard splash kicks the shake trauma and the impact heave (see
        /// WaveSlamShake.Kick). Its own read cursor; the spray reads the same ring.</summary>
        void KickFromEvents(FoilSim sim)
        {
            var ev = sim != null ? sim.Events : null;
            if (ev == null) return;
            if (ev.Count > 0 && ev[ev.Count - 1].T < _camEvT) _camEvT = double.NegativeInfinity;   // a reset rewound sim time
            double newest = _camEvT;
            for (int i = 0; i < ev.Count; i++)
            {
                var e = ev[i];
                if (e.T <= _camEvT) continue;
                if (e.T > newest) newest = e.T;
                if (e.Kind == SimEventKind.Slam) _slam.Kick(0.18 + 0.12 * Math.Min(e.Magnitude, 3), 0.25 + 0.2 * Math.Min(e.Magnitude, 3));
                else if (e.Kind == SimEventKind.Splash && e.Magnitude > 1) _slam.Kick(0.06 * Math.Min(e.Magnitude, 4), 0.08 * Math.Min(e.Magnitude, 4));
            }
            _camEvT = newest;
        }

        double HeaveY(Vector3 boat) => _haveEta ? _camBaseY + _flyAbove : boat.y;

        void StepHeaveBase(Vector3 boat, double ride, double t, double dt)
        {
            double eta = WaterAt(boat, t);
            if (!_haveEta || !_init) { _etaB = _etaRef = eta; _etaBV = _etaRefV = 0; }
            else
            {
                CritStep(ref _etaB, ref _etaBV, eta, 2.5, dt);       // drop the chop jitter
                CritStep(ref _etaRef, ref _etaRefV, _etaB, 0.45, dt); // the mean sea level over a wave period or two
            }
            _lastCamY = _haveEta ? _camBaseY + _flyAbove : 0;
            _camBaseY = _etaRef + waveHeaveFollow * (_etaB - _etaRef);
            _flyAbove = Math.Max(0, ride - _etaB);
            if (!_haveEta) _lastCamY = _camBaseY + _flyAbove;
            _haveEta = true;
        }

        static Vector3 YawLocal(double lx, double y, double lz, Vector3 boat, double h)
        {
            double ch = Math.Cos(h), sh = Math.Sin(h);
            return new Vector3((float)(boat.x + lx * ch + lz * sh), (float)y, (float)(boat.z - lx * sh + lz * ch));
        }

        // OrbitControls stand-in: spherical offset about the target, damped (dampingFactor 0.08), distance scaled to boat,
        // polar angle <= 0.52 pi, carried with the boat
        void GoLive()
        {
            _orbitLive = true; _orbitTarget = _curTarget;
            var off = ToUnity(_camWeb) - ToUnity(_orbitTarget);
            _oDist = off.magnitude; _oAz = Math.Atan2(off.x, off.z); _oEl = Math.Asin(Clamp(off.y / Math.Max(_oDist, 1e-3), -1, 1));
            _oVaz = _oVel = 0;
        }

        void OrbitLive(Vector3 boat, Cfg cfg, BoatCameraProfile prof, double t, double dt)
        {
            if (_haveLastBoat)
            {   // carried with the boat across the water, but vertically on the heave-decoupled base (see StepHeaveBase)
                var d = boat - _lastBoat; d.y = (float)(_camBaseY + _flyAbove - _lastCamY); _orbitTarget += d;
            }
            if (Dragging) { var md = FoilLabInput.MouseDelta; _oVaz += md.x * 0.005; _oVel -= md.y * 0.005; }
            if (!OverUI && !CatamaranCrewController.WheelSheets) _oDist = Clamp(_oDist * Math.Exp(-FoilLabInput.Scroll * 0.1), prof.MinOrbitDist, prof.MaxOrbitDist);
            _oAz += _oVaz; _oEl = Clamp(_oEl + _oVel, -Math.PI * 0.02, Math.PI * 0.5 - 0.01);
            _oVaz *= 1 - 0.08 * 60 * dt; _oVel *= 1 - 0.08 * 60 * dt;
            var tU = ToUnity(_orbitTarget);
            var off = new Vector3((float)(Math.Cos(_oEl) * Math.Sin(_oAz)), (float)Math.Sin(_oEl), (float)(Math.Cos(_oEl) * Math.Cos(_oAz))) * (float)_oDist;
            var pU = tU + off;
            var pW = ToWeb(pU);
            double minY = cfg.minY + Clearance + WaterAt(pW, t);
            if (pW.y < minY) { pW.y = (float)minY; pU = ToUnity(pW); }
            _camWeb = pW; _curTarget = _orbitTarget;
            _camRotU = Quaternion.LookRotation(tU - pU, Vector3.up);
        }

        void Apply(Preset active, Cfg cfg, BoatCameraProfile prof, SimOutput o, double t, double dt)
        {
            Vector3 posW = _camWeb;
            Quaternion rotU = _camRotU;

            if (active == Preset.Follow || active == Preset.LowWater)
            {
                float bankDeg = (float)(-_horizon.EffectiveRollRad((int)active, prof) * SimMath.R2D);
                if (Math.Abs(bankDeg) > 1e-3f) rotU *= Quaternion.Euler(0f, 0f, bankDeg);
            }

            bool applyShake = (waveSlamShake || shake) && FoilLabSettings.CameraShake
                && (runner == null || !runner.Paused)
                && active != Preset.Orbit && active != Preset.Intro;
            if (applyShake)
            {
                var off = _slam.Offset;
                posW += new Vector3((float)off.x, (float)off.y, (float)off.z);
                if (active == Preset.LowWater)
                {
                    double minFloor = SampleChopEnvelope(posW, t) + prof.LowWaterMinClearance;
                    if (posW.y < minFloor) posW.y = (float)minFloor;
                }
                else if (active == Preset.Fpv)
                {
                    double minEye = WaterAt(posW, t) + 0.08;
                    if (posW.y < minEye) posW.y = (float)minEye;
                }
                rotU *= Quaternion.Euler((float)_slam.PitchDeg, (float)_slam.YawDeg, (float)_slam.RollDeg);
            }

            cam.transform.SetPositionAndRotation(ToUnity(posW), rotU);

            if (_defaultNearClip > 0f)
                cam.nearClipPlane = active == Preset.Fpv && !_intro ? Mathf.Clamp(helmNearClip, 0.03f, 0.25f) : _defaultNearClip;

            if (!manageFov) return;
            double target = FovTarget(active, prof, o.SpeedKt);
            if (active == Preset.Fpv && RailLockedView && !_intro && cam != null)   // the wide locked rail / wire lens, as a vertical FOV for this aspect
                target = 2 * Math.Atan(Math.Tan(railLockedHFov * 0.5 * D2R) / Clamp(cam.aspect, 0.3, 4)) * SimMath.R2D;
            if (active != Preset.Orbit && active != Preset.Intro && !_intro)
            {   // scroll wheel zooms the non-orbit views (orbit zooms by distance); narrower FOV = zoomed in. Small cats: the wheel trims the sheets
                if (!OverUI && !CatamaranCrewController.WheelSheets) _scrollZoom = Clamp(_scrollZoom - FoilLabInput.Scroll * 0.5, -Math.Log(3.0), Math.Log(3.0));
                var zkb = Keyboard.current;   // - / + (or numpad): zoom without the wheel, which trims the sheets on a small cat
                if (zkb != null && !OverUI)
                {
                    double zk = ((zkb[UnityEngine.InputSystem.Key.Minus].isPressed || zkb[UnityEngine.InputSystem.Key.NumpadMinus].isPressed) ? 1 : 0) - ((zkb[UnityEngine.InputSystem.Key.Equals].isPressed || zkb[UnityEngine.InputSystem.Key.NumpadPlus].isPressed) ? 1 : 0);
                    if (zk != 0) _scrollZoom = Clamp(_scrollZoom + zk * 0.9 * dt, -Math.Log(3.0), Math.Log(3.0));
                }
                target = Clamp(target * (active == Preset.Bow ? 1.0 : Math.Exp(_scrollZoom)), 12, 100);   // Foil view zooms by distance (see the drag-look block), not the lens
                if ((active == Preset.Follow || active == Preset.Bow) && !PromoShot) target = Clamp(target, 20, 60);   // Chase / Foil: the player's lens, zoom on top
                else if (active != Preset.Fpv) target = SailFov(target);   // sailing 45-55 deg vertical (promo 28-38): long lenses feel awful to play
            }
            else if (PromoShot && active == Preset.Orbit) target = promoVerticalFov;
            double fovOmega = active == Preset.Fpv ? 6.0 : 3.5;
            if (!_init) { _fovS = target; _fovV = 0; }
            else CritStep(ref _fovS, ref _fovV, target, fovOmega, dt);
            cam.fieldOfView = (float)_fovS;
        }
    }
}
