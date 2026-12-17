// MenuOrbitCamera.cs - while the Helm menu is up, drives Camera.main (CameraRig is off) in a slow orbit round the LIVE boat.
// Shots: Home = wide cinematic orbit with the boat right of centre; BoatHero = closer centred 3/4 framing; Venue = high wide
// establishing shot. Every quantity is critically damped (SmoothDamp) so boat swaps and shot changes glide. No per-frame allocation.
using FoilLab;
using SailingSim.UI.Helm;
using UnityEngine;

namespace SailingSim.UI.Bridge
{
    [DefaultExecutionOrder(60)]   // after CameraRig (50, disabled here), before EnvironmentView (100) reads the camera
    public sealed class MenuOrbitCamera : MonoBehaviour
    {
        SimRunner _runner; Camera _cam; HelmCameraShot _shot = HelmCameraShot.Home;
        bool _have, _released, _yawInit;
        Vector3 _pivot, _pivVel, _lastBoat;
        float _yaw, _dist = 20f, _distV, _height = 4f, _heightV, _offset, _offsetV, _fov = 38f, _fovV, _lift = 1f, _liftV, _loa = 6f, _loaV;
        float _resetT;
        float _oldFov; bool _savedFov;

        public HelmCameraShot Shot => _shot;

        public void Begin(SimRunner runner)
        {
            _runner = runner; _cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            if (_cam != null) { _oldFov = _cam.fieldOfView; _savedFov = true; }
        }

        public void SetShot(HelmCameraShot shot) { _shot = shot; if (shot != HelmCameraShot.Off) _released = false; }

        /// <summary>Stop driving the camera (menu closed / launching).</summary>
        public void Release() { _released = true; if (_cam != null && _savedFov) _cam.fieldOfView = _oldFov; enabled = false; }

        void OnDestroy() { if (!_released && _cam != null && _savedFov) _cam.fieldOfView = _oldFov; }

        void LateUpdate()
        {
            if (_shot == HelmCameraShot.Off || _released || _runner == null || _runner.Sim == null) return;
            if (_cam == null) { _cam = Camera.main; if (_cam == null) return; }
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);

            _runner.GetInterpolatedPose(out var pos, out var rot);
            float loa = Mathf.Max(3.5f, (float)_runner.Sim.Boat.Hull.Length);
            if (!_yawInit) { _yaw = rot.eulerAngles.y + 150f; _yawInit = true; }
            if (!_have || (pos - _lastBoat).sqrMagnitude > 40f * 40f) { _pivot = pos; _pivVel = Vector3.zero; _have = true; }   // a reset or respawn: snap, don't glide across the lake
            _lastBoat = pos;

            // shot targets
            float tDist, tHeight, tOff, tFov, tLift, yawRate;
            switch (_shot)
            {
                case HelmCameraShot.BoatHero:
                    tDist = 1.6f * loa + 4f; tHeight = 0.12f * tDist + 0.9f; tOff = 0f; tFov = 34f; tLift = 0.6f + 0.1f * loa; yawRate = 4f; break;
                case HelmCameraShot.Venue:
                    tDist = 3.4f * loa + 34f; tHeight = 0.55f * tDist; tOff = 0f; tFov = 50f; tLift = 0.5f; yawRate = 1.2f; break;
                default:   // Home
                    tDist = 2.4f * loa + 8f; tHeight = Mathf.Clamp(0.22f * loa + 2.8f, 3f, 5f); tOff = 0.2f * tDist; tFov = 38f; tLift = 0.9f + 0.05f * loa; yawRate = 2.5f; break;
            }

            const float T = 0.55f;   // settle time of every smoothed quantity
            _loa = Mathf.SmoothDamp(_loa, loa, ref _loaV, T, Mathf.Infinity, dt);
            _dist = Mathf.SmoothDamp(_dist, tDist, ref _distV, T, Mathf.Infinity, dt);
            _height = Mathf.SmoothDamp(_height, tHeight, ref _heightV, T, Mathf.Infinity, dt);
            _offset = Mathf.SmoothDamp(_offset, tOff, ref _offsetV, T, Mathf.Infinity, dt);
            _fov = Mathf.SmoothDamp(_fov, tFov, ref _fovV, T, Mathf.Infinity, dt);
            _lift = Mathf.SmoothDamp(_lift, tLift, ref _liftV, T, Mathf.Infinity, dt);
            _pivot = Vector3.SmoothDamp(_pivot, pos, ref _pivVel, 0.12f, Mathf.Infinity, dt);
            _yaw += yawRate * dt;

            float yr = _yaw * Mathf.Deg2Rad;
            float sy = Mathf.Sin(yr), cy = Mathf.Cos(yr);
            // camera horizontal "right" for this heading; looking at a point left of the boat puts the boat right of centre
            var look = new Vector3(0f, _pivot.y + _lift, 0f);
            // direction from boat to camera is (sy, cy); the camera's right vector is (-cy, sy) -> boat right of centre = look point left = -right
            look.x = _pivot.x + cy * _offset; look.z = _pivot.z - sy * _offset;
            var p = new Vector3(_pivot.x + sy * _dist, pos.y + _height, _pivot.z + cy * _dist);
            p.y = Mathf.Max(p.y, pos.y + 1.0f);   // stay clear of the sea surface
            _cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(look - p, Vector3.up));
            _cam.fieldOfView = _fov;

            // the boat sails on its own; put it back on the start line before it reaches a shore
            _resetT += dt;
            if (_resetT > 60f) { _resetT = 0f; _runner.ResetBoat(); }
        }
    }
}
