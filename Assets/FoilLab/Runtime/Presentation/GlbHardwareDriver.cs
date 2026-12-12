// Drives the moving parts a boat glb carries as named nodes, so the glb's own hardware replaces HardwareAnimator's procedural stand-ins:
//   "Tiller"        child of Pivot_Rudder, pivots on the rudder stock axis (yaw follows the rudder, same mapping as the procedural bar)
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
        Transform _tiller, _furler;
        Quaternion _tiller0, _furler0;

        /// <summary>Find the driven nodes under holder; returns false (and adds nothing) when the glb has none.</summary>
        public static bool Attach(GameObject holder, SimRunner runner, string classId)
        {
            Transform tiller = Find(holder.transform, "Tiller"), furler = Find(holder.transform, "Furler_Drum");
            if (tiller == null && furler == null) return false;
            var d = holder.AddComponent<GlbHardwareDriver>();
            d._runner = runner; d._classId = classId; d._tiller = tiller; d._furler = furler;
            if (tiller != null) d._tiller0 = tiller.localRotation;
            if (furler != null) d._furler0 = furler.localRotation;
            if (!_owned.TryGetValue(classId, out var set)) _owned[classId] = set = new HashSet<string>();
            if (tiller != null) set.Add("Tiller");
            if (furler != null) set.Add("Furler_Drum");
            var hw = FindFirstObjectByType<HardwareAnimator>();
            if (hw != null) hw.RebuildNow();   // drop the procedural tiller / drum the glb now covers
            return true;
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        void OnDestroy() { if (_classId != null) _owned.Remove(_classId); }

        void LateUpdate()
        {
            if (_runner == null || _runner.Sim == null || !gameObject.activeInHierarchy) return;
            var o = _runner.Sim.Out; var c = _runner.Sim.Ctl;
            if (_tiller != null)
            {
                float yaw = Mathf.Clamp(-(float)o.RudderDeg * Mathf.Deg2Rad, -0.6f, 0.6f);
                _tiller.localRotation = _tiller0 * SimToUnity.YawLocal(yaw);
            }
            if (_furler != null)
            {
                float furl = 1f - Mathf.Clamp01((float)o.JibFurl);
                _furler.localRotation = _furler0 * Quaternion.AngleAxis(furl * FurlerTurns * 360f, Vector3.up);
            }
        }
    }
}
