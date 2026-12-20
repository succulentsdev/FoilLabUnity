// ClassBoatView.cs — the class boats' own models (phase 7a): classBoats.js's hobie16, nacra17, ilca, 49er, skiff18, imoca, ac75, ac50 and
// jclass, baked by unity/tools/extract_class_boats.mjs as a node tree (meshes hang off the nodes that move) with a track per moving node:
// the node's matrix relative to its animated parent sampled from the real update(S) at each driver value (A mainAngle, J jibAngle,
// R rudder, M crew mode, D crew side). The view poses its root from the runner, picks the track samples from the sim's output and
// plays them: A / J / R interpolate between samples (slerp, except where the sail's z-scale flips sign: nearest), M picks, D blends the
// +1 and -1 samples by the model's smoothed side (time constant `tau`, measured from boat.js). Not for the Hobie 14 (BoatBakeView).
// Sail cloth: classBoats.js's sailMat canvases come baked as textures (front and back faces, the back's lettering mirrored); like its setTack,
// the two faces trade maps when the sail's node flips to the other tack, so the lettering reads right from either side (extra face / swapAt).
// Materials use FoilLab/BoatLit. AC foil flaps and the J-class / IMOCA extras outside the five drivers stay at their rest pose.
using System;
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class ClassBoatView : MonoBehaviour
    {
        [Tooltip("Data/Baked/boat/class-<id>.bytes for each class (unity/tools/extract_class_boats.mjs); matched by file name")] [SerializeField] TextAsset[] bakes;
        [SerializeField] SimRunner runner;
        [SerializeField] Shader boatShader;
        [Header("Sail cloth")]
        [Tooltip("Fraction of the chord kept clear at the luff and at the leech: the baked cloth (lettering included) is drawn inside it, "
            + "so a sail number or name drawn close to the edge (the IMOCA's FOIL LAB) never runs into the mast or off the leech.")]
        [Range(0f, 0.15f)] [SerializeField] float sailEdgeInset = 0.06f;
        [Tooltip("Woven cloth on the sails (BoatLit _Cloth): weave cycles per m, roughness floor (no plastic sheen), backlit translucency.")]
        [SerializeField] Vector3 sailCloth = new Vector3(90f, 0.6f, 0.25f);
        [Tooltip("Batten pockets drawn across the tallest sail of each boat (0 = none).")]
        [SerializeField] int mainBattens = 5;
        [Header("Hobie 16 sail load (GPU: FoilLabSailLoad.hlsl)")]
        [Tooltip("Off: the Hobie 16's sails go back to the CPU cloth the other classes use.")]
        [SerializeField] bool hobie16SailLoad = true;
        [SerializeField] SailLoadTuning hobie16Main = SailLoadTuning.Main();
        [SerializeField] SailLoadTuning hobie16Jib = SailLoadTuning.Jib();
        [Tooltip("Tuning aid: load the Hobie 16's sails as if in the wind below, whatever the sim is doing. Captures set the same through "
            + "FOILLAB_SAIL_PREVIEW=<apparent wind kt>,<luff 0..1>,<sheet angle deg>; FOILLAB_SAILLOAD=0 puts the CPU cloth back for a before shot.")]
        [SerializeField] bool previewSailLoad;
        [Range(0f, 40f)] [SerializeField] float previewAwsKt = 20f;
        [Range(0f, 1f)] [SerializeField] float previewLuff;
        [Range(0f, 80f)] [SerializeField] float previewSheetDeg = 12f;
        bool _sailEnvRead, _sailEnvOff, _sailEnvPreview; Vector3 _sailEnv;

        bool SailLoadOn()
        {
            if (!_sailEnvRead)
            {
                _sailEnvRead = true;
                _sailEnvOff = Environment.GetEnvironmentVariable("FOILLAB_SAILLOAD") == "0";
                var pv = Environment.GetEnvironmentVariable("FOILLAB_SAIL_PREVIEW"); var parts = string.IsNullOrEmpty(pv) ? null : pv.Split(',');
                var inv = System.Globalization.CultureInfo.InvariantCulture; var num = System.Globalization.NumberStyles.Float;
                if (parts != null && parts.Length == 3 && float.TryParse(parts[0], num, inv, out float a) && float.TryParse(parts[1], num, inv, out float l) && float.TryParse(parts[2], num, inv, out float d))
                { _sailEnvPreview = true; _sailEnv = new Vector3(a, l, d); }
            }
            return hobie16SailLoad && !_sailEnvOff;
        }

        SailLoadDriver.Preview SailPreview()
        {
            SailLoadOn();
            if (!previewSailLoad && !_sailEnvPreview) return default;
            Vector3 v = _sailEnvPreview ? _sailEnv : new Vector3(previewAwsKt, previewLuff, previewSheetDeg);
            return new SailLoadDriver.Preview { On = true, Aws = v.x * 0.514444, Luff = v.y, Load = 0.9 * (1 - v.y), Angle = v.z * Math.PI / 180 };
        }

        [Serializable] sealed class NodeInfo { public string name; public int parent; public float[] rest; }
        [Serializable] sealed class TrackInfo { public int node; public string driver; public float[] xs; public float[][] ms; }
        [Serializable] sealed class Root { public NodeInfo[] nodes; public TrackInfo[] tracks; public float tau; }
        [Serializable] sealed class Extra { public int node; public int face = -1; public int swapAt = -1; }
        [Serializable] sealed class MapInfo { public int map = -1; }
        // a sail's [front, back] pair: face 0 shows map A and face 1 map B, traded while the node's z scale has the sign swapAt
        internal sealed class SailFaces { public int Node, SwapAt; public Material Front, Back; public Texture A, B; public bool Swapped; public float Height; public readonly List<MeshRenderer> Rs = new List<MeshRenderer>(); }

        internal struct Trs { public Vector3 p; public Quaternion q; public Vector3 s; }
        internal sealed class Track { public char Driver; public float[] Xs; public Trs[] S; }
        internal sealed class Model
        {
            public Transform Root; public Transform[] Nodes; public Trs[] Rest; public List<(int node, Track t)> Tracks = new List<(int, Track)>(); public float Tau;
            public float Side = 1; public bool Init;
            public ClassJib Jib; public int JibState;   // the procedural furling jib (0 not tried, 1 built, 2 none)
            public readonly List<ClassSailCloth> Cloth = new List<ClassSailCloth>(); public bool ClothTried;   // fabric sail simulation on the baked sails
            public bool Bare, HasGlb;   // Bare: no bake for the class, only a posed root for its glb (GlbBoatView)
            public readonly List<MeshRenderer> LocalCrew = new List<MeshRenderer>();
            public readonly List<MeshRenderer> BakedRenderers = new List<MeshRenderer>();
            public readonly List<(Transform t, Vector3 top)> ShroudTops = new List<(Transform, Vector3)>();   // the shrouds' upper ends (the hounds), node-local
            public readonly List<SailFaces> Sails = new List<SailFaces>();
            // everything this model created (so releasing it frees exactly its own meshes, materials and textures)
            public readonly List<Mesh> Meshes = new List<Mesh>(); public readonly List<Material> Mats = new List<Material>(); public readonly List<Texture2D> Texs = new List<Texture2D>();
            public int Clones;   // live menu copies (FleetStage) still sharing those assets
        }

        /// <summary>Marks a CloneModel copy so its model is not released while the copy still shares its meshes and materials.</summary>
        sealed class CloneTag : MonoBehaviour
        {
            public ClassBoatView Owner; public string Id;
            void OnDestroy() { if (Owner != null) Owner.CloneGone(Id); }
        }

        readonly Dictionary<string, Model> _models = new Dictionary<string, Model>();
        readonly Dictionary<string, TextAsset> _bakeById = new Dictionary<string, TextAsset>();
        readonly List<(MeshRenderer renderer, ShadowCastingMode mode)> _fpHidden = new List<(MeshRenderer, ShadowCastingMode)>();
        Transform _root; Model _active; string _activeId;

        /// <summary>True while a class boat's own model is shown (BoatDebugView hides its stand-in then).</summary>
        public bool ReplacesDebug => _active != null && (!_active.Bare || _active.HasGlb);
        /// <summary>The shown model is a glb alone (no bake): it brings hull and rig, the stand-in keeps the sails and foils.</summary>
        public bool GlbOnly => _active != null && _active.Bare && _active.HasGlb;

        /// <summary>The shown class model's root (null when none): GlbBoatView hangs the glb hull on it.</summary>
        public Transform ActiveRoot => _active?.Root;

        /// <summary>Raised after a class's model (and every asset it owns) was destroyed, so a glb hung on it can be forgotten (GlbBoatView).</summary>
        public event Action<string> ModelReleased;
        /// <summary>How many class models are built right now (tests, diagnostics).</summary>
        public int BuiltCount => _models.Count;

        /// <summary>GlbBoatView: a glb now hangs on the active root; the stand-in drops the parts it replaces.</summary>
        public void GlbLoaded()
        {
            if (_active == null) return;
            _active.HasGlb = true;
            // The glb's rudders replace the bake's only when the glb carries stock pivots for GlbHardwareDriver to steer
            // (Attach runs before this call and registers ownership). No pivots: the bake's R-track rudder stays drawn.
            if (GlbHardwareDriver.Owns(_activeId, "Pivot_Rudder")) { HideBakedTrackMeshes('R'); HideBakedRuddersAtGlbPivots(); }
            if (_activeId == "imoca") HideBakedAppendages(2.0f);
            if (GlbHardwareDriver.Owns(_activeId, "Pivot_Boom")) HideBakedRig();
            HideBakedAtGlbBoards();
            var dbg = GetComponent<BoatDebugView>(); if (dbg != null) dbg.RebuildIfNeeded();
        }

        /// <summary>The glb ships its own animated rig (GlbMainsail under Pivot_Boom, GlbHardwareDriver swings it; the J-class Topaz): the bake's mast, boom,
        /// sails, stays and the procedural jib / sail cloth built on them would draw a second rig. Hide what hangs off the main and jib tracks, plus every
        /// bake renderer at least 60% as tall as the glb's mast (the static mast, forestay and shrouds), and stop the cloth simulation on the hidden sails.</summary>
        void HideBakedRig()
        {
            if (_active.Bare || _active.Root == null) return;
            HideBakedTrackMeshes('A'); HideBakedTrackMeshes('J');
            float mastH = 0f;
            foreach (var t in _active.Root.GetComponentsInChildren<Transform>(true))
                if (t.name == "GlbMast") mastH = Mathf.Max(mastH, RootExtent(_active.Root, t.GetComponentsInChildren<Renderer>(true)).y);
            if (mastH > 1f)
                foreach (var r in _active.BakedRenderers)
                    if (r != null && r.enabled && RootExtent(_active.Root, new[] { r }).y >= 0.6f * mastH) r.enabled = false;
            if (_active.Jib != null) { _active.Jib.Dispose(); _active.Jib = null; }
            foreach (var c in _active.Cloth) c.Dispose();
            _active.Cloth.Clear();
            _active.JibState = 2; _active.ClothTried = true;   // Animate builds neither again
        }

        /// <summary>The size (model-local axes) the renderers' meshes span, whatever the model's pose.</summary>
        internal static Vector3 RootExtent(Transform root, IEnumerable<Renderer> rs)
        {
            var inv = root.worldToLocalMatrix; var lo = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity); var hi = -lo;
            foreach (var r in rs)
            {
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                var m = inv * r.transform.localToWorldMatrix; var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p);
                }
            }
            return hi.x > lo.x ? hi - lo : Vector3.zero;
        }

        /// <summary>A bake whose rudders are static (no 'R' track: the Hobie 16's unnamed blades on the root node) would stay drawn beside the
        /// glb's steered ones. Hide the bake's small meshes that hang at a glb rudder stock: within 0.3 m of it in plan, under 1.5 m across.</summary>
        void HideBakedRuddersAtGlbPivots()
        {
            if (_active.Bare || _active.Root == null) return;
            var stocks = new List<Vector3>();
            foreach (var t in _active.Root.GetComponentsInChildren<Transform>(true))
                if (t.name == "Pivot_Rudder" || t.name == "Pivot_Rudder_Port" || t.name == "Pivot_Rudder_Stbd") stocks.Add(_active.Root.InverseTransformPoint(t.position));
            if (stocks.Count == 0) return;
            foreach (var r in _active.BakedRenderers)
            {
                if (r == null || !r.enabled) continue;
                var b = r.bounds; if (b.size.magnitude > 1.5f) continue;
                var c = _active.Root.InverseTransformPoint(b.center);
                foreach (var p in stocks)
                    if (Mathf.Abs(c.x - p.x) < 0.3f && Mathf.Abs(c.z - p.z) < 0.3f) { r.enabled = false; break; }
            }
        }

        /// <summary>The glb carries its own daggerboards/foils (nodes named Daggerboard*, e.g. the Nacra 17's): the bake's copies would draw a second set.
        /// Hide the bake's small meshes (under 3 m across) that sit within 0.45 m of a glb board in plan and reach no higher than the board's pivot.</summary>
        void HideBakedAtGlbBoards()
        {
            if (_active.Bare || _active.Root == null) return;
            var boards = new List<Vector3>();
            foreach (var t in _active.Root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Daggerboard")) boards.Add(_active.Root.InverseTransformPoint(t.position));
            if (boards.Count == 0) return;
            var inv = _active.Root.worldToLocalMatrix;
            foreach (var r in _active.Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool inGlb = false; for (var t = r.transform.parent; t != null && t != _active.Root; t = t.parent) if (t.name.StartsWith("glb-") || t.name == "CockpitKit") inGlb = true;
                if (inGlb || !r.enabled) continue;
                var b = r.bounds; if (b.size.magnitude > 3f) continue;
                var c = inv.MultiplyPoint3x4(b.center);
                foreach (var p in boards)
                    if (Mathf.Abs(c.x - p.x) < 0.45f && Mathf.Abs(c.z - p.z) < 0.45f && c.y < p.y) { r.enabled = false; break; }
            }
        }

        /// <summary>Hide the bake meshes hanging off nodes animated by one driver track (node-index based, so unnamed meshes
        /// are covered). Used for 'R': the glb's driven rudders stand in for the bake's swinging rudder/tiller.</summary>
        void HideBakedTrackMeshes(char driver)
        {
            if (_active.Bare || _active.Nodes == null) return;
            var nodes = new HashSet<Transform>();
            foreach (var (node, t) in _active.Tracks)
                if (t.Driver == driver && node >= 0 && node < _active.Nodes.Length && _active.Nodes[node] != null) nodes.Add(_active.Nodes[node]);
            if (nodes.Count == 0) return;
            foreach (var r in _active.BakedRenderers)
            {
                if (r == null) continue;
                for (var t = r.transform; t != null && t != _active.Root; t = t.parent)
                    if (nodes.Contains(t)) { r.enabled = false; break; }
            }
        }

        /// <summary>The glb carries its own foils, rudders and keel: hide the bake's blocky stand-ins, i.e. its renderers that lie wholly below the deck line
        /// (model-local y up to <paramref name="maxY"/>), leaving the bake's mast, sails and cockpit gear (and this kit's own parts) alone.</summary>
        void HideBakedAppendages(float maxY)
        {
            var root = _active.Root; var inv = root.worldToLocalMatrix;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool skip = false; for (var t = r.transform.parent; t != null && t != root; t = t.parent) if (t.name.StartsWith("glb-") || t.name == "CockpitKit") skip = true;
                if (skip) continue;
                var b = r.bounds; float top = float.NegativeInfinity, xMax = float.NegativeInfinity, xMin = float.PositiveInfinity;
                for (int i = 0; i < 8; i++)
                {
                    var lp = inv.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    top = Mathf.Max(top, lp.y); xMax = Mathf.Max(xMax, lp.x); xMin = Mathf.Min(xMin, lp.x);
                }
                // the bake's black rudder blades hang off the transom (x < -8.8 m, under 1 m long) and reach above the deck line: hide them too
                if (top <= maxY || (xMax < -8.8f && xMax - xMin < 1.0f && top <= maxY + 3f)) r.enabled = false;
            }
        }

        /// <summary>Hide the model's meshes with these names (none given: the ones named hull*), as attachClassHulls does for a glb hull.</summary>
        public void HideMeshes(string[] names)
        {
            if (_active == null) return;
            foreach (var r in _active.Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool inGlb = false; for (var t = r.transform.parent; t != null && t != _active.Root; t = t.parent) if (t.name.StartsWith("glb-")) inGlb = true;
                if (inGlb) continue;
                if (names != null && names.Length > 0 ? Array.IndexOf(names, r.gameObject.name) >= 0 : r.gameObject.name.StartsWith("hull")) r.enabled = false;
            }
        }

        /// <summary>The menu's fleet row: a copy of a class's baked model at its rest pose (shared meshes and materials), or null.</summary>
        public GameObject CloneModel(string id, Transform parent)
        {
            var m = Ensure(id);
            if (m == null || m.Bare) return null;
            var go = Instantiate(m.Root.gameObject, parent, false);
            var tag = go.AddComponent<CloneTag>(); tag.Owner = this; tag.Id = id; m.Clones++;
            go.name = id; go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
            for (int i = 0; i < m.Nodes.Length; i++)
            {   // the copy's node i: same sibling-index path below the root as the original's
                var path = new List<int>(); for (var t = m.Nodes[i]; t != m.Root; t = t.parent) path.Add(t.GetSiblingIndex());
                var c = go.transform; for (int k = path.Count - 1; k >= 0; k--) c = c.GetChild(path[k]);
                Put(c, m.Rest[i]);
            }
            // the live model carries its glb hull (glb-<slug>) as a child: Instantiate copied it, still pointing at the ORIGINAL's glTFast meshes. FleetStage destroys a copy's glb meshes when the carousel
            // hides, which would free the live boat's hull (invisible after unpausing). The copy gets its own glb from GlbBoatView.LoadOnto, so drop the duplicate now.
            for (int i = go.transform.childCount - 1; i >= 0; i--)
            {
                var ch = go.transform.GetChild(i);
                if (ch.name.StartsWith("glb-")) { ch.gameObject.SetActive(false); Destroy(ch.gameObject); }
            }
            foreach (var x in go.GetComponentsInChildren<Transform>(true)) if (x.name == ClassJib.ObjectName || x.name == ClassSailCloth.ObjectName || x.name == ClassSailCloth.WindowName) Destroy(x.gameObject);   // the copy shows the baked sails at rest
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = true;   // undo HideMeshes / first-person hiding
            go.SetActive(true);
            return go;
        }

        void OnEnable() { if (runner != null) runner.Rebuilt += Refresh; }
        void OnDisable() { if (runner != null) runner.Rebuilt -= Refresh; }
        void Awake() { IndexBakes(); }
        void Start() { Refresh(); }
        void OnDestroy() { foreach (var m in _models.Values) FreeAssets(m); }

        void CloneGone(string id) { if (_models.TryGetValue(id, out var m) && m.Clones > 0) m.Clones--; }

        static void FreeAssets(Model m)
        {
            if (m.Jib != null) { m.Jib.Dispose(); m.Jib = null; m.JibState = 0; }
            foreach (var c in m.Cloth) c.Dispose();
            m.Cloth.Clear(); m.ClothTried = false;
            foreach (var x in m.Meshes) if (x != null) Destroy(x);
            foreach (var x in m.Mats) if (x != null) Destroy(x);
            foreach (var x in m.Texs) if (x != null) Destroy(x);
            m.Meshes.Clear(); m.Mats.Clear(); m.Texs.Clear();
        }

        /// <summary>Destroy every built model except the shown one (and any a menu copy still shares): its objects, meshes, materials and textures.
        /// The next time that class is shown (or cloned) it is built again from its bake.</summary>
        public void ReleaseUnused()
        {
            List<string> gone = null;
            foreach (var kv in _models)
            {
                var m = kv.Value;
                if (m == _active || m.Clones > 0) continue;
                (gone ?? (gone = new List<string>())).Add(kv.Key);
            }
            if (gone == null) return;
            foreach (var id in gone)
            {
                var m = _models[id]; _models.Remove(id);
                if (m.Root != null)
                {   // a glb hung on the root brought its own meshes (glTFast's); materials are GlbBoatView's
                    foreach (var mf in m.Root.GetComponentsInChildren<MeshFilter>(true))
                        if (mf.sharedMesh != null && !m.Meshes.Contains(mf.sharedMesh)) Destroy(mf.sharedMesh);
                    Destroy(m.Root.gameObject);
                }
                FreeAssets(m);
                ModelReleased?.Invoke(id);
            }
        }

        static Trs Decompose(float[] e)
        {
            // three's column-major elements -> Unity local matrix: conjugate by the z mirror (F M F)
            float M(int r, int c) { float v = e[c * 4 + r]; if (r == 2) v = -v; if (c == 2) v = -v; return v; }
            var c0 = new Vector3(M(0, 0), M(1, 0), M(2, 0)); var c1 = new Vector3(M(0, 1), M(1, 1), M(2, 1)); var c2 = new Vector3(M(0, 2), M(1, 2), M(2, 2));
            float sx = c0.magnitude, sy = c1.magnitude, sz = c2.magnitude;
            if (Vector3.Dot(Vector3.Cross(c0, c1), c2) < 0) sz = -sz;   // a mirrored node (sail.scale.z = -1): the flip rides on z
            var r2 = c2 / sz;
            var q = Quaternion.LookRotation(r2, c1 / Mathf.Max(sy, 1e-9f));
            return new Trs { p = new Vector3(M(0, 3), M(1, 3), M(2, 3)), q = q, s = new Vector3(sx, sy, sz) };
        }

        void IndexBakes()
        {
            _bakeById.Clear();
            if (bakes == null) return;
            foreach (var ta in bakes) if (ta != null && ta.name.StartsWith("class-")) _bakeById[ta.name.Substring(6)] = ta;
        }

        /// <summary>The class's model, built from its bake on first use (null when the class has no bake).</summary>
        Model Ensure(string id)
        {
            if (id == null) return null;
            if (_models.TryGetValue(id, out var have)) return have;
            if (_bakeById.Count == 0 && bakes != null && bakes.Length > 0) IndexBakes();
            return _bakeById.TryGetValue(id, out var ta) ? BuildModel(id, ta) : null;
        }

        Model BuildModel(string id, TextAsset ta)
        {
            var shader = boatShader != null ? boatShader : Shader.Find("FoilLab/BoatLit");
            if (_root == null) { _root = new GameObject("ClassBoat").transform; _root.SetParent(transform, false); }
            var B = TerrainBake.Read(ta.bytes, j => JsonUtility.FromJson<TerrainBake.MaterialInfo>(j));
            var info = Newtonsoft.Json.JsonConvert.DeserializeObject<Root>(B.Root);
            var m = new Model { Tau = Mathf.Max(info.tau, 0.05f), Nodes = new Transform[info.nodes.Length], Rest = new Trs[info.nodes.Length] };
            m.Root = new GameObject(id).transform; m.Root.SetParent(_root, false);
            for (int i = 0; i < info.nodes.Length; i++)
            {
                var n = info.nodes[i]; var go = new GameObject(i == 0 ? "root" : n.name);
                go.transform.SetParent(i == 0 ? m.Root : m.Nodes[n.parent], false);
                m.Nodes[i] = go.transform; m.Rest[i] = Decompose(n.rest);
            }
            foreach (var t in info.tracks)
            {
                var tr = new Track { Driver = t.driver[0], Xs = t.xs, S = new Trs[t.ms.Length] };
                for (int k = 0; k < t.ms.Length; k++) tr.S[k] = Decompose(t.ms[k]);
                m.Tracks.Add((t.node, tr));
            }
            // Small-cat crew-mode nodes own the baked sailor meshes. Keep the other moving gear.
            var crewNodes = new bool[m.Nodes.Length];
            if (SmallCatBuoyancy.IsSmallCat(id) || SailorBoatProfile.For(id) != null)   // the crew meshes the rigged sailor stands in for
                foreach (var track in m.Tracks)
                    if (track.t.Driver == 'M') crewNodes[track.node] = true;

            var mats = new Material[B.Materials.Count]; var texs = new Texture2D[B.Textures.Count];
            Texture MapOf(int mat)
            {
                int i = JsonUtility.FromJson<MapInfo>(B.Materials[mat].json).map;
                if (i < 0 || i >= texs.Length) return null;
                return texs[i] ?? (texs[i] = BoatBakeView.Tex(B.Textures[i], m.Texs));
            }
            foreach (var e in B.Meshes)
            {
                var ex = JsonUtility.FromJson<Extra>(e.Extra);
                var go = new GameObject(e.Name); go.transform.SetParent(m.Nodes[ex != null ? ex.node : 0], false);
                go.AddComponent<MeshFilter>().sharedMesh = BoatBakeView.BuildMesh(e, m.Meshes);
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mats[e.Material] ?? (mats[e.Material] = BoatBakeView.Mat(shader, B.Materials[e.Material], m.Mats, MapOf(e.Material)));
                if (ex != null && ex.face >= 0)
                {   // the sail's two faces (front, back) come as two entries on the same node; pair them up by node
                    var sf = m.Sails.Find(q => q.Node == ex.node) ?? AddSail(m, ex);
                    sf.Rs.Add(mr);
                    sf.Height = Mathf.Max(sf.Height, go.GetComponent<MeshFilter>().sharedMesh.bounds.size.y);
                    if (ex.face == 0) { sf.Front = mr.sharedMaterial; sf.A = MapOf(e.Material); } else { sf.Back = mr.sharedMaterial; sf.B = MapOf(e.Material); }
                }
                mr.shadowCastingMode = (e.Flags & TerrainBake.Flags.CastShadow) != 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                mr.receiveShadows = (e.Flags & TerrainBake.Flags.ReceiveShadow) != 0;
                m.BakedRenderers.Add(mr);
                {   // a shroud: a thin rod off the centreline climbing to the mast; its top vertex is the hounds the trapeze wires hang from
                    var sm = go.GetComponent<MeshFilter>().sharedMesh; var bb = sm.bounds;
                    if (ex != null && ex.face < 0 && sm.vertexCount <= 128 && bb.size.y > 2f && Mathf.Abs(bb.center.z) > 0.2f && bb.size.x < 0.6f)
                    {
                        var vs = sm.vertices; Vector3 top = vs[0], foot = vs[0];
                        for (int q = 1; q < vs.Length; q++) { if (vs[q].y > top.y) top = vs[q]; if (vs[q].y < foot.y) foot = vs[q]; }
                        if (id == "hobie16") ReanchorShroud(sm, foot, top, new Vector3(H16Chainplate.x, H16Chainplate.y, Mathf.Sign(foot.z) * H16Chainplate.z));
                        m.ShroudTops.Add((go.transform, top));
                    }
                }
                if (ex != null && crewNodes[ex.node]) m.LocalCrew.Add(mr);
            }
            for (int i = 0; i < m.Nodes.Length; i++) Put(m.Nodes[i], m.Rest[i]);
            SetupSailCloth(m);
            SetTack(m);
            BoatMaterialDetails.ApplyTo(m.Root);   // paint, non-skid, carbon and laminate detail (Docs/HDRP_BOAT_MATERIALS.md)
            BoatCockpitKit.Attach(m.Root, id);     // helm wheels, pedestals, instrument pods, winch drums where the bake has none (after ApplyTo: the kit sets its own finishes)
            m.Root.gameObject.SetActive(false);
            _models[id] = m;
            return m;
        }

        // The Hobie 16 bake's shrouds come down to (-0.2, 0.85, ±1.055): 0.7 m aft of the mast and 0.25 m above the glb hulls (the bake's
        // hull sat higher). The chainplates sit on the outboard sheer ~0.3 m aft of the mast step (build_hobie-16.py: sheer 0.33 + waterline 0.245, hull 1.005 + 0.2 out).
        static readonly Vector3 H16Chainplate = new Vector3(0.19f, 0.58f, 1.20f);

        /// <summary>Swing a baked rod's lower end from <paramref name="foot"/> to <paramref name="to"/>, keeping its top: each vertex keeps its
        /// fraction along the rod and its offset round it (rotated with the rod), so the wire keeps its radius.</summary>
        static void ReanchorShroud(Mesh sm, Vector3 foot, Vector3 top, Vector3 to)
        {
            Vector3 d0 = top - foot, d1 = top - to; float l0 = d0.sqrMagnitude; if (l0 < 1e-6f) return;
            var rot = Quaternion.FromToRotation(d0, d1);
            var vs = sm.vertices; var ns = sm.normals;
            for (int i = 0; i < vs.Length; i++)
            {
                var r = vs[i] - foot; float t = Vector3.Dot(r, d0) / l0;
                vs[i] = to + d1 * t + rot * (r - d0 * t);
                if (ns != null && i < ns.Length) ns[i] = rot * ns[i];
            }
            sm.vertices = vs; if (ns != null && ns.Length == vs.Length) sm.normals = ns; sm.RecalculateBounds();
        }

        /// <summary>Sail materials: the cloth inset at luff and leech (the bake's u runs 0 at the luff to 1 at the leech on every row, so
        /// the inset is a u scale and offset with the edge texels clamped) and BoatLit's woven cloth, battens on the tallest sail.</summary>
        void SetupSailCloth(Model m)
        {
            float tallest = 0f;
            foreach (var sf in m.Sails) tallest = Mathf.Max(tallest, sf.Height);
            float k = 1f / (1f - 2f * sailEdgeInset);
            var st = new Vector4(k, 1f, -sailEdgeInset * k, 0f);
            foreach (var sf in m.Sails)
            {
                if (sf.A != null) sf.A.wrapModeU = TextureWrapMode.Clamp;
                if (sf.B != null) sf.B.wrapModeU = TextureWrapMode.Clamp;
                var cloth = new Vector4(1f, Mathf.Min(sailCloth.x, 36f), sailCloth.y, sailCloth.z);   // 36 cycles/m max: 90/m weave mips to flat before trapezed-out distance
                float battens = sf.Height >= tallest - 0.01f ? (m.Root.name == "hobie16" ? 9f : mainBattens) : 0f;   // the Hobie 16 main carries nine full-length battens
                float panels = battens > 0.5f ? battens : 5f;   // seams fall between the battens; a jib is cut in five panels
                var clothB = new Vector4(battens, 1f, panels, 0.009f * panels / Mathf.Max(sf.Height, 1f));   // seam half width 9 mm, as a fraction of a panel
                bool sailJib = false; foreach (var (jn, jt) in m.Tracks) if (jt.Driver == 'J' && (m.Nodes[sf.Node] == m.Nodes[jn] || m.Nodes[sf.Node].IsChildOf(m.Nodes[jn]))) sailJib = true;
                var prof = ClassSailCloth.Profile.For(m.Root.name);
                if (sailJib ? prof.RigidJib : prof.RigidMain) continue;   // a wing is a rigid skin, not cloth: no weave, battens, seams or see-through
                var fabric = SailFabric.ForClass(m.Root.name, sailJib, sf.Rs.Count > 0 ? sf.Rs[0].name : null);
                // a class's own painted sail (Hobie 16: white Dacron, H insignia and sail number) in place of the baked one; SetTack swaps A and B as before
                Texture2D livA = SailLivery.Texture(m.Root.name, sailJib, false), livB = SailLivery.Texture(m.Root.name, sailJib, true);
                bool livery = livA != null && livB != null;
                if (livery)
                {
                    sf.A = livA; sf.B = livB;
                    if (sf.Front != null) sf.Front.SetTexture("_BaseMap", sf.Swapped ? livB : livA);
                    if (sf.Back != null) sf.Back.SetTexture("_BaseMap", sf.Swapped ? livA : livB);
                }
                foreach (var mat in new[] { sf.Front, sf.Back })
                {
                    if (mat == null) continue;
                    if (SailFabric.Apply(mat, fabric, true)) { var cz = mat.GetVector("_Cloth"); cloth.z = cz.z; cloth.w = cz.w; }
                    mat.SetVector("_BaseMap_ST", st);
                    if (livery) mat.SetVector("_BaseMap_ST", new Vector4(1f, 1f, 0f, 0f));   // the painted sail carries its own edge tapes: no inset
                    mat.SetVector("_Cloth", cloth);
                    mat.SetVector("_ClothB", clothB);
                }
            }
        }

        static SailFaces AddSail(Model m, Extra ex) { var sf = new SailFaces { Node = ex.node, SwapAt = ex.swapAt }; m.Sails.Add(sf); return sf; }

        static void Put(Transform t, in Trs x) { t.localPosition = x.p; t.localRotation = x.q; t.localScale = x.s; }

        /// <summary>classBoats.js setTack: on the tack where the sail node's z scale has the sign swapAt, the front face shows the back's
        /// (mirrored) lettering and the back the front's, so the text never reads mirrored.</summary>
        static void SetTack(Model m)
        {
            foreach (var sf in m.Sails)
            {
                if (sf.Front == null || sf.Back == null || sf.A == null || sf.B == null) continue;
                bool swap = (m.Nodes[sf.Node].localScale.z < 0 ? -1 : 1) == sf.SwapAt;
                if (swap == sf.Swapped) continue;
                sf.Front.SetTexture("_BaseMap", swap ? sf.B : sf.A); sf.Back.SetTexture("_BaseMap", swap ? sf.A : sf.B); sf.Swapped = swap;
            }
        }

        void RestoreFirstPersonOcclusion()
        {
            for (int i = 0; i < _fpHidden.Count; i++)
                if (_fpHidden[i].renderer != null) _fpHidden[i].renderer.shadowCastingMode = _fpHidden[i].mode;
            _fpHidden.Clear();
        }

        /// <summary>World position of the hounds, where the baked shrouds meet the mast (and the trapeze wires hang from).</summary>
        public bool TryGetHounds(out Vector3 world)
        {
            world = default;
            if (_active == null || _active.ShroudTops.Count == 0) return false;
            foreach (var (t, top) in _active.ShroudTops) world += t.TransformPoint(top);
            world /= _active.ShroudTops.Count;
            return true;
        }

        /// <summary>The hounds in the boat's own frame (the class root's local space). Independent of when this frame's pose lands on the
        /// root: a world point read before ClassBoatView.LateUpdate moves the root is a frame stale, ~10 cm behind the mast at 12 kt.</summary>
        public bool TryGetHoundsLocal(out Vector3 local)
        {
            local = default;
            if (_active == null || _active.Root == null || _active.ShroudTops.Count == 0) return false;
            foreach (var (t, top) in _active.ShroudTops) local += _active.Root.InverseTransformPoint(t.TransformPoint(top));
            local /= _active.ShroudTops.Count;
            return true;
        }

        public void SetLocalCrewReplacement(bool active)
        {
            if (_active == null) return;
            foreach (var renderer in _active.LocalCrew)
                renderer.enabled = !active;
        }

        public void SetFirstPersonOcclusion(bool active, Vector3 eyeWorldU)
        {
            RestoreFirstPersonOcclusion();
            if (!active || _active == null || _active.Bare || _active.Root == null) return;
            if (_active.LocalCrew.Count > 0)
            {
                foreach (var renderer in _active.LocalCrew)
                    if (renderer.enabled) HideFromHelm(renderer);
                return;
            }

            foreach (var renderer in _active.BakedRenderers)
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var bounds = renderer.bounds;
                if (bounds.size.magnitude < 1.2f && bounds.SqrDistance(eyeWorldU) < 0.25f * 0.25f)
                    HideFromHelm(renderer);
            }
        }

        void HideFromHelm(MeshRenderer renderer)
        {
            _fpHidden.Add((renderer, renderer.shadowCastingMode));
            renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }

        void Refresh()
        {
            RestoreFirstPersonOcclusion();
            string id = runner != null && runner.Sim != null ? runner.Sim.Boat.Id : null;
            foreach (var kv in _models) kv.Value.Root.gameObject.SetActive(false);
            _active = Ensure(id); _activeId = id;
            if (_active == null && id != null && id != "hobie")
            {   // no bake for this class: an empty posed root, so its glb (if the manifest has one) has somewhere to hang
                if (_root == null) { _root = new GameObject("ClassBoat").transform; _root.SetParent(transform, false); }
                var bare = new Model { Bare = true, Tau = 0.3f, Nodes = new Transform[0], Rest = new Trs[0] };
                bare.Root = new GameObject(id).transform; bare.Root.SetParent(_root, false);
                _models[id] = _active = bare;
            }
            if (_active != null) { _active.Root.gameObject.SetActive(true); _active.Init = false; }
            ReleaseUnused();   // the previous boat's meshes, materials and textures go with it
            var dbg = GetComponent<BoatDebugView>(); if (dbg != null) dbg.RebuildIfNeeded();
        }

        static Trs Sample(Track t, float x)
        {
            var xs = t.Xs; int n = xs.Length;
            if (t.Driver == 'M') return t.S[Mathf.Clamp(Mathf.RoundToInt(x), 0, n - 1)];
            int lo = 0; bool asc = xs[n - 1] > xs[0];
            if (!asc) return t.S[x >= 0 ? 0 : n - 1];
            if (x <= xs[0]) return t.S[0]; if (x >= xs[n - 1]) return t.S[n - 1];
            while (lo < n - 2 && xs[lo + 1] < x) lo++;
            var a = t.S[lo]; var b = t.S[lo + 1];
            if (Mathf.Sign(a.s.z) != Mathf.Sign(b.s.z) || Mathf.Sign(a.s.x) != Mathf.Sign(b.s.x)) return x - xs[lo] < xs[lo + 1] - x ? a : b;   // a flip: nearest
            float u = (x - xs[lo]) / (xs[lo + 1] - xs[lo]);
            return new Trs { p = Vector3.Lerp(a.p, b.p, u), q = Quaternion.Slerp(a.q, b.q, u), s = Vector3.Lerp(a.s, b.s, u) };
        }

        void LateUpdate()
        {
            if (_active != null && runner != null && runner.Sim != null)
            {
                runner.GetInterpolatedPose(out var pos, out var rot); _active.Root.SetPositionAndRotation(pos, rot);
                Animate(_active, runner.Sim.Out, Time.deltaTime);
                SetTack(_active);
            }
            for (int i = 0; i < _ai.Count; i++) _ai[i].Pose(this);
        }

        // each moving node: its track's sample (a node has one driver, see extract_class_boats.mjs)
        void Animate(Model m, in SimOutput o, float dt)
        {
            float side = o.CrewSide < 0 ? -1 : 1;
            m.Side = m.Init ? m.Side + (side - m.Side) * (1 - Mathf.Exp(-dt / m.Tau)) : side; m.Init = true;
            float rud = Mathf.Clamp((float)(-o.RudderDeg * Math.PI / 180), -0.6f, 0.6f);
            int mode = o.CrewMode == CrewMode.Trapeze ? 2 : o.CrewMode == CrewMode.Hike ? 1 : 0;
            var tracks = m.Tracks;
            for (int k = 0; k < tracks.Count; k++)
            {
                var (node, t) = tracks[k];
                Trs x;
                switch (t.Driver)
                {
                    case 'A': x = Sample(t, (float)o.MainAngle); break;
                    case 'J': x = Sample(t, (float)o.JibAngle); break;
                    case 'R': x = Sample(t, rud); break;
                    case 'M': x = Sample(t, mode); break;
                    default:   // D: samples at side +1 and -1, blended by the smoothed side (scale / position are affine in it, boat.js)
                    {
                        float u = (1 - m.Side) * 0.5f; var a = t.S[0]; var b = t.S[1];
                        x = new Trs { p = Vector3.Lerp(a.p, b.p, u), q = Quaternion.Slerp(a.q, b.q, u), s = Vector3.Lerp(a.s, b.s, u) }; break;
                    }
                }
                Put(m.Nodes[node], x);
                if (t.Driver == 'J' && m.JibState == 0) InitJib(m, node, t, SailLoadOn() ? hobie16Jib : null);   // the first J track is the jib's group
            }
            var preview = SailPreview();
            if (m.Jib != null) { if (m.Jib.Load != null) m.Jib.Load.Override = preview; m.Jib.Update(o, dt); }
            if (!m.ClothTried) InitCloth(m, SailLoadOn() ? hobie16Main : null);
            for (int i = 0; i < m.Cloth.Count; i++) { if (m.Cloth[i].Load != null) m.Cloth[i].Load.Override = preview; m.Cloth[i].Update(o, dt); }
        }

        /// <summary>Fabric simulation for every baked fabric sail the procedural jib did not replace (wings stay rigid).</summary>
        static void InitCloth(Model m, SailLoadTuning gpu)
        {
            m.ClothTried = true;
            var jNodes = new List<Transform>();
            foreach (var (n, tr) in m.Tracks) if (tr.Driver == 'J') jNodes.Add(m.Nodes[n]);
            foreach (var sf in m.Sails)
            {
                var node = m.Nodes[sf.Node]; bool jib = false;
                foreach (var j in jNodes) if (node == j || node.IsChildOf(j)) { jib = true; break; }
                var c = ClassSailCloth.Create(node, sf.Rs, jib, m.Root.name, jib ? null : gpu);
                if (c != null) m.Cloth.Add(c);
            }
        }

        /// <summary>Swap the baked jib for the procedural furling jib (ClassJib): its corners come from the baked jib mesh, its group's origin is the tack.</summary>
        static void InitJib(Model m, int groupNode, Track t, SailLoadTuning gpu)
        {
            m.JibState = 2; int meshIdx = -1;
            foreach (var (n, tr) in m.Tracks) if (tr.Driver == 'J' && n != groupNode) { meshIdx = n; break; }
            if (meshIdx < 0 || m.Nodes[groupNode].parent == null) return;
            foreach (var x in m.Root.GetComponentsInChildren<Transform>(true)) if (x.name == ClassJib.ObjectName) Destroy(x.gameObject);   // a copy's twin of another model's jib
            var baked = m.Nodes[meshIdx].GetComponentsInChildren<MeshRenderer>(true); var mf = m.Nodes[meshIdx].GetComponentInChildren<MeshFilter>(true);
            if (baked.Length == 0 || mf == null || mf.sharedMesh == null || t.S.Length == 0) return;
            m.Jib = ClassJib.Create(m.Nodes[groupNode].parent, t.S[0].p, mf.sharedMesh, baked, m.Root.name == "hobie16", m.Root.name == "hobie16", m.Root.name == "hobie16" ? gpu : null);   // the Hobie 16 competition jib has a clear telltale window
            if (m.Jib != null) { m.JibState = 1; if (m.Root.name == "hobie16") AddStays(m, m.Nodes[groupNode].parent, m.Jib.Tack, m.Jib.Head); }
        }

        const string StaysName = "classStays";
        // the Hobie 16's bow tops: where the bridle wires start (boat-local, the glb hull's stems: x 2.45, 1.0 m off the centreline, just above the deck)
        static readonly Vector3 BowTopP = new Vector3(2.45f, 0.66f, 1.005f), BowTopS = new Vector3(2.45f, 0.66f, -1.005f);

        /// <summary>The forestay (the jib's tack up to the hounds) and the two bridle cables that run from the top of each bow to the tack, thin black-steel
        /// cylinders under the jib's parent. The bake has none of its own: without them the jib luff hung on nothing.</summary>
        static void AddStays(Model m, Transform parent, Vector3 tack, Vector3 head)
        {
            foreach (var x in m.Root.GetComponentsInChildren<Transform>(true)) if (x.name == StaysName)
            {   // the old stays' material goes with them (it is also in m.Mats, so FreeAssets frees the last one)
                var old = x.GetComponentInChildren<MeshRenderer>(true); if (old != null && old.sharedMaterial != null) { m.Mats.Remove(old.sharedMaterial); Destroy(old.sharedMaterial); }
                Destroy(x.gameObject);
            }
            var sh = Shader.Find("FoilLab/BoatLit"); if (sh == null) return;
            var mat = new Material(sh) { name = "class stays" }; m.Mats.Add(mat);
            var c = ((Color)new Color32(0x37, 0x41, 0x51, 255)).linear;
            mat.SetVector("_BaseColor", new Vector4(c.r, c.g, c.b, 1)); mat.SetFloat("_Roughness", 0.3f); mat.SetFloat("_Metalness", 0.85f); mat.SetFloat("_EnvIntensity", 1);
            BoatMaterialDetails.Set(mat, BoatMaterialDetails.Kind.Metal);
            var root = new GameObject(StaysName).transform; root.SetParent(parent, false);
            var cyl = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            void Wire(string n, Vector3 a, Vector3 b, float radius)
            {
                var d = b - a; float len = d.magnitude; if (len < 1e-3f) return;
                var go = new GameObject(n); go.transform.SetParent(root, false);
                go.transform.localPosition = (a + b) * 0.5f; go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d / len);
                go.transform.localScale = new Vector3(radius * 2f, len * 0.5f, radius * 2f);   // the built-in cylinder is 2 m tall, 1 m across
                go.AddComponent<MeshFilter>().sharedMesh = cyl; var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            Vector3 top = head + (head - tack).normalized * 0.25f;   // the stay carries on past the sail's head to the mast
            if (m.ShroudTops.Count > 0)
            {
                Vector3 w = Vector3.zero; foreach (var (t, tp) in m.ShroudTops) w += t.TransformPoint(tp);
                top = parent.InverseTransformPoint(w / m.ShroudTops.Count);
            }
            Wire("forestay", tack, top, 0.0032f);
            Wire("bridlePort", BowTopP, tack, 0.0032f);
            Wire("bridleStbd", BowTopS, tack, 0.0032f);
        }

        // ---- AI race boats: a CloneModel copy (same meshes and materials, so no new GPU data), posed from its own FoilSim.
        readonly List<AiInstance> _ai = new List<AiInstance>();

        /// <summary>A lightweight copy of a class model for an AI boat; null while that class has no baked model.</summary>
        public AiInstance CreateAi(string classId, Color accent) => CreateAi(classId, accent, true);

        /// <summary>As above; tint false keeps the class's own colours (PlayerMarina's boats moored in the guest slips).</summary>
        public AiInstance CreateAi(string classId, Color accent, bool tint)
        {
            var src = classId != null ? Ensure(classId) : null;
            if (src == null || src.Bare || _root == null) return null;
            var go = CloneModel(classId, _root); if (go == null) return null;
            // keep the class id as the root's name: the jib, sail cloth and stays key on it (m.Root.name == "hobie16"), and an AI copy needs them too
            var m = new Model { Root = go.transform, Rest = src.Rest, Tracks = src.Tracks, Tau = src.Tau, Nodes = new Transform[src.Nodes.Length] };
            for (int i = 0; i < src.Nodes.Length; i++)
            {
                var path = new List<int>(); for (var t = src.Nodes[i]; t != src.Root; t = t.parent) path.Add(t.GetSiblingIndex());
                var c = go.transform; for (int k = path.Count - 1; k >= 0; k--) c = c.GetChild(path[k]);
                m.Nodes[i] = c;
            }
            foreach (var sf in src.Sails)
            {   // the same sail faces on the copy (renderers found by path), so its main gets fabric simulation like the player's
                var f = new SailFaces { Node = sf.Node, SwapAt = sf.SwapAt, Front = sf.Front, Back = sf.Back, A = sf.A, B = sf.B, Height = sf.Height };
                foreach (var r in sf.Rs)
                {
                    var path = new List<int>(); for (var t = r.transform; t != src.Root; t = t.parent) path.Add(t.GetSiblingIndex());
                    var c = go.transform; for (int k = path.Count - 1; k >= 0 && c != null; k--) c = c.childCount > path[k] ? c.GetChild(path[k]) : null;
                    var mr = c != null ? c.GetComponent<MeshRenderer>() : null; if (mr != null) f.Rs.Add(mr);
                }
                m.Sails.Add(f);
            }
            var inst = new AiInstance(m, go);
            if (tint) Tint(go, accent);
            _ai.Add(inst); return inst;
        }

        /// <summary>An AI copy of a class with its own animated sailor: the bake's stand-in crew figures go.</summary>
        public void HideLocalCrew(AiInstance a, string classId)
        {
            var src = classId != null ? Ensure(classId) : null; if (src == null || a == null || a.Go == null) return;
            foreach (var r in src.LocalCrew)
            {
                var path = new List<int>(); for (var t = r.transform; t != src.Root; t = t.parent) path.Add(t.GetSiblingIndex());
                var c = a.Go.transform; for (int k = path.Count - 1; k >= 0 && c != null; k--) c = c.childCount > path[k] ? c.GetChild(path[k]) : null;
                var mr = c != null ? c.GetComponent<MeshRenderer>() : null; if (mr != null) mr.enabled = false;
            }
        }

        /// <summary>Repaint an AI copy's sails (the same geometry and textures, a different colour): main and jib separately. Cloth and jib renderers appear lazily, so call it again now and then.</summary>
        public void Recolor(AiInstance a, Color main, Color jib, Texture mainMap = null, Texture jibMap = null, Texture mainMapB = null, Texture jibMapB = null)
        {
            // a two-sided livery: whichever face shows the class's stock far-side texture takes the far-side print
            string cls = a?.Go != null ? a.Go.name : null;
            var stockB = mainMapB != null ? SailLivery.Texture(cls, false, true) : null;
            var stockBJib = jibMapB != null ? SailLivery.Texture(cls, true, true) : null;
            if (a == null || a.Go == null) return;
            // sails with a load driver (the fabric main, the furling jib) take the colour through the driver, which rewrites their block every frame
            void Drive(SailLoadDriver d, Color want, Texture map, Texture mapB, Texture stock)
            {
                if (d == null) return;
                d.Tinted = true; d.TintMap = map; d.TintMapB = mapB; d.StockB = stock; d.Tint = map != null ? Color.white : Color.Lerp(Color.white, want, 0.88f);
            }
            Drive(a.M.Jib?.Load, jib, jibMap, jibMapB, stockBJib);
            foreach (var c in a.M.Cloth) Drive(c?.Load, main, mainMap, mainMapB, stockB);
            var mpb = new MaterialPropertyBlock();
            foreach (var r in a.Go.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.gameObject.name.ToLowerInvariant(), pn = r.transform.parent != null ? r.transform.parent.name.ToLowerInvariant() : "";
                if (n.Contains("pane") || n.Contains("window") || n.Contains("roll")) continue;
                bool isJib = n.Contains("jib") || pn.Contains("jib"), isMain = n.Contains("sail") || n.Contains("main") || pn.Contains("main") || pn.Contains("sail");
                if (!isJib && !isMain) continue;
                var mat = r.sharedMaterial; if (mat == null || !mat.HasProperty("_BaseColor")) continue;
                var want = isJib ? jib : main;
                var map = isJib ? jibMap : mainMap;
                if (mat.HasProperty("_BaseMap"))
                {
                    var shown = mat.GetTexture("_BaseMap");
                    if (!isJib && stockB != null && shown == stockB) map = mainMapB;
                    if (isJib && stockBJib != null && shown == stockBJib) map = jibMapB;
                }
                if (!r.enabled && mat.HasProperty("_BaseColor") && !n.Contains("hull")) r.enabled = true;   // a sail must never stay hidden on the copy
                r.GetPropertyBlock(mpb);
                if (map != null && mat.HasProperty("_BaseMap")) { mpb.SetTexture("_BaseMap", map); mpb.SetColor("_BaseColor", Color.white); }   // a printed sail: the painted texture over the cloth's own geometry
                else mpb.SetColor("_BaseColor", Color.Lerp(mat.GetColor("_BaseColor"), want, 0.88f));
                r.SetPropertyBlock(mpb); mpb.Clear();
            }
        }

        public void RemoveAi(AiInstance a) { if (a == null) return; _ai.Remove(a); a.M.Jib?.Dispose(); if (a.Go != null) Destroy(a.Go); }

        static void Tint(GameObject go, Color accent)
        {
            var mpb = new MaterialPropertyBlock();
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.gameObject.name.ToLowerInvariant();
                float k = n.Contains("sail") || n.Contains("main") || n.Contains("jib") || n.Contains("wing") ? 0.9f : n.StartsWith("hull") ? 0.4f : 0f;
                var mat = r.sharedMaterial; if (k <= 0 || mat == null || !mat.HasProperty("_BaseColor")) continue;
                var c = Color.Lerp(mat.GetColor("_BaseColor"), accent, k);
                r.GetPropertyBlock(mpb); mpb.SetColor("_BaseColor", c); r.SetPropertyBlock(mpb); mpb.Clear();
            }
        }

        /// <summary>One AI boat's view: its pose is pushed once per fixed step and interpolated per frame.</summary>
        public sealed class AiInstance
        {
            internal readonly Model M; public readonly GameObject Go; FoilSim _sim;
            Vector3 _p0, _p1; Quaternion _r0 = Quaternion.identity, _r1 = Quaternion.identity; bool _have;
            internal AiInstance(Model m, GameObject go) { M = m; Go = go; }
            public void Bind(FoilSim sim) { _sim = sim; _have = false; }
            public void Push(in SimOutput o)
            {
                _p0 = _p1; _r0 = _r1; SimToUnity.BoatPose(o, out _p1, out _r1);
                if (!_have) { _p0 = _p1; _r0 = _r1; _have = true; }
            }
            internal void Pose(ClassBoatView v)
            {
                if (_sim == null || !_have || Go == null) return;
                float a = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
                M.Root.SetPositionAndRotation(Vector3.LerpUnclamped(_p0, _p1, a), Quaternion.SlerpUnclamped(_r0, _r1, a));
                v.Animate(M, _sim.Out, Time.deltaTime);
            }
        }
    }
}
