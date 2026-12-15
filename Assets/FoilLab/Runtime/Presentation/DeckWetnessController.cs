// DeckWetnessController.cs — spray and slam wetness for the boat's hull, crossbeams, trampoline, ropes and hardware.
// Drives FoilLab/BoatLit's _Wetness (0..1) through one reused MaterialPropertyBlock per renderer: no per-frame allocation, and the
// block is only rewritten when the value moves. Wetness jumps on bow plunges / slams / heavy spray and dries slowly (faster in
// higher apparent wind). Raises DeckWetnessController.Impact for the lens-droplet pass. Reads the sim only.
using System;
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    [DefaultExecutionOrder(70)]
    [DisallowMultipleComponent]
    public sealed class DeckWetnessController : MonoBehaviour
    {
        /// <summary>Raised on a bow slam / hull touchdown with its strength 0..1 (LensDropletsController listens).</summary>
        public static event Action<float> Impact;

        [SerializeField] SimRunner runner;
        [Tooltip("Hull gelcoat, crossbeams, trampoline, ropes and hardware get wet; sails, glass and crew are skipped.")]
        [SerializeField] bool enableWetness = true;
        [Header("Wetting")]
        [Range(0f, 3f)] public float slamWetting = 1f;
        [Range(0f, 3f)] public float plungeWetting = 1f;
        [Range(0f, 3f)] public float sprayWetting = 1f;
        [Header("Drying")]
        [Tooltip("Seconds for full wetness to dry in still air (shortens with apparent wind speed).")]
        [Range(10f, 240f)] public float dryTimeSeconds = 70f;

        /// <summary>Current wetness 0..1.</summary>
        public float Wetness { get; private set; }

        static readonly int WetnessId = Shader.PropertyToID("_Wetness"), WetTimeId = Shader.PropertyToID("_FlWetTime");
        readonly List<Renderer> _renderers = new List<Renderer>(64);
        MaterialPropertyBlock _mpb;
        float _applied = -1f, _prevSlam, _slamCool;
        int _lastCount = -1; float _nextScan;

        /// <summary>Wet the boat directly (spray from other sources). Clamped to 0..1.</summary>
        public void AddSpray(float amount) => Wetness = Mathf.Clamp01(Wetness + amount);

        void Awake()
        {
            if (runner == null) runner = GetComponent<SimRunner>();
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
            _mpb = new MaterialPropertyBlock();
        }

        void OnEnable() { if (runner != null) runner.Rebuilt += Rescan; }
        void OnDisable() { if (runner != null) runner.Rebuilt -= Rescan; ClearAll(); }
        void Rescan() { _lastCount = -1; _nextScan = 0f; }

        void Scan()
        {
            _renderers.Clear();
            if (runner == null) return;
            var all = runner.GetComponentsInChildren<Renderer>(true);
            _lastCount = all.Length;
            DeckHardwareStyler.ApplyTo(runner.transform);   // close-up finishes (idempotent) before the wetness hooks in
            foreach (var r in all)
            {
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer) continue;
                bool ok = false;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty(WetnessId)) continue;
                    if (m.HasProperty("_Cloth") && m.GetVector("_Cloth").x > 0.5f) continue;   // sails
                    if (m.HasProperty("_Glass") && m.GetVector("_Glass").x > 0.5f) continue;   // glass
                    ok = true;
                }
                if (ok && !UnderCrew(r.transform)) _renderers.Add(r);
            }
            _applied = -1f;
        }

        bool UnderCrew(Transform t)
        {
            for (; t != null && t != runner.transform; t = t.parent)
                if (t.name.IndexOf("crew", StringComparison.OrdinalIgnoreCase) >= 0 || t.name.IndexOf("Group", StringComparison.Ordinal) == 0) return true;
            return false;
        }

        void LateUpdate()
        {
            if (runner == null || runner.Sim == null) return;
            if (Time.unscaledTime >= _nextScan)
            {   // boat models are built / swapped at runtime: rescan when the renderer count moves (once a second at most)
                _nextScan = Time.unscaledTime + 1f;
                if (runner.GetComponentsInChildren<Renderer>(true).Length != _lastCount) Scan();
            }
            Shader.SetGlobalFloat(WetTimeId, Time.time);
            if (runner.Paused) return;
            float dt = Mathf.Clamp(Time.deltaTime, 0f, 0.1f);
            var o = runner.Sim.Out;

            if (enableWetness)
            {
                _slamCool -= dt;
                float slam = (float)o.SlamIntensity;
                float edge = slam - _prevSlam; _prevSlam = slam;
                if (edge > 0.04f && _slamCool <= 0f)
                {   // a bow slam: soak the foredeck at once, and tell the lens
                    Wetness = Mathf.Max(Wetness, Mathf.Clamp01(0.55f + 0.45f * slam) * Mathf.Clamp01(slamWetting));
                    Wetness = Mathf.Clamp01(Wetness + 0.25f * slam * slamWetting);
                    _slamCool = 0.2f;
                    Impact?.Invoke(Mathf.Clamp01(slam));
                }
                float plunge = Mathf.Max(0f, (float)o.BowVerticalEntrySpeed);                       // m/s the bow is driving into the water
                float immersed = Mathf.Clamp01((float)o.BowImmersion * 4f);                         // bow buried in the surface
                float spray = Mathf.Clamp01((float)o.SpeedKt / 18f) * Mathf.Clamp01((float)o.HullWettedLength * 0.5f);   // hulls ploughing = continuous spray
                float rate = 0.45f * plunge * plungeWetting * immersed + 0.04f * spray * sprayWetting;
                Wetness = Mathf.Clamp01(Wetness + rate * dt);
            }
            // drying: slow, quicker in more apparent wind (Aws, m/s)
            float dry = (1f / dryTimeSeconds) * (1f + 0.25f * Mathf.Max(0f, (float)o.Aws));
            Wetness = Mathf.Max(0f, Wetness - dry * dt);
            if (!enableWetness) Wetness = 0f;

            if (Mathf.Abs(Wetness - _applied) > 0.004f || (Wetness == 0f && _applied != 0f)) Push();
        }

        void Push()
        {
            _applied = Wetness;
            for (int i = 0; i < _renderers.Count; i++)
            {
                var r = _renderers[i]; if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetFloat(WetnessId, Wetness);
                r.SetPropertyBlock(_mpb);
            }
        }

        void ClearAll()
        {
            if (_mpb == null) return;
            foreach (var r in _renderers) if (r != null) { r.GetPropertyBlock(_mpb); _mpb.SetFloat(WetnessId, 0f); r.SetPropertyBlock(_mpb); }
            _applied = -1f;
        }
    }
}
