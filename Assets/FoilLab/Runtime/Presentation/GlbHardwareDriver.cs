// Drives the moving parts a boat glb carries as named nodes, so the glb's own hardware replaces HardwareAnimator's procedural stand-ins:
//   "Tiller"        child of Pivot_Rudder, pivots on the rudder stock axis (yaw follows the rudder, same mapping as the procedural bar)
//   "Pivot_Rudder", "Pivot_Rudder_Port", "Pivot_Rudder_Stbd"
//                   the rudder stock pivots (blade, casting and any tiller under them): yawed by the same rudder angle, so the glb's
//                   rudders steer instead of sitting static next to the bake's swinging rudder. Owns(classId, "Pivot_Rudder") tells
//                   ClassBoatView to hide the bake's R-track rudder meshes; a glb without these pivots leaves the bake rudder drawn.
//                   Pivot_Rudder_Kickup_* is a child hinge, not a stock pivot, and is deliberately not matched.
//   "Furler_Drum"   spins about the forestay with Out.JibFurl (furlerTurns turns, unfurled to furled)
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

        SimRunner _runner; string _classId;
        public string ClassId => _classId;
        Transform _tiller, _furler;
        Quaternion _tiller0, _furler0;
        readonly List<(Transform t, Quaternion rest)> _rudders = new List<(Transform, Quaternion)>();
        bool _tillerUnderRudder;   // the driven pivot already carries the tiller: yawing both would double the angle

        /// <summary>Find the driven nodes under holder; returns false (and adds nothing) when the glb has none.</summary>
        public static bool Attach(GameObject holder, SimRunner runner, string classId)
        {
            Transform tiller = Find(holder.transform, "Tiller"), furler = Find(holder.transform, "Furler_Drum");
            var rudders = FindRudderPivots(holder.transform);
            if (tiller == null && furler == null && rudders.Count == 0) return false;
            var d = holder.AddComponent<GlbHardwareDriver>();
            d._runner = runner; d._classId = classId; d._tiller = tiller; d._furler = furler;
            if (tiller != null) d._tiller0 = tiller.localRotation;
            if (furler != null) d._furler0 = furler.localRotation;
            foreach (var r in rudders) d._rudders.Add((r, r.localRotation));
            if (tiller != null) foreach (var r in rudders) if (tiller.IsChildOf(r)) d._tillerUnderRudder = true;
            if (!_owned.TryGetValue(classId, out var set)) _owned[classId] = set = new HashSet<string>();
            if (tiller != null) set.Add("Tiller");
            if (furler != null) set.Add("Furler_Drum");
            if (rudders.Count > 0) set.Add("Pivot_Rudder");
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

        void OnDestroy() { if (_classId != null) _owned.Remove(_classId); }

        void LateUpdate()
        {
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
        }
    }
}
