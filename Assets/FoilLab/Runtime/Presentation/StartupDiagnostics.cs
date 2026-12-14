// StartupDiagnostics.cs — one console line per scene load saying what the game actually came up with (venue, graphics tier, look, whether the
// water and environment exist), logged 4 s and 20 s after load. When a session starts "stripped" (no water, old UI) the line shows which part
// is missing; an anomaly is logged as a warning. Pure reads: nothing here changes the game, and it costs one object-count per log.
using System.Text;
using UnityEngine;

namespace FoilLab
{
    public sealed class StartupDiagnostics : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (FindFirstObjectByType<StartupDiagnostics>() != null) return;
            var go = new GameObject("StartupDiagnostics") { hideFlags = HideFlags.HideAndDontSave };
            go.AddComponent<StartupDiagnostics>();
        }

        float _t0; bool _first, _second;

        void Awake() { _t0 = Time.realtimeSinceStartup; }

        void Update()
        {
            float t = Time.realtimeSinceStartup - _t0;
            if (!_first && t >= 4f) { _first = true; Report("4s"); }
            if (!_second && t >= 20f) { _second = true; Report("20s"); Destroy(gameObject); }
        }

        static void Report(string when)
        {
            var water = GameObject.Find("Water");
            var wr = water != null ? water.GetComponent<Renderer>() : null;
            var wm = water != null ? water.GetComponent<MeshFilter>() : null;
            long tris = wm != null && wm.sharedMesh != null ? wm.sharedMesh.GetIndexCount(0) / 3 : 0;
            var env = FindFirstObjectByType<EnvironmentView>();
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var sb = new StringBuilder("[FoilLab startup ").Append(when).Append("] ");
            sb.Append("venue=").Append(FoilLabLaunch.Lake).Append(" inGame=").Append(FoilLabLaunch.InGame).Append(" gfx=").Append(FoilLabLaunch.Gfx ?? "null")
              .Append(" look=").Append(FoilLabLaunch.Look ?? "null").Append(" boat=").Append(FoilLabLaunch.Boat);
            sb.Append(" | pipeline=").Append(rp != null ? rp.name : "NONE");
            sb.Append(" | water=").Append(water != null ? (wr != null && wr.enabled ? "on" : "OFF") : "MISSING").Append(" tris=").Append(tris);
            sb.Append(" | envView=").Append(env != null ? (env.enabled ? "on" : "OFF") : "MISSING");
            sb.Append(" | renderers=").Append(FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length);
            sb.Append(" | res=").Append(Screen.width).Append('x').Append(Screen.height);
#if UNITY_EDITOR
            sb.Append(" | editor compiling=").Append(UnityEditor.EditorApplication.isCompiling);
#endif
            // the menu scene has no water by design; a game session (InGame) without water, or with the pipeline missing, is the "stripped" start
            bool bad = rp == null || (FoilLabLaunch.InGame && (water == null || wr == null || !wr.enabled || tris == 0 || env == null || !env.enabled));
            if (bad) Debug.LogWarning(sb.Append("  <-- STRIPPED START: part of the game did not load").ToString());
            else Debug.Log(sb.ToString());
        }
    }
}
