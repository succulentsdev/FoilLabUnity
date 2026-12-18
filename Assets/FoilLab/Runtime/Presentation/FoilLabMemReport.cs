// FoilLabMemReport.cs — one-shot memory breakdown for the editor and development builds: process totals when the scene loads, then
// 25 s in (after the venue has built) totals again plus every loaded UnityEngine.Object summed by type and split into runtime-made
// (negative instance id: new Mesh / new Texture2D / Instantiate) vs loaded from assets, and the 25 biggest objects. One log line
// each, prefixed "[mem]", in the Console / Editor.log. The type walk costs a few hundred ms once; nothing runs per frame after it.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;

namespace FoilLab
{
    public sealed class FoilLabMemReport : MonoBehaviour
    {
        const float ReportAt = 25f;
        float _start; bool _done;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Application.isEditor && !Debug.isDebugBuild) return;
            Debug.Log("[mem] scene loaded: " + Totals());
            var go = new GameObject("FoilLab mem report") { hideFlags = HideFlags.HideAndDontSave };
            go.AddComponent<FoilLabMemReport>()._start = Time.unscaledTime;
        }

        static string Totals()
        {
            const long MB = 1 << 20;
            return $"process {System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64 / MB} MB private, unity allocated {Profiler.GetTotalAllocatedMemoryLong() / MB} / reserved {Profiler.GetTotalReservedMemoryLong() / MB} MB, " +
                   $"mono used {Profiler.GetMonoUsedSizeLong() / MB} / heap {Profiler.GetMonoHeapSizeLong() / MB} MB, gfx driver {Profiler.GetAllocatedMemoryForGraphicsDriver() / MB} MB";
        }

        void Update()
        {
            if (_done || Time.unscaledTime - _start < ReportAt) return;
            _done = true;
            const long MB = 1 << 20;
            var byType = new Dictionary<string, (int n, long rt, long asset)>();
            var top = new List<(long size, string what)>();
            foreach (var o in Resources.FindObjectsOfTypeAll<Object>())
            {
                long s = Profiler.GetRuntimeMemorySizeLong(o); if (s <= 0) continue;
                string t = o.GetType().Name; bool runtime = o.GetInstanceID() < 0;
                byType.TryGetValue(t, out var e);
                byType[t] = (e.n + 1, e.rt + (runtime ? s : 0), e.asset + (runtime ? 0 : s));
                if (s >= MB) top.Add((s, $"{t} '{o.name}'{(runtime ? " (runtime)" : "")}{Extra(o)}"));
            }
            var sb = new StringBuilder("[mem] after load: ").Append(Totals()).Append("\n[mem] by type (runtime-made + from assets, MB): ");
            foreach (var kv in byType.OrderByDescending(k => k.Value.rt + k.Value.asset).Take(20))
                sb.Append($"{kv.Key} x{kv.Value.n} {kv.Value.rt / MB}+{kv.Value.asset / MB}, ");
            sb.Append("\n[mem] biggest: ");
            foreach (var (s, w) in top.OrderByDescending(x => x.size).Take(25)) sb.Append($"{s / MB} MB {w}; ");
            Debug.Log(sb.ToString());
            Destroy(gameObject);
        }

        static string Extra(Object o)
        {
            if (o is Mesh m) return $" {m.vertexCount} verts{(m.isReadable ? " readable" : "")}";
            if (o is Texture t) return $" {t.width}x{t.height} {t.graphicsFormat}";
            return "";
        }
    }
}
