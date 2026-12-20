// R2akRace.cs — r2ak.js's Race to Alaska level (?lake=r2ak): Port Townsend → Victoria → Seymour Narrows → Bella Bella → Ketchikan,
// compressed into one channel (areas.js AREAS.r2ak.race.gates; keep in sync). R2akCourse is the timing (sailing through the start
// gate (re)starts the clock, the other gates count only in order; best time in PlayerPrefs as the web's localStorage); R2akRace draws
// the pylons, banners and the beam over the next gate, shows the HUD line and toasts, and starts the boat 120 m short of the start.
// Frames: gates in the web frame (world m, x 0.7 already applied); Unity world is z = -z. The Unity port has no terrain slide (shift 0).
// The venue harbours (VenueCatalog) reuse it for their buoy routes: same gates and timing, F6 cycles the routes, best per route.
// Visual + timing only: no physics.
using System;
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    public sealed class R2akCourse
    {
        public const double Half = 46, Pole = 9;   // gate half-width (world m; passing within Half + 12 of the centre counts), pylon height
        public struct Gate { public double X, Z, AcrossX, AcrossZ; public string Name, Kind; }

        // areas.js AREAS.r2ak.race.gates (geo m, +x north / +z east; x WORLD_SCALE here)
        public static readonly (double x, double z, string name, string kind)[] Gates =
        {
            (-2100, 1900, "Port Townsend", "start"), (-900, 300, "Victoria", "stage"), (700, -500, "Seymour Narrows", "waypoint"),
            (1300, -2100, "Bella Bella", "waypoint"), (2250, -2250, "Ketchikan", "finish"),
        };

        public readonly Gate[] G;
        public int Next { get; private set; }
        public double T0 = double.NaN, Done = double.NaN, Best = double.NaN;
        public readonly List<double> Splits = new List<double>();
        bool _inStart;

        /// <summary>HUD / toast prefix ("R2AK", or a venue route's name).</summary>
        public readonly string Title = "R2AK";

        public R2akCourse(double worldScale = TerrainQueries.S) : this(Scaled(worldScale), "R2AK") { }

        static Gate[] Scaled(double worldScale)
        {
            var g = new Gate[Gates.Length];
            for (int i = 0; i < g.Length; i++) g[i] = new Gate { X = Gates[i].x * worldScale, Z = Gates[i].z * worldScale, Name = Gates[i].name, Kind = Gates[i].kind };
            return g;
        }

        /// <summary>Any gate course (web frame, world m): the venue routes (VenueCatalog.Gates).</summary>
        public R2akCourse(Gate[] gates, string title)
        {
            if (gates == null || gates.Length < 2) throw new ArgumentException("a course needs a start and a finish");
            Title = title; G = (Gate[])gates.Clone();
            for (int i = 0; i < G.Length; i++)   // across = perpendicular to the mean of the legs in and out
            {
                Dir(G[Math.Max(i - 1, 0)], G[Math.Max(i, 1)], out double ax, out double az);
                Dir(G[Math.Min(i, G.Length - 2)], G[Math.Min(i + 1, G.Length - 1)], out double bx, out double bz);
                double fx = ax + bx, fz = az + bz, l = Math.Sqrt(fx * fx + fz * fz);
                if (l < 1e-6) { fx = ax; fz = az; l = 1; }   // a windward-leeward rounding: the legs in and out cancel, square to the leg in
                fx /= l; fz /= l;
                G[i].AcrossX = -fz; G[i].AcrossZ = fx;
            }
        }

        static void Dir(Gate a, Gate b, out double x, out double z) { x = b.X - a.X; z = b.Z - a.Z; double l = Math.Sqrt(x * x + z * z); if (l == 0) l = 1; x /= l; z /= l; }
        bool Pass(Gate g, double x, double z) => Math.Sqrt((x - g.X) * (x - g.X) + (z - g.Z) * (z - g.Z)) < Half + 12;

        public static string Fmt(double s) { s = Math.Max(0, s); int m = (int)Math.Floor(s / 60); return $"{m}:{(int)Math.Floor(s % 60):00}"; }

        /// <summary>start pose: 120 m short of the start gate, on the first leg's line (web frame)</summary>
        public void StartPose(out double px, out double pz) { Dir(G[0], G[1], out double dx, out double dz); px = G[0].X - dx * 120; pz = G[0].Z - dz * 120; }

        /// <summary>One step with the boat at (x, z) (web frame) at race time t. Returns a toast or null; pb: a new best at the finish.</summary>
        public string Update(double x, double z, double t, out bool pb)
        {
            pb = false;
            bool atStart = Pass(G[0], x, z), gun = atStart && !_inStart;
            _inStart = atStart;
            if (gun) { T0 = t; Done = double.NaN; Splits.Clear(); Next = 1; return $"{Title} — go! {G.Length - 1} gates to {G[G.Length - 1].Name}."; }
            if (Next <= 0 || Next >= G.Length || !Pass(G[Next], x, z)) return null;
            var g = G[Next]; double el = t - T0;
            Splits.Add(el);
            if (g.Kind == "finish")
            {
                Done = el; pb = !(Best <= el);
                if (pb) Best = el;
                Next = G.Length;
                if (Title != "R2AK") return pb ? $"{g.Name}! {Fmt(el)} — new best." : $"{g.Name} in {Fmt(el)}. Best {Fmt(Best)}.";
                return pb ? $"{g.Name}! {Fmt(el)} — the $10,000 is yours (new best)." : $"{g.Name} in {Fmt(el)} — steak knives. Best {Fmt(Best)}.";
            }
            Next++;
            return $"{g.Name} · {Fmt(el)}";
        }

        public string Hud(double x, double z, double t)
        {
            if (Next == 0) return $"{Title} · sail through the start at {G[0].Name}" + (double.IsNaN(Best) ? "" : $" · best {Fmt(Best)}");
            if (Next >= G.Length) return $"{Title} · finished {Fmt(Done)} · back through the start to race again";
            var g = G[Next]; double d = Math.Sqrt((x - g.X) * (x - g.X) + (z - g.Z) * (z - g.Z)) / 1000;
            return $"{Title} · {Next}/{G.Length - 1} {g.Name} · {d:0.00} km · {Fmt(t - T0)}";
        }
    }

    /// <summary>Also the venue races (VenueCatalog routes): the same gates, HUD and timing on a harbour's buoy course. F6 cycles the venue's routes.</summary>
    public sealed class R2akRace : MonoBehaviour
    {
        string BestKey => _venue == null ? "foillab.r2ak.best" : $"foillab.{_venue.Id}.route{_route}.best";
        VenueDef _venue; int _route;
        static readonly Color Orange = new Color(1f, 0.416f, 0.071f), Done = new Color(0.49f, 0.54f, 0.58f);
        SimRunner _runner; FoilLabPanel _panel;
        R2akCourse _c; double _clock; string _hud = "";
        readonly List<Renderer[]> _poles = new List<Renderer[]>(); readonly List<GameObject> _beams = new List<GameObject>(); readonly List<Transform> _banners = new List<Transform>();
        Material _poleMat, _hotMat, _doneMat, _beamMat; int _shownNext = -1; GUIStyle _style;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { SceneManager.sceneLoaded -= OnLoaded; SceneManager.sceneLoaded += OnLoaded; }

        static void OnLoaded(Scene s, LoadSceneMode m)
        {
            if (FoilLabLaunch.Game == "fantasy" || (FoilLabLaunch.Lake != "r2ak" && VenueCatalog.Find(FoilLabLaunch.Lake) == null)) return;
            var runner = FindFirstObjectByType<SimRunner>();
            if (runner == null || FindFirstObjectByType<R2akRace>() != null) return;
            var go = new GameObject(FoilLabLaunch.Lake == "r2ak" ? "r2ak" : "venue race"); SceneManager.MoveGameObjectToScene(go, s);
            var race = go.AddComponent<R2akRace>(); race._runner = runner; race._venue = VenueCatalog.Find(FoilLabLaunch.Lake);
            if (race._venue != null) race._route = Mathf.Clamp(PlayerPrefs.GetInt($"foillab.{race._venue.Id}.route", 0), 0, race._venue.Routes.Length - 1);
        }

        R2akCourse MakeCourse()
        {
            if (_venue == null) return new R2akCourse();
            var r = _venue.Routes[_route];
            return new R2akCourse(VenueCatalog.Gates(_venue, r), r.Name);
        }

        void LateUpdate()   // banners turn to the camera (yaw only), so they never read mirrored from the far side of a gate
        {
            var cam = Camera.main; if (cam == null) return;
            foreach (var b in _banners)
            {
                if (b == null) continue; var d = b.position - cam.transform.position; d.y = 0;
                if (d.sqrMagnitude > 1e-4f) b.rotation = Quaternion.LookRotation(d, Vector3.up);
            }
        }

        void Update()
        {
            if (_venue == null || _venue.Routes.Length < 2 || UnityEngine.InputSystem.Keyboard.current == null || !UnityEngine.InputSystem.Keyboard.current.f6Key.wasPressedThisFrame) return;
            _route = (_route + 1) % _venue.Routes.Length;
            PlayerPrefs.SetInt($"foillab.{_venue.Id}.route", _route); PlayerPrefs.Save();
            Restart();
            GameToast.Show(_panel, $"{_venue.Name}: {_venue.Routes[_route].Name} (F6: next route)");
        }

        /// <summary>Course and clock from scratch on the same route, boat on the start pose (the pause menu's in-place Restart; also F6).</summary>
        public void Restart()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            _poles.Clear(); _beams.Clear(); _banners.Clear(); _shownNext = -1; _clock = 0; _hud = "";
            if (_runner != null) _runner.Stepped -= OnStep;
            Start();
        }

        void Start()
        {
            _c = MakeCourse();
            float best = PlayerPrefs.GetFloat(BestKey, float.NaN); if (!float.IsNaN(best)) _c.Best = best;
            _panel = FindFirstObjectByType<FoilLabPanel>();
            BuildGates();
            if (_runner != null && _runner.Sim != null)
            {
                _c.StartPose(out double px, out double pz);
                _runner.ResetInPlace(new ResetOptions { Controls = ControlPatch.From(_runner.Sim.Ctl), U0 = 0.8, Px = px, Pz = pz, TackSide = 1 });
                _runner.Stepped += OnStep;
            }
        }

        void OnDestroy()
        {
            if (_runner != null) _runner.Stepped -= OnStep;
            foreach (var m in new[] { _poleMat, _hotMat, _doneMat, _beamMat }) if (m != null) Destroy(m);
        }

        static Material Lit(Color c, Color emission)
        {
            var sh = Shader.Find("FoilLab/BoatLit") ?? Shader.Find("Standard");
            var m = new Material(sh) { color = c };
            m.SetFloat("_Smoothness", 0.5f);
            if (emission.maxColorComponent > 0) m.SetColor("_EmissionColor", emission);
            return m;
        }

        void BuildGates()
        {
            foreach (var m in new[] { _poleMat, _hotMat, _doneMat, _beamMat }) if (m != null) Destroy(m);
            _poleMat = Lit(Orange, Color.black); _hotMat = Lit(Orange, new Color(1f, 0.353f, 0f) * 1.4f); _doneMat = Lit(Done, Color.black);
            var unlit = Shader.Find("FoilLab/UnlitAdditive") ?? Shader.Find("Unlit/Color");
            _beamMat = new Material(unlit) { color = new Color(1f, 0.63f, 0.25f, 0.22f) };
            _beamMat.SetFloat("_Surface", 1); _beamMat.SetFloat("_Blend", 2);   // URP Unlit: transparent, additive
            _beamMat.SetOverrideTag("RenderType", "Transparent"); _beamMat.renderQueue = 3000;
            _beamMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha); _beamMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            _beamMat.SetInt("_ZWrite", 0); _beamMat.SetInt("_Cull", 0); _beamMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            for (int i = 0; i < _c.G.Length; i++)
            {
                var g = _c.G[i];
                var root = new GameObject("gate " + g.Name); root.transform.SetParent(transform, false);
                root.transform.position = SimToUnity.Point(g.X, 0, g.Z);
                var across = SimToUnity.Point(g.AcrossX, 0, g.AcrossZ);
                root.transform.rotation = Quaternion.LookRotation(Vector3.Cross(across, Vector3.up), Vector3.up);   // local +x = across
                var rs = new List<Renderer>();
                foreach (float o in new[] { -(float)R2akCourse.Half, (float)R2akCourse.Half })
                {
                    var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(pole.GetComponent<Collider>());
                    pole.transform.SetParent(root.transform, false); pole.transform.localPosition = new Vector3(o, (float)R2akCourse.Pole / 2, 0);
                    pole.transform.localScale = new Vector3(1.05f, (float)R2akCourse.Pole / 2, 1.05f); rs.Add(pole.GetComponent<Renderer>());
                    var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(cap.GetComponent<Collider>());
                    cap.transform.SetParent(root.transform, false); cap.transform.localPosition = new Vector3(o, (float)R2akCourse.Pole + 0.4f, 0);
                    cap.transform.localScale = Vector3.one * 1.8f; rs.Add(cap.GetComponent<Renderer>());
                }
                _poles.Add(rs.ToArray());
                var label = new GameObject("banner"); label.transform.SetParent(root.transform, false);   // r2ak.js banner(): "STAGE 1 · VICTORIA"
                label.transform.localPosition = new Vector3(0, (float)R2akCourse.Pole - 1.6f, 0);
                var tm = label.AddComponent<TextMesh>(); _banners.Add(label.transform);
                string sub = g.Kind == "start" ? "START" : g.Kind == "stage" ? "STAGE 1" : g.Kind == "finish" ? "FINISH" : g.Kind == "waypoint" ? "WAYPOINT" : "GATE " + i;
                tm.text = $"{sub} · {g.Name.ToUpperInvariant()}"; tm.anchor = TextAnchor.MiddleCenter; tm.characterSize = 0.35f; tm.fontSize = 64; tm.color = Color.white;
                var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(beam.GetComponent<Collider>());
                beam.name = "beam"; beam.transform.SetParent(root.transform, false); beam.transform.localPosition = new Vector3(0, 70, 0); beam.transform.localScale = new Vector3(4.4f, 70, 4.4f);
                var br = beam.GetComponent<Renderer>(); br.sharedMaterial = _beamMat; br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _beams.Add(beam);
            }
            ShowNext();
        }

        void ShowNext()
        {
            if (_shownNext == _c.Next) return;
            _shownNext = _c.Next;
            for (int k = 0; k < _c.G.Length; k++)
            {
                var m = k < _c.Next ? _doneMat : k == _c.Next ? _hotMat : _poleMat;
                foreach (var r in _poles[k]) r.sharedMaterial = m;
                _beams[k].SetActive(k == _c.Next);
            }
        }

        bool _held;
        void OnStep(SimOutput o)
        {
            // Race vs AI owns the water: no clock, toasts or HUD line; afterwards the route starts clean (no teleport, the player sails on)
            if (AiRaceController.Busy) { _held = true; _hud = ""; return; }
            if (_held)
            {
                _held = false; _clock = 0; _shownNext = -1;
                _c = MakeCourse();
                float best = PlayerPrefs.GetFloat(BestKey, float.NaN); if (!float.IsNaN(best)) _c.Best = best;
            }
            _clock += 1.0 / FoilSim.Hz;
            var msg = _c.Update(o.Px, o.Pz, _clock, out bool pb);
            if (pb) { PlayerPrefs.SetFloat(BestKey, (float)_c.Best); PlayerPrefs.Save(); }
            if (msg != null) GameToast.Show(_panel, msg);
            _hud = _c.Hud(o.Px, o.Pz, _clock) + (_venue != null && _venue.Routes.Length > 1 ? " · F6 next route" : "");
            ShowNext();
        }

        void OnGUI()   // HUD line (top centre, out of the way of the controls)
        {
            if (SailingSim.UI.UiVisibility.Hidden) return;
            if (string.IsNullOrEmpty(_hud)) return;
            if (_style == null)
            {
                var bg = new Texture2D(1, 1); bg.SetPixel(0, 0, new Color(0.047f, 0.078f, 0.11f, 0.62f)); bg.Apply();
                _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 12, fontStyle = FontStyle.Bold, padding = new RectOffset(12, 12, 5, 5) };
                _style.normal.background = bg; _style.normal.textColor = Color.white;
            }
            var sz = _style.CalcSize(new GUIContent(_hud));
            GUI.Label(new Rect((Screen.width - sz.x) / 2, 8, sz.x, sz.y), _hud, _style);
        }
    }
}
