// Drives the moving parts a boat glb carries as named nodes, so the glb's own hardware replaces HardwareAnimator's procedural stand-ins:
//   "Tiller"        child of Pivot_Rudder, pivots on the rudder stock axis (yaw follows the rudder, same mapping as the procedural bar)
//   "Pivot_Rudder", "Pivot_Rudder_Port", "Pivot_Rudder_Stbd"
//                   the rudder stock pivots (blade, casting and any tiller under them): yawed by the same rudder angle, so the glb's
//                   rudders steer instead of sitting static next to the bake's swinging rudder. Owns(classId, "Pivot_Rudder") tells
//                   ClassBoatView to hide the bake's R-track rudder meshes; a glb without these pivots leaves the bake rudder drawn.
//                   Pivot_Rudder_Kickup_* is a child hinge, not a stock pivot, and is deliberately not matched.
//   "Furler_Drum"   spins about the forestay with Out.JibFurl (furlerTurns turns, unfurled to furled)
//   "Pivot_Boom"    with a "GlbMainsail" child (the Moth): yawed about the gooseneck by Out.MainAngle, the sail mirrored in z to put its camber
//                   to leeward; BoatDebugView then drops its stand-in sail
//   "Pivot_Jib"     with a "GlbJib" child (the J-class genoa): yawed by Out.JibAngle about its own up axis, which the glb aims along the headstay,
//                   the jib's camber mirrored to leeward like the main's. Owns(classId, "Pivot_Jib") tells ClassBoatView to drop the bake's jib.
// Added by GlbBoatView after a glb loads. Static Owns() lets HardwareAnimator skip a part the glb already draws.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    [DefaultExecutionOrder(-10)]   // poses the tiller / rudders / crossbar before SailorRigController (0) reads them and aims the extension at his hand
    public sealed class GlbHardwareDriver : MonoBehaviour
    {
        const float FurlerTurns = 8f;

        static readonly Dictionary<string, HashSet<string>> _owned = new Dictionary<string, HashSet<string>>();

        /// <summary>True when the loaded glb for this class draws and animates the named node itself.</summary>
        public static bool Owns(string classId, string node) => classId != null && _owned.TryGetValue(classId, out var s) && s.Contains(node);

        /// <summary>The driver on the loaded glb (null when none is loaded).</summary>
        public static GlbHardwareDriver Active { get; private set; }

        SimRunner _runner; string _classId; FoilLab.Sim.FoilSim _aiSim;   // _aiSim: drives an AI boat's copy from its own sim (the player's driver owns the statics)
        public string ClassId => _classId;
        public bool IsAi => _aiSim != null;

        // ---- the grabbable tiller: the tiller arm (TillerBar) and the rudder castings. CatamaranCrewController asks for their bounds to test
        // "looking at it", and lights a faint box outline round each (they sit under the rudder pivots, so the outline yaws with the rudder).
        readonly List<Renderer> _grab = new List<Renderer>();
        readonly List<LineRenderer> _outline = new List<LineRenderer>();
        Material _outlineMat;
        int _highlight;   // 0 off, 1 faint (the tiller is in reach of a walking crew), 2 strong (looked at)
        float _highlightBlend;
        public bool HasTillerGrab => _grab.Count > 0;

        /// <summary>World bounds of the tiller arm and rudder castings.</summary>
        public bool TillerGrabBounds(out Bounds b)
        {
            b = default; bool any = false;
            foreach (var r in _grab)
            {
                if (r == null) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }

        public void SetTillerHighlight(int level) => _highlight = level;

        void BuildTillerGrab(Transform root)
        {
            var bar = Find(root, "TillerBar") ?? _tiller;
            var groups = new List<Transform>();
            if (bar != null) groups.Add(bar);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("RudderCasting") || t.name.StartsWith("TillerArm_")) groups.Add(t);
            if (groups.Count == 0) return;

            var sh = Shader.Find("FoilLab/UnlitAdditive");
            if (sh != null) _outlineMat = new Material(sh) { color = new Color(1f, 0.72f, 0.28f, 0f) };
            foreach (var g in groups)
            {
                var rends = g.GetComponentsInChildren<Renderer>(true);
                bool any = false; var box = new Bounds();
                foreach (var r in rends)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    _grab.Add(r);
                    var mb = mf.sharedMesh.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        var p = g.InverseTransformPoint(r.transform.TransformPoint(corner));
                        if (!any) { box = new Bounds(p, Vector3.zero); any = true; } else box.Encapsulate(p);
                    }
                }
                if (!any || _outlineMat == null) continue;
                box.Expand(0.03f);
                Vector3 c = box.center, e = box.extents;
                Vector3 P(int x, int y, int z) => c + new Vector3(x * e.x, y * e.y, z * e.z);
                // one continuous path over all 12 edges of the box
                var path = new[] { P(-1,-1,-1), P(1,-1,-1), P(1,-1,1), P(-1,-1,1), P(-1,-1,-1), P(-1,1,-1), P(1,1,-1), P(1,-1,-1), P(1,-1,1), P(1,1,1),
                                   P(-1,1,1), P(-1,-1,1), P(-1,1,1), P(-1,1,-1), P(1,1,-1), P(1,1,1) };
                var go = new GameObject("TillerOutline"); go.transform.SetParent(g, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = false; lr.positionCount = path.Length; lr.SetPositions(path);
                lr.startWidth = lr.endWidth = 0.014f; lr.numCornerVertices = 2;
                lr.sharedMaterial = _outlineMat; lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                lr.enabled = false;
                _outline.Add(lr);
            }
        }
        Transform _tiller, _furler, _boom, _mainsail, _jibPivot, _jib;
        Quaternion _tiller0, _furler0, _boom0, _jib0;
        float _jibSide = 1f;
        readonly List<Transform> _sailParts = new List<Transform>();
        float _sailSide = 1f;   // GlbMainsail's z scale: its camber is modelled bulging to +z (starboard) and mirrored when the clew is to port
        /// <summary>The glb draws its own mainsail (GlbMainsail under Pivot_Boom), so the stand-in sail is not needed.</summary>
        public bool DrawsMainsail => _mainsail != null;
        readonly List<(Transform t, Quaternion rest)> _rudders = new List<(Transform, Quaternion)>();
        bool _tillerUnderRudder;   // the driven pivot already carries the tiller: yawing both would double the angle

        /// <summary>Find the driven nodes under holder; returns false (and adds nothing) when the glb has none.</summary>
        public static bool Attach(GameObject holder, SimRunner runner, string classId, FoilLab.Sim.FoilSim aiSim = null)
        {
            Transform tiller = Find(holder.transform, "Tiller"), furler = Find(holder.transform, "Furler_Drum");
            var rudders = FindRudderPivots(holder.transform);
            Transform mainsail = Find(holder.transform, "GlbMainsail"), boom = mainsail != null ? mainsail.parent : null;   // the sail hangs off Pivot_Boom
            if (boom != null && boom.name != "Pivot_Boom") boom = mainsail = null;
            Transform jib = Find(holder.transform, "GlbJib"), jibPivot = jib != null ? jib.parent : null;   // the genoa hangs off Pivot_Jib, at the tack
            if (jibPivot != null && jibPivot.name != "Pivot_Jib") jibPivot = jib = null;
            if (tiller == null && furler == null && rudders.Count == 0 && boom == null && jibPivot == null) return false;
            var d = holder.AddComponent<GlbHardwareDriver>();
            d._runner = runner; d._classId = classId; d._tiller = tiller; d._furler = furler; d._aiSim = aiSim;
            d._boom = boom; d._mainsail = mainsail; d._jibPivot = jibPivot; d._jib = jib;
            if (jibPivot != null) d._jib0 = jibPivot.localRotation;
            if (boom != null)
            {
                d._boom0 = boom.localRotation;
                foreach (Transform t in boom) if (t.name == "GlbMainsail" || t.name.StartsWith("GlbSail")) d._sailParts.Add(t);   // battens, rings, headboard mirror with the cloth
            }
            if (tiller != null) d._tiller0 = tiller.localRotation;
            if (furler != null) d._furler0 = furler.localRotation;
            foreach (var r in rudders) d._rudders.Add((r, r.localRotation));
            d.SplitTillerLinkage(holder.transform);
            if (aiSim != null) return true;   // an AI boat's copy: no tiller grab, no ownership of the class's nodes, no rebuild of the procedural hardware
            d.BuildTillerGrab(holder.transform);
            Active = d;
            if (tiller != null && !d._barSplit) foreach (var r in rudders) if (tiller.IsChildOf(r)) d._tillerUnderRudder = true;
            if (!_owned.TryGetValue(classId, out var set)) _owned[classId] = set = new HashSet<string>();
            if (tiller != null) set.Add("Tiller");
            if (furler != null) set.Add("Furler_Drum");
            if (rudders.Count > 0) set.Add("Pivot_Rudder");
            if (boom != null) set.Add("Pivot_Boom");
            if (jibPivot != null) set.Add("Pivot_Jib");
            var hw = FindFirstObjectByType<HardwareAnimator>();
            if (hw != null) hw.RebuildNow();   // drop the procedural tiller / drum the glb now covers
            return true;
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        /// <summary>The glb's rudder stock pivots, exact names only (Pivot_Rudder_Kickup_* hinges and blade nodes stay children).
        /// A pivot nested under another matched pivot is dropped, so no subtree is yawed twice.</summary>
        static List<Transform> FindRudderPivots(Transform root)
        {
            var found = new List<Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == "Pivot_Rudder" || t.name == "Pivot_Rudder_Port" || t.name == "Pivot_Rudder_Stbd") found.Add(t);
            found.RemoveAll(t => found.Exists(o => o != t && t.IsChildOf(o)));
            return found;
        }

        // ---- tiller linkage. The glb bakes both tiller arms and the crossbar into ONE mesh (TillerBar) under the port rudder pivot, so yawing
        // that pivot swings the starboard arm about the PORT stock and it leaves the starboard casting. Split the mesh into its connected
        // pieces: each arm goes under its own stock pivot, the crossbar (+ ball joints) stays free and translates with the arm ends
        // (a parallelogram linkage: both rudders turn the same angle, the bar stays parallel to the transom).
        Transform _bar, _barParent, _armPivot;
        Vector3 _barRestLocal, _armEndLocal, _armEndParent0;   // in the boat holder's space: world constants go stale the moment the boat moves or turns
        bool _barSplit;

        void SplitTillerLinkage(Transform root)
        {
            var bar = Find(root, "TillerBar");
            Transform port = null, stbd = null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            { if (t.name == "Pivot_Rudder_Port") port = t; else if (t.name == "Pivot_Rudder_Stbd") stbd = t; }
            if (bar == null || port == null || stbd == null || !bar.IsChildOf(port)) return;
            var mf = bar.GetComponent<MeshFilter>(); var mr = bar.GetComponent<MeshRenderer>();
            if (mf == null || mr == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;

            var src = mf.sharedMesh; var verts = src.vertices; var norms = src.normals; var uvs = src.uv;
            int n = verts.Length; var uf = new int[n]; for (int i = 0; i < n; i++) uf[i] = i;
            int Fd(int a) { while (uf[a] != a) { uf[a] = uf[uf[a]]; a = uf[a]; } return a; }
            var tris = src.triangles;
            for (int i = 0; i < tris.Length; i += 3) { int a = Fd(tris[i]), b = Fd(tris[i + 1]), c = Fd(tris[i + 2]); uf[b] = a; uf[Fd(c)] = a; }

            Vector3 stockP = port.position, stockS = stbd.position;
            float Plan(Vector3 w, Vector3 s) { var d = w - s; d.y = 0f; return d.magnitude; }
            // component -> nearest stock distance of any vertex; arms and root bosses reach the stock, the crossbar and its balls do not
            var minP = new Dictionary<int, float>(); var minS = new Dictionary<int, float>();
            for (int i = 0; i < n; i++)
            {
                int r = Fd(i); var w = bar.TransformPoint(verts[i]);
                float dp = Plan(w, stockP), ds = Plan(w, stockS);
                minP[r] = minP.TryGetValue(r, out var a) ? Mathf.Min(a, dp) : dp;
                minS[r] = minS.TryGetValue(r, out var b) ? Mathf.Min(b, ds) : ds;
            }
            const float Reach = 0.09f;
            var side = new int[n];   // 0 crossbar, 1 port arm, 2 stbd arm
            bool anyP = false, anyS = false;
            for (int i = 0; i < n; i++)
            {
                int r = Fd(i);
                side[i] = minP[r] < Reach && minP[r] <= minS[r] ? 1 : minS[r] < Reach ? 2 : 0;
                if (side[i] == 1) anyP = true; else if (side[i] == 2) anyS = true;
            }
            if (!anyP || !anyS) return;

            Mesh Sub(int which, Transform frame)
            {
                var map = new int[n]; for (int i = 0; i < n; i++) map[i] = -1;
                var v = new List<Vector3>(); var nn = new List<Vector3>(); var uu = new List<Vector2>(); var tt = new List<int>();
                for (int i = 0; i < tris.Length; i += 3)
                {
                    if (side[tris[i]] != which) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int o = tris[i + k];
                        if (map[o] < 0)
                        {
                            map[o] = v.Count;
                            v.Add(frame.InverseTransformPoint(bar.TransformPoint(verts[o])));
                            if (norms.Length == n) nn.Add(frame.InverseTransformDirection(bar.TransformDirection(norms[o])));
                            if (uvs.Length == n) uu.Add(uvs[o]);
                        }
                        tt.Add(map[o]);
                    }
                }
                var m = new Mesh { name = src.name + "_" + which }; m.SetVertices(v);
                if (nn.Count == v.Count) m.SetNormals(nn); if (uu.Count == v.Count) m.SetUVs(0, uu);
                m.SetTriangles(tt, 0); if (nn.Count != v.Count) m.RecalculateNormals(); m.RecalculateBounds();
                return m;
            }
            GameObject Piece(string nm, Transform parent, Mesh m)
            {
                var go = new GameObject(nm); go.layer = bar.gameObject.layer; go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = mr.sharedMaterials;
                r.shadowCastingMode = mr.shadowCastingMode; r.receiveShadows = mr.receiveShadows;
                return go;
            }
            Piece("TillerArm_Port", port, Sub(1, port));
            Piece("TillerArm_Stbd", stbd, Sub(2, stbd));

            // the arm end that carries the crossbar: the port arm's vertex farthest from its stock
            float far = -1f; Vector3 end = default;
            for (int i = 0; i < n; i++)
                if (side[i] == 1) { var w = bar.TransformPoint(verts[i]); float d = Plan(w, stockP); if (d > far) { far = d; end = w; } }

            var crossbar = Sub(0, bar);   // stays in the bar's own frame
            // crossbar keeps the glb node (and the Tiller child), moved out from under the yawing port pivot
            bar.GetComponent<MeshFilter>().sharedMesh = crossbar;
            _barParent = port.parent; _bar = bar;
            bar.SetParent(_barParent, true);
            _barRestLocal = bar.localPosition; _armPivot = port;
            _armEndLocal = port.InverseTransformPoint(end); _armEndParent0 = _barParent.InverseTransformPoint(end);
            _barSplit = true;
        }

        void OnDestroy()
        {
            if (_aiSim == null && _classId != null) _owned.Remove(_classId);
            if (Active == this) Active = null;
            if (_outlineMat != null) Destroy(_outlineMat);
        }

        void UpdateOutline()
        {
            if (_outline.Count == 0 || _outlineMat == null) return;
            float target = _highlight == 2 ? 1f : _highlight == 1 ? 0.35f : 0f;
            _highlightBlend += (target - _highlightBlend) * (1f - Mathf.Exp(-10f * Time.deltaTime));
            bool on = _highlightBlend > 0.02f;
            if (on)
            {
                float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 4f);
                _outlineMat.color = new Color(1f, 0.72f, 0.28f, 0.55f * _highlightBlend * pulse);
            }
            foreach (var lr in _outline) if (lr != null && lr.enabled != on) lr.enabled = on;
        }

        void LateUpdate()
        {
            UpdateOutline();
            var sim = _aiSim ?? (_runner != null ? _runner.Sim : null);
            if (sim == null || !gameObject.activeInHierarchy) return;
            var o = sim.Out; var c = sim.Ctl;
            if (_tiller != null || _rudders.Count > 0)
            {
                // same angle and clamp as the bake's R track (ClassBoatView.Animate) and the procedural tiller
                float yaw = Mathf.Clamp(-(float)o.RudderDeg * Mathf.Deg2Rad, -0.6f, 0.6f);
                var q = SimToUnity.YawLocal(yaw);
                foreach (var (t, rest) in _rudders) if (t != null) t.localRotation = rest * q;
                if (_barSplit && _bar != null) _bar.localPosition = _barRestLocal + (_barParent.InverseTransformPoint(_armPivot.TransformPoint(_armEndLocal)) - _armEndParent0);
                if (_tiller != null && !_tillerUnderRudder && (_tiller.parent == null || _tiller.parent.name != "TillerExtPivot")) _tiller.localRotation = _tiller0 * q;   // a sailor welds the extension to the crossbar through a pivot object and swings it himself
            }
            if (_furler != null)
            {
                float furl = 1f - Mathf.Clamp01((float)o.JibFurl);
                _furler.localRotation = _furler0 * Quaternion.AngleAxis(furl * FurlerTurns * 360f, Vector3.up);
            }
            if (_boom != null)
            {
                // boom (and the sail on it) swung to the sheet angle, as BoatDebugView's stand-in main: clew at sim z = foot·sin(MainAngle)
                double am = o.MainAngle;
                _boom.localRotation = _boom0 * SimToUnity.YawLocal(am);
                // camber to leeward, the side the clew is on; held through the centreline so it does not flicker head to wind. Inside the glb
                // (glTFast's x flip, before the holder's 180 degree turn) node-local +z is glTF +z, the sim's +z: not mirrored like world z
                float clewZ = (float)System.Math.Sin(am);
                if (Mathf.Abs(clewZ) > 0.02f) _sailSide = Mathf.Sign(clewZ);
                foreach (var t in _sailParts) { var s = t.localScale; if (s.z != _sailSide * Mathf.Abs(s.z)) { s.z = _sailSide * Mathf.Abs(s.z); t.localScale = s; } }
            }
            if (_jibPivot != null)
            {   // the genoa turns about the headstay (Pivot_Jib's local up) by the jib sheet angle, camber to the clew's side
                double aj = o.JibAngle;
                _jibPivot.localRotation = _jib0 * SimToUnity.YawLocal(aj);
                float jibClewZ = (float)System.Math.Sin(aj);
                if (Mathf.Abs(jibClewZ) > 0.02f) _jibSide = Mathf.Sign(jibClewZ);
                var js = _jib.localScale; if (js.z != _jibSide * Mathf.Abs(js.z)) { js.z = _jibSide * Mathf.Abs(js.z); _jib.localScale = js; }
            }
        }
    }
}
