// FpsCounter.cs — small always-on frame-rate readout in the top-right corner (F11 hides / shows it, remembered).
// Line 1: frames per second and average frame time over the last second.
// Line 2: the 1% low (the frame rate of the slowest 1% of frames over the last ~10 s) and the worst single frame.
// Line 3: where the time goes. Sim = main-thread time in SimRunner.FixedUpdate (boat physics + wave sampling, all
//         boats), CPU / GPU = FrameTimingManager's main-thread and GPU time when the platform reports them.
// Line 4: the frame cap actually in force (VSync count, targetFrameRate) and the display's refresh rate, read live, so a
//         cap set by a quality-level switch or the Options screen shows up here.
// Self-installs before the first scene and survives scene loads. Text is rebuilt 4x a second with allocation-free
// number formatting; the only allocation is the one label string per rebuild.
using System;
using System.Text;
using UnityEngine;
#if FOILLAB_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FoilLab
{
    public sealed class FpsCounter : MonoBehaviour
    {
        const string PrefKey = "foillab.opt.fpsCounter";
        const int Hist = 1024;                                     // ~10 s of frames at 100 fps, for the 1% low
        readonly float[] _dt = new float[Hist];
        readonly float[] _sorted = new float[Hist];
        int _n, _head;
        float _secAcc; int _secFrames; float _secWorst;           // rolling one-second window
        float _fps, _avgMs, _worstMs, _lowFps, _simMs, _cpuMs, _gpuMs, _steps, _waveMs, _coreMs, _hookMs;
        double _waveAcc, _coreAcc, _hookAcc;
        double _simAcc; long _stepAcc;
        double _cpuAcc, _gpuAcc; int _ftN;
        readonly FrameTiming[] _ft = new FrameTiming[1];
        readonly StringBuilder _sb = new StringBuilder(256);
        string _text = "";
        float _nextText;
        bool _visible = true;
        GUIStyle _style, _shadow;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (FindFirstObjectByType<FpsCounter>() != null) return;
            var go = new GameObject("FpsCounter");
            DontDestroyOnLoad(go);
            go.AddComponent<FpsCounter>();
        }

        void Awake()
        {
            useGUILayout = false;
            _visible = PlayerPrefs.GetInt(PrefKey, 1) == 1;
        }

        void Update()
        {
#if FOILLAB_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.f11Key.wasPressedThisFrame)
            {
                _visible = !_visible;
                PlayerPrefs.SetInt(PrefKey, _visible ? 1 : 0); PlayerPrefs.Save();
            }
#endif
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;
            _dt[_head] = dt; _head = (_head + 1) % Hist; if (_n < Hist) _n++;
            _secAcc += dt; _secFrames++; if (dt > _secWorst) _secWorst = dt;

            _simAcc += SimRunner.SimTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency; _stepAcc += SimRunner.SimSteps;
            double tk = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            _waveAcc += SimRunner.WaveTicks * tk; _coreAcc += SimRunner.CoreTicks * tk; _hookAcc += SimRunner.HookTicks * tk;
            SimRunner.SimTicks = 0; SimRunner.SimSteps = 0; SimRunner.WaveTicks = 0; SimRunner.CoreTicks = 0; SimRunner.HookTicks = 0;

            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _ft) > 0 && _ft[0].cpuMainThreadFrameTime > 0)
            {
                _cpuAcc += _ft[0].cpuMainThreadFrameTime; _gpuAcc += _ft[0].gpuFrameTime; _ftN++;
            }

            if (_secAcc >= 0.5f)
            {
                _fps = _secFrames / _secAcc;
                _avgMs = _secAcc * 1000f / _secFrames;
                _worstMs = _secWorst * 1000f;
                _simMs = (float)(_simAcc / _secFrames);
                _steps = (float)_stepAcc / _secFrames;
                _waveMs = (float)(_waveAcc / _secFrames); _coreMs = (float)(_coreAcc / _secFrames); _hookMs = (float)(_hookAcc / _secFrames);
                _waveAcc = _coreAcc = _hookAcc = 0;
                _cpuMs = _ftN > 0 ? (float)(_cpuAcc / _ftN) : -1f;
                _gpuMs = _ftN > 0 && _gpuAcc > 0 ? (float)(_gpuAcc / _ftN) : -1f;
                _lowFps = OnePercentLow();
                _secAcc = 0; _secFrames = 0; _secWorst = 0; _simAcc = 0; _stepAcc = 0; _cpuAcc = 0; _gpuAcc = 0; _ftN = 0;
            }
        }

        float OnePercentLow()
        {
            Array.Copy(_dt, _sorted, _n);
            Array.Sort(_sorted, 0, _n);
            int k = Mathf.Max(1, _n / 100);                       // the slowest 1% of the history
            float sum = 0; for (int i = _n - k; i < _n; i++) sum += _sorted[i];
            return sum > 0 ? k / sum : 0f;
        }

        void OnGUI()
        {
            if (SailingSim.UI.UiVisibility.Hidden) return;
            if (!_visible || Event.current.type != EventType.Repaint) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.UpperRight, richText = false };
                _style.normal.textColor = Color.white;
                _shadow = new GUIStyle(_style); _shadow.normal.textColor = new Color(0, 0, 0, 0.85f);
            }
            if (Time.unscaledTime >= _nextText) { _nextText = Time.unscaledTime + 0.25f; _text = Build(); }
            _style.normal.textColor = _fps >= 55f ? new Color(0.6f, 1f, 0.6f) : _fps >= 30f ? new Color(1f, 0.9f, 0.4f) : new Color(1f, 0.45f, 0.4f);
            var r = new Rect(Screen.width - 432, 8, 420, 90);
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), _text, _shadow);
            GUI.Label(r, _text, _style);
        }

        string Build()
        {
            var sb = _sb.Clear();
            F(_fps, 0); sb.Append(" fps   "); F(_avgMs, 1); sb.Append(" ms\n");
            sb.Append("1% low "); F(_lowFps, 0); sb.Append(" fps   worst "); F(_worstMs, 1); sb.Append(" ms\n");
            sb.Append("sim "); F(_simMs, 1); sb.Append(" ms ("); F(_steps, 1); sb.Append(" steps: waves "); F(_waveMs, 1); sb.Append(" / core "); F(_coreMs, 1); sb.Append(" / hooks "); F(_hookMs, 1); sb.Append(")");
            if (_cpuMs >= 0) { sb.Append("   cpu "); F(_cpuMs, 1); sb.Append(" ms"); }
            if (_gpuMs >= 0) { sb.Append("   gpu "); F(_gpuMs, 1); sb.Append(" ms"); }
            sb.Append('\n');
            int vs = QualitySettings.vSyncCount, cap = Application.targetFrameRate;
            sb.Append(vs > 0 ? "VSync on" : "VSync off").Append("   ");
            if (cap > 0) { sb.Append("cap "); sb.Append(cap); } else sb.Append("no cap");
            sb.Append("   "); F(Screen.currentResolution.refreshRateRatio.value, 0); sb.Append(" Hz");
            return sb.ToString();
        }

        void F(double v, int dp)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) { _sb.Append('?'); return; }
            long scale = dp == 0 ? 1 : 10;
            long n = (long)Math.Round(Math.Abs(v) * scale);
            if (v < 0 && n != 0) _sb.Append('-');
            _sb.Append(n / scale);
            if (dp > 0) { _sb.Append('.'); _sb.Append(n % scale); }
        }
    }
}
