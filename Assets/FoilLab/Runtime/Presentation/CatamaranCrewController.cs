// CatamaranCrewController.cs — Interactive 2D trampoline, rail-hike, trapeze wire, and fore/aft trim controller
// scoped exclusively to small beach catamarans ("hobie", "hobie16", "nacra17"). Leaves all other classes untouched.
// Auto-hooks into scenes with a SimRunner at runtime without modifying FoilLab.unity.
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

        [Header("Behavior")]
        [SerializeField] bool manualCrewActive;
        [SerializeField] bool autoCrossOnTack = true;
        [SerializeField] bool showVisualHelperOnClassCats = true;

        [Header("Configurable Controls")]
        [SerializeField] Key foreKey = Key.I;
        [SerializeField] Key aftKey = Key.K;
        [SerializeField] Key altForeKey = Key.UpArrow;
        [SerializeField] Key altAftKey = Key.DownArrow;
        [SerializeField] Key portKey = Key.J;
        [SerializeField] Key starboardKey = Key.L;
        [SerializeField] Key altPortKey = Key.LeftArrow;
        [SerializeField] Key altStarboardKey = Key.RightArrow;
        [SerializeField] Key trapezeToggleKey = Key.T;
        [SerializeField] Key crossTrampolineKey = Key.Space;

        readonly CatamaranCrewModel _model = new CatamaranCrewModel();
        Transform _visRoot, _bodyTr, _legsTr, _headTr;
        MeshRenderer _bodyMr, _headMr;
        LineRenderer _wireLr;
        Material _suitMat, _vestMat, _wireMat;
        bool _initializedForBoat;
        string _activeClassId;
        bool _pendingToggleTrap, _pendingCross;
        float _heldForeAft, _heldLateral;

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
        }

        void OnBoatRebuilt()
        {
            _pendingToggleTrap = _pendingCross = false;
            _heldForeAft = _heldLateral = 0f;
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

        static bool KeyHeld(Keyboard kb, Key primary, Key alt)
        {
            if (kb == null) return false;
            return (primary != Key.None && kb[primary].isPressed) || (alt != Key.None && kb[alt].isPressed);
        }

        static bool KeyPressed(Keyboard kb, Key k) => kb != null && k != Key.None && kb[k].wasPressedThisFrame;

        void Update()
        {
            if (!IsSmallCatActive)
            {
                _pendingToggleTrap = _pendingCross = false;
                _heldForeAft = _heldLateral = 0f;
                return;
            }
            if (!_initializedForBoat || !string.Equals(_activeClassId, runner.Sim.Boat.Id, System.StringComparison.OrdinalIgnoreCase))
                OnBoatRebuilt();

            var kb = Keyboard.current;
            float fa = (KeyHeld(kb, foreKey, altForeKey) ? 1f : 0f) - (KeyHeld(kb, aftKey, altAftKey) ? 1f : 0f);
            float lat = (KeyHeld(kb, starboardKey, altStarboardKey) ? 1f : 0f) - (KeyHeld(kb, portKey, altPortKey) ? 1f : 0f);
            bool togTrap = KeyPressed(kb, trapezeToggleKey);
            bool cross = KeyPressed(kb, crossTrampolineKey);

            _heldForeAft = fa;
            _heldLateral = lat;
            if (togTrap) _pendingToggleTrap = true;
            if (cross) _pendingCross = true;

            bool anyCrewInput = fa != 0f || lat != 0f || togTrap || cross;
            if (anyCrewInput && !manualCrewActive)
                EnableManualCrew(true);
        }

        void FixedUpdate()
        {
            if (!IsSmallCatActive || !_initializedForBoat) return;
            var sim = runner.Sim;
            var o = sim.Out;
            double dt = Time.fixedDeltaTime;

            if (!manualCrewActive)
            {
                // Track automatic crew smoothly so pressing a crew key takes over cleanly from current pose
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
                ToggleTrapeze = _pendingToggleTrap,
                CrossTrampoline = _pendingCross,
                AutoCrossOnTack = autoCrossOnTack,
            };
            _pendingToggleTrap = false;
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
            bool showHelper = showVisualHelperOnClassCats && IsSmallCatActive
                && !string.Equals(runner.Sim.Boat.Id, "hobie", System.StringComparison.OrdinalIgnoreCase);

            if (!showHelper)
            {
                if (_visRoot != null && _visRoot.gameObject.activeSelf) _visRoot.gameObject.SetActive(false);
                return;
            }

            EnsureVisuals();
            if (!_visRoot.gameObject.activeSelf) _visRoot.gameObject.SetActive(true);

            runner.GetInterpolatedPose(out var boatPos, out var boatRot);
            _visRoot.SetPositionAndRotation(boatPos, boatRot);

            var o = runner.Sim.Out;
            var cgWeb = new Vector3((float)o.CrewX, (float)o.CrewY, (float)o.CrewZ);
            var feetWeb = _initializedForBoat
                ? new Vector3((float)_model.FeetLocal.x, (float)_model.FeetLocal.y, (float)_model.FeetLocal.z)
                : new Vector3((float)o.CrewX, (float)(runner.Sim.Boat.Hull.DeckY), (float)(o.CrewSide * runner.Sim.Boat.Hull.CentreZ));
            var bodyU = SimToUnity.Point(cgWeb.x, cgWeb.y, cgWeb.z);
            var feetU = SimToUnity.Point(feetWeb.x, feetWeb.y, feetWeb.z);

            Vector3 lean = bodyU - feetU;
            if (lean.sqrMagnitude < 1e-4f) lean = Vector3.up * 0.45f;
            Vector3 upDir = lean.normalized;

            _bodyTr.localPosition = feetU + upDir * 0.48f;
            _bodyTr.localRotation = Quaternion.FromToRotation(Vector3.up, upDir);

            Vector3 legMid = (feetU + _bodyTr.localPosition) * 0.5f;
            _legsTr.localPosition = legMid;
            _legsTr.localRotation = Quaternion.FromToRotation(Vector3.up, upDir);
            _legsTr.localScale = new Vector3(0.14f, Mathf.Max(0.18f, lean.magnitude * 0.42f), 0.14f);

            _headTr.localPosition = _bodyTr.localPosition + upDir * 0.34f;
            bool fpvHide = cameraRig != null && cameraRig.Current == CameraRig.Preset.Fpv;
            if (_bodyMr != null) _bodyMr.enabled = !fpvHide;
            if (_headMr != null) _headMr.enabled = !fpvHide;

            bool showWire = o.TrapezeHooked || (_initializedForBoat && _model.WireBlend > 0.05);
            if (_wireLr != null)
            {
                _wireLr.enabled = showWire;
                if (showWire)
                {
                    var houndsW = _initializedForBoat ? _model.HoundsLocal : new V3(runner.Sim.Boat.Rig.MastX, runner.Sim.Boat.Rig.MastTopY * 0.80, 0);
                    var hookW = _initializedForBoat ? _model.HarnessHookLocal : new V3(cgWeb.x, cgWeb.y - 0.05, cgWeb.z);
                    _wireLr.SetPosition(0, SimToUnity.Point(houndsW));
                    _wireLr.SetPosition(1, SimToUnity.Point(hookW));
                }
            }
        }

        void EnsureVisuals()
        {
            if (_visRoot != null) return;
            _visRoot = new GameObject("CatCrewVisual").transform;
            var sh = Shader.Find("FoilLab/BoatLit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _suitMat = MakeMat(sh, new Color(0.12f, 0.16f, 0.22f));
            _vestMat = MakeMat(sh, new Color(0.95f, 0.38f, 0.14f));
            _wireMat = MakeMat(sh, new Color(0.75f, 0.80f, 0.86f));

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
            legs.GetComponent<MeshRenderer>().sharedMaterial = _suitMat;
            _legsTr = legs.transform;

            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(head.GetComponent<Collider>());
            head.name = "CrewHead";
            head.transform.SetParent(_visRoot, false);
            head.transform.localScale = Vector3.one * 0.22f;
            _headMr = head.GetComponent<MeshRenderer>();
            _headMr.sharedMaterial = _suitMat;
            _headTr = head.transform;

            var wireGo = new GameObject("TrapezeWire");
            wireGo.transform.SetParent(_visRoot, false);
            _wireLr = wireGo.AddComponent<LineRenderer>();
            _wireLr.useWorldSpace = false;
            _wireLr.positionCount = 2;
            _wireLr.startWidth = 0.012f;
            _wireLr.endWidth = 0.012f;
            _wireLr.sharedMaterial = _wireMat;
            _wireLr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
