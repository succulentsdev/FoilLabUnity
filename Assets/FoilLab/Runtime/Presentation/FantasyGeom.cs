// FantasyGeom.cs — the geometry kit the Dreaming River's set pieces need (src/maps/fantasy/core.js jaggedColumn / facetedPrism / mergeGeoms / rng, organicGeometry.js,
// and the three.js primitives setpieces.js uses). Everything is built in the WEB frame (y up, z as the web has it); FGeo.ToMesh mirrors z for Unity and fixes the winding.
// Same recipes and seeds as the web, so a reach's rocks are where and what the web's are; the shapes are not bit-identical (three's Frenet tube, Extrude bevel and Lathe seam
// normals are approximated), and every closed solid is wound outward whatever its profile order (the web's island lathe is wound inside out; here it is not).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class FGeo
    {
        public readonly List<Vector3> P = new List<Vector3>();
        public readonly List<Vector2> UV = new List<Vector2>();
        public readonly List<int> I = new List<int>();
        public bool Flat;   // faceted normals (non-indexed in three); otherwise smooth

        public int Add(Vector3 p, Vector2 uv = default) { P.Add(p); UV.Add(uv); return P.Count - 1; }
        public void Tri(int a, int b, int c) { I.Add(a); I.Add(b); I.Add(c); }

        public FGeo Map(Func<Vector3, Vector3> f) { for (int i = 0; i < P.Count; i++) P[i] = f(P[i]); return this; }
        public FGeo Scale(float x, float y, float z) => Map(p => new Vector3(p.x * x, p.y * y, p.z * z));
        public FGeo Translate(float x, float y, float z) => Map(p => new Vector3(p.x + x, p.y + y, p.z + z));
        public FGeo RotX(float a) { float c = Mathf.Cos(a), s = Mathf.Sin(a); return Map(p => new Vector3(p.x, p.y * c - p.z * s, p.y * s + p.z * c)); }
        public FGeo RotY(float a) { float c = Mathf.Cos(a), s = Mathf.Sin(a); return Map(p => new Vector3(p.x * c + p.z * s, p.y, -p.x * s + p.z * c)); }
        public FGeo RotZ(float a) { float c = Mathf.Cos(a), s = Mathf.Sin(a); return Map(p => new Vector3(p.x * c - p.y * s, p.x * s + p.y * c, p.z)); }

        /// <summary>three's Euler rotation: order "XYZ" (R = Rx·Ry·Rz) or "YXZ" (R = Ry·Rx·Rz); the rightmost applies first.</summary>
        public FGeo Euler(float rx, float ry, float rz, string order = "XYZ")
        {
            RotZ(rz);
            if (order == "YXZ") { RotX(rx); RotY(ry); } else { RotY(ry); RotX(rx); }
            return this;
        }

        /// <summary>Non-indexed copy of this geometry's triangles, marked flat.</summary>
        public FGeo ToFlat()
        {
            var g = new FGeo { Flat = true };
            for (int t = 0; t + 2 < I.Count; t += 3)
                for (int k = 0; k < 3; k++) { int v = I[t + k]; g.P.Add(P[v]); g.UV.Add(v < UV.Count ? UV[v] : Vector2.zero); g.I.Add(g.P.Count - 1); }
            return g;
        }

        /// <summary>Smooth normals welded by position (so a lathe's seam and a cylinder's rim shade without cracks).</summary>
        public Vector3[] SmoothNormals()
        {
            var acc = new Dictionary<Vector3Int, Vector3>(P.Count);
            Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
            for (int t = 0; t + 2 < I.Count; t += 3)
            {
                Vector3 a = P[I[t]], b = P[I[t + 1]], c = P[I[t + 2]], n = Vector3.Cross(b - a, c - a);
                for (int k = 0; k < 3; k++) { var key = Key(P[I[t + k]]); acc[key] = acc.TryGetValue(key, out var s) ? s + n : n; }
            }
            var r = new Vector3[P.Count];
            for (int i = 0; i < P.Count; i++) { var n = acc.TryGetValue(Key(P[i]), out var s) ? s : Vector3.up; r[i] = n.sqrMagnitude > 1e-20f ? n.normalized : Vector3.up; }
            return r;
        }

        public Vector3[] FaceNormals()   // per vertex of a flat (non-indexed) geometry
        {
            var r = new Vector3[P.Count];
            for (int t = 0; t + 2 < I.Count; t += 3)
            {
                var n = Vector3.Cross(P[I[t + 1]] - P[I[t]], P[I[t + 2]] - P[I[t]]); n = n.sqrMagnitude > 1e-20f ? n.normalized : Vector3.up;
                r[I[t]] = r[I[t + 1]] = r[I[t + 2]] = n;
            }
            return r;
        }

        /// <summary>Wind a closed (or nearly closed) solid outward: the signed volume must be positive.</summary>
        public FGeo Outward()
        {
            double v = 0;
            for (int t = 0; t + 2 < I.Count; t += 3) v += Vector3.Dot(P[I[t]], Vector3.Cross(P[I[t + 1]], P[I[t + 2]]));
            if (v < 0) for (int t = 0; t + 2 < I.Count; t += 3) { int s = I[t + 1]; I[t + 1] = I[t + 2]; I[t + 2] = s; }
            return this;
        }
        public FGeo Facet() => ToFlat();

        /// <summary>Merge into one Unity mesh (web z mirrored, winding swapped to keep the faces outward).</summary>
        public static Mesh ToMesh(List<FGeo> list, string name)
        {
            var pos = new List<Vector3>(); var nor = new List<Vector3>(); var uv = new List<Vector2>(); var idx = new List<int>();
            foreach (var g in list)
            {
                if (g == null || g.P.Count == 0) continue;
                var n = g.Flat ? g.FaceNormals() : g.SmoothNormals(); int o = pos.Count;
                for (int i = 0; i < g.P.Count; i++) { var p = g.P[i]; pos.Add(new Vector3(p.x, p.y, -p.z)); nor.Add(new Vector3(n[i].x, n[i].y, -n[i].z)); uv.Add(i < g.UV.Count ? g.UV[i] : Vector2.zero); }
                for (int t = 0; t + 2 < g.I.Count; t += 3) { idx.Add(o + g.I[t]); idx.Add(o + g.I[t + 2]); idx.Add(o + g.I[t + 1]); }
            }
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(pos); m.SetNormals(nor); m.SetUVs(0, uv); m.SetIndices(idx, MeshTopology.Triangles, 0);
            m.RecalculateBounds(); return m;
        }
    }

    /// <summary>mulberry32 (core.js rng): one seeded stream, the same numbers as the web's.</summary>
    public sealed class FRng
    {
        uint _a;
        public FRng(double seed) { _a = ToUInt32(seed); }
        public static uint ToUInt32(double d) => unchecked((uint)(long)Math.Truncate(d));
        public double Next()
        {
            unchecked
            {
                _a += 0x6d2b79f5u; uint t = (_a ^ (_a >> 15)) * (1u | _a);
                t = (t + (t ^ (t >> 7)) * (61u | t)) ^ t;
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
        public double Range(double lo, double hi) => lo + (hi - lo) * Next();
    }

    public static class FGeom
    {
        public const float TAU = Mathf.PI * 2f;
        public const float CorridorClearance = 14f;   // organicGeometry.js: m either side of the river's centre kept clear

        // ---- three.js primitives (web frame; same index order, so same winding) ----
        public static FGeo Lathe(IList<Vector2> pts, int segs)
        {
            var g = new FGeo(); int n = pts.Count;
            for (int i = 0; i <= segs; i++) { float phi = (float)i / segs * TAU, s = Mathf.Sin(phi), c = Mathf.Cos(phi); for (int j = 0; j < n; j++) g.Add(new Vector3(pts[j].x * s, pts[j].y, pts[j].x * c), new Vector2((float)i / segs, (float)j / (n - 1))); }
            for (int i = 0; i < segs; i++) for (int j = 0; j < n - 1; j++) { int a = j + i * n, b = a + n, c = a + n + 1, d = a + 1; g.Tri(a, b, d); g.Tri(c, d, b); }
            return g.Outward();
        }

        public static FGeo Cylinder(float rt, float rb, float h, int rs, int hs = 1)
        {
            var g = new FGeo(); var grid = new int[hs + 1][];
            for (int y = 0; y <= hs; y++)
            {
                float v = (float)y / hs, r = v * (rb - rt) + rt; grid[y] = new int[rs + 1];
                for (int x = 0; x <= rs; x++) { float u = (float)x / rs, th = u * TAU; grid[y][x] = g.Add(new Vector3(r * Mathf.Sin(th), -v * h + h / 2f, r * Mathf.Cos(th)), new Vector2(u, 1 - v)); }
            }
            for (int x = 0; x < rs; x++) for (int y = 0; y < hs; y++)
            {
                int a = grid[y][x], b = grid[y + 1][x], c = grid[y + 1][x + 1], d = grid[y][x + 1];
                if (rt > 0 || y != 0) g.Tri(a, b, d);
                if (rb > 0 || y != hs - 1) g.Tri(b, c, d);
            }
            foreach (bool top in new[] { true, false })
            {
                float r = top ? rt : rb; if (r <= 0) continue; float sign = top ? 1 : -1; int cs = g.P.Count;
                for (int x = 1; x <= rs; x++) g.Add(new Vector3(0, h / 2f * sign, 0), new Vector2(0.5f, 0.5f));
                int ce = g.P.Count;
                for (int x = 0; x <= rs; x++) { float u = (float)x / rs, th = u * TAU; g.Add(new Vector3(r * Mathf.Sin(th), h / 2f * sign, r * Mathf.Cos(th)), new Vector2(Mathf.Cos(th) * 0.5f + 0.5f, Mathf.Sin(th) * 0.5f * sign + 0.5f)); }
                for (int x = 1; x <= rs; x++) { int c = cs + x - 1, i = ce + x - 1; if (top) g.Tri(i, i + 1, c); else g.Tri(i + 1, i, c); }
            }
            return g;
        }

        public static FGeo Box(float w, float h, float d)
        {
            var g = new FGeo(); float x = w / 2f, y = h / 2f, z = d / 2f;
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 e) { int i = g.Add(a, new Vector2(0, 0)); g.Add(b, new Vector2(1, 0)); g.Add(c, new Vector2(1, 1)); g.Add(e, new Vector2(0, 1)); g.Tri(i, i + 1, i + 2); g.Tri(i, i + 2, i + 3); }
            Quad(new Vector3(x, -y, z), new Vector3(x, -y, -z), new Vector3(x, y, -z), new Vector3(x, y, z));      // +x
            Quad(new Vector3(-x, -y, -z), new Vector3(-x, -y, z), new Vector3(-x, y, z), new Vector3(-x, y, -z));   // -x
            Quad(new Vector3(-x, y, z), new Vector3(x, y, z), new Vector3(x, y, -z), new Vector3(-x, y, -z));      // +y
            Quad(new Vector3(-x, -y, -z), new Vector3(x, -y, -z), new Vector3(x, -y, z), new Vector3(-x, -y, z));   // -y
            Quad(new Vector3(-x, -y, z), new Vector3(x, -y, z), new Vector3(x, y, z), new Vector3(-x, y, z));      // +z
            Quad(new Vector3(x, -y, -z), new Vector3(-x, -y, -z), new Vector3(-x, y, -z), new Vector3(x, y, -z));   // -z
            return g.ToFlat().Outward();
        }

        public static FGeo Sphere(float r, int ws, int hs)
        {
            var g = new FGeo(); var grid = new int[hs + 1][];
            for (int iy = 0; iy <= hs; iy++)
            {
                float v = (float)iy / hs; grid[iy] = new int[ws + 1];
                for (int ix = 0; ix <= ws; ix++) { float u = (float)ix / ws, th = v * Mathf.PI, ph = u * TAU; grid[iy][ix] = g.Add(new Vector3(-r * Mathf.Cos(ph) * Mathf.Sin(th), r * Mathf.Cos(th), r * Mathf.Sin(ph) * Mathf.Sin(th)), new Vector2(u, 1 - v)); }
            }
            for (int iy = 0; iy < hs; iy++) for (int ix = 0; ix < ws; ix++)
            {
                int a = grid[iy][ix + 1], b = grid[iy][ix], c = grid[iy + 1][ix], d = grid[iy + 1][ix + 1];
                if (iy != 0) g.Tri(a, b, d);
                if (iy != hs - 1) g.Tri(b, c, d);
            }
            return g;
        }

        public static FGeo Torus(float radius, float tube, int rs, int ts, float arc = TAU)
        {
            var g = new FGeo();
            for (int j = 0; j <= rs; j++) for (int i = 0; i <= ts; i++)
            {
                float u = (float)i / ts * arc, v = (float)j / rs * TAU;
                g.Add(new Vector3((radius + tube * Mathf.Cos(v)) * Mathf.Cos(u), (radius + tube * Mathf.Cos(v)) * Mathf.Sin(u), tube * Mathf.Sin(v)), new Vector2((float)i / ts, (float)j / rs));
            }
            for (int j = 1; j <= rs; j++) for (int i = 1; i <= ts; i++)
            {
                int a = (ts + 1) * j + i - 1, b = (ts + 1) * (j - 1) + i - 1, c = (ts + 1) * (j - 1) + i, d = (ts + 1) * j + i;
                g.Tri(a, b, d); g.Tri(b, c, d);
            }
            return g.Outward();
        }

        public static FGeo TorusKnot(float radius = 34, float tube = 7, int tubular = 160, int radial = 14, int p = 2, int q = 5)
        {
            var g = new FGeo();
            Vector3 On(float u) { float cu = Mathf.Cos(u), su = Mathf.Sin(u), qp = (float)q / p * u, cs = Mathf.Cos(qp); return new Vector3(radius * (2 + cs) * 0.5f * cu, radius * (2 + cs) * su * 0.5f, radius * Mathf.Sin(qp) * 0.5f); }
            for (int i = 0; i <= tubular; i++)
            {
                float u = (float)i / tubular * p * TAU; Vector3 P1 = On(u), P2 = On(u + 0.01f), T = P2 - P1, N = P2 + P1, B = Vector3.Cross(T, N); N = Vector3.Cross(B, T); B.Normalize(); N.Normalize();
                for (int j = 0; j <= radial; j++) { float v = (float)j / radial * TAU, cx = -tube * Mathf.Cos(v), cy = tube * Mathf.Sin(v); g.Add(P1 + cx * N + cy * B, new Vector2((float)i / tubular, (float)j / radial)); }
            }
            for (int j = 1; j <= tubular; j++) for (int i = 1; i <= radial; i++)
            {
                int a = (radial + 1) * (j - 1) + i - 1, b = (radial + 1) * j + i - 1, c = (radial + 1) * j + i, d = (radial + 1) * (j - 1) + i;
                g.Tri(a, b, d); g.Tri(b, c, d);
            }
            return g.Outward();
        }

        public static FGeo Icosahedron(float r, int detail = 1)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            Vector3[] v = { new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0), new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t), new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1) };
            int[] f = { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
            var g = new FGeo { Flat = true }; int n = detail + 1;
            Vector3 Pt(Vector3 a, Vector3 b, Vector3 c, int i, int j) { var p = a + (b - a) * ((float)i / n) + (c - a) * ((float)j / n); return p.normalized * r; }
            for (int k = 0; k < f.Length; k += 3)
            {
                Vector3 a = v[f[k]], b = v[f[k + 1]], c = v[f[k + 2]];
                for (int i = 0; i < n; i++) for (int j = 0; j < n - i; j++)
                {
                    Vector3 p0 = Pt(a, b, c, i, j), p1 = Pt(a, b, c, i + 1, j), p2 = Pt(a, b, c, i, j + 1);
                    int o = g.Add(p0); g.Add(p1); g.Add(p2); g.Tri(o, o + 1, o + 2);
                    if (i + j < n - 1) { Vector3 p3 = Pt(a, b, c, i + 1, j + 1); int q = g.Add(p1); g.Add(p3); g.Add(p2); g.Tri(q, q + 1, q + 2); }
                }
            }
            return g.Outward();
        }

        public static FGeo Plane(float w, float h)   // PlaneGeometry(w, h, 1, 1): in XY, facing +z
        {
            var g = new FGeo();
            g.Add(new Vector3(-w / 2, h / 2, 0), new Vector2(0, 1)); g.Add(new Vector3(w / 2, h / 2, 0), new Vector2(1, 1)); g.Add(new Vector3(-w / 2, -h / 2, 0), new Vector2(0, 0)); g.Add(new Vector3(w / 2, -h / 2, 0), new Vector2(1, 0));
            g.Tri(0, 2, 1); g.Tri(2, 3, 1); return g;
        }

        // ---- core.js ----
        public static FGeo JaggedColumn(float height = 40, float radius = 6, float top = 0.3f, int sides = 9, int rings = 14, float jag = 0.25f, double seed = 1, float lean = 0)
        {
            var g = Cylinder(radius * top, radius, height, sides, rings).Translate(0, height / 2f, 0);
            var r = new FRng(seed); var off = new float[(rings + 1) * (sides + 1)];
            for (int i = 0; i < off.Length; i++) off[i] = 1 + ((float)r.Next() - 0.5f) * 2 * jag;
            for (int k = 0; k < g.P.Count; k++)
            {
                var p = g.P[k]; int ring = Mathf.RoundToInt(p.y / height * rings); float a = Mathf.Atan2(p.z, p.x);
                int side = ((Mathf.RoundToInt(a / TAU * sides) % sides) + sides) % sides;
                ring = Mathf.Clamp(ring, 0, rings); float f = off[ring * (sides + 1) + side] * (1 + 0.15f * Mathf.Sin(p.y * 0.35f + (float)seed));
                g.P[k] = new Vector3(p.x * f + lean * p.y * p.y / height, p.y, p.z * f);
            }
            return g;
        }

        public static FGeo FacetedPrism(float height = 30, float radius = 3, int sides = 6, float chamfer = 0.16f, float tip = 0.2f, float topBevel = 0, float skew = 0)
        {
            float d = Mathf.PI / sides * chamfer; var rings = new List<(float a, float r, float y)[]>();
            (float, float, float)[] Ring(float y, float r) { var o = new (float, float, float)[sides * 2]; for (int k = 0; k < sides; k++) { float a = (float)k / sides * TAU; o[k * 2] = (a - d, r, y); o[k * 2 + 1] = (a + d, r, y); } return o; }
            rings.Add(Ring(-2, radius * 0.94f));
            if (tip > 0) rings.Add(Ring(height * (1 - tip), radius));
            else { rings.Add(Ring(height - topBevel, radius)); if (topBevel > 0) rings.Add(Ring(height, radius - topBevel)); }
            var g = new FGeo { Flat = true }; int n = sides * 2;
            void Push((float a, float r, float y) v) => g.Add(new Vector3(Mathf.Cos(v.a) * v.r + skew * v.y, v.y, Mathf.Sin(v.a) * v.r), new Vector2(v.y, ((v.a / TAU) % 1f + 1f) % 1f));
            for (int j = 0; j < rings.Count - 1; j++)
            {
                var A = rings[j]; var B = rings[j + 1];
                for (int i = 0; i < n; i++) { int i2 = (i + 1) % n; Push(A[i]); Push(B[i2]); Push(B[i]); Push(A[i]); Push(A[i2]); Push(B[i2]); }
            }
            var topR = rings[rings.Count - 1]; var apex = (0f, 0f, height);
            for (int i = 0; i < n; i++) { int i2 = (i + 1) % n; Push(topR[i]); Push(apex); Push(topR[i2]); }
            for (int i = 0; i + 2 < g.P.Count; i += 3) g.Tri(i, i + 1, i + 2);
            return g.Outward();
        }

        public static FGeo Merge(IEnumerable<FGeo> list)
        {
            var o = new FGeo { Flat = true };
            foreach (var g in list) { var f = g.Flat ? g : g.ToFlat(); int b = o.P.Count; o.P.AddRange(f.P); o.UV.AddRange(f.UV); foreach (int i in f.I) o.I.Add(b + i); }
            return o;
        }

        // ---- organicGeometry.js ----
        static int ToInt32(double d) => unchecked((int)(long)d);
        static double Hash3(int x, int y, int z, int s)
        {
            unchecked
            {
                int h = ToInt32((double)x * 374761393 + (double)y * 668265263 + (double)z * 2147483647 + (double)s * 1442695041);
                h = (h ^ (int)((uint)h >> 13)) * 1274126177; h ^= (int)((uint)h >> 16);
                return (uint)h / 4294967295.0;
            }
        }
        static double VNoise(double x, double y, double z, int s)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z); double xf = x - xi, yf = y - yi, zf = z - zi;
            double u = xf * xf * (3 - 2 * xf), v = yf * yf * (3 - 2 * yf), w = zf * zf * (3 - 2 * zf);
            double L(double a, double b, double t) => a + (b - a) * t;
            double H(int i, int j, int k) => Hash3(xi + i, yi + j, zi + k, s);
            return L(L(L(H(0, 0, 0), H(1, 0, 0), u), L(H(0, 1, 0), H(1, 1, 0), u), v), L(L(H(0, 0, 1), H(1, 0, 1), u), L(H(0, 1, 1), H(1, 1, 1), u), v), w);
        }
        public static double Fbm3(double x, double y, double z, int s = 0, int oct = 4)
        {
            double a = 0.5, f = 1, t = 0, n = 0;
            for (int i = 0; i < oct; i++) { t += a * VNoise(x * f, y * f, z * f, s + i * 17); n += a; a *= 0.5; f *= 2.03; }
            return t / n;
        }

        // push vertices along their smooth normals by fbm noise, then crease (flat normals)
        static FGeo Sculpt(FGeo g, float amp, float freq, int seed, float? keepBase = null)
        {
            var nr = g.SmoothNormals();
            for (int i = 0; i < g.P.Count; i++)
            {
                var p = g.P[i]; float k = (float)((Fbm3(p.x * freq, p.y * freq, p.z * freq, seed) - 0.5) * 2 * amp);
                if (keepBase.HasValue && p.y <= keepBase.Value) k *= 0.3f;
                g.P[i] = p + nr[i] * k;
            }
            return g.ToFlat();
        }

        public static FGeo CraggySpire(float radius, float height, int seed = 1, int tiers = 3, int sides = 8, float sink = 0.08f)
        {
            int rows = tiers * 4 + 1; var pts = new List<Vector2>();
            for (int i = 0; i <= rows; i++)
            {
                float t = (float)i / rows; int tier = Mathf.Min(tiers - 1, Mathf.FloorToInt(t * tiers)); float f = t * tiers - tier;
                float taper = 1 - 0.62f * t, ledge = f < 0.18f ? 1 : 0.86f;
                pts.Add(new Vector2(Mathf.Max(0.06f, radius * taper * ledge * (1 - 0.07f * tier)), -height * sink + t * height * (1 + sink)));
            }
            pts.Add(new Vector2(0.001f, height * (1.02f + 0.04f * (seed % 3))));
            return Sculpt(Lathe(pts, sides), radius * 0.2f, 1.6f / radius, seed, 0f);
        }

        public static FGeo NaturalArch(float span, float height, float thickness, int seed = 1)
        {
            float half = Mathf.Max(span / 2f, CorridorClearance + thickness * 1.3f);
            var ctl = new List<Vector3>();
            for (int i = 0; i <= 24; i++) { float a = Mathf.PI * ((float)i / 24); ctl.Add(new Vector3(-Mathf.Cos(a) * half, Mathf.Sin(a) * height - thickness * 0.6f, 0)); }
            // Catmull-Rom through the control points, resampled by arc length (TubeGeometry uses getPointAt)
            Vector3 CR(int i, float t)
            {
                Vector3 p0 = ctl[Mathf.Clamp(i - 1, 0, ctl.Count - 1)], p1 = ctl[i], p2 = ctl[Mathf.Min(i + 1, ctl.Count - 1)], p3 = ctl[Mathf.Min(i + 2, ctl.Count - 1)];
                return 0.5f * (2 * p1 + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t);
            }
            var dense = new List<Vector3>(); for (int i = 0; i < ctl.Count - 1; i++) for (int s = 0; s < 12; s++) dense.Add(CR(i, s / 12f)); dense.Add(ctl[ctl.Count - 1]);
            var len = new float[dense.Count]; for (int i = 1; i < dense.Count; i++) len[i] = len[i - 1] + (dense[i] - dense[i - 1]).magnitude;
            const int ts = 48, rs = 9; var g = new FGeo(); var B = new Vector3(0, 0, 1); var centers = new Vector3[ts + 1];
            for (int i = 0; i <= ts; i++)
            {
                float target = len[len.Length - 1] * i / ts; int k = 1; while (k < len.Length - 1 && len[k] < target) k++;
                float f = (target - len[k - 1]) / Mathf.Max(1e-6f, len[k] - len[k - 1]); centers[i] = Vector3.Lerp(dense[k - 1], dense[k], f);
            }
            for (int i = 0; i <= ts; i++)
            {
                Vector3 T = (centers[Mathf.Min(i + 1, ts)] - centers[Mathf.Max(i - 1, 0)]).normalized, N = Vector3.Cross(B, T).normalized;
                float t = (float)i / ts, k2 = 1.35f - 0.55f * Mathf.Sin(Mathf.PI * t), rad = thickness * k2;   // thicker at the feet, thinner at the crown
                for (int j = 0; j <= rs; j++) { float v = (float)j / rs * TAU; g.Add(centers[i] + rad * (Mathf.Cos(v) * N + Mathf.Sin(v) * B), new Vector2(t, (float)j / rs)); }
            }
            for (int j = 1; j <= ts; j++) for (int i = 1; i <= rs; i++)
            {
                int a = (rs + 1) * (j - 1) + i - 1, b = (rs + 1) * j + i - 1, c = (rs + 1) * j + i, d = (rs + 1) * (j - 1) + i;
                g.Tri(a, b, d); g.Tri(b, c, d);
            }
            return Sculpt(g.Outward(), thickness * 0.42f, 1.2f / thickness, seed);
        }

        public static FGeo FloatingIsland(float radius, float depth, int seed = 1)
        {
            float[,] prof = { { 0.001f, 0.04f }, { 0.55f, 0.06f }, { 1, 0 }, { 0.97f, -0.1f }, { 0.84f, -0.16f }, { 0.8f, -0.3f }, { 0.62f, -0.38f }, { 0.56f, -0.54f }, { 0.36f, -0.64f }, { 0.3f, -0.8f }, { 0.12f, -0.92f }, { 0.001f, -1 } };
            var pts = new List<Vector2>(); for (int i = 0; i < prof.GetLength(0); i++) pts.Add(new Vector2(prof[i, 0] * radius, prof[i, 1] * depth));
            return Sculpt(Lathe(pts, 14), radius * 0.12f, 2.2f / radius, seed);
        }

        public static FGeo TabularIceberg(float width, float height, float depth, int seed = 1)
        {
            const int n = 10; float below = height * 0.35f, bt = height * 0.06f, bs = Mathf.Min(width, depth) * 0.04f;
            var fp = new Vector2[n];
            for (int i = 0; i < n; i++) { float a = (float)i / n * TAU, j = 0.82f + 0.3f * (float)Hash3(i, 3, 7, seed); fp[i] = new Vector2(Mathf.Cos(a) * width / 2 * j, Mathf.Sin(a) * depth / 2 * j); }
            // rings (y, outward offset): the cap is the footprint, the walls bulge by the bevel; 3 steps up the wall
            var lv = new List<(float y, float off)> { (-below - bt, 0), (-below, bs) };
            for (int s = 1; s <= 3; s++) lv.Add((-below + (height + below) * s / 3f, bs));
            lv.Add((height + bt, 0));
            var g = new FGeo();
            foreach (var (y, off) in lv) for (int i = 0; i < n; i++) { var p = fp[i]; float r = p.magnitude; var q = p + p / Mathf.Max(r, 1e-4f) * off; g.Add(new Vector3(q.x, y, -q.y), new Vector2(i / (float)n, y)); }
            for (int l = 0; l < lv.Count - 1; l++) for (int i = 0; i < n; i++) { int i2 = (i + 1) % n, a = l * n + i, b = l * n + i2, c = (l + 1) * n + i2, d = (l + 1) * n + i; g.Tri(a, b, c); g.Tri(a, c, d); }
            int bc = g.Add(new Vector3(0, lv[0].y, 0)), tc = g.Add(new Vector3(0, lv[lv.Count - 1].y, 0));
            for (int i = 0; i < n; i++) { int i2 = (i + 1) % n; g.Tri(bc, i2, i); g.Tri(tc, (lv.Count - 1) * n + i, (lv.Count - 1) * n + i2); }
            g.Outward();
            float slope = (float)(Hash3(1, 2, 3, seed) - 0.5) * 0.16f, mn = Mathf.Min(width, depth);
            for (int i = 0; i < g.P.Count; i++)
            {
                var p = g.P[i]; bool top = p.y > height * 0.98f;
                float s = (float)(Fbm3(Mathf.Atan2(p.z, p.x) * 3.2, p.y * 0.04, 0, seed) - 0.5) * mn * 0.12f, r = Mathf.Max(1e-4f, Mathf.Sqrt(p.x * p.x + p.z * p.z));
                g.P[i] = top ? new Vector3(p.x, p.y + p.x * slope + (float)(Fbm3(p.x * 0.05, 0, p.z * 0.05, seed) - 0.5) * height * 0.08f, p.z) : new Vector3(p.x + p.x / r * s, p.y, p.z + p.z / r * s);
            }
            return Sculpt(g, mn * 0.025f, 0.08f, seed);
        }

        public static FGeo FissureRing(float radius, int seed = 1)
        {
            var g = Torus(radius, Mathf.Max(0.3f, radius * 0.06f), 4, 28); g.RotX(Mathf.PI / 2f); g.Scale(1, 0.25f, 1);
            return Sculpt(g, radius * 0.16f, 1.4f / radius, seed);
        }
    }

}
