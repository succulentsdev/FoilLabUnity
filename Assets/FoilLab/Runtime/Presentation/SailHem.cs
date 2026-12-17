// SailHem.cs — the rolled, doubled edge of a fabric sail (luff rope, leech and foot tabling) as a thin tube that follows the cloth's
// boundary each frame, so a sail seen edge-on has a real edge instead of a line one pixel wide. The boundary is found from the cloth
// mesh itself (edges used by one triangle, vertices welded by position), so it works for the baked mains (ClassSailCloth) and the
// procedural jib (ClassJib) alike. u = chord fraction from the luff picks the heavier luff radius.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    internal sealed class SailHem
    {
        const int Sides = 6;
        readonly int[] _loop; readonly float[] _radius;
        readonly Vector3[] _v, _n; readonly Mesh _mesh; readonly GameObject _go; readonly Material _mat;

        /// <summary>Null when the mesh has no single clean boundary loop.</summary>
        public static SailHem Create(Transform parent, Vector3[] verts, int[] tris, Vector2[] uv, Material cloth, float luffRadius, float edgeRadius, int layer)
        {
            var loop = Boundary(verts, tris);
            if (loop == null || loop.Length < 8 || cloth == null) return null;
            return new SailHem(parent, loop, uv, cloth, luffRadius, edgeRadius, layer);
        }

        SailHem(Transform parent, int[] loop, Vector2[] uv, Material cloth, float luffRadius, float edgeRadius, int layer)
        {
            _loop = loop; int n = loop.Length;
            _radius = new float[n];
            for (int k = 0; k < n; k++) _radius[k] = uv != null && uv.Length > loop[k] && uv[loop[k]].x < 0.02f ? luffRadius : edgeRadius;
            _v = new Vector3[n * Sides]; _n = new Vector3[n * Sides];
            var tris = new int[n * Sides * 6]; int t = 0;
            for (int k = 0; k < n; k++)
            {
                int k1 = (k + 1) % n;
                for (int s = 0; s < Sides; s++)
                {
                    int s1 = (s + 1) % Sides, a = k * Sides + s, b = k * Sides + s1, c = k1 * Sides + s, d = k1 * Sides + s1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b; tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            }
            _mesh = new Mesh { name = "sailHem" }; _mesh.MarkDynamic(); _mesh.vertices = _v; _mesh.triangles = tris;
            // plain doubled cloth: the sail's own fabric without its painted map, window or battens, drawn from both sides (the loop's winding is not known)
            _mat = new Material(cloth) { name = "sail hem" };
            _mat.SetTexture("_BaseMap", null); _mat.SetVector("_BaseMap_ST", new Vector4(1f, 1f, 0f, 0f));
            _mat.SetColor("_BaseColor", new Color(0.86f, 0.85f, 0.81f, 1f));
            _mat.SetVector("_SailWindow", Vector4.zero); _mat.SetVector("_ClothB", new Vector4(0f, 0f, 0f, 0f));
            var cl = _mat.GetVector("_Cloth"); cl.w = 0f; _mat.SetVector("_Cloth", cl);   // a rolled hem passes no light
            _mat.SetFloat("_Cull", 0f);
            _go = new GameObject("sailHem"); _go.transform.SetParent(parent, false); _go.layer = layer;
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = _go.AddComponent<MeshRenderer>(); r.sharedMaterial = _mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public Transform Transform => _go.transform;
        public void SetActive(bool on) { if (_go.activeSelf != on) _go.SetActive(on); }

        /// <summary>Follow the cloth: its vertices and normals this frame, in the cloth mesh's own space.</summary>
        public void Update(Vector3[] verts, IList<Vector3> normals, Bounds bounds)
        {
            int n = _loop.Length;
            for (int k = 0; k < n; k++)
            {
                Vector3 p = verts[_loop[k]], prev = verts[_loop[(k + n - 1) % n]], next = verts[_loop[(k + 1) % n]];
                Vector3 tan = next - prev; if (tan.sqrMagnitude < 1e-10f) tan = Vector3.up; tan.Normalize();
                Vector3 nor = normals != null && normals.Count > _loop[k] ? normals[_loop[k]] : Vector3.forward;
                nor -= Vector3.Dot(nor, tan) * tan; if (nor.sqrMagnitude < 1e-8f) nor = Vector3.Cross(tan, Vector3.right); nor.Normalize();
                Vector3 bin = Vector3.Cross(tan, nor); float r = _radius[k];
                for (int s = 0; s < Sides; s++)
                {
                    float a = s * (Mathf.PI * 2f / Sides); Vector3 d = Mathf.Cos(a) * nor + Mathf.Sin(a) * bin;
                    _v[k * Sides + s] = p + d * r; _n[k * Sides + s] = d;
                }
            }
            _mesh.vertices = _v; _mesh.normals = _n; _mesh.bounds = bounds;
        }

        public Renderer Renderer => _go.GetComponent<MeshRenderer>();

        /// <summary>A hem for a sail the shader moves (FoilLabSailLoad.hlsl, mode 3): built once round the cloth at rest, each tube vertex
        /// carrying its cloth vertex's uv and the sail's own normal there (UV1), so the shader moves it exactly as it moves the cloth.</summary>
        public void BakeOnMesh(Vector3[] verts, IList<Vector3> normals, Vector2[] uv, float sailNormalSign, Bounds bounds)
        {
            Update(verts, normals, bounds);
            int n = _loop.Length; var uvs = new List<Vector2>(n * Sides); var aux = new List<Vector4>(n * Sides);
            for (int k = 0; k < n; k++)
            {
                Vector3 sn = normals != null && normals.Count > _loop[k] ? normals[_loop[k]] * sailNormalSign : Vector3.forward;
                for (int s = 0; s < Sides; s++) { uvs.Add(uv[_loop[k]]); aux.Add(new Vector4(sn.x, sn.y, sn.z, 0f)); }
            }
            _mesh.SetUVs(0, uvs); _mesh.SetUVs(1, aux);
        }

        /// <summary>A hem for a control-grid sail (mode 4): the shader finds the cloth's edge from the uv and builds the tube round it from
        /// UV1 = (offset along the sail normal, offset across it, the edge's direction in uv).</summary>
        public void BakeOnGrid(Vector2[] uv, Bounds bounds)
        {
            int n = _loop.Length; var uvs = new List<Vector2>(n * Sides); var aux = new List<Vector4>(n * Sides);
            for (int k = 0; k < n; k++)
            {
                Vector2 p = uv[_loop[k]], dir = uv[_loop[(k + 1) % n]] - uv[_loop[(k + n - 1) % n]];
                dir = dir.sqrMagnitude > 1e-12f ? dir.normalized : Vector2.up; float r = _radius[k];
                for (int s = 0; s < Sides; s++)
                {
                    float a = s * (Mathf.PI * 2f / Sides);
                    _v[k * Sides + s] = new Vector3(p.x, p.y, 0f); _n[k * Sides + s] = Vector3.forward;
                    uvs.Add(p); aux.Add(new Vector4(Mathf.Cos(a) * r, Mathf.Sin(a) * r, dir.x, dir.y));
                }
            }
            _mesh.vertices = _v; _mesh.normals = _n; _mesh.SetUVs(0, uvs); _mesh.SetUVs(1, aux); _mesh.bounds = bounds;
        }

        public void Dispose()
        {
            if (_mesh != null) Object.Destroy(_mesh); if (_mat != null) Object.Destroy(_mat); if (_go != null) Object.Destroy(_go);
        }

        /// <summary>The cloth's outline as one ordered loop of vertex indices: edges that belong to one triangle only, after welding
        /// vertices that share a position (a baked sail may split its vertices along seams). Null if that is not a single loop.</summary>
        static int[] Boundary(Vector3[] verts, int[] tris)
        {
            var weld = new Dictionary<Vector3Int, int>(); var id = new int[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var key = new Vector3Int(Mathf.RoundToInt(verts[i].x * 2000f), Mathf.RoundToInt(verts[i].y * 2000f), Mathf.RoundToInt(verts[i].z * 2000f));
                if (!weld.TryGetValue(key, out int w)) { w = i; weld[key] = w; }
                id[i] = w;
            }
            var count = new Dictionary<long, int>();
            for (int t = 0; t + 2 < tris.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = id[tris[t + e]], b = id[tris[t + (e + 1) % 3]]; if (a == b) continue;
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    count[key] = count.TryGetValue(key, out int c) ? c + 1 : 1;
                }
            var next = new Dictionary<int, List<int>>();
            foreach (var kv in count)
            {
                if (kv.Value != 1) continue;
                int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffff);
                if (!next.TryGetValue(a, out var la)) next[a] = la = new List<int>(); la.Add(b);
                if (!next.TryGetValue(b, out var lb)) next[b] = lb = new List<int>(); lb.Add(a);
            }
            if (next.Count < 8) return null;
            int start = -1; foreach (var k in next.Keys) { start = k; break; }
            var loop = new List<int> { start }; int prev = -1, cur = start;
            for (int guard = 0; guard < next.Count + 2; guard++)
            {
                var nb = next[cur]; int nx = nb[0] != prev ? nb[0] : nb.Count > 1 ? nb[1] : -1;
                if (nx < 0 || nx == start) break;
                loop.Add(nx); prev = cur; cur = nx;
            }
            return loop.Count >= next.Count * 0.8f ? loop.ToArray() : null;
        }
    }
}
