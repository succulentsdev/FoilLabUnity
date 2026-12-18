// SprayClumpView.cs — the mid-size bow spray layer: clumps, blobs and torn ligaments of whitewater, 5..30 cm across,
// between BowSplashParticles' 2..14 mm droplets and the bow sheet mesh. GPU pool (SprayClumpParticles.compute) drawn by
// SprayClump.shader as flipbook quads with six-way lighting.
//
// It does not own emitters: WakeParticleView hands over the droplet pool's emitter buffer each frame, so clumps leave the
// same lip / chine / appendage sources with the same strengths and the same sea-kill logic. Hook-up lives in
// WakeParticleView (it creates, pushes, clears and disposes this).
//
// Textures (Resources/, 2048x2048, 8x8 frames, linear): FoilLabSprayClumps_RLT.png and FoilLabSprayClumps_BBF.png, channels
// described in SprayClump.shader. If either is missing the shader draws a procedural lumpy blob and one warning is logged.
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class SprayClumpView : System.IDisposable
    {
        public const int Capacity = 6144;
        /// <summary>Clumps spawned per droplet-rate unit (droplet flux of 30,000/s gives ~135 clumps/s).</summary>
        public const float ClumpsPerDroplet = 0.0045f;

        /// <summary>A/B switch for the layer: off = no emit, no step, no draw (pool is cleared on the way back on).</summary>
        public static bool Enabled = true;
        /// <summary>Emission and opacity multiplier (1 = tuned); 0 hides the layer.</summary>
        public static float Gain = 1f;
        /// <summary>Diameter multiplier (1 = 5..30 cm) and launch speed multiplier (1 = tuned).</summary>
        public static float SizeScale = 1f, SpeedScale = 1f;

        public bool Supported { get; private set; }
        public readonly Material Material;
        public int Emitted;

        readonly ComputeShader _cs;
        readonly ComputeBuffer _particles;
        readonly int _kInit, _kSim, _layer;
        readonly Texture2D _rlt, _bbf;
        float _carry;
        int _cursor, _frame;
        bool _clearPending = true, _wasOn;
        static bool _warned;

        static readonly int IdParticles = Shader.PropertyToID("_Particles"), IdEmitters = Shader.PropertyToID("_Emitters");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Enabled = true; Gain = 1f; SizeScale = 1f; SpeedScale = 1f; _warned = false; }

        public SprayClumpView(int layer, ComputeShader cs, Shader shader)
        {
            _layer = layer;
            _cs = cs;
            var sh = shader != null ? shader : Shader.Find("FoilLab/SprayClump");
            Supported = cs != null && sh != null && sh.isSupported && SystemInfo.supportsComputeShaders
                && cs.HasKernel("Init") && cs.HasKernel("Simulate");
            if (Supported)
            {
                _kInit = cs.FindKernel("Init");
                _kSim = cs.FindKernel("Simulate");
                Supported = cs.IsSupported(_kInit) && cs.IsSupported(_kSim);
            }
            if (!Supported) { Debug.LogWarning("[FoilLab] Spray clumps OFF: compute=" + (cs != null) + " shader=" + (sh != null && sh.isSupported)); return; }

            _particles = new ComputeBuffer(Capacity, 48, ComputeBufferType.Structured);
            Material = new Material(sh) { name = "FoilLab Spray Clumps (runtime)", hideFlags = HideFlags.HideAndDontSave };
            Material.SetBuffer(IdParticles, _particles);

            _rlt = Resources.Load<Texture2D>("FoilLabSprayClumps_RLT");
            _bbf = Resources.Load<Texture2D>("FoilLabSprayClumps_BBF");
            bool tex = _rlt != null && _bbf != null;
            if (tex)
            {
                Material.SetTexture("_ClumpRLT", _rlt);
                Material.SetTexture("_ClumpBBF", _bbf);
            }
            else if (!_warned)
            {
                _warned = true;
                Debug.LogWarning("[FoilLab] Spray clump flipbooks not found (Resources/FoilLabSprayClumps_RLT.png, _BBF.png): using the procedural blob stand-in.");
            }
            Material.SetFloat("_HasTex", tex ? 1f : 0f);
        }

        public void Clear() { _clearPending = true; _carry = 0f; _wasOn = false; }

        /// <summary>Per frame, after the droplet emitters are uploaded. emitters: the droplet pool's emitter buffer
        /// (stride 32 or 48 B, read from its own stride); cumulative: posStrength.w is a running total (GatherSpray) rather
        /// than a per-emitter rate; dropletRate: the droplet pool's emission rate (per s) this frame; sourceVel: the
        /// emitter velocity in Unity world xz (what BowSplashParticles gets as _SourceVelocity); wind: true wind, Unity xz.</summary>
        public void Push(ComputeBuffer emitters, int emitterCount, bool cumulative, float dropletRate, float dt,
                         Vector3 sourceVel, Vector3 wind, float oceanAmp, Bounds bounds, bool underwater)
        {
            if (!Supported || emitters == null) return;
            if (!Enabled || Gain <= 0f || underwater) { _wasOn = false; return; }
            if (!_wasOn) { _clearPending = true; _carry = 0f; }
            _wasOn = true;
            _frame++;

            var cs = _cs;
            cs.SetInt("_ParticleCount", Capacity);
            if (_clearPending)
            {
                cs.SetBuffer(_kInit, IdParticles, _particles);
                cs.Dispatch(_kInit, (Capacity + 255) / 256, 1, 1);
                _cursor = 0;
                _clearPending = false;
            }

            _carry += Mathf.Max(0f, dropletRate) * ClumpsPerDroplet * Gain * dt;
            int emit = Mathf.Min((int)_carry, Capacity / 4);
            _carry -= (int)_carry;
            Emitted = emit;
            if (emitterCount <= 0) emit = 0;

            cs.SetInt("_EmitterCount", emitterCount);
            cs.SetInt("_EmitterStride", Mathf.Max(2, emitters.stride / 16));
            cs.SetInt("_EmitterCumulative", cumulative ? 1 : 0);
            cs.SetInt("_EmitStart", _cursor);
            cs.SetInt("_EmitCount", emit);
            cs.SetInt("_FrameSeed", _frame * 3 + 1);
            cs.SetFloat("_DeltaTime", dt);
            cs.SetFloat("_OceanY", 0f);
            cs.SetFloat("_OceanAmp", oceanAmp);
            cs.SetFloat("_SizeScale", SizeScale);
            cs.SetFloat("_SpeedScale", SpeedScale);
            cs.SetVector("_WindVelocity", new Vector4(wind.x, 0f, wind.z, 0.6f));
            cs.SetVector("_SourceVelocity", new Vector4(sourceVel.x, 0f, sourceVel.z, 0f));
            cs.SetBuffer(_kSim, IdParticles, _particles);
            cs.SetBuffer(_kSim, IdEmitters, emitters);
            cs.Dispatch(_kSim, (Capacity + 255) / 256, 1, 1);
            _cursor = (_cursor + emit) % Capacity;

            Material.SetFloat("_OceanY", 0f);
            Material.SetFloat("_OceanAmp", oceanAmp);
            Material.SetFloat("_Opacity", 0.95f * Mathf.Min(Gain, 1.5f));
            Graphics.RenderPrimitives(new RenderParams(Material)
            {
                worldBounds = bounds,
                layer = _layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            }, MeshTopology.Triangles, Capacity * 6);
        }

        public void Dispose()
        {
            _particles?.Release();
            if (Material != null) Object.Destroy(Material);
        }
    }
}
