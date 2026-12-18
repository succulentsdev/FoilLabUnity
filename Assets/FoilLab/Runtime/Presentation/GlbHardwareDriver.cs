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
// Added by GlbBoatView after a glb loads. Static Owns() lets HardwareAnimator skip a part the glb already draws.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public sealed class GlbHardwareDriver : MonoBehaviour
    {
        const float FurlerTurns = 8f;

        static readonly Dictionary<string, HashSet<string>> _owned = new Dictionary<string, HashSet<string>>();

        /// <summary>True when the loaded glb for this class draws and animates the named node itself.</summary>
        public static bool Owns(string classId, string node) => classId != null && _owned.TryGetValue(classId, out var s) && s.Contains(node);

        /// <summary>The driver on the loaded glb (null when none is loaded).</summary>
        public static GlbHardwareDriver Active { get; private set; }

        SimRunner _runner; string _classId;
        public string ClassId => _classId;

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
                if (t.name.StartsWith("RudderCasting")) groups.Add(t);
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
        Transform _tiller, _furler, _boom, _mainsail;
        Quaternion _tiller0, _furler0, _boom0;
        readonly List<Transform> _sailParts = new List<Transform>();
        float _sailSide = 1f;   // GlbMainsail's z scale: its camber is modelled bulging to +z (starboard) and mirrored when the clew is to port
        /// <summary>The glb draws its own mainsail (GlbMainsail under Pivot_Boom), so the stand-in sail is not needed.</summary>
        public bool DrawsMainsail => _mainsail != null;
        readonly List<(Transform t, Quaternion rest)> _rudders = new List<(Transform, Quaternion)>();
        bool _tillerUnderRudder;   // the driven pivot already carries the tiller: yawing both would double the angle

        /// <summary>Find the driven nodes under holder; returns false (and adds nothing) when the glb has none.</summary>
        public static bool Attach(GameObject holder, SimRunner runner, string classId)
        {
            Transform tiller = Find(holder.transform, "Tiller"), furler = Find(holder.transform, "Furler_Drum");
            var rudders = FindRudderPivots(holder.transform);
            Transform mainsail = Find(holder.transform, "GlbMainsail"), boom = mainsail != null ? mainsail.parent : null;   // the sail hangs off Pivot_Boom
            if (boom != null && boom.name != "Pivot_Boom") boom = mainsail = null;
            if (tiller == null && furler == null && rudders.Count == 0 && boom == null) return false;
            var d = holder.AddComponent<GlbHardwareDriver>();
            d._runner = runner; d._classId = classId; d._tiller = tiller; d._furler = furler;
            d._boom = boom; d._mainsail = mainsail;
            if (boom != null)
            {
                d._boom0 = boom.localRotation;
                foreach (Transform t in boom) if (t.name == "GlbMainsail" || t.name.StartsWith("GlbSail")) d._sailParts.Add(t);   // battens, rings, headboard mirror with the cloth
            }
            if (tiller != null) d._tiller0 = tiller.localRotation;
            if (furler != null) d._furler0 = furler.localRotation;
            foreach (var r in rudders) d._rudders.Add((r, r.localRotation));
            d.BuildTillerGrab(holder.transform);
            Active = d;
            if (tiller != null) foreach (var r in rudders) if (tiller.IsChildOf(r)) d._tillerUnderRudder = true;
            if (!_owned.TryGetValue(classId, out var set)) _owned[classId] = set = new HashSet<string>();
            if (tiller != null) set.Add("Tiller");
            if (furler != null) set.Add("Furler_Drum");
            if (rudders.Count > 0) set.Add("Pivot_Rudder");
            if (boom != null) set.Add("Pivot_Boom");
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

        void OnDestroy()
        {
            if (_classId != null) _owned.Remove(_classId);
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
            if (_runner == null || _runner.Sim == null || !gameObject.activeInHierarchy) return;
            var o = _runner.Sim.Out; var c = _runner.Sim.Ctl;
            if (_tiller != null || _rudders.Count > 0)
            {
                // same angle and clamp as the bake's R track (ClassBoatView.Animate) and the procedural tiller
                float yaw = Mathf.Clamp(-(float)o.RudderDeg * Mathf.Deg2Rad, -0.6f, 0.6f);
                var q = SimToUnity.YawLocal(yaw);
                foreach (var (t, rest) in _rudders) if (t != null) t.localRotation = rest * q;
                if (_tiller != null && !_tillerUnderRudder) _tiller.localRotation = _tiller0 * q;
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
        }
    }
}
