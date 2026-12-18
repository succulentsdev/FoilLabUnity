// FoilLabPerfLog.cs — always-on frame-time logger for the editor and development builds. Every 5 s for the first 3 minutes of a scene
// (the startup window), then every 30 s, it logs avg / worst frame ms, the sim's SimStep and WaveUpdate ms per frame, and GC bytes
// per frame, to the Console and to perf.log (Logs/ in the project, else persistentDataPath). Nothing allocates per frame; the only
// allocations are the two log strings each interval. Off in release player builds. Reference: grep "[perf]" in perf.log / Editor.log.
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    public sealed class FoilLabPerfLog : MonoBehaviour
    {
        const float StartupWindow = 180f, StartupEvery = 5f, SteadyEvery = 30f;

        static FoilLabPerfLog _inst;
        ProfilerRecorder _step, _waves, _gc;
        float _sceneStart, _winStart, _sum, _max; int _frames, _slow;
        string _path;
        SimRunner _runner; int _lastRev, _lastStalls;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Application.isEditor && !Debug.isDebugBuild) return;
            if (_inst == null)
            {
                var go = new GameObject("FoilLab perf log") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(go);
                _inst = go.AddComponent<FoilLabPerfLog>();
            }
            _inst.ResetWindow();
        }

        void OnEnable()
        {
            _step = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "FoilLab.SimStep");
            _waves = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "FoilLab.WaveUpdate");
            _gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            string dir = Application.isEditor ? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs") : Application.persistentDataPath;
            try { Directory.CreateDirectory(dir); _path = Path.Combine(dir, "perf.log"); } catch { _path = null; }
            SceneManager.sceneLoaded += OnScene;
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnScene;
            _step.Dispose(); _waves.Dispose(); _gc.Dispose();
        }

        void OnScene(Scene s, LoadSceneMode m) => ResetWindow();

        void ResetWindow() { _sceneStart = _winStart = Time.unscaledTime; _sum = _max = 0; _frames = _slow = 0; }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _sum += dt; _frames++;
            if (dt > _max) _max = dt;
            if (dt > 0.05f) _slow++;
            float now = Time.unscaledTime, every = now - _sceneStart < StartupWindow ? StartupEvery : SteadyEvery;
            if (now - _winStart < every || _frames == 0) return;

            float avg = _sum / _frames;
            double stepMs = _step.Valid ? _step.Count > 0 ? Avg(_step) * 1e-6 : 0 : 0, waveMs = _waves.Valid ? Avg(_waves) * 1e-6 : 0;
            string line = $"[perf] t={now - _sceneStart:F0}s {SceneManager.GetActiveScene().name} fps={1f / avg:F1} avg={avg * 1000f:F1}ms worst={_max * 1000f:F1}ms " +
                          $">50ms={_slow}/{_frames} sim={stepMs:F2}ms wave={waveMs:F2}ms gc={(_gc.Valid ? _gc.LastValue : 0) / 1024}KB/frame lake={FoilLabLaunch.Lake}";
            if (_runner == null) _runner = FindFirstObjectByType<SimRunner>();   // once per interval, not per frame
            var o = _runner != null && _runner.Sim != null ? _runner.Sim.Out : null;
            if (o != null) line += $" boat=({o.Px:F0},{o.Pz:F0}) {o.SpeedKt:F1}kt ride={o.Ride:F2} capsized={o.Capsized} wind={o.WindKt:F1}kt";   // what the boat was doing when the frame cost moved
            var oc = _runner != null && _runner.Waves != null ? _runner.Waves.Ocean : null;
            if (oc != null) { line += $" seaRebuilds+{oc.Revision - _lastRev} seaStalls+{oc.MainStalls - _lastStalls}"; _lastRev = oc.Revision; _lastStalls = oc.MainStalls; }   // spectrum rebuilds this interval: a busy worker makes the main thread compute FFT grids inside SimStep
            Debug.Log(line);
            if (_path != null) try { File.AppendAllText(_path, line + "\n"); } catch { }
            _winStart = now; _sum = _max = 0; _frames = _slow = 0;
        }

        // average of the recorder's samples since the last read (SimStep runs several times per frame, so this is per call)
        static double Avg(ProfilerRecorder r)
        {
            int n = r.Count; if (n == 0) return 0;
            double t = 0; for (int i = 0; i < n; i++) t += r.GetSample(i).Value;
            return t / n;
        }
    }
}
