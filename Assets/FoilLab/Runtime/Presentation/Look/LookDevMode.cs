// LookDevMode.cs — the Test / Look-Dev sandbox's controller (FoilLabLaunch.TestMode): the boat floats at the origin on the live
// spectral sea (the small water patch EnvironmentView builds in this mode), and this component owns
//   - the inspection camera: Orbit (right-drag orbits, middle-drag pans, scroll zooms down to deck level, smoothed), or hands the view
//     back to CameraRig's Helm camera / DeckWalkController on the boats that have them;
//   - the Look-Dev strip (F9 hides it): time of day, wind / sea state, freeze (waves and boat), camera, and shortcuts to the F4
//     GraphicsTuningPanel, F7 VisualPresets and F8 WaterStyleControls.
// The boat is pinned at the origin (Pin) rather than reset. It adds no look of its own: water, sky, volume and boat materials are the game's, so every tweak carries over 1:1.
// Hot path: no allocations per frame outside OnGUI (IMGUI, as the F4 / F8 panels); label strings are rebuilt only when a value changes.
using FoilLab.Sim;
using FoilLab.Sim.Weather;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FoilLab
{
    [DefaultExecutionOrder(150)]   // after the boat views have posed the boat this frame
    public sealed class LookDevMode : MonoBehaviour
    {
        public enum CamMode { Orbit, Helm, Deck, Quad }

        public static LookDevMode Instance { get; private set; }

        // sunrise .. sunset on the venue's clock (local hours); the sim's own sun does the rest
        const float HourMin = 5.5f, HourMax = 20.5f;
        const float MinDist = 0.5f, MaxDist = 150f;

        SimRunner _runner; Camera _cam; CameraRig _rig; WeatherDriver _weather;
        CamMode _mode = CamMode.Orbit;
        bool _strip = true, _freeze, _started;
        float _speedKt;                     // 0 = boat floats in place; > 0 = forward speed held, the boat travels so the wake and bow wave show
        float _wind01 = 0.5f;               // 0 glass, 0.5 = 15 kt, 1 = 25 kt
        float _yaw = 145f, _pitch = 14f, _dist = 9f, _ty = 145f, _tp = 14f, _td = 9f;
        Vector3 _pan, _tPan;
        Rect _stripRect;
        RenderTexture[] _quadRt; int _quadW, _quadH; static readonly string[] QuadNames = { "BOW CONTACT", "WAKE ASTERN", "SIDE", "OVERHEAD" };
        string _windLabel = "", _timeLabel = "", _speedLabel = ""; float _lastSpeed = -1; float _lastHour = -1, _lastWind = -1;
        GUIStyle _box, _lbl, _btn, _btnOn;

        /// <summary>Install the controller (SailingSimUIHost, in Test Mode).</summary>
        public static LookDevMode Begin(SimRunner runner)
        {
            if (Instance != null) return Instance;
            var go = new GameObject("FoilLab Look-Dev");
            var m = go.AddComponent<LookDevMode>();
            m._runner = runner;
            return m;
        }

        public CamMode Mode => _mode;

        /// <summary>BoatRealismCapture: while true the Orbit camera is left alone, so the capture tool can place the main camera itself.</summary>
        public bool ExternalCamera;

        /// <summary>BoatRealismCapture: repeatable lighting and sea. Local hour of day (clock held there), wind / sea slider 0..1 (0 = glass), freeze.</summary>
        public void CaptureSetup(float localHours, float wind01, bool freeze)
        {
            _wind01 = Mathf.Clamp01(wind01); _freeze = freeze; ApplySea();
            if (_weather == null) _weather = FindFirstObjectByType<WeatherDriver>();
            if (_weather != null) { _weather.Weather.Clock.Paused = true; _weather.Weather.Clock.SetLocalHours(localHours); }
        }
        public bool Frozen => _freeze;
        /// <summary>LookDevSailingRig: freeze / unfreeze the sim without touching the sea or the clock.</summary>
        public bool Freeze { set => _freeze = value; }
        /// <summary>LookDevSailingRig: CaptureSetup with the true wind given in knots (the slider's wind / sea curve inverted).</summary>
        public void CaptureSetupKt(float localHours, float windKt, bool freeze)
            => CaptureSetup(localHours, windKt <= 15f ? (windKt - 0.8f) / 14.2f * 0.5f : 0.5f + (windKt - 15f) / 10f * 0.5f, freeze);
        public float WindKnots => WindKt(_wind01);
        public float WaveMetres => WaveM(_wind01);
        /// <summary>HelmSequenceCapture: stop pinning the boat so a scripted run can sail on the Test Mode water.</summary>
        public bool FreeSail;
        /// <summary>LookDevSailingRig: the heading (rad) a moving boat is held on, so repeat captures sail the same straight track; null = free to yaw.</summary>
        public double? HoldPsi;
        /// <summary>LookDevSailingRig: held forward speed (kt); 0 = moored at the origin. The same value the strip's Boat speed slider sets.</summary>
        public float SpeedKt { get => _speedKt; set => _speedKt = Mathf.Max(0f, value); }

        void Awake() { Instance = this; }
        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_runner != null) _runner.Stepped -= Pin;
            ReleaseQuadRt();
            ManualHelm.InputBlocked = false;
        }

        void Start()
        {
            if (_runner == null) _runner = FindFirstObjectByType<SimRunner>();
            _cam = Camera.main;
            _rig = FindFirstObjectByType<CameraRig>();
            if (_rig != null) _rig.enabled = false;     // the rig's Follow / intro would fight the orbit camera
            if (_cam != null) { _cam.fieldOfView = 45f; _cam.nearClipPlane = 0.05f; }
            FitToBoat();
            if (_runner != null) _runner.Stepped += Pin;
            ApplySea();
            ResetBoat();
        }

        void FitToBoat()
        {
            double len = _runner != null && _runner.Sim != null ? _runner.Sim.Boat.Hull.Length : 5.0;
            _td = _dist = Mathf.Clamp((float)len * 1.7f + 3f, 4f, 60f);
        }

        void ResetBoat()
        {
            if (_runner == null || _runner.Sim == null) return;
            _runner.ResetInPlace(new ResetOptions { U0 = 0.0, Px = 0.0, Pz = 0.0 });
        }

        /// <summary>The boat class changed (pause-menu swap): keep the view, time and sea, put the new boat at the origin, refit the zoom
        /// only when the new hull is far bigger or smaller than the view's range.</summary>
        public void OnBoatSwapped()
        {
            ResetBoat(); ApplySea();
            double len = _runner != null && _runner.Sim != null ? _runner.Sim.Boat.Hull.Length : 5.0;
            float want = Mathf.Clamp((float)len * 1.7f + 3f, 4f, 60f);
            if (_td > want * 3f || _td < want * 0.15f) _td = want;
            if (_mode == CamMode.Deck && DeckWalkController.Instance != null && !DeckWalkController.Instance.CanWalk) SetMode(CamMode.Orbit);
        }

        // ------------------------------------------------------------------ quad view
        // Four boat-local views at once (bow contact, wake astern, side, overhead). One camera renders each into its own RenderTexture
        // (the same Camera.Render-to-RT route BoatRealismCapture uses), OnGUI tiles them 2 x 2. Frames follow the boat's heading only
        // (no heel / pitch) so the framing stays steady. Offsets are in hull lengths, sim frame: +x bow, +y up, +z starboard.
        public static (Vector3 eye, Vector3 aim, float fov) QuadView(int i, float L)
        {
            switch (i)
            {
                case 0: return (new Vector3(0.66f * L, 0.35f, 0.30f * L), new Vector3(0.47f * L, 0.05f, 0.08f * L), 58f);   // low, ahead-and-outboard, on the stem
                case 1: return (new Vector3(-1.5f * L, 2.0f, 0.5f * L), new Vector3(-0.4f * L, 0f, 0f), 60f);              // astern-quarter, boat and the wake trailing toward the camera
                case 2: return (new Vector3(0f, 1.0f, 1.45f * L), new Vector3(0f, 0.6f, 0f), 52f);                          // abeam, hull height
                default: return (new Vector3(-0.55f * L, 2.4f * L, 0f), new Vector3(-0.25f * L, 0f, 0f), 62f);              // high and back, whole boat plus wake
            }
        }

        void RenderQuad()
        {
            if (_cam == null) return;
            int w = Mathf.Max(64, Screen.width / 2), h = Mathf.Max(64, Screen.height / 2);
            if (_quadRt == null || _quadW != w || _quadH != h)
            {
                ReleaseQuadRt(); _quadW = w; _quadH = h; _quadRt = new RenderTexture[4];
                for (int i = 0; i < 4; i++) { _quadRt[i] = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = "LookDevQuad" + i }; _quadRt[i].Create(); }
            }
            _runner.GetInterpolatedPose(out var bp, out var br);
            var yaw = Quaternion.Euler(0f, br.eulerAngles.y, 0f);
            float L = (float)_runner.Sim.Boat.Hull.Length;
            _cam.nearClipPlane = 0.05f; _cam.targetTexture = null;
            // views 2..4 now; view 1 is left on the main camera so Unity's own render of it fills RT 0 after this LateUpdate
            for (int k = 1; k <= 4; k++)
            {
                int i = k % 4;
                var (e, a, fov) = QuadView(i, L);
                var we = bp + yaw * new Vector3(e.x, e.y, -e.z); var wa = bp + yaw * new Vector3(a.x, a.y, -a.z);
                if (we.y < 0.12f) we.y = 0.12f;
                _cam.transform.SetPositionAndRotation(we, Quaternion.LookRotation(wa - we, Vector3.up)); _cam.fieldOfView = fov;
                _cam.targetTexture = _quadRt[i];
                if (i != 0) _cam.Render();
            }
        }

        void ReleaseQuadRt()
        {
            if (_quadRt == null) return;
            foreach (var r in _quadRt) if (r != null) { r.Release(); Destroy(r); }
            _quadRt = null;
        }

        void EndQuad()
        {
            if (_cam != null) { _cam.targetTexture = null; _cam.fieldOfView = 45f; }
            ReleaseQuadRt();
        }

        /// <summary>Capture tools: the four quad panels' current textures (null outside Quad mode).</summary>
        public RenderTexture[] QuadTextures => _mode == CamMode.Quad ? _quadRt : null;

        void DrawQuad()
        {
            if (_quadRt == null) return;
            float w = Screen.width * 0.5f, h = Screen.height * 0.5f;
            for (int i = 0; i < 4; i++)
            {
                if (_quadRt[i] == null) continue;
                var r = new Rect((i & 1) * w, (i >> 1) * h, w, h);
                GUI.DrawTexture(r, _quadRt[i], ScaleMode.StretchToFill, false);
                GUI.Label(new Rect(r.x + 8, r.yMax - 24, 220, 20), QuadNames[i], _lbl);
            }
        }

        // ------------------------------------------------------------------ sea state
        static float WindKt(float t) => t < 0.5f ? Mathf.Lerp(0.8f, 15f, t * 2f) : Mathf.Lerp(15f, 25f, (t - 0.5f) * 2f);
        static float WaveM(float t) => t < 0.5f ? Mathf.Lerp(0.04f, 0.6f, t * 2f) : Mathf.Lerp(0.6f, 1.5f, (t - 0.5f) * 2f);

        void ApplySea()
        {
            if (_runner == null || _runner.Settings == null) return;
            _runner.Settings.controls.Tws = WindKt(_wind01);   // SimRunner pushes it to the sim (and WeatherDriver reads it back for the sky)
            if (_runner.Sim != null) _runner.Sim.SetControls(new ControlPatch { Tws = WindKt(_wind01) });
            var w = _runner.Waves;
            if (w != null) { w.SetAmpScale(WaveM(_wind01) / 0.6f); w.SetMode(WaveM(_wind01) > 1.2f ? WaveMode.Chop : WaveMode.Calm); }
            _lastWind = -1;
        }

        // ------------------------------------------------------------------ camera
        bool PointerFree
        {
            get
            {
                if (Time.timeScale <= 0f) return false;      // the pause menu is open
                var m = Mouse.current; if (m == null) return false;
                var p = m.position.ReadValue();
                return !(_strip && _stripRect.Contains(new Vector2(p.x, Screen.height - p.y)));
            }
        }

        public void SetMode(CamMode m)
        {
            if (m == _mode) return;
            var deck = DeckWalkController.Instance;
            if (_mode == CamMode.Deck && deck != null) deck.LeaveDeck();
            if (_mode == CamMode.Quad) EndQuad();
            _mode = m;
            if (m == CamMode.Orbit || m == CamMode.Quad)
            {
                if (_rig != null) _rig.enabled = false;
                if (_cam != null) { _cam.fieldOfView = 45f; _cam.nearClipPlane = 0.05f; }
                return;
            }
            if (_rig != null) { _rig.enabled = true; _rig.Choose(CameraRig.Preset.Fpv); }
            if (m == CamMode.Deck)
            {
                if (deck == null || !deck.TryEnterDeck()) _mode = CamMode.Helm;   // this boat cannot be walked: stay at the helm
            }
        }

        void LateUpdate()
        {
            if (_runner == null || _runner.Sim == null) return;
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) return;
            if (Keyboard.current != null && Keyboard.current.f9Key.wasPressedThisFrame) _strip = !_strip;
            if (_mode == CamMode.Quad) { ManualHelm.InputBlocked = true; if (!ExternalCamera) RenderQuad(); return; }
            if (_mode != CamMode.Orbit) return;
            ManualHelm.InputBlocked = true;
            if (ExternalCamera) return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            var mouse = Mouse.current;
            if (mouse != null && PointerFree)
            {
                var d = mouse.delta.ReadValue();
                if (mouse.rightButton.isPressed) { _ty += d.x * 0.25f; _tp = Mathf.Clamp(_tp - d.y * 0.25f, -3f, 89f); }
                if (mouse.middleButton.isPressed)
                {   // pan in the view plane, faster when zoomed out
                    var tr = _cam.transform; float k = _td * 0.0016f;
                    _tPan += (-tr.right * d.x + -tr.up * d.y) * k;
                    _tPan = Vector3.ClampMagnitude(_tPan, 30f);
                }
                float scroll = mouse.scroll.ReadValue().y / 120f;
                if (scroll != 0f) _td = Mathf.Clamp(_td * Mathf.Exp(-scroll * 0.14f), MinDist, MaxDist);
            }
            float a = 1f - Mathf.Exp(-dt * 12f);
            _yaw = Mathf.LerpAngle(_yaw, _ty, a); _pitch = Mathf.Lerp(_pitch, _tp, a); _dist = Mathf.Lerp(_dist, _td, a); _pan = Vector3.Lerp(_pan, _tPan, a);

            _runner.GetInterpolatedPose(out var bp, out _);
            var target = bp + Vector3.up * 0.9f + _pan;
            var rot = Quaternion.Euler(_pitch, _yaw, 0f);
            var pos = target - rot * Vector3.forward * _dist;
            if (pos.y < 0.12f) pos.y = 0.12f;   // never under the surface
            _cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos, Vector3.up));
        }

        void Update()
        {
            if (_runner == null || _runner.Sim == null) return;
            if (_weather == null) { _weather = WeatherDriver.Instance; if (_weather != null) _weather.Weather.Clock.Paused = true; }   // the clock stays where the slider puts it
            _runner.Paused = _freeze;
            if (_freeze) return;
        }

        // the boat floats in place: after every fixed step its position and forward speed are pinned (no reset, so no pop); heave, pitch,
        // roll, heading and the sails keep responding to the sea and wind
        void Pin(SimOutput o)
        {
            if (FreeSail) return;   // HelmSequenceCapture: the boat really sails (the water patch follows it)
            var st = _runner.Sim.St;
            if (_speedKt <= 0.05f) { st.Px = 0.0; st.Pz = 0.0; st.U = 0.0; }
            else st.U = _speedKt * 0.514444;   // held forward speed; position is free so the hull really moves through the water
            if (HoldPsi.HasValue && _speedKt > 0.05f) { st.Psi = HoldPsi.Value; st.R = 0.0; }   // no helmsman: unheld, it yaws a different way every run
        }

        // ------------------------------------------------------------------ strip
        void Styles()
        {
            if (_box != null) return;
            _box = new GUIStyle(GUI.skin.box); _lbl = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
            _btn = new GUIStyle(GUI.skin.button) { fontSize = 12 };
            _btnOn = new GUIStyle(_btn) { fontStyle = FontStyle.Bold }; _btnOn.normal.textColor = _btnOn.hover.textColor = new Color(1f, 0.72f, 0.35f);
        }

        void OnGUI()
        {
            Styles();
            if (_mode == CamMode.Quad && Event.current.type == EventType.Repaint) DrawQuad();
            if (!_strip)
            {
                _stripRect = new Rect(0, 0, 0, 0);
                if (GUI.Button(new Rect(Screen.width - 112, 8, 104, 24), "Look-Dev (F9)", _btn)) _strip = true;
                return;
            }
            const float W = 1100f, H = 74f;
            _stripRect = new Rect((Screen.width - W) * 0.5f, 8f, W, H);
            GUI.Box(_stripRect, GUIContent.none, _box);
            float x = _stripRect.x + 10, y = _stripRect.y + 6;

            var w = _weather != null ? _weather.Weather : null;
            if (w != null)
            {
                float h = Mathf.Clamp((float)w.Clock.LocalHours, HourMin, HourMax);
                if (Mathf.Abs(h - _lastHour) > 0.004f) { _lastHour = h; _timeLabel = "Time of day  " + Mathf.FloorToInt(h).ToString("00") + ":" + Mathf.FloorToInt((h % 1f) * 60f).ToString("00"); }
                GUI.Label(new Rect(x, y, 200, 20), _timeLabel, _lbl);
                float nh = GUI.HorizontalSlider(new Rect(x, y + 24, 200, 18), h, HourMin, HourMax);
                if (Mathf.Abs(nh - h) > 0.004f) w.Clock.SetLocalHours(nh);
                GUI.Label(new Rect(x, y + 42, 200, 18), "sunrise            midday            sunset", _lbl);
            }
            x += 220;
            if (!Mathf.Approximately(_lastWind, _wind01))
            {
                _lastWind = _wind01;
                _windLabel = "Wind / sea  " + (_wind01 < 0.06f ? "glass" : Mathf.RoundToInt(WindKt(_wind01)) + " kt  ·  " + WaveM(_wind01).ToString("0.0") + " m");
            }
            GUI.Label(new Rect(x, y, 200, 20), _windLabel, _lbl);
            float nw = GUI.HorizontalSlider(new Rect(x, y + 24, 200, 18), _wind01, 0f, 1f);
            if (!Mathf.Approximately(nw, _wind01)) { _wind01 = nw; ApplySea(); }
            GUI.Label(new Rect(x, y + 42, 200, 18), "calm glass         15 kt             25 kt", _lbl);
            x += 220;
            if (!Mathf.Approximately(_lastSpeed, _speedKt))
            {
                _lastSpeed = _speedKt;
                _speedLabel = "Boat speed  " + (_speedKt <= 0.05f ? "moored" : _speedKt.ToString("0.0") + " kt");
            }
            GUI.Label(new Rect(x, y, 200, 20), _speedLabel, _lbl);
            float ns = GUI.HorizontalSlider(new Rect(x, y + 24, 200, 18), _speedKt, 0f, 35f);
            if (!Mathf.Approximately(ns, _speedKt))
            {
                bool wasMoored = _speedKt <= 0.05f; _speedKt = ns < 0.25f ? 0f : ns;
                if (_speedKt <= 0.05f && !wasMoored) ResetBoat();   // back to the origin when stopped
            }
            GUI.Label(new Rect(x, y + 42, 200, 18), "moored            17 kt             35 kt", _lbl);
            x += 220;

            bool fz = GUI.Toggle(new Rect(x, y, 120, 20), _freeze, _freeze ? " Frozen" : " Freeze / Bob", _lbl);
            if (fz != _freeze) _freeze = fz;
            GUI.Label(new Rect(x, y + 20, 130, 18), "orbit: RMB  pan: MMB", _lbl);
            GUI.Label(new Rect(x, y + 38, 130, 18), "zoom: wheel  F9 strip", _lbl);
            x += 138;

            float bw = 56f;
            if (GUI.Button(new Rect(x, y, bw, 22), "Orbit", _mode == CamMode.Orbit ? _btnOn : _btn)) SetMode(CamMode.Orbit);
            if (GUI.Button(new Rect(x + bw + 2, y, bw, 22), "Helm", _mode == CamMode.Helm ? _btnOn : _btn)) SetMode(CamMode.Helm);
            if (GUI.Button(new Rect(x + 2 * (bw + 2), y, bw, 22), "Deck", _mode == CamMode.Deck ? _btnOn : _btn)) SetMode(CamMode.Deck);
            if (GUI.Button(new Rect(x, y + 28, 54, 22), "F4", _btn)) { var g = FindFirstObjectByType<GraphicsTuningPanel>(); if (g != null) g.visible = !g.visible; }
            if (GUI.Button(new Rect(x + 56, y + 28, 54, 22), "F7", _btn)) { var v = FindFirstObjectByType<VisualPresets>(); if (v != null) v.Select((v.Current + 1) % VisualPresets.Looks.Length); }
            if (GUI.Button(new Rect(x + 112, y + 28, 54, 22), "F8", _btn)) { var ws = FindFirstObjectByType<WaterStyleControls>(); if (ws != null) { ws.style = (WaterStyleControls.Style)(((int)ws.style + 1) % 4); } }
            if (GUI.Button(new Rect(x + 3 * (bw + 2), y, 40, 22), "4-up", _mode == CamMode.Quad ? _btnOn : _btn)) SetMode(_mode == CamMode.Quad ? CamMode.Orbit : CamMode.Quad);
            GUI.Label(new Rect(x, y + 50, 180, 16), "Graphics · Looks · Water", _lbl);
        }
    }
}
