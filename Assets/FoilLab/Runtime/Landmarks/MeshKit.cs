// MeshKit.cs — merged vertex-coloured boxes for hand-built props. Authored in the web frame (x east, y up, z south, right-handed);
// output is Unity world (z mirrored, winding flipped to match). 24 verts per box, flat normals via RecalculateNormals on split verts.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class MeshKit
    {
        readonly List<Vector3> _v = new List<Vector3>(); readonly List<Color> _c = new List<Color>(); readonly List<int> _i = new List<int>();
        public int Boxes { get; private set; }
        /// <summary>Vertices so far: the range a primitive added is [count before, count after).</summary>
        public int Verts => _v.Count;
        Vector2 _o; float _cs = 1, _sn;

        /// <summary>Everything added after this is rotated by yaw about y (from +x toward +z) and moved to origin (web x, z): author in a local frame.</summary>
        public void SetFrame(Vector2 origin, float yaw) { _o = origin; _cs = Mathf.Cos(yaw); _sn = Mathf.Sin(yaw); }
        /// <summary>The web-frame position of a local (x, z).</summary>
        public Vector2 ToWeb(float x, float z) => new Vector2(x * _cs - z * _sn + _o.x, x * _sn + z * _cs + _o.y);
        Vector3 R(Vector3 v) => new Vector3(v.x * _cs - v.z * _sn, v.y, v.x * _sn + v.z * _cs);

        /// <summary>Box centred at c (web frame), orthonormal right-handed axes ex, ey, ez (ex x ey = ez), half extents h along them.</summary>
        public void Box(Vector3 c, Vector3 ex, Vector3 ey, Vector3 ez, Vector3 h, Color color)
        {
            c = R(c) + new Vector3(_o.x, 0, _o.y);
            Vector3[] ax = { R(ex) * h.x, R(ey) * h.y, R(ez) * h.z };
            for (int axis = 0; axis < 3; axis++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var n = ax[axis] * sign; var a = ax[(axis + 1) % 3]; var b = ax[(axis + 2) % 3];
                    if (sign < 0) { var t = a; a = b; b = t; }                       // keeps a x b along the outward normal
                    int i0 = _v.Count;
                    _v.Add(M(c + n - a - b)); _v.Add(M(c + n + a - b)); _v.Add(M(c + n + a + b)); _v.Add(M(c + n - a + b));
                    for (int k = 0; k < 4; k++) _c.Add(color);
                    _i.Add(i0); _i.Add(i0 + 2); _i.Add(i0 + 1); _i.Add(i0); _i.Add(i0 + 3); _i.Add(i0 + 2);
                }
            Boxes++;
        }

        /// <summary>Box yawed about y (angle in the x-z plane, from +x toward +z), the pier's frame.</summary>
        public void BoxYaw(Vector3 c, float yaw, Vector3 half, Color color)
        {
            float cs = Mathf.Cos(yaw), sn = Mathf.Sin(yaw);
            Box(c, new Vector3(cs, 0, sn), Vector3.up, new Vector3(-sn, 0, cs), half, color);
        }

        /// <summary>Square-section beam of side 2*r from a to b (web frame).</summary>
        public void Beam(Vector3 a, Vector3 b, float r, Color color)
        {
            var d = b - a; float len = d.magnitude; if (len < 1e-4f) return;
            var ex = d / len; var up = Mathf.Abs(ex.y) > 0.95f ? Vector3.right : Vector3.up;
            var ez = Vector3.Cross(ex, up).normalized; var ey = Vector3.Cross(ez, ex);   // ex x ey = ez
            Box((a + b) * 0.5f, ex, ey, ez, new Vector3(len * 0.5f, r, r), color);
        }

        // A flat-shaded panel in the current local frame, wound counterclockwise in web space.
        public void Panel(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            int start = _v.Count;
            Vector3 origin = new Vector3(_o.x, 0, _o.y);
            _v.Add(M(origin + R(a)));
            _v.Add(M(origin + R(b)));
            _v.Add(M(origin + R(c)));
            _v.Add(M(origin + R(d)));
            for (int i = 0; i < 4; i++) _c.Add(color);
            _i.Add(start); _i.Add(start + 2); _i.Add(start + 1);
            _i.Add(start); _i.Add(start + 3); _i.Add(start + 2);
        }

        static Vector3 M(Vector3 p) => new Vector3(p.x, p.y, -p.z);   // web -> Unity

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(_v); m.SetColors(_c); m.SetTriangles(_i, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }
    /// <summary>Mesh read-back into shared lists and one-pass mesh creation for the venue bakes. mesh.vertices / .triangles / .colors hand back a fresh
    /// array per call (a San Diego load made ~2 GB of them), and SetVertices + SetNormals + SetColors re-lays the vertex buffer once per channel (CopyChannels).
    /// Main thread only: the lists are overwritten by the next read of the same kind, so use them before calling another reader.</summary>
    public static class MeshIo
    {
        static readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>(); static readonly List<Color> _c = new List<Color>(); static readonly List<int> _i = new List<int>();
        /// <summary>Scratch for a rebuilt index list (SetTriangles(list, 0) copies it).</summary>
        public static readonly List<int> Keep = new List<int>();
        public static List<Vector3> Verts(Mesh m) { m.GetVertices(_v); return _v; }
        public static List<Vector3> Normals(Mesh m) { m.GetNormals(_n); return _n; }
        public static List<Color> Colors(Mesh m) { m.GetColors(_c); return _c; }
        public static List<int> Tris(Mesh m) { m.GetTriangles(_i, 0); return _i; }

        // interleaved vertex streams in Unity's canonical attribute order (position, normal, colour, uv0): colour stays Float32 x4, as SetColors(Color) stores it
        public struct VtxC { public Vector3 P, N; public Color C; }
        public struct VtxCUv { public Vector3 P, N; public Color C; public Vector2 UV; }
        static VtxC[] _vc = new VtxC[0]; static VtxCUv[] _vcu = new VtxCUv[0]; static int[] _idx = new int[0]; static ushort[] _idx16 = new ushort[0];
        static readonly UnityEngine.Rendering.VertexAttributeDescriptor[] LayoutC =
        {
            new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.Position, UnityEngine.Rendering.VertexAttributeFormat.Float32, 3),
            new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.Normal, UnityEngine.Rendering.VertexAttributeFormat.Float32, 3),
            new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.Color, UnityEngine.Rendering.VertexAttributeFormat.Float32, 4),
        };
        static readonly UnityEngine.Rendering.VertexAttributeDescriptor[] LayoutCUv =
        {
            LayoutC[0], LayoutC[1], LayoutC[2],
            new UnityEngine.Rendering.VertexAttributeDescriptor(UnityEngine.Rendering.VertexAttribute.TexCoord0, UnityEngine.Rendering.VertexAttributeFormat.Float32, 2),
        };

        /// <summary>Scratch vertex array of at least n entries (position, normal, colour); fill it, then CreateC.</summary>
        public static VtxC[] ScratchC(int n) { if (_vc.Length < n) _vc = new VtxC[Mathf.Max(n, _vc.Length * 2)]; return _vc; }
        /// <summary>Scratch vertex array of at least n entries (position, normal, colour, uv0); fill it, then CreateCUv.</summary>
        public static VtxCUv[] ScratchCUv(int n) { if (_vcu.Length < n) _vcu = new VtxCUv[Mathf.Max(n, _vcu.Length * 2)]; return _vcu; }
        /// <summary>Scratch index array of at least n entries; fill it, then pass the count to CreateC / CreateCUv.</summary>
        public static int[] ScratchIdx(int n) { if (_idx.Length < n) _idx = new int[Mathf.Max(n, _idx.Length * 2)]; return _idx; }

        /// <summary>A mesh from the first nv scratch vertices and ni scratch indices (one triangle submesh), bounds recalculated.</summary>
        public static Mesh CreateC(string name, int nv, int ni, IndexFormat fmt)
        {
            var m = new Mesh { name = name, indexFormat = fmt };
            m.SetVertexBufferParams(nv, LayoutC); m.SetVertexBufferData(_vc, 0, 0, nv);
            SetIndices(m, ni, fmt); return m;
        }

        /// <summary>As CreateC with a uv0 channel.</summary>
        public static Mesh CreateCUv(string name, int nv, int ni, IndexFormat fmt)
        {
            var m = new Mesh { name = name, indexFormat = fmt };
            m.SetVertexBufferParams(nv, LayoutCUv); m.SetVertexBufferData(_vcu, 0, 0, nv);
            SetIndices(m, ni, fmt); return m;
        }

        static void SetIndices(Mesh m, int ni, IndexFormat fmt)
        {
            m.SetIndexBufferParams(ni, fmt);
            if (fmt == IndexFormat.UInt32) m.SetIndexBufferData(_idx, 0, 0, ni);
            else { if (_idx16.Length < ni) _idx16 = new ushort[Mathf.Max(ni, _idx16.Length * 2)]; for (int i = 0; i < ni; i++) _idx16[i] = (ushort)_idx[i]; m.SetIndexBufferData(_idx16, 0, 0, ni); }
            m.subMeshCount = 1; m.SetSubMesh(0, new SubMeshDescriptor(0, ni, MeshTopology.Triangles));
            m.RecalculateBounds();
        }

        /// <summary>A mesh from per-channel lists / arrays (vertices, normals, colours, indices, same counts), built in one pass.</summary>
        public static Mesh CreateC(string name, IList<Vector3> v, IList<Vector3> n, IList<Color> c, IList<int> idx, IndexFormat fmt = IndexFormat.UInt32)
        {
            int nv = v.Count, ni = idx.Count; var vs = ScratchC(nv); var ix = ScratchIdx(ni);
            for (int i = 0; i < nv; i++) { vs[i].P = v[i]; vs[i].N = n[i]; vs[i].C = c[i]; }
            for (int i = 0; i < ni; i++) ix[i] = idx[i];
            return CreateC(name, nv, ni, fmt);
        }
    }
}
