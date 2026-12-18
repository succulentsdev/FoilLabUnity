// CatamaranCrewController.cs — Interactive 2D WASD trampoline, Ctrl crouch, rail-relative A/D trapeze rail-walking,
// W/S wire extension, and world-anchored [E] interact prompt on the trapeze wire, scoped exclusively to small beach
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
        /// <summary>Crew in hand and off the rail, free on the trampoline (not at the tiller): WASD walk, nobody is steering or trimming.</summary>
        public static bool PlayerWalking => ManualOverrideActive && ActiveInstance._model.Stance == CatamaranCrewStance.OnTrampoline && !ActiveInstance._model.AtTiller;
        /// <summary>The player has the boat: sat on the rail, trapezed, at the tiller, or the auto crew has it. A/D steer, the wheel sheets.</summary>
        public static bool HelmingNow => SmallCatActiveNow && !PlayerWalking;
        /// <summary>Right mouse held: the wheel zooms the camera instead of trimming the sheets.</summary>
        public static bool WheelZoomsCamera => Mouse.current != null && Mouse.current.rightButton.isPressed;
        /// <summary>The wheel trims the sheets: small cat, steering from the rail / trapeze / tiller, right mouse not held.</summary>
        public static bool WheelSheets => HelmingNow && !WheelZoomsCamera;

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
        [SerializeField] Key foreKey = Key.W;
        [SerializeField] Key aftKey = Key.S;
        [SerializeField] Key portKey = Key.A;
        [SerializeField] Key starboardKey = Key.D;
        [SerializeField] Key slideLeftKey = Key.Q;    // on the rail / wire: Q slides you screen-left, E screen-right (camera-relative, so it holds on both tacks)
        [SerializeField] Key slideRightKey = Key.E;
        [SerializeField] Key trapezeInteractKey = Key.F;
        [SerializeField] Key crouchKey = Key.LeftCtrl;
        [SerializeField] Key altCrouchKey = Key.RightCtrl;
        [SerializeField] Key crossTrampolineKey = Key.R;   // Space is the mainsheet dump (ManualHelm)

        readonly CatamaranCrewModel _model = new CatamaranCrewModel();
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
        bool _pendingStepOff, _pendingTiller, _pendingSnapRail, _ctrlLatch;
        CameraRig.Preset _prevPreset = CameraRig.Preset.Follow;
        float _heldForeAft, _heldLateral;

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
            _pendingStepOff = _pendingTiller = _pendingSnapRail = _ctrlLatch = false;
            _heldForeAft = _heldLateral = 0f;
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
                _pendingStepOff = _pendingTiller = _pendingSnapRail = _ctrlLatch = _tillerLook = _tillerGrabOk = false;
                _heldForeAft = _heldLateral = 0f;
                return;
            }
            if (!_initializedForBoat || !string.Equals(_activeClassId, runner.Sim.Boat.Id, System.StringComparison.OrdinalIgnoreCase))
                OnBoatRebuilt();

            // Rail-locked scheme. On the rail (sat out or trapezed) and at the tiller, A/D steer and the wheel sheets (ManualHelm); Q/E slide you
            // screen-left / right along the rail (RailSlide), R crosses the trampoline, Space dumps the main. W climbs: wire -> rail -> 1st-person WASD walking; S goes back down: rail -> wire (F also hooks / unhooks).
            // Ctrl crouches on the wire (weight inboard). Walking, WASD move you, Ctrl crouches, F takes the tiller (or furls the jib); walk into the rail to sit on it again.
            var kb = Keyboard.current;
            float fa = (KeyHeld(kb, foreKey) ? 1f : 0f) - (KeyHeld(kb, aftKey) ? 1f : 0f);
            float slide = (KeyHeld(kb, slideRightKey) ? 1f : 0f) - (KeyHeld(kb, slideLeftKey) ? 1f : 0f);   // screen-right +
            bool wasManual = manualCrewActive;
            bool upPressed = KeyPressed(kb, foreKey), downPressed = KeyPressed(kb, aftKey);
            float lat = (KeyHeld(kb, starboardKey) ? 1f : 0f) - (KeyHeld(kb, portKey) ? 1f : 0f);
            bool interactE = KeyPressed(kb, trapezeInteractKey);
            bool ctrlHeld = KeyHeld(kb, crouchKey, altCrouchKey);
            bool ctrlPressed = KeyPressed(kb, crouchKey) || KeyPressed(kb, altCrouchKey);
            bool cross = KeyPressed(kb, crossTrampolineKey);
            if (!ctrlHeld) _ctrlLatch = false;

            if (KeyPressed(kb, Key.Tab)) ToggleFirstPerson();

            bool jibToggle = interactE && JibPromptAvailable();
            if (jibToggle) _jibFurlTarget = _jibFurlTarget > 0.5f ? 0f : 1f;

            // taking the crew from the auto-crew: put them on the rail first, so the rail commands below have a rail to act on
            bool takeCrew = !manualCrewActive && (fa != 0f || slide != 0f || cross || ctrlPressed || (interactE && !jibToggle));
            if (takeCrew)
            {
                EnableManualCrew(true);
                if (_model.Stance == CatamaranCrewStance.OnTrampoline)
                    _model.SnapToRail(runner.Sim.St.TackSide);
            }

            bool onTramp = _model.Stance == CatamaranCrewStance.OnTrampoline;
            _tillerAnchorU = default;
            bool look = manualCrewActive && onTramp && !_model.IsCrossing && TillerLookedAt(out _tillerAnchorU);
            _tillerLook = look && !_model.AtTiller;
            if (manualCrewActive)
            {
                if (onTramp && cameraRig != null && cameraRig.Current != CameraRig.Preset.Fpv)
                    _pendingSnapRail = true;   // walking and tillering are 1st person; leaving it sits you back on the rail

                // W climbs the ladder (wire -> rail -> walking), S goes back down (rail -> wire); taps only, and not on the frame the crew was taken
                if (wasManual && !_model.IsCrossing)
                {
                    if (upPressed && _model.Stance == CatamaranCrewStance.Trapeze) _pendingInteractTrap = true;
                    else if (upPressed && _model.Stance == CatamaranCrewStance.Hiking) { _pendingStepOff = true; EnterFirstPerson(); }
                    else if (downPressed && _model.Stance == CatamaranCrewStance.Hiking) _pendingInteractTrap = true;
                }
                if (interactE && !jibToggle)
                {
                    if (onTramp) { if (_model.AtTiller || _tillerLook) { _pendingTiller = true; _tillerGrabOk = _tillerLook; } }   // grabbing needs you to be looking at it
                    else _pendingInteractTrap = true;
                }
                if (cross && !onTramp) _pendingCross = true;
            }

            if (manualCrewActive && onTramp && !_model.AtTiller && cameraRig != null && cameraRig.Current == CameraRig.Preset.Fpv && (fa != 0f || lat != 0f))
            {   // walking is relative to where you look: W goes toward the view, D to its right
                float y = (float)(cameraRig.HeadYawDeg * Mathf.Deg2Rad), cy = Mathf.Cos(y), sy = Mathf.Sin(y);
                float rf = fa * cy - lat * sy, rr = fa * sy + lat * cy;
                float m = Mathf.Sqrt(rf * rf + rr * rr);
                if (m > 1f) { rf /= m; rr /= m; }
                fa = rf; lat = rr;
            }
            if (!onTramp) fa = RailSlide(slide);   // on the rail / wire: Q / E slide you screen-left / right along it
            else _slideDir = 0;
            _heldForeAft = fa;
            _heldLateral = onTramp ? lat : 0f;   // A/D are the rudder; they strafe only on the open trampoline
            _heldCrouch = ctrlHeld && !_ctrlLatch && _model.Stance != CatamaranCrewStance.Hiking;   // crouch on the wire (draws you in, weight inboard) or the tramp
        }

        int _slideDir;   // +1: screen-right is toward the bow; latched while Q / E are held so a camera swing mid-slide can't reverse it

        /// <summary>Q / E (screen-left / right, slideRight +1 = right) to a fore-aft slide (+1 = toward the bow), from where the camera looks.
        /// Facing across the boat, screen-right is the bow on one tack and the stern on the other; looking along the boat (the rail view
        /// eased to the bow), E slides toward where you look and Q away.</summary>
        float RailSlide(float slideRight)
        {
            if (slideRight == 0f) { _slideDir = 0; return 0f; }
            if (_slideDir == 0)
            {
                _slideDir = 1;
                var cam = Camera.main;
                if (cam != null && runner != null)
                {
                    runner.GetInterpolatedPose(out _, out var br);
                    Vector3 bow = br * SimToUnity.Point(1, 0, 0); bow.y = 0f;
                    Vector3 rt = cam.transform.right, fw = cam.transform.forward; rt.y = 0f; fw.y = 0f;
                    if (bow.sqrMagnitude > 1e-6f && rt.sqrMagnitude > 1e-6f && fw.sqrMagnitude > 1e-6f)
                    {
                        bow.Normalize();
                        float dr = Vector3.Dot(rt.normalized, bow), df = Vector3.Dot(fw.normalized, bow);
                        _slideDir = Mathf.Abs(dr) > 0.35f ? (dr > 0f ? 1 : -1) : (df >= 0f ? 1 : -1);
                    }
                }
            }
            return slideRight * _slideDir;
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
                _pendingStepOff = _pendingTiller = _pendingSnapRail = false;
                int side = o.CrewSide != 0 ? o.CrewSide : sim.St.TackSide;
                _model.SetStance((CatamaranCrewStance)Mathf.Clamp((int)o.CrewMode, 0, 2), side);
                _model.SetNormalizedPosition(sim.Ctl.CrewX, side * 0.85, o.CrewMode == CrewMode.Trapeze ? 0.9 : 0.0);
                _model.Step(sim.Boat, side, default, dt);
                sim.DirectCrew = default;
                return;
            }

            if (_pendingSnapRail)
            {
                _pendingSnapRail = false;
                if (_model.Stance == CatamaranCrewStance.OnTrampoline) _model.SnapToRail(sim.St.TackSide);
            }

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
            var cgWeb = new Vector3((float)o.CrewX, (float)o.CrewY, (float)o.CrewZ);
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
