// CatamaranCrewController.cs — The small-cat crew under the player's weight control: S out / W in (trampoline, rail, wire), Q / E aft / fore,
// Ctrl crouch, A/D always the tiller (ManualHelm), and a world-anchored interact prompt on the trapeze wire, scoped exclusively to small beach
// catamarans ("hobie", "hobie16", "nacra17"). Auto-hooks into scenes with SimRunner without modifying FoilLab.unity.
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    [DefaultExecutionOrder(-150)]   // after ManualHelm (-200), before SimRunner (-100)
    public sealed class CatamaranCrewController : MonoBehaviour
    {
        public static CatamaranCrewController ActiveInstance { get; private set; }
        public static bool ManualOverrideActive => ActiveInstance != null && ActiveInstance.IsSmallCatActive && ActiveInstance.ManualCrewActive;
        /// <summary>A small cat is the active boat: Ctrl never sheets (it steps off the rail / crouches) and the mouse wheel sheets.</summary>
        public static bool SmallCatActiveNow => ActiveInstance != null && ActiveInstance.IsSmallCatActive;
        /// <summary>A small cat is sailing: you always have the tiller extension (A/D) and the main (the wheel), wherever the crew is.</summary>
        public static bool HelmingNow => SmallCatActiveNow;
        /// <summary>The wheel trims the main: small cat, the player sailing her (RMB steering included: zoom is on - / =).</summary>
        public static bool WheelSheets => HelmingNow;

        // Lean (see CatAutoLean): 0 sat out on the rail (hiked) .. 1 out on the trapeze wire. HUD and camera read these.
        public static bool LeanValid { get; private set; }
        public static float LeanNow { get; private set; }
        public static float LeanNeed { get; private set; }
        public static bool LeanAutoDriven { get; private set; }

        [Header("References")]
        [SerializeField] SimRunner runner;
        [SerializeField] ManualHelm helm;
        [SerializeField] CameraRig cameraRig;
        [SerializeField] BoatRigView rigView;

        [Header("Behavior")]
        [SerializeField] bool manualCrewActive;
        [SerializeField] bool autoCrossOnTack = true;
        [SerializeField] bool showVisualHelperOnClassCats = true;
        [SerializeField] bool showWirePrompt = true;
        [Tooltip("Show the articulated local sailor on class catamarans.")]
        [SerializeField] bool showCrewFigure = true;

        [Header("Configurable Controls")]
        // A/D are always the tiller (ManualHelm); the crew is on S (out) / W (in) and Q / E (aft / fore), in every view
        [SerializeField] Key outKey = Key.S;    // always out: trampoline -> rail -> wire
        [SerializeField] Key inKey = Key.W;     // always in: wire -> rail -> trampoline, and on across it to the far side
        [SerializeField] Key aftKey = Key.Q;
        [SerializeField] Key foreKey = Key.E;
        [SerializeField] Key trapezeInteractKey = Key.F;
        [SerializeField] Key outAltKey = Key.LeftShift;   // Shift: out, like S (rail -> wire, and out across the trampoline)
        [SerializeField] Key outAltKey2 = Key.RightShift;
        [SerializeField] Key crouchKey = Key.LeftCtrl;   // Ctrl: in, like W (hold to come in off the wire, tap off the rail); crouches on the trampoline
        [SerializeField] Key altCrouchKey = Key.RightCtrl;
        [SerializeField] Key crossTrampolineKey = Key.R;   // Space is the mainsheet dump (ManualHelm)

        readonly CatamaranCrewModel _model = new CatamaranCrewModel();
        readonly CatAutoLean _lean = new CatAutoLean();
        bool _leanOutHeld, _leanInHeld;   // the player's lean keys while the auto-crew has the weight (Shift / Ctrl, or S / W without the realistic controls)
        double _rollRateLee;
        Transform _visRoot, _figure, _vest, _head, _hips, _ringTrStbd, _ringTrPort;
        readonly Transform[] _thighs = new Transform[2], _shins = new Transform[2];
        readonly Transform[] _upperArms = new Transform[2], _forearms = new Transform[2], _hands = new Transform[2];
        MeshRenderer _ringMrStbd, _ringMrPort;
        ClassBoatView _classView;
        bool _firstPerson;
        LineRenderer _wireLrStbd, _wireLrPort;
        Material _suitMat, _vestMat, _skinMat, _wireMat, _wireHighlightMat, _ringMat, _ringHighlightMat;
        bool _initializedForBoat;
        string _activeClassId;
        bool _pendingInteractTrap, _pendingCrouchPress, _pendingCross, _heldCrouch;
        bool _pendingStepOff, _pendingTiller, _ctrlLatch;
        CameraRig.Preset _prevPreset = CameraRig.Preset.Follow;
        float _heldForeAft, _heldLateral;
        const float WireHoldS = 0.4f;   // hold out (S / Shift) this long to go out on the wire, in (W / Ctrl) to come in off it
        float _outHoldT, _inHoldT;

        bool _promptVisibleThisFrame, _promptTrapezed, _promptIsJib;
        string _promptTillerText;
        bool _tillerLook, _tillerGrabOk;   // the camera is on the tiller, in reach: E would grab it (_tillerGrabOk: it was when E went down)
        Vector3 _tillerAnchorU;
        Vector3 _promptWorldPosU;

        // Jib furl/stow: [E] near the jib toggles the target; the sim's JibFurl ramps to it (drives sail area, so power, heel and balance)
        const float JibInteractRadius = 2.4f, JibFurlRate = 0.6f;   // m (crew to jib CE, plan view); furl units per second
        float _jibFurlTarget = 1f; double _jibFurlVel;

        // Cached OnGUI prompt resources (allocated once on demand, freed in OnDestroy)
        Texture2D _pillTex, _keyTex, _borderTex;
        GUIStyle _keyStyle, _labelStyle, _subStyle;

        public CatamaranCrewModel Model => _model;
        public bool IsSmallCatActive => runner != null && runner.Sim != null && SmallCatBuoyancy.IsSmallCat(runner.Sim.Boat.Id);
        public bool ManualCrewActive { get => manualCrewActive; set => EnableManualCrew(value); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryAttachToActiveScene();
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) => TryAttachToActiveScene();

        static void TryAttachToActiveScene()
        {
            if (FindFirstObjectByType<CatamaranCrewController>() != null) return;
            var sr = FindFirstObjectByType<SimRunner>();
            if (sr == null) return;
            var go = new GameObject("CatamaranCrewController");
            go.AddComponent<CatamaranCrewController>().runner = sr;
        }

        public void EnableManualCrew(bool on)
        {
            if (manualCrewActive == on) return;
            manualCrewActive = on;
            if (!on && runner != null && runner.Sim != null)
                runner.Sim.DirectCrew = default;
            else if (on && IsSmallCatActive)
                runner.Sim.DirectCrew = _model.ToDirectCrewInput(runner.Sim.Boat);
        }

        public void SetFirstPerson(bool active)
        {
            if (_firstPerson == active) return;
            _firstPerson = active;
            if (_figure != null) ApplyFigureVisibility();
        }

        void ApplyFigureVisibility()
        {
            var mode = _firstPerson ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly
                                    : UnityEngine.Rendering.ShadowCastingMode.On;
            _vest.GetComponent<MeshRenderer>().shadowCastingMode = mode;
            _head.GetComponent<MeshRenderer>().shadowCastingMode = mode;
            _hips.GetComponent<MeshRenderer>().shadowCastingMode = mode;
        }

        void Awake()
        {
            ActiveInstance = this;
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
            if (runner != null) _classView = runner.GetComponent<ClassBoatView>();
            if (_classView == null) _classView = FindFirstObjectByType<ClassBoatView>();
            if (helm == null) helm = FindFirstObjectByType<ManualHelm>();
            if (cameraRig == null) cameraRig = FindFirstObjectByType<CameraRig>();
            if (rigView == null) rigView = FindFirstObjectByType<BoatRigView>();
        }

        void OnEnable()
        {
            ActiveInstance = this;
            if (runner != null) runner.Rebuilt += OnBoatRebuilt;
            OnBoatRebuilt();
        }

        void OnDisable()
        {
            if (ActiveInstance == this) ActiveInstance = null;
            _promptVisibleThisFrame = false;
            if (runner != null)
            {
                runner.Rebuilt -= OnBoatRebuilt;
                if (runner.Sim != null) runner.Sim.DirectCrew = default;
            }
            if (_visRoot != null) _visRoot.gameObject.SetActive(false);
            if (_classView != null) _classView.SetLocalCrewReplacement(false);
        }

        void OnDestroy()
        {
            if (_visRoot != null) Destroy(_visRoot.gameObject);
            if (_skinMat != null) Destroy(_skinMat);
            if (_suitMat != null) Destroy(_suitMat);
            if (_vestMat != null) Destroy(_vestMat);
            if (_wireMat != null) Destroy(_wireMat);
            if (_wireHighlightMat != null) Destroy(_wireHighlightMat);
            if (_ringMat != null) Destroy(_ringMat);
            if (_ringHighlightMat != null) Destroy(_ringHighlightMat);
            if (_pillTex != null) Destroy(_pillTex);
            if (_keyTex != null) Destroy(_keyTex);
            if (_borderTex != null) Destroy(_borderTex);
        }

        /// <summary>True when the crew is within reach of the jib (and not busy with the trapeze wire) on a boat that carries one.</summary>
        bool JibPromptAvailable()
        {
            if (runner == null || runner.Sim == null || !_initializedForBoat) return false;
            var rig = runner.Sim.Boat.Rig;
            if (rig.JibArea <= 0) return false;
            if (_model.IsCrossing || _model.Stance != CatamaranCrewStance.OnTrampoline || _model.AtTiller) return false;
            var o = runner.Sim.Out;
            double dx = o.CrewX - rig.JibCE.x, dz = o.CrewZ;
            return dx * dx + dz * dz < JibInteractRadius * JibInteractRadius;
        }

        void OnBoatRebuilt()
        {
            if (runner != null && runner.Settings != null && runner.Settings.controls != null)
                _jibFurlTarget = runner.Settings.controls.JibFurl > 0.5 ? 1f : 0f;
            _pendingInteractTrap = _pendingCrouchPress = _pendingCross = _heldCrouch = false;
            _pendingStepOff = _pendingTiller = _ctrlLatch = false;
            _heldForeAft = _heldLateral = 0f; _outHoldT = _inHoldT = 0f;
            _promptVisibleThisFrame = false;
            if (rigView == null) rigView = FindFirstObjectByType<BoatRigView>();
            if (runner == null || runner.Sim == null) { _initializedForBoat = false; return; }
            string id = runner.Sim.Boat.Id;
            _activeClassId = id;
            if (!SmallCatBuoyancy.IsSmallCat(id))
            {
                runner.Sim.DirectCrew = default;
                _initializedForBoat = false;
                if (_visRoot != null) _visRoot.gameObject.SetActive(false);
                return;
            }
            var o = runner.Sim.Out;
            _model.Reset(runner.Sim.Boat, o != null && o.CrewSide != 0 ? o.CrewSide : 1,
                o != null ? o.CrewMode : runner.Sim.Ctl.CrewMode,
                runner.Sim.Ctl.CrewX);
            _lean.Reset(_model.LeanLevel);
            _leanOutHeld = _leanInHeld = false; _rollRateLee = 0;
            LeanValid = false;
            _initializedForBoat = true;
            runner.Sim.DirectCrew = manualCrewActive ? _model.ToDirectCrewInput(runner.Sim.Boat) : default;
        }

        static bool KeyHeld(Keyboard kb, Key k) => kb != null && k != Key.None && kb[k].isPressed;
        static bool KeyHeld(Keyboard kb, Key primary, Key alt)
            => kb != null && ((primary != Key.None && kb[primary].isPressed) || (alt != Key.None && kb[alt].isPressed));
        static bool KeyPressed(Keyboard kb, Key k) => kb != null && k != Key.None && kb[k].wasPressedThisFrame;

        bool LiveGameplayActive =>
            IsSmallCatActive
            && !(runner != null && runner.Paused)
            && Time.timeScale > 0.01f
            && (cameraRig == null || cameraRig.isActiveAndEnabled);

        void Update()
        {
            if (!LiveGameplayActive)
            {
                _pendingInteractTrap = _pendingCrouchPress = _pendingCross = _heldCrouch = false;
                _pendingStepOff = _pendingTiller = _ctrlLatch = _tillerLook = _tillerGrabOk = false;
                _heldForeAft = _heldLateral = 0f; _outHoldT = _inHoldT = 0f;
                if (runner != null && runner.Sim != null) runner.Sim.CrewBalanceInput = 0.0;
                _leanOutHeld = _leanInHeld = false;
                return;
            }
            if (!_initializedForBoat || !string.Equals(_activeClassId, runner.Sim.Boat.Id, System.StringComparison.OrdinalIgnoreCase))
                OnBoatRebuilt();

            // Rail-locked scheme, the same in every view. A/D steer and the wheel trims the main wherever you are (ManualHelm). S always takes
            // you out (trampoline -> rail -> wire), W always in (wire -> rail -> trampoline); on the trampoline W / S walk you across: S toward
            // the windward rail (walk into it and you sit on it), W away from it, through the centre to the far rail, which is a cross.
            // Q / E move you aft / fore: scooch along the rail, shuffle on the wire, walk on the trampoline. R crosses outright, Ctrl crouches
            // (on the wire it draws you in), F hooks / unhooks or takes the tiller / furls the jib, Space dumps the main.
            var kb = Keyboard.current;
            // Arcade (default): the crew finds the weight spot itself; no crew keys. Realistic: Shift out, Ctrl in / crouch, W S Q E shuffle along
            // the rail relative to the camera (see CameraRelativeShuffle). Shift / Ctrl + wheel are the main / jib sheets (ManualHelm), so a wheel
            // turn while one is held cancels its crew action until it is let go.
            bool realistic = FoilLabSettings.RealisticControls;
            if (!realistic && manualCrewActive) EnableManualCrew(false);
            bool rawShift = realistic && KeyHeld(kb, outAltKey, outAltKey2), rawCtrl = realistic && KeyHeld(kb, crouchKey, altCrouchKey);
            if (FoilLabInput.Scroll != 0f) { if (rawShift) _shiftScrolled = true; if (rawCtrl) _ctrlScrolled = true; }
            if (!rawShift) _shiftScrolled = false;
            if (!rawCtrl) _ctrlScrolled = false;
            bool shiftHeld = rawShift && !_shiftScrolled;
            float foreAft = 0f, outAmt = shiftHeld ? 1f : 0f;   // foreAft +1 toward the bow; outAmt +1 toward the windward rail (out), -1 in
            float latMove = 0f;   // the move keys' push toward / away from the windward rail: these (not Shift / Ctrl) take the weight from the auto-crew
            if (realistic) { CameraRelativeMove(kb, out foreAft, out float lat); latMove = lat; outAmt = Mathf.Clamp(outAmt + lat, -1f, 1f); }
            float inOut = outAmt > 0.5f ? 1f : outAmt < -0.5f ? -1f : 0f;       // +1 out
            // Lean while the auto-crew has the weight: Shift out / Ctrl in (realistic), or S out / W in (arcade). The auto-crew keeps its lean for a few
            // seconds after the key is let go, so a gust you can see coming can be met before the hull lifts. (The sim's own balance lever is not used.)
            runner.Sim.CrewBalanceInput = 0.0;
            if (realistic) { _leanOutHeld = shiftHeld; _leanInHeld = rawCtrl && !_ctrlScrolled; }
            else { _leanOutHeld = KeyHeld(kb, Key.S); _leanInHeld = KeyHeld(kb, Key.W); }
            bool wasManual = manualCrewActive;
            bool latIn = inOut < 0f;
            bool inPressed = latIn && !_prevLatIn;
            _prevLatIn = latIn;
            bool interactE = KeyPressed(kb, trapezeInteractKey);
            bool ctrlHeld = rawCtrl && !_ctrlScrolled;
            bool ctrlPressed = realistic && (KeyPressed(kb, crouchKey) || KeyPressed(kb, altCrouchKey));
            bool cross = realistic && KeyPressed(kb, crossTrampolineKey);
            if (!ctrlHeld) _ctrlLatch = false;
            bool outHeld = inOut > 0f, inHeld = ctrlHeld || latIn;
            float pOut = _outHoldT, pIn = _inHoldT;
            _outHoldT = outHeld ? _outHoldT + Time.deltaTime : 0f;
            _inHoldT = inHeld ? _inHoldT + Time.deltaTime : 0f;
            bool outFire = pOut < WireHoldS && _outHoldT >= WireHoldS, inFire = pIn < WireHoldS && _inHoldT >= WireHoldS;

            if (KeyPressed(kb, Key.Tab)) ToggleFirstPerson();

            bool jibToggle = interactE && JibPromptAvailable();
            if (jibToggle) _jibFurlTarget = _jibFurlTarget > 0.5f ? 0f : 1f;

            // a move key (W S Q E), cross or interact takes the crew from the auto-crew; from then on the weight is yours. Shift / Ctrl alone only lean
            if (!manualCrewActive && (Mathf.Abs(latMove) > 0.5f || foreAft != 0f || cross || (interactE && !jibToggle)))
                EnableManualCrew(true);

            bool onTramp = _model.Stance == CatamaranCrewStance.OnTrampoline;
            _tillerAnchorU = default;
            bool look = manualCrewActive && onTramp && !_model.IsCrossing && TillerLookedAt(out _tillerAnchorU);
            _tillerLook = look && !_model.AtTiller;
            if (manualCrewActive)
            {
                // the wire is a press and hold (WireHoldS) either way, so a tap never throws you out or pulls you in by accident;
                // in off the rail onto the trampoline is a tap (W or Ctrl). Not on the frame the crew was taken
                if (wasManual && !_model.IsCrossing)
                {
                    if (inFire && _model.Stance == CatamaranCrewStance.Trapeze) _pendingInteractTrap = true;   // in off the wire, onto the rail
                    else if ((inPressed || ctrlPressed) && _model.Stance == CatamaranCrewStance.Hiking) _pendingStepOff = true;   // in off the rail, onto the trampoline
                    else if (outFire && _model.Stance == CatamaranCrewStance.Hiking) _pendingInteractTrap = true;   // out onto the wire
                }
                if (interactE && !jibToggle)
                {
                    if (onTramp) { if (_model.AtTiller || _tillerLook) { _pendingTiller = true; _tillerGrabOk = _tillerLook; } }   // grabbing needs you to be looking at it
                    else _pendingInteractTrap = true;
                }
                if (cross && !onTramp) _pendingCross = true;
            }

            int windward = runner.Sim.St.TackSide < 0 ? -1 : 1;   // the side the crew sits out on (SnapToRail's side)
            _heldForeAft = foreAft;
            _heldLateral = onTramp && !_model.AtTiller ? outAmt * windward : 0f;   // trampoline: toward the windward rail (camera-relative move or Shift), or away from it
            // crouch on the trampoline; on the wire, holding in (W / Ctrl) crouches you in toward the rail while the hold runs, then the unhook
            // steps you in (CatamaranCrewModel.StepIn). Let go early and you straighten back out on the wire
            _heldCrouch = (ctrlHeld && !_ctrlLatch && onTramp) || (inHeld && _model.Stance == CatamaranCrewStance.Trapeze && !_model.IsCrossing);
        }

        bool _shiftScrolled, _ctrlScrolled, _prevLatIn;

        /// <summary>The move keys as a push on the screen (up = into it, right = right), then onto the boat: foreAft +1 toward the bow, lateral +1
        /// toward the windward rail. Keys: W S Q E, or W A S D with native WASD (FoilLabSettings.NativeWasd). Looking forward W goes forward, looking
        /// aft W goes aft, looking out over the windward rail W goes out. The boat's windward rail is side TackSide (SnapToRail's side).</summary>
        void CameraRelativeMove(Keyboard kb, out float foreAft, out float lateral)
        {
            foreAft = lateral = 0f;
            if (kb == null) return;
            bool native = FoilLabSettings.NativeWasd;
            float x = (KeyHeld(kb, native ? Key.D : Key.E) ? 1f : 0f) - (KeyHeld(kb, native ? Key.A : Key.Q) ? 1f : 0f);
            float y = (KeyHeld(kb, Key.W) ? 1f : 0f) - (KeyHeld(kb, Key.S) ? 1f : 0f);
            if (x == 0f && y == 0f) return;
            var cam = Camera.main;
            if (cam == null || runner == null) { foreAft = y; lateral = x; return; }
            runner.GetInterpolatedPose(out _, out var br);
            int windward = runner.Sim.St.TackSide < 0 ? -1 : 1;
            Vector3 bow = br * Vector3.right, outward = br * Vector3.back * windward, cf = cam.transform.forward, cr = cam.transform.right;
            bow.y = outward.y = cf.y = cr.y = 0f;
            if (bow.sqrMagnitude < 1e-4f || cf.sqrMagnitude < 1e-4f || cr.sqrMagnitude < 1e-4f) { foreAft = y; lateral = x; return; }   // camera straight up / down
            Vector3 move = cf.normalized * y + cr.normalized * x;
            if (move.sqrMagnitude > 1f) move.Normalize();
            foreAft = Vector3.Dot(move, bow.normalized);
            lateral = Vector3.Dot(move, outward.normalized);
        }

        const float TillerReach = 3.4f, TillerLookSlackM = 0.18f, TillerLookConeDeg = 9f;

        /// <summary>True when the camera is looking at the tiller within reach: the view ray hits the tiller arm / rudder castings (a little
        /// fattened), or passes within a small cone of them. Without a glb tiller to look at, standing at the station counts.
        /// anchorU = where the E prompt sits (Unity world).</summary>
        bool TillerLookedAt(out Vector3 anchorU)
        {
            anchorU = default;
            var drv = GlbHardwareDriver.Active;
            if (drv != null && drv.isActiveAndEnabled && drv.HasTillerGrab && drv.TillerGrabBounds(out var b))
            {
                var cam = Camera.main;
                if (cam == null) return false;
                anchorU = b.center + Vector3.up * 0.3f;
                Vector3 eye = cam.transform.position, fwd = cam.transform.forward;
                var fat = b; fat.Expand(TillerLookSlackM * 2f);
                if (fat.IntersectRay(new Ray(eye, fwd), out float d) && d <= TillerReach) return true;
                Vector3 to = b.center - eye;
                float dist = to.magnitude;
                return dist <= TillerReach && dist > 1e-3f && Vector3.Angle(fwd, to) <= TillerLookConeDeg;
            }
            if (_model.NearTiller)
            {
                var ta = _model.TillerAnchorLocal(runner.Sim.Boat);
                runner.GetInterpolatedPose(out var bp, out var br);
                anchorU = bp + br * SimToUnity.Point(ta.x, ta.y, ta.z);
                return true;
            }
            return false;
        }

        void EnterFirstPerson()
        {
            if (cameraRig == null || cameraRig.Current == CameraRig.Preset.Fpv) return;
            var cur = cameraRig.Current;
            _prevPreset = cur == CameraRig.Preset.Intro ? CameraRig.Preset.Follow : cur;
            cameraRig.Choose(CameraRig.Preset.Fpv);
        }

        void ToggleFirstPerson()
        {
            if (cameraRig == null) return;
            if (cameraRig.Current == CameraRig.Preset.Fpv)
                cameraRig.Choose(_prevPreset == CameraRig.Preset.Fpv ? CameraRig.Preset.Follow : _prevPreset);
            else EnterFirstPerson();
        }

        void FixedUpdate()
        {
            if (!IsSmallCatActive || !_initializedForBoat) return;
            var sim = runner.Sim;
            var o = sim.Out;
            double dt = Time.fixedDeltaTime;

            if (runner.Settings != null && runner.Settings.controls != null && sim.Boat.Rig.JibArea > 0)
            {
                var ctl = runner.Settings.controls;
                double jf = ctl.JibFurl; FoilLab.Sim.Actuator.Ease(ref jf, ref _jibFurlVel, _jibFurlTarget, dt, FoilLab.Sim.DeckInteraction.FurlSeconds); ctl.JibFurl = jf;
            }

            if (!manualCrewActive)
            {
                _pendingInteractTrap = _pendingCrouchPress = _pendingCross = false;
                _pendingStepOff = _pendingTiller = false;
                StepAutoCrew(sim, o, dt);
                return;
            }
            UpdateLeanReadout(sim, o, dt, false);


            var cmd = new CatamaranCrewCommand
            {
                RailLock = true,
                ForeAftInput = _heldForeAft,
                LateralInput = _heldLateral,
                InteractTrapeze = _pendingInteractTrap,
                TillerInteract = _pendingTiller,
                TillerTarget = _tillerGrabOk,
                StepOffRail = _pendingStepOff,
                CrouchHeld = _heldCrouch,
                CrouchPressed = _pendingCrouchPress,
                RailRelativeTrapeze = false,
                CrossTrampoline = _pendingCross,
                AutoCrossOnTack = autoCrossOnTack,
                BoatSpeedKt = sim.Out != null ? sim.Out.SpeedKt : 0,
            };
            _pendingInteractTrap = false;
            _pendingCrouchPress = false;
            _pendingCross = false;
            _pendingStepOff = false;
            _pendingTiller = false;

            _model.Step(sim.Boat, sim.St.TackSide, in cmd, dt);
            var direct = _model.ToDirectCrewInput(sim.Boat);
            sim.DirectCrew = direct;

            if (runner.Settings != null && runner.Settings.controls != null)
            {
                runner.Settings.controls.CrewMode = direct.Mode;
                runner.Settings.controls.CrewX = direct.ForeAftNorm;
            }
        }

        // The auto-crew: locked to the rail (or the wire), the weight moving slowly (CatAutoLean). It leans out only as the windward hull flies or is
        // on the edge of it; the player's lean keys override it and are held a few seconds. The pose drives the sim (DirectCrew), so the weight on the
        // boat and the body on screen are the same continuous thing.
        void StepAutoCrew(FoilSim sim, SimOutput o, double dt)
        {
            if (o == null) return;
            int side = sim.St.TackSide < 0 ? -1 : 1;
            if (_model.Stance == CatamaranCrewStance.OnTrampoline && !_model.IsCrossing)
            {   // taking the weight from a walk on the trampoline, or the boat's first step: sit on the windward rail
                _model.SnapToRail(side);
                _lean.Reset(0.0);
            }
            UpdateLeanReadout(sim, o, dt, true);
            double target = CatAutoLean.ForeAftTarget(o.SpeedKt, o.BowImmersion);
            var cmd = new CatamaranCrewCommand
            {
                RailLock = true,
                AutoCrossOnTack = autoCrossOnTack,
                ForeAftInput = CatAutoLean.ForeAftInput(_model.ForeAftNorm, target),
                UseAutoLean = true,
                AutoLean = _lean.Lean,
                BoatSpeedKt = o.SpeedKt,
            };
            _model.Step(sim.Boat, sim.St.TackSide, in cmd, dt);
            var direct = _model.ToDirectCrewInput(sim.Boat);
            sim.DirectCrew = direct;
            if (runner.Settings != null && runner.Settings.controls != null)
            {
                runner.Settings.controls.CrewMode = direct.Mode;
                runner.Settings.controls.CrewX = direct.ForeAftNorm;
            }
        }

        /// <summary>Feeds CatAutoLean from the boat's heel and the windward hull's immersion and publishes the lean for the HUD / camera.
        /// drive false: the player's manual crew has the weight; the lean just follows the model.</summary>
        void UpdateLeanReadout(FoilSim sim, SimOutput o, double dt, bool drive)
        {
            if (o == null) return;
            var st = sim.St;
            int side = st.TackSide < 0 ? -1 : 1;
            double heelLee = -st.Ph * side * SimMath.R2D;
            _rollRateLee = -st.P * side * SimMath.R2D;
            var cs = o.Contacts;
            double depth = 0.0;
            if (cs != null)
                for (int i = 0; i < cs.Length; i++)
                    if (cs[i].Depth > depth && (cs[i].Local.z >= 0.0) == (side > 0)) depth = cs[i].Depth;
            var inp = new CatLeanInput
            {
                HeelLeeDeg = heelLee, RollRateLeeDegS = _rollRateLee,
                WindwardWet01 = Mathf.Clamp01((float)(depth / 0.06)),
                PlayerOut = _leanOutHeld, PlayerIn = _leanInHeld,
            };
            _lean.Step(in inp, dt, drive, _model.LeanLevel);
            LeanValid = true; LeanAutoDriven = drive;
            LeanNow = (float)(drive ? _lean.Lean : _model.LeanLevel);
            LeanNeed = (float)_lean.Need;
        }

        void LateUpdate()
        {
            _promptVisibleThisFrame = false;
            var tillerGlb = GlbHardwareDriver.Active;
            if (tillerGlb != null)
            {   // a faint outline on the tiller arm and rudder castings while you walk the trampoline; stronger when you look at them
                bool walkNearTiller = IsSmallCatActive && _initializedForBoat && manualCrewActive && LiveGameplayActive
                    && _model.Stance == CatamaranCrewStance.OnTrampoline && !_model.AtTiller && !_model.IsCrossing;
                tillerGlb.SetTillerHighlight(walkNearTiller ? (_tillerLook ? 2 : 1) : 0);
            }
            if (!IsSmallCatActive || !_initializedForBoat)
            {
                if (_visRoot != null && _visRoot.gameObject.activeSelf) _visRoot.gameObject.SetActive(false);
                return;
            }

            runner.GetInterpolatedPose(out var boatPos, out var boatRot);
            bool hobie14 = string.Equals(runner.Sim.Boat.Id, "hobie", System.StringComparison.OrdinalIgnoreCase);

            // World-anchored [E] interact prompt on the active/nearest trapeze wire for all small cats
            _promptTillerText = null;
            if (showWirePrompt && FoilLabHud.PromptsAllowed && LiveGameplayActive && manualCrewActive && !_model.IsCrossing
                && _model.Stance == CatamaranCrewStance.OnTrampoline && (_model.AtTiller || _tillerLook) && !JibPromptAvailable())
            {   // looking at the tiller (or holding it): E takes it (leaves WASD walking) or lets go
                _promptWorldPosU = _tillerAnchorU;
                _promptTrapezed = false; _promptIsJib = false;
                _promptTillerText = _model.AtTiller ? "Leave tiller" : "Take tiller";
                _promptVisibleThisFrame = true;
            }
            else if (showWirePrompt && FoilLabHud.PromptsAllowed && LiveGameplayActive && !_model.IsCrossing && _model.WirePromptVisible
                && _model.Stance != CatamaranCrewStance.OnTrampoline)
            {
                int side = _model.PromptWireSide;
                Vector3 anchorWeb;
                if (hobie14 && rigView != null && rigView.TryGetTrapRing(side, out var rigRingWeb))
                    anchorWeb = rigRingWeb;
                else
                {
                    var a = _model.PromptAnchorLocal;
                    anchorWeb = new Vector3((float)a.x, (float)a.y, (float)a.z);
                }
                _promptWorldPosU = boatPos + boatRot * SimToUnity.Point(anchorWeb.x, anchorWeb.y, anchorWeb.z);
                _promptTrapezed = _model.Stance == CatamaranCrewStance.Trapeze;
                _promptIsJib = false;
                _promptVisibleThisFrame = true;
            }
            else if (showWirePrompt && FoilLabHud.PromptsAllowed && LiveGameplayActive && JibPromptAvailable())
            {
                var ce = runner.Sim.Boat.Rig.JibCE;
                _promptWorldPosU = boatPos + boatRot * SimToUnity.Point(ce.x, ce.y, 0);
                _promptTrapezed = false;
                _promptIsJib = true;
                _promptVisibleThisFrame = true;
            }

            bool showHelper = showVisualHelperOnClassCats && !hobie14;
            bool riggedSailor = SailorRigController.DrawsCrew;   // the rigged Humanoid sailor stands in for the primitive figure
            if (_classView != null) _classView.SetLocalCrewReplacement(showHelper && (showCrewFigure || riggedSailor));
            if (!showHelper)
            {
                if (_visRoot != null && _visRoot.gameObject.activeSelf) _visRoot.gameObject.SetActive(false);
                return;
            }

            EnsureVisuals();
            if (!_visRoot.gameObject.activeSelf) _visRoot.gameObject.SetActive(true);
            _visRoot.SetPositionAndRotation(boatPos, boatRot);

            var boat = runner.Sim.Boat;
            var o = runner.Sim.Out;
            var cgWeb = new Vector3((float)_model.Pos.x, (float)_model.Pos.y, (float)_model.Pos.z);   // the drawn crew is the model's instant pose (the physics' weight trails it)
            var feetWeb = new Vector3((float)_model.FeetLocal.x, (float)_model.FeetLocal.y, (float)_model.FeetLocal.z);
            var bodyU = SimToUnity.Point(cgWeb.x, cgWeb.y, cgWeb.z);
            var feetU = SimToUnity.Point(feetWeb.x, feetWeb.y, feetWeb.z);

            bool drawFigure = showCrewFigure && !riggedSailor;
            _figure.gameObject.SetActive(drawFigure);
            if (drawFigure) PoseSailor(bodyU, feetU, (float)o.CrewCrouch);

            Vector3 houndsU = SimToUnity.Point(_model.HoundsLocal);
            if (_classView != null && _classView.TryGetHoundsLocal(out var houndsL)) houndsU = houndsL;   // hang from where the shrouds meet the mast (boat frame: _visRoot has the class root's pose)
            Vector3 stbdRingU = SimToUnity.Point(_model.WireRingLocal(boat, +1));
            Vector3 portRingU = SimToUnity.Point(_model.WireRingLocal(boat, -1));
            int hiSide = _model.PromptWireSide;

            UpdateWireAndRing(_wireLrStbd, _ringTrStbd, _ringMrStbd, houndsU, stbdRingU, hiSide > 0 && !_promptTrapezed);   // hooked on: the ring sits plain at his harness, no orange
            UpdateWireAndRing(_wireLrPort, _ringTrPort, _ringMrPort, houndsU, portRingU, hiSide < 0 && !_promptTrapezed);
        }

        void UpdateWireAndRing(LineRenderer lr, Transform ringTr, MeshRenderer ringMr, Vector3 houndsU, Vector3 ringU, bool highlighted)
        {
            if (lr != null)
            {
                lr.enabled = true;
                lr.SetPosition(0, houndsU);
                lr.SetPosition(1, ringU);
                // the wire is rigging, drawn like the glb's own shrouds (thin, black); only the ring lights up for the hook prompt
                lr.startWidth = 0.006f;
                lr.endWidth = 0.006f;
                lr.sharedMaterial = _wireMat;
            }
            if (ringTr != null)
            {
                ringTr.localPosition = ringU;
                ringTr.localScale = Vector3.one * (highlighted ? 0.072f : 0.048f);
            }
            if (ringMr != null)
                ringMr.sharedMaterial = highlighted ? _ringHighlightMat : _ringMat;
        }

        void OnGUI()
        {
            if (SailingSim.UI.UiVisibility.Hidden) return;
            if (!_promptVisibleThisFrame) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 sp = cam.WorldToScreenPoint(_promptWorldPosU);
            if (sp.z <= 0.15f) return;

            EnsureGuiResources();

            float w = _promptTrapezed ? 196f : _promptIsJib || _promptTillerText != null ? 140f : 126f;
            float h = _promptTrapezed ? 44f : 28f;
            float x = Mathf.Clamp(sp.x - w * 0.5f, 12f, Screen.width - w - 12f);
            float y = Mathf.Clamp(Screen.height - sp.y - h - 10f, 12f, Screen.height - h - 12f);

            GUI.DrawTexture(new Rect(x - 1f, y - 1f, w + 2f, h + 2f), _borderTex);
            GUI.DrawTexture(new Rect(x, y, w, h), _pillTex);
            GUI.DrawTexture(new Rect(x + 5f, y + 4f, 20f, 20f), _keyTex);
            GUI.Label(new Rect(x + 5f, y + 4f, 20f, 20f), "F", _keyStyle);
            string label = _promptTillerText != null ? _promptTillerText
                : _promptIsJib ? (_jibFurlTarget > 0.5f ? "Furl jib" : "Unfurl jib") : _promptTrapezed ? "Unhook wire" : "Trapeze";
            GUI.Label(new Rect(x + 30f, y + 4f, w - 34f, 20f), label, _labelStyle);
            if (_promptTrapezed)
                GUI.Label(new Rect(x + 8f, y + 24f, w - 16f, 16f), "Q/E slide · W in · Ctrl crouch", _subStyle);
        }

        void EnsureGuiResources()
        {
            if (_pillTex != null) return;
            _pillTex = MakeSolidTex(new Color(0.05f, 0.09f, 0.14f, 0.88f));
            _keyTex = MakeSolidTex(new Color(0.98f, 0.66f, 0.16f, 1f));
            _borderTex = MakeSolidTex(new Color(0.98f, 0.66f, 0.16f, 0.85f));
            _keyStyle = new GUIStyle
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.06f, 0.08f, 0.12f, 1f) },
            };
            _labelStyle = new GUIStyle
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white },
            };
            _subStyle = new GUIStyle
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 10,
                normal = { textColor = new Color(0.78f, 0.86f, 0.94f, 0.95f) },
            };
        }

        static Texture2D MakeSolidTex(Color c)
        {
            var t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        void EnsureVisuals()
        {
            if (_visRoot != null) return;
            _visRoot = new GameObject("CatCrewVisual").transform;
            var sh = Shader.Find("FoilLab/BoatLit") ?? Shader.Find("Standard");
            _suitMat = MakeMat(sh, new Color(0.12f, 0.16f, 0.22f));
            _vestMat = MakeMat(sh, new Color(0.95f, 0.38f, 0.14f));
            _wireMat = MakeMat(sh, new Color(0.04f, 0.04f, 0.045f));   // black, like the shrouds
            _wireHighlightMat = MakeMat(sh, new Color(0.98f, 0.74f, 0.22f));
            _ringMat = MakeMat(sh, new Color(0.80f, 0.84f, 0.88f));
            _ringHighlightMat = MakeMat(sh, new Color(1.00f, 0.68f, 0.16f));

            _figure = new GameObject("Catamaran Sailor").transform;
            _figure.SetParent(_visRoot, false);
            _skinMat = MakeMat(sh, new Color(0.68f, 0.49f, 0.34f));
            _hips = FigurePart("Harness", _suitMat);
            _vest = FigurePart("Buoyancy Vest", _vestMat);
            _head = FigurePart("Head", _skinMat);
            for (int i = 0; i < 2; i++)
            {
                string side = i == 0 ? "Port " : "Starboard ";
                _thighs[i] = FigurePart(side + "Thigh", _suitMat);
                _shins[i] = FigurePart(side + "Shin", _suitMat);
                _upperArms[i] = FigurePart(side + "Upper Arm", _suitMat);
                _forearms[i] = FigurePart(side + "Forearm", _suitMat);
                _hands[i] = FigurePart(side + "Hand", _skinMat);
            }
            ApplyFigureVisibility();

            _wireLrStbd = MakeWireLr("TrapezeWireStbd");
            _wireLrPort = MakeWireLr("TrapezeWirePort");
            (_ringTrStbd, _ringMrStbd) = MakeRing("TrapezeRingStbd");
            (_ringTrPort, _ringMrPort) = MakeRing("TrapezeRingPort");
        }

        Transform FigurePart(string name, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(_figure, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        void PoseSailor(Vector3 pelvis, Vector3 feet, float crouch)
        {
            Vector3 brace = Vector3.ProjectOnPlane(pelvis - feet, Vector3.right);
            bool trapezed = _model.Stance == CatamaranCrewStance.Trapeze && !_model.IsCrossing;
            float lean = trapezed ? 0.85f : _model.Stance == CatamaranCrewStance.Hiking ? 0.6f : 0.25f;
            Vector3 up = Vector3.Slerp(Vector3.up, (brace + Vector3.up * 0.12f).normalized, lean);
            Vector3 transverse = Vector3.Cross(up, Vector3.right);
            Vector3 inward = transverse * -_model.ActiveSide;
            Quaternion rotation = Quaternion.LookRotation(Vector3.right, up);
            Vector3 chest = pelvis + up * (0.29f - 0.06f * crouch);

            Place(_hips, pelvis, rotation, new Vector3(0.28f, 0.27f, 0.24f));
            Place(_vest, chest, rotation, new Vector3(0.38f, 0.49f, 0.28f));
            Place(_head, chest + up * 0.34f, rotation, new Vector3(0.19f, 0.24f, 0.19f));

            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;
                Vector3 hip = pelvis + transverse * (0.10f * side);
                Vector3 boot = feet + Vector3.right * (0.14f * side) + Vector3.up * 0.05f;
                Vector3 knee = Vector3.Lerp(hip, boot, 0.52f)
                               + Vector3.right * Mathf.Lerp(0.21f, 0.07f, lean)
                               + Vector3.up * (0.04f + 0.09f * crouch);
                Segment(_thighs[i], hip, knee, 0.15f);
                Segment(_shins[i], knee, boot, 0.11f);

                Vector3 shoulder = chest + up * 0.10f + inward * (0.16f * side);
                Vector3 hand = pelvis + Vector3.right * (i == 0 ? -0.20f : 0.35f)
                               + inward * (i == 0 ? -0.19f : 0.30f) + up * 0.29f;
                Vector3 elbow = Vector3.Lerp(shoulder, hand, 0.55f) - up * 0.16f + inward * (side * 0.06f);
                Segment(_upperArms[i], shoulder, elbow, 0.105f);
                Segment(_forearms[i], elbow, hand, 0.085f);
                Place(_hands[i], hand, rotation, Vector3.one * 0.083f);
            }
        }

        static void Segment(Transform part, Vector3 start, Vector3 end, float diameter)
        {
            Vector3 axis = end - start;
            Place(part, (start + end) * 0.5f, Quaternion.FromToRotation(Vector3.up, axis),
                new Vector3(diameter, axis.magnitude + diameter * 0.6f, diameter));
        }

        static void Place(Transform part, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            part.SetLocalPositionAndRotation(position, rotation);
            part.localScale = scale;
        }

        LineRenderer MakeWireLr(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_visRoot, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.positionCount = 2;
            lr.startWidth = 0.011f;
            lr.endWidth = 0.011f;
            lr.sharedMaterial = _wireMat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return lr;
        }

        (Transform tr, MeshRenderer mr) MakeRing(string name)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(_visRoot, false);
            go.transform.localScale = Vector3.one * 0.05f;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = _ringMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return (go.transform, mr);
        }

        static Material MakeMat(Shader sh, Color c)
        {
            var m = new Material(sh);
            var lc = c.linear;
            if (m.HasProperty("_BaseColor")) m.SetVector("_BaseColor", new Vector4(lc.r, lc.g, lc.b, 1f));
            else if (m.HasProperty("_Color")) m.SetColor("_Color", lc);
            return m;
        }
    }
}
