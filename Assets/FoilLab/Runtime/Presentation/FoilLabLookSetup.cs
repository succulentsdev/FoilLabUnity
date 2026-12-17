// FoilLabLookSetup.cs — opt-in URP lighting scaffolding: ACES tonemapping and a boat-following realtime reflection probe.
// The project's own grade pass (FwGrade) and planar reflection already shape the look, so this is OFF by default
// (enabling ACES on top of FwGrade would tonemap twice). Add it to a scene to A/B the stock URP path.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FoilLab
{
    public sealed class FoilLabLookSetup : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [SerializeField] bool aces = true;
        [SerializeField] bool reflectionProbe = true;
        [SerializeField] int probeResolution = 128;
        [SerializeField, Min(0.1f)] float probeRefreshSeconds = 0.5f;

        Volume _volume; ReflectionProbe _probe; float _t;

        void Start()
        {
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
            if (aces)
            {
                _volume = new GameObject("FoilLab ACES Volume").AddComponent<Volume>();
                _volume.transform.SetParent(transform, false);
                _volume.isGlobal = true; _volume.priority = 10;
                var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                var tm = profile.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.ACES);
                _volume.sharedProfile = profile;
            }
            if (reflectionProbe)
            {
                _probe = new GameObject("FoilLab Reflection Probe").AddComponent<ReflectionProbe>();
                _probe.transform.SetParent(transform, false);
                _probe.mode = ReflectionProbeMode.Realtime; _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                _probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
                // sky only: the probe re-renders every 0.5 s face by face from a moving point, so any building / terrain / boat in it
                // pops and swivels in the water's reflection. The planar mirror already reflects the real scene.
                var env = FindFirstObjectByType<EnvironmentView>();
                _probe.cullingMask = 1 << (env != null ? env.NoReflectLayer : 4);
                _probe.resolution = probeResolution; _probe.size = new Vector3(400, 120, 400); _probe.boxProjection = false;
            }
        }

        void LateUpdate()
        {
            if (_probe == null) return;
            if (runner != null && runner.Sim != null) { runner.GetInterpolatedPose(out var p, out _); _probe.transform.position = p + Vector3.up * 3f; }
            _t += Time.unscaledDeltaTime;
            if (_t >= probeRefreshSeconds) { _t = 0; _probe.RenderProbe(); }
        }
    }
}
