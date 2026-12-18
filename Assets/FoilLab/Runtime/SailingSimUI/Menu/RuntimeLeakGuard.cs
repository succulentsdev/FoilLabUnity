// RuntimeLeakGuard.cs — frees the play session's DontSave objects when play mode ends in the editor. HideAndDontSave textures, meshes,
// materials and render textures survive the exit from play mode (that is what the flag means), and the domain reload on the next Play
// wipes the static caches that pointed at them, so each Play leaked them again (~0.7 GB a Play, mostly SiteKit's menu photos).
// At play start the DontSave objects that already exist (editor-owned, HDRP's own, edit-mode ones) are noted; when play ends every
// DontSave object made since then that is ours (Own() or a "FoilLab" name) is destroyed. Nothing at all happens in a player build.
using System.Collections.Generic;
using UnityEngine;

namespace SailingSim.UI
{
    public static class RuntimeLeakGuard
    {
        static HashSet<int> _before;
        static readonly List<Object> _owned = new List<Object>();

        /// <summary>Marks a DontSave object this play session made as ours, to be destroyed when play mode ends.</summary>
        public static T Own<T>(T o) where T : Object { if (Application.isEditor && o != null) _owned.Add(o); return o; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Begin()
        {
            if (!Application.isEditor) return;
            _owned.Clear(); _before = new HashSet<int>();
            foreach (var o in Resources.FindObjectsOfTypeAll<Object>()) if ((o.hideFlags & HideFlags.DontSave) != 0) _before.Add(o.GetInstanceID());
            Application.quitting -= End; Application.quitting += End;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnMode; UnityEditor.EditorApplication.playModeStateChanged += OnMode;   // quitting alone did not log on Play stop
#endif
        }

#if UNITY_EDITOR
        static void OnMode(UnityEditor.PlayModeStateChange s) { if (s == UnityEditor.PlayModeStateChange.ExitingPlayMode || s == UnityEditor.PlayModeStateChange.EnteredEditMode) End(); }
#endif

        static void End()
        {
            Application.quitting -= End;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnMode;
#endif
            if (_before == null && _owned.Count == 0) return;   // already ran
            int n = 0;
            foreach (var o in _owned) if (o != null) { Object.DestroyImmediate(o); n++; }
            _owned.Clear();
            if (_before != null)
                foreach (var o in Resources.FindObjectsOfTypeAll<Object>())
                {
                    if (o == null || (o.hideFlags & HideFlags.DontSave) == 0 || _before.Contains(o.GetInstanceID())) continue;
                    if (!(o is Texture || o is Mesh || o is Material || o is ScriptableObject || o is GameObject) || !o.name.StartsWith("FoilLab")) continue;   // never a component: its GameObject goes
                    Object.DestroyImmediate(o); n++;
                }
            _before = null;
            Debug.Log($"[mem] play ended: freed {n} DontSave objects made this session");
        }
    }
}
