// AiRaceController.cs — "Race vs AI": a windward-leeward race (Match 1v1 or Fleet 1v3) against physics-driven boats of the player's class.
// All rules, timing and AI live in FoilLab.Sim (RaceDirector / AiSailorController, pure C#); this is the Unity shell: the setup window, the
// course marks, the AI boats' lightweight views (clones of the class model, see ClassBoatView.CreateAi) and countdown audio. The setup card,
// race HUD and results are SailingSim.UI.RaceUi (one overlay canvas). The AI boats step inside SimRunner.Stepped (the player's own 120 Hz
// tick), so nothing here adds a camera or a reflection probe.
using System;
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    public sealed class AiRaceController : MonoBehaviour
    {
        static AiRaceController _inst;

        /// <summary>Pause menu → RACE VS AI: opens the setup window (creates the controller on first use).</summary>
        public static void ShowSetup()
        {
            if (_inst == null) { var go = new GameObject("AiRace"); _inst = go.AddComponent<AiRaceController>(); }
            _inst.OpenSetup();
        }

        /// <summary>A race is set up or running: the venue gate time trial (R2akRace) holds its clock, toasts and HUD line meanwhile.</summary>
        public static bool Busy => _inst != null && (_inst._running || _inst._ui == Ui.Setup);

        enum Ui { None, Setup }
        Ui _ui; float _prevScale = 1;
        int _format, _skill = 1, _laps = 1, _preIdx = 1;   // setup picks: 0 Match / 1 Fleet; Club / Pro / GP; laps 1..2; 30 s / 60 s
        static readonly string[] Formats = { "Match race  1 v 1", "Fleet race  1 v 3" }, Skills = { "Club", "Pro", "Grand Prix" }, LapNames = { "1 lap", "2 laps" }, PreNames = { "30 s", "60 s" };
        static readonly Color[] Accents = { new Color(0.95f, 0.22f, 0.20f), new Color(0.15f, 0.70f, 0.95f), new Color(0.98f, 0.82f, 0.15f) };

        // ---- race
        SimRunner _runner; ClassBoatView _view; FoilLabPanel _panel; RaceDirector _dir; RaceCourse _course; bool _running;
        readonly List<ClassBoatView.AiInstance> _views = new List<ClassBoatView.AiInstance>();
        readonly List<Proxy> _proxies = new List<Proxy>();
        GameObject _marks; Material _markMat, _yelMat;
        SailingSim.UI.RaceUi _ui2;
        SailingSim.UI.RaceUi Ui2 { get { if (_ui2 == null) _ui2 = SailingSim.UI.RaceUi.Create(transform); return _ui2; } }
        AudioSource _audio; AudioClip _beep, _gun;

        // ---- HUD (strings rebuilt only when a shown number changes)
        string _l1 = "", _l2 = "", _warn = "";
        int _hPlace = -1, _hSec = int.MinValue, _hDist = -1, _hBrg = int.MinValue, _hGap = int.MinValue, _hStage = -2, _hCount = -1; bool _hOcs, _hOver;
        float _hBear = float.NaN; string[] _results = Array.Empty<string>(); bool _showResults;

        void OnDestroy() { Teardown(); if (_inst == this) _inst = null; if (_beep != null) Destroy(_beep); if (_gun != null) Destroy(_gun); }

        // ================================================================== setup / start / stop
        const string Pref = "foillab.race.";
        void OpenSetup()
        {
            if (_ui == Ui.Setup) return;
            _format = Mathf.Clamp(PlayerPrefs.GetInt(Pref + "format", _format), 0, Formats.Length - 1); _skill = Mathf.Clamp(PlayerPrefs.GetInt(Pref + "skill", _skill), 0, Skills.Length - 1);
            _laps = Mathf.Clamp(PlayerPrefs.GetInt(Pref + "laps", _laps), 0, LapNames.Length - 1); _preIdx = Mathf.Clamp(PlayerPrefs.GetInt(Pref + "pre", _preIdx), 0, PreNames.Length - 1);
            _prevScale = Time.timeScale > 0 ? Time.timeScale : 1; Time.timeScale = 0; _ui = Ui.Setup;
            Ui2.HideResults();
            Ui2.ShowSetup("Race vs AI", new[] { "Format", "Difficulty", "Laps", "Pre-start" }, new[] { Formats, Skills, LapNames, PreNames },
                new[] { _format, _skill, _laps, _preIdx },
                pick =>
                {
                    _format = pick[0]; _skill = pick[1]; _laps = pick[2]; _preIdx = pick[3];
                    PlayerPrefs.SetInt(Pref + "format", _format); PlayerPrefs.SetInt(Pref + "skill", _skill); PlayerPrefs.SetInt(Pref + "laps", _laps); PlayerPrefs.SetInt(Pref + "pre", _preIdx); PlayerPrefs.Save();
                    Begin();
                },
                CloseSetup);
        }
        void CloseSetup() { if (_ui != Ui.Setup) return; _ui = Ui.None; Time.timeScale = _prevScale; if (_ui2 != null) _ui2.HideSetup(); }

        void Begin()
        {
            var runner = FindFirstObjectByType<SimRunner>();
            var panel = FindFirstObjectByType<FoilLabPanel>();
            if (runner == null || runner.Sim == null) { CloseSetup(); return; }
            var lit = Resources.Load<Material>("FoilLabRaceLit");
            var line = Resources.Load<Material>("FoilLabRaceLine");
            if (!SupportsShader(lit, "HDRP/Lit") || !SupportsShader(line, "HDRP/Unlit"))
            {
                const string message = "Race visuals are unavailable. Check the HDRP race materials.";
                Debug.LogError(message, this);
                GameToast.Show(panel, message);
                CloseSetup();
                return;
            }
            var sim = runner.Sim; string cls = sim.Boat.Id;
            var terrain = FindFirstObjectByType<TerrainView>(); var q = terrain != null ? terrain.Queries : null;
            var venue = VenueCatalog.Find(FoilLabLaunch.Lake);
            var hz = new List<RaceHazard>();
            if (venue != null && q != null) foreach (var h in VenueCatalog.Hazards(venue, q)) hz.Add(new RaceHazard { X = h.c.x, Z = h.c.y, R = h.r });
            var hazards = hz.ToArray();
            Func<double, double, double> clearance = (x, z) =>
            {
                double d = q != null ? q.DistanceToShore(x, z) : 1e6;
                for (int i = 0; i < hazards.Length; i++) { double dx = x - hazards[i].X, dz = z - hazards[i].Z; d = Math.Min(d, Math.Sqrt(dx * dx + dz * dz) - hazards[i].R); }
                return d;
            };
            Func<double, double, double> depth = q == null ? (Func<double, double, double>)null : (x, z) => { double h = q.HeightAt(x, z); return h < -0.01 ? -h : 50; };   // DEM water is clamped to 0: no bathymetry = assume deep

            var start = GeoFrame.StartFor(FoilLabLaunch.Lake);
            var spec = CourseSpec.Default(start?.x ?? sim.St.Px, start?.y ?? sim.St.Pz); spec.Laps = _laps + 1 > 2 ? 2 : _laps + 1;
            if (!RaceCourseBuilder.TryBuild(spec, clearance, depth, hazards, out var course))
            {
                GameToast.Show(panel, "No open water for a race course here — try a bigger venue.");
                CloseSetup(); return;
            }
            Teardown();
            _runner = runner;
            _view = FindFirstObjectByType<ClassBoatView>();
            _panel = panel;
            _course = course;
            _dir = new RaceDirector { Course = course, Clearance = clearance };
            int nAi = _format == 0 ? 1 : 3, total = nAi + 1;
            _dir.Add(new RaceBoat("You", 0, true, sim, course.Stages));
            var skill = (AiSkill)_skill; uint seed = (uint)(Environment.TickCount * 2654435761u) | 1u;
            var tune = _runner.Tuning;
            for (int i = 0; i < nAi; i++)
            {
                var b = RaceSetup.MakeAi(_dir, i + 1, total, cls, sim.Ctl, _runner.Waves, skill, seed + (uint)i * 7919u, sim.St.T, s =>
                {
                    if (tune != null) { tune.ApplyTo(s.Boat, _runner.Waves); s.SyncSmallCatConfig(); }
                });
                var color = Accents[i % Accents.Length];
                var inst = _view != null ? _view.CreateAi(cls, color) : null;
                if (inst != null) { inst.Bind(b.Sim); _views.Add(inst); _proxies.Add(null); }
                else { _views.Add(null); _proxies.Add(MakeProxy(b, color, i, lit)); }
            }
            RaceSetup.PlacePlayer(sim, course, 0, total);
            BuildMarks(course, lit, line);
            EnsureAudio();
            _dir.Begin(_preIdx == 0 ? 30 : 60);
            _running = true; _showResults = false; _hBear = float.NaN; _hPlace = _hSec = _hDist = _hBrg = _hGap = int.MinValue; _hStage = -2; _hCount = -1;
            _runner.Stepped += OnStep; _runner.Rebuilt += OnRebuilt;
            CloseSetup();
            Ui2.HideResults(); Ui2.ShowHud(() => Stop(true));
            GameToast.Show(_panel, $"Race vs AI — {Formats[_format].Replace("  ", " ")}, {Skills[_skill]}, {LapNames[_laps]}. Start in {(_preIdx == 0 ? 30 : 60)} s.");
        }

        void OnRebuilt() { Stop(false); }   // class / venue change or a respawn ends the race

        /// <summary>Back to free sailing (the AI boats and marks go; the player keeps sailing where they are).</summary>
        void Stop(bool toast)
        {
            Teardown();
            if (toast) GameToast.Show(_panel, "Back to free sail.");
        }

        void Teardown()
        {
            if (_runner != null) { _runner.Stepped -= OnStep; _runner.Rebuilt -= OnRebuilt; }
            _running = false; _dir = null; _showResults = false;
            if (_ui2 != null) { _ui2.HideHud(); _ui2.HideResults(); }
            if (_view != null) for (int i = 0; i < _views.Count; i++) _view.RemoveAi(_views[i]);
            _views.Clear();
            for (int i = 0; i < _proxies.Count; i++) if (_proxies[i] != null) Destroy(_proxies[i].Root);
            _proxies.Clear();
            if (_marks != null) Destroy(_marks); _marks = null;
            if (_markMat != null) Destroy(_markMat);
            if (_yelMat != null) Destroy(_yelMat);
            _markMat = _yelMat = null;
        }

        // ================================================================== per fixed step (the player's 120 Hz tick)
        void OnStep(SimOutput o)
        {
            var d = _dir; if (d == null) return;
            d.Tick(RaceDirector.H);
            int ai = 0;
            for (int i = 0; i < d.Count; i++)
            {
                var b = d.Boats[i]; if (b.IsPlayer) continue;
                var v = _views[ai]; if (v != null) v.Push(b.Sim.Out); else _proxies[ai].Push(b.Sim.Out);
                ai++;
            }
            while (d.TryEvent(out var e)) Handle(e);
        }

        void Handle(RaceDirector.Evt e)
        {
            switch (e.Kind)
            {
                case RaceEventKind.Cue: Beep(false); Ui2.ShowBig(e.Arg <= 10 ? e.Arg.ToString() : e.Arg + " s", 0.9f); break;
                case RaceEventKind.Gun: Beep(true); Ui2.ShowBig("GO!", 1.4f); break;
                case RaceEventKind.Ocs: if (_dir.Boats[e.Boat].IsPlayer) { GameToast.Show(_panel, "OCS — over the line early. Dip back below it and restart."); } break;
                case RaceEventKind.OcsCleared: if (_dir.Boats[e.Boat].IsPlayer) GameToast.Show(_panel, "Clear — you are back behind the line."); break;
                case RaceEventKind.Started: if (_dir.Boats[e.Boat].IsPlayer) GameToast.Show(_panel, "Started!"); break;
                case RaceEventKind.MarkTouched: if (_dir.Boats[e.Boat].IsPlayer) GameToast.Show(_panel, "Mark touched."); break;
                case RaceEventKind.Finished:
                    if (_dir.Boats[e.Boat].IsPlayer) { Beep(true); GameToast.Show(_panel, "Finished — " + Ordinal(_dir.Boats[e.Boat].Place) + "!"); }
                    break;
            }
            if (_dir.Phase == RacePhase.Finished && !_showResults) BuildResults();
        }

        // ================================================================== views
        void LateUpdate()
        {
            for (int i = 0; i < _proxies.Count; i++) _proxies[i]?.Pose();
            if (_running) RefreshHud();
        }

        sealed class Proxy
        {   // fallback for classes with no baked model (the Hobie 14): a hull and a sail from primitives, posed like the real thing
            public GameObject Root; public Transform Sail; FoilSim _sim; Vector3 _p0, _p1; Quaternion _r0 = Quaternion.identity, _r1 = Quaternion.identity; bool _have;
            public Proxy(FoilSim s) { _sim = s; }
            public void Push(in SimOutput o) { _p0 = _p1; _r0 = _r1; SimToUnity.BoatPose(o, out _p1, out _r1); if (!_have) { _p0 = _p1; _r0 = _r1; _have = true; } }
            public void Pose()
            {
                if (!_have || Root == null) return;
                float a = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
                Root.transform.SetPositionAndRotation(Vector3.LerpUnclamped(_p0, _p1, a), Quaternion.SlerpUnclamped(_r0, _r1, a));
                if (Sail != null) Sail.localRotation = Quaternion.Euler(0, (float)(-_sim.Out.MainAngle * 180 / Math.PI), 0);
            }
        }

        Proxy MakeProxy(RaceBoat b, Color c, int i, Material lit)
        {
            var p = new Proxy(b.Sim); float len = (float)b.Length;
            p.Root = new GameObject("AI proxy " + i);
            var hull = GameObject.CreatePrimitive(PrimitiveType.Capsule); Destroy(hull.GetComponent<Collider>());
            hull.transform.SetParent(p.Root.transform, false); hull.transform.localRotation = Quaternion.Euler(90, 0, 0);
            hull.transform.localScale = new Vector3(0.9f, len * 0.5f, 0.45f); hull.transform.localPosition = new Vector3(0, 0.1f, 0);
            var mast = new GameObject("mast"); mast.transform.SetParent(p.Root.transform, false); mast.transform.localPosition = new Vector3(0, 0.4f, len * 0.1f); p.Sail = mast.transform;
            var sail = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(sail.GetComponent<Collider>());
            sail.transform.SetParent(mast.transform, false); sail.transform.localScale = new Vector3(0.05f, len * 1.1f, len * 0.5f); sail.transform.localPosition = new Vector3(0, len * 0.55f, -len * 0.25f);
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", c);
            foreach (var renderer in new[] { hull.GetComponent<Renderer>(), sail.GetComponent<Renderer>() })
            {
                renderer.sharedMaterial = lit;
                renderer.SetPropertyBlock(tint);
            }
            return p;
        }

        // ================================================================== marks
        static bool SupportsShader(Material material, string shaderName)
            => material != null && material.shader != null && material.shader.name == shaderName && material.shader.isSupported;

        static Material MarkMaterial(Material template, Color color, Color emission)
        {
            var m = new Material(template);
            m.SetColor("_BaseColor", color);
            m.SetColor("_EmissiveColor", emission);
            m.SetFloat("_EmissiveExposureWeight", 0f);
            return m;
        }

        GameObject Buoy(Transform parent, string name, double x, double z, float h, float r, Material mat)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(g.GetComponent<Collider>()); g.name = name; g.transform.SetParent(parent, false);
            g.transform.position = SimToUnity.Point(x, h * 0.5f - 0.6f, z); g.transform.localScale = new Vector3(r * 2, h * 0.5f, r * 2);
            g.GetComponent<Renderer>().sharedMaterial = mat; g.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return g;
        }

        void BuildMarks(RaceCourse c, Material lit, Material line)
        {
            _marks = new GameObject("Race marks"); var t = _marks.transform;
            _markMat = MarkMaterial(lit, new Color(1f, 0.416f, 0.071f), new Color(1f, 0.35f, 0f) * 0.6f);
            _yelMat = MarkMaterial(lit, new Color(1f, 0.85f, 0.1f), new Color(1f, 0.8f, 0.1f) * 0.5f);
            Buoy(t, "committee", c.CommX, c.LineZ, 9, 0.9f, _markMat); Buoy(t, "pin", c.PinX, c.LineZ, 9, 0.9f, _markMat);
            Buoy(t, "windward", c.MarkX, c.MarkZ, 7, 2.2f, _yelMat); Buoy(t, "windward flag", c.MarkX, c.MarkZ, 16, 0.25f, _yelMat);
            Buoy(t, "gate L", c.GateX0, c.GateZ, 5, 1.6f, _markMat); Buoy(t, "gate R", c.GateX1, c.GateZ, 5, 1.6f, _markMat);
            var lr = new GameObject("start line").AddComponent<LineRenderer>(); lr.transform.SetParent(t, false);
            lr.positionCount = 2; lr.useWorldSpace = true; lr.widthMultiplier = 0.5f; lr.sharedMaterial = line; lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.SetPosition(0, SimToUnity.Point(c.CommX, 0.5, c.LineZ)); lr.SetPosition(1, SimToUnity.Point(c.PinX, 0.5, c.LineZ));
        }

        // ================================================================== audio
        void EnsureAudio()
        {
            if (_audio == null) { _audio = gameObject.AddComponent<AudioSource>(); _audio.spatialBlend = 0; _audio.playOnAwake = false; _audio.ignoreListenerPause = true; }
            if (_beep == null) _beep = Tone(880, 0.12f, 0.35f);
            if (_gun == null) _gun = Tone(440, 0.8f, 0.5f);
        }

        static AudioClip Tone(float hz, float sec, float vol)
        {
            int n = (int)(44100 * sec); var d = new float[n];
            for (int i = 0; i < n; i++) { float e = Mathf.Min(1, Mathf.Min(i / 400f, (n - i) / 2000f)); d[i] = Mathf.Sin(2 * Mathf.PI * hz * i / 44100f) * vol * e; }
            var c = AudioClip.Create("tone" + hz, n, 1, 44100, false); c.SetData(d, 0); return c;
        }

        void Beep(bool gun) { if (_audio != null) _audio.PlayOneShot(gun ? _gun : _beep); }

        // ================================================================== HUD
        static string Ordinal(int n) => n == 1 ? "1st" : n == 2 ? "2nd" : n == 3 ? "3rd" : n + "th";
        static string Clock(double t) { int s = (int)Math.Abs(t); return (t < 0 ? "-" : "") + (s / 60) + ":" + (s % 60).ToString("00"); }

        void RefreshHud()
        {
            var d = _dir; if (d == null || d.Player == null) return;
            var p = d.Player; var c = d.Course;
            int place = p.Place, sec = (int)Math.Floor(d.Clock), stage = p.NavStage;
            d.NextTarget(p, out double dist, out double rel, out int st);
            int dm = (int)dist, brg = (int)Math.Round(rel), gap = (int)Math.Round(p.GapSec);
            bool ocs = p.Start == StartStatus.Ocs, over = p.OverEarly && d.Clock < 0;
            float bear = p.Finished(c) ? float.NaN : (float)-rel;   // rel: + to port; the arrow wants + to starboard
            if (float.IsNaN(bear) != float.IsNaN(_hBear) || (!float.IsNaN(bear) && Mathf.Abs(Mathf.DeltaAngle(bear, _hBear)) > 1f)) { _hBear = bear; if (_ui2 != null) _ui2.SetHud(_l1, _l2, _hBear, _warn); }
            if (place == _hPlace && sec == _hSec && dm == _hDist && brg == _hBrg && gap == _hGap && st == _hStage && ocs == _hOcs && over == _hOver && d.Count == _hCount) return;
            _hPlace = place; _hSec = sec; _hDist = dm; _hBrg = brg; _hGap = gap; _hStage = st; _hOcs = ocs; _hOver = over; _hCount = d.Count;
            string lap = c.Laps > 1 && st >= 0 ? "  ·  lap " + Math.Min(c.Laps, st / 2 + 1) + "/" + c.Laps : "";
            string t = d.Clock < 0 ? "START " + Clock(-d.Clock) : p.Finished(c) ? "FINISHED " + Clock(p.FinishTime) : "RACE " + Clock(d.Clock);
            _l1 = Ordinal(place) + " / " + d.Count + "  ·  " + t + lap;
            string target = st < 0 ? (d.Clock < 0 ? "Start line" : "Start line") : st >= c.FinishStage ? "Finish line" : (st & 1) == 0 ? "Windward mark" : "Leeward gate";
            string side = Math.Abs(brg) < 3 ? "dead ahead" : Math.Abs(brg) + "° " + (brg < 0 ? "starboard" : "port");
            string gapS = place == 1 ? (d.Count > 1 ? "leading" : "") : "+" + gap + " s to leader";
            _l2 = p.Finished(c) ? "" : target + "  " + dm + " m  ·  " + side + (gapS.Length > 0 ? "  ·  " + gapS : "");
            _warn = ocs ? "OCS — dip back below the line, then restart" : over ? "OVER THE LINE — get back before the gun" : "";
            PushHud();
        }

        void BuildResults()
        {
            var d = _dir; var order = new RaceBoat[d.Count];
            for (int i = 0; i < d.Count; i++) order[Mathf.Clamp(d.Boats[i].Place - 1, 0, d.Count - 1)] = d.Boats[i];
            _results = new string[d.Count];
            for (int i = 0; i < d.Count; i++)
            {
                var b = order[i] ?? d.Boats[i];
                string tm = b.Finished(d.Course) ? Clock(b.FinishTime) : "DNF";
                _results[i] = Ordinal(i + 1) + "   " + (b.IsPlayer ? "You" : b.Name) + "   " + tm + (i > 0 && b.Finished(d.Course) && order[0] != null && order[0].Finished(d.Course) ? "   +" + (b.FinishTime - order[0].FinishTime).ToString("0.0") + " s" : "");
            }
            _showResults = true;
            int me = 0; for (int i = 0; i < d.Count; i++) if (d.Boats[i].IsPlayer) me = d.Boats[i].Place;
            string head = d.Player != null && d.Player.Finished(d.Course) ? (me == 1 ? "You won!" : "You finished " + Ordinal(me)) : "Race over";
            Ui2.ShowResults(head, _results, Begin, () => Stop(true), Record(d.Player != null && d.Player.Finished(d.Course), me, d.Player != null ? d.Player.FinishTime : 0));
        }

        // the player's record per venue, boat, format, difficulty and laps (PlayerPrefs): races, wins, best place, best time
        string Record(bool finished, int place, double time)
        {
            string k = $"{Pref}{FoilLabLaunch.Lake}.{FoilLabLaunch.Boat}.{_format}.{_skill}.{_laps}.";
            int races = PlayerPrefs.GetInt(k + "races", 0) + 1, wins = PlayerPrefs.GetInt(k + "wins", 0) + (finished && place == 1 ? 1 : 0);
            int bestPlace = PlayerPrefs.GetInt(k + "place", 0); float bestTime = PlayerPrefs.GetFloat(k + "time", 0);
            bool newBest = finished && (bestTime <= 0 || time < bestTime);
            if (finished && (bestPlace == 0 || place < bestPlace)) bestPlace = place;
            if (newBest) bestTime = (float)time;
            PlayerPrefs.SetInt(k + "races", races); PlayerPrefs.SetInt(k + "wins", wins); PlayerPrefs.SetInt(k + "place", bestPlace); PlayerPrefs.SetFloat(k + "time", bestTime); PlayerPrefs.Save();
            string s = $"{Skills[_skill]}, {LapNames[_laps]}: {wins} win{(wins == 1 ? "" : "s")} from {races}";
            if (bestTime > 0) s += newBest && races > 1 ? $"  ·  new best time {Clock(bestTime)}" : $"  ·  best {Clock(bestTime)}";
            return s;
        }

        void PushHud() { if (_ui2 != null) _ui2.SetHud(_l1, _l2, _hBear, _warn); }
    }
}
