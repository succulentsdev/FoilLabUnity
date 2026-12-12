// ClassBoatView.cs — the class boats' own models (phase 7a): classBoats.js's hobie16, nacra17, ilca, 49er, skiff18, imoca, ac75, ac50 and
// jclass, baked by unity/tools/extract_class_boats.mjs as a node tree (meshes hang off the nodes that move) with a track per moving node:
// the node's matrix relative to its animated parent sampled from the real update(S) at each driver value (A mainAngle, J jibAngle,
// R rudder, M crew mode, D crew side). The view poses its root from the runner, picks the track samples from the sim's output and
// plays them: A / J / R interpolate between samples (slerp, except where the sail's z-scale flips sign: nearest), M picks, D blends the
// +1 and -1 samples by the model's smoothed side (time constant `tau`, measured from boat.js). Not for the Hobie 14 (BoatBakeView).
// Sail cloth: classBoats.js's sailMat canvases come baked as textures (front and back faces, the back's lettering mirrored); like its setTack,
// the two faces trade maps when the sail's node flips to the other tack, so the lettering reads right from either side (extra face / swapAt).
// Differences from classBoats.js: materials are FoilLab/BoatLit from the bake (no refraction pass, no nets' transparency), no first-person
// helm hide, AC foil flaps and the J-class / IMOCA extras that update(S) drives beyond the five drivers above stay at their rest pose.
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

        [Serializable] sealed class NodeInfo { public string name; public int parent; public float[] rest; }
        [Serializable] sealed class TrackInfo { public int node; public string driver; public float[] xs; public float[][] ms; }
        [Serializable] sealed class Root { public NodeInfo[] nodes; public TrackInfo[] tracks; public float tau; }
        [Serializable] sealed class Extra { public int node; public int face = -1; public int swapAt = -1; }
        [Serializable] sealed class MapInfo { public int map = -1; }
        // a sail's [front, back] pair: face 0 shows map A and face 1 map B, traded while the node's z scale has the sign swapAt
        internal sealed class SailFaces { public int Node, SwapAt; public Material Front, Back; public Texture A, B; public bool Swapped; }

        internal struct Trs { public Vector3 p; public Quaternion q; public Vector3 s; }
        internal sealed class Track { public char Driver; public float[] Xs; public Trs[] S; }
        internal sealed class Model
        {
            public Transform Root; public Transform[] Nodes; public Trs[] Rest; public List<(int node, Track t)> Tracks = new List<(int, Track)>(); public float Tau;
            public float Side = 1; public bool Init;
            public MeshRenderer[] JibR; public bool JibShown = true; public int JibNode = -1;   // the jib's renderers (furl hides them)
            public bool Bare, HasGlb;   // Bare: no bake for the class, only a posed root for its glb (GlbBoatView)
            public readonly List<MeshRenderer> BakedRenderers = new List<MeshRenderer>();
            public readonly List<SailFaces> Sails = new List<SailFaces>();
        }

        readonly Dictionary<string, Model> _models = new Dictionary<string, Model>();
        readonly List<Mesh> _meshes = new List<Mesh>(); readonly List<Material> _mats = new List<Material>(); readonly List<Texture2D> _texs = new List<Texture2D>();
        readonly List<MeshRenderer> _fpHidden = new List<MeshRenderer>();
        Transform _root; Model _active; string _activeId;

        /// <summary>True while a class boat's own model is shown (BoatDebugView hides its stand-in then).</summary>
        public bool ReplacesDebug => _active != null && (!_active.Bare || _active.HasGlb);
        /// <summary>The shown model is a glb alone (no bake): it brings hull and rig, the stand-in keeps the sails and foils.</summary>
        public bool GlbOnly => _active != null && _active.Bare && _active.HasGlb;

        /// <summary>The shown class model's root (null when none): GlbBoatView hangs the glb hull on it.</summary>
        public Transform ActiveRoot => _active?.Root;

        /// <summary>GlbBoatView: a glb now hangs on the active root; the stand-in drops the parts it replaces.</summary>
        public void GlbLoaded()
        {
            if (_active == null) return;
            _active.HasGlb = true;
            var dbg = GetComponent<BoatDebugView>(); if (dbg != null) dbg.RebuildIfNeeded();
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

        void OnEnable() { if (runner != null) runner.Rebuilt += Refresh; }
        void OnDisable() { if (runner != null) runner.Rebuilt -= Refresh; }
        void Awake() { Build(); }
        void Start() { Refresh(); }
        void OnDestroy() { foreach (var m in _meshes) if (m != null) Destroy(m); foreach (var m in _mats) if (m != null) Destroy(m); foreach (var t in _texs) if (t != null) Destroy(t); }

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

        void Build()
        {
            if (bakes == null || bakes.Length == 0) return;
            var shader = boatShader != null ? boatShader : Shader.Find("FoilLab/BoatLit");
            _root = new GameObject("ClassBoat").transform; _root.SetParent(transform, false);
            foreach (var ta in bakes)
            {
                if (ta == null || !ta.name.StartsWith("class-")) continue;
                string id = ta.name.Substring(6);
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
                var mats = new Material[B.Materials.Count]; var texs = new Texture2D[B.Textures.Count];
                Texture MapOf(int mat)
                {
                    int i = JsonUtility.FromJson<MapInfo>(B.Materials[mat].json).map;
                    if (i < 0 || i >= texs.Length) return null;
                    return texs[i] ?? (texs[i] = BoatBakeView.Tex(B.Textures[i], _texs));
                }
                foreach (var e in B.Meshes)
                {
                    var ex = JsonUtility.FromJson<Extra>(e.Extra);
                    var go = new GameObject(e.Name); go.transform.SetParent(m.Nodes[ex != null ? ex.node : 0], false);
                    go.AddComponent<MeshFilter>().sharedMesh = BoatBakeView.BuildMesh(e, _meshes);
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mats[e.Material] ?? (mats[e.Material] = BoatBakeView.Mat(shader, B.Materials[e.Material], _mats, MapOf(e.Material)));
                    if (ex != null && ex.face >= 0)
                    {   // the sail's two faces (front, back) come as two entries on the same node; pair them up by node
                        var sf = m.Sails.Find(q => q.Node == ex.node) ?? AddSail(m, ex);
                        if (ex.face == 0) { sf.Front = mr.sharedMaterial; sf.A = MapOf(e.Material); } else { sf.Back = mr.sharedMaterial; sf.B = MapOf(e.Material); }
                    }
                    mr.shadowCastingMode = (e.Flags & TerrainBake.Flags.CastShadow) != 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    mr.receiveShadows = (e.Flags & TerrainBake.Flags.ReceiveShadow) != 0;
                    m.BakedRenderers.Add(mr);
                }
                for (int i = 0; i < m.Nodes.Length; i++) Put(m.Nodes[i], m.Rest[i]);
                SetTack(m);
                m.Root.gameObject.SetActive(false);
                _models[id] = m;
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
                if (_fpHidden[i] != null) _fpHidden[i].enabled = true;
            _fpHidden.Clear();
        }

        /// <summary>Hides small non-GLB baked meshes right around the helm camera eye so crew head/cap never blocks FPV.</summary>
        public void SetFirstPersonOcclusion(bool active, Vector3 eyeWorldU)
        {
            RestoreFirstPersonOcclusion();
            if (!active || _active == null || _active.Bare || _active.Root == null) return;
            const float maxDistSq = 0.55f * 0.55f;
            var renderers = _active.BakedRenderers;
            for (int i = 0; i < renderers.Count; i++)
            {
                var mr = renderers[i];
                if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                var b = mr.bounds;
                if (b.size.magnitude < 1.2f && (b.center - eyeWorldU).sqrMagnitude < maxDistSq)
                {
                    mr.enabled = false;
                    _fpHidden.Add(mr);
                }
            }
        }

        void Refresh()
        {
            RestoreFirstPersonOcclusion();
            string id = runner != null && runner.Sim != null ? runner.Sim.Boat.Id : null;
            foreach (var kv in _models) kv.Value.Root.gameObject.SetActive(false);
            _active = id != null && _models.TryGetValue(id, out var m) ? m : null; _activeId = id;
            if (_active == null && id != null && id != "hobie")
            {   // no bake for this class: an empty posed root, so its glb (if the manifest has one) has somewhere to hang
                if (_root == null) { _root = new GameObject("ClassBoat").transform; _root.SetParent(transform, false); }
                var bare = new Model { Bare = true, Tau = 0.3f, Nodes = new Transform[0], Rest = new Trs[0] };
                bare.Root = new GameObject(id).transform; bare.Root.SetParent(_root, false);
                _models[id] = _active = bare;
            }
            if (_active != null) { _active.Root.gameObject.SetActive(true); _active.Init = false; }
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
                if (t.Driver == 'J' && (m.JibNode < 0 || m.JibNode == node))
                {   m.JibNode = node;   // the first J node is the jib's group (its mesh child inherits the scale)
                      // jib furl: the roller-furled cloth winds onto the forestay, so the chord (local x, the foot) shrinks toward the tack; gone when fully furled
                    if (m.JibR == null) m.JibR = m.Nodes[node].GetComponentsInChildren<MeshRenderer>(true);
                    float f = Mathf.Clamp01((float)o.JibFurl); x.s.x *= Mathf.Max(f, 0.02f);
                    bool show = f > 0.02f; if (m.JibShown != show) { m.JibShown = show; for (int r = 0; r < m.JibR.Length; r++) if (m.JibR[r] != null) m.JibR[r].enabled = show; }
                }
                Put(m.Nodes[node], x);
            }
            SetTack(m);
        }

        // ---- AI race boats: a clone of the class model (same meshes and materials, so no new GPU data), posed from its own FoilSim.
        readonly List<AiInstance> _ai = new List<AiInstance>();

        /// <summary>A lightweight copy of the player's class model for an AI boat; null while that class has no baked model.</summary>
        public AiInstance CreateAi(string classId, Color accent)
        {
            if (classId == null || !_models.TryGetValue(classId, out var src) || src.Bare || src.Root == null) return null;
            var go = Instantiate(src.Root.gameObject, _root); go.name = "AI " + classId; go.SetActive(true);
            var m = new Model { Root = go.transform, Rest = src.Rest, Tracks = src.Tracks, Tau = src.Tau, Nodes = new Transform[src.Nodes.Length] };
            for (int i = 0; i < src.Nodes.Length; i++) m.Nodes[i] = Remap(src.Root, go.transform, src.Nodes[i]);
            for (int i = 0; i < m.Nodes.Length; i++) Put(m.Nodes[i], m.Rest[i]);
            var inst = new AiInstance(m, go);
            Tint(go, accent);
            _ai.Add(inst); return inst;
        }

        public void RemoveAi(AiInstance a) { if (a == null) return; _ai.Remove(a); if (a.Go != null) Destroy(a.Go); }
        public void ClearAi() { for (int i = _ai.Count - 1; i >= 0; i--) if (_ai[i].Go != null) Destroy(_ai[i].Go); _ai.Clear(); }

        static Transform Remap(Transform srcRoot, Transform dstRoot, Transform n)
        {
            var path = new List<int>();
            for (var t = n; t != srcRoot; t = t.parent) path.Add(t.GetSiblingIndex());
            var d = dstRoot; for (int i = path.Count - 1; i >= 0; i--) d = d.GetChild(path[i]);
            return d;
        }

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
