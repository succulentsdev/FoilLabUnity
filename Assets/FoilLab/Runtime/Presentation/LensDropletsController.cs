// LensDropletsController.cs — impact-driven water droplets on the lens, for the Helm (first-person) view.
// Droplets are spawned only by bow slams / hull touchdowns (DeckWetnessController.Impact) and by sustained heavy spray (fast, soaked
// boat); never in calm light air. They sit on the screen perimeter (the centre stays clear), slide down with gravity and evaporate in
// ~2-4 s. State is a fixed array (no allocation); the single fullscreen pass (LensDropletsPass) is skipped while none is alive.
using UnityEngine;
using UnityEngine.InputSystem;

namespace FoilLab
{
    /// <summary>Shared droplet state read by LensDropletsPass.</summary>
    public static class LensDroplets
    {
        public const int Max = 24;
        public static bool Active; public static Camera ViewCamera; public static float Glint = 0.6f;
        public static readonly Vector4[] Drops = new Vector4[Max];   // xy uv, z radius (screen heights), w alpha
    }

    [DefaultExecutionOrder(80)]
    [DisallowMultipleComponent]
    public sealed class LensDropletsController : MonoBehaviour
    {
        [Tooltip("Master switch (also the hotkey). Droplets still only appear on impacts and heavy spray.")]
        public bool enableLensDroplets = true;
        public Key toggleKey = Key.L;
        [Range(0f, 2f)] public float intensity = 1f;
        [Tooltip("Seconds a droplet lives before it has evaporated.")]
        public Vector2 lifetime = new Vector2(2f, 4f);

        [SerializeField] CameraRig rig;
        [SerializeField] Camera cam;
        DeckWetnessController _wet;
        SimRunner _runner;

        readonly float[] _vy = new float[LensDroplets.Max], _age = new float[LensDroplets.Max], _life = new float[LensDroplets.Max], _delay = new float[LensDroplets.Max], _r0 = new float[LensDroplets.Max];
        float _sprayTimer;

        void Awake()
        {
            if (rig == null) rig = GetComponent<CameraRig>();
            if (cam == null) cam = Camera.main;
            _wet = GetComponent<DeckWetnessController>();
            _runner = FindFirstObjectByType<SimRunner>();
        }
        void OnEnable() { _inst = this; DeckWetnessController.Impact += OnImpact; }
        void OnDisable() { DeckWetnessController.Impact -= OnImpact; LensDroplets.Active = false; }

        /// <summary>SkylineCapture's drone cameras: droplets show (and impacts spawn them) outside the Helm view too.</summary>
        public static bool ForceView;
        static LensDropletsController _inst;
        /// <summary>Flick n droplets on the lens now (strength 0..1 sets their size).</summary>
        public static void Splash(float strength, int n)
        {
            if (_inst == null || !_inst.enableLensDroplets) return;
            for (int i = 0; i < n; i++) _inst.Spawn(strength);
        }

        bool InHelm => ForceView || (rig != null && rig.Current == CameraRig.Preset.Fpv && !rig.InIntro);

        void OnImpact(float strength)
        {
            if (!enableLensDroplets || !InHelm) return;
            int n = Mathf.RoundToInt((2f + 9f * strength) * intensity);
            for (int i = 0; i < n; i++) Spawn(strength);
        }

        void Spawn(float strength)
        {
            int slot = -1; float oldest = -1f;
            for (int i = 0; i < LensDroplets.Max; i++)
            {
                if (LensDroplets.Drops[i].w <= 0.001f) { slot = i; break; }
                if (_age[i] > oldest) { oldest = _age[i]; slot = i; }
            }
            if (slot < 0) return;
            // perimeter bands: left / right edges, the top and the bottom strips; never the middle
            float x, y; int band = Random.Range(0, 4);
            if (band == 0) { x = Random.Range(0.02f, 0.2f); y = Random.Range(0.08f, 0.95f); }
            else if (band == 1) { x = Random.Range(0.8f, 0.98f); y = Random.Range(0.08f, 0.95f); }
            else if (band == 2) { x = Random.Range(0.05f, 0.95f); y = Random.Range(0.82f, 0.97f); }
            else { x = Random.Range(0.05f, 0.95f); y = Random.Range(0.03f, 0.14f); }
            float r = Random.Range(0.010f, 0.020f) * (0.8f + 0.9f * strength);
            _r0[slot] = r; _age[slot] = 0f; _vy[slot] = 0f;
            _life[slot] = Random.Range(lifetime.x, lifetime.y); _delay[slot] = Random.Range(0.3f, 1.1f);
            LensDroplets.Drops[slot] = new Vector4(x, y, r, 1f);
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb[toggleKey].wasPressedThisFrame) enableLensDroplets = !enableLensDroplets;

            float dt = Time.deltaTime;
            // sustained heavy spray: a fast, soaked boat flicks the odd drop on the lens (never in calm light air)
            if (enableLensDroplets && InHelm && _wet != null && _runner != null && _runner.Sim != null && !_runner.Paused)
            {
                var o = _runner.Sim.Out;
                if (_wet.Wetness > 0.85f && o.SpeedKt > 12.0)
                {
                    _sprayTimer -= dt;
                    if (_sprayTimer <= 0f) { _sprayTimer = Random.Range(0.8f, 1.8f) / Mathf.Max(0.3f, intensity); Spawn(0.25f); }
                }
            }

            bool any = false;
            for (int i = 0; i < LensDroplets.Max; i++)
            {
                var d = LensDroplets.Drops[i];
                if (d.w <= 0.001f) continue;
                _age[i] += dt;
                float t = _age[i] / _life[i];
                if (t >= 1f || !enableLensDroplets) { d.w = 0f; LensDroplets.Drops[i] = d; continue; }
                if (_age[i] > _delay[i])
                {   // gravity: accelerates down with stick-slip, shedding size as it leaves a trail
                    _vy[i] = Mathf.Min(_vy[i] + 0.035f * dt * (0.5f + Mathf.PerlinNoise(i * 3.1f, Time.time * 2f)), 0.16f);
                    d.y -= _vy[i] * dt;
                    d.z = _r0[i] * Mathf.Lerp(1f, 0.55f, t);
                }
                d.w = Mathf.Clamp01((1f - t) * 3.5f) * Mathf.Clamp01(_age[i] * 12f);   // quick pop-in, slow evaporation
                if (d.y < -0.05f) d.w = 0f;
                LensDroplets.Drops[i] = d;
                if (d.w > 0.001f) any = true;
            }
            LensDroplets.Active = any && enableLensDroplets && InHelm;
            LensDroplets.ViewCamera = cam;
        }
    }
}
