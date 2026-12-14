// FoilLabGame.cs — scene-level game glue added at runtime to every loaded scene that has a SimRunner, so it needs no
// scene wiring: boat audio on the listener (procedural loops when no clips are assigned), and capsize recovery
// wherever the course autopilot is not already righting the boat (other lakes, or the player on the helm).
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    public sealed class FoilLabGame : MonoBehaviour
    {
        const double RightAfterSeconds = 4.0;
        SimRunner _runner;
        CourseView _course;
        double _capsizedFor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { SceneManager.sceneLoaded -= OnLoaded; SceneManager.sceneLoaded += OnLoaded; }

        static void OnLoaded(Scene s, LoadSceneMode m)
        {
            var runner = FindFirstObjectByType<SimRunner>();
            if (runner == null || FindFirstObjectByType<FoilLabGame>() != null) return;
            var go = new GameObject("FoilLabGame");
            SceneManager.MoveGameObjectToScene(go, s);
            go.AddComponent<FoilLabGame>()._runner = runner;
        }

        void Start()
        {
            _course = FindFirstObjectByType<CourseView>();
            if (FindFirstObjectByType<BoatAudio>() == null && FindFirstObjectByType<FoilLab.SailingAudio.SailingAudioController>() == null)
            {
                var listener = FindFirstObjectByType<AudioListener>();
                var host = listener != null ? listener.gameObject : Camera.main != null ? Camera.main.gameObject : gameObject;
                host.AddComponent<BoatAudio>();
            }
            if (_runner != null) _runner.Stepped += OnStep;
        }

        void OnDestroy() { if (_runner != null) _runner.Stepped -= OnStep; }

        void OnStep(SimOutput o)
        {
            if (!o.Capsized) { _capsizedFor = 0; return; }
            var ca = _course != null ? _course.Course : null;
            if (ca != null && ca.Enabled) { _capsizedFor = 0; return; }   // the course autopilot rights the boat itself
            _capsizedFor += 1.0 / FoilSim.Hz;
            if (_capsizedFor < RightAfterSeconds) return;
            _capsizedFor = 0;
            var c = _runner.Settings.controls;
            _runner.ResetInPlace(new ResetOptions
            {
                Controls = new ControlPatch { Twa = 90, MainSheet = c.MainSheet, JibSheet = c.JibSheet },
                U0 = 2, Px = o.Px, Pz = o.Pz, TackSide = o.CrewSide >= 0 ? 1 : -1,
            });
        }
    }
}
