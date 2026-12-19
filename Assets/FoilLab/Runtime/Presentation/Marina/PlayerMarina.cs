// PlayerMarina.cs — the walkable guest pier in San Diego (Tuna Harbor / the downtown Embarcadero, MarinaSite): dock, cleats, two boats
// moored in the neighbouring slips, mooring lines, stepping ashore, walking the pier and boarding another boat.
//
//   Aboard, in a slip under 3 kt:  F ties / unties a line (first person: the cleat under the crosshair; any view: the slip's next free
//                                  cleat), Shift+F casts off every line, J steps onto the dock when she's alongside.
//   Ashore (DockWalker):           WASD / mouse; E or F on a cleat ties or unties that slip's boat, on a boat boards her.
//   F8:                            put your boat 30 m off the open slip, heading in (testing; FOILLAB_MARINA_START=approach|moored at load).
//
// The lines and the dock edges are FoilSim.Moor (taut-only damped lines, fender boxes), so a tied boat rides the waves in the slip. Moored
// boats are their own Realism FoilSims on the shared sea, stepped on SimRunner.Stepped, drawn as untinted ClassBoatView AI copies. Boarding
// one rebuilds the player's SimRunner as that class at her pose (SimRunner.BuildAt) and leaves the old boat moored in her place, so the
// camera, HUD, input and telemetry follow the one runner as on any class swap. The dock is the Blender bake in StreamingAssets/marina
// (Tools/VenueBake/blender_sandiego_guest_pier.py) through glTFast, with primitive stand-ins until it is in; the colliders are built here.
using System;
using System.Collections.Generic;
using FoilLab.Sim;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    [DefaultExecutionOrder(72)]   // after the camera rig (50) and deck walk (60): picks from this frame's camera; ropes after the boat views (0)
    public sealed class PlayerMarina : MonoBehaviour
    {
        public static PlayerMarina Instance { get; private set; }

        const double H = 1.0 / FoilSim.Hz;
        const float SlowKt = 3f, ReachAboard = 6.5f, ReachAshore = 4.5f, TieReach = 8f, AlongsideGap = 2.2f;
        const float FenderOn = 160f, FenderOff = 260f, StepFar = 400f;   // was 2500 m: that held all of San Diego bay, so both moored boats ran the full sim (~3 ms) everywhere
        static readonly ProfilerMarker MkMoored = new ProfilerMarker("FoilLab.Marina.MooredStep"), MkUpdate = new ProfilerMarker("FoilLab.Marina.Update");
        static readonly (int slip, string cls)[] Residents = { (1, "corsairF27"), (2, "hobie16") };

        sealed class Boat
        {
            public string Id, Name, BoardPrompt;
            public FoilSim Sim; public ClassBoatView.AiInstance Ai; public GameObject Proxy, BoardGo;
            public int Slip = -1;
            public readonly DockCleat[] Cleats = new DockCleat[2];
            public readonly MooringRope[] Ropes = new MooringRope[2];
            public Vector3 P0, P1; public Quaternion R0 = Quaternion.identity, R1 = Quaternion.identity; public bool Have;
            public Transform Root => Ai != null && Ai.Go != null ? Ai.Go.transform : Proxy != null ? Proxy.transform : null;
        }

        SimRunner _runner; CameraRig _rig; ManualHelm _helm; ClassBoatView _view; Camera _cam; FoilLabPanel _panel; bool _panelLooked;
        MarinaSite _site; GameObject _root, _standIns, _playerBoardGo; DockWalker _walker;
        readonly List<Boat> _boats = new List<Boat>(4);
        readonly DockCleat[] _pCleats = new DockCleat[2];
        MooringRope[] _pRopes;
        readonly List<DockCleat> _cleats = new List<DockCleat>(8);
        readonly object _playerTag = new object();
        Material _timber, _metal, _hot, _ring, _rope, _rubber;
        GameObject _cleatTemplate;
        FoilSim _fenderedSim;
        bool _startDone;

        // shore leave bookkeeping
        CameraRig.Preset _rigBefore; bool _haveRigBefore;
        MonoBehaviour _offCrew, _offDeck;
        bool _sheetsHeld, _savedAutoTrim; double _savedMain, _savedJib;

        // picking / prompts
        readonly RaycastHit[] _hits = new RaycastHit[16];
        DockCleat _hover;
        enum Act { None, Tie, Untie, CastOff, Ashore, Board, BackAboard }
        Act _act1, _act2; DockCleat _actCleat; Boat _actBoat; FoilSim _actSim; object _actOwner;
        string _p1, _p2, _hint, _toast; float _toastUntil;
        readonly Dictionary<string, GUIContent> _gc = new Dictionary<string, GUIContent>();
        GUIStyle _promptStyle, _hintStyle; Texture2D _pill;

        static readonly string[] TieF = { "[F]  Tie Stern Line", "[F]  Tie Bow Line" }, UntieF = { "[F]  Untie Stern Line", "[F]  Untie Bow Line" };
        static readonly string[] TieE = { "[E]  Tie Stern Line", "[E]  Tie Bow Line" }, UntieE = { "[E]  Untie Stern Line", "[E]  Untie Bow Line" };
        static int L(DockCleat c) => c.Bow ? 1 : 0;
        const string HintAboard = "Marina:  F lines  ·  Shift+F cast off  ·  J step ashore  ·  F8 jump to the slips";
        const string HintAshore = "WASD walk  ·  Shift hurry  ·  Space hop  ·  E / F use  ·  Esc free mouse";

        // ------------------------------------------------------------------ attach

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
            if (FoilLabLaunch.TestMode || FoilLabLaunch.Lake != MarinaSite.Venue) return;
            if (FindFirstObjectByType<PlayerMarina>() != null) return;
            var sr = FindFirstObjectByType<SimRunner>(); if (sr == null) return;
            new GameObject("PlayerMarina").AddComponent<PlayerMarina>()._runner = sr;
        }

        void Awake() { Instance = this; }

        void OnEnable() { if (_runner != null) { _runner.Rebuilt += OnRebuilt; _runner.Stepped += OnStepped; } }

        void Start()
        {
            if (_runner == null) _runner = FindFirstObjectByType<SimRunner>();
            if (_runner != null) { _runner.Rebuilt -= OnRebuilt; _runner.Stepped -= OnStepped; _runner.Rebuilt += OnRebuilt; _runner.Stepped += OnStepped; }
        }

        void OnDisable()
        {
            if (_runner != null) { _runner.Rebuilt -= OnRebuilt; _runner.Stepped -= OnStepped; }
            if (_walker != null && _walker.Active) BackAboard();
        }

        void OnDestroy()
        {
            foreach (var b in _boats) DestroyBoatView(b);
            foreach (var m in new[] { _timber, _metal, _hot, _ring, _rope, _rubber }) if (m != null) Destroy(m);
            if (_pill != null) Destroy(_pill);
            if (Instance == this) Instance = null;
        }

        void FindRefs()
        {
            if (_rig == null) _rig = FindFirstObjectByType<CameraRig>();
            if (_helm == null) _helm = FindFirstObjectByType<ManualHelm>();
            if (_view == null) _view = FindFirstObjectByType<ClassBoatView>();
            if (_cam == null) _cam = Camera.main;
        }

        bool MenuOpen
        {
            get
            {
                if (!_panelLooked) { _panel = FindFirstObjectByType<FoilLabPanel>(); _panelLooked = true; }
                return _panel != null && _panel.IsPanelVisible;
            }
        }

        // ------------------------------------------------------------------ build

        bool TryBuild()
        {
            if (_runner == null || _runner.Sim == null) return false;
            TerrainQueries q = null;
            foreach (var tv in FindObjectsByType<TerrainView>(FindObjectsSortMode.None)) if (tv.Queries != null) { q = tv.Queries; break; }
            if (q == null) return false;
            _site = MarinaSite.Find(q);
            if (_site == null) { enabled = false; return false; }
            if (!_site.Valid) Debug.LogWarning($"PlayerMarina: no seed fitted pier, slips and approach in clear water; using the best partial fit at {_site.Name}");
            FindRefs();
            MakeMaterials();
            _root = new GameObject("Guest pier"); _root.transform.SetParent(transform, false);
            _standIns = new GameObject("stand-ins"); _standIns.transform.SetParent(_root.transform, false);
            BuildColliders();
            BuildCleats();
            _pRopes = new[] { new MooringRope(_root.transform, _rope, "player bow line"), new MooringRope(_root.transform, _rope, "player stern line") };
            _playerBoardGo = BoardTarget(_root.transform, "player boat target", _playerTag);
            var wgo = new GameObject("DockWalker"); wgo.transform.SetParent(transform, false);
            _walker = wgo.AddComponent<DockWalker>(); _walker.Recovered += () => Toast("Man overboard! Back up on the dock.");
            foreach (var (slip, cls) in Residents)
            {
                _site.BerthPose(slip, (float)BoatClasses.Create(cls).Hull.Length, out var c, out double psi);
                var b = SpawnBoat(cls, c, psi, slip); if (b != null) TieBoth(b.Sim, b.Slip, b, b.Cleats, snug: true);
            }
            LoadPier(); LoadCleat();
            var mid = _site.At(MarinaSite.WalkLen * 0.5f, 0);
            Debug.Log($"PlayerMarina: guest pier at {_site.Name} (web {mid.x:F0}, {mid.y:F0}; valid {_site.Valid}), {_boats.Count} boats moored");
            return true;
        }

        void MakeMaterials()
        {
            var lit = Shader.Find("HDRP/Lit"); var unlit = Shader.Find("HDRP/Unlit");
            Material Lit(Color c, float smooth, float metal)
            {
                var m = new Material(lit != null ? lit : Shader.Find("Standard")); var l = c.linear;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", l); if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal); m.enableInstancing = true; return m;
            }
            Material Unlit(Color c)
            {
                var m = new Material(unlit != null ? unlit : Shader.Find("Unlit/Color")); var l = c.linear;
                if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", l); else if (m.HasProperty("_Color")) m.SetColor("_Color", l); return m;
            }
            _timber = Lit(new Color(0.50f, 0.43f, 0.35f), 0.2f, 0); _metal = Lit(new Color(0.56f, 0.57f, 0.58f), 0.55f, 0.85f);
            _rubber = Lit(new Color(0.035f, 0.035f, 0.04f), 0.3f, 0); _rope = Lit(new Color(0.86f, 0.82f, 0.70f), 0.15f, 0);
            _hot = Unlit(new Color(1f, 0.78f, 0.18f)); _ring = Unlit(new Color(1f, 0.85f, 0.3f));
        }

        static Vector3 WebU(Vector2 w, float y) => SimToUnity.Point(w.x, y, w.y);
        static Vector3 DirU(Vector2 d) => new Vector3(d.x, 0, -d.y);

        /// <summary>A solid box (collider) in the pier frame: along / across the site, half extents along Out / Side, from y0 to y1.</summary>
        GameObject SolidBox(string name, Vector2 centreWeb, Vector2 axisWeb, float halfAlongAxis, float halfAcross, float y0, float y1, Material standIn)
        {
            var go = new GameObject(name); go.transform.SetParent(_root.transform, false);
            go.transform.SetPositionAndRotation(WebU(centreWeb, (y0 + y1) * 0.5f), Quaternion.LookRotation(DirU(axisWeb), Vector3.up));
            var bc = go.AddComponent<BoxCollider>(); bc.size = new Vector3(halfAcross * 2, y1 - y0, halfAlongAxis * 2);
            if (standIn != null)
            {
                var v = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(v.GetComponent<Collider>());
                v.name = name; v.transform.SetParent(_standIns.transform, false);
                v.transform.SetPositionAndRotation(go.transform.position, go.transform.rotation); v.transform.localScale = bc.size;
                v.GetComponent<MeshRenderer>().sharedMaterial = standIn;
            }
            return go;
        }

        void BuildColliders()
        {
            const float D = MarinaSite.DeckY, WH = MarinaSite.WalkHalfW, FL = MarinaSite.FingerLen, FH = MarinaSite.FingerHalfW;
            int i = 0;
            foreach (var (c, axis, hl, hw) in _site.BoxList) SolidBox(i++ == 0 ? "walkway" : "finger " + (i - 1), c, axis, hl, hw, D - 0.4f, D, _timber);
            // fender strips (the rubber on every slip-facing edge) and the pilings, as in the Blender bake
            for (int f = 0; f <= MarinaSite.Slips; f++)
            {
                float fs = MarinaSite.FingerS(f);
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    SolidBox("fender", _site.At(fs + sx * (FH + 0.085f), WH + FL * 0.5f + 0.05f), _site.Side, FL * 0.5f - 0.25f, 0.04f, D - 0.27f, D - 0.05f, _rubber);
                    Piling(_site.At(fs + sx * (FH + 0.22f), WH + FL - 0.4f));
                }
                SolidBox("pedestal", _site.At(fs, WH - 0.45f), _site.Out, 0.14f, 0.11f, D, D + 1.0f, _metal);
            }
            for (int k = 0; k < MarinaSite.Slips; k++)
            {
                float a = MarinaSite.FingerS(k) + FH + 0.3f, b = MarinaSite.FingerS(k + 1) - FH - 0.3f;
                SolidBox("fender", _site.At((a + b) * 0.5f, WH + 0.085f), _site.Out, (b - a) * 0.5f, 0.04f, D - 0.27f, D - 0.05f, _rubber);
            }
            for (float x = 0.6f; x < MarinaSite.WalkLen; x += 7.4f) Piling(_site.At(x, -WH - 0.22f));
            Piling(_site.At(MarinaSite.WalkLen + 0.22f, -WH + 0.2f)); Piling(_site.At(MarinaSite.WalkLen + 0.22f, WH - 0.2f));
        }

        void Piling(Vector2 at) => SolidBox("piling", at, _site.Out, 0.17f, 0.17f, -2.6f, MarinaSite.DeckY + 1.1f, _timber);

        void BuildCleats()
        {
            for (int k = 0; k < MarinaSite.Slips; k++)
            {
                _cleats.Add(DockCleat.Create(_root.transform, _site.BowCleat(k), MarinaSite.DeckY, DirU(_site.Out), k, true, _metal, _hot, _ring));
                _cleats.Add(DockCleat.Create(_root.transform, _site.SternCleat(k), MarinaSite.DeckY, DirU(_site.Side), k, false, _metal, _hot, _ring));
            }
        }

        DockCleat CleatOf(int slip, bool bow) { foreach (var c in _cleats) if (c.Slip == slip && c.Bow == bow) return c; return null; }

        // ------------------------------------------------------------------ the baked dock and cleat (glTFast)

        async void LoadPier()
        {
            if (GlbBoatView.Loader == null) { Debug.Log("PlayerMarina: glTFast is not installed; keeping the stand-in dock"); return; }
            string path = System.IO.Path.Combine(Application.streamingAssetsPath, "marina", "guest_pier.glb");
            var holder = new GameObject("guest_pier.glb"); holder.transform.SetParent(_root.transform, false); holder.SetActive(false);
            try { if (!await GlbBoatView.Loader(path, holder.transform)) { Debug.LogWarning("PlayerMarina: could not load " + path); Destroy(holder); return; } }
            catch (Exception ex) { Debug.LogWarning("PlayerMarina: guest pier: " + ex.Message); if (holder != null) Destroy(holder); return; }
            if (this == null || holder == null) return;
            // the bake's frame (x out along the walkway, fingers on +y, z up) after glTF and glTFast's axis changes: read it off the bounds
            var lb = LocalBounds(holder.transform);
            float sx = Mathf.Abs(lb.max.x) >= Mathf.Abs(lb.min.x) ? 1 : -1, sz = Mathf.Abs(lb.max.z) >= Mathf.Abs(lb.min.z) ? 1 : -1;
            var outU = DirU(_site.Out); var rot = Quaternion.LookRotation(DirU(_site.Side) * sz, Vector3.up);
            bool mirror = Vector3.Dot(rot * Vector3.right, outU * sx) < 0;
            holder.transform.SetPositionAndRotation(WebU(_site.Root, 0), rot);
            holder.transform.localScale = new Vector3(mirror ? -1 : 1, 1, 1);
            var rs = holder.GetComponentsInChildren<Renderer>(true);
            foreach (var r in rs) { r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true; }
            var lod = holder.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(0.004f, rs) }); lod.RecalculateBounds();
            holder.SetActive(true);
            if (_standIns != null) Destroy(_standIns);
            Debug.Log($"PlayerMarina: guest_pier.glb in ({rs.Length} renderers, bounds x {lb.min.x:F1}..{lb.max.x:F1} z {lb.min.z:F1}..{lb.max.z:F1}, mirror {mirror})");
        }

        async void LoadCleat()
        {
            if (GlbBoatView.Loader == null) return;
            string path = System.IO.Path.Combine(Application.streamingAssetsPath, "marina", "dock_cleat.glb");
            var holder = new GameObject("dock_cleat.glb"); holder.transform.SetParent(_root.transform, false); holder.SetActive(false);
            try { if (!await GlbBoatView.Loader(path, holder.transform)) { Destroy(holder); return; } }
            catch (Exception ex) { Debug.LogWarning("PlayerMarina: dock cleat: " + ex.Message); if (holder != null) Destroy(holder); return; }
            if (this == null || holder == null) return;
            _cleatTemplate = holder;
            foreach (var c in _cleats) if (c != null) c.UseModel(holder);
        }

        static Bounds LocalBounds(Transform root)
        {
            var b = new Bounds(); bool any = false;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = root.InverseTransformPoint(mf.transform.TransformPoint(c));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return b;
        }

        // ------------------------------------------------------------------ boats

        static string DisplayName(string id) => id == "corsairF27" ? "F-27 MAHANA" : BoatClasses.Create(id).Name;

        GameObject BoardTarget(Transform parent, string name, object tag)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var bc = go.AddComponent<BoxCollider>(); bc.isTrigger = true;
            var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
            go.AddComponent<MarinaBoardTarget>().Boat = tag;
            return go;
        }

        static void SizeTarget(GameObject go, FoilSim sim)
        {
            if (go == null || sim == null) return;
            var h = sim.Boat.Hull; var bc = go.GetComponent<BoxCollider>();
            float top = (float)h.DeckY + 1.0f;
            bc.size = new Vector3((float)h.Length, top + 0.4f, (float)h.BeamOverall); bc.center = new Vector3(0, top * 0.5f - 0.2f, 0);
        }

        Boat SpawnBoat(string id, Vector2 at, double psi, int slip)
        {
            var c = new SimControls { Tws = _runner.Settings.controls.Tws, Twa = 60, MainSheet = 0, JibSheet = 0, JibFurl = 0, Helm = HelmMode.Rudder, Rudder = 0 };
            var sim = new FoilSim(id, c, _runner.Waves, new ResetOptions { Model = PhysicsModel.Realism, U0 = 0, Px = at.x, Pz = at.y }) { EaseCant = true, SmoothBoom = true };
            sim.Seabed = _runner.Sim.Seabed;
            sim.St.Psi = sim.St.PsiTarget = psi; sim.St.T = _runner.Sim.St.T;
            sim.Step(0);
            RestoreSeaLength();
            AddFenders(sim);
            var b = new Boat { Id = id, Name = DisplayName(id), Sim = sim, Slip = slip };
            b.BoardPrompt = "[E]  Board " + b.Name;
            b.Ai = _view != null ? _view.CreateAi(id, Color.white, false) : null;
            if (b.Ai != null) { b.Ai.Go.SetActive(true); b.Ai.Go.name = "Moored " + b.Name; b.Ai.Bind(sim); b.Ai.Push(sim.Out); }
            else b.Proxy = MakeProxy(sim);
            Push(b);
            var root = b.Root;
            b.BoardGo = BoardTarget(root != null ? root : _root.transform, "board target", b); SizeTarget(b.BoardGo, sim);
            b.BoardGo.transform.localPosition = Vector3.zero; b.BoardGo.transform.localRotation = Quaternion.identity;
            for (int s = 0; s < 2; s++) b.Ropes[s] = new MooringRope(_root.transform, _rope, b.Name + (s == 0 ? " bow line" : " stern line"));
            _boats.Add(b);
            return b;
        }

        GameObject MakeProxy(FoilSim sim)
        {   // a class with no baked model: a hull and a mast from primitives, posed like the real thing
            var h = sim.Boat.Hull; var p = new GameObject("Moored " + sim.Boat.Name); p.transform.SetParent(_root.transform, false);
            var hull = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(hull.GetComponent<Collider>());
            hull.transform.SetParent(p.transform, false); hull.transform.localScale = new Vector3((float)h.Length, 0.6f, (float)h.BeamOverall * 0.5f); hull.transform.localPosition = new Vector3(0, 0.2f, 0);
            hull.GetComponent<MeshRenderer>().sharedMaterial = _metal;
            var mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Destroy(mast.GetComponent<Collider>());
            mast.transform.SetParent(p.transform, false); mast.transform.localScale = new Vector3(0.12f, (float)h.Length * 0.7f, 0.12f); mast.transform.localPosition = new Vector3(0.1f * (float)h.Length, (float)h.Length * 0.7f, 0);
            return p;
        }

        static void Push(Boat b)
        {
            if (b.Ai != null) { b.Ai.Push(b.Sim.Out); return; }
            b.P0 = b.P1; b.R0 = b.R1; SimToUnity.BoatPose(b.Sim.Out, out b.P1, out b.R1);
            if (!b.Have) { b.P0 = b.P1; b.R0 = b.R1; b.Have = true; }
        }

        void DestroyBoatView(Boat b)
        {
            if (b.BoardGo != null) Destroy(b.BoardGo);
            if (b.Ai != null && _view != null) _view.RemoveAi(b.Ai);
            if (b.Proxy != null) Destroy(b.Proxy);
            for (int s = 0; s < 2; s++) b.Ropes[s]?.Destroy();
        }

        void RemoveBoat(Boat b) { DestroyBoatView(b); _boats.Remove(b); }

        /// <summary>Constructing a FoilSim on the shared sea sets its physical length to that boat's: put the player's back.</summary>
        void RestoreSeaLength() { var s = _runner.Sim; s?.Waves?.SetPhysLength(0.6 * s.Boat.Hull.Length); }

        void AddFenders(FoilSim sim)
        {
            sim.Moor.ClearFenders();
            foreach (var (c, axis, hl, hw) in _site.BoxList) sim.Moor.AddFender(c.x, c.y, axis.x, axis.y, hl, hw + 0.08f);   // + the rubber
        }

        // ------------------------------------------------------------------ lines

        static V3 Attach(FoilSim sim, bool bow, int side)
        {
            var h = sim.Boat.Hull; double y = Math.Max(0.3, h.DeckY * 0.9);
            return bow ? new V3(0.47 * h.Length, y, 0) : new V3(-0.44 * h.Length, y, side * 0.35 * h.BeamOverall);
        }

        static Vector3 WorldOf(double px, double pz, double psi, V3 p)
        {
            double c = Math.Cos(psi), s = Math.Sin(psi);
            return new Vector3((float)(px + p.x * c + p.z * s), (float)p.y, (float)(pz - p.x * s + p.z * c));   // web x, height, web z
        }

        static float Dist(Vector3 webPt, DockCleat c) => Vector3.Distance(webPt, new Vector3((float)c.WebX, (float)c.TopY, (float)c.WebZ));

        /// <summary>Make `sim`'s line fast on cleat c: slack from where she lies now, hauled in to her snug length in that slip.</summary>
        void Tie(FoilSim sim, DockCleat c, object owner, DockCleat[] cleats, bool snug = false)
        {
            if (sim == null || c == null) return;
            int slot = c.Bow ? 0 : 1; var st = sim.St;
            int side = 1;
            if (!c.Bow && Dist(WorldOf(st.Px, st.Pz, st.Psi, Attach(sim, false, -1)), c) < Dist(WorldOf(st.Px, st.Pz, st.Psi, Attach(sim, false, 1)), c)) side = -1;
            var at = Attach(sim, c.Bow, side);
            float now = Dist(WorldOf(st.Px, st.Pz, st.Psi, at), c);
            _site.BerthPose(c.Slip, (float)sim.Boat.Hull.Length, out var bc, out double bpsi);
            float nominal = Dist(WorldOf(bc.x, bc.y, bpsi, at), c) + 0.3f;
            sim.Moor.Tie(slot, at, c.WebX, c.TopY, c.WebZ, snug ? nominal : now + 0.1f, nominal);
            if (cleats[slot] != null && cleats[slot] != c) cleats[slot].TiedBy = null;
            cleats[slot] = c; c.TiedBy = owner;
        }

        void TieBoth(FoilSim sim, int slip, object owner, DockCleat[] cleats, bool snug)
        {
            if (slip < 0) return;
            Tie(sim, CleatOf(slip, true), owner, cleats, snug); Tie(sim, CleatOf(slip, false), owner, cleats, snug);
        }

        static void Untie(FoilSim sim, DockCleat c, DockCleat[] cleats)
        {
            int slot = c.Bow ? 0 : 1;
            sim?.Moor.Untie(slot);
            if (cleats[slot] == c) cleats[slot] = null;
            c.TiedBy = null;
        }

        bool PlayerTied => _pCleats[0] != null || _pCleats[1] != null;

        void CastOff()
        {
            for (int s = 0; s < 2; s++) if (_pCleats[s] != null) Untie(_runner.Sim, _pCleats[s], _pCleats);
            ReleaseSheets();
            Toast("Lines off. She's yours: sail her out.");
        }

        // ------------------------------------------------------------------ sim hooks

        void OnStepped(SimOutput o)
        {
            if (_boats.Count == 0 || _site == null) return;
            using (MkMoored.Auto())
            {
                var p = _site.At(MarinaSite.WalkLen * 0.5f, 6f);
                double dx = o.Px - p.x, dz = o.Pz - p.y;
                if (dx * dx + dz * dz > StepFar * StepFar) return;   // far off: the moored boats hold still (nobody can see them)
                for (int i = 0; i < _boats.Count; i++)
                {
                    var b = _boats[i];
                    b.Sim.St.T = o.T - H;   // on the player's clock (the shared sea is sampled at the same time)
                    b.Sim.Step(H);
                    Push(b);
                }
            }
        }

        /// <summary>True once the player boarded another moored boat: the marina then differs from a fresh load, so Restart reloads the scene.</summary>
        public bool NeedsReload { get; private set; }

        /// <summary>The pause menu's in-place Restart: back aboard with the sheets released (the rebuilt sim has no lines of its own).</summary>
        public void ResetForRestart()
        {
            if (_walker != null && _walker.Active) BackAboard();
            ReleaseSheets();
        }

        void OnRebuilt()
        {
            // a new player sim (class swap, reset, boarding): the moored boats move onto the new sea and clock; the player's lines are gone
            if (_runner.Sim == null) return;
            foreach (var b in _boats) { b.Sim.SetWaves(_runner.Waves); b.Sim.Seabed = _runner.Sim.Seabed; b.Sim.St.T = _runner.Sim.St.T; }
            RestoreSeaLength();
            for (int s = 0; s < 2; s++) if (_pCleats[s] != null) { _pCleats[s].TiedBy = null; _pCleats[s] = null; }
            _fenderedSim = null;
            SizeTarget(_playerBoardGo, _runner.Sim);
        }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            if (_site == null) { if (!TryBuild()) return; }
            if (_runner == null || _runner.Sim == null) return;
            using (MkUpdate.Auto())
            {
                FindRefs();
                var kb = Keyboard.current;
                bool live = !MenuOpen && !_runner.Paused && Time.timeScale > 0.01f;
                if (!_startDone) { _startDone = true; StartOption(); }
                if (live && kb != null && kb.f8Key.wasPressedThisFrame) { if (_walker.Active) BackAboard(); Teleport(false); }
                _walker.InputLive = live;
                UpdatePlayerFenders();
                _act1 = _act2 = Act.None; _p1 = _p2 = null; _hint = null; DockCleat hover = null;
                if (_walker.Active) Ashore(ref hover); else Aboard(ref hover);
                if (hover != _hover) { if (_hover != null) _hover.SetHighlight(false); _hover = hover; if (_hover != null) _hover.SetHighlight(true); }
                if (!live || kb == null) return;
                bool shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed, f = kb.fKey.wasPressedThisFrame;
                var pad = Gamepad.current; bool padUse = pad != null && pad.buttonWest.wasPressedThisFrame;
                if (_walker.Active) { if (f || kb.eKey.wasPressedThisFrame || padUse) Do(_act1); }
                else if (f && shift) { if (PlayerTied) Do(Act.CastOff); }
                else if (kb.jKey.wasPressedThisFrame) { if (_act1 == Act.Ashore || _act2 == Act.Ashore) Do(Act.Ashore); }
                else if (f && (_act1 == Act.Tie || _act1 == Act.Untie)) Do(_act1);   // (the pad's west button is FoilLabInput P aboard)
            }
        }

        void UpdatePlayerFenders()
        {
            var sim = _runner.Sim; var p = _site.At(MarinaSite.WalkLen * 0.5f, 6f);
            double dx = sim.St.Px - p.x, dz = sim.St.Pz - p.y, d2 = dx * dx + dz * dz;
            if (!ReferenceEquals(_fenderedSim, sim) && d2 < FenderOn * FenderOn) { AddFenders(sim); _fenderedSim = sim; }
            else if (ReferenceEquals(_fenderedSim, sim) && d2 > FenderOff * FenderOff && !PlayerTied) { sim.Moor.ClearFenders(); _fenderedSim = null; }
        }

        int SlipOf(double x, double z)
        {
            var p = new Vector2((float)x, (float)z);
            for (int k = 0; k < MarinaSite.Slips; k++)
            {
                _site.SlipBox(k, out var c, out float ha, out float hl);
                var d = p - c;
                if (Mathf.Abs(Vector2.Dot(d, _site.Side)) <= ha && Mathf.Abs(Vector2.Dot(d, _site.Out)) <= hl) return k;
            }
            return -1;
        }

        /// <summary>Closest gap (m) from her hull outline to the dock, and the dock point (web) nearest it.</summary>
        float GapToDock(FoilSim sim, out Vector2 dockPt, out Vector2 boatPt)
        {
            var h = sim.Boat.Hull; var st = sim.St; float best = float.MaxValue; dockPt = boatPt = default;
            for (int i = 0; i < 8; i++)
            {
                double x = (i < 3 ? 0.45 : i < 6 ? 0 : -0.45) * h.Length, z = (i % 3 - 1) * 0.5 * h.BeamOverall;
                if (i >= 6) z = (i == 6 ? -0.5 : 0.5) * h.BeamOverall;
                var w = WorldOf(st.Px, st.Pz, st.Psi, new V3(x, 0, z)); var p = new Vector2(w.x, w.z);
                foreach (var (c, axis, hl, hw) in _site.BoxList)
                {
                    var d = p - c; var across = new Vector2(-axis.y, axis.x);
                    float a = Mathf.Clamp(Vector2.Dot(d, axis), -hl, hl), b = Mathf.Clamp(Vector2.Dot(d, across), -hw, hw);
                    var q = c + axis * a + across * b; float g = Vector2.Distance(p, q);
                    if (g < best) { best = g; dockPt = q; boatPt = p; }
                }
            }
            return best;
        }

        void Aboard(ref DockCleat hover)
        {
            var sim = _runner.Sim; var st = sim.St;
            var c0 = _site.At(MarinaSite.WalkLen * 0.5f, 6f); double dx = st.Px - c0.x, dz = st.Pz - c0.y;
            if (dx * dx + dz * dz > 120.0 * 120.0 && !PlayerTied) return;
            _hint = HintAboard;
            float kt = Mathf.Abs((float)sim.Out.SpeedKt);
            bool slow = kt < SlowKt;
            int slip = SlipOf(st.Px, st.Pz);
            bool fpv = (_rig != null && _rig.Current == CameraRig.Preset.Fpv) || DeckWalkController.OnDeck;
            DockCleat aim = null;
            if (fpv && slow && _cam != null) { Pick(new Ray(_cam.transform.position, _cam.transform.forward), ReachAboard, out aim, out _); }
            if (aim != null && Dist(WorldOf(st.Px, st.Pz, st.Psi, Attach(sim, aim.Bow, 1)), aim) > TieReach) aim = null;
            if (aim != null)
            {
                hover = aim;
                if (aim.TiedBy == _playerTag) Set1(Act.Untie, aim, UntieF[L(aim)]);
                else if (aim.TiedBy == null) Set1(Act.Tie, aim, TieF[L(aim)]);
            }
            else if (slip >= 0 && slow)
            {
                var b = CleatOf(slip, true); var s = CleatOf(slip, false);
                var next = b != null && b.TiedBy == null ? b : s != null && s.TiedBy == null ? s : null;
                if (next != null && Dist(WorldOf(st.Px, st.Pz, st.Psi, Attach(sim, next.Bow, 1)), next) <= TieReach) { hover = next; Set1(Act.Tie, next, TieF[L(next)]); }
            }
            float gap = GapToDock(sim, out _, out _);
            bool canAshore = gap <= AlongsideGap && (slow || PlayerTied);
            if (_act1 == Act.None && canAshore) { _act1 = Act.Ashore; _p1 = "[J]  Step onto dock"; }
            else if (canAshore) { _act2 = Act.Ashore; _p2 = "[J]  Step onto dock"; }
            if (PlayerTied && _act2 == Act.None) { _act2 = Act.CastOff; _p2 = "[Shift+F]  Cast Off"; }
            _actSim = sim; _actOwner = _playerTag;
        }

        void Set1(Act a, DockCleat c, string prompt) { _act1 = a; _actCleat = c; _p1 = prompt; }

        void Ashore(ref DockCleat hover)
        {
            _hint = HintAshore;
            Pick(new Ray(_walker.EyePosition, _walker.LookDirection), ReachAshore, out var c, out var t);
            if (c != null)
            {
                hover = c;
                if (c.TiedBy != null)
                {
                    _actCleat = c; _act1 = Act.Untie; _p1 = UntieE[L(c)];
                    if (c.TiedBy == _playerTag) { _actSim = _runner.Sim; _actOwner = _playerTag; }
                    else if (c.TiedBy is Boat ob) { _actSim = ob.Sim; _actOwner = ob; _actBoat = ob; }
                    return;
                }
                // free: whichever boat lies in this cleat's slip
                if (SlipOf(_runner.Sim.St.Px, _runner.Sim.St.Pz) == c.Slip) { _actSim = _runner.Sim; _actOwner = _playerTag; }
                else { _actSim = null; foreach (var b in _boats) if (SlipOf(b.Sim.St.Px, b.Sim.St.Pz) == c.Slip) { _actSim = b.Sim; _actOwner = b; _actBoat = b; } }
                if (_actSim != null && Dist(WorldOf(_actSim.St.Px, _actSim.St.Pz, _actSim.St.Psi, Attach(_actSim, c.Bow, 1)), c) <= TieReach + 2)
                { _actCleat = c; _act1 = Act.Tie; _p1 = TieE[L(c)]; }
                else _p1 = "No boat in this slip";
                return;
            }
            if (t != null)
            {
                if (t.Boat == _playerTag) { _act1 = Act.BackAboard; _p1 = PlayerBoardPrompt(); }
                else if (t.Boat is Boat b) { _act1 = Act.Board; _actBoat = b; _p1 = b.BoardPrompt; }
            }
        }

        string _playerName, _playerPrompt, _playerNameId;
        string PlayerName()
        {
            var id = _runner.Sim.Boat.Id;
            if (_playerNameId != id) { _playerNameId = id; _playerName = DisplayName(id); _playerPrompt = "[E]  Board " + _playerName; }
            return _playerName;
        }
        string PlayerBoardPrompt() { PlayerName(); return _playerPrompt; }

        void Do(Act a)
        {
            switch (a)
            {
                case Act.Tie:
                    if (_actOwner == _playerTag) Tie(_runner.Sim, _actCleat, _playerTag, _pCleats);
                    else if (_actOwner is Boat b) Tie(b.Sim, _actCleat, b, b.Cleats);
                    Toast(_actCleat.LineName + " made fast.");
                    break;
                case Act.Untie:
                    if (_actCleat.TiedBy == _playerTag) { Untie(_runner.Sim, _actCleat, _pCleats); if (!PlayerTied && !_walker.Active) ReleaseSheets(); }
                    else if (_actCleat.TiedBy is Boat ob) Untie(ob.Sim, _actCleat, ob.Cleats);
                    Toast(_actCleat.LineName + " let go.");
                    break;
                case Act.CastOff: CastOff(); break;
                case Act.Ashore: StepAshore(); break;
                case Act.BackAboard: BackAboard(); Toast("Back aboard " + PlayerName() + "."); break;
                case Act.Board: if (_actBoat != null) Board(_actBoat); break;
            }
        }

        // ------------------------------------------------------------------ picking

        void Pick(Ray ray, float reach, out DockCleat cleat, out MarinaBoardTarget target)
        {
            cleat = null; target = null;
            int n = Physics.RaycastNonAlloc(ray, _hits, reach, ~0, QueryTriggerInteraction.Collide);
            float solid = float.MaxValue, best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = _hits[i]; var col = h.collider;
                if (col is CharacterController) continue;
                if (col.TryGetComponent(out DockCleat c)) { if (h.distance < best) { best = h.distance; cleat = c; target = null; } continue; }
                if (col.TryGetComponent(out MarinaBoardTarget t)) { if (h.distance < best && cleat == null) { best = h.distance; target = t; } continue; }
                if (!col.isTrigger && h.distance < solid) solid = h.distance;
            }
            if (best > solid + 0.15f) { cleat = null; target = null; }   // behind the deck / a piling
            if (cleat != null) target = null;
        }

        // ------------------------------------------------------------------ ashore / aboard

        void StepAshore()
        {
            var sim = _runner.Sim; if (_cam == null) return;
            GapToDock(sim, out var dockPt, out var boatPt);
            // feet: the dock point nearest her, a little in from the edge
            Vector2 feet = dockPt; float bestIn = float.MaxValue;
            foreach (var (c, axis, hl, hw) in _site.BoxList)
            {
                var d = dockPt - c; var across = new Vector2(-axis.y, axis.x);
                float a = Vector2.Dot(d, axis), b = Vector2.Dot(d, across);
                if (Mathf.Abs(a) > hl + 0.05f || Mathf.Abs(b) > hw + 0.05f) continue;
                float m = Mathf.Min(0.5f, hw * 0.6f);
                var f = c + axis * Mathf.Clamp(a, -hl + m, hl - m) + across * Mathf.Clamp(b, -hw + m, hw - m);
                float dd = Vector2.Distance(f, dockPt); if (dd < bestIn) { bestIn = dd; feet = f; }
            }
            var feetU = WebU(feet, MarinaSite.DeckY + 0.05f);
            var look = WebU(new Vector2((float)sim.St.Px, (float)sim.St.Pz), 0) - feetU; look.y = 0;
            float yaw = look.sqrMagnitude > 0.01f ? Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg : 0;
            if (DeckWalkController.OnDeck) DeckWalkController.Instance.LeaveDeck();
            _haveRigBefore = _rig != null; if (_haveRigBefore) { _rigBefore = _rig.Current; if (_rigBefore == CameraRig.Preset.Fpv) _rig.Choose(CameraRig.Preset.Follow); }
            _offDeck = DeckWalkController.Instance; if (_offDeck != null) _offDeck.enabled = false;
            _offCrew = CatamaranCrewController.ActiveInstance; if (_offCrew != null) _offCrew.enabled = false;
            ManualHelm.InputBlocked = true;
            HoldSheets();
            _walker.Begin(_cam, feetU, yaw);
            Toast(PlayerTied ? "Ashore. She's made fast." : "Ashore. She isn't tied: make her fast before she drifts off.");
        }

        void BackAboard()
        {
            if (_walker != null) _walker.End();
            ManualHelm.InputBlocked = false;
            if (_offDeck != null) { _offDeck.enabled = true; _offDeck = null; }
            if (_offCrew != null) { _offCrew.enabled = true; _offCrew = null; }
            if (_haveRigBefore && _rig != null) _rig.Choose(_rigBefore);
            _haveRigBefore = false;
            if (!PlayerTied) ReleaseSheets();
        }

        void HoldSheets()
        {   // ashore / tied up: the sheets run free so a tied boat isn't sailing against her lines
            if (_sheetsHeld) return;
            var c = _runner.Settings.controls;
            _savedMain = c.MainSheet; _savedJib = c.JibSheet; _savedAutoTrim = _helm != null && _helm.AutoTrim;
            if (_helm != null) _helm.AutoTrim = false;
            c.MainSheet = 0; c.JibSheet = 0; _sheetsHeld = true;
        }

        void ReleaseSheets()
        {
            if (!_sheetsHeld) return;
            _sheetsHeld = false;
            var c = _runner.Settings.controls;
            if (_helm != null) _helm.AutoTrim = _savedAutoTrim;
            if (!_savedAutoTrim) { c.MainSheet = _savedMain; c.JibSheet = _savedJib; }
        }

        /// <summary>Walk aboard a moored boat: she becomes the player's boat where she lies (lines and all); the old one stays moored.</summary>
        void Board(Boat m)
        {
            NeedsReload = true;
            var old = _runner.Sim; var ost = old.St;
            string oldId = old.Boat.Id; double opx = ost.Px, opz = ost.Pz, opsi = ost.Psi;
            int oldSlip = SlipOf(opx, opz);
            // the boat you leave: a moored copy where she lies, with her lines (made before the swap so her model stays loaded)
            var left = SpawnBoat(oldId, new Vector2((float)opx, (float)opz), opsi, oldSlip);
            bool hadLines = false;
            for (int s = 0; s < 2; s++)
            {
                var c = _pCleats[s]; if (c == null || left == null) continue;
                left.Sim.Moor.Lines[s] = old.Moor.Lines[s]; left.Cleats[s] = c; c.TiedBy = left; _pCleats[s] = null; hadLines = true;
            }
            if (left != null && !hadLines && oldSlip >= 0) { TieBoth(left.Sim, oldSlip, left, left.Cleats, false); Toast("A dock hand makes your " + left.Name + " fast."); }
            // the boat you board
            var lines = new MooringLine[2]; var cl = new DockCleat[2];
            for (int s = 0; s < 2; s++) { lines[s] = m.Sim.Moor.Lines[s]; cl[s] = m.Cleats[s]; }
            var ms = m.Sim.St; string id = m.Id; double px = ms.Px, pz = ms.Pz, psi = ms.Psi;
            RemoveBoat(m);
            _runner.BuildAt(id, px, pz, psi);   // Rebuilt: views, HUD and camera rebind to her; OnRebuilt moves the moored boats to the new sea
            var sim = _runner.Sim;
            AddFenders(sim); _fenderedSim = sim;
            for (int s = 0; s < 2; s++) if (cl[s] != null && lines[s].On) { sim.Moor.Lines[s] = lines[s]; _pCleats[s] = cl[s]; cl[s].TiedBy = _playerTag; }
            BackAboard();
            if (PlayerTied) HoldSheets();
            Toast("Aboard " + DisplayName(id) + ".  Shift+F casts off.");
        }

        // ------------------------------------------------------------------ test starts

        void StartOption()
        {
            var o = Environment.GetEnvironmentVariable("FOILLAB_MARINA_START");
            if (string.IsNullOrEmpty(o)) return;
            if (o.Equals("approach", StringComparison.OrdinalIgnoreCase)) Teleport(false);
            else if (o.Equals("moored", StringComparison.OrdinalIgnoreCase)) Teleport(true);
        }

        /// <summary>Put the player's boat off the open slip (0) heading in at ~2.5 kt, or tied up in it.</summary>
        void Teleport(bool moored)
        {
            var id = _runner.Sim.Boat.Id; float len = (float)_runner.Sim.Boat.Hull.Length;
            _site.BerthPose(0, len, out var berth, out double psi);
            var at = moored ? berth : berth + _site.Side * (MarinaSite.FingerLen + 22f);
            _runner.BuildAt(id, at.x, at.y, psi, moored ? 0 : 1.3);
            AddFenders(_runner.Sim); _fenderedSim = _runner.Sim;
            if (moored) { TieBoth(_runner.Sim, 0, _playerTag, _pCleats, true); HoldSheets(); }
            Toast(moored ? "Tied up in slip 1." : "Off the guest pier: bring her into slip 1.");
        }

        // ------------------------------------------------------------------ draw

        void LateUpdate()
        {
            if (_site == null || _runner == null || _runner.Sim == null) return;
            float dt = Time.deltaTime;
            _runner.GetInterpolatedPose(out var pos, out var rot);
            if (_playerBoardGo != null) _playerBoardGo.transform.SetPositionAndRotation(pos, rot);
            var pm = _runner.Sim.Moor;
            for (int s = 0; s < 2; s++)
            {
                var c = _pCleats[s];
                if (c == null || !pm.Lines[s].On) { _pRopes[s].Visible = false; continue; }
                ref var ln = ref pm.Lines[s];
                _pRopes[s].Draw(pos + rot * SimToUnity.Point(ln.Attach), c.HornWorld, (float)(ln.Rest - ln.Length), dt);
            }
            float a = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            foreach (var b in _boats)
            {
                if (b.Proxy != null && b.Have) b.Proxy.transform.SetPositionAndRotation(Vector3.LerpUnclamped(b.P0, b.P1, a), Quaternion.SlerpUnclamped(b.R0, b.R1, a));
                var root = b.Root; if (root == null) continue;
                for (int s = 0; s < 2; s++)
                {
                    var c = b.Cleats[s];
                    if (c == null || !b.Sim.Moor.Lines[s].On) { b.Ropes[s].Visible = false; continue; }
                    ref var ln = ref b.Sim.Moor.Lines[s];
                    b.Ropes[s].Draw(root.position + root.rotation * SimToUnity.Point(ln.Attach), c.HornWorld, (float)(ln.Rest - ln.Length), dt);
                }
            }
        }

        void Toast(string s) { _toast = s; _toastUntil = Time.unscaledTime + 3.5f; }

        GUIContent Gc(string s)
        {
            if (!_gc.TryGetValue(s, out var g)) { g = new GUIContent(s); _gc[s] = g; }
            return g;
        }

        void OnGUI()
        {
            if (SailingSim.UI.UiVisibility.Hidden) return;
            if (_site == null) return;
            if (_promptStyle == null)
            {
                _promptStyle = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = 16, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
                _hintStyle = new GUIStyle { alignment = TextAnchor.MiddleCenter, fontSize = 12, normal = { textColor = new Color(1, 1, 1, 0.75f) } };
                _pill = new Texture2D(1, 1); _pill.SetPixel(0, 0, new Color(0, 0, 0, 0.55f)); _pill.Apply();
            }
            float cx = Screen.width * 0.5f, y = Screen.height * 0.70f;
            if (_walker != null && _walker.Active) GUI.DrawTexture(new Rect(cx - 2, Screen.height * 0.5f - 2, 4, 4), Texture2D.whiteTexture);
            void Pill(string s, float yy)
            {
                var g = Gc(s); var size = _promptStyle.CalcSize(g);
                var r = new Rect(cx - size.x * 0.5f - 14, yy, size.x + 28, size.y + 12);
                GUI.DrawTexture(r, _pill); GUI.Label(r, g, _promptStyle);
            }
            if (_p1 != null) { Pill(_p1, y); y += 40; }
            if (_p2 != null) { Pill(_p2, y); y += 40; }
            if (_toast != null && Time.unscaledTime < _toastUntil) Pill(_toast, Screen.height * 0.18f);
            if (_hint != null) GUI.Label(new Rect(0, Screen.height - 54, Screen.width, 20), Gc(_hint), _hintStyle);
        }
    }

}
