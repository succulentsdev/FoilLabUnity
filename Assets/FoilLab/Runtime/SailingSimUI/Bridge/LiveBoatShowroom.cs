// LiveBoatShowroom.cs - the menu's showroom IS the game: the real boat sails on the real water behind the menu
// while an orbit camera circles it (drag to rotate, wheel to zoom). Picking a boat swaps the sim class in place;
// the conditions sliders drive the live wind and sea. Takes the main camera over from CameraRig while it exists.
using System;
using FoilLab;
using FoilLab.Sim;
using UnityEngine;

namespace SailingSim.UI.Bridge
{
    [DefaultExecutionOrder(60)]   // after CameraRig (50, disabled here), before EnvironmentView (100) reads the camera
    public sealed class LiveBoatShowroom : MonoBehaviour, IShowroom
    {
        public bool SupportsTimeOfDay => false;       // EnvironmentView owns the sun in this scene

        SimRunner _runner; Camera _cam; CameraRig _rig;
        float _yawOff = 30f, _kick, _pitch = 11f, _autoW = 1f, _lastDrag = -99f, _yawVel;
        float _dist = 14f, _distT = 14f, _height = 1.4f, _heightT = 1.4f, _zoom = 1f, _zoomT = 1f, _frame, _resetT;
        Vector3 _pivot, _pivVel; bool _have, _dragging, _rigWasOn;

        public void Begin(SimRunner runner)
        {
            _runner = runner;
            _cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            _rig = FindFirstObjectByType<CameraRig>();
            if (_rig != null) { _rigWasOn = _rig.enabled; _rig.enabled = false; }
        }

        void OnDestroy() { if (_rig != null && _rigWasOn) _rig.enabled = true; }

        public void ShowBoat(BoatProfileSO b, int direction, bool instant)
        {
            if (_runner == null) return;
            if (_runner.Sim == null || _runner.Sim.Boat.Id != b.id) _runner.SetBoatClass(b.id);
            _resetT = 0f; _have = false;
            _distT = b.cameraDistance; _heightT = b.cameraTargetHeight;
            if (instant) { _dist = _distT; _height = _heightT; return; }
            UIAnimator.Value(this, UIAnimator.ChUser + 1, 55f * direction, 0f, 1.6f, v => _kick = v, UIAnimator.EaseOut);   // a sweeping re-frame on every swap
        }

        public void ApplyVenue(VenueProfileSO v) { }

        public void ApplyConditions(SailingConditions c) { SailingConditionsApplier.Apply(_runner, c); }

        public void SetFraming(float target, float seconds = 0.7f)
        {
            float from = _frame;
            UIAnimator.Value(this, UIAnimator.ChUser + 3, from, target, seconds, v => _frame = v, UIAnimator.EaseInOut);
        }

        void LateUpdate()
        {
            if (_runner == null || _runner.Sim == null || _cam == null) return;
            float dt = Time.unscaledDeltaTime;

            // input: drag to orbit, wheel to zoom
            if (UIInput.PointerPressedThisFrame && !UIInput.PointerOverUI) _dragging = true;
            if (!UIInput.PointerHeld) _dragging = false;
            float sens = 0.22f * SailingSettings.CameraSensitivity;
            if (_dragging)
            {
                var d = UIInput.PointerDelta;
                _yawOff += d.x * sens; _pitch = Mathf.Clamp(_pitch - d.y * sens, 3f, 42f);
                _yawVel = d.x * sens / Mathf.Max(dt, 0.001f) * 0.5f; _lastDrag = Time.unscaledTime; _autoW = 0f;
            }
            else
            {
                _yawOff += _yawVel * dt; _yawVel *= Mathf.Exp(-3.5f * dt);
                if (Time.unscaledTime - _lastDrag > 2.5f) _autoW = Mathf.MoveTowards(_autoW, 1f, dt * 0.5f);
                _yawOff += 6.5f * _autoW * dt;
            }
            float sc = UIInput.Scroll;
            if (Mathf.Abs(sc) > 0.01f && !UIInput.PointerOverUI) _zoomT = Mathf.Clamp(_zoomT - Mathf.Sign(sc) * 0.08f, 0.55f, 1.7f);
            _zoom = Mathf.Lerp(_zoom, _zoomT, 1f - Mathf.Exp(-8f * dt));
            _dist = Mathf.Lerp(_dist, _distT, 1f - Mathf.Exp(-3f * dt));
            _height = Mathf.Lerp(_height, _heightT, 1f - Mathf.Exp(-3f * dt));

            // follow the live boat
            _runner.GetInterpolatedPose(out var pos, out var rot);
            var target = pos + Vector3.up * _height;
            if (!_have) { _pivot = target; _pivVel = Vector3.zero; _have = true; }
            else _pivot = Vector3.SmoothDamp(_pivot, target, ref _pivVel, 0.10f, Mathf.Infinity, dt);

            var q = Quaternion.Euler(_pitch, rot.eulerAngles.y + _yawOff + _kick, 0f);
            float dist = _dist * _zoom;
            var p = _pivot - q * Vector3.forward * dist + q * Vector3.right * (_frame * dist * 0.32f);
            p.y = Mathf.Max(p.y, pos.y + 0.7f);
            _cam.transform.SetPositionAndRotation(p, q);
            _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, 40f, 1f - Mathf.Exp(-4f * dt));

            // the boat sails on its own (built-in helmsman); put it back on the start line before it reaches the shore
            _resetT += dt;
            if (_resetT > 55f && !_dragging) { _resetT = 0f; _runner.ResetBoat(); _have = false; }
        }
    }

    /// <summary>Maps the UI's conditions onto the live FoilLab sim (wind speed, wind angle to the boat, sea state and, for the Helm menu, the sun).</summary>
    public static class SailingConditionsApplier
    {
        /// <summary>Set by the Helm menu: Apply also moves the sun to the picked time of day (the legacy menu leaves the sky to EnvironmentView).</summary>
        public static bool HonorTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { HonorTime = false; }

        public static void Apply(SimRunner runner, SailingConditions c)
        {
            ApplyWindSea(runner, c);
            if (HonorTime) ApplyTime(c.timeOfDay);
        }

        public static void ApplyWindSea(SimRunner runner, SailingConditions c)
        {
            if (runner == null || runner.Sim == null) return;
            float twa = Mathf.Clamp(Mathf.Abs(Mathf.DeltaAngle(0f, c.windDirectionDeg)), 35f, 175f);
            runner.Sim.SetControls(new ControlPatch { Tws = c.windKnots, Twa = twa });
            if (runner.Waves != null)
            {
                runner.Waves.SetAmpScale(c.waveHeightM / 0.6f);
                runner.Waves.SetMode(c.waveHeightM > 1.2f ? WaveMode.Chop : WaveMode.Calm);
            }
        }

        /// <summary>Hours -> sun: before 9.5 sunrise (6 deg, morning side), after 16.5 sunset (7 deg, afternoon side), else midday (55 deg).
        /// Uses the same solver as ShotTool (VisualPresets.SetSunElevation) and holds the sim clock there.</summary>
        public static void ApplyTime(float hours)
        {
            var wd = UnityEngine.Object.FindFirstObjectByType<WeatherDriver>();
            if (wd == null || wd.Weather == null) return;
            if (hours < 9.5f) VisualPresets.SetSunElevation(wd.Weather, 6.0, true);
            else if (hours > 16.5f) VisualPresets.SetSunElevation(wd.Weather, 7.0, false);
            else VisualPresets.SetSunElevation(wd.Weather, 55.0, false);
            wd.Weather.Clock.Paused = true;
        }
    }
}
