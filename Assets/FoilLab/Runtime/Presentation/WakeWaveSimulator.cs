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
    /// <summary>Which wide-wake solver runs: the wave-equation field (Legacy) or the physical spectral field (WakeSpectralField,
    /// Docs/WAKE_OVERHAUL_PLAN.md). Spectral also sets the shader global _FLPhysicalWake to 1.</summary>
    public enum WakeSolver { Legacy, Spectral }

    public sealed class WakeWaveSimulator : MonoBehaviour
    {
        [Tooltip("Legacy: the wave-equation wake. Spectral: the physical wake (env FOILLAB_PHYSICAL_WAKE=1 or FoilLab/Wake/Physical wake). " +
                 "Switching at run time clears both.")]
        public WakeSolver solver = WakeSolver.Legacy;
        /// <summary>Set by the editor (WakeSolverMenu): true when the physical-wake menu is ticked; read at Init.</summary>
        public static System.Func<bool> EditorPhysicalWake;

        // F12 in game (editor or player): flip between the legacy and the physical wake to compare them; both restart calm
        float _toggleShownUntil;
        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || !kb.f12Key.wasPressedThisFrame) return;
            solver = solver == WakeSolver.Spectral ? WakeSolver.Legacy : WakeSolver.Spectral;
            _toggleShownUntil = Time.unscaledTime + 3f;
            Debug.Log("[FoilLab] Wake (F12): " + (solver == WakeSolver.Spectral ? "Physical (Spectral)" : "Legacy"));
        }

        void OnGUI()
        {
            if (Time.unscaledTime > _toggleShownUntil) return;
            string text = solver == WakeSolver.Legacy ? "Wake: Legacy  (F12)"
                : _spectralFailed ? "Wake: Physical unsupported here, Legacy running  (F12)"
                : "Wake: Physical  (F12)";
            var style = new GUIStyle(GUI.skin.box) { fontSize = 18, alignment = TextAnchor.MiddleCenter };
            GUI.Box(new Rect(Screen.width * 0.5f - 230, 24, 460, 36), text, style);
        }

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
            if (solver == WakeSolver.Spectral) return false;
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
        static readonly int IdPhysicalWake = Shader.PropertyToID("_FLPhysicalWake");
        static readonly int IdWakeBoat = Shader.PropertyToID("_FLWakeBoat");

        /// <summary>Set up the targets. small: low-end devices (384 texels over the same 120 m).</summary>
        public void Init(bool small, ComputeShader shader)
        {
            Release();
            Planner = new WakeWavePlanner(small);
            _cs = shader;
            if (System.Environment.GetEnvironmentVariable("FOILLAB_PHYSICAL_WAKE") == "1" || (EditorPhysicalWake != null && EditorPhysicalWake()))
                solver = WakeSolver.Spectral;
            _spectralShader = Resources.Load<ComputeShader>("FoilLabWakeSpectral");
            _spectralN = small ? 512 : 1024;
            _ran = solver;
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

        public void Clear() { if (Planner != null) Planner.Clear(); _surface?.Reset(); _pending = false; Snapshot = null; _field?.Clear(); }

        /// <summary>One frame: plan from the driver (window, wave speed, impulses), run the substeps, publish the globals.
        /// sim: the boat (rudder and board sources of the Spectral solver; without it Spectral uses the hulls alone).</summary>
        public void Step(WaterUniformDriver d, FoilSim sim = null)
        {
            if (!Supported || d == null) return;
            if (solver != _ran) SwitchSolver();
            if (solver == WakeSolver.Spectral && StepSpectral(d, sim)) return;
            Shader.SetGlobalFloat(IdPhysicalWake, 0f);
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
            Shader.SetGlobalFloat(IdPhysicalWake, 0f);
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
            _field?.Release(); _field = null; _sizedSurface = null; _spectralFailed = false;
            Shader.SetGlobalFloat(IdPhysicalWake, 0f);
        }

        // ------------------------------------------------------------------ Spectral solver (WakeSpectralField)
        ComputeShader _spectralShader;
        WakeSpectralField _field;
        int _spectralN;
        WakeSolver _ran;
        bool _spectralFailed;
        WakeSurface _sizedSurface;
        int _sizedN;
        readonly WakeFootprintSegment[] _segs = new WakeFootprintSegment[WakeSpectralField.MaxSegments];
        readonly WakeFootprintPoint[] _pts = new WakeFootprintPoint[WakeSpectralField.MaxPoints];
        readonly Vector4[] _blobs = new Vector4[WakeSpectralField.MaxBlobs * 3];

        /// <summary>The physical field while the Spectral solver runs (null before its first frame).</summary>
        public WakeSpectralField Spectral => _field;

        /// <summary>The solver changed at run time: both fields start again from calm water.</summary>
        void SwitchSolver()
        {
            _ran = solver;
            Planner?.Clear();
            _field?.Clear();
            _surface?.Reset(); _pending = false; Snapshot = null;
            if (solver == WakeSolver.Legacy && _surface != null && ReferenceEquals(_surface, _sizedSurface) && _sizedN != Planner.N)
                SizeSurface(Planner.N);
        }

        /// <summary>A WakeSurface of n x n (the readback's size), bound to the waves if they are.</summary>
        void SizeSurface(int n)
        {
            if (_surface != null && ReferenceEquals(_surface, _sizedSurface) && _sizedN == n) return;
            _surface = new WakeSurface(n);
            _sizedSurface = _surface; _sizedN = n;
            _pending = false;
            if (_waves != null) _waves.Wake = _surface;
        }

        /// <summary>One Spectral frame. False when the field cannot run (the legacy solver then runs this frame).</summary>
        bool StepSpectral(WaterUniformDriver d, FoilSim sim)
        {
            if (_field == null)
            {
                if (_spectralFailed) return false;
                _field = new WakeSpectralField();
                _field.Init(_spectralN, Planner.W, _spectralShader);
                if (!_field.Supported)
                {
                    _spectralFailed = true; _field.Release(); _field = null;
                    Debug.LogWarning("[FoilLab] Physical wake unsupported here (compute FoilLabWakeSpectral, a kernel or a texture format missing): the legacy wake runs.");
                    return false;
                }
            }
            var f = new WakeSpectralField.Frame { Dt = WakeSpectralField.ClampDt(d.Dt), Segments = _segs, Points = _pts, Blobs = _blobs };
            _field.Place(ref f, d.WakeCentreX, d.WakeCentreZ, d.CurrentX, d.CurrentZ);
            for (int i = 0; i < d.HullFxCount && i < d.Hulls.Length; i++) if (d.Hulls[i].Speed > f.BoatSpeed) f.BoatSpeed = d.Hulls[i].Speed;
            double dx = _field.Dx;
            if (sim != null)
            {
                WakeSpectralSources.BuildFootprint(d, sim, d.ContactPose, dx, f.OriginX, f.OriginZ, _segs, _pts, out f.SegmentCount, out f.PointCount);
                WakeSpectralSources.BuildBlobs(d, sim, d.ContactPose, f.Dt, dx, f.OriginX, f.OriginZ, _blobs, out f.BlobCount);
            }
            else
            {   // hulls only (no FoilSim: no blades, no deposit blobs)
                var sections = new System.ReadOnlySpan<HullSection>(d.RenderHullSections);
                int segs = 0;
                for (int h = 0; h < d.HullFxCount && (h + 1) * FoilSim.SectionCount <= sections.Length; h++)
                    segs += WakeSpectralReference.BuildHullSegments(sections.Slice(h * FoilSim.SectionCount, FoilSim.SectionCount), dx,
                        f.OriginX, f.OriginZ, new System.Span<WakeFootprintSegment>(_segs, segs, _segs.Length - segs));
                f.SegmentCount = segs; f.PointCount = 0; f.BlobCount = 0;
            }
            _field.Step(f);

            Shader.SetGlobalTexture(IdHeightTex, _field.Height);
            Shader.SetGlobalTexture(IdFoamTex, _field.Foam);
            Shader.SetGlobalVector(IdGrid, new Vector4((float)(_field.OriginX * dx), (float)(_field.OriginZ * dx), (float)_field.W, (float)dx));
            Shader.SetGlobalFloat(IdHeightScale, heightScale);
            Shader.SetGlobalFloat(IdPhysicalWake, 1f);
            Shader.SetGlobalVector(IdWakeBoat, new Vector4((float)d.BoatPosX, (float)d.BoatPosZ, 0f, 0f));   // the far-wake fade's origin
            _published = true;
            UpdatePhysicsSpectral(d);
            return true;
        }

        [Tooltip("Physical wake: log the read-back height's crest and trough every 3 s, to check against the plan's prediction " +
                 "(Hobie 16: 5 to 8 cm at 9 kt, 11 cm at 16 kt).")]
        public bool logPhysicalPeak = true;
        float _peakLogAt;
        /// <summary>Highest and lowest read-back height of the physical field at the last log, m (heightScale not applied).</summary>
        public float PhysicalPeak { get; private set; }
        public float PhysicalTrough { get; private set; }

        /// <summary>The read-back is the 2 x 2 mean at N = 1024, so a crest one texel wide reads a little low.</summary>
        void LogPeak(float[] buffer, double dx, WaterUniformDriver d)
        {
            _peakLogAt = Time.unscaledTime + 3f;
            float hi = 0f, lo = 0f;
            for (int i = 0; i < buffer.Length; i++) { float h = buffer[i]; if (h > hi) hi = h; else if (h < lo) lo = h; }
            PhysicalPeak = hi; PhysicalTrough = lo;
            double u = 0;
            for (int h = 0; h < d.HullFxCount; h++) u = System.Math.Max(u, d.Hulls[h].Speed);
            Debug.Log($"[FoilLab] Physical wake: crest +{hi * 100f:F1} cm, trough {lo * 100f:F1} cm, hull {u / 0.514444:F1} kt " +
                      $"(read-back {dx * 100:F0} cm texels, heightScale {heightScale:F2}; plan: 5 to 8 cm at 9 kt, 11 cm at 16 kt)");
        }

        /// <summary>UpdatePhysics for the Spectral field: reads back HalfHeight (N = 1024) or Height into a WakeSurface of its size.</summary>
        void UpdatePhysicsSpectral(WaterUniformDriver d)
        {
            if (_waves == null) return;
            var tex = _field.HalfHeight != null ? _field.HalfHeight : _field.Height;
            int n = tex.width;
            double dx = _field.W / n;
            SizeSurface(n);
            if (_pending)
            {
                if (!_request.done) return;
                _pending = false;
                if (!_request.hasError && Time.unscaledTime - _requestedAt < 0.15f)
                {
                    var buffer = _surface.WriteBuffer;
                    _request.GetData<float>().CopyTo(buffer);
                    _surface.Publish(_x, _z, dx, d.SeaTime, _scale);
                    Snapshot = buffer; SnapshotX = _x; SnapshotZ = _z; SnapshotDx = dx; SnapshotTime = d.SeaTime;
                    if (logPhysicalPeak && Time.unscaledTime >= _peakLogAt) LogPeak(buffer, dx, d);
                }
            }
            if (Time.unscaledTime - _requestedAt < 0.033f) return;
            _x = _field.OriginX * _field.Dx; _z = _field.OriginZ * _field.Dx;
            _scale = heightScale * (Diagnostics != null ? Diagnostics.physicsFeedback : 1f);
            _requestedAt = Time.unscaledTime;
            _request = AsyncGPUReadback.Request(tex, 0);
            _pending = true;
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
