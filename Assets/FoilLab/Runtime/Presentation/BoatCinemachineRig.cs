// BoatCinemachineRig.cs — Cinemachine chase / deck / orbit cameras for the boat (alternative to the hand-written CameraRig).
// Moves a pivot transform with the interpolated boat pose (heel stripped so the horizon stays level) and drives each
// CinemachineCamera's FOV from boat speed. Damping, orbit input and blending come from Cinemachine components on the cameras.
// Setup: add three CinemachineCameras (Follow/LookAt = Pivot), give them priorities, call Select(i) or press C to cycle.
#if FOILLAB_CINEMACHINE
using Unity.Cinemachine;
using UnityEngine;

namespace FoilLab
{
    public sealed class BoatCinemachineRig : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [Tooltip("Follow / LookAt target for the cameras; created if empty")] public Transform pivot;
        [SerializeField] CinemachineCamera[] cameras;
        [SerializeField] float baseFov = 55f, fovPerKnot = 0.5f, maxFov = 85f, fovSmoothing = 3f;
        [Tooltip("Keep the pivot upright: strip heel and pitch so the horizon stays level")] [SerializeField] bool levelHorizon = true;
        int _active;
        float _fov;

        void Awake()
        {
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
            if (pivot == null) pivot = new GameObject("BoatCameraPivot").transform;
            foreach (var c in cameras) { if (c == null) continue; c.Follow = pivot; c.LookAt = pivot; }
            _fov = baseFov;
            Select(0);
        }

        public void Select(int i)
        {
            if (cameras == null || cameras.Length == 0) return;
            _active = (i % cameras.Length + cameras.Length) % cameras.Length;
            for (int k = 0; k < cameras.Length; k++) if (cameras[k] != null) cameras[k].Priority = k == _active ? 20 : 0;
        }

        void LateUpdate()
        {
            if (runner == null || runner.Sim == null) return;
            runner.GetInterpolatedPose(out var pos, out var rot);
            pivot.position = pos;
            pivot.rotation = levelHorizon ? Quaternion.Euler(0, rot.eulerAngles.y, 0) : rot;
            _fov = Mathf.Lerp(_fov, Mathf.Min(maxFov, baseFov + (float)runner.Sim.Out.SpeedKt * fovPerKnot), 1 - Mathf.Exp(-fovSmoothing * Time.deltaTime));
            var cam = cameras != null && cameras.Length > 0 ? cameras[_active] : null;
            if (cam != null) { var l = cam.Lens; l.FieldOfView = _fov; cam.Lens = l; }
            if (FoilLabInput.Pressed(FoilLabInput.K.C)) Select(_active + 1);
        }
    }
}
#endif
