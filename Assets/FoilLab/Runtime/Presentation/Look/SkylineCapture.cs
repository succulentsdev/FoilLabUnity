// SkylineCapture.cs — the San Diego skyline run for recording: the boat sails itself down the downtown waterfront (from off the
// Midway, south-east past Seaport Village and the Marriott marina, to Embarcadero Marina Park South) and a drone camera on the
// bay side flies a move on it, so the skyline slides past behind the sails.
//   K          start the run / stop it (Home: start or restart from the top, End: stop). San Diego only.
//   N / U      next / previous drone move, played from its start (PageDown / PageUp).
//   I          play the current move again without moving the boat (Insert).
//   Scroll     zoom the lens. Shift + scroll: closer / further. Left mouse + drag: pan and tilt. Backspace: back to the move as authored.
//              (Kept per move until the run stops.)
// The moves (Shots): three swoops that start high and close (under 45 m out), drop to under a metre off the water and settle
// beside the boat at its speed on a wider lens, so the water streaks through the foreground; and a fly-past, the drone coming
// up fast from well astern, sliding past the boat while it pans back onto her, and settling off her bow quarter looking aft.
// The boat is held at exactly 13.2 kt (CaptureKt). The AI fleet cruises at 12.8 kt +/- 1.25 (AiKt), drops back behind you, then comes past ~1 kt
// quicker; now and then each flies a hull for 3-9 s in a puff.
// On top of the move: hand-flown drift and shake (Perlin, stronger low and fast), a little bank while the drone is still
// closing along the line, and the odd drop of spray on the lens while it is low and near the boat (LensDropletsController).
// While it runs:
//   - the helm follows the line (ManualHelm's scripted tiller, so the trimmers and the crew keep working); at the end of the
//     line the run starts again from the top.
//   - every move stays on the bay side of the boat and looks toward the city, so nothing behind a line 250 m astern of the
//     furthest camera can be in frame. Renderers and instanced prop cells wholly behind it (Coronado, Point Loma, the South
//     Bay) are switched off (forceRenderingOff: no draw, no shadow pass) and switched back on by End, or as soon as a pan or
//     a zoom-out turns the frame's edge past that line.
//   - the menu HUD is hidden (SailingSim.UI.UiVisibility), restored by End.
// The camera is placed every LateUpdate after CameraRig (50) and before EnvironmentView (100), like ShoreCameraBookmarks;
// CameraRig keeps running underneath, so End hands straight back to it. Everything runs on game time, so a fixed-step
// recording (Unity Recorder, Movie, constant 60 fps) gets the same move as the screen.
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    [DefaultExecutionOrder(60)]
    public sealed class SkylineCapture : MonoBehaviour
    {
        // Grant's line on the map (lat, lon), north-west to south-east
        static readonly double[] LineLat = { 32.71156, 32.70901, 32.70710, 32.70549, 32.70417, 32.70282 };
        static readonly double[] LineLon = { -117.17918, -117.17702, -117.17458, -117.17214, -117.16970, -117.16736 };
        const double DowntownLat = 32.7157, DowntownLon = -117.1611;   // which side of the line the city is on

        // One point of a move, relative to the boat. Metres for a 5.3 m boat (Along and Off scale with the hull).
        struct Key
        {
            public float Along, Off, H;      // camera: ahead of the boat along the line, off it toward the bay, above the mean water
            public float AimAlong, AimH;     // aim: ahead of the boat along the line, above the water
            public float Fov;
            public Key(float along, float off, float h, float aimAlong, float aimH, float fov) { Along = along; Off = off; H = h; AimAlong = aimAlong; AimH = aimH; Fov = fov; }
        }
        struct Shot
        {
            public string Name; public float Dur; public bool EaseOut; public Key[] Keys;
        }
        // Authored with the frame's edge short of the cull line (aim under ~60 degrees off square-on); Fly checks it every frame.
        static readonly Shot[] Shots =
        {
            new Shot { Name = "swoop down from astern", Dur = 10f, Keys = new[]
            {
                new Key(-26f, 30f, 24f, 0f, 2f, 38f), new Key(-10f, 24f, 8f, 1f, 3f, 40f), new Key(2.5f, 15f, 0.8f, 0.5f, 2.8f, 46f),
            } },
            new Shot { Name = "swoop down from ahead", Dur = 11f, Keys = new[]
            {
                new Key(30f, 34f, 22f, 0f, 2f, 36f), new Key(16f, 22f, 7f, 0f, 3f, 40f), new Key(-1.5f, 13f, 0.9f, 1.5f, 2.8f, 46f),
            } },
            new Shot { Name = "drop from overhead to the waterline", Dur = 12f, Keys = new[]
            {
                new Key(-4f, 8f, 38f, 2f, 0f, 40f), new Key(-8f, 20f, 14f, 1f, 2f, 40f), new Key(1f, 16f, 1f, 0.5f, 2.8f, 44f),
            } },
            new Shot { Name = "fly-past: up from astern, past the boat, panning back onto her bow quarter", Dur = 9f, EaseOut = true, Keys = new[]
            {
                new Key(-44f, 34f, 4f, 0f, 2.2f, 34f), new Key(-12f, 18f, 2.2f, 0.5f, 2.4f, 36f), new Key(13f, 11f, 1.4f, 0f, 2.4f, 38f),
            } },
        };
        const float CullBehind = 250f;      // metres behind the furthest camera
        const float WaveClear = 0.45f;      // the lens stays this far over the wave under it
        const double Lookahead = 60, Kp = 0.06, Kd = 0.15, StartSpeed = 7;
        const double CaptureTws = 15;           // true wind at the start of a run
        const float CaptureKt = 13.2f;           // the constant speed of the cinematic run (yours)
        const double AiKt = 12.8, AiSwing = 1.25;   // the AI fleet's average speed and how far it swings either side of it (kt)
        const float MaxDist = 2.5f;              // Shift + scroll's furthest

        public static bool Running { get; private set; }
        /// <summary>True while a run re-places the boat: the rebuild must not re-apply the session's start conditions (wind, sea, light), which would undo the player's tweaks.</summary>
        public static bool Placing { get; private set; }

        SimRunner _runner; ManualHelm _helm; Camera _cam;
        PolylineFollow _line; double _x0, _z0, _psi0;
        Vector3 _t, _n, _cullPoint;       // Unity frame: along the line, toward the city, a point on the cull line
        int _shot; float _shotT, _shotRun, _lastAlong, _bank, _fov0; bool _fovSaved, _restart, _manual0, _uiHidden0, _splashed;
        double _lastPsi = double.NaN, _yaw; float _aimY, _aimYV, _swell, _swellV, _nextDrop; float _began; int _sweeps;
        readonly List<Renderer> _hidden = new List<Renderer>();
        // the player's hand on each move: lens and distance scales, pan and tilt (degrees)
        struct Adjust { public float Zoom, Dist, Pan, Tilt; public static Adjust None => new Adjust { Zoom = 1f, Dist = 1f }; }
        readonly Adjust[] _adj = new Adjust[Shots.Length];
        bool _cullOn; double _tws0 = double.NaN; float _kt;
        string _toast; float _toastUntil; GUIStyle _guiStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (FindFirstObjectByType<SkylineCapture>() != null) return;
            var go = new GameObject("SkylineCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<SkylineCapture>();
            Debug.Log("[FoilLab] SkylineCapture ready: K (or Home) starts the San Diego skyline run");
        }

        void OnDisable() { if (Running) Stop(false); }

        void LateUpdate()
        {
            Keys();
            if (!Running) return;
            if (_runner == null || _runner.Sim == null || FoilLabLaunch.Lake != "sandiego") { Stop(false); return; }   // the scene changed under the run
            if (_restart) { _restart = false; Place(); }
            float since = Time.unscaledTime - _began;
            if (_cullOn && ((_sweeps == 1 && since > 3f) || (_sweeps == 2 && since > 8f))) Sweep();   // tiles and models that streamed in after the start

            if (_cam == null || !_cam.isActiveAndEnabled) { _cam = Camera.main; _fovSaved = false; }
            if (_cam == null) return;
            if (!_fovSaved) { _fov0 = _cam.fieldOfView; _fovSaved = true; }
            HoldSpeed(Time.deltaTime);
            if (_fpv) return;   // C: the game's own helm camera has the lens; the drone move waits
            Mouse();
            Fly(Time.deltaTime);
        }

        // the boat's surge speed is pinned to exactly CaptureKt every frame, whatever the wind, waves or helm do
        void HoldSpeed(float dt)
        {
            if (_runner.Paused) return;
            var st = _runner.Sim.St;
            st.U = CaptureKt * SimMath.KT;
            _kt = CaptureKt;
        }

        void Mouse()
        {
#if FOILLAB_INPUT_SYSTEM
            var m = UnityEngine.InputSystem.Mouse.current; var kb = UnityEngine.InputSystem.Keyboard.current;
            if (m == null || !Application.isFocused) return;
            ref Adjust a = ref _adj[_shot];
            float wheel = m.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                float step = Mathf.Pow(0.92f, Mathf.Sign(wheel));   // one notch, whatever the device reports for it
                if (kb != null && kb.shiftKey.isPressed) a.Dist = Mathf.Clamp(a.Dist * step, 0.4f, MaxDist);
                else a.Zoom = Mathf.Clamp(a.Zoom * step, 0.3f, 2f);
            }
            if (m.leftButton.isPressed)
            {
                var d = m.delta.ReadValue(); float lens = Mathf.Clamp(_cam != null ? _cam.fieldOfView / 40f : 1f, 0.3f, 1.5f);   // a long lens pans finer
                a.Pan = Mathf.Clamp(a.Pan + d.x * 0.06f * lens, -60f, 60f);
                a.Tilt = Mathf.Clamp(a.Tilt - d.y * 0.06f * lens, -30f, 30f);
            }
            if (kb != null && kb.backspaceKey.wasPressedThisFrame) { a = Adjust.None; Toast("Camera back to the move as authored"); }
#endif
        }

        // ------------------------------------------------------------------------------------------------ the drone
        void Fly(float dt)
        {
            _runner.GetInterpolatedPose(out var bp, out _);
            var o = _runner.Sim.Out;
            float k = Mathf.Clamp((float)_runner.Sim.Boat.Hull.Length / 5.3f, 1f, 3f);
            var s = Shots[_shot];
            var adj = _adj[_shot];
            _shotT += dt; _shotRun += dt;
            float u = Mathf.Clamp01(_shotT / s.Dur);
            // a swoop eases in and out; the pan arrives fast and bleeds its closing speed off
            float p = s.EaseOut ? 1f - Mathf.Pow(1f - u, 2.6f) : u * u * u * (u * (u * 6f - 15f) + 10f);
            Key c = Along(s.Keys, p);
            c.Off *= adj.Dist; c.Fov = Mathf.Clamp(c.Fov * adj.Zoom, 10f, 80f);
            bool settled = u >= 1f;

            // the boat's height, followed gently: the frame rides her foiling height, not every wave
            _aimY = Mathf.SmoothDamp(_aimY, bp.y, ref _aimYV, 0.6f);
            float time = Time.time;
            float low = Mathf.InverseLerp(12f, 1.5f, c.H), fast = Mathf.InverseLerp(4f, 18f, (float)o.SpeedKt);
            float along = c.Along * k + (settled ? Noise(time * 0.11f, 3f) * 0.6f : 0f);   // holding station is never dead still
            var at = new Vector3(bp.x, 0f, bp.z);
            Vector3 pos = at + _t * along - _n * (c.Off * k + Noise(time * 0.09f, 7f) * 0.4f);
            // over the water: the mean height plus a share of the swell under the lens, and never into a crest
            float wave = WaterAt(pos);
            _swell = Mathf.SmoothDamp(_swell, wave, ref _swellV, 0.5f);
            pos.y = Mathf.Max(c.H + _swell * 0.5f * low, wave + WaveClear);
            float gust = 0.5f + 0.5f * low * fast;   // more air in it low and fast
            pos += new Vector3(Noise(time * 0.7f, 11f), Noise(time * 0.9f, 13f) * 0.6f, Noise(time * 0.8f, 17f)) * (0.05f * gust);

            Vector3 aim = at + _t * (c.AimAlong * k);
            aim.y = _aimY * 0.6f + c.AimH;
            var rot = Quaternion.LookRotation(aim - pos, Vector3.up);
            rot = Quaternion.AngleAxis(adj.Pan, Vector3.up) * rot * Quaternion.Euler(adj.Tilt, 0f, 0f);
            // bank into the closing speed along the line, and the shake: a slow sway plus a fine buffet
            float vel = dt > 1e-5f ? (c.Along * k - _lastAlong) / dt : 0f; _lastAlong = c.Along * k;
            _bank = Mathf.Lerp(_bank, Mathf.Clamp(-vel * 0.35f, -3f, 3f), 1f - Mathf.Exp(-dt * 2.5f));
            float sway = 0.28f * gust, buffet = 0.05f * low * fast;
            rot *= Quaternion.Euler(Noise(time * 0.45f, 23f) * sway + Noise(time * 7.3f, 29f) * buffet,
                                    Noise(time * 0.38f, 31f) * sway + Noise(time * 6.7f, 37f) * buffet,
                                    _bank + Noise(time * 0.3f, 41f) * sway * 0.7f);
            _cam.transform.SetPositionAndRotation(pos, rot);
            _cam.fieldOfView = c.Fov;
            if (_cullOn)
            {   // the frame's edge has to stay short of the cull line; steep look-downs see only the water under them
                Vector3 fw = rot * Vector3.forward; var flat = new Vector3(fw.x, 0f, fw.z);
                float half = Mathf.Atan(Mathf.Tan(c.Fov * 0.5f * Mathf.Deg2Rad) * Mathf.Max(_cam.aspect, 0.3f)) * Mathf.Rad2Deg;
                if (fw.y > -0.75f && Vector3.Angle(flat, _n) + half > 88f) { Uncull(); Toast("Map behind the camera switched back on for this framing"); }
            }

            Spray(pos, at, low * fast, settled, dt);
        }

        // Catmull-Rom through the keys at p in 0..1 (two keys: a straight blend)
        static Key Along(Key[] ks, float p)
        {
            int n = ks.Length;
            float f = p * (n - 1); int i = Mathf.Min((int)f, n - 2); float t = f - i;
            Key a = ks[Mathf.Max(i - 1, 0)], b = ks[i], c = ks[i + 1], d = ks[Mathf.Min(i + 2, n - 1)];
            return new Key(Cr(a.Along, b.Along, c.Along, d.Along, t), Cr(a.Off, b.Off, c.Off, d.Off, t), Mathf.Max(Cr(a.H, b.H, c.H, d.H, t), Mathf.Min(b.H, c.H)),
                           Cr(a.AimAlong, b.AimAlong, c.AimAlong, d.AimAlong, t), Cr(a.AimH, b.AimH, c.AimH, d.AimH, t), Mathf.Lerp(b.Fov, c.Fov, t * t * (3f - 2f * t)));
        }
        static float Cr(float a, float b, float c, float d, float t)
            => 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t);

        static float Noise(float x, float seed) => Mathf.PerlinNoise(x, seed) * 2f - 1f;

        float WaterAt(Vector3 unity)
        {
            var w = _runner.Waves;
            if (w == null) return 0f;
            var web = SimToUnity.ToSim(unity);
            return (float)w.HeightAt(web.x, web.z, _runner.RenderTime);
        }

        // a little water on the lens: a few drops as a swoop arrives at the water, then the odd one while it skims beside the boat
        void Spray(Vector3 pos, Vector3 boat, float lowFast, bool settled, float dt)
        {
            float d = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(boat.x, boat.z));
            bool wet = pos.y < 3.5f && d < 34f;
            LensDropletsController.ForceView = wet;
            if (!wet) return;
            if (settled && !_splashed) { _splashed = true; if (pos.y < 1.6f) LensDropletsController.Splash(0.35f, 3); }
            _nextDrop -= dt * Mathf.Lerp(0.35f, 1f, lowFast);
            if (_nextDrop > 0f) return;
            _nextDrop = Random.Range(1.6f, 3.6f);
            LensDropletsController.Splash(Random.Range(0.15f, 0.35f), 1);
        }

        void StartShot()
        {
            _shotT = 0f; _splashed = false; _bank = 0f; _nextDrop = Random.Range(1f, 2.5f);
            float k = _runner != null && _runner.Sim != null ? Mathf.Clamp((float)_runner.Sim.Boat.Hull.Length / 5.3f, 1f, 3f) : 1f;
            _lastAlong = Shots[_shot].Keys[0].Along * k;
        }

        // ------------------------------------------------------------------------------------------------ keys, start, stop
        void Keys()
        {
#if FOILLAB_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            // each has three keys: the navigation key, the same key on a numpad with NumLock off (which reports as the digit), and a letter
            bool start = kb.homeKey.wasPressedThisFrame || kb.numpad7Key.wasPressedThisFrame, stop = kb.endKey.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame;
            bool next = kb.pageDownKey.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame || kb.nKey.wasPressedThisFrame;
            bool prev = kb.pageUpKey.wasPressedThisFrame || kb.numpad9Key.wasPressedThisFrame || kb.uKey.wasPressedThisFrame;
            bool again = kb.insertKey.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame || kb.iKey.wasPressedThisFrame;
            if (kb.kKey.wasPressedThisFrame) { if (Running) stop = true; else start = true; }   // K: on / off
            if (Running && kb.cKey.wasPressedThisFrame) SetFpv(!_fpv);
            if (Running && kb.bKey.wasPressedThisFrame) SetAiPick(_aiPick + ((kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed) ? -1 : 1));   // B: the AI boat's class (Shift+B: back)   // C: first person at the helm / back to the drone
            if (start) Begin();
            else if (stop && Running) Stop(true);
            else if (Running && again) { SetFpv(false); StartShot(); Toast($"Again: {Shots[_shot].Name}"); }
            else if (Running && (next || prev))
            {
                SetFpv(false);
                int n = Shots.Length;
                _shot = (_shot + (next ? 1 : n - 1)) % n;
                StartShot();
                Toast($"Drone move {_shot + 1}/{n}: {Shots[_shot].Name}");
            }
#endif
        }

        // ------------------------------------------------------------------------------------------------ the AI boat
        // A second boat sailing the same line, offset toward the city and a little ahead, on autopilot: its own FoilSim (real heel, foils, crew) whose
        // position and heading are laid along the offset line each step and whose speed is held at the run's, with a slight heading weave so it reads
        // as a person at the helm. B cycles what it is (Off, same class as yours, or any class with a baked model); the list shows for a few seconds.
        // The fleet: the AI boat (18 m ahead, 16 m toward the city) and a second one further out: 42 m ahead and a boat's width to the left of the first.
        sealed class AiBoat { public ClassBoatView.AiInstance View; public SailorRigController Sailor; public CatamaranCrewModel Crew; public FoilSim Sim; public PolylineFollow Line; public double S, T, Phase; public double Off, OffV, OffTarget, NextChange, Fore, ForeTarget, Lat = 0.85, LatTarget = 0.85; public System.Random Rng; public int Scheme; public double Main0, Jib0, NextTrim, Rud, Kt = AiKt;
            // the chase: 0 cruising ahead, 1 easing back behind you, 2 coming past ~1 kt quicker; ModeUntil ends a cruise, Back/Ahead are the gaps that turn it
            public int Mode; public double ModeUntil, Back, Ahead, KtCmd = AiKt;
            // a puff: the windward hull lifts (rise), flies at FlyAng with a working wobble (hold), then settles (fall); FlyT < 0 is waiting for the next
            public double FlyT = -1, FlyRise, FlyHold, FlyFall, FlyAng, NextFly;
            // the crew balancing it: the heel walks toward a goal that moves a degree or two at a time, now up, now down
            public double BalAng, BalV, BalGoal, BalNext; }
        static readonly (double ahead, double lateral, double phase)[] Fleet = { (14, 12, 0), (30, 12, 2.1) };   // lateral: toward the city; the second also shifts one lane to the left
        const double LaneWidth = 11;
        // Hobie 16 sail plans: only real designs, each from a reference photo, painted by ArtSource/blend/hobie-16/make_unity_sail_textures.py
        // into Resources/SailLivery/hobie16-{main,jib}-<key>-{a,b}.png (same panels, tapes, patches and window as the stock sail); the jib carries the main's theme.
        //   rainbow: the classic rainbow main of #13517, six bands from the foot (deep blue .. yellow), black H and number
        static readonly string[] Schemes = { "rainbow" };
        int _schemeNext = 0; float _nextPaint;
        static Texture2D Plan(string key, bool jib, bool back)
        {
            var t = Resources.Load<Texture2D>("SailLivery/hobie16-" + (jib ? "jib-" : "main-") + key + (back ? "-b" : "-a"));
            if (t != null) { t.wrapMode = TextureWrapMode.Clamp; t.anisoLevel = 8; }
            return t;
        }
        readonly List<AiBoat> _fleet = new List<AiBoat>();
        double[] _lx, _lz; ClassBoatView _view;
        int _aiPick = 1; float _menuUntil; static string[] _aiNames, _aiIds;

        static void EnsureAiMenu()
        {
            if (_aiNames != null) return;
            var names = new List<string> { "Off", "Same class as mine" }; var ids = new List<string> { null, null };
            foreach (var id in BoatClasses.Ids) { if (id == "hobie") continue; names.Add(BoatClasses.Create(id).Name); ids.Add(id); }   // the Hobie 14 has no baked model to clone
            _aiNames = names.ToArray(); _aiIds = ids.ToArray();
        }

        void RemoveAi()
        {
            foreach (var b in _fleet)
            {
                WaterUniformDriver.ExtraBoats.Remove(b.Sim);
                if (b.View != null && _view != null) _view.RemoveAi(b.View);
                if (b.Sailor != null) Destroy(b.Sailor.gameObject);
            }
            _fleet.Clear();
        }

        void SetAiPick(int i)
        {
            EnsureAiMenu(); _aiPick = (i % _aiNames.Length + _aiNames.Length) % _aiNames.Length; _menuUntil = Time.unscaledTime + 6f;
            if (Running) SpawnAi();
        }

        void SpawnAi()
        {
            RemoveAi(); EnsureAiMenu();
            _schemeNext = Random.Range(0, Schemes.Length);   // a different pair of sail schemes each run
            if (_aiPick == 0 || _lx == null || _runner == null || _runner.Sim == null) return;
            string cls = _aiPick == 1 ? _runner.Sim.Boat.Id : _aiIds[_aiPick];
            if (_view == null) _view = FindFirstObjectByType<ClassBoatView>();
            var city = new Vector2(_n.x, -_n.z).normalized;   // toward the city, web frame
            // which way is left of the direction of travel (Unity frame: left of forward (x, z) is (-z, x))
            var dirU = new Vector2(_t.x, _t.z).normalized; var leftU = new Vector2(-dirU.y, dirU.x);
            float cityLeft = Vector2.Dot(new Vector2(_n.x, _n.z), leftU) >= 0f ? 1f : -1f;
            for (int k = 0; k < Fleet.Length; k++)
            {
                var inst = _view != null ? _view.CreateAi(cls, Color.white, false) : null;
                if (inst == null) { Toast("No baked model for " + cls + " yet: no AI boat"); return; }
                double lat = Fleet[k].lateral + (k > 0 ? LaneWidth * cityLeft : 0);   // k > 0: one lane to the left of the first AI
                int n = _lx.Length; var xs = new double[n]; var zs = new double[n];
                for (int i = 0; i < n; i++) { xs[i] = _lx[i] + city.x * lat; zs[i] = _lz[i] + city.y * lat; }
                var b = new AiBoat { Line = new PolylineFollow(xs, zs), S = Fleet[k].ahead, Phase = Fleet[k].phase, Rng = new System.Random(1000 + k * 77 + _schemeNext * 13), ModeUntil = k == 0 ? 10 : 30, NextFly = 5 + 9 * k, Scheme = (_schemeNext + k * 3) % Schemes.Length, NextChange = 3 + k * 2.5 };
                b.Line.PointAt(b.S, out double x, out double z); double psi = b.Line.PsiAt(b.S);
                var c = _runner.Settings.controls.Clone(); c.Helm = HelmMode.Twa; c.Twa = 90; c.AutoRake = true; c.Rudder = 0; c.CrewMode = CrewMode.Hike; c.JibFurl = 1;   // 1 = jib fully out
                RaceMath.Trim(90, out double m, out double j); b.Main0 = m; b.Jib0 = j;
                var sim = new FoilSim(cls, c, _runner.Waves, new ResetOptions
                {
                    Model = _runner.Sim.Model, U0 = StartSpeed, Px = x, Pz = z, TackSide = 1,
                    Controls = new ControlPatch { Twa = 90, MainSheet = m, JibSheet = j, AutoRake = true, CrewMode = CrewMode.Hike, JibFurl = 1 },
                }) { EaseCant = true, SmoothBoom = true };
                sim.Seabed = _runner.Sim.Seabed;
                sim.St.Psi = sim.St.PsiTarget = psi; sim.St.T = _runner.Sim.St.T;
                sim.Step(0); b.Sim = sim;
                // the class's real glb hull and rig on the clone (the bake alone is the procedural stand-in), as the player's boat has
                var glb = FindFirstObjectByType<GlbBoatView>(); if (glb != null) _ = glb.LoadOnto(cls, inst.Go.transform, sim);
                b.Crew = new CatamaranCrewModel(); b.Crew.Reset(sim.Boat, 1, CrewMode.Hike, sim.Ctl.CrewX);
                _view.HideLocalCrew(inst, cls);   // the bake's stand-in crew gives way to a person who is actually sailing it
                b.Sailor = SailorRigController.CreateAi(_runner, sim, inst.Go.transform, b.Crew);
                // the sailor's own kit: life jacket and cap each somewhere from orange-red to yellow
                Color Kit() => Color.HSVToRGB(0.01f + 0.14f * (float)b.Rng.NextDouble(), 0.82f + 0.16f * (float)b.Rng.NextDouble(), 0.9f + 0.1f * (float)b.Rng.NextDouble());
                b.Sailor.SetGearColours(Kit(), Kit());
                b.View = inst; inst.Go.SetActive(true); inst.Bind(sim); inst.Push(sim.Out);
                WaterUniformDriver.ExtraBoats.Add(sim); _fleet.Add(b);
            }
        }

        void StepAi()
        {
            const double H = 1.0 / FoilSim.Hz;
            var pl = _runner.Sim;
            bool paint = Time.unscaledTime > _nextPaint; if (paint) _nextPaint = Time.unscaledTime + 0.5f;
            foreach (var b in _fleet)
            {
                if (paint && _view != null && b.View != null) { var key = Schemes[b.Scheme]; var ta = Plan(key, false, false); if (ta != null) _view.Recolor(b.View, Color.white, Color.white, ta, Plan(key, true, false), Plan(key, false, true), Plan(key, true, true)); }
                var ai = b.Sim; if (ai == null || b.View == null) continue;
                ai.WeatherGust = pl.WeatherGust; ai.WeatherVeer = pl.WeatherVeer;   // the same gusts and veer the player's boat is under
                if (ai.Ctl.Tws != pl.Ctl.Tws) ai.SetControls(new ControlPatch { Tws = pl.Ctl.Tws });
                if (b.Crew != null)
                {   // the crew hikes out on the windward hull like a person at work; DirectCrew puts the weight where the model says
                    int side = ai.St.TackSide;
                    b.Crew.SetStance(CatamaranCrewStance.Hiking, side);
                    if (b.T > b.NextTrim)
                    {   // the crew trims: the main and the jib are eased and hardened a few degrees, now and then
                        b.NextTrim = b.T + 1.5 + b.Rng.NextDouble() * 3.5;
                        ai.SetControls(new ControlPatch { MainSheet = b.Main0 + (b.Rng.NextDouble() * 2 - 1) * 5, JibSheet = b.Jib0 + (b.Rng.NextDouble() * 2 - 1) * 4 });
                        b.ForeTarget = (b.Rng.NextDouble() * 2 - 1) * 0.2;
                    }
                    b.Fore += (b.ForeTarget - b.Fore) * (1 - System.Math.Exp(-H / 1.2)); b.Lat += (b.LatTarget - b.Lat) * (1 - System.Math.Exp(-H / 0.9));
                    b.Crew.SetNormalizedPosition(ai.Ctl.CrewX + b.Fore, side * b.Lat, 0.0);
                    b.Crew.Step(ai.Boat, side, default, H);
                    ai.DirectCrew = b.Crew.ToDirectCrewInput(ai.Boat);
                }
                ai.Step(H);
                b.T += H;
                // speed. The chase: a boat cruises ahead of you a while (AiKt with a slow swell and a quicker gust-and-lull), then eases off
                // until you have sailed past it and it sits well behind you, then sails ~1 kt quicker than you and comes back past to its slot
                double gap = b.S - _line.Progress, slot = Fleet[_fleet.IndexOf(b)].ahead;
                double swell = 0.6 * System.Math.Sin(b.T * 2 * System.Math.PI / 17 + b.Phase) + 0.4 * System.Math.Sin(b.T * 2 * System.Math.PI / 6.3 + 2 * b.Phase);
                if (b.Mode == 0 && b.T > b.ModeUntil) { b.Mode = 1; b.Back = -(14 + b.Rng.NextDouble() * 18); }
                else if (b.Mode == 1 && gap < b.Back) { b.Mode = 2; b.Ahead = slot + 4 + b.Rng.NextDouble() * 14; b.NextFly = System.Math.Min(b.NextFly, b.T + 2 + b.Rng.NextDouble() * 4); }
                else if (b.Mode == 2 && gap > b.Ahead) { b.Mode = 0; b.ModeUntil = b.T + 12 + b.Rng.NextDouble() * 25; }
                double want = b.Mode == 1 ? CaptureKt - 1.2 + 0.3 * swell          // dropping back ~1.2 kt slower
                            : b.Mode == 2 ? CaptureKt + 1.0 + 0.25 * swell         // coming past ~1 kt quicker
                            : AiKt + AiSwing * swell;
                if (b.Mode == 0 && gap > slot + 12) want -= System.Math.Min(1, (gap - slot - 12) / 6) * (want - (CaptureKt - 0.6));   // nobody runs away
                if (b.Mode == 0 && gap < 2) want += System.Math.Min(1, (2 - gap) / 6) * (CaptureKt + 0.4 - want);
                // a flown hull is a puff: she quickens while it lasts
                double heel = Fly(b, H);
                want += 0.7 * heel / (12 * SimMath.D2R);
                b.KtCmd += (want - b.KtCmd) * (1 - System.Math.Exp(-H / 3.5));   // speed changes like a boat's: over seconds
                double kt = b.KtCmd;
                b.Kt = kt; b.S += kt * SimMath.KT * H;
                if (b.T > b.NextChange)
                {   // every so often: pick a new line a few metres off the lane, shift the crew's weight a little, then settle again
                    b.NextChange = b.T + 6 + b.Rng.NextDouble() * 9;
                    b.OffTarget = (b.Rng.NextDouble() * 2 - 1) * 3.0;
                    b.ForeTarget = (b.Rng.NextDouble() * 2 - 1) * 0.12; if (b.FlyT < 0) b.LatTarget = 0.74 + b.Rng.NextDouble() * 0.2;
                }
                const double W = 0.55;   // the lane drift is a damped spring toward the target, so a course change is a slow, smooth sweep
                b.OffV += (W * W * (b.OffTarget - b.Off) - 2 * W * b.OffV) * H; b.Off += b.OffV * H;
                double sc = System.Math.Min(b.S, b.Line.Length);
                b.Line.PointAt(sc, out double x, out double z);
                var st = ai.St;
                double lp = b.Line.PsiAt(sc);
                x += System.Math.Sin(lp) * b.Off; z += System.Math.Cos(lp) * b.Off;   // off the lane, perpendicular to it
                st.Px = x; st.Pz = z; st.U = b.Kt * SimMath.KT;
                double psiNew = lp - b.OffV / (b.Kt * SimMath.KT) + 0.022 * System.Math.Sin(b.T * 0.8 + b.Phase) + 0.008 * System.Math.Sin(b.T * 2.3 + b.Phase);   // a helmsman's small corrections
                st.Psi = st.PsiTarget = psiNew;
                ai.Out.Px = x; ai.Out.Pz = z; ai.Out.Heading = psiNew;
                if (heel > 1e-4)
                {   // heel about the lee hull: the boat rolls to leeward (heel to leeward is -Roll * TackSide), the lee hull stays where it floats and
                    // the windward one lifts clear; the lee bow presses down a touch
                    double half = 0.5 * HullSpacing(ai);
                    ai.Out.Roll += -heel * ai.St.TackSide;
                    ai.Out.Ride += half * System.Math.Sin(heel);
                    ai.Out.Pitch += -0.12 * heel;
                }   // the pose the views read: no second full sim step to refresh it (that doubled each AI boat's cost)
                // the tiller: follows the course change (a turn to the lane asks for helm) with the small continuous corrections of a hand on it
                b.Rud += ((-b.OffV * 40 + 2.2 * System.Math.Sin(b.T * 1.7 + b.Phase) + 1.1 * System.Math.Sin(b.T * 4.1)) - b.Rud) * (1 - System.Math.Exp(-H / 0.25));
                ai.Out.RudderDeg = b.Rud;
                b.View.Push(ai.Out);
            }
        }

        // Hobie 16 hull centres are ~2.1 m apart (2.41 m beam); other classes from their own hull model when it has one
        static double HullSpacing(FoilSim ai) => 2.1;

        /// <summary>The puff envelope: heel (rad) the boat flies at now. Every 14-32 s (sooner while she is coming past) the windward hull
        /// lifts over 1.4-2.6 s to 7-15 deg, flies 3-9 s with the small pumping wobble of a crew holding it there, then settles over 1.6-3 s.</summary>
        static double Fly(AiBoat b, double h)
        {
            if (b.FlyT < 0)
            {
                if (b.T < b.NextFly) return 0;
                b.FlyT = 0; b.FlyRise = 1.4 + b.Rng.NextDouble() * 1.2; b.FlyHold = 3 + b.Rng.NextDouble() * 6; b.FlyFall = 1.6 + b.Rng.NextDouble() * 1.4;
                b.FlyAng = (7 + b.Rng.NextDouble() * 8) * SimMath.D2R;
                b.BalAng = b.BalGoal = b.FlyAng; b.BalV = 0; b.BalNext = 0.4;
                b.LatTarget = 1.0;   // the crew go right out on the trapeze / rail to hold her
            }
            b.FlyT += h;
            double t = b.FlyT, e;
            if (t < b.FlyRise) e = Smooth(t / b.FlyRise);
            else if (t < b.FlyRise + b.FlyHold) e = 1;
            else if (t < b.FlyRise + b.FlyHold + b.FlyFall) e = 1 - Smooth((t - b.FlyRise - b.FlyHold) / b.FlyFall);
            else
            {
                b.FlyT = -1; b.LatTarget = 0.8;
                b.NextFly = b.T + (b.Mode == 2 ? 8 : 14) + b.Rng.NextDouble() * 18;
                return 0;
            }
            // holding a hull is a balancing act: every 0.5-1.6 s the crew's sheet and weight nudge the heel a little up or down (a step of
            // 0.6-2.4 deg, kept within +/-4 deg of the angle she settled at and inside 5-18 deg), and she follows each nudge slowly, a damped
            // spring with ~0.9 s of lag, so it drifts back and forth instead of snapping
            if (t > b.BalNext)
            {
                b.BalNext = t + 0.5 + b.Rng.NextDouble() * 1.1;
                double step = (0.6 + b.Rng.NextDouble() * 1.8) * SimMath.D2R * (b.Rng.NextDouble() < 0.5 ? -1 : 1);
                if (System.Math.Abs(b.BalGoal + step - b.FlyAng) > 4 * SimMath.D2R) step = -step;   // too far off: the crew corrects back
                b.BalGoal = System.Math.Max(5 * SimMath.D2R, System.Math.Min(18 * SimMath.D2R, b.BalGoal + step));
            }
            const double Wb = 2.2;   // rad/s: about 0.9 s to follow a nudge
            b.BalV += (Wb * Wb * (b.BalGoal - b.BalAng) - 2 * 0.85 * Wb * b.BalV) * h; b.BalAng += b.BalV * h;
            // plus a faint chop flutter from the waves under the lee hull
            return b.BalAng * e * (1 + 0.025 * System.Math.Sin(t * 3.9 + 2 * b.Phase));
        }
        static double Smooth(double x) { x = System.Math.Max(0, System.Math.Min(1, x)); return x * x * (3 - 2 * x); }

        void AiMenuGui()
        {
            if (!Running || Time.unscaledTime > _menuUntil) return;
            EnsureAiMenu();
            float w = 260f, h = 26f * (_aiNames.Length + 1) + 8f, x = 16f, y = 16f;
            GUI.Box(new Rect(x, y, w, h), "AI fleet beside you (B: next)");
            for (int i = 0; i < _aiNames.Length; i++)
                if (GUI.Button(new Rect(x + 6f, y + 26f * (i + 1), w - 12f, 24f), (i == _aiPick ? "> " : "   ") + _aiNames[i])) SetAiPick(i);
        }

        bool _fpv; CameraRig _rig; CameraRig.Preset _rigBefore;

        /// <summary>C during a run: the game's first-person helm camera takes the lens (CameraRig keeps running under the drone anyway), C again or any
        /// shot key puts the drone move back and the rig on the preset it had.</summary>
        void SetFpv(bool on)
        {
            if (on == _fpv) return;
            if (on)
            {
                _rig = FindFirstObjectByType<CameraRig>(); if (_rig == null) { Toast("No game camera to switch to"); return; }
                _rigBefore = _rig.Current; _rig.enabled = true; _rig.Choose(CameraRig.Preset.Fpv);
                _fpv = true; Toast("First person. C: back to the drone move");
            }
            else
            {
                _fpv = false;
                if (_rig != null) _rig.Choose(_rigBefore == CameraRig.Preset.Fpv ? CameraRig.Preset.Follow : _rigBefore);
                if (_cam != null && _fovSaved) _cam.fieldOfView = _fov0;
            }
        }

        void Begin()
        {
            if (FoilLabLaunch.Lake != "sandiego" || !FoilLabLaunch.InGame || FoilLabLaunch.TestMode) { Toast("Skyline run: start sailing in San Diego first"); return; }
            var runner = FindFirstObjectByType<SimRunner>();
            var gf = GeoFrame.For("sandiego");
            if (runner == null || runner.Sim == null || gf == null) { Toast("Skyline run: no boat in the scene yet"); return; }
            if (Running) Stop(false);
            _runner = runner; _helm = FindFirstObjectByType<ManualHelm>();

            var f = gf.Value; int n = LineLat.Length;
            var xs = new double[n]; var zs = new double[n]; _lx = xs; _lz = zs;
            for (int i = 0; i < n; i++) { var w = f.ToWeb(LineLat[i], LineLon[i]); xs[i] = w.x; zs[i] = w.y; }
            _line = new PolylineFollow(xs, zs);
            _x0 = xs[0]; _z0 = zs[0]; _psi0 = _line.PsiAt(0);
            Vector3 a = SimToUnity.Point(xs[0], 0, zs[0]), b = SimToUnity.Point(xs[n - 1], 0, zs[n - 1]);
            _t = (b - a).normalized;
            _n = new Vector3(-_t.z, 0f, _t.x);
            var city = f.ToWeb(DowntownLat, DowntownLon);
            if (Vector3.Dot(_n, SimToUnity.Point(city.x, 0, city.y) - (a + b) * 0.5f) < 0f) _n = -_n;
            float k = Mathf.Clamp((float)runner.Sim.Boat.Hull.Length / 5.3f, 1f, 3f), far = 0f;
            foreach (var s in Shots) foreach (var key in s.Keys) far = Mathf.Max(far, key.Off * k * MaxDist);
            _cullPoint = a - _n * (far + CullBehind);

            Running = true; _began = Time.unscaledTime; _sweeps = 0; _cullOn = true; _tws0 = double.NaN;
            for (int i = 0; i < _adj.Length; i++) _adj[i] = Adjust.None;
            if (_helm != null) { _manual0 = _helm.Manual; _helm.Manual = true; }
            _uiHidden0 = UiHidden; UiHidden = true;
            _runner.Stepped += OnStep; _menuUntil = Time.unscaledTime + 6f;
            if (_runner.Settings != null) _runner.Settings.controls.Tws = CaptureTws;   // a run starts at San Diego's 15 kt breeze; later moves keep whatever you set
            _runner.Sim.SetControls(new ControlPatch { Tws = CaptureTws });
            Place();
            PropInstancer.Hide = Behind;
            int hid = Sweep();
            Toast($"Skyline run: {Shots[_shot].Name}. N: next move, I: again, C: first person, B: AI boat, K: stop. Scroll: zoom, left-drag: pan. {hid} objects behind the camera switched off");
        }

        // the boat at the top of the line, on starboard tack, already moving; the drone move from its start
        void Place()
        {
            _line.Restart(); _lastPsi = double.NaN; _yaw = 0;
            Placing = true;
            double tws = _runner.Sim.Ctl.Tws, amp = _runner.Waves != null ? _runner.Waves.AmpScale : 1; var mode = _runner.Waves != null ? _runner.Waves.Mode : WaveMode.Calm;
            try { _runner.BuildAt(_runner.Sim.Boat.Id, _x0, _z0, _psi0, StartSpeed, 1); } finally { Placing = false; }
            // the rebuilt sim and sea start from the settings asset: put back the wind and sea the player has dialled in
            _runner.Sim.SetControls(new ControlPatch { Tws = tws });
            if (_runner.Waves != null) { _runner.Waves.SetAmpScale(amp); _runner.Waves.SetMode(mode); }
            _runner.GetInterpolatedPose(out var bp, out _);
            _aimY = bp.y; _aimYV = 0f; _swell = 0f; _swellV = 0f; _shotRun = 0f; _kt = (float)(StartSpeed / SimMath.KT);
            StartShot();
            SpawnAi();
        }

        void OnStep(SimOutput o)
        {
            if (!Running || _line == null) return;
            StepAi();
            const double H = 1.0 / FoilSim.Hz;
            double want = _line.Update(o.Px, o.Pz, Lookahead);
            double err = PolylineFollow.Wrap(want - o.Heading) * SimMath.R2D;
            double rate = double.IsNaN(_lastPsi) ? 0 : PolylineFollow.Wrap(o.Heading - _lastPsi) / H * SimMath.R2D;
            _lastPsi = o.Heading;
            _yaw += (rate - _yaw) * (H / 0.15);   // the waves' yaw wobble stays out of the tiller
            // ManualHelm moves the tiller at a rate: + is to port, which is + psi. The yaw-rate term makes that a steady, damped turn.
            double steer = Kp * err - Kd * _yaw;
            ManualHelm.ScriptedSteer = (float)(steer < -1 ? -1 : steer > 1 ? 1 : steer);
            ManualHelm.ScriptedPower = 0.85f;
            if (o.Capsized || _line.Progress >= _line.Length - 2 || System.Math.Abs(_line.CrossTrack) > 200) _restart = true;
        }

        // ------------------------------------------------------------------------------------------------ the map behind the camera
        // wholly on the far side of the cull line from the city
        bool Behind(Bounds b)
        {
            var e = b.extents;
            return Vector3.Dot(_n, b.center - _cullPoint) + Mathf.Abs(_n.x) * e.x + Mathf.Abs(_n.z) * e.z < 0f;
        }

        int Sweep()
        {
            _sweeps++;
            int before = _hidden.Count;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (r.forceRenderingOff || !Behind(r.bounds)) continue;
                r.forceRenderingOff = true; _hidden.Add(r);
            }
            Debug.Log($"[FoilLab] SkylineCapture: {_hidden.Count - before} renderers behind the camera switched off ({_hidden.Count} in all)");
            return _hidden.Count;
        }

        void Uncull()
        {
            _cullOn = false;
            PropInstancer.Hide = null;
            foreach (var r in _hidden) if (r != null) r.forceRenderingOff = false;
            _hidden.Clear();
        }

        void Stop(bool toast)
        {
            SetFpv(false); RemoveAi();
            Running = false;
            if (_runner != null) _runner.Stepped -= OnStep;
            ManualHelm.ScriptedSteer = ManualHelm.ScriptedPower = float.NaN;
            if (_helm != null) _helm.Manual = _manual0;
            Uncull();
            LensDropletsController.ForceView = false;
            if (!double.IsNaN(_tws0) && _runner != null && _runner.Settings != null) _runner.Settings.controls.Tws = _tws0;
            _tws0 = double.NaN;
            if (_cam != null && _fovSaved) _cam.fieldOfView = _fov0;
            _fovSaved = false; _restart = false;
            UiHidden = _uiHidden0;
            if (toast) Toast("Skyline run off: you have the helm");
        }

        // SailingSim.UI's hide-all-UI switch, reached by name
        static System.Reflection.FieldInfo _uiField; static bool _uiLooked;
        static bool UiHidden
        {
            get { var f = UiField(); return f != null && (bool)f.GetValue(null); }
            set { UiField()?.SetValue(null, value); }
        }
        static System.Reflection.FieldInfo UiField()
        {
            if (_uiLooked) return _uiField;
            _uiLooked = true;
            _uiField = System.Type.GetType("SailingSim.UI.UiVisibility, SailingSim.UI")?.GetField("Hidden");
            return _uiField;
        }

        void Toast(string s) { _toast = s; _toastUntil = Time.unscaledTime + 4f; Debug.Log("[FoilLab] " + s); }

        void OnGUI()
        {
            AiMenuGui();
            if (string.IsNullOrEmpty(_toast) || Time.unscaledTime > _toastUntil) return;
            if (_guiStyle == null) _guiStyle = new GUIStyle(GUI.skin.box) { fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            GUI.Box(new Rect(Screen.width * 0.5f - 400f, 80f, 800f, 30f), _toast, _guiStyle);
        }
    }
}
