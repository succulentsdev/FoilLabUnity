using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    // World-locked residual waves. No GPU result enters the fixed-step boat integrator.
    internal sealed class LocalHullFluid : System.IDisposable
    {
        const int N = 512, Rows = 2 * FoilSim.SectionCount * FoilSim.MaxHullEmitters;
        const float Window = 24f, Dx = Window / N, Depth = 0.8f;
        const int MaxSteps = 10;
        static readonly int Grid = Shader.PropertyToID("_FLLocalGrid"), State = Shader.PropertyToID("_FLLocalState");
        readonly Vector4[] _rows = new Vector4[Rows * 2];
        readonly int[] _shift = new int[2];
        ComputeShader _program;
        ComputeBuffer _sections;
        RenderTexture _read, _write;
        BoatParams _boat;
        int _kernel, _x, _z, _count;
        bool _live, _failed;
        readonly LocalHullFluidBudget _budget = new LocalHullFluidBudget();
        int _budgetKernel, _exchangeKernel, _resolveKernel;
        ComputeBuffer _flights, _exchange, _ledger;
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

        public void Step(FoilSim sim, WaterUniformDriver driver)
        {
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
            _program.SetVector("_Origin", new Vector4(x * Dx, z * Dx, 0, 0));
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
            TransferSpray(driver.Spray, (float)driver.Time, reset);
            if (capture) _budget.CompleteFrame(_read, Dx, Depth, dt);
            _boat = sim.Boat; _count = count; _x = x; _z = z; _live = true;
            Shader.SetGlobalTexture(State, _read);
            Shader.SetGlobalVector(Grid, new Vector4(x * Dx, z * Dx, Window, Dx));
        }

        public void Hide()
        {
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
