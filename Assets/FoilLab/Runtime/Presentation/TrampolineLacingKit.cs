// TrampolineLacingKit.cs — grommets and lacing around the trampoline of the small cats, for the first-person view (the baked boat models have none).
// A row of stainless grommet rings sits along each trampoline edge and a zig-zag lacing cord runs from each ring out over the hull-side rail tube.
// Built once per boat (and on Rebuilt) into two combined meshes; the root follows the interpolated boat pose each frame (no allocation).
// Named so DeckHardwareStyler gives the rings the stainless finish and the cord the braided-rope finish, and DeckWetnessController wets them.
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    [DefaultExecutionOrder(65)]
    [DisallowMultipleComponent]
    public sealed class TrampolineLacingKit : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [Tooltip("Grommet spacing along an edge (m).")]
        [Range(0.08f, 0.3f)] public float spacing = 0.13f;
        [Tooltip("Trampoline fore / aft extent beyond the crew's slider range (m).")]
        public float foreMargin = 0.5f, aftMargin = 0.1f;
        public Color cordColor = new Color(0.55f, 0.53f, 0.48f, 1f);

        Transform _root; Mesh _rings, _cord; Material _ringMat, _cordMat;
        string _builtFor;

        void Awake() { if (runner == null) runner = FindFirstObjectByType<SimRunner>(); }
        void OnEnable() { if (runner != null) runner.Rebuilt += Rebuild; }
        void OnDisable() { if (runner != null) runner.Rebuilt -= Rebuild; }
        void Start() { Rebuild(); }

        void OnDestroy() { Clear(); }

        void Clear()
        {
            if (_root != null) Destroy(_root.gameObject);
            if (_rings != null) Destroy(_rings);
            if (_cord != null) Destroy(_cord);
            if (_ringMat != null) Destroy(_ringMat);
            if (_cordMat != null) Destroy(_cordMat);
            _root = null; _builtFor = null;
        }

        void Rebuild()
        {
            if (runner == null || runner.Sim == null) return;
            var boat = runner.Sim.Boat;
            if (_builtFor == boat.Id && _root != null) return;
            Clear();
            if (!SmallCatBuoyancy.IsSmallCat(boat.Id)) return;
            var prof = SmallCatBuoyancy.ProfileFor(boat.Id);
            var shader = Shader.Find("FoilLab/BoatLit");
            if (prof == null || shader == null) return;

            float y = (float)(boat.Hull.TramY > 0.1 ? boat.Hull.TramY : boat.Hull.DeckY + 0.1) + 0.004f;
            float z = (float)prof.TrampHalfZ, rail = z + 0.045f;
            float x0 = (float)boat.Crew.XMin - aftMargin, x1 = (float)boat.Crew.XMax + foreMargin;

            var rv = new List<Vector3>(); var rt = new List<int>(); var rn = new List<Vector3>();
            var cv = new List<Vector3>(); var ct = new List<int>(); var cn = new List<Vector3>();
            for (int side = -1; side <= 1; side += 2)
            {   // the two long edges, tied to the hull-side rail tubes
                int n = Mathf.Max(2, Mathf.RoundToInt((x1 - x0) / spacing));
                for (int i = 0; i <= n; i++)
                {
                    float x = Mathf.Lerp(x0, x1, i / (float)n);
                    Vector3 g = U(x, y, side * z);
                    Ring(rv, rt, rn, g);
                    if (i < n)
                    {
                        float xn = Mathf.Lerp(x0, x1, (i + 1) / (float)n);
                        Ribbon(cv, ct, cn, g, U(xn, y - 0.012f, side * rail));           // ring to the next rail point,
                        Ribbon(cv, ct, cn, U(xn, y - 0.012f, side * rail), U(xn, y, side * z));   // and back up through the next ring
                    }
                }
            }
            for (int end = 0; end < 2; end++)
            {   // fore and aft edges, tied to the beams
                float x = end == 0 ? x0 : x1, bx = end == 0 ? x0 - 0.04f : x1 + 0.04f;
                int n = Mathf.Max(2, Mathf.RoundToInt(2f * z / spacing));
                for (int i = 0; i <= n; i++)
                {
                    float zz = Mathf.Lerp(-z, z, i / (float)n);
                    Vector3 g = U(x, y, zz);
                    Ring(rv, rt, rn, g);
                    if (i < n)
                    {
                        float zn = Mathf.Lerp(-z, z, (i + 1) / (float)n);
                        Ribbon(cv, ct, cn, g, U(bx, y - 0.012f, zn));
                        Ribbon(cv, ct, cn, U(bx, y - 0.012f, zn), U(x, y, zn));
                    }
                }
            }
            _rings = Build("tramp rings", rv, rt, rn); _cord = Build("tramp lacing", cv, ct, cn);

            _ringMat = new Material(shader) { name = "rail grommet fitting" };
            _ringMat.SetColor("_BaseColor", new Color(0.62f, 0.63f, 0.65f)); DeckHardwareStyler.Style(_ringMat, DeckHardwareStyler.Part.Stainless);
            _cordMat = new Material(shader) { name = "rail lacing rope" };
            _cordMat.SetColor("_BaseColor", cordColor); _cordMat.SetFloat("_Cull", 0f); DeckHardwareStyler.Style(_cordMat, DeckHardwareStyler.Part.Rope);

            _root = new GameObject("TrampolineLacing").transform; _root.SetParent(runner.transform, false);
            Add("rail_grommets_fitting", _rings, _ringMat); Add("rail_lacing_rope", _cord, _cordMat);
            _builtFor = boat.Id;
        }

        void LateUpdate()
        {
            if (_root == null || runner == null || runner.Sim == null) return;
            runner.GetInterpolatedPose(out var pos, out var rot);
            _root.SetPositionAndRotation(pos, rot);
        }

        void Add(string name, Mesh m, Material mat)
        {
            var g = new GameObject(name); g.transform.SetParent(_root, false);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Vector3 U(float x, float y, float zWeb) => new Vector3(x, y, -zWeb);   // sim frame (+z starboard) to Unity

        // flat ring (washer), outer 16 mm, inner 9 mm, lying on the trampoline
        static void Ring(List<Vector3> v, List<int> t, List<Vector3> n, Vector3 c)
        {
            const int S = 10; const float ro = 0.016f, ri = 0.009f, h = 0.004f;
            int b = v.Count;
            for (int i = 0; i < S; i++)
            {
                float a = i / (float)S * Mathf.PI * 2f; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v.Add(c + d * ro + Vector3.up * h); n.Add(Vector3.up);
                v.Add(c + d * ri + Vector3.up * h); n.Add(Vector3.up);
                v.Add(c + d * ro); n.Add(d);
            }
            for (int i = 0; i < S; i++)
            {
                int j = (i + 1) % S;
                int ot = b + i * 3, it = ot + 1, os = ot + 2, otn = b + j * 3, itn = otn + 1, osn = otn + 2;
                t.Add(ot); t.Add(otn); t.Add(it); t.Add(it); t.Add(otn); t.Add(itn);   // top face
                t.Add(os); t.Add(osn); t.Add(ot); t.Add(ot); t.Add(osn); t.Add(otn);   // outer wall
            }
        }

        // flat ribbon (a 7 mm cord seen from above) between two points
        static void Ribbon(List<Vector3> v, List<int> t, List<Vector3> n, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a; if (d.sqrMagnitude < 1e-8f) return;
            Vector3 side = Vector3.Cross(d.normalized, Vector3.up).normalized * 0.0035f;
            int i = v.Count;
            v.Add(a - side); v.Add(a + side); v.Add(b - side); v.Add(b + side);
            for (int k = 0; k < 4; k++) n.Add(Vector3.up);
            t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i + 1); t.Add(i + 2); t.Add(i + 3);
        }

        static Mesh Build(string name, List<Vector3> v, List<int> t, List<Vector3> n)
        {
            var m = new Mesh { name = name }; m.indexFormat = v.Count > 60000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(t, 0);
            var uv = new Vector2[v.Count]; for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(v[i].x, v[i].z); m.SetUVs(0, uv);
            m.RecalculateBounds(); m.UploadMeshData(true); return m;
        }
    }
}
