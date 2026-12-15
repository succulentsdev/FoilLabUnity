// WakeWaveSimulator.cs — the boat's wake as a real-time, world-space wave-equation heightfield on the GPU. Each wet hull stamps
// a pressure dipole into a 120 m window that follows the boat; the wave equation spreads it into a V, neighbouring hulls' Vs
// cross and interfere, and the realistic water (WaterRealistic.shader) displaces its vertices by the height, bends its normals
// (and so its reflections and sun glints) by the height's slope, and grows its lacy foam where the crests are sharp.
//
// Three RFloat height targets ping-pong (previous, current, next) plus two ARGBHalf foam targets (R foam, G bubbles, B youth),
// stepped by FoilLabWakeWave.compute at 90 Hz in one command buffer per frame. The result goes out as globals:
//     _WakeHeightTex, _WakeFoamTex, _WakeGridParams (xy: web-frame xz of texel (0, 0)'s corner, z: window size m, w: texel m),
//     _WakeHeightScale. _WakeGridParams.z = 0 means off (the water then falls back to the older 64 m field, if any).
// EnvironmentView adds this component and calls Step once a frame after the water driver has run. No allocation per frame.
using UnityEngine;
using FoilLab.Sim;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class WakeWaveSimulator : MonoBehaviour
    {
        [Header("Wave")]
        [Tooltip("Vertical scale of the wake height on the water (1 = the simulated metres).")]
        [Range(0f, 3f)] public float heightScale = 1f;
        [Tooltip("Wet hull pressure and shear multiplier.")]
        [Range(0f, 4f)] public float hullGain = 1.25f;
        [Tooltip("0 = the old hull push laws (set by beam), 1 = each hull's push set by the water it displaces (Dec 15).")]
        [Range(0f, 1f)] public float displacementBudget = 1f;
        [Tooltip("Foil strut, rudder and ventilation sources.")]
        [Range(0f, 4f)] public float pointGain = 1f;
        [Tooltip("Seconds for a wave's height to fall to 37 % (the wake's length behind the boat).")]
        [Range(1f, 30f)] public float waveLife = 9f;
        [Tooltip("Viscosity on the surface velocity: smooths grid-scale ripples.")]
        [Range(0f, 0.08f)] public float viscosity = 0.006f;
        [Tooltip("Restoring frequency, rad/s: pulls the surface back to flat so a hull leaves crests and troughs, not a permanent mound.")]
        [Range(0f, 3f)] public float restoreRate = 1.85f;
        [Tooltip("Share of each hull's push that pulses: rings of crests inside the V.")]
        [Range(0f, 0.5f)] public float hullPulse = 0f;
        [Tooltip("Sponge border, share of the window on each side (absorbs waves so none reflect).")]
        [Range(0.04f, 0.15f)] public float spongeShare = 0.09f;

        [Header("Foam")]
        [Tooltip("Seconds for crest foam to fade once the crest has moved on.")]
        [Range(0.2f, 6f)] public float foamLife = 0.9f;
        [Tooltip("Seconds for the turquoise bubble trail to fade.")]
        [Range(1f, 20f)] public float bubbleLife = 7f;
        [Tooltip("Seconds for fresh foam to age (drives the lace's erosion).")]
        [Range(0.5f, 12f)] public float youthLife = 4f;
        [Tooltip("Curvature (1/m) where a crest starts making foam, and the range over which it reaches full.")]
        public Vector2 crestCurvature = new Vector2(0.12f, 0.42f);
        [Tooltip("Crest height (m) where foam starts, and the range over which it reaches full.")]
        public Vector2 crestHeight = new Vector2(0.02f, 0.08f);
        [Tooltip("Slope where steep water (arms piling into each other) starts making foam, and its range.")]
        public Vector2 steepness = new Vector2(0.12f, 0.10f);
        [Tooltip("Weight of the steepness term against the curvature term.")]
        [Range(0f, 2f)] public float steepWeight = 0.6f;
        [Tooltip("Foam made per second on a full crest.")]
        [Range(0f, 6f)] public float crestFoamRate = 2.4f;
        [Tooltip("0 = foam follows speed (the hulls foam from a slow walk). 1 = white water follows the energy the hulls spend making " +
                 "waves: calm below Fr 0.3, the old amount at Fr 0.5, heavier and longer fast, with a churned wash behind each stern; " +
                 "wake crests foam by their height squared (wave energy), so small slow crests stay clear (Dec 15).")]
        [Range(0f, 1f)] public float whiteWater = 1f;

        /// <summary>Diagnostic gains (EnvironmentView sets them; null or all 1 changes nothing).</summary>
        public WakeDiagnostics Diagnostics;
        /// <summary>The last height snapshot read back for physics, raw simulated metres (heightScale not applied), row-major
        /// N x N with x along rows; web-frame corner xz and texel size. Null until the first readback. Read-only for logging.</summary>
        public float[] Snapshot { get; private set; }
        public double SnapshotX, SnapshotZ, SnapshotDx, SnapshotTime;
        public WakeWavePlanner Planner { get; private set; }
        public bool Supported { get; private set; }
        public double W => Planner != null ? Planner.W : 0;
        public RenderTexture Height => _h1;
        public RenderTexture Foam => _f0;

        ComputeShader _cs;
        int _kernel, _kShiftH, _kShiftF;
        RenderTexture _h0, _h1, _h2, _f0, _f1;   // h0 previous, h1 current, h2 next; f0 current foam, f1 next
        ComputeBuffer _stamps;
        CommandBuffer _cmd;
        readonly Vector4[] _stampData = new Vector4[WakeWavePlanner.MaxSubsteps * WakeWavePlanner.MaxStamps * WakeWavePlanner.Vec4PerStamp];
        readonly WakeImpulse[] _impulses = new WakeImpulse[WakeWavePlanner.MaxStamps];
        readonly WakeImpulse[] _external = new WakeImpulse[WakeWavePlanner.MaxStamps / 2];
        int _externalCount;

        /// <summary>Queue one impulse for the next <see cref="Step"/> (call it each frame from Update or LateUpdate before the
        /// EnvironmentView's LateUpdate; the queue empties every Step). Web frame metres: X = Unity x, Z = −Unity z; DirX/DirZ
        /// the hull's heading in the same frame; Accel in m/s² (positive heaps the water up, negative presses a trough).
        /// Up to 16 per frame; returns false once full or when the simulator is off.</summary>
        public bool AddImpulse(in WakeImpulse impulse)
        {
            if (!Supported || _externalCount >= _external.Length) return false;
            _external[_externalCount++] = impulse;
            return true;
        }
        bool _published;

        static readonly int IdHPrev = Shader.PropertyToID("_HPrev"), IdHCur = Shader.PropertyToID("_HCur"),
            IdFoamIn = Shader.PropertyToID("_FoamIn"), IdHNext = Shader.PropertyToID("_HNext"), IdFoamOut = Shader.PropertyToID("_FoamOut"),
            IdStamps = Shader.PropertyToID("_Stamps"), IdN = Shader.PropertyToID("_N"), IdBase = Shader.PropertyToID("_StampBase"),
            IdCount = Shader.PropertyToID("_StampCount"), IdShift = Shader.PropertyToID("_Shift"), IdC2 = Shader.PropertyToID("_C2"),
            IdDamp = Shader.PropertyToID("_Damp"), IdNu = Shader.PropertyToID("_Nu"), IdSpring = Shader.PropertyToID("_Spring"), IdSponge = Shader.PropertyToID("_Sponge"),
            IdDx = Shader.PropertyToID("_Dx"), IdHMax = Shader.PropertyToID("_HMax"), IdFoamK = Shader.PropertyToID("_FoamK"),
            IdBubK = Shader.PropertyToID("_BubK"), IdYouthK = Shader.PropertyToID("_YouthK"), IdCrest = Shader.PropertyToID("_Crest"),
            IdSteep = Shader.PropertyToID("_Steep"), IdDt = Shader.PropertyToID("_Dt"), IdWhite = Shader.PropertyToID("_WhiteWater"),
            IdSrcH = Shader.PropertyToID("_ShiftSrcH"), IdDstH = Shader.PropertyToID("_ShiftDstH"),
            IdSrcF = Shader.PropertyToID("_ShiftSrcF"), IdDstF = Shader.PropertyToID("_ShiftDstF");
        internal static readonly int IdHeightTex = Shader.PropertyToID("_WakeHeightTex"), IdFoamTex = Shader.PropertyToID("_WakeFoamTex"),
            IdGrid = Shader.PropertyToID("_WakeGridParams"), IdHeightScale = Shader.PropertyToID("_WakeHeightScale");

        /// <summary>Set up the targets. small: low-end devices (384 texels over the same 120 m).</summary>
        public void Init(bool small, ComputeShader shader)
        {
            Release();
            Planner = new WakeWavePlanner(small);
            _cs = shader;
            Supported = shader != null && SystemInfo.supportsComputeShaders
                && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RFloat)
                && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            if (Supported)
            {
                _kernel = shader.FindKernel("Step");
                _kShiftH = shader.FindKernel("ShiftHeight");
                _kShiftF = shader.FindKernel("ShiftFoam");
                Supported = shader.IsSupported(_kernel) && shader.IsSupported(_kShiftH) && shader.IsSupported(_kShiftF);
            }
            if (!Supported) { Shader.SetGlobalVector(IdGrid, Vector4.zero); return; }
            int n = Planner.N;
            _h0 = Make(n, RenderTextureFormat.RFloat, "Height A");
            _h1 = Make(n, RenderTextureFormat.RFloat, "Height B");
            _h2 = Make(n, RenderTextureFormat.RFloat, "Height C");
            _f0 = Make(n, RenderTextureFormat.ARGBHalf, "Foam A");
            _f1 = Make(n, RenderTextureFormat.ARGBHalf, "Foam B");
            _stamps = new ComputeBuffer(_stampData.Length, 16, ComputeBufferType.Structured);
            _cmd = new CommandBuffer { name = "FoilLab Wake Wave" };
            Planner.Clear();
        }

        static RenderTexture Make(int n, RenderTextureFormat fmt, string tag)
        {
            var rt = new RenderTexture(n, n, 0, fmt, RenderTextureReadWrite.Linear)
            {
                name = "FoilLab Wake Wave " + tag, enableRandomWrite = true, filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp, useMipMap = false, autoGenerateMips = false, hideFlags = HideFlags.HideAndDontSave,
            };
            rt.Create();
            return rt;
        }

        public void Clear() { if (Planner != null) Planner.Clear(); _surface?.Reset(); _pending = false; Snapshot = null; }

        /// <summary>One frame: plan from the driver (window, wave speed, impulses), run the substeps, publish the globals.</summary>
        public void Step(WaterUniformDriver d)
        {
            if (!Supported || d == null) return;
            var p = Planner;
            p.HullGain = hullGain; p.PointGain = pointGain; p.HullOsc = hullPulse; p.DisplacementBudget = displacementBudget; p.WhiteWater = whiteWater;
            p.BowMoundGain = Diagnostics != null ? Diagnostics.bowMound : 1;
            p.AcrossAccelGain = Diagnostics != null ? Diagnostics.acrossAccel : 1;
            int ext = _externalCount;
            System.Array.Copy(_external, _impulses, ext);
            _externalCount = 0;
            int count = ext + p.BuildImpulses(d.Hulls, d.HullFxCount, d.WakeSources, d.WakeCount,
                new System.Span<WakeImpulse>(_impulses, ext, _impulses.Length - ext));
            p.Plan(d.Dt, d.WakeCentreX, d.WakeCentreZ, d.WakeWaveSpeed, new System.ReadOnlySpan<WakeImpulse>(_impulses, 0, count),
                d.CurrentX, d.CurrentZ);

            if (p.ClearPending || p.Substeps > 0)
            {
                _cmd.Clear();
                if (p.ClearPending)
                {
                    _surface?.Reset(); _pending = false;
                    ClearTarget(_h0); ClearTarget(_h1); ClearTarget(_h2); ClearTarget(_f0); ClearTarget(_f1);
                    p.ClearPending = false;
                }
                if (p.Substeps > 0)
                {
                    var s = p.Stamps;
                    int used = p.Substeps * WakeWavePlanner.MaxStamps * WakeWavePlanner.Vec4PerStamp;
                    for (int i = 0; i < used; i++) _stampData[i] = new Vector4(s[i * 4], s[i * 4 + 1], s[i * 4 + 2], s[i * 4 + 3]);
                    _stamps.SetData(_stampData, 0, 0, used);
                    double dt = WakeWavePlanner.DT;
                    var cs = _cs;
                    _cmd.SetComputeIntParam(cs, IdN, p.N);
                    _cmd.SetComputeIntParam(cs, IdCount, p.StampCount);
                    _cmd.SetComputeFloatParam(cs, IdC2, (float)p.C2);
                    _cmd.SetComputeFloatParam(cs, IdDamp, (float)(1 - System.Math.Exp(-dt / Mathf.Max(waveLife, 0.1f))));
                    _cmd.SetComputeFloatParam(cs, IdNu, viscosity);
                    _cmd.SetComputeFloatParam(cs, IdSpring, (float)(restoreRate * restoreRate * dt * dt));
                    _cmd.SetComputeFloatParam(cs, IdSponge, spongeShare * p.N);
                    _cmd.SetComputeFloatParam(cs, IdDx, (float)p.Dx);
                    _cmd.SetComputeFloatParam(cs, IdHMax, 0.38f);
                    _cmd.SetComputeFloatParam(cs, IdFoamK, (float)System.Math.Exp(-dt / Mathf.Max(foamLife, 0.05f)));
                    _cmd.SetComputeFloatParam(cs, IdBubK, (float)System.Math.Exp(-dt / Mathf.Max(bubbleLife, 0.05f)));
                    _cmd.SetComputeFloatParam(cs, IdYouthK, (float)System.Math.Exp(-dt / Mathf.Max(youthLife, 0.05f)));
                    _cmd.SetComputeVectorParam(cs, IdCrest, new Vector4(crestCurvature.x, Mathf.Max(crestCurvature.y, 1e-4f),
                        crestHeight.x, Mathf.Max(crestHeight.y, 1e-4f)));
                    _cmd.SetComputeVectorParam(cs, IdSteep, new Vector4(steepness.x, Mathf.Max(steepness.y, 1e-4f), steepWeight, crestFoamRate));
                    _cmd.SetComputeFloatParam(cs, IdDt, (float)dt);
                    _cmd.SetComputeFloatParam(cs, IdWhite, Mathf.Clamp01(whiteWater));
                    _cmd.SetComputeBufferParam(cs, _kernel, IdStamps, _stamps);
                    int groups = (p.N + 7) / 8;
                    if (p.ShiftX != 0 || p.ShiftZ != 0)
                    {   // the window moved: carry both time levels and the foam across (h2 is free as scratch)
                        _cmd.SetComputeVectorParam(cs, IdShift, new Vector4(p.ShiftX, p.ShiftZ, 0, 0));
                        ShiftH(cs, ref _h0, groups);
                        ShiftH(cs, ref _h1, groups);
                        _cmd.SetComputeTextureParam(cs, _kShiftF, IdSrcF, _f0);
                        _cmd.SetComputeTextureParam(cs, _kShiftF, IdDstF, _f1);
                        _cmd.DispatchCompute(cs, _kShiftF, groups, groups, 1);
                        (_f0, _f1) = (_f1, _f0);
                    }
                    for (int k = 0; k < p.Substeps; k++)
                    {
                        _cmd.SetComputeIntParam(cs, IdBase, k * WakeWavePlanner.MaxStamps * WakeWavePlanner.Vec4PerStamp);
                        _cmd.SetComputeTextureParam(cs, _kernel, IdHPrev, _h0);
                        _cmd.SetComputeTextureParam(cs, _kernel, IdHCur, _h1);
                        _cmd.SetComputeTextureParam(cs, _kernel, IdFoamIn, _f0);
                        _cmd.SetComputeTextureParam(cs, _kernel, IdHNext, _h2);
                        _cmd.SetComputeTextureParam(cs, _kernel, IdFoamOut, _f1);
                        _cmd.DispatchCompute(cs, _kernel, groups, groups, 1);
                        (_h0, _h1, _h2) = (_h1, _h2, _h0);
                        (_f0, _f1) = (_f1, _f0);
                    }
                }
                Graphics.ExecuteCommandBuffer(_cmd);
            }
            Publish();
            UpdatePhysics(d);
        }

        WaveModel _waves;
        WakeSurface _surface;
        AsyncGPUReadbackRequest _request;
        bool _pending;
        double _x, _z, _scale;
        float _requestedAt;

        public void BindWaves(WaveModel waves)
        {
            if (ReferenceEquals(waves, _waves)) return;
            Disconnect();
            if (waves == null || !Supported || !SystemInfo.supportsAsyncGPUReadback) return;
            _waves = waves;
            _surface ??= new WakeSurface(Planner.N);
            waves.Wake = _surface;
        }

        void Disconnect()
        {
            if (_waves != null && ReferenceEquals(_waves.Wake, _surface)) _waves.Wake = null;
            _waves = null;
            _surface?.Reset();
            _pending = false;
        }

        void UpdatePhysics(WaterUniformDriver d)
        {
            if (_waves == null) return;
            if (_pending)
            {
                if (!_request.done) return;
                _pending = false;
                if (!_request.hasError && Time.unscaledTime - _requestedAt < 0.15f)
                {
                    var buffer = _surface.WriteBuffer;
                    _request.GetData<float>().CopyTo(buffer);
                    _surface.Publish(_x, _z, Planner.Dx, d.SeaTime, _scale);
                    Snapshot = buffer; SnapshotX = _x; SnapshotZ = _z; SnapshotDx = Planner.Dx; SnapshotTime = d.SeaTime;
                }
            }
            if (Planner.Substeps == 0 || Time.unscaledTime - _requestedAt < 0.033f) return;
            _x = Planner.OriginX; _z = Planner.OriginZ;
            _scale = heightScale * (Diagnostics != null ? Diagnostics.physicsFeedback : 1f);
            _requestedAt = Time.unscaledTime;
            _request = AsyncGPUReadback.Request(_h1, 0);
            _pending = true;
        }

        /// <summary>Copy one height level across by the window's move into the scratch target, then swap them.</summary>
        void ShiftH(ComputeShader cs, ref RenderTexture level, int groups)
        {
            _cmd.SetComputeTextureParam(cs, _kShiftH, IdSrcH, level);
            _cmd.SetComputeTextureParam(cs, _kShiftH, IdDstH, _h2);
            _cmd.DispatchCompute(cs, _kShiftH, groups, groups, 1);
            (level, _h2) = (_h2, level);
        }

        void ClearTarget(RenderTexture rt) { _cmd.SetRenderTarget(rt); _cmd.ClearRenderTarget(false, true, Color.clear); }

        void Publish()
        {
            var p = Planner;
            if (!Supported || !p.Published) { Unpublish(); return; }
            Shader.SetGlobalTexture(IdHeightTex, _h1);
            Shader.SetGlobalTexture(IdFoamTex, _f0);
            Shader.SetGlobalVector(IdGrid, new Vector4((float)p.OriginX, (float)p.OriginZ, (float)p.W, (float)p.Dx));
            Shader.SetGlobalFloat(IdHeightScale, heightScale);
            _published = true;
        }

        /// <summary>Turn the water's use of this field off (paused while the web look is showing).</summary>
        public void Unpublish()
        {
            Disconnect();
            if (!_published) return;
            Shader.SetGlobalVector(IdGrid, Vector4.zero);
            _published = false;
        }

        void Release()
        {
            Disconnect();
            _surface = null;
            if (_published || Supported) Shader.SetGlobalVector(IdGrid, Vector4.zero);
            _published = false;
            _cmd?.Release(); _cmd = null;
            _stamps?.Release(); _stamps = null;
            Free(ref _h0); Free(ref _h1); Free(ref _h2); Free(ref _f0); Free(ref _f1);
            Supported = false;
        }

        static void Free(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            Destroy(rt);
            rt = null;
        }

        void OnDisable() => Unpublish();
        void OnDestroy() => Release();
    }
}
