using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    // World-locked residual waves. No GPU result enters the fixed-step boat integrator.
    internal sealed class LocalHullFluid : System.IDisposable
    {
        const int N = 512, Rows = 2 * FoilSim.SectionCount * FoilSim.MaxHullEmitters;
        const float Window = 24f, Dx = Window / N, Depth = 0.8f;
        const int MaxSteps = 4;   // ~3 steps at 40 fps. A long frame runs the fluid in slow motion instead of catching up: 10 catch-up passes of the 512² grid made one slow frame make the next slower (stuck at ~8 fps after load-in)
        const float RudderReach = 0.25f, MaxRudderSweep = 0.65f;
        static readonly int Grid = Shader.PropertyToID("_FLLocalGrid"), State = Shader.PropertyToID("_FLLocalState");
        readonly Vector4[] _rows = new Vector4[Rows * 2];
        readonly int[] _shift = new int[2];
        readonly int[] _rudderPatch = new int[4];
        readonly WaterUniformDriver.WakePierceEmitter[] _lastPierces = new WaterUniformDriver.WakePierceEmitter[32];
        int _lastPierceCount, _copyRudderKernel, _injectRudderKernel;
        ComputeShader _program;
        ComputeBuffer _sections;
        RenderTexture _read, _write;
        BoatParams _boat;
        int _kernel, _x, _z, _count;
        bool _live, _failed;
        readonly LocalHullFluidBudget _budget = new LocalHullFluidBudget();
        int _budgetKernel, _exchangeKernel, _resolveKernel;
        ComputeBuffer _flights, _exchange, _ledger, _landings;
        readonly Vector4[] _zeroLanding = new Vector4[1];
        public ComputeBuffer Landings { get; private set; }
        bool _hadFlights;
        RenderTexture _status;
        Vector4[] _flightRows;
        bool _tracking;
        public bool CanLand => _live && _tracking && _status && _status.IsCreated();
        public LocalHullFluidBudget.Sample? Latest => _budget.Latest;
        public bool Measure;
        /// <summary>WakeDiagnostics.localSource: scales the hull's height forcing on this field (1 = no change); foam untouched.</summary>
        public float SourceGain = 1f;
        /// <summary>Gain on the foam the hull's compression makes here (1 = no change). EnvironmentView sets it from the hulls'
        /// breaking power (WhiteWater.LocalFoamGain), so the bow's foam waits for speed and grows fast.</summary>
        public float FoamGain = 1f;
        /// <summary>The white edge along each hull side: gain on the skin layer's foam (0 = none), and the white-water amount
        /// (WaveWakeSim.whiteWater) that picks its speed law (WhiteWater.Skin).</summary>
        public float SkinGain = 1f, WhiteWaterAmount = 1f;
        /// <summary>Gain on the foam laid where the chine sheets fall back beside the hull (0 = none).</summary>
        public float SplashGain;
        /// <summary>Gain on the fine froth the water shader draws from this field's foam (1 = tuned, 0 = lace only).</summary>
        public float Froth = 1f;
        static readonly int FrothDelta = Shader.PropertyToID("_FLHullFrothDelta");
        bool _measuring;
        static readonly int FlightMap = Shader.PropertyToID("_FLFlightMap");
        static readonly int FlightOn = Shader.PropertyToID("_FLFlightOn");

        void TransferSpray(FoilSpray spray, float time, bool reset)
        {
            if (spray == null || !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.RGFloat))
                return;
            if (!_status)
            {
                _exchangeKernel = _program.FindKernel("Exchange");
                _resolveKernel = _program.FindKernel("ResolveExchange");
                _flightRows = new Vector4[3 * spray.Max];
                _ledger = new ComputeBuffer(spray.Max, 16);
                _landings = new ComputeBuffer(spray.Max + 1, 16);
                _program.SetBuffer(_exchangeKernel, "_Landings", _landings);
                _program.SetBuffer(_exchangeKernel, "_FlightLedger", _ledger);
                _flights = new ComputeBuffer(_flightRows.Length, 16);
                _exchange = new ComputeBuffer(N * N, 16);
                _exchange.SetData(new Vector4[N * N]);
                _status = new RenderTexture(128, (spray.Max + 127) / 128, 0, RenderTextureFormat.RGFloat, RenderTextureReadWrite.Linear)
                    { name = "Bow landing slots", enableRandomWrite = true, filterMode = FilterMode.Point };
                _program.SetBuffer(_exchangeKernel, "_Flights", _flights);
                _program.SetBuffer(_exchangeKernel, "_Exchange", _exchange);
                _program.SetBuffer(_resolveKernel, "_Exchange", _exchange);
                _program.SetInt("_Slots", spray.Max);
            }
            if (!_status.IsCreated())
            {
                if (!_status.Create()) { _tracking = false; Shader.SetGlobalFloat(FlightOn, 0); return; }
                reset = true;
            }
            bool any = false;
            for (int i = 0; i < spray.Max; ++i)
            {
                int j = 3 * i;
                float volume = spray.BowVolume[i];
                if (volume <= 0) { _flightRows[j + 1] = Vector4.zero; continue; }
                any = true;
                _flightRows[j] = new Vector4(spray.Pos[j], spray.Pos[j+1], spray.Pos[j+2], spray.Prm[4*i]);
                _flightRows[j+1] = new Vector4(spray.Vel[j], spray.Vel[j+1], spray.Vel[j+2], volume);
                _flightRows[j+2] = new Vector4(spray.LandingSurface[i], spray.Prm[4*i+1], spray.BowWind[2*i], spray.BowWind[2*i+1]);
            }
            if (!any && !_hadFlights && !reset && _tracking) return;
            bool resolve = any || _hadFlights;
            _hadFlights = any;
            _flights.SetData(_flightRows);
            _landings.SetData(_zeroLanding, 0, 0, 1);
            if (!reset && _tracking) Landings = _landings;
            _program.SetInt("_ResetFlights", reset || !_tracking ? 1 : 0);
            _program.SetFloat("_FlightTime", time);
            _program.SetTexture(_exchangeKernel, "_StateIn", _read);
            _program.SetTexture(_exchangeKernel, "_FlightStatus", _status);
            _program.Dispatch(_exchangeKernel, (spray.Max + 63) / 64, 1, 1);
            if (resolve)
            {
                _program.SetTexture(_resolveKernel, "_StateIn", _read);
                _program.SetTexture(_resolveKernel, "_StateOut", _write);
                _program.Dispatch(_resolveKernel, N / 8, N / 8, 1);
                var swap = _read; _read = _write; _write = swap;
            }
            _tracking = true;
            Shader.SetGlobalTexture(FlightMap, _status);
            Shader.SetGlobalFloat(FlightOn, 1);
        }

        static RenderTexture Target(string label)
        {
            var rt = new RenderTexture(N, N, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                name = label, enableRandomWrite = true, useMipMap = false,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            if (rt.Create()) return rt;
            Object.Destroy(rt);
            throw new System.InvalidOperationException("Cannot allocate local water texture");
        }

        void Allocate()
        {
            if (!SystemInfo.supportsComputeShaders ||
                !SystemInfo.SupportsRandomWriteOnRenderTextureFormat(RenderTextureFormat.ARGBHalf))
            { _failed = true; return; }
            var asset = Resources.Load<ComputeShader>("FoilLabLocalFluid");
            if (!asset || !asset.HasKernel("Step")) { _failed = true; return; }
            _program = Object.Instantiate(asset);
            _kernel = _program.FindKernel("Step");
            _copyRudderKernel = _program.FindKernel("CopyRudderPatch");
            _injectRudderKernel = _program.FindKernel("InjectRudder");
            _sections = new ComputeBuffer(_rows.Length, 16);
            _read = Target("Local hull water A");
            _write = Target("Local hull water B");
            _program.SetBuffer(_kernel, "_Sections", _sections);
            _budgetKernel = _program.FindKernel("StepWithBudget");
            _program.SetBuffer(_budgetKernel, "_Sections", _sections);
            _program.SetInt("_N", N);
            _program.SetFloat("_Dx", Dx);
            _program.SetFloat("_Depth", Depth);
        }

        void InjectRudders(SimOutput output, WaterUniformDriver driver, Vector2 origin, float dt, bool reset)
        {
            int count = driver.WakePierceEmitterCount;
            if (reset || driver.WakeEmitterDt <= 0) _lastPierceCount = 0;
            var boatForward = new Vector2((float)driver.BoatFwdX, (float)driver.BoatFwdZ);
            var boatRight = new Vector2(-boatForward.y, boatForward.x);
            float tiller = (float)output.RudderDeg * Mathf.Deg2Rad;
            Vector2 bladeNormal = Mathf.Cos(tiller) * boatRight - Mathf.Sin(tiller) * boatForward;
            for (int i = 0; i < count && dt > 0; ++i)
            {
                var emitter = driver.WakePierceEmitters[i];
                if (!emitter.Rudder || !(emitter.Strength > 0)) continue;
                var end = new Vector2((float)(emitter.Position.x - origin.x), (float)(emitter.Position.z - origin.y));
                Vector2 start = end;
                for (int j = 0; j < _lastPierceCount; ++j)
                {
                    if (_lastPierces[j].Key != emitter.Key) continue;
                    var old = _lastPierces[j].Position;
                    var travel = new Vector2((float)(emitter.Position.x - old.x), (float)(emitter.Position.z - old.z));
                    // A blade that has just entered the sea has no previous wet contact to sweep from.
                    // Reject jumps when the waterline changes discontinuously across a wave.
                    if (travel.magnitude <= 40f * driver.WakeEmitterDt)
                        start -= Vector2.ClampMagnitude(travel, MaxRudderSweep);
                    break;
                }
                Vector2 forward = new Vector2((float)emitter.Velocity.x, (float)emitter.Velocity.z);
                Vector2 relative = forward - new Vector2((float)driver.CurrentX, (float)driver.CurrentZ);
                if (forward.sqrMagnitude < 0.25f) forward = boatForward;
                else forward.Normalize();
                // Strength already measures flow speed at the wet point. The blade's angle to that flow sets its lateral load.
                float speed = Mathf.Clamp01((float)emitter.Strength / 0.6f);
                float load = Mathf.Clamp(-Vector2.Dot(relative.normalized, bladeNormal) / 0.31f, -1f, 1f);
                var right = new Vector2(-forward.y, forward.x);
                Vector2 pressure = speed * speed * (0.16f * forward + 0.18f * load * right);
                float white = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.85f, speed));
                float foam = Mathf.Clamp01(WhiteWaterAmount) * white * (1.7f + 2.5f * Mathf.Abs(load));
                StampRudder(start, end, forward, pressure, foam, dt);
            }
            System.Array.Copy(driver.WakePierceEmitters, _lastPierces, count);
            _lastPierceCount = count;
        }

        void StampRudder(Vector2 start, Vector2 end, Vector2 forward, Vector2 pressure, float foam, float dt)
        {
            Vector2 lo = Vector2.Min(start, end) - Vector2.one * RudderReach;
            Vector2 hi = Vector2.Max(start, end) + Vector2.one * RudderReach;
            int x = Mathf.Max(0, Mathf.FloorToInt(lo.x / Dx));
            int z = Mathf.Max(0, Mathf.FloorToInt(lo.y / Dx));
            int width = Mathf.Min(N, Mathf.CeilToInt(hi.x / Dx)) - x;
            int length = Mathf.Min(N, Mathf.CeilToInt(hi.y / Dx)) - z;
            if (width <= 0 || length <= 0) return;
            _rudderPatch[0] = x; _rudderPatch[1] = z;
            _rudderPatch[2] = width; _rudderPatch[3] = length;
            _program.SetInts("_RudderPatch", _rudderPatch);
            _program.SetVector("_RudderPath", new Vector4(start.x, start.y, end.x, end.y));
            _program.SetVector("_RudderAxis", new Vector4(forward.x, forward.y, pressure.x, pressure.y));
            _program.SetVector("_RudderDuration", new Vector4(dt, foam, 0, 0));
            int groupsX = (width + 7) / 8, groupsZ = (length + 7) / 8;
            // Stage the small patch in the existing scratch texture so the stamp reads via SRV on D3D11.
            _program.SetTexture(_copyRudderKernel, "_StateIn", _read);
            _program.SetTexture(_copyRudderKernel, "_StateOut", _write);
            _program.Dispatch(_copyRudderKernel, groupsX, groupsZ, 1);
            _program.SetTexture(_injectRudderKernel, "_StateIn", _write);
            _program.SetTexture(_injectRudderKernel, "_StateOut", _read);
            _program.Dispatch(_injectRudderKernel, groupsX, groupsZ, 1);
        }

        public void Step(FoilSim sim, WaterUniformDriver driver)
        {
            Landings = null;
            if (_failed) return;
            try { Advance(sim, driver); }
            catch (System.Exception error)
            {
                Debug.LogWarning("[FoilLab] Local fluid disabled. Keeping the wide wake. " + error.Message);
                _failed = true;
                Dispose();
            }
        }

        void Advance(FoilSim sim, WaterUniformDriver driver)
        {
            var output = sim.Out;
            int count = driver.HullFxCount;
            if (count <= 0 || count > FoilSim.MaxHullEmitters) { Hide(); return; }
            if (!_program) Allocate();
            if (_failed) return;
            int x = Mathf.RoundToInt((float)(output.Px / Dx)) - N / 2;
            int z = Mathf.RoundToInt((float)(output.Pz / Dx)) - N / 2;
            bool reset = !_live || driver.Reset || _boat != sim.Boat || count != _count ||
                Mathf.Abs(x - _x) > N / 6 || Mathf.Abs(z - _z) > N / 6 || !_read.IsCreated() || !_write.IsCreated();
            if (reset || (!Measure && _measuring)) _budget.Invalidate();
            _measuring = Measure;
            if (driver.Dt <= 0 && !reset) return;
            if (!_read.IsCreated() && !_read.Create()) throw new System.InvalidOperationException("Water state lost");
            if (!_write.IsCreated() && !_write.Create()) throw new System.InvalidOperationException("Water scratch lost");

            var hullPressure = Vector4.zero;
            var hullSkin = Vector4.zero;
            for (int h = 0; h < count; ++h)
            {
                var hull = driver.Hulls[h];
                if (hull.Wet) hullPressure[h] = (float)BowMound.ResidualFraction(hull.AttachedPressureFraction);
                hullSkin[h] = Mathf.Max(0f, SkinGain) * (float)WhiteWater.Skin(hull, WhiteWaterAmount);
                int start = h * FoilSim.SectionCount;
                for (int i = start; i < start + FoilSim.SectionCount; ++i)
                {
                    var s = driver.RenderHullSections[i];
                    _rows[2*i] = new Vector4((float)s.X, (float)s.Z, (float)s.HalfBeam, (float)s.Area);
                    _rows[2*i+1] = new Vector4((float)s.Surge, (float)s.Sway, (float)s.Down, (float)s.Spacing);
                }
            }
            if (reset) System.Array.Copy(_rows, 0, _rows, Rows, Rows);
            _sections.SetData(_rows);
            _program.SetInt("_HullCount", count);
            _program.SetVector("_HullPressure", hullPressure);
            _program.SetFloat("_SourceGainDelta", SourceGain - 1f);
            _program.SetFloat("_FoamGainDelta", FoamGain - 1f);
            _program.SetVector("_HullSkin", hullSkin);
            _program.SetFloat("_SplashGain", Mathf.Max(0f, SplashGain));
            Shader.SetGlobalFloat(FrothDelta, Froth - 1f);   // unset reads 0: the tuned froth
            var origin = new Vector2(x * Dx, z * Dx);
            _program.SetVector("_Origin", new Vector4(origin.x, origin.y, 0, 0));
            float limit = 0.58f * Dx / Mathf.Sqrt(9.81f * Depth);
            float dt = Mathf.Clamp((float)driver.Dt, 0, MaxSteps * limit);
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / limit), 1, MaxSteps);
            _program.SetFloat("_Dt", dt / steps);
            // A full-window shift reads zero at every cell, including resets on pause.
            _shift[0] = reset ? N + 8 : x - _x;
            _shift[1] = reset ? N + 8 : z - _z;
            bool capture = Measure && dt > 0 && _budget.BeginFrame(_program, _budgetKernel, N, driver.Time);
            int kernel = capture ? _budgetKernel : _kernel;
            for (int i = 0; i < steps; ++i)
            {
                _program.SetInts("_Shift", _shift);
                _program.SetFloat("_Fraction", (i + 1f) / steps);
                _program.SetTexture(kernel, "_StateIn", _read);
                _program.SetTexture(kernel, "_StateOut", _write);
                _program.Dispatch(kernel, N / 8, N / 8, 1);
                var swap = _read; _read = _write; _write = swap;
                _shift[0] = _shift[1] = 0;
            }
            System.Array.Copy(_rows, 0, _rows, Rows, Rows);
            InjectRudders(output, driver, origin, dt, reset);
            TransferSpray(driver.Spray, (float)driver.Time, reset);
            if (capture) _budget.CompleteFrame(_read, Dx, Depth, dt);
            _boat = sim.Boat; _count = count; _x = x; _z = z; _live = true;
            Shader.SetGlobalTexture(State, _read);
            Shader.SetGlobalVector(Grid, new Vector4(x * Dx, z * Dx, Window, Dx));
        }

        public void Hide()
        {
            Landings = null;
            _lastPierceCount = 0;
            if (_tracking) Shader.SetGlobalFloat(FlightOn, 0);
            _tracking = false;
            if (!_live) return;
            _budget.Invalidate();
            Shader.SetGlobalVector(Grid, Vector4.zero);
            _live = false;
        }

        public void Dispose()
        {
            Hide();
            _budget.Dispose();
            _exchange?.Release(); _exchange = null;
            _ledger?.Release(); _ledger = null;
            _landings?.Release(); _landings = null;
            _flights?.Release(); _flights = null;
            if (_status) { _status.Release(); Object.Destroy(_status); }
            _status = null;
            _sections?.Release(); _sections = null;
            if (_read) { _read.Release(); Object.Destroy(_read); }
            if (_write) { _write.Release(); Object.Destroy(_write); }
            if (_program) Object.Destroy(_program);
            _read = _write = null; _program = null;
        }
    }
}
