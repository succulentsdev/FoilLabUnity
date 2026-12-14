// BowSheetView.cs — Layer 1 of the bow wave: the curling sheet a displacement hull throws. A heightfield cannot fold past
// vertical, so each wet hull / ama gets two wings (port and starboard) of water peeling off the stem, drawn by BowSheet.shader.
// The shape and its eased height come from BowWaveCore (BowSheetFrame); the shader adds the live surface on top: two scrolling
// noise layers and a jagged crest displaced along the normal, masked by vertex colour red (0 where the water clings to the hull,
// 1 at the breaking crest), emerald-to-teal transmission, and dense plus lacy foam. Vertex data, all in absolute Unity world
// space (the object sits at the origin):
//   normal, tangent.xyz (unit, aft along the sheet), uv2.xyz (unit, up the sheet toward the lip), uv2.w side (-1 port, +1 stbd)
//   colour: r displacement mask (0 hull … 1 crest), g the hump along the sheet, b thinness (0 root … 1 lip), a 1
//   uv0: u along (0 stem … 1), v up (0 root … 1 lip), metres along, metres up the arc
//   uv1: strength 0…1, sheet height (m), hull speed (m/s), seed
// One dynamic mesh, arrays allocated once. EnvironmentView owns it; Dispose destroys the mesh, material and object.
using UnityEngine;
using UnityEngine.Rendering;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class BowSheetView : System.IDisposable
    {
        const int NU = 28, NV = 16, Wings = 2 * FoilSim.MaxHullEmitters, PerWing = NU * NV;
        public readonly Material Material;

        readonly Mesh _mesh;
        readonly GameObject _go;
        readonly MeshRenderer _r;
        readonly Vector3[] _pos = new Vector3[Wings * PerWing], _nrm = new Vector3[Wings * PerWing];
        readonly Vector4[] _tan = new Vector4[Wings * PerWing];
        readonly Color[] _col = new Color[Wings * PerWing];
        readonly Vector4[] _uv0 = new Vector4[Wings * PerWing], _uv1 = new Vector4[Wings * PerWing], _uv2 = new Vector4[Wings * PerWing];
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
            _mesh.SetVertices(_pos); _mesh.SetNormals(_nrm); _mesh.SetTangents(_tan); _mesh.SetColors(_col);
            _mesh.SetUVs(0, _uv0); _mesh.SetUVs(1, _uv1); _mesh.SetUVs(2, _uv2);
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

        /// <summary>After BowWaveCore.Step. water: the water material, whose colours and tone mapping the sheet shares.</summary>
        public void Push(BowWaveCore core, WaterUniformDriver d, Material water)
        {
            bool any = false;
            for (int h = 0; h < FoilSim.MaxHullEmitters; h++)
                for (int s = 0; s < 2; s++)
                {
                    var w = core.Wing(h, s == 0 ? -1 : 1);
                    BuildWing(h * 2 + s, w, w.Valid ? core.Amp[h] : 0, w.Valid ? core.Hulls[h].Speed : 0);
                    any |= w.Valid;
                }
            _r.enabled = any;
            if (!any) return;
            _mesh.SetVertices(_pos, 0, _pos.Length, Quiet);
            _mesh.SetNormals(_nrm, 0, _nrm.Length, Quiet);
            _mesh.SetTangents(_tan, 0, _tan.Length, Quiet);
            _mesh.SetColors(_col, 0, _col.Length, Quiet);
            _mesh.SetUVs(0, _uv0, 0, _uv0.Length, Quiet);
            _mesh.SetUVs(1, _uv1, 0, _uv1.Length, Quiet);
            _mesh.SetUVs(2, _uv2, 0, _uv2.Length, Quiet);
            _mesh.bounds = Huge;
            var m = Material;
            m.SetFloat(BowSheetIds.uTime, (float)d.Time);
            if (water != null)
            {
                m.SetColor(BowSheetIds._ShallowColor, water.GetColor(BowSheetIds._ShallowColor));
                m.SetFloat(BowSheetIds._Brightness, water.GetFloat(BowSheetIds._Brightness));
                m.SetFloat(BowSheetIds.uTM, water.GetFloat(BowSheetIds.uTM));
                m.SetFloat(BowSheetIds.uAtmExposure, water.GetFloat(BowSheetIds.uAtmExposure));
            }
        }

        void BuildWing(int w, BowSheetFrame f, double amp, double speed)
        {
            int b0 = w * PerWing;
            if (!f.Valid)
            {
                for (int i = 0; i < PerWing; i++) { _pos[b0 + i] = Vector3.zero; _uv1[b0 + i] = Vector4.zero; }
                return;
            }
            float seed = w * 0.37f + (f.Side > 0 ? 0.5f : 0f);
            for (int i = 0; i < NU; i++)
            {
                double u = (double)i / (NU - 1);
                float hump = Mathf.Sin(Mathf.PI * Mathf.Pow((float)u, 0.62f));
                for (int j = 0; j < NV; j++)
                {
                    double v = (double)j / (NV - 1);
                    var p = f.At(u, v, out double along, out double arc);
                    int k = b0 + i * NV + j;
                    _pos[k] = SimToUnity.Point(p);
                    // red: the water clings to the hull for the first fifth of the arc, then buckles toward the crest
                    float vf = (float)v, cling = Mathf.Clamp01((vf - 0.18f) / 0.82f);
                    _col[k] = new Color(cling * cling * (3f - 2f * cling), hump, vf, 1f);
                    _uv0[k] = new Vector4((float)u, vf, (float)along, (float)arc);
                    _uv1[k] = new Vector4((float)amp, (float)f.H, (float)speed, seed);
                }
            }
            // normals and the two unit tangents from the grid (central differences; the shader shades both faces)
            for (int i = 0; i < NU; i++)
                for (int j = 0; j < NV; j++)
                {
                    int k = b0 + i * NV + j;
                    var du = _pos[b0 + System.Math.Min(i + 1, NU - 1) * NV + j] - _pos[b0 + System.Math.Max(i - 1, 0) * NV + j];
                    var dv = _pos[b0 + i * NV + System.Math.Min(j + 1, NV - 1)] - _pos[b0 + i * NV + System.Math.Max(j - 1, 0)];
                    var n = Vector3.Cross(du, dv);
                    _nrm[k] = n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
                    var tu = du.sqrMagnitude > 1e-12f ? du.normalized : Vector3.back;
                    var tv = dv.sqrMagnitude > 1e-12f ? dv.normalized : Vector3.up;
                    _tan[k] = new Vector4(tu.x, tu.y, tu.z, 1f);
                    _uv2[k] = new Vector4(tv.x, tv.y, tv.z, f.Side);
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
        public static readonly int _Brightness = Shader.PropertyToID("_Brightness");
        public static readonly int uTM = Shader.PropertyToID("uTM");
        public static readonly int uAtmExposure = Shader.PropertyToID("uAtmExposure");
    }
}
