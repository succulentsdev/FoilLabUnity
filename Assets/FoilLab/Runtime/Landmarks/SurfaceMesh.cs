// SurfaceMesh.cs — merged, UV-mapped quads for the library's tiling surfaces (dock_planks on docks, shore_riprap on the seawall foot).
// Built in the web frame like MeshKit (x, y up, z mirrored to Unity on ToMesh); one mesh per surface material, drawn with the library's
// shared HDRP Lit material (never cloned). u runs along the quad's own direction, v across it, one tile per `tile` metres; tangents follow u.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class SurfaceMesh
    {
        readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>(); readonly List<Vector2> _uv = new List<Vector2>();
        readonly List<Vector4> _t = new List<Vector4>(); readonly List<int> _i = new List<int>();
        readonly float _tile;
        public int Quads { get; private set; }
        public SurfaceMesh(float tile) { _tile = Mathf.Max(0.1f, tile); }
        public bool Empty => _i.Count == 0;

        /// <summary>The library surface's material and its tile size, or null (callers keep their vertex-colour fallback).</summary>
        public static SurfaceMesh For(string id, string venue, out Material mat)
        {
            mat = null;
            var lib = PropInstancer.Ready?.Library; var s = lib?.FindSurface(id);
            if (s == null || s.Material == null || (s.Venues != null && s.Venues.Length > 0 && System.Array.IndexOf(s.Venues, venue) < 0)) return null;
            mat = s.Material; return new SurfaceMesh(s.TileMetres > 0 ? s.TileMetres : 2f);
        }

        /// <summary>A quad a-b-c-d (web frame, wound so that it faces up); uAxis is the web-plane direction the texture's u follows.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uAxis)
        {
            var n = Vector3.Cross(b - a, c - a); if (n.sqrMagnitude < 1e-10f) n = Vector3.Cross(c - a, d - a); if (n.sqrMagnitude < 1e-10f) return;
            n.Normalize(); if (n.y < 0) { n = -n; var t0 = b; b = d; d = t0; }
            uAxis = uAxis.sqrMagnitude > 1e-8f ? uAxis.normalized : Vector2.right; var vAxis = new Vector2(-uAxis.y, uAxis.x);
            int i0 = _v.Count;
            foreach (var p in new[] { a, b, c, d })
            {
                _v.Add(new Vector3(p.x, p.y, -p.z)); _n.Add(new Vector3(n.x, n.y, -n.z));
                _uv.Add(new Vector2(Vector2.Dot(new Vector2(p.x, p.z), uAxis), Vector2.Dot(new Vector2(p.x, p.z), vAxis)) / _tile);
                var tu = new Vector3(uAxis.x, 0, -uAxis.y);   // u axis in Unity space (z mirrored)
                _t.Add(new Vector4(tu.x, tu.y, tu.z, -1f));
            }
            // winding: web-frame (a, b, c) faces up; the z mirror flips it, so emit reversed
            _i.Add(i0); _i.Add(i0 + 2); _i.Add(i0 + 1); _i.Add(i0); _i.Add(i0 + 3); _i.Add(i0 + 2);
            Quads++;
        }

        /// <summary>A flat deck panel: centre, yaw (from +x toward +z), half extents along / across, at height y.</summary>
        public void Deck(Vector2 c, float yaw, float halfAlong, float halfAcross, float y)
        {
            var u = new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw)); var v = new Vector2(-u.y, u.x);
            Vector3 P(float s, float t) { var p = c + u * s + v * t; return new Vector3(p.x, y, p.y); }
            Quad(P(-halfAlong, -halfAcross), P(halfAlong, -halfAcross), P(halfAlong, halfAcross), P(-halfAlong, halfAcross), u);
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(_v); m.SetNormals(_n); m.SetUVs(0, _uv); m.SetTangents(_t); m.SetTriangles(_i, 0); m.RecalculateBounds();
            return m;
        }
    }
}
