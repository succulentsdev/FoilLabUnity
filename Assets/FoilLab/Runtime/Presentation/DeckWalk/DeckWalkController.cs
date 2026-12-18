// DeckWalkController.cs — first-person deck walking and E-to-interact on the bigger boats (DeckLayouts.Walkable).
// Tab walks onto the deck (and back to the camera you had). WASD walk, mouse looks, Shift sprints, Ctrl crouches, Space jumps,
// E uses what the crosshair is on: the helm (sit and sail; E again stands you up), the autopilot, the jib furler, the winches
// (E toggles auto-trim, the mouse wheel trims by hand), the foil cant hydraulics and the flight controller. Esc frees the mouse.
//
// Everything the walker does lives in the boat's own frame (FoilLab.Sim.DeckWalkModel): this component only turns the boat-local
// eye into a camera through the boat's drawn pose (SimRunner.GetInterpolatedPose, the same pose ClassBoatView draws), so the
// deck never slides under you and nothing jitters at 30 kt. An optional roll damping levels part of the heel out of the view only.
// The camera rig keeps running underneath; this runs after it (order 60, before EnvironmentView's 100) and overrides the camera
// while you're on deck, blending in and out of the rig's view. Auto-attaches to any scene with a SimRunner.
using System;
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    [DefaultExecutionOrder(60)]
    public sealed class DeckWalkController : MonoBehaviour
    {
        public enum Mode { Off, Walking, Seated }

        /// <summary>True while you're on deck (walking or at the helm): the deck camera owns the view.</summary>
        public static bool OnDeck => Instance != null && Instance._mode != Mode.Off;
        public static DeckWalkController Instance { get; private set; }

        [Header("References (found if empty)")]
        [SerializeField] SimRunner runner;
        [SerializeField] CameraRig cameraRig;
        [SerializeField] ManualHelm helm;
        [SerializeField] ClassBoatView classView;
        [SerializeField] Camera cam;

        [Header("Keys")]
        [SerializeField] Key toggleKey = Key.Tab;
        [SerializeField] Key interactKey = Key.E;
        [SerializeField] Key jumpKey = Key.Space;
        [SerializeField] Key sprintKey = Key.LeftShift;
        [SerializeField] Key crouchKey = Key.LeftCtrl;

        [Header("View")]
        [Tooltip("Share of the boat's heel taken out of the view (the eye still rides the deck). 0 = feel every degree.")]
        [Range(0, 1)] [SerializeField] float rollDamping = 0.6f;
        [Tooltip("Degrees per mouse unit (times the game's look sensitivity).")]
        [SerializeField] float lookSpeed = 2f;
        [SerializeField] float deckFov = 72f;
        [SerializeField] float nearClip = 0.05f;
        [SerializeField] float blendSeconds = 0.45f;

        [Header("Deck")]
        [Tooltip("Measure the deck height from the boat's own model the first time you walk on each class (cockpits, coachroofs, " +
                 "pods); off = the built-in outlines' flat floors.")]
        [SerializeField] bool measureDeck = true;
        [SerializeField] bool showStationMarkers = true;

        Mode _mode;
        DeckLayout _layout; string _layoutId;
        DeckWalkModel _model;
        readonly Dictionary<string, DeckLayout> _layouts = new Dictionary<string, DeckLayout>(StringComparer.OrdinalIgnoreCase);
        int _target = -1, _seat = -1;
        double _sitT;                                   // 0 standing .. 1 seated, eased
        Vector3 _seatPos; bool _seatPosInit;            // sim frame, eased between the two helms on a tack
        bool _easeYawHome;
        bool _cursorFree;
        float _jibTarget = -1;                          // furler target while it rolls (−1: idle)
        double _jibVel, _rakeVel; float _rakeTarget = float.NaN;   // eased actuator speeds; ride-height target while the rake moves
        string _toast; float _toastUntil;

        // camera blending
        float _blendIn = 1, _blendOut = 1;
        Vector3 _fromPos, _lastPos; Quaternion _fromRot, _lastRot; float _fromFov, _lastFov, _outFov, _savedNear = -1;
        bool _haveLast;
        CameraRig.Preset? _restorePreset;

        // markers
        Transform _markerRoot; readonly List<Renderer> _markers = new List<Renderer>();
        Material _markerMat, _markerHotMat;
        // GUI
        Texture2D _pillTex, _dotTex; GUIStyle _promptStyle, _hintStyle;

        const string WalkHint = "WASD walk  ·  Shift sprint  ·  Ctrl crouch  ·  Space jump  ·  E use  ·  Tab leave deck  ·  Esc free mouse";
        const string SeatHint = "A/D steer  ·  Shift/Ctrl power  ·  [ ] helm trim  ·  E leave helm  ·  Tab leave deck";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TryAttach();
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode m) => TryAttach();

        static void TryAttach()
        {
            if (FindFirstObjectByType<DeckWalkController>() != null) return;
            var sr = FindFirstObjectByType<SimRunner>();
            if (sr == null) return;
            var go = new GameObject("DeckWalkController");
            go.AddComponent<DeckWalkController>().runner = sr;
        }

        void Awake() { Instance = this; FindRefs(); }

        void FindRefs()
        {
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
            if (cameraRig == null) cameraRig = FindFirstObjectByType<CameraRig>();
            if (helm == null) helm = FindFirstObjectByType<ManualHelm>();
            if (classView == null) classView = FindFirstObjectByType<ClassBoatView>();
            if (cam == null) cam = Camera.main;
        }

        void OnEnable() { Instance = this; if (runner != null) runner.Rebuilt += OnRebuilt; }

        void OnDisable()
        {
            if (runner != null) runner.Rebuilt -= OnRebuilt;
            LeaveNow();
            if (Instance == this) Instance = null;
        }

        void OnDestroy()
        {
            if (_markerMat != null) Destroy(_markerMat);
            if (_markerHotMat != null) Destroy(_markerHotMat);
            if (_pillTex != null) Destroy(_pillTex);
            if (_dotTex != null) Destroy(_dotTex);
            if (_markerRoot != null) Destroy(_markerRoot.gameObject);
        }

        void OnApplicationFocus(bool focus) { if (!focus) _cursorFree = true; }

        void OnRebuilt()
        {
            // a new class (or a reset): step off; the next Tab builds the new boat's deck
            LeaveNow();
            _layout = null; _layoutId = null; _model = null;
        }

        // ------------------------------------------------------------------ enter / leave

        /// <summary>Look-Dev: step onto the deck from code (false on a boat that cannot be walked).</summary>
        public bool TryEnterDeck() { if (_mode != Mode.Off) return true; Enter(); return _mode != Mode.Off; }
        /// <summary>Look-Dev: leave the deck without restoring the rig's earlier preset.</summary>
        public void LeaveDeck() { if (_mode != Mode.Off) Leave(false); }
        public bool CanWalk => CanWalkHere;

        bool CanWalkHere => runner != null && runner.Sim != null && DeckLayouts.IsWalkable(runner.Sim.Boat.Id) && cam != null;

        void Enter()
        {
            FindRefs();
            if (!CanWalkHere) { Toast("Deck walking is for the bigger boats (IMOCA, J-Class, Cup boats, F50, AC72, Gitana 17, Corsair F27)."); return; }
            EnsureLayout();
            if (_model == null) _model = new DeckWalkModel(_layout);
            int h = _layout.IndexOf(DeckStationKind.Helm);
            var spawn = h >= 0 ? HelmFor(CrewSide()) : null;
            if (spawn != null) _model.Reset(spawn.StandX, spawn.StandZ, 0); else _model.Reset(_layout.SpawnX, _layout.SpawnZ, 0);
            _mode = Mode.Walking; _sitT = 0; _seat = -1; _target = -1; _seatPosInit = false;
            _cursorFree = false;
            if (cameraRig != null && cameraRig.Current == CameraRig.Preset.Fpv) { _restorePreset = cameraRig.Current; cameraRig.Choose(CameraRig.Preset.Follow); }
            else _restorePreset = null;
            _fromPos = cam.transform.position; _fromRot = cam.transform.rotation; _fromFov = cam.fieldOfView;
            if (_savedNear < 0) _savedNear = cam.nearClipPlane;
            _blendIn = 0; _blendOut = 1;
            SetMarkersVisible(showStationMarkers);
            ManualHelm.InputBlocked = true;
        }

        /// <summary>Leave the deck with a blend back to the rig's camera.</summary>
        void Leave(bool restorePreset)
        {
            if (_mode == Mode.Off) return;
            _mode = Mode.Off;
            ManualHelm.InputBlocked = false;
            if (restorePreset && _restorePreset.HasValue && cameraRig != null) cameraRig.Choose(_restorePreset.Value);
            _restorePreset = null;
            _blendOut = _haveLast ? 0 : 1; _outFov = _lastFov;
            SetMarkersVisible(false);
            ReleaseCursor();
        }

        /// <summary>Leave at once (class change, disable): no blend.</summary>
        void LeaveNow()
        {
            if (_mode != Mode.Off) Leave(true);
            _blendOut = 1; _haveLast = false;
            if (cam != null && _savedNear >= 0) { cam.nearClipPlane = _savedNear; _savedNear = -1; }
        }

        void EnsureLayout()
        {
            string id = runner.Sim.Boat.Id;
            if (_layout != null && string.Equals(_layoutId, id, StringComparison.OrdinalIgnoreCase)) return;
            if (!_layouts.TryGetValue(id, out _layout))
            {
                _layout = DeckLayouts.For(runner.Sim.Boat);
                if (measureDeck) MeasureDeck(_layout);
                _layouts[id] = _layout;
            }
            _layoutId = id; _model = null;
            BuildMarkers();
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (runner == null || runner.Sim == null) return;
            var kb = Keyboard.current;
            bool toggle = kb != null && kb[toggleKey].wasPressedThisFrame;
            if (toggle && !MenuOpen) { if (_mode == Mode.Off) Enter(); else Leave(true); }
            if (_mode == Mode.Off) return;
            if (!string.Equals(_layoutId, runner.Sim.Boat.Id, StringComparison.OrdinalIgnoreCase)) { LeaveNow(); return; }
            // C cycles the rig's views: that also takes you off the deck (onto the view C picked)
            if (FoilLabInput.Pressed(FoilLabInput.K.C)) { Leave(false); return; }

            UpdateCursor(kb);
            bool live = !runner.Paused && Time.timeScale > 0.01f && !MenuOpen;
            double dt = Math.Min(Time.unscaledDeltaTime, 0.1);
            var md = live && !_cursorFree ? FoilLabInput.MouseDelta * (lookSpeed) : Vector2.zero;
            if (md.sqrMagnitude > 0.0001f) _easeYawHome = false;

            var c = runner.Settings.controls;
            if (_mode == Mode.Walking)
            {
                ManualHelm.InputBlocked = true;
                var i = new DeckWalkInput
                {
                    Forward = live ? Axis(kb, Key.W, Key.S) : 0,
                    Strafe = live ? Axis(kb, Key.D, Key.A) : 0,
                    Sprint = live && Held(kb, sprintKey),
                    Crouch = live && Held(kb, crouchKey),
                    Jump = live && kb != null && kb[jumpKey].wasPressedThisFrame,
                    LookYaw = md.x, LookPitch = md.y,
                };
                var pad = Gamepad.current;
                if (live && pad != null)
                {
                    var ls = pad.leftStick.ReadValue();
                    if (ls.sqrMagnitude > 0.04f) { i.Forward = ls.y; i.Strafe = ls.x; }
                    i.Jump |= pad.buttonSouth.wasPressedThisFrame;
                }
                if (live) _model.Step(i, dt);

                if (live && Pressed(kb, interactKey, pad: true) && _target >= 0) Use(_layout.Stations[_target], c);
                if (live && _target >= 0) Trim(_layout.Stations[_target], c, FoilLabInput.Scroll);
            }
            else
            {   // at the helm: the helm keys sail her (ManualHelm), the mouse looks round
                ManualHelm.InputBlocked = false;
                if (live)
                {
                    _model.Yaw = Wrap(_model.Yaw + md.x);
                    _model.Pitch = Math.Max(-70, Math.Min(70, _model.Pitch + md.y));
                    if (_easeYawHome) { _model.Yaw *= Math.Exp(-dt / 0.25); _model.Pitch *= Math.Exp(-dt / 0.25); }
                    if (Pressed(kb, interactKey, pad: true)) StandUp();
                }
            }
            _sitT = DeckInteraction.Ramp(_sitT, _mode == Mode.Seated ? 1 : 0, 1 / 0.5, dt);

            if (_jibTarget >= 0)
            {   // the furler rolls the jib away / out at the crew's rate; the sim's jib area follows the same frame
                double jf = c.JibFurl; Actuator.Ease(ref jf, ref _jibVel, _jibTarget, Time.deltaTime, DeckInteraction.FurlSeconds); c.JibFurl = jf;
                if (Math.Abs(c.JibFurl - _jibTarget) < 1e-6) { _jibTarget = -1; _jibVel = 0; }
            }
            if (!float.IsNaN(_rakeTarget))
            {   // ride-height flap / rake trim: quick but eased (the sim's rake follows each frame)
                double rk = c.Rake; Actuator.Ease(ref rk, ref _rakeVel, _rakeTarget, Time.deltaTime, DeckInteraction.RakeSeconds, 8); c.Rake = rk;
                if (Math.Abs(c.Rake - _rakeTarget) < 1e-6) { _rakeTarget = float.NaN; _rakeVel = 0; }
            }
        }

        void LateUpdate()
        {
            if (cam == null || runner == null || runner.Sim == null) return;
            float dt = Time.unscaledDeltaTime;
            if (_mode == Mode.Off)
            {
                if (_blendOut < 1 && _haveLast)
                {   // ease from the last deck view to whatever the rig drew this frame
                    _blendOut = Mathf.Min(1, _blendOut + dt / blendSeconds);
                    float a = Smooth(_blendOut);
                    var t = cam.transform;
                    t.SetPositionAndRotation(Vector3.Lerp(_lastPos, t.position, a), Quaternion.Slerp(_lastRot, t.rotation, a));
                    // the rig's field of view if it set one this frame, else the one you had before the deck
                    float rigFov = cam.fieldOfView == _outFov ? _fromFov : cam.fieldOfView;
                    cam.fieldOfView = _outFov = Mathf.Lerp(_lastFov, rigFov, a);
                    if (_blendOut >= 1) { _haveLast = false; if (_savedNear >= 0) { cam.nearClipPlane = _savedNear; _savedNear = -1; } }
                }
                return;
            }

            runner.GetInterpolatedPose(out var posU, out var rotU);
            var o = runner.Sim.Out;
            var view = ViewRotation(rotU, o);

            // the eye, boat frame: standing (the walker) blended toward the seat
            UpdateSeat(o);
            var stand = new Vector3((float)_model.X, (float)_model.EyeY, (float)_model.Z);
            float s = Smooth((float)_sitT);
            var eyeSim = _seat >= 0 ? Vector3.Lerp(stand, _seatPos, s) : stand;
            var eyeU = posU + rotU * SimToUnity.Point(eyeSim.x, eyeSim.y, eyeSim.z);

            _model.Look(out double lx, out double ly, out double lz);
            var lookU = SimToUnity.Point(lx, ly, lz);
            var rot = view * Quaternion.LookRotation(lookU, Vector3.up);

            float fov = deckFov;
            if (_blendIn < 1)
            {
                _blendIn = Mathf.Min(1, _blendIn + dt / blendSeconds);
                float a = Smooth(_blendIn);
                eyeU = Vector3.Lerp(_fromPos, eyeU, a); rot = Quaternion.Slerp(_fromRot, rot, a); fov = Mathf.Lerp(_fromFov, deckFov, a);
            }
            cam.transform.SetPositionAndRotation(eyeU, rot);
            cam.fieldOfView = fov;
            cam.nearClipPlane = nearClip;
            _lastPos = eyeU; _lastRot = rot; _lastFov = fov; _haveLast = true;

            // what the crosshair is on: the camera's forward, back into the boat frame
            if (_mode == Mode.Walking && _sitT < 0.05)
            {
                var fwdLocal = Quaternion.Inverse(rotU) * cam.transform.forward;
                var d = SimToUnity.ToSim(fwdLocal);
                _target = DeckInteraction.Pick(_layout, eyeSim.x, eyeSim.y, eyeSim.z, d.x, d.y, d.z, DeckInteraction.Reach, out _);
            }
            else _target = -1;

            if (_markerRoot != null) { _markerRoot.SetPositionAndRotation(posU, rotU); HighlightMarkers(); }
        }

        /// <summary>The boat's drawn rotation with a share of its heel taken out (view only).</summary>
        Quaternion ViewRotation(Quaternion rotU, SimOutput o)
        {
            if (rollDamping <= 0 || o == null) return rotU;
            var full = SimToUnity.BoatRotation(o.Roll, o.Heading, o.Pitch);
            var noRoll = SimToUnity.BoatRotation(0, o.Heading, o.Pitch);
            var roll = Quaternion.Inverse(noRoll) * full;   // the heel, about the boat's own fore-aft axis
            return rotU * Quaternion.Inverse(Quaternion.Slerp(Quaternion.identity, roll, rollDamping));
        }

        // ------------------------------------------------------------------ the helm

        int CrewSide()
        {
            var o = runner.Sim.Out;
            return o != null && o.CrewSide < 0 ? -1 : 1;
        }

        /// <summary>The helm station on a side (cockpit boats have one each side; a tiller boat has one on the centreline).</summary>
        DeckStation HelmFor(int side)
        {
            DeckStation any = null;
            foreach (var s in _layout.Stations)
            {
                if (s.Kind != DeckStationKind.Helm) continue;
                if (s.Side == side) return s;
                any ??= s;
            }
            return any;
        }

        void SitAt(DeckStation s)
        {
            _seat = _layout.Stations.IndexOf(s);
            _mode = Mode.Seated; _seatPosInit = false; _easeYawHome = true;
            if (helm != null && !helm.Manual) { helm.Manual = true; Toast("You have the helm."); }
            ManualHelm.InputBlocked = false;
        }

        void StandUp()
        {
            var s = _seat >= 0 ? _layout.Stations[_seat] : null;
            if (s != null)
            {
                _model.Reset(s.StandX, s.StandZ, _model.Yaw);
                _model.Pitch = 0;
            }
            _mode = Mode.Walking;
            ManualHelm.InputBlocked = true;   // the tiller eases back to your helm trim; the trimmers and the crew carry on
        }

        /// <summary>Seated: the seat follows the crew to windward after a tack (cockpit boats: the other wheel).</summary>
        void UpdateSeat(SimOutput o)
        {
            if (_seat < 0) return;
            var s = _layout.Stations[_seat];
            if (_mode == Mode.Seated)
            {
                int side = o != null && o.CrewSide < 0 ? -1 : 1;
                if (s.Side != 0 && s.Side != side) { var other = HelmFor(side); if (other != null && other.Side == side) { _seat = _layout.Stations.IndexOf(other); s = other; } }
            }
            int zs = s.Side != 0 ? 1 : (o != null && o.CrewSide < 0 ? -1 : 1);
            var target = new Vector3((float)s.SeatX, (float)s.SeatEyeY, (float)(Math.Abs(s.SeatZ) * (s.Side != 0 ? Math.Sign(s.SeatZ) : zs)));
            if (!_seatPosInit) { _seatPos = target; _seatPosInit = true; }
            else _seatPos = Vector3.Lerp(_seatPos, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime / 0.6f));
            if (_mode == Mode.Walking && _sitT <= 0) _seat = -1;
        }

        // ------------------------------------------------------------------ stations

        void Use(DeckStation s, SimControls c)
        {
            switch (s.Kind)
            {
                case DeckStationKind.Helm:
                    SitAt(s);
                    break;
                case DeckStationKind.Autopilot:
                    if (helm == null) break;
                    helm.Manual = !helm.Manual;
                    Toast(helm.Manual ? "Autopilot off: she holds your helm trim until you take the wheel." : "Autopilot on: holding this wind angle.");
                    break;
                case DeckStationKind.JibFurl:
                    _jibTarget = (float)DeckInteraction.FurlTarget(_jibTarget >= 0 ? _jibTarget : c.JibFurl);
                    Toast(_jibTarget < 0.5f ? "Furling the jib." : "Rolling the jib out.");
                    break;
                case DeckStationKind.MainSheet:
                case DeckStationKind.JibSheet:
                    if (helm == null) break;
                    helm.AutoTrim = !helm.AutoTrim;
                    Toast(helm.AutoTrim ? "Auto-trim on: the trimmers set the sheets." : "You're trimming: mouse wheel in / out.");
                    break;
                case DeckStationKind.FoilCant:
                    c.CantHold = DeckInteraction.NextCant(c.CantHold);
                    Toast(c.CantHold == CantHold.Auto ? "Foil cant: automatic." : c.CantHold == CantHold.WindwardUp ? "Foil cant: windward foil held up." : "Foil cant: both foils held down.");
                    break;
                case DeckStationKind.RideHeight:
                    _rakeTarget = (float)DeckInteraction.NextRide(float.IsNaN(_rakeTarget) ? c.Rake : _rakeTarget);
                    Toast(_rakeTarget > 5 ? "Ride height: high." : _rakeTarget < 3 ? "Ride height: low." : "Ride height: normal.");
                    break;
            }
        }

        /// <summary>The mouse wheel at a winch: sheet in (up) or ease (down); trimming by hand turns auto-trim off.</summary>
        void Trim(DeckStation s, SimControls c, float notches)
        {
            if (notches == 0 || (s.Kind != DeckStationKind.MainSheet && s.Kind != DeckStationKind.JibSheet)) return;
            if (helm != null && helm.AutoTrim) helm.AutoTrim = false;
            if (s.Kind == DeckStationKind.MainSheet) c.MainSheet = DeckInteraction.Sheet(c.MainSheet, notches);
            else c.JibSheet = DeckInteraction.Sheet(c.JibSheet, notches);
        }

        // ------------------------------------------------------------------ deck measuring (heightmap from the model)

        void MeasureDeck(DeckLayout L)
        {
            if (L == null) return;
            if (classView == null) classView = FindFirstObjectByType<ClassBoatView>();
            var root = classView != null ? classView.ActiveRoot : null;
            if (root == null) return;
            double x0 = double.MaxValue, x1 = double.MinValue, z0 = double.MaxValue, z1 = double.MinValue, top = double.MinValue;
            foreach (var r in L.Regions)
            {
                for (int i = 0; i < r.X.Length; i++) { x0 = Math.Min(x0, r.X[i]); x1 = Math.Max(x1, r.X[i]); z0 = Math.Min(z0, r.Z[i]); z1 = Math.Max(z1, r.Z[i]); }
                top = Math.Max(top, r.Floor(r.RefX) + 1.3);
            }
            double cell = x1 - x0 > 20 ? 0.15 : 0.1;
            int nx = (int)Math.Ceiling((x1 - x0) / cell) + 1, nz = (int)Math.Ceiling((z1 - z0) / cell) + 1;
            if (nx * nz > 400000) return;

            var probes = new List<MeshCollider>();
            var t0 = Time.realtimeSinceStartup;
            try
            {
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(false))
                {
                    var mesh = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                    if (mesh == null || mr == null || !mr.enabled) continue;
                    if (!mesh.isReadable && !Application.isEditor) continue;
                    var lb = LocalBounds(root, mf.transform, mesh.bounds);
                    if (lb.min.y > top - 0.3f) continue;                                         // boom, sails, rigging above the deck
                    if (lb.max.y < top - 4.5f) continue;                                         // keel, foils, rudders
                    if (lb.size.y > 3f && Mathf.Min(lb.size.x, lb.size.z) < 0.6f) continue;      // mast, sails, foil struts
                    var go = new GameObject("deck-probe"); go.hideFlags = HideFlags.HideAndDontSave;
                    go.transform.SetParent(mf.transform, false);
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mesh; probes.Add(mc);
                }
                if (probes.Count == 0) return;
                Physics.SyncTransforms();
                var hm = new DeckHeightmap(x0, z0, cell, nx, nz);
                var down = -root.up; float maxD = 6f; int hits = 0;
                for (int k = 0; k < nz; k++)
                    for (int i = 0; i < nx; i++)
                    {
                        double x = x0 + i * cell, z = z0 + k * cell;
                        bool onDeck = false;
                        foreach (var r in L.Regions) if (r.Depth(x, z) > -0.1) { onDeck = true; break; }
                        if (!onDeck) continue;
                        var origin = root.TransformPoint(SimToUnity.Point(x, top, z));
                        var ray = new Ray(origin, down);
                        float best = float.MaxValue; Vector3 bp = default;
                        for (int p = 0; p < probes.Count; p++)
                            if (probes[p].Raycast(ray, out var hit, maxD) && hit.distance < best) { best = hit.distance; bp = hit.point; }
                        if (best == float.MaxValue) continue;
                        hm.H[k * nx + i] = root.InverseTransformPoint(bp).y; hits++;
                    }
                if (hits > 20) { L.Heightmap = hm; L.ResolveStations(); }
                Debug.Log($"[FoilLab] Deck walk: measured {L.ClassId}'s deck from its model ({hits} points, {probes.Count} meshes, {(Time.realtimeSinceStartup - t0) * 1000:0} ms).");
            }
            catch (Exception e) { Debug.LogWarning($"[FoilLab] Deck walk: couldn't measure the deck ({e.Message}); using the built-in outline."); }
            finally { foreach (var p in probes) if (p != null) Destroy(p.gameObject); }
        }

        static Bounds LocalBounds(Transform root, Transform t, Bounds b)
        {
            var lb = new Bounds(root.InverseTransformPoint(t.TransformPoint(b.center)), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                lb.Encapsulate(root.InverseTransformPoint(t.TransformPoint(c)));
            }
            return lb;
        }

        // ------------------------------------------------------------------ markers (a small knob on each station)

        void BuildMarkers()
        {
            if (_markerRoot == null) { _markerRoot = new GameObject("DeckStations").transform; _markerRoot.SetParent(transform, false); }
            foreach (var m in _markers) if (m != null) Destroy(m.gameObject);
            _markers.Clear();
            if (_markerMat == null)
            {
                var sh = Shader.Find("FoilLab/BoatLit") ?? Shader.Find("HDRP/Unlit") ?? Shader.Find("Standard");
                _markerMat = MakeMat(sh, new Color(0.85f, 0.88f, 0.92f));
                _markerHotMat = MakeMat(sh, new Color(1.00f, 0.66f, 0.16f));
            }
            foreach (var s in _layout.Stations)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(go.GetComponent<Collider>());
                go.name = s.Label;
                go.transform.SetParent(_markerRoot, false);
                go.transform.localPosition = SimToUnity.Point(s.X, s.Y, s.Z);
                go.transform.localScale = Vector3.one * 0.12f;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = _markerMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _markers.Add(r);
            }
            SetMarkersVisible(_mode != Mode.Off && showStationMarkers);
        }

        void SetMarkersVisible(bool on) { if (_markerRoot != null) _markerRoot.gameObject.SetActive(on); }

        void HighlightMarkers()
        {
            for (int i = 0; i < _markers.Count; i++)
                if (_markers[i] != null) _markers[i].sharedMaterial = i == _target ? _markerHotMat : _markerMat;
        }

        static Material MakeMat(Shader sh, Color c)
        {
            var m = new Material(sh); var lc = c.linear;
            if (m.HasProperty("_BaseColor")) m.SetVector("_BaseColor", new Vector4(lc.r, lc.g, lc.b, 1f));
            else if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", lc);
            else if (m.HasProperty("_Color")) m.SetColor("_Color", lc);
            return m;
        }

        // ------------------------------------------------------------------ cursor, GUI

        bool MenuOpen
        {
            get
            {
                var panel = FoilLabPanelRef;
                return panel != null && panel.IsPanelVisible;
            }
        }
        FoilLabPanel _panel; bool _panelLooked;
        FoilLabPanel FoilLabPanelRef { get { if (!_panelLooked) { _panel = FindFirstObjectByType<FoilLabPanel>(); _panelLooked = true; } return _panel; } }

        void UpdateCursor(Keyboard kb)
        {
            if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb[Key.M].wasPressedThisFrame)) _cursorFree = true;
            bool alt = kb != null && (kb[Key.LeftAlt].isPressed || kb[Key.RightAlt].isPressed);
            var mouse = Mouse.current;
            if (_cursorFree && mouse != null && mouse.leftButton.wasPressedThisFrame && Application.isFocused && !MenuOpen
                && !(CameraRig.PointerOverUI != null && CameraRig.PointerOverUI())) _cursorFree = false;
            bool locked = !_cursorFree && !alt && !MenuOpen && Application.isFocused;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        void ReleaseCursor() { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }

        void Toast(string s) { _toast = s; _toastUntil = Time.unscaledTime + 3f; }

        void OnGUI()
        {
            if (SailingSim.UI.UiVisibility.Hidden) return;
            if (_mode == Mode.Off && Time.unscaledTime > _toastUntil) return;
            EnsureGui();
            float W = Screen.width, H = Screen.height;
            if (_mode != Mode.Off)
            {
                if (_mode == Mode.Walking) GUI.DrawTexture(new Rect(W * 0.5f - 3, H * 0.5f - 3, 6, 6), _dotTex);   // crosshair dot
                var c = runner != null ? runner.Settings.controls : null;
                string prompt = _mode == Mode.Seated && _sitT > 0.5 ? DeckInteraction.Prompt(null, c, true, true, true)
                    : _target >= 0 ? DeckInteraction.Prompt(_layout.Stations[_target], c, helm == null || helm.Manual, helm == null || helm.AutoTrim, false) : null;
                if (prompt != null)
                {
                    var size = _promptStyle.CalcSize(new GUIContent(prompt));
                    var r = new Rect(W * 0.5f - size.x * 0.5f - 10, H * 0.5f + 24, size.x + 20, 28);
                    GUI.DrawTexture(r, _pillTex);
                    GUI.Label(r, prompt, _promptStyle);
                    if (_mode == Mode.Walking && _target >= 0)
                        GUI.Label(new Rect(r.x, r.yMax + 2, r.width, 18), _layout.Stations[_target].Label, _hintStyle);
                }
                GUI.Label(new Rect(16, H - 30, W - 32, 20), _mode == Mode.Seated ? SeatHint : WalkHint, _hintStyle);
            }
            if (Time.unscaledTime < _toastUntil && _toast != null)
            {
                var size = _promptStyle.CalcSize(new GUIContent(_toast));
                var r = new Rect(W * 0.5f - size.x * 0.5f - 12, 64, size.x + 24, 30);
                GUI.DrawTexture(r, _pillTex); GUI.Label(r, _toast, _promptStyle);
            }
        }

        void EnsureGui()
        {
            if (_pillTex != null) return;
            _pillTex = Solid(new Color(0.05f, 0.09f, 0.14f, 0.82f));
            _dotTex = Solid(new Color(1f, 1f, 1f, 0.9f));
            _promptStyle = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = 14, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            _hintStyle = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = 11, normal = { textColor = new Color(0.82f, 0.88f, 0.94f, 0.95f) } };
        }

        static Texture2D Solid(Color c) { var t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }

        // ------------------------------------------------------------------ helpers

        static bool Held(Keyboard kb, Key k) => kb != null && kb[k].isPressed;
        static double Axis(Keyboard kb, Key pos, Key neg) => (Held(kb, pos) ? 1 : 0) - (Held(kb, neg) ? 1 : 0);
        static bool Pressed(Keyboard kb, Key k, bool pad) => (kb != null && kb[k].wasPressedThisFrame) || (pad && Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
        static float Smooth(float a) => a * a * (3 - 2 * a);
        static double Wrap(double d) { d %= 360; return d > 180 ? d - 360 : d <= -180 ? d + 360 : d; }
    }
}
