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
        [Tooltip("Solo sailor: the camera is the sailor, so the stand-in figure stays invisible (wires and rings still draw).")]
        [SerializeField] bool showCrewFigure = false;

        [Header("Configurable Controls")]
        [SerializeField] Key foreKey = Key.W;
        [SerializeField] Key aftKey = Key.S;
        [SerializeField] Key portKey = Key.A;
        [SerializeField] Key starboardKey = Key.D;
        [SerializeField] Key trapezeInteractKey = Key.E;
        [SerializeField] Key crouchKey = Key.LeftCtrl;
        [SerializeField] Key altCrouchKey = Key.RightCtrl;
        [SerializeField] Key crossTrampolineKey = Key.Space;

        readonly CatamaranCrewModel _model = new CatamaranCrewModel();
        Transform _visRoot, _bodyTr, _legsTr, _headTr, _ringTrStbd, _ringTrPort;
        MeshRenderer _bodyMr, _headMr, _legsMr, _ringMrStbd, _ringMrPort;
        LineRenderer _wireLrStbd, _wireLrPort;
        Material _suitMat, _vestMat, _wireMat, _wireHighlightMat, _ringMat, _ringHighlightMat;
        bool _initializedForBoat;
        string _activeClassId;
        bool _pendingInteractTrap, _pendingCrouchPress, _pendingCross, _heldCrouch;
        float _heldForeAft, _heldLateral;

        bool _promptVisibleThisFrame, _promptTrapezed, _promptIsJib;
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

        void Awake()
        {
            ActiveInstance = this;
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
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
        }

        void OnDestroy()
        {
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
            if (_model.WirePromptVisible || _model.IsCrossing || _model.Stance == CatamaranCrewStance.Trapeze) return false;
            var o = runner.Sim.Out;
            double dx = o.CrewX - rig.JibCE.x, dz = o.CrewZ;
            return dx * dx + dz * dz < JibInteractRadius * JibInteractRadius;
        }

        void OnBoatRebuilt()
        {
            if (runner != null && runner.Settings != null && runner.Settings.controls != null)
                _jibFurlTarget = runner.Settings.controls.JibFurl > 0.5 ? 1f : 0f;
            _pendingInteractTrap = _pendingCrouchPress = _pendingCross = _heldCrouch = false;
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
                _heldForeAft = _heldLateral = 0f;
                return;
            }
            if (!_initializedForBoat || !string.Equals(_activeClassId, runner.Sim.Boat.Id, System.StringComparison.OrdinalIgnoreCase))
                OnBoatRebuilt();

            var kb = Keyboard.current;
            float fa = (KeyHeld(kb, foreKey) ? 1f : 0f) - (KeyHeld(kb, aftKey) ? 1f : 0f);
            float lat = (KeyHeld(kb, starboardKey) ? 1f : 0f) - (KeyHeld(kb, portKey) ? 1f : 0f);
            bool interactE = KeyPressed(kb, trapezeInteractKey);
            bool crouchHeld = KeyHeld(kb, crouchKey, altCrouchKey);
            bool crouchPressed = KeyPressed(kb, crouchKey) || KeyPressed(kb, altCrouchKey);
            bool cross = KeyPressed(kb, crossTrampolineKey);

            _heldForeAft = fa;
            _heldLateral = lat;
            _heldCrouch = crouchHeld;
            bool jibToggle = interactE && JibPromptAvailable();
            if (jibToggle) _jibFurlTarget = _jibFurlTarget > 0.5f ? 0f : 1f;
            else if (interactE && (manualCrewActive || _model.WirePromptVisible)) _pendingInteractTrap = true;
            if (crouchPressed) _pendingCrouchPress = true;
            if (cross) _pendingCross = true;

            // A/D steer and Ctrl powers down on every boat (ManualHelm), so only W/S, Space and E on the wire take the crew in hand;
            // once you have the crew, A/D walk them and Ctrl crouches (steer ←/→, power Shift ↑/↓)
            bool anyCrewInput = fa != 0f || cross || (interactE && _model.WirePromptVisible);
            if (anyCrewInput && !manualCrewActive)
                EnableManualCrew(true);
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
                int side = o.CrewSide != 0 ? o.CrewSide : sim.St.TackSide;
                _model.SetStance((CatamaranCrewStance)Mathf.Clamp((int)o.CrewMode, 0, 2), side);
                _model.SetNormalizedPosition(sim.Ctl.CrewX, side * 0.85, o.CrewMode == CrewMode.Trapeze ? 0.9 : 0.0);
                _model.Step(sim.Boat, side, default, dt);
                sim.DirectCrew = default;
                return;
            }

            var cmd = new CatamaranCrewCommand
            {
                ForeAftInput = _heldForeAft,
                LateralInput = _heldLateral,
                InteractTrapeze = _pendingInteractTrap,
                CrouchHeld = _heldCrouch,
                CrouchPressed = _pendingCrouchPress,
                RailRelativeTrapeze = true,
                CrossTrampoline = _pendingCross,
                AutoCrossOnTack = autoCrossOnTack,
            };
            _pendingInteractTrap = false;
            _pendingCrouchPress = false;
            _pendingCross = false;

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
            if (!IsSmallCatActive || !_initializedForBoat)
            {
                if (_visRoot != null && _visRoot.gameObject.activeSelf) _visRoot.gameObject.SetActive(false);
                return;
            }

            runner.GetInterpolatedPose(out var boatPos, out var boatRot);
            bool hobie14 = string.Equals(runner.Sim.Boat.Id, "hobie", System.StringComparison.OrdinalIgnoreCase);

            // World-anchored [E] interact prompt on the active/nearest trapeze wire for all small cats
            if (showWirePrompt && LiveGameplayActive && !_model.IsCrossing && _model.WirePromptVisible)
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
            else if (showWirePrompt && LiveGameplayActive && JibPromptAvailable())
            {
                var ce = runner.Sim.Boat.Rig.JibCE;
                _promptWorldPosU = boatPos + boatRot * SimToUnity.Point(ce.x, ce.y, 0);
                _promptTrapezed = false;
                _promptIsJib = true;
                _promptVisibleThisFrame = true;
            }

            bool showHelper = showVisualHelperOnClassCats && !hobie14;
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

            Vector3 lean = bodyU - feetU;
            if (lean.sqrMagnitude < 1e-4f) lean = Vector3.up * 0.45f;
            Vector3 upDir = lean.normalized;
            float crouch = (float)_model.CrouchBlend;

            _bodyTr.localPosition = feetU + upDir * (0.48f - 0.14f * crouch);
            _bodyTr.localRotation = Quaternion.FromToRotation(Vector3.up, upDir);
            _bodyTr.localScale = new Vector3(0.28f + 0.02f * crouch, 0.28f - 0.04f * crouch, 0.22f);

            Vector3 legMid = (feetU + _bodyTr.localPosition) * 0.5f;
            _legsTr.localPosition = legMid;
            _legsTr.localRotation = Quaternion.FromToRotation(Vector3.up, upDir);
            _legsTr.localScale = new Vector3(0.14f + 0.02f * crouch, Mathf.Max(0.14f, (lean.magnitude - 0.12f * crouch) * 0.42f), 0.14f + 0.02f * crouch);

            _headTr.localPosition = _bodyTr.localPosition + upDir * (0.34f - 0.08f * crouch);
            bool figureOn = showCrewFigure && !(cameraRig != null && cameraRig.Current == CameraRig.Preset.Fpv);
            if (_bodyMr != null) _bodyMr.enabled = figureOn;
            if (_headMr != null) _headMr.enabled = figureOn;
            if (_legsMr != null) _legsMr.enabled = figureOn;

            Vector3 houndsU = SimToUnity.Point(_model.HoundsLocal);
            Vector3 stbdRingU = SimToUnity.Point(_model.WireRingLocal(boat, +1));
            Vector3 portRingU = SimToUnity.Point(_model.WireRingLocal(boat, -1));
            int hiSide = _model.PromptWireSide;

            UpdateWireAndRing(_wireLrStbd, _ringTrStbd, _ringMrStbd, houndsU, stbdRingU, hiSide > 0);
            UpdateWireAndRing(_wireLrPort, _ringTrPort, _ringMrPort, houndsU, portRingU, hiSide < 0);
        }

        void UpdateWireAndRing(LineRenderer lr, Transform ringTr, MeshRenderer ringMr, Vector3 houndsU, Vector3 ringU, bool highlighted)
        {
            if (lr != null)
            {
                lr.enabled = true;
                lr.SetPosition(0, houndsU);
                lr.SetPosition(1, ringU);
                float w = highlighted ? 0.016f : 0.011f;
                lr.startWidth = w;
                lr.endWidth = w;
                lr.sharedMaterial = highlighted ? _wireHighlightMat : _wireMat;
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
            if (!_promptVisibleThisFrame) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 sp = cam.WorldToScreenPoint(_promptWorldPosU);
            if (sp.z <= 0.15f) return;

            EnsureGuiResources();

            float w = _promptTrapezed ? 172f : _promptIsJib ? 140f : 126f;
            float h = _promptTrapezed ? 44f : 28f;
            float x = Mathf.Clamp(sp.x - w * 0.5f, 12f, Screen.width - w - 12f);
            float y = Mathf.Clamp(Screen.height - sp.y - h - 10f, 12f, Screen.height - h - 12f);

            GUI.DrawTexture(new Rect(x - 1f, y - 1f, w + 2f, h + 2f), _borderTex);
            GUI.DrawTexture(new Rect(x, y, w, h), _pillTex);
            GUI.DrawTexture(new Rect(x + 5f, y + 4f, 20f, 20f), _keyTex);
            GUI.Label(new Rect(x + 5f, y + 4f, 20f, 20f), "E", _keyStyle);
            GUI.Label(new Rect(x + 30f, y + 4f, w - 34f, 20f), _promptIsJib ? (_jibFurlTarget > 0.5f ? "Furl jib" : "Unfurl jib") : _promptTrapezed ? "Unhook wire" : "Trapeze", _labelStyle);
            if (_promptTrapezed)
                GUI.Label(new Rect(x + 8f, y + 24f, w - 16f, 16f), "A/D rail · W/S wire · Ctrl in", _subStyle);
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
            _wireMat = MakeMat(sh, new Color(0.70f, 0.76f, 0.82f));
            _wireHighlightMat = MakeMat(sh, new Color(0.98f, 0.74f, 0.22f));
            _ringMat = MakeMat(sh, new Color(0.80f, 0.84f, 0.88f));
            _ringHighlightMat = MakeMat(sh, new Color(1.00f, 0.68f, 0.16f));

            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(body.GetComponent<Collider>());
            body.name = "CrewTorso";
            body.transform.SetParent(_visRoot, false);
            body.transform.localScale = new Vector3(0.28f, 0.28f, 0.22f);
            _bodyMr = body.GetComponent<MeshRenderer>();
            _bodyMr.sharedMaterial = _vestMat;
            _bodyTr = body.transform;

            var legs = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(legs.GetComponent<Collider>());
            legs.name = "CrewLegs";
            legs.transform.SetParent(_visRoot, false);
            legs.transform.localScale = new Vector3(0.16f, 0.24f, 0.16f);
            _legsMr = legs.GetComponent<MeshRenderer>();
            _legsMr.sharedMaterial = _suitMat;
            _legsTr = legs.transform;

            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(head.GetComponent<Collider>());
            head.name = "CrewHead";
            head.transform.SetParent(_visRoot, false);
            head.transform.localScale = Vector3.one * 0.22f;
            _headMr = head.GetComponent<MeshRenderer>();
            _headMr.sharedMaterial = _suitMat;
            _headTr = head.transform;

            _wireLrStbd = MakeWireLr("TrapezeWireStbd");
            _wireLrPort = MakeWireLr("TrapezeWirePort");
            (_ringTrStbd, _ringMrStbd) = MakeRing("TrapezeRingStbd");
            (_ringTrPort, _ringMrPort) = MakeRing("TrapezeRingPort");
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
