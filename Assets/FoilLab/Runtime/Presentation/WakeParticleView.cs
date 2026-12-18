// WakeParticleView.cs — host controller for the two GPU wake-particle pools: 30k surface foam
// (WakeFoamParticles.compute -> WakeFoamPoint.shader, indirect instanced discs) and 15k ballistic bow splash
// (BowSplashParticles.compute -> BowSplashPoint.shader, procedural velocity-stretched quads). EnvironmentView
// owns it and calls Push once a frame after WaterUniformDriver.Update, next to _sheets.Push. This file only
// uploads <= 64 emitters a frame (band stations per hull side and stern, plus the appendage-pierce snapshot)
// and dispatches; integration, death and compaction are on the GPU. No per-frame GC: arrays, buffers, the quad
// mesh and RenderParams inputs are allocated once in the constructor. Foam draws on layer 0 so it appears in
// the planar reflection; splash draws on the owner's no-reflect layer and stays out of the mirror.
//
// Loading: both particle computes live in Resources/ (Resources.Load by EnvironmentView) and arrive as
// constructor arguments, exactly as EnvironmentView's bowSheetShader/fineSprayShader fields feed BowSheetView /
// FoamSprayView. The render shaders keep that pattern's fallback: null -> Shader.Find("FoilLab/WakeFoamPoint")
// / Shader.Find("FoilLab/BowSplashPoint"). Each pool disables independently if its compute, shader or kernels
// are missing, leaving the ribbon trails / FineSpray path carrying the wake alone.
//
// Placement (the dark trough): foam is born on the shoulder lip and in the stern churn, never in the trough
// outboard of the shoulder — the trough stays dark because nothing is emitted there, and foam only reaches it
// by drifting. Splash is thrown from the lip itself. Emission is continuous and proportional to film flow /
// hull strength, carried fractionally across frames so the rate does not pulse with frame rate.
using System.Runtime.InteropServices;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class WakeParticleView : System.IDisposable
    {
        public const int FoamCapacity = 30000, SplashCapacity = 15000;
        const int StationsPerSide = 3, SternStations = 3;
        const int EmittersPerHull = 2 * StationsPerSide + SternStations;   // 9: band stations, not one point per side
        const int MaxEmitters = 64;   // BowSplashParticles' BOW_MAX_EMITTERS; hull bands + pierce snapshot, guarded
        // Shoulder stations tile the entry run as segments [0,.12) [.12,.28) [.28,.50): the emitter sits at
        // the segment centre (aft offset half a segment from its start) and alongHalf is half the segment,
        // so bands neither overlap nor spawn ahead of the stem the way a fixed 0.6..1.5 m band did.
        static readonly double[] StationSeg = { 0.0, 0.12, 0.28, 0.50 };   // segment bounds, frac of entry run
        static readonly double[] StationWeight = { 0.5, 0.3, 0.2 };
        static readonly double[] StationVyTaper = { 1.0, 0.82, 0.64 };   // splash sheet height falls aft
        static readonly double[] SternWeight = { 0.25, 0.5, 0.25 };   // port, centre, starboard churn

        /// <summary>A/B switch for both pools (Shift+F4 in Play, checked in Push like WaterStyleControls' F8;
        /// F2-F12 are all taken). Off: no emit, no step, no draw; buffers stay allocated and are cleared on the
        /// way back on, so the comparison is against the pre-particle wake with nothing stale popping in.</summary>
        public static bool Enabled = false; // default A (legacy) until Grant approves B from matched captures
        /// <summary>Emission multipliers (1 = tuned).</summary>
        public float FoamGain = 1f, SplashGain = 1f;
        /// <summary>Legacy field, kept so the owner's assignment still compiles. Splash is independent of
        /// BowSheetView.Gain (in particle mode the sheet ribbon is suppressed to 0.25, which must not quarter
        /// the droplets replacing it); SplashGain alone scales splash. This value is ignored.</summary>
        public float BowSheetGain = 1f;
        /// <summary>The owner's FFT upload, assigned before Push (after its Update for the frame) so foam can
        /// stick to the spectral sea: BindSea calls FftOceanUpload.Apply on both foam kernels. Null while an
        /// FFT ocean is drawn leaves _SeaStickOn at 0 (flat + wake height) rather than sticking foam to the
        /// Gerstner arrays the water is not drawing. With no FFT ocean the sea arrays are copied from the
        /// WaterUniformDriver each Push and this may stay null.</summary>
        public FftOceanUpload FftUpload;

        public bool SupportedFoam { get; private set; }
        public bool SupportedSplash { get; private set; }
        public bool Supported => SupportedFoam || SupportedSplash;
        public readonly Material FoamMaterial, SplashMaterial;
        /// <summary>Mid-size clump layer fed by the droplet emitters (SprayClumpView); null when unsupported.</summary>
        public readonly SprayClumpView Clumps;
        /// <summary>Particles emitted last Push (diagnostics / HUD).</summary>
        public int EmittedFoam, EmittedSplash;

        [StructLayout(LayoutKind.Sequential)]
        struct SplashEmitter { public Vector4 PosStrength, VelSpread; }   // BowSplashParticles.compute, 32 B

        readonly int _layer;
        readonly ComputeShader _foamCs, _splashCs;
        readonly int _kFoamEmit, _kFoamUpdate, _kFoamArgs, _kSplashInit, _kSplashSim;
        readonly ComputeBuffer _foamParticles, _foamAlive, _foamCounter, _foamEmitterPos, _foamEmitterVel;
        readonly GraphicsBuffer _foamArgs;
        readonly ComputeBuffer _splashParticles, _splashEmitters;
        readonly Mesh _quad;
        readonly Vector4[] _foamPos = new Vector4[MaxEmitters], _foamVel = new Vector4[MaxEmitters];
        readonly SplashEmitter[] _splashData = new SplashEmitter[MaxEmitters];
        readonly uint[] _foamZero = new uint[FoamCapacity * 12];   // reset payload, reused (zero = dead foam)
        readonly uint[] _oneZero = new uint[1];
        readonly Vector4[] _seaA = new Vector4[WaterUniformDriver.NS], _seaB = new Vector4[WaterUniformDriver.NS];
        readonly Vector4[] _seaEnv = new Vector4[SeaField.EnvTerms];
        readonly Vector4[] _waveA = new Vector4[WaterUniformDriver.NW], _waveB = new Vector4[WaterUniformDriver.NW];
        readonly Vector4[] _noFft = new Vector4[SpectralOcean.GpuFloats / 4];   // uFft[0].x = 0: no FFT sea
        Texture2D _dummyTex;   // 1x1 black for never-published textures the foam compute declares
        int _foamCursor, _splashCursor, _frame;
        float _foamCarry, _splashCarry;
        float _oceanY;   // last wet stern height; persists across dry/slow frames so pools never snap to 0
        bool _clearPending = true, _wasEnabled;
        int _seenEnableGen;
        static int _enableGen;   // bumped by TickToggle on every off->on, so a re-enable clears even though
                                 // the owner only calls Push while particle mode is already on

        /// <param name="layer">Planar-reflection exclusion layer (EnvironmentView's noReflectLayer, as passed to
        /// BowSheetView): splash stays out of the mirror; foam ignores it and draws on layer 0, in the mirror.</param>
        /// <param name="foamCompute">WakeFoamParticles.compute (serialized field on the owner).</param>
        /// <param name="splashCompute">BowSplashParticles.compute (serialized field on the owner).</param>
        /// <param name="foamShader">Null: Shader.Find("FoilLab/WakeFoamPoint").</param>
        /// <param name="splashShader">Null: Shader.Find("FoilLab/BowSplashPoint").</param>
        public WakeParticleView(int layer, ComputeShader foamCompute, ComputeShader splashCompute,
                                Shader foamShader = null, Shader splashShader = null)
        {
            _layer = layer;
            _foamCs = foamCompute; _splashCs = splashCompute;
            var fsh = foamShader != null ? foamShader : Shader.Find("FoilLab/WakeFoamPoint");
            var ssh = splashShader != null ? splashShader : Shader.Find("FoilLab/BowSplashPoint");
            SupportedFoam = _foamCs != null && fsh != null && fsh.isSupported && SystemInfo.supportsComputeShaders
                && _foamCs.HasKernel("CSEmit") && _foamCs.HasKernel("CSUpdate") && _foamCs.HasKernel("CSArgs");
            SupportedSplash = _splashCs != null && ssh != null && ssh.isSupported && SystemInfo.supportsComputeShaders
                && _splashCs.HasKernel("Init") && _splashCs.HasKernel("Simulate");
            if (SupportedFoam)
            {
                _kFoamEmit = _foamCs.FindKernel("CSEmit");
                _kFoamUpdate = _foamCs.FindKernel("CSUpdate");
                _kFoamArgs = _foamCs.FindKernel("CSArgs");
                SupportedFoam = _foamCs.IsSupported(_kFoamEmit) && _foamCs.IsSupported(_kFoamUpdate)
                    && _foamCs.IsSupported(_kFoamArgs);
            }
            if (SupportedSplash)
            {
                _kSplashInit = _splashCs.FindKernel("Init");
                _kSplashSim = _splashCs.FindKernel("Simulate");
                SupportedSplash = _splashCs.IsSupported(_kSplashInit) && _splashCs.IsSupported(_kSplashSim);
            }
            if (!SupportedFoam) Debug.LogWarning("[FoilLab] Wake foam particles OFF: compute=" + (_foamCs != null) + " shader=" + (fsh != null && fsh.isSupported));
            if (!SupportedSplash) Debug.LogWarning("[FoilLab] Bow splash particles OFF: compute=" + (_splashCs != null) + " shader=" + (ssh != null && ssh.isSupported));

            if (SupportedFoam)
            {
                _foamParticles = new ComputeBuffer(FoamCapacity, 48, ComputeBufferType.Structured);
                _foamAlive = new ComputeBuffer(FoamCapacity, 4, ComputeBufferType.Structured);
                _foamCounter = new ComputeBuffer(1, 4, ComputeBufferType.Structured);
                _foamEmitterPos = new ComputeBuffer(MaxEmitters, 16, ComputeBufferType.Structured);
                _foamEmitterVel = new ComputeBuffer(MaxEmitters, 16, ComputeBufferType.Structured);
                // CSArgs writes it as RWStructuredBuffer<uint>; RenderMeshIndirect reads indirect arguments.
                _foamArgs = new GraphicsBuffer(GraphicsBuffer.Target.Structured | GraphicsBuffer.Target.IndirectArguments, 1, 5 * sizeof(uint));
                _dummyTex = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true)
                { name = "FoilLab Wake Particle Dummy", hideFlags = HideFlags.HideAndDontSave };
                _dummyTex.SetPixel(0, 0, Color.clear); _dummyTex.Apply(false, false);
                // quad for RenderMeshIndirect: POSITION.xz = (±0.5, ±0.5), 6 indices (WakeFoamParticles contract)
                _quad = new Mesh { name = "FoilLab Wake Foam Quad", hideFlags = HideFlags.HideAndDontSave };
                _quad.SetVertices(new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f),
                                          new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f) });
                _quad.SetIndices(new[] { 0, 2, 1, 1, 2, 3 }, MeshTopology.Triangles, 0, false);
                _quad.bounds = new Bounds(Vector3.zero, Vector3.one);
                FoamMaterial = new Material(fsh) { name = "FoilLab Wake Foam Particles (runtime)", hideFlags = HideFlags.HideAndDontSave };
                FoamMaterial.SetBuffer(WakeParticleIds._Particles, _foamParticles);
                FoamMaterial.SetBuffer(WakeParticleIds._AliveIndices, _foamAlive);
                SetFoamConstants();
            }
            if (SupportedSplash)
            {
                _splashParticles = new ComputeBuffer(SplashCapacity, 48, ComputeBufferType.Structured);
                _splashEmitters = new ComputeBuffer(MaxEmitters, 32, ComputeBufferType.Structured);
                SplashMaterial = new Material(ssh) { name = "FoilLab Bow Splash Particles (runtime)", hideFlags = HideFlags.HideAndDontSave };
                SplashMaterial.SetBuffer(WakeParticleIds._Particles, _splashParticles);
                Clumps = new SprayClumpView(layer, Resources.Load<ComputeShader>("SprayClumpParticles"), null);
            }
        }

        // WakeFoamParticles.compute's recommended values (header block), except _BandAspect: segment
        // alongHalf is now short (half a station segment), so 0.32 keeps the across half-width usable
        // where the compute's 0.22 default was tuned for 0.6..1.5 m bands. Other newer uniforms stay
        // unset: 0 selects the compute's tuned defaults there.
        void SetFoamConstants()
        {
            var cs = _foamCs;
            cs.SetInt(WakeParticleIds._ParticleCount, FoamCapacity);
            cs.SetInt(WakeParticleIds._IndexCount, 6);
            cs.SetVector(WakeParticleIds._LifeRange, new Vector4(3.5f, 10f, 0, 0));
            cs.SetVector(WakeParticleIds._RadiusRange, new Vector4(0.02f, 0.045f, 0, 0));
            cs.SetFloat(WakeParticleIds._RadiusMax, 0.10f);
            cs.SetFloat(WakeParticleIds._GrowthRate, 0.008f);
            cs.SetFloat(WakeParticleIds._InheritVel, 0.15f);
            cs.SetVector(WakeParticleIds._SpreadSpeed, new Vector4(0.06f, 0.24f, 0, 0));
            cs.SetFloat(WakeParticleIds._CurlStrength, 0.06f);
            cs.SetFloat(WakeParticleIds._CurlScale, 0.55f);
            cs.SetFloat(WakeParticleIds._RelaxTime, 1.6f);
            cs.SetFloat(WakeParticleIds._DeathRate, 0.40f);
            cs.SetFloat(WakeParticleIds._SurfaceLift, 0.02f);
            cs.SetFloat(WakeParticleIds._KillRadius, 0f);
            cs.SetFloat(WakeParticleIds._BandAspect, 0.32f);
            cs.SetBuffer(_kFoamEmit, WakeParticleIds._Particles, _foamParticles);
            cs.SetBuffer(_kFoamEmit, WakeParticleIds._EmitterPos, _foamEmitterPos);
            cs.SetBuffer(_kFoamEmit, WakeParticleIds._EmitterVel, _foamEmitterVel);
            cs.SetBuffer(_kFoamUpdate, WakeParticleIds._Particles, _foamParticles);
            cs.SetBuffer(_kFoamUpdate, WakeParticleIds._AliveIndices, _foamAlive);
            cs.SetBuffer(_kFoamUpdate, WakeParticleIds._AliveCounter, _foamCounter);
            cs.SetBuffer(_kFoamArgs, WakeParticleIds._AliveCounter, _foamCounter);
            cs.SetBuffer(_kFoamArgs, WakeParticleIds._DrawArgs, _foamArgs);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Enabled = false; _enableGen = 0; }

        /// <summary>Clear both pools on the next Push. The owner calls this whenever particle mode goes off
        /// for a reason Push cannot see (it is only called while the mode is on: wave wake off, HDRP ocean,
        /// camera under), so re-enabling never pops stale foam back in. The Shift+F4 toggle needs no call:
        /// TickToggle bumps the enable generation and Push clears on the change. Cheap flag set; safe to
        /// call every frame the mode is off.</summary>
        public void RequestClear() { _clearPending = true; _foamCarry = _splashCarry = 0f; _wasEnabled = false; }

        /// <summary>Owner polls before computing particle mode so suppression and particles flip same frame.</summary>
        public static void TickToggle()
        {
#if FOILLAB_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.f4Key.wasPressedThisFrame && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed))
            { Enabled = !Enabled; if (Enabled) _enableGen++; Debug.Log("[FoilLab] Wake particles: " + Enabled); }
#endif
        }

        /// <summary>After WaterUniformDriver.Update: upload emitters, emit, step, draw both pools.
        /// waves may be null (lip falls back to the bow point; no FFT ocean is assumed).</summary>
        public void Push(WaterUniformDriver d, WaveModel waves, Camera cam)
        {
            if (!Supported || d == null) return;
            if (!Enabled || d.CamUnder) { _wasEnabled = false; return; }
            if (!_wasEnabled || d.Reset || _seenEnableGen != _enableGen)
            { _clearPending = true; _foamCarry = _splashCarry = 0f; }
            _seenEnableGen = _enableGen;
            _wasEnabled = true;

            float dt = Mathf.Clamp((float)d.Dt, 0f, 1f / 30f);   // BowSplashParticles contract clamp
            int count = BuildEmitters(d, waves, out float foamRate, out float splashRate, out float boatSpeed);
            _frame++;

            if (_clearPending)
            {
                if (SupportedFoam) { _foamParticles.SetData(_foamZero); _foamCounter.SetData(_oneZero); }
                if (SupportedSplash)
                {
                    _splashCs.SetInt(WakeParticleIds._ParticleCount, SplashCapacity);
                    _splashCs.SetBuffer(_kSplashInit, WakeParticleIds._Particles, _splashParticles);
                    _splashCs.Dispatch(_kSplashInit, (SplashCapacity + 255) / 256, 1, 1);
                    Clumps?.Clear();
                }
                _foamCursor = _splashCursor = 0;
                _clearPending = false;
            }

            var centre = new Vector3((float)d.BoatPosX, 0f, (float)-d.BoatPosZ);
            var bounds = new Bounds(centre, Vector3.one * 400f);   // foam trails ~60 m astern; cull as one lump
            if (SupportedFoam) PushFoam(d, waves, cam, count, foamRate, dt, bounds);
            if (SupportedSplash) PushSplash(d, count, splashRate, boatSpeed, dt, bounds);
        }

        void PushFoam(WaterUniformDriver d, WaveModel waves, Camera cam, int count, float rate, float dt, Bounds bounds)
        {
            float totalStrength = 0f;
            for (int i = 0; i < count; i++) totalStrength += Mathf.Max(0f, _foamPos[i].w);
            _foamCarry += rate * dt;
            int emit = Mathf.Min((int)_foamCarry, FoamCapacity / 4);   // a hitch never refills the pool at once
            _foamCarry -= (int)_foamCarry;
            EmittedFoam = emit;
            if (count > 0) { _foamEmitterPos.SetData(_foamPos, 0, 0, count); _foamEmitterVel.SetData(_foamVel, 0, 0, count); }

            var cs = _foamCs;
            cs.SetInt(WakeParticleIds._EmitterCount, count);
            cs.SetFloat(WakeParticleIds._EmitterTotalStrength, totalStrength);
            cs.SetInt(WakeParticleIds._EmitCount, emit);
            cs.SetInt(WakeParticleIds._EmitCursor, _foamCursor);
            cs.SetInt(WakeParticleIds._Frame, _frame);
            cs.SetFloat(WakeParticleIds._Dt, dt);
            cs.SetFloat(WakeParticleIds._Time, (float)d.SeaTime);
            // Sticking adds the base sea's Dy to _OceanY, so _OceanY is mean sea level (0) then; flat mode
            // keeps the persisted stern height as the surface estimate.
            cs.SetFloat(WakeParticleIds._OceanY, BindSea(d, waves) ? 0f : _oceanY);
            // ambient drift: the trails' wind drift + current, web xz -> Unity xz (z mirrors)
            cs.SetVector(WakeParticleIds._DriftVel, new Vector4((float)d.FoamDriftX, (float)-d.FoamDriftZ, 0, 0));
            if (cam != null) cs.SetVector(WakeParticleIds._CameraPos, cam.transform.position);
            if (emit > 0) cs.Dispatch(_kFoamEmit, (emit + 63) / 64, 1, 1);
            _foamCursor = (_foamCursor + emit) % FoamCapacity;
            cs.Dispatch(_kFoamUpdate, (FoamCapacity + 63) / 64, 1, 1);
            cs.Dispatch(_kFoamArgs, 1, 1, 1);
            if (FoamGain > 0f)   // noReflect: foam lies on reflecting surface, mirror inclusion halos
                Graphics.RenderMeshIndirect(Params(FoamMaterial, bounds, _layer), _quad, _foamArgs, 1);
        }

        // Bind the base sea the water is drawing, per WakeFoamParticles' header contract, and return whether
        // _SeaStickOn is on. Sea/legacy arrays are copied from the driver (the same floats EnvironmentView
        // feeds the water material, so no material readback and no allocation); the FFT grids come through
        // FftUpload.Apply on both kernels that sample height. Shelter and wake globals are re-bound
        // explicitly (globals do not reliably reach compute), with the dummy for never-published textures.
        bool BindSea(WaterUniformDriver d, WaveModel waves)
        {
            var cs = _foamCs;
            BindGlobalTex(WakeParticleIds._WakeHeightTex);
            BindGlobalTex(WakeParticleIds._WakeFoamTex);   // field spawn rejection-samples it; dummy if unpublished
            cs.SetVector(WakeParticleIds._WakeGridParams, Shader.GetGlobalVector(WakeParticleIds._WakeGridParams));
            cs.SetFloat(WakeParticleIds._WakeHeightScale, Shader.GetGlobalFloat(WakeParticleIds._WakeHeightScale));
            bool fftDrawn = waves != null && waves.Ocean != null;
            if (fftDrawn && FftUpload == null)
            {
                cs.SetFloat(WakeParticleIds._SeaStickOn, 0f);   // flat + wake, never the undrawn Gerstner sea
                return false;
            }
            Copy4(d.SeaA, _seaA); Copy4(d.SeaB, _seaB); Copy4(d.WaveA, _waveA); Copy4(d.WaveB, _waveB);
            var sc = d.SeaCfg;
            for (int e = 0; e < _seaEnv.Length; e++)
            { int o = 12 + 4 * e; _seaEnv[e] = new Vector4(sc[o], sc[o + 1], sc[o + 2], sc[o + 3]); }
            cs.SetVectorArray(WakeParticleIds.uSeaA, _seaA); cs.SetVectorArray(WakeParticleIds.uSeaB, _seaB);
            cs.SetVectorArray(WakeParticleIds.uSeaEnv, _seaEnv);
            cs.SetVectorArray(WakeParticleIds.uWaveA, _waveA); cs.SetVectorArray(WakeParticleIds.uWaveB, _waveB);
            cs.SetVector(WakeParticleIds.uSeaCfg0, new Vector4(sc[0], sc[1], sc[2], sc[3]));
            cs.SetVector(WakeParticleIds.uSeaCfg1, new Vector4(sc[4], sc[5], sc[6], sc[7]));
            cs.SetVector(WakeParticleIds.uSeaCfg2, new Vector4(sc[8], sc[9], sc[10], sc[11]));
            cs.SetVector(WakeParticleIds.uGridOffset, new Vector4((float)d.GridOffX, (float)d.GridOffZ, 0, 0));
            cs.SetFloat(WakeParticleIds.uTime, (float)d.Time);
            BindGlobalTex(WakeParticleIds.uWaveAtten);
            cs.SetVector(WakeParticleIds.uWaveAttenXf, Shader.GetGlobalVector(WakeParticleIds.uWaveAttenXf));
            cs.SetFloat(WakeParticleIds.uWaveAttenOn, Shader.GetGlobalFloat(WakeParticleIds.uWaveAttenOn));
            if (FftUpload != null) { FftUpload.Apply(cs, _kFoamEmit); FftUpload.Apply(cs, _kFoamUpdate); }
            else
            {
                cs.SetVectorArray(FftOceanUpload.uFft, _noFft);
                foreach (int id in WakeParticleIds.FftTextures)
                { cs.SetTexture(_kFoamEmit, id, _dummyTex); cs.SetTexture(_kFoamUpdate, id, _dummyTex); }
            }
            cs.SetFloat(WakeParticleIds._SeaStickOn, 1f);
            return true;
        }

        void BindGlobalTex(int id)
        {
            var tex = Shader.GetGlobalTexture(id);
            if (tex == null) tex = _dummyTex;
            _foamCs.SetTexture(_kFoamEmit, id, tex);
            _foamCs.SetTexture(_kFoamUpdate, id, tex);
        }

        static void Copy4(float[] src, Vector4[] dst)
        {
            for (int i = 0; i < dst.Length; i++)
                dst[i] = new Vector4(src[i * 4], src[i * 4 + 1], src[i * 4 + 2], src[i * 4 + 3]);
        }

        void PushSplash(WaterUniformDriver d, int count, float rate, float boatSpeed, float dt, Bounds bounds)
        {
            _splashCarry += rate * dt;
            int emit = Mathf.Min((int)_splashCarry, SplashCapacity / 4);
            _splashCarry -= (int)_splashCarry;
            EmittedSplash = emit;
            if (count > 0) _splashEmitters.SetData(_splashData, 0, 0, count);

            // apparent wind, web frame: true wind minus boat velocity, then mirrored into Unity
            double wind = d.WindKt * 0.514444;
            var air = new Vector3((float)(d.WindDirX * wind - d.BoatFwdX * boatSpeed), 0f,
                                  (float)-(d.WindDirZ * wind - d.BoatFwdZ * boatSpeed));
            var cs = _splashCs;
            cs.SetInt(WakeParticleIds._ParticleCount, SplashCapacity);
            cs.SetInt(WakeParticleIds._EmitterCount, count);
            cs.SetInt(WakeParticleIds._EmitStart, _splashCursor);
            cs.SetInt(WakeParticleIds._EmitCount, emit);
            cs.SetInt(WakeParticleIds._FrameSeed, _frame);
            cs.SetFloat(WakeParticleIds._DeltaTime, dt);
            // Mean sea level, not the stern height: _OceanAmp spreads the kill over the wave band, so
            // _OceanY must be 0 or droplets die a stern-height above/below the drawn surface. SeaHs is
            // SeaCfg[10] (uSeaCfg2.z, as EnvironmentView.SeaHs); floor it so flat/legacy water gets a
            // near-flat kill band instead of the compute's 0.30 m unset default. The launch floor is
            // disabled: the host sets target vy itself (BuildEmitters), per station and inner/outer.
            float oceanAmp = Mathf.Max(0.01f, d.SeaCfg[10]);
            cs.SetFloat(WakeParticleIds._OceanY, 0f);
            cs.SetFloat(WakeParticleIds._OceanAmp, oceanAmp);
            cs.SetFloat(WakeParticleIds._LaunchFloorScale, -1f);
            cs.SetVector(WakeParticleIds._WindVelocity, new Vector4(air.x, 0f, air.z, 0.6f));
            cs.SetFloat(WakeParticleIds._SpawnRadius, 0.05f);
            cs.SetBuffer(_kSplashSim, WakeParticleIds._Particles, _splashParticles);
            cs.SetBuffer(_kSplashSim, WakeParticleIds._Emitters, _splashEmitters);
            cs.Dispatch(_kSplashSim, (SplashCapacity + 255) / 256, 1, 1);
            _splashCursor = (_splashCursor + emit) % SplashCapacity;
            if (SplashGain > 0f)   // mid-size clumps leave the same emitters (non-cumulative strengths in this packing)
                Clumps?.Push(_splashEmitters, count, false, rate, dt, Vector3.zero, air, oceanAmp, bounds, d.CamUnder);

            if (SplashGain > 0f)   // no-reflect layer: splash stays out of the mirror, foam does not
            {
                SplashMaterial.SetFloat(WakeParticleIds._OceanY, 0f);
                SplashMaterial.SetFloat(WakeParticleIds._OceanAmp, oceanAmp);
                Graphics.RenderPrimitives(Params(SplashMaterial, bounds, _layer), MeshTopology.Triangles, SplashCapacity * 6);
            }
        }

        RenderParams Params(Material m, Bounds bounds, int layer) => new RenderParams(m)
        {
            worldBounds = bounds,
            layer = layer,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
        };

        // Band emitters: three segment stations along each shoulder lip (foam born there drifts outboard
        // into the trough, none is spawned in it), three across the stern churn, plus one per appendage
        // piercing the surface from the driver's snapshot (struts/rudders keep spraying while hulls fly).
        // Foam pick weight is the emitter's own rate / 450, so the GPU pick is exactly proportional to
        // rate (the old norm*(0.5+w) pick starved stern/pierce and over-fed weak shoulders) and the
        // saturated strength the compute derives life from still lands in a sane 0..~0.7 band. Rates:
        // foam shoulder 600/s, stern 470/s, pierce 170/s at full norm/strength, speedK^1.45 so foam
        // dies off faster than linearly at low speed, total clamped 6.5k/s. Splash is independent of
        // BowSheetGain: shoulder 850*V/s at full norm/breaking/film (~3.5k/s at 8 kt, ~6.1k/s at
        // 14 kt per shoulder, the compute header's recommended rates), stern 800/s, total clamped
        // 12k/s (15k pool, sub-second life). Side codes: sign = side, magnitude = kind (0.5 inner
        // shoulder, 1 outer shoulder, 0 stern, 2 pierce).
        int BuildEmitters(WaterUniformDriver d, WaveModel waves, out float foamRate, out float splashRate,
                          out float boatSpeed)
        {
            foamRate = 0f; splashRate = 0f; boatSpeed = 0f;
            int n = 0;
            bool oceanSet = false;
            for (int h = 0; h < d.HullFxCount && h < FoilSim.MaxHullEmitters; h++)
            {
                var hull = d.Hulls[h];
                if (hull.Wet) { _oceanY = (float)hull.Stern.y; oceanSet = true; }   // persist: see _oceanY
                if (!hull.Wet || hull.Speed < 0.4) continue;
                boatSpeed = Mathf.Max(boatSpeed, (float)hull.Speed);
                double speedK = System.Math.Min(1.0, hull.Speed / 4.0);
                double speedKFoam = System.Math.Pow(speedK, 1.45) * System.Math.Sqrt(System.Math.Max(1.0, hull.Speed / 4.0)); // unsaturate past 8kt
                // Hull centre offset from the boat centreline, web frame: on a cat the side facing the
                // centreline is the inner shoulder (trapped between-hulls water, higher sheet); a
                // centreline hull (|lateral| small) has no inner side.
                double hullLateral = (hull.Bow.x - d.BoatPosX) * hull.Right.x
                               + (hull.Bow.z - d.BoatPosZ) * hull.Right.z;
                for (int s = 0; s < 2; s++)
                {
                    int side = s == 0 ? -1 : 1;
                    double flow = hull.FilmFlow(side);
                    double norm = flow / (flow + 0.0024) * hull.Pierce;   // BowSheetView's strength law, gated on piercing
                    if (norm < 0.02) continue;
                    double breaking = hull.Breaking(side);
                    double film = hull.FilmSpeed(side);
                    var outward = hull.Right * side;
                    bool inner = System.Math.Abs(hullLateral) > 0.25 && side == -System.Math.Sign(hullLateral);
                    double fRate = 600.0 * norm * speedKFoam * (0.55 + 0.45 * breaking) * FoamGain;
                    double sRate = 850.0 * hull.Speed * norm * (0.30 + 0.70 * breaking)
                                   * System.Math.Min(1.0, film / 1.2) * SplashGain;
                    // Host target vy (the compute's launch floor is disabled): BowTargetVy's law, whose
                    // apex is the refs sheet height (0.25 m at 8 kt, 0.6 m at 14 kt), tapered aft along
                    // the stations and x1.15 on the inner shoulder, whose sheet runs higher.
                    double targetVy = System.Math.Min(0.652 * hull.Speed - 0.0115 * hull.Speed * hull.Speed, 5.10)
                                      * (inner ? 1.15 : 1.0);
                    var launchBase = hull.Fwd * (hull.Speed * 0.55) + outward * (0.35 + 0.45 * film);
                    for (int st = 0; st < StationsPerSide && n < MaxEmitters; st++)
                    {
                        double w = StationWeight[st];
                        double segA = StationSeg[st], segB = StationSeg[st + 1];
                        var lip = hull.Entry.Run > 0
                            ? hull.Lip(side, 0.5 * (segA + segB), waves, d.SeaTime)
                            : hull.Bow - hull.Fwd * (0.25 * st) + outward * (0.5 * hull.HalfBeam);
                        double alongHalf = hull.Entry.Run > 0
                            ? System.Math.Max(0.05, 0.5 * (segB - segA) * hull.Entry.Run) : 0.30;
                        int i = n++;
                        // foam: pick weight = station rate / 450. _EmitterVel is the compute's contract,
                        // not a foam velocity: axis*speed in xz, side code in y (sign = side, 0.5 inner /
                        // 1 outer shoulder), segment half-length along the axis in w (across-width is
                        // derived in-shader from _BandAspect).
                        _foamPos[i] = Pos(lip, fRate * w / 450.0);
                        _foamVel[i] = FoamVel(hull.Fwd, hull.Speed, (inner ? 0.5 : 1.0) * side, alongHalf);
                        var launch = launchBase + new V3(0, targetVy * StationVyTaper[st], 0);
                        _splashData[i] = new SplashEmitter
                        { PosStrength = Pos(lip, sRate * w), VelSpread = Vel(launch, 0.25 + 0.35 * film) };
                        foamRate += (float)(fRate * w); splashRate += (float)(sRate * w);
                    }
                }
                double sternNorm = hull.Strength * speedKFoam;
                if (sternNorm >= 0.02)
                {
                    double fRate = 470.0 * sternNorm * (0.5 + System.Math.Min(1.0, hull.HalfBeam)) * FoamGain;
                    double sRate = 800.0 * hull.Strength * speedK * SplashGain;   // splash keeps plain speedK
                    for (int st = 0; st < SternStations && n < MaxEmitters; st++)
                    {
                        double w = SternWeight[st], lateral = (st - 1) * 0.6 * hull.HalfBeam;
                        var pos = hull.Stern - hull.Fwd * (st == 1 ? 0.45 : 0.30) + hull.Right * lateral
                                  + new V3(0, 0.02, 0);
                        int i = n++;
                        // stern churn: side code 0 (radial expansion, aft throw derived in-shader from
                        // axis*speed), band half-length 0.3..0.8 m scaling with hull half-beam.
                        _foamPos[i] = Pos(pos, fRate * w / 450.0);
                        _foamVel[i] = FoamVel(hull.Fwd, hull.Speed, 0,
                                              System.Math.Max(0.3, System.Math.Min(0.8,
                                                  0.30 + 0.50 * hull.HalfBeam)));
                        var launch = hull.Fwd * (-0.20 * hull.Speed) + hull.Right * (0.2 * lateral)
                                     + new V3(0, 0.16 * hull.Speed * hull.Strength, 0);
                        _splashData[i] = new SplashEmitter
                        { PosStrength = Pos(pos, sRate * w), VelSpread = Vel(launch, 0.30) };
                        foamRate += (float)(fRate * w); splashRate += (float)(sRate * w);
                    }
                }
            }
            // Appendage piercings (foil struts, rudders): rooster spray + churn foam from the snapshot.
            for (int i = 0; i < d.WakePierceEmitterCount && n < MaxEmitters; i++)
            {
                var pierce = d.WakePierceEmitters[i];
                if (pierce.Strength < 0.02) continue;
                if (!oceanSet) { _oceanY = (float)pierce.Position.y; oceanSet = true; }
                double v = System.Math.Sqrt(pierce.Velocity.x * pierce.Velocity.x
                                            + pierce.Velocity.z * pierce.Velocity.z);
                boatSpeed = Mathf.Max(boatSpeed, (float)v);
                double sRate = (pierce.Rudder ? 350.0 : 650.0) * pierce.Strength * SplashGain;
                double fRate = 170.0 * pierce.Strength * FoamGain;
                int e = n++;
                // Pierce foam is its own kind: side code 2*sign (magnitude 2 = pierce churn, sign =
                // pierce.Side, +1 fallback for a centreline appendage reporting 0). Axis is the
                // appendage's horizontal travel direction at its speed; band half-length at the short
                // end of the stern range. Pick weight = rate / 450, as everywhere.
                var axis = v > 1e-6 ? new V3(pierce.Velocity.x / v, 0, pierce.Velocity.z / v) : new V3(1, 0, 0);
                _foamPos[e] = Pos(pierce.Position, fRate / 450.0);
                _foamVel[e] = FoamVel(axis, v, 3.0, pierce.Rudder ? 0.30 : 0.40);
                var launch = pierce.Velocity * 0.30 + new V3(0, 0.10 * v * pierce.Strength + 0.20, 0);
                _splashData[e] = new SplashEmitter
                { PosStrength = Pos(pierce.Position, sRate), VelSpread = Vel(launch, 0.30) };
                foamRate += (float)fRate; splashRate += (float)sRate;
            }
            // Totals clamped; emitter weights stay proportional under the clamp (pick is relative).
            foamRate = System.Math.Min(foamRate, 6500f);
            splashRate = System.Math.Min(splashRate, 12000f);
            return n;
        }

        static Vector4 Pos(V3 p, double w) { var u = SimToUnity.Point(p); return new Vector4(u.x, u.y, u.z, (float)w); }
        static Vector4 Vel(V3 v, double w) { var u = SimToUnity.Direction(v); return new Vector4(u.x, u.y, u.z, (float)w); }
        // WakeFoamParticles _EmitterVel contract: (fwdUnity.x*speed, sideCode, fwdUnity.z*speed, alongHalf).
        // axisWeb is the unit horizontal direction of travel in the sim frame; sideCode sign is the side
        // (-1 port / +1 starboard) and magnitude the kind: 0.5 inner shoulder, 1 outer shoulder, 0 stern
        // churn, 2 pierce churn. alongHalf is the spawn band's half-length along the axis in metres
        // (half a station segment on the shoulder). Spawn velocity is derived in the compute.
        static Vector4 FoamVel(V3 axisWeb, double speed, double sideCode, double alongHalf)
        {
            var fwdUnity = SimToUnity.Direction(axisWeb);
            return new Vector4((float)(fwdUnity.x * speed), (float)sideCode,
                               (float)(fwdUnity.z * speed), (float)alongHalf);
        }

        public void Dispose()
        {
            _foamParticles?.Release(); _foamAlive?.Release(); _foamCounter?.Release();
            _foamEmitterPos?.Release(); _foamEmitterVel?.Release(); _foamArgs?.Release();
            _splashParticles?.Release(); _splashEmitters?.Release();
            Clumps?.Dispose();
            if (_dummyTex != null) Object.Destroy(_dummyTex);
            if (_quad != null) Object.Destroy(_quad);
            if (FoamMaterial != null) Object.Destroy(FoamMaterial);
            if (SplashMaterial != null) Object.Destroy(SplashMaterial);
        }
    }

    internal static class WakeParticleIds
    {
        public static readonly int _Particles = Shader.PropertyToID("_Particles");
        public static readonly int _AliveIndices = Shader.PropertyToID("_AliveIndices");
        public static readonly int _AliveCounter = Shader.PropertyToID("_AliveCounter");
        public static readonly int _DrawArgs = Shader.PropertyToID("_DrawArgs");
        public static readonly int _EmitterPos = Shader.PropertyToID("_EmitterPos");
        public static readonly int _EmitterVel = Shader.PropertyToID("_EmitterVel");
        public static readonly int _Emitters = Shader.PropertyToID("_Emitters");
        public static readonly int _ParticleCount = Shader.PropertyToID("_ParticleCount");
        public static readonly int _EmitterCount = Shader.PropertyToID("_EmitterCount");
        public static readonly int _EmitterTotalStrength = Shader.PropertyToID("_EmitterTotalStrength");
        public static readonly int _EmitCount = Shader.PropertyToID("_EmitCount");
        public static readonly int _EmitCursor = Shader.PropertyToID("_EmitCursor");
        public static readonly int _EmitStart = Shader.PropertyToID("_EmitStart");
        public static readonly int _IndexCount = Shader.PropertyToID("_IndexCount");
        public static readonly int _Frame = Shader.PropertyToID("_Frame");
        public static readonly int _FrameSeed = Shader.PropertyToID("_FrameSeed");
        public static readonly int _Dt = Shader.PropertyToID("_Dt");
        public static readonly int _DeltaTime = Shader.PropertyToID("_DeltaTime");
        public static readonly int _Time = Shader.PropertyToID("_Time");
        public static readonly int _OceanY = Shader.PropertyToID("_OceanY");
        public static readonly int _DriftVel = Shader.PropertyToID("_DriftVel");
        public static readonly int _CameraPos = Shader.PropertyToID("_CameraPos");
        public static readonly int _WindVelocity = Shader.PropertyToID("_WindVelocity");
        public static readonly int _SpawnRadius = Shader.PropertyToID("_SpawnRadius");
        public static readonly int _LifeRange = Shader.PropertyToID("_LifeRange");
        public static readonly int _RadiusRange = Shader.PropertyToID("_RadiusRange");
        public static readonly int _RadiusMax = Shader.PropertyToID("_RadiusMax");
        public static readonly int _GrowthRate = Shader.PropertyToID("_GrowthRate");
        public static readonly int _InheritVel = Shader.PropertyToID("_InheritVel");
        public static readonly int _SpreadSpeed = Shader.PropertyToID("_SpreadSpeed");
        public static readonly int _CurlStrength = Shader.PropertyToID("_CurlStrength");
        public static readonly int _CurlScale = Shader.PropertyToID("_CurlScale");
        public static readonly int _RelaxTime = Shader.PropertyToID("_RelaxTime");
        public static readonly int _DeathRate = Shader.PropertyToID("_DeathRate");
        public static readonly int _SurfaceLift = Shader.PropertyToID("_SurfaceLift");
        public static readonly int _KillRadius = Shader.PropertyToID("_KillRadius");
        public static readonly int _SeaStickOn = Shader.PropertyToID("_SeaStickOn");
        public static readonly int _BandAspect = Shader.PropertyToID("_BandAspect");
        public static readonly int _OceanAmp = Shader.PropertyToID("_OceanAmp");
        public static readonly int _LaunchFloorScale = Shader.PropertyToID("_LaunchFloorScale");
        public static readonly int uSeaA = Shader.PropertyToID("uSeaA"), uSeaB = Shader.PropertyToID("uSeaB");
        public static readonly int uSeaEnv = Shader.PropertyToID("uSeaEnv");
        public static readonly int uWaveA = Shader.PropertyToID("uWaveA"), uWaveB = Shader.PropertyToID("uWaveB");
        public static readonly int uSeaCfg0 = Shader.PropertyToID("uSeaCfg0"), uSeaCfg1 = Shader.PropertyToID("uSeaCfg1");
        public static readonly int uSeaCfg2 = Shader.PropertyToID("uSeaCfg2");
        public static readonly int uGridOffset = Shader.PropertyToID("uGridOffset");
        public static readonly int uTime = Shader.PropertyToID("uTime");
        public static readonly int uWaveAtten = Shader.PropertyToID("uWaveAtten");
        public static readonly int uWaveAttenXf = Shader.PropertyToID("uWaveAttenXf");
        public static readonly int uWaveAttenOn = Shader.PropertyToID("uWaveAttenOn");
        public static readonly int _WakeHeightTex = Shader.PropertyToID("_WakeHeightTex");
        public static readonly int _WakeFoamTex = Shader.PropertyToID("_WakeFoamTex");
        public static readonly int _WakeGridParams = Shader.PropertyToID("_WakeGridParams");
        public static readonly int _WakeHeightScale = Shader.PropertyToID("_WakeHeightScale");
        // FFT grid textures FftOceanUpload.Apply binds; dummies stand in when it is not wired (never sampled:
        // uFft[0].x = 0 then). Names match FftOceanUpload's private ids.
        public static readonly int[] FftTextures =
        {
            Shader.PropertyToID("_FftD0_0"), Shader.PropertyToID("_FftD0_1"),
            Shader.PropertyToID("_FftD1_0"), Shader.PropertyToID("_FftD1_1"),
            Shader.PropertyToID("_FftN0_0"), Shader.PropertyToID("_FftN0_1"),
            Shader.PropertyToID("_FftN1_0"), Shader.PropertyToID("_FftN1_1"),
            Shader.PropertyToID("_FftS2_0"), Shader.PropertyToID("_FftS2_1"),
        };
    }
}
