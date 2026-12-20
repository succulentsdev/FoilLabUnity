// A rolling breaker above the pressure ridge. A cross section runs from
// the submerged inner face over a rounded lip and back down the outer face.
using UnityEngine;
using UnityEngine.Rendering;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class BowSheetView : System.IDisposable
    {
        const int NU = 121, NV = 49, Wings = 2 * FoilSim.MaxHullEmitters, PerWing = NU * NV;
        const int TipsPerWing = 8;
        public readonly Material Material;
        /// <summary>
        /// Scales the breaker opacity (1 = tuned default, 0 hides it). Static so a
        /// mode switch can dim the ribbon without plumbing a reference through:
        /// the sheet is the clear water under the white foam, so it stays at 1 in
        /// particle mode too. Push builds it fainter (or not at all) for values below 1.
        /// </summary>
        public static float Gain = 1f;
        /// <summary>Hard toggle for the ribbon, independent of Gain. Default on.</summary>
        public static bool Enabled = false;   // off 2026-12-19: the bow spray reads better without the curling sheet
        /// <summary>Also draw the curling sheet on hulls that use the Hobie contact sheets (ChineSpray). Default on.</summary>
        public static bool OnContactHulls = true;

        /// <summary>Where each column's sheet hits the water this frame (Unity world xyz, w = strength 0..1).
        /// Valid entries [0, LandingCount). Rewritten by Push; allocation-free.</summary>
        public static int LandingCount;
        public static readonly Vector4[] Landing = new Vector4[Wings * NU];
        /// <summary>Torn finger tips this frame: TipPos = Unity world xyz + sheet thickness (m);
        /// TipVel = Unity world (ground frame) velocity xyz + speed (m/s). TipFrame = Time.frameCount of the last Push.</summary>
        public static int TipCount, TipFrame;
        public static readonly Vector4[] TipPos = new Vector4[Wings * TipsPerWing], TipVel = new Vector4[Wings * TipsPerWing];

        // Statics survive editor play sessions when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Gain = 1f; Enabled = false; OnContactHulls = true; LandingCount = 0; TipCount = 0; TipFrame = -100; }

        readonly Mesh _mesh;
        readonly GameObject _go;
        readonly MeshRenderer _r;
        readonly Vector3[] _pos = new Vector3[Wings * PerWing], _nrm = new Vector3[Wings * PerWing];
        readonly Vector4[] _uv0 = new Vector4[Wings * PerWing], _uv1 = new Vector4[Wings * PerWing];
        readonly Vector4[] _root = new Vector4[Wings * PerWing];   // UV3: unity rootWS
        readonly Vector4[] _sheet = new Vector4[Wings * PerWing];  // UV2: thickness m, aeration, tear random, arc fraction
        // per-wing scratch (sim axes, relative to the first root) so thickness maths stays in small numbers
        readonly Vector3[] _rel = new Vector3[PerWing];
        readonly V3[] _roots = new V3[NU];
        readonly double[] _vn = new double[NU], _hr = new double[NU], _vy = new double[NU], _dt = new double[NU],
                          _tImp = new double[NU], _landX = new double[NU], _apex = new double[NU], _tipT = new double[NU];
        readonly double[] _rowX = new double[NV], _rowY = new double[NV];
        readonly int[] _picked = new int[TipsPerWing];
        static readonly Bounds Huge = new Bounds(Vector3.zero, Vector3.one * 2e5f);
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        public BowSheetView(Transform parent, Shader shader, int layer)
        {
            HullRollView.LandingSource = Landing;
            HullRollView.LandingCountSource = () => LandingCount;
            Material = new Material(shader) { name = "FoilLab Bow Sheet (runtime)", hideFlags = HideFlags.HideAndDontSave };
            SprayFoamBinder.Bind(Material);
            var idx = new int[Wings * (NU - 1) * (NV - 1) * 6];
            int n = 0;
            for (int w = 0; w < Wings; w++)
                for (int i = 0; i < NU - 1; i++)
                    for (int j = 0; j < NV - 1; j++)
                    {
                        int a = w * PerWing + i * NV + j, b = a + NV;
                        idx[n++] = a; idx[n++] = b; idx[n++] = b + 1; idx[n++] = a; idx[n++] = b + 1; idx[n++] = a + 1;
                    }
            _mesh = new Mesh { name = "FoilLab Bow Sheets", indexFormat = Wings * PerWing > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _mesh.MarkDynamic();
            _mesh.SetVertices(_pos); _mesh.SetNormals(_nrm); _mesh.SetUVs(0, _uv0); _mesh.SetUVs(1, _uv1); _mesh.SetUVs(2, _sheet); _mesh.SetUVs(3, _root);
            _mesh.SetIndices(idx, MeshTopology.Triangles, 0, false);
            _mesh.bounds = Huge;
            _go = new GameObject("BowSheets") { layer = layer };
            _go.transform.SetParent(parent, false);
            _go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _r = _go.AddComponent<MeshRenderer>();
            _r.sharedMaterial = Material;
            _r.shadowCastingMode = ShadowCastingMode.Off;
            _r.receiveShadows = false;
            _r.lightProbeUsage = LightProbeUsage.Off;
            _r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        public void Push(WaterUniformDriver d, Material water, WaveModel waves)
        {
            // Effective gain once per push. The loop still runs at 0 so wings
            // built last frame are cleared and the renderer switches off,
            // instead of freezing a stale ribbon on screen.
            double gain = Enabled && Gain > 0f ? Gain : 0.0;
            bool any = false;
            LandingCount = 0; TipCount = 0; TipFrame = Time.frameCount;
            for (int w = 0; w < Wings; w++)
            {
                var hull = w / 2 < d.HullFxCount && !d.CamUnder ? d.Hulls[w / 2] : default;
                int side = (w & 1) == 0 ? -1 : 1;
                double flow = hull.FilmFlow(side);
                double strength = gain * flow / (flow + 0.0024);
                bool live = (OnContactHulls || !d.HobieContact) && hull.Wet && strength > 0.015 && hull.FilmSpeed(side) > 0.25;
                if (live) BuildWing(w, hull, side, strength, waves, d.SeaTime);
                else if (_uv1[w * PerWing].x > 0)
                {
                    System.Array.Clear(_pos, w * PerWing, PerWing);
                    System.Array.Clear(_uv1, w * PerWing, PerWing);
                    System.Array.Clear(_sheet, w * PerWing, PerWing);
                }
                any |= live;
            }
            _r.enabled = any;
            if (!any) return;
            _mesh.SetVertices(_pos, 0, _pos.Length, Quiet);
            _mesh.SetNormals(_nrm, 0, _nrm.Length, Quiet);
            _mesh.SetUVs(0, _uv0, 0, _uv0.Length, Quiet);
            _mesh.SetUVs(1, _uv1, 0, _uv1.Length, Quiet);
            _mesh.SetUVs(2, _sheet, 0, _sheet.Length, Quiet);
            _mesh.SetUVs(3, _root, 0, _root.Length, Quiet);
            _mesh.bounds = Huge;
            var m = Material;
            m.SetFloat(BowSheetIds.uTime, (float)d.SeaTime);
            if (water != null)
            {
                m.SetColor(BowSheetIds._ShallowColor, water.GetColor(BowSheetIds._ShallowColor));
                m.SetColor(BowSheetIds._FoamColor, water.GetColor(BowSheetIds._FoamColor));
                m.SetFloat(BowSheetIds._Brightness, water.GetFloat(BowSheetIds._Brightness));
                // FoilLab/Water declares these as plain uniforms (set per material from code), not Properties: GetFloat would log an error
                m.SetFloat(BowSheetIds.uTM, water.HasProperty(BowSheetIds.uTM) ? water.GetFloat(BowSheetIds.uTM) : Shader.GetGlobalFloat(BowSheetIds.uTM));
                m.SetFloat(BowSheetIds.uAtmExposure, water.HasProperty(BowSheetIds.uAtmExposure) ? water.GetFloat(BowSheetIds.uAtmExposure) : Shader.GetGlobalFloat(BowSheetIds.uAtmExposure));
            }
        }

        // Physics-built sheet. Columns follow the lip stations; each column's rows are the ballistic
        // path of a sheet element in the hull frame (BowSheetMath.Flight), equal time steps from the
        // hull skin to the water, drifting aft at hull speed.
        void BuildWing(int w, WaterUniformDriver.HullFx e, int side, double strength, WaveModel waves, double time)
        {
            int b0 = w * PerWing;
            double U = e.Speed, run = e.Entry.Run;
            double length = 0.32 * run, ds = length / (NU - 1);
            double breaking = System.Math.Max(e.Breaking(side), e.Slam);
            double seed = w * 2.37;
            var outward = e.Right * side;
            // 1) launch state per column; the film flux sets the root thickness h0.
            double sumV = 0;
            for (int i = 0; i < NU; i++)
            {
                BowSheetMath.Launch(U, run, e.Entry.Beam, (double)i / (NU - 1) * length, e.Entry.Width, breaking, out _vn[i], out _hr[i], out _vy[i]);
                sumV += System.Math.Sqrt(_vn[i] * _vn[i] + _vy[i] * _vy[i]) * ds;
            }
            double h0 = System.Math.Min(0.018, System.Math.Max(0.004, e.FilmFlow(side) / System.Math.Max(1e-4, sumV)));
            // 2) roots (eleven sea queries, interpolated) and ballistic rows.
            const int step = (NU - 1) / 10;
            var from = e.Lip(side, 0.0, waves, time, includeRidge: false);
            var to = from;
            V3 origin = from;
            for (int i = 0; i < NU; i++)
            {
                if (i % step == 0 && i + step < NU)
                {
                    from = to;
                    to = e.Lip(side, 0.32 * (i + step) / (NU - 1), waves, time, includeRidge: false);
                }
                var root = i == NU - 1 ? to : from + (to - from) * ((double)(i % step) / step);
                _roots[i] = root;
                var unityRoot = SimToUnity.Point(root);
                BowSheetMath.Flight(_vn[i], _hr[i], _vy[i], NV, _rowX, _rowY, out _dt[i], out _tImp[i], out _landX[i], out _apex[i]);
                double u = (double)i / (NU - 1);
                for (int j = 0; j < NV; j++)
                {
                    double t = j * _dt[i];
                    var p = root + outward * _rowX[j] - e.Fwd * (U * t) + new V3(0, _rowY[j], 0);
                    int k = b0 + i * NV + j;
                    _pos[k] = SimToUnity.Point(p);
                    _rel[i * NV + j] = new Vector3((float)(p.x - origin.x), (float)(p.y - origin.y), (float)(p.z - origin.z));
                    double v = (double)j / (NV - 1);
                    _uv0[k] = new Vector4((float)u, (float)v, (float)(u * length), (float)System.Math.Cos(System.Math.PI * v));
                    _uv1[k] = new Vector4((float)strength, (float)System.Math.Max(0.003, 0.5 * _apex[i]), (float)e.Speed, (float)seed);
                    _root[k] = new Vector4(unityRoot.x, unityRoot.y, unityRoot.z, 0);
                }
            }
            // 3) thickness / aeration / tear / arc, landing line.
            for (int i = 0; i < NU; i++)
            {
                int ia = System.Math.Max(i - 1, 0), ib = System.Math.Min(i + 1, NU - 1);
                double inv = 1.0 / ((ib - ia) * ds);
                double dt = _dt[i], tear = BowSheetMath.Tear(i, w);
                double a0 = 0, hLast = h0;
                for (int j = 0; j < NV; j++)
                {
                    int ja = System.Math.Max(j - 1, 0), jb = System.Math.Min(j + 1, NV - 1);
                    var dxds = (_rel[ib * NV + j] - _rel[ia * NV + j]) * (float)inv;
                    var vel = (_rel[i * NV + jb] - _rel[i * NV + ja]) * (float)(1.0 / ((jb - ja) * dt));
                    double area = Vector3.Cross(dxds, vel).magnitude;
                    if (j == 0) a0 = System.Math.Max(area, 1e-3);
                    double t = j * dt;
                    bool landed = t >= _tImp[i] - 1e-9;
                    double arc = _tImp[i] > 1e-6 ? System.Math.Min(1.0, t / _tImp[i]) : 1.0;
                    double h;
                    if (landed && j > 0) h = hLast;
                    else
                    {
                        double ratio = System.Math.Min(2.0, System.Math.Max(0.3, a0 / System.Math.Max(area, 1e-3)));
                        h = h0 * ratio / (1.0 + 4.5 * System.Math.Pow(arc, 1.5));   // fan-out thinning toward the lip
                        hLast = h;
                    }
                    double thin = 1.0 - BowSheetMath.Smooth(0.001, 0.003, h);
                    double aer = System.Math.Max(thin, 0.6 * BowSheetMath.Smooth(0.3, 0.95, arc));
                    if (landed) aer = 1.0;
                    _sheet[b0 + i * NV + j] = new Vector4((float)h, (float)aer, (float)tear, (float)arc);
                }
                int jt = System.Math.Max(1, System.Math.Min(NV - 2, (int)(0.8 * _tImp[i] / dt)));
                double sheetOk = _vn[i] > 0.2 && _landX[i] > 0.03 ? 1.0 : 0.0;
                _tipT[i] = sheetOk > 0 ? _sheet[b0 + i * NV + jt].x * (0.6 + 0.8 * tear) : double.MaxValue;
                if (sheetOk > 0 && LandingCount < Landing.Length)
                {
                    var lp = SimToUnity.Point(_roots[i] + outward * _landX[i] - e.Fwd * (U * _tImp[i]));
                    Landing[LandingCount++] = new Vector4(lp.x, lp.y, lp.z, (float)(strength * BowSheetMath.Smooth(0.2, 0.8, _vn[i])));
                }
            }
            // finger tips: thinnest lips, at least 5 columns apart
            for (int t = 0; t < TipsPerWing && TipCount < TipPos.Length; t++)
            {
                int best = -1; double bt = double.MaxValue;
                for (int i = 0; i < NU; i++)
                {
                    if (_tipT[i] >= bt) continue;
                    bool near = false;
                    for (int q = 0; q < t; q++) if (System.Math.Abs(_picked[q] - i) < 5) near = true;
                    if (!near) { best = i; bt = _tipT[i]; }
                }
                if (best < 0) break;
                _picked[t] = best;
                int jt = System.Math.Max(1, System.Math.Min(NV - 2, (int)(0.8 * _tImp[best] / _dt[best])));
                var vh = (_rel[best * NV + jt + 1] - _rel[best * NV + jt - 1]) * (float)(1.0 / (2 * _dt[best]));
                var vg = SimToUnity.Direction(new V3(vh.x, vh.y, vh.z) + e.Fwd * U);
                var tp = _pos[b0 + best * NV + jt];
                TipPos[TipCount] = new Vector4(tp.x, tp.y, tp.z, _sheet[b0 + best * NV + jt].x);
                TipVel[TipCount] = new Vector4(vg.x, vg.y, vg.z, vg.magnitude);
                TipCount++;
            }
            // normals from the grid (central differences; the shader shades both faces)
            for (int i = 0; i < NU; i++)
                for (int j = 0; j < NV; j++)
                {
                    int k = b0 + i * NV + j;
                    var du = _pos[b0 + System.Math.Min(i + 1, NU - 1) * NV + j] - _pos[b0 + System.Math.Max(i - 1, 0) * NV + j];
                    var dv = _pos[b0 + i * NV + System.Math.Min(j + 1, NV - 1)] - _pos[b0 + i * NV + System.Math.Max(j - 1, 0)];
                    var n = Vector3.Cross(du, dv) * -side;
                    _nrm[k] = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
                }
        }

        public void Dispose()
        {
            if (HullRollView.LandingSource == Landing) { HullRollView.LandingSource = null; HullRollView.LandingCountSource = null; }
            if (_go != null) Object.Destroy(_go);
            if (_mesh != null) Object.Destroy(_mesh);
            if (Material != null) Object.Destroy(Material);
        }
    }

    // BEGIN BowSheetMath (pure maths, no Unity types; copied verbatim into the scratch check)
    internal static class BowSheetMath
    {
        public const double G = 9.81, K = 1.0, Drag = 0.55;   // Drag: 1/m, 1.5 m/s launch loses ~20% over a ~0.3 s flight

        public static double Smooth(double a, double b, double x)
        {
            double t = System.Math.Min(1, System.Math.Max(0, (x - a) / (b - a)));
            return t * t * (3 - 2 * t);
        }

        // Entry half-angle from the waterline plan form w(x) = Beam (1 - exp(-4x/Run)).
        public static double SinEntry(double run, double beam, double aft)
        {
            double tan = run > 1e-6 ? beam * 4 / run * System.Math.Exp(-4 * System.Math.Max(0, aft) / run) : 0;
            return tan / System.Math.Sqrt(1 + tan * tan);
        }

        // Outward launch speed, run-up height and upward launch speed at one station.
        public static void Launch(double U, double run, double beam, double aft, double width, double breaking,
                                  out double vn, out double hr, out double vy)
        {
            double s = SinEntry(run, beam, aft);
            double v = K * U * s;
            double f = Smooth(0.06, 0.45, v);
            double h = U * U * s * s / (2 * G);
            h = System.Math.Min(h, System.Math.Min(0.5, 2.5 * width));
            vn = v;
            hr = h * f;
            vy = System.Math.Sqrt(2 * G * h) * (0.7 + 0.2 * breaking) * f;
        }

        // Ballistic cross-section of one column: x outward, y above the water, equal time steps dtRow,
        // row 0 at the skin at run-up height. Rows past impact skim the water (outward at 35% of the
        // impact speed, so the surface never degenerates). Impact time/position are interpolated.
        public static void Flight(double vn, double hr, double vy, int rows, double[] rowX, double[] rowY,
                                  out double dtRow, out double tImp, out double landX, out double apex)
        {
            double tg = System.Math.Max(0.03, (vy + System.Math.Sqrt(vy * vy + 2 * G * hr)) / G);
            dtRow = 1.25 * tg / (rows - 1);
            const int sub = 4;
            double h = dtRow / sub, x = 0, y = hr, vx = vn, t = 0;
            bool landed = false;
            tImp = 0; landX = 0; apex = hr;
            rowX[0] = 0; rowY[0] = hr;
            for (int j = 1; j < rows; j++)
            {
                for (int s = 0; s < sub; s++)
                {
                    if (!landed)
                    {
                        double sp = System.Math.Sqrt(vx * vx + vy * vy);
                        vx -= Drag * sp * vx * h;
                        vy -= (G + Drag * sp * vy) * h;
                        double nx = x + vx * h, ny = y + vy * h;
                        if (ny <= 0)
                        {
                            double fr = y / System.Math.Max(1e-9, y - ny);
                            landX = x + (nx - x) * fr; tImp = t + fr * h;
                            landed = true; x = landX; y = 0; vx *= 0.35;
                        }
                        else { x = nx; y = ny; if (y > apex) apex = y; }
                    }
                    else x += vx * h;
                    t += h;
                }
                rowX[j] = x; rowY[j] = y;
            }
            if (!landed) { tImp = t; landX = x; }
        }

        // Stable per-column random 0..1.
        public static double Tear(int column, int wing)
        {
            double s = System.Math.Sin(column * 12.9898 + wing * 78.233 + 1.7) * 43758.5453;
            return s - System.Math.Floor(s);
        }
    }
    // END BowSheetMath


    internal static class BowSheetIds
    {
        public static readonly int uTime = Shader.PropertyToID("uTime");
        public static readonly int _ShallowColor = Shader.PropertyToID("_ShallowColor");
        public static readonly int _FoamColor = Shader.PropertyToID("_FoamColor");
        public static readonly int _Brightness = Shader.PropertyToID("_Brightness");
        public static readonly int uTM = Shader.PropertyToID("uTM");
        public static readonly int uAtmExposure = Shader.PropertyToID("uAtmExposure");
    }
}
