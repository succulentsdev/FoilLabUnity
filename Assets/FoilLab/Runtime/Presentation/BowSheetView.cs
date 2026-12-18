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
        const double G = 9.81;
        static readonly (double Sin, double Cos)[] SectionBasis = BuildSectionBasis();

        static (double Sin, double Cos)[] BuildSectionBasis()
        {
            var basis = new (double Sin, double Cos)[NV];
            for (int j = 0; j < NV; j++)
            {
                double angle = System.Math.PI * j / (NV - 1);
                basis[j] = (System.Math.Sin(angle), System.Math.Cos(angle));
            }
            return basis;
        }
        public readonly Material Material;
        /// <summary>
        /// Scales the breaker opacity (1 = tuned default, 0 hides it). Static so a
        /// mode switch can dim the ribbon without plumbing a reference through:
        /// particle wake mode sets 0.25 so the sheet sits under the particles
        /// instead of competing with them, and restores 1 when particles are off.
        /// The ribbon itself is never deleted; Push just builds it fainter.
        /// </summary>
        public static float Gain = 1f;
        /// <summary>Hard toggle for the ribbon, independent of Gain. Default on.</summary>
        public static bool Enabled = true;

        // Statics survive editor play sessions when domain reload is off; a
        // particle-mode 0.25 must not leak into the next run's default look.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Gain = 1f; Enabled = true; }

        readonly Mesh _mesh;
        readonly GameObject _go;
        readonly MeshRenderer _r;
        readonly Vector3[] _pos = new Vector3[Wings * PerWing], _nrm = new Vector3[Wings * PerWing];
        readonly Vector4[] _uv0 = new Vector4[Wings * PerWing], _uv1 = new Vector4[Wings * PerWing];
        readonly Vector4[] _root = new Vector4[Wings * PerWing];
        static readonly Bounds Huge = new Bounds(Vector3.zero, Vector3.one * 2e5f);
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        public BowSheetView(Transform parent, Shader shader, int layer)
        {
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
            _mesh.SetVertices(_pos); _mesh.SetNormals(_nrm); _mesh.SetUVs(0, _uv0); _mesh.SetUVs(1, _uv1); _mesh.SetUVs(2, _root);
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
            for (int w = 0; w < Wings; w++)
            {
                var hull = w / 2 < d.HullFxCount && !d.CamUnder ? d.Hulls[w / 2] : default;
                int side = (w & 1) == 0 ? -1 : 1;
                double flow = hull.FilmFlow(side);
                double strength = gain * flow / (flow + 0.0024);
                bool live = !d.HobieContact && hull.Wet && strength > 0.015 && hull.FilmSpeed(side) > 0.25;
                if (live) BuildWing(w, hull, side, strength, waves, d.SeaTime);
                else if (_uv1[w * PerWing].x > 0)
                {
                    System.Array.Clear(_pos, w * PerWing, PerWing);
                    System.Array.Clear(_uv1, w * PerWing, PerWing);
                }
                any |= live;
            }
            _r.enabled = any;
            if (!any) return;
            _mesh.SetVertices(_pos, 0, _pos.Length, Quiet);
            _mesh.SetNormals(_nrm, 0, _nrm.Length, Quiet);
            _mesh.SetUVs(0, _uv0, 0, _uv0.Length, Quiet);
            _mesh.SetUVs(1, _uv1, 0, _uv1.Length, Quiet);
            _mesh.SetUVs(2, _root, 0, _root.Length, Quiet);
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

        // Follow the pressure-driven arc on both sides of its centreline.
        // The envelope narrows the base towards each end of the breaker.
        // At the tip the two offsets join with a common tangent.
        static Vector2 Section(double v, double cosine, double up, double across, double radius)
        {
            double halfWidth = radius * cosine * (1 - 0.42 * v);
            double duration = 1.58 * up / G;
            double age = v * duration;
            double x = across * age;
            double y = age * (up - 0.5 * G * age);
            double dx = across, dy = up - G * age;
            double offset = halfWidth / System.Math.Max(1e-5, System.Math.Sqrt(dx * dx + dy * dy));
            return new Vector2((float)(x - dy * offset), (float)(y + dx * offset));
        }

        void BuildWing(int w, WaterUniformDriver.HullFx e, int side, double strength, WaveModel waves, double time)
        {
            int b0 = w * PerWing;
            double speed = e.FilmSpeed(side);
            double length = 0.32 * e.Entry.Run;
            // Qfilm = thickness * active lip length * launch speed.
            double thickness = e.FilmFlow(side) / System.Math.Max(1e-5, length * speed);
            double seed = w * 2.37;
            var outward = e.Right * side;
            // Eleven sea queries per side, interpolated across the finer film grid.
            const int step = (NU - 1) / 10;
            var from = e.Lip(side, 0.0, waves, time, includeRidge: false);
            var to = from;
            double climb = 0.76 + 0.13 * System.Math.Max(e.Breaking(side), e.Slam);
            for (int i = 0; i < NU; i++)
            {
                if (i % step == 0 && i + step < NU)
                {
                    from = to;
                    to = e.Lip(side, 0.32 * (i + step) / (NU - 1), waves, time, includeRidge: false);
                }
                double u = (double)i / (NU - 1);
                double x = u * length;
                var root = i == NU - 1 ? to : from + (to - from) * ((double)(i % step) / step);
                var unityRoot = SimToUnity.Point(root);
                double phase = x - time * System.Math.Min(1.9, e.Speed * 0.24);
                double fold = 0.10 * System.Math.Sin(9 * phase + seed)
                            + 0.058 * System.Math.Sin(19 * phase + seed * 3 + time * 3)
                            + 0.028 * System.Math.Sin(41 * phase - seed);
                double envelope = System.Math.Pow(System.Math.Max(0, System.Math.Sin(System.Math.PI * System.Math.Pow(u, 0.4))), 0.72);
                // The climbing film redirects more of the available launch velocity
                // upward as the shoulder steepens or a crest meets the bow.
                double up = speed * (climb + 1.35 * fold) * envelope;
                double across = speed * (0.49 - 0.26 * fold);
                double launch = System.Math.Sqrt(up * up + across * across);
                double launchScale = speed / System.Math.Max(launch, speed);
                up *= launchScale;
                across *= launchScale;
                double radius = System.Math.Min(0.4 * e.Entry.Width, 0.5 * thickness * envelope);
                for (int j = 0; j < NV; j++)
                {
                    var (v, cosine) = SectionBasis[j];
                    var cross = Section(v, cosine, up, across, radius);
                    // The inner face starts just inside the pressure crest. The outer face
                    // returns deeper so it stays buried where the shoulder falls away.
                    double sink = j <= (NV - 1) / 2 ? 0.055 : 0.19;
                    double lift = cross.y - (0.014 + 0.45 * radius) * (1 - v) - sink * (1 - v) * (1 - v);
                    // Sweep trailing water aft without pinching the returning face.
                    double aft = System.Math.Min(0.36 * length, 0.18 * e.Speed * speed / G) * v * (0.25 + 0.75 * u);   // sweep aft from the stem, not before it
                    lift += radius * v * v * (0.29 * System.Math.Sin(49 * phase + seed + 6 * v)
                                             + 0.18 * System.Math.Sin(74 * phase - 8 * v));
                    var p = root + outward * cross.x - e.Fwd * aft + new V3(0, lift, 0);
                    int k = b0 + i * NV + j;
                    _pos[k] = SimToUnity.Point(p);
                    _uv0[k] = new Vector4((float)u, (float)v, (float)x, (float)cosine);
                    _uv1[k] = new Vector4((float)strength, (float)radius, (float)e.Speed, (float)seed);
                    _root[k] = new Vector4(unityRoot.x, unityRoot.y, unityRoot.z, 0);
                }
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
