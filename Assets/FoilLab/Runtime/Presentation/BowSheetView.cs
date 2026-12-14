// BowSheetView.cs — the curling bow sheet a displacement hull throws: a heightfield cannot fold past vertical, so each wet
// hull / ama gets two low-poly wings (port and starboard) of water peeling off the stem, drawn by BowSheet.shader. The
// shape comes from WaterUniformDriver.Hulls every frame: rooted on the live waterline at the bow entry, its height, outward
// flare and aft sweep grow with speed² and the hull's immersion, and the whole sheet eases to nothing at rest or as the hull
// leaves the water. One dynamic mesh in absolute Unity world space (the object sits at the origin), arrays allocated once.
// EnvironmentView owns it; Dispose destroys the mesh, material and object.
using UnityEngine;
using UnityEngine.Rendering;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class BowSheetView : System.IDisposable
    {
        const int NU = 14, NV = 8, Wings = 2 * FoilSim.MaxHullEmitters, PerWing = NU * NV;
        const double G = 9.81;
        public readonly Material Material;
        /// <summary>Scales the sheet height (1 = tuned); 0 hides it.</summary>
        public float Gain = 1f;

        readonly Mesh _mesh;
        readonly GameObject _go;
        readonly MeshRenderer _r;
        readonly Vector3[] _pos = new Vector3[Wings * PerWing], _nrm = new Vector3[Wings * PerWing];
        readonly Vector4[] _uv0 = new Vector4[Wings * PerWing], _uv1 = new Vector4[Wings * PerWing];
        readonly double[] _amp = new double[FoilSim.MaxHullEmitters], _h = new double[FoilSim.MaxHullEmitters];
        static readonly Bounds Huge = new Bounds(Vector3.zero, Vector3.one * 2e5f);
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        public BowSheetView(Transform parent, Shader shader)
        {
            Material = new Material(shader) { name = "FoilLab Bow Sheet (runtime)", hideFlags = HideFlags.HideAndDontSave };
            var idx = new int[Wings * (NU - 1) * (NV - 1) * 6];
            int n = 0;
            for (int w = 0; w < Wings; w++)
                for (int i = 0; i < NU - 1; i++)
                    for (int j = 0; j < NV - 1; j++)
                    {
                        int a = w * PerWing + i * NV + j, b = a + NV;
                        idx[n++] = a; idx[n++] = b; idx[n++] = b + 1; idx[n++] = a; idx[n++] = b + 1; idx[n++] = a + 1;
                    }
            _mesh = new Mesh { name = "FoilLab Bow Sheets", indexFormat = IndexFormat.UInt16 };
            _mesh.MarkDynamic();
            _mesh.SetVertices(_pos); _mesh.SetNormals(_nrm); _mesh.SetUVs(0, _uv0); _mesh.SetUVs(1, _uv1);
            _mesh.SetIndices(idx, MeshTopology.Triangles, 0, false);
            _mesh.bounds = Huge;
            _go = new GameObject("BowSheets");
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

        static double Smooth(double a, double b, double x) { double t = System.Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

        /// <summary>After WaterUniformDriver.Update. water: the water material, whose colours and tone mapping the sheet shares.</summary>
        public void Push(WaterUniformDriver d, Material water, float dt)
        {
            bool any = false;
            for (int h = 0; h < FoilSim.MaxHullEmitters; h++)
            {
                bool live = h < d.HullFxCount && !d.CamUnder;
                var e = live ? d.Hulls[h] : default;
                // sheet height: the stagnation head U²/2g, scaled down to the thin sheet that actually peels off the stem, by how deep
                // the bow is in for its size, and less for a fine piercing bow; capped by the hull's own size
                double immK = live && e.Wet ? System.Math.Clamp(e.Immersion / (0.04 * e.Length + 0.05), 0, 1.5) : 0;
                double head = live ? e.Speed * e.Speed / (2 * G) : 0;
                double fr = live && e.HullSpeed > 0 ? Smooth(0.25, 0.9, e.Speed / e.HullSpeed) : 0;
                double target = 0.4 * head * immK * fr * (1 - 0.4 * (live ? e.Sharpness : 0)) * System.Math.Sqrt(System.Math.Max(live ? e.Length : 1, 1) / 4.3) * Gain;
                if (live) target = System.Math.Min(target, 0.1 * e.Length);   // arc length: the sheet stands ~0.4 of it
                double k = 1 - System.Math.Exp(-dt / (target > _h[h] ? 0.18 : 0.35));   // rise quickly, settle more slowly
                _h[h] += (target - _h[h]) * k;
                _amp[h] += ((target > 0.01 ? 1 : 0) - _amp[h]) * k;
                bool draw = live && _h[h] > 0.008 && _amp[h] > 0.02;
                for (int s = 0; s < 2; s++) BuildWing(h * 2 + s, draw ? e : default, s == 0 ? -1 : 1, draw ? _h[h] : 0, draw ? _amp[h] : 0);
                any |= draw;
            }
            _r.enabled = any;
            if (!any) return;
            _mesh.SetVertices(_pos, 0, _pos.Length, Quiet);
            _mesh.SetNormals(_nrm, 0, _nrm.Length, Quiet);
            _mesh.SetUVs(0, _uv0, 0, _uv0.Length, Quiet);
            _mesh.SetUVs(1, _uv1, 0, _uv1.Length, Quiet);
            _mesh.bounds = Huge;
            var m = Material;
            m.SetFloat(BowSheetIds.uTime, (float)d.Time);
            if (water != null)
            {
                m.SetColor(BowSheetIds._ShallowColor, water.GetColor(BowSheetIds._ShallowColor));
                m.SetColor(BowSheetIds._FoamColor, water.GetColor(BowSheetIds._FoamColor));
                m.SetFloat(BowSheetIds._Brightness, water.GetFloat(BowSheetIds._Brightness));
                m.SetFloat(BowSheetIds.uTM, water.GetFloat(BowSheetIds.uTM));
                m.SetFloat(BowSheetIds.uAtmExposure, water.GetFloat(BowSheetIds.uAtmExposure));
            }
        }

        // One wing: u runs aft from the stem along the hull side (0 … 1), v up the sheet from the waterline root to the lip. The
        // section is an arc leaving the hull ~20° off vertical and curling outward past vertical toward the lip, swept aft as it
        // rises (the water is left behind), its height a hump along u that returns to the surface where the sheet rejoins the
        // bow wave. Web-frame maths, written out as Unity world positions.
        void BuildWing(int w, WaterUniformDriver.HullFx e, int side, double H, double amp)
        {
            int b0 = w * PerWing;
            if (H <= 0)
            {
                for (int i = 0; i < PerWing; i++) { _pos[b0 + i] = Vector3.zero; _uv1[b0 + i] = Vector4.zero; }
                return;
            }
            double len = System.Math.Max(0.35, System.Math.Min(0.22 * e.Length, 0.5 + 3.2 * H));   // sheet length along the hull
            double entryLen = System.Math.Max(0.25, 0.3 * e.Length);                               // stem to full beam
            double flare = (0.55 + 0.5 * e.Sharpness) * H, sweep = 0.9 * H;
            double curl = 1.25 + 0.35 * (1 - e.Sharpness);                                         // radians turned root → lip
            V3 f = e.Fwd, r = e.Right * side;
            double speedK = e.HullSpeed > 0 ? e.Speed / e.HullSpeed : 0;
            for (int i = 0; i < NU; i++)
            {
                double u = (double)i / (NU - 1);
                double along = u * len;
                double hb = e.HalfBeam * System.Math.Min(1, System.Math.Sqrt(along / entryLen)) + 0.01;
                var root = e.Bow - f * along + r * hb;
                double hu = H * System.Math.Sin(System.Math.PI * System.Math.Pow(u, 0.62));          // hump: peaks ~a third aft
                double a0 = 0.35, kap = curl / System.Math.Max(hu, 1e-3);
                for (int j = 0; j < NV; j++)
                {
                    double v = (double)j / (NV - 1);
                    double sArc = v * hu, a = a0 + kap * sArc;
                    // closed-form integral of (sin a, cos a) ds along the arc: outward, up
                    double outv = hu > 1e-4 ? (System.Math.Cos(a0) - System.Math.Cos(a)) / kap : 0;
                    double upv = hu > 1e-4 ? (System.Math.Sin(a) - System.Math.Sin(a0)) / kap : 0;
                    outv += flare * v * v * System.Math.Sin(System.Math.PI * System.Math.Min(1, u * 1.3));
                    var p = root + r * outv + new V3(0, upv, 0) - f * (sweep * v * (0.4 + u));
                    int k = b0 + i * NV + j;
                    _pos[k] = SimToUnity.Point(p);
                    _uv0[k] = new Vector4((float)u, (float)v, (float)along, (float)sArc);
                    _uv1[k] = new Vector4((float)amp, (float)H, (float)e.Speed, (float)(w * 0.37 + (side > 0 ? 0.5 : 0)));
                }
            }
            // normals from the grid (central differences; the shader shades both faces)
            for (int i = 0; i < NU; i++)
                for (int j = 0; j < NV; j++)
                {
                    int k = b0 + i * NV + j;
                    var du = _pos[b0 + System.Math.Min(i + 1, NU - 1) * NV + j] - _pos[b0 + System.Math.Max(i - 1, 0) * NV + j];
                    var dv = _pos[b0 + i * NV + System.Math.Min(j + 1, NV - 1)] - _pos[b0 + i * NV + System.Math.Max(j - 1, 0)];
                    var n = Vector3.Cross(du, dv);
                    _nrm[k] = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
                }
        }

        public void Dispose()
        {
            if (_go != null) Object.Destroy(_go);
            if (_mesh != null) Object.Destroy(_mesh);
            if (Material != null) Object.Destroy(Material);
        }
    }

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
