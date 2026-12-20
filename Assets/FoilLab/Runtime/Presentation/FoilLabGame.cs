// FoilLabGame.cs — scene-level game glue added at runtime to every loaded scene that has a SimRunner, so it needs no
// scene wiring: boat audio on the listener (procedural loops when no clips are assigned), and capsize recovery
// wherever the course autopilot is not already righting the boat (other lakes, or the player on the helm).
// Failure feedback: a toast on capsize, on righting, on running aground (Realism seabed contact, or the boat on the DEM's land)
// and when the boat has sat still for a while; Backspace / pad View resets the boat in the nearest open water, beam on to the wind.
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    public sealed class FoilLabGame : MonoBehaviour
    {
        const double RightAfterSeconds = 4.0, StuckAfterSeconds = 8.0, StuckKt = 0.4, OpenWaterM = 60.0;
        SimRunner _runner;
        CourseView _course;
        ManualHelm _helm;
        double _capsizedFor, _stillFor, _evT = double.NegativeInfinity;
        bool _wasCapsized, _stuckToldThisStop, _rightedPending, _resetPending;
        float _lastAgroundToast = -100f;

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
            if (o.Capsized && !_wasCapsized) GameToast.Show(null, "Capsized! The crew rights her in a few seconds  ·  Backspace to reset now");
            _wasCapsized = o.Capsized;
            Watch(o);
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
            _wasCapsized = false; _rightedPending = true;
        }

        // ---------------------------------------------------------------- failure feedback (main thread: toasts, keys)
        void Update()
        {
            if (_rightedPending) { _rightedPending = false; GameToast.Show(null, "Back up. Bear away from the wind to get going."); }
            if (_resetPending) { _resetPending = false; GameToast.Show(null, "Reset in open water, wind on the beam."); }
            if (_runner == null || _runner.Sim == null || Time.timeScale <= 0f || !FoilLabLaunch.InGame) return;
            var kb = UnityEngine.InputSystem.Keyboard.current; var pad = UnityEngine.InputSystem.Gamepad.current;
            bool reset = (kb != null && kb.backspaceKey.wasPressedThisFrame) || (pad != null && pad.selectButton.wasPressedThisFrame);
            if (reset && !DeckWalkController.OnDeck) ResetToOpenWater();
        }

        // seabed contact (Realism events, own read cursor), the boat on land (the DEM), and sitting still with the helm in hand
        void Watch(SimOutput o)
        {
            var sim = _runner.Sim; bool aground = false;
            var ev = sim.Events;
            if (ev.Count > 0 && ev[ev.Count - 1].T < _evT) _evT = double.NegativeInfinity;   // a reset rewinds sim time
            for (int i = 0; i < ev.Count; i++) { var e = ev[i]; if (e.T <= _evT) continue; _evT = e.T; if (e.Kind == SimEventKind.Grounding) aground = true; }
            var tv = TerrainView.WithQueries; var q = tv != null ? tv.Queries : null;
            bool onLand = q != null && q.DistanceToShore(o.Px, o.Pz) < -2.0;
            if ((aground || onLand) && Time.unscaledTime - _lastAgroundToast > 12f)
            {
                _lastAgroundToast = Time.unscaledTime;
                GameToast.Show(null, "Aground!  ·  Backspace puts you back in open water");
            }

            if (_helm == null) _helm = FindFirstObjectByType<ManualHelm>();
            bool sailing = _helm != null && _helm.Manual && !o.Capsized && !DeckWalkController.OnDeck;   // walking the deck: still on purpose
            if (!sailing || o.U / SimMath.KT > StuckKt) { _stillFor = 0; if (o.U / SimMath.KT > 2) _stuckToldThisStop = false; return; }
            _stillFor += 1.0 / FoilSim.Hz;
            if (_stillFor > StuckAfterSeconds && !_stuckToldThisStop)
            {
                _stuckToldThisStop = true;
                GameToast.Show(null, "Not moving? Steer until the wind arrow is to one side  ·  Backspace to reset");
            }
        }

        /// <summary>Backspace / pad View: the boat on the nearest water at least OpenWaterM from shore (rings out to 2 km), beam on to the
        /// wind, a little way on. No terrain queries (open ocean): in place.</summary>
        public void ResetToOpenWater()
        {
            var o = _runner.Sim.Out; if (o == null) return;
            double px = o.Px, pz = o.Pz;
            var tv = TerrainView.WithQueries; var q = tv != null ? tv.Queries : null;
            if (q != null && q.DistanceToShore(px, pz) < OpenWaterM)
            {
                bool found = false;
                for (double r = 25; r <= 2000 && !found; r += 25)
                    for (int k = 0; k < 24 && !found; k++)
                    {
                        double a = k * System.Math.PI * 2 / 24, x = o.Px + r * System.Math.Cos(a), z = o.Pz + r * System.Math.Sin(a);
                        if (q.DistanceToShore(x, z) >= OpenWaterM) { px = x; pz = z; found = true; }
                    }
            }
            var c = _runner.Settings.controls;
            _runner.ResetInPlace(new ResetOptions
            {
                Controls = new ControlPatch { Twa = 90, MainSheet = c.MainSheet, JibSheet = c.JibSheet },
                U0 = 2, Px = px, Pz = pz, TackSide = o.CrewSide >= 0 ? 1 : -1,
            });
            _capsizedFor = 0; _stillFor = 0; _wasCapsized = false; _resetPending = true;
        }
    }
}
