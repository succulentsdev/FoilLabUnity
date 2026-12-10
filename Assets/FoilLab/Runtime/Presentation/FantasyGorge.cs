// FantasyGorge.cs — src/maps/fantasy/gorge.js for Unity: the Dreaming River's gorges. Only some biomes are gorges (the Mirage hero gorge, the Trench abyss, the Antarctic ice walls): basalt
// walls 90-420 m tall follow the river on both sides, stepping down with its rapids and falls, with mossy benches and conifers on the ledges and rims, ribbon waterfalls off the rim, and
// side-canyon notches where the wall drops low. Built per reach in absolute coordinates (same recipe and seeds as the web), Unity-frame meshes: walls (uv.x = the wall fraction aH), a merged
// forest, the waterfalls. FoilLab/FantasyGorge and FoilLab/FantasyFall draw them; FantasyMapViewSetpieces carries them with the reach and lifts them with the world.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class FantasyGorge
    {
        public sealed class Envelope { public float w0, w1, h0, h1; public string style; public bool trees; public int falls; }
        public static readonly Dictionary<string, Envelope> Envelopes = new Dictionary<string, Envelope>
        {
            ["chromatic-mirage"] = new Envelope { w0 = 95, w1 = 140, h0 = 260, h1 = 420, style = "hero", trees = true, falls = 2 },
            ["bioluminescent-trench"] = new Envelope { w0 = 100, w1 = 140, h0 = 200, h1 = 330, style = "abyss", trees = false, falls = 0 },
            ["antarctic-labyrinth"] = new Envelope { w0 = 115, w1 = 165, h0 = 90, h1 = 170, style = "ice", trees = false, falls = 0 },
        };
        public sealed class Result { public Mesh walls, falls, trees; public string style; }

        const double STEP = 6, TAU = Math.PI * 2;
        // cross-section (outward offset from the wall foot in m, fraction of the wall height): talus, cliff, bench, upper cliff, rim, back slope
        static readonly double[,] Profile = { { -6, -0.04 }, { 0, 0.0 }, { 5, 0.34 }, { 9, 0.42 }, { 26, 0.47 }, { 33, 0.96 }, { 42, 1.0 }, { 140, 1.06 } };

        // core.js value noise (JS side: wind fields, layouts)
        static double H2(int x, int z) { unchecked { int n = x * 374761393 + z * 668265263; n = (n ^ (int)((uint)n >> 13)) * 1274126177; return (uint)(n ^ (int)((uint)n >> 16)) / 4294967296.0; } }
        static double Noise2(double x, double z)
        {
            int ix = (int)Math.Floor(x), iz = (int)Math.Floor(z); double fx = x - ix, fz = z - iz, ux = fx * fx * (3 - 2 * fx), uz = fz * fz * (3 - 2 * fz);
            double a = H2(ix, iz), b = H2(ix + 1, iz), c = H2(ix, iz + 1), d = H2(ix + 1, iz + 1);
            return (a + (b - a) * ux) + ((c + (d - c) * ux) - (a + (b - a) * ux)) * uz;
        }
        public static double Fbm2(double x, double z, int oct = 4) { double s = 0, a = 0.5, f = 1, n = 0; for (int i = 0; i < oct; i++) { s += a * Noise2(x * f, z * f); n += a; a *= 0.5; f *= 2.03; } return s / n; }

        public static double GorgeW(Envelope e, double x, int side) => e.w0 + (e.w1 - e.w0) * Fbm2(x * 0.004 + (side > 0 ? 3.1 : 8.7), side * 1.7, 3);
        public static double GorgeH(Envelope e, double x, int side)
        {
            double s = side > 0 ? 0 : 50, b = e.h0 + (e.h1 - e.h0) * Math.Pow(Fbm2(x * 0.0035 + s, 2.3 + s, 4), 1.4);
            double notch = Math.Pow(Math.Max(0, Math.Sin(x * TAU / 1270 + s * 0.37 + side)), 24);   // side canyons
            return Math.Max(18, b * (1 - 0.8 * notch));
        }
        // walls rise out of the water at a gorge's mouth and sink back into it at its exit (no hard ends)
        static double Ends(double x, int k)
        {
            double a = x - k * FantasyVoyage.Reach, b = (k + 1) * FantasyVoyage.Reach - x;
            return Math.Pow(Math.Min(1, Math.Max(0, a / 70)), 1.5) * Math.Pow(Math.Min(1, Math.Max(0, (b - 10) / 80)), 1.5);
        }

        static FGeo _tree;
        static FGeo TreeTemplate()   // a conifer: three stacked cones, base at y = 0, 1 m tall
        {
            if (_tree != null) return _tree;
            var parts = new List<FGeo>();
            foreach (var (r, h, y) in new[] { (0.42f, 0.55f, 0f), (0.32f, 0.45f, 0.28f), (0.2f, 0.38f, 0.55f) }) parts.Add(FGeom.Cylinder(0, r, h, 7).Translate(0, y + h / 2f, 0));
            return _tree = FGeom.Merge(parts);
        }

        /// <summary>The gorge for reach k, or null (an open biome: no walls).</summary>
        public static Result Build(int k, bool hi = true)
        {
            string id = FantasyVoyage.IdOf(k); if (!Envelopes.TryGetValue(id, out var env)) return null;
            double x0 = k * FantasyVoyage.Reach, x1 = (k + 1) * FantasyVoyage.Reach; int n = (int)Math.Round((x1 - x0) / STEP) + 1, P = Profile.GetLength(0);
            var R = new FRng(9000 + k * 7919); var trees = new List<(double x, double y, double z, double s)>(); var walls = new FGeo(); var falls = new List<FGeo>();
            foreach (int side in new[] { -1, 1 })
            {
                int baseIdx = walls.P.Count;
                for (int i = 0; i < n; i++)
                {
                    double x = x0 + (x1 - x0) * i / (n - 1), zc = FantasyVoyage.RiverZ(x), m = FantasyVoyage.RiverSlope(x), nz = 1 / Math.Sqrt(1 + m * m);
                    double ox = -m * nz * side, oz = nz * side, w = GorgeW(env, x, side), h = GorgeH(env, x, side) * Ends(x, k), y0 = FantasyVoyage.PathY(x);   // the gorge floor: the path's water height
                    for (int j = 0; j < P; j++)
                    {
                        double d = Profile[j, 0], f = Profile[j, 1], jag = j > 1 && j < P - 1 ? (Fbm2(x * 0.06 + j * 3.1, side * 5 + j) - 0.5) * 6 : 0, r = w + d + jag, y = y0 + h * f;
                        walls.Add(new Vector3((float)(x + ox * r), (float)y, (float)(zc + oz * r)), new Vector2((float)f, 0));
                        if (env.trees && (hi || i % 2 == 0) && h > 40)
                        {
                            if ((j == 2 || j == 3 || j == 4) && j == 3 && R.Next() < 0.5) { double ra = R.Range(2, 16), rb = R.Range(2, 16); trees.Add((x + ox * (r + ra), y0 + h * Profile[4, 1] - 1, zc + oz * (r + rb), R.Range(14, 30))); }
                            if ((j == 6 || j == 7) && j == 7 && R.Next() < 0.9)
                                for (int t = 0; t < 2; t++) { double rr = w + 42 + R.Range(0, 90), jx = R.Range(-3, 3); trees.Add((x + ox * rr + jx, y0 + h * (1.0 + 0.06 * (rr - w - 42) / 98) - 1, zc + oz * rr, R.Range(18, 36))); }
                        }
                    }
                }
                for (int i = 0; i < n - 1; i++) for (int j = 0; j < P - 1; j++)
                {
                    int a = baseIdx + i * P + j, b = a + P;
                    if (side > 0) { walls.Tri(a, b, a + 1); walls.Tri(a + 1, b, b + 1); } else { walls.Tri(a, a + 1, b); walls.Tri(a + 1, b + 1, b); }
                }
                // ribbon waterfalls off the rim (one or two a side per reach, where the wall is tall)
                int nf = hi ? env.falls : Math.Min(1, env.falls);
                for (int f = 0; f < nf; f++)
                {
                    double x = x0 + (f + 0.3 + 0.4 * R.Next()) * (x1 - x0) / nf, h = GorgeH(env, x, side) * Ends(x, k);
                    if (h < 160) continue;
                    double zc = FantasyVoyage.RiverZ(x), m = FantasyVoyage.RiverSlope(x), nz = 1 / Math.Sqrt(1 + m * m), ox = -m * nz * side, oz = nz * side, w = GorgeW(env, x, side), y0 = FantasyVoyage.PathY(x);
                    double top = y0 + h * 0.97, wd = R.Range(6, 14), hh = top - y0 + 4;
                    var fg = FGeom.Plane((float)wd, (float)hh).Translate(0, (float)(hh / 2 - 4), 0);
                    var two = FGeom.Merge(new[] { fg, FGeom.Plane((float)wd, (float)hh).Translate(0, (float)(hh / 2 - 4), 0).RotY(Mathf.PI) });   // visible from both sides
                    two.RotY((float)Math.Atan2(ox, oz)).Translate((float)(x + ox * (w + 2)), (float)y0, (float)(zc + oz * (w + 2))); falls.Add(two);
                }
            }
            var res = new Result { style = env.style, walls = FGeo.ToMesh(new List<FGeo> { walls }, $"gorge.wall.{k}") };
            // uv.x of a wall vertex is its height fraction aH (ToMesh keeps uv as given)
            if (falls.Count > 0)
            {   // uv: a plane's own (0..1 across, 0..1 up); the doubled back face keeps it
                var m = FGeo.ToMesh(falls, $"gorge.falls.{k}"); res.falls = m;
            }
            if (trees.Count > 0)
            {
                var tmpl = TreeTemplate(); var all = new FGeo { Flat = true };
                foreach (var (x, y, z, s) in trees)
                {
                    float ang = (float)(R.Next() * TAU), c = Mathf.Cos(ang), sn = Mathf.Sin(ang), sx = (float)(s * 0.55), sy = (float)s; int b = all.P.Count;
                    foreach (var p in tmpl.P) { float px = p.x * sx, py = p.y * sy, pz = p.z * sx; all.P.Add(new Vector3(px * c + pz * sn + (float)x, py + (float)y, -px * sn + pz * c + (float)z)); all.UV.Add(Vector2.zero); }
                    foreach (int i in tmpl.I) all.I.Add(b + i);
                }
                res.trees = FGeo.ToMesh(new List<FGeo> { all }, $"gorge.trees.{k}");
            }
            return res;
        }
    }
}
