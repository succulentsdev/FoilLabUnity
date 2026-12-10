// FantasyWaterworks.cs — src/maps/fantasy/waterworks.js (and setpieces.js's Cloud Sea billow planes) for Unity: dresses the Dreaming River's elevation features so they read as water doing
// something. Sheets pour off the sides of a raised band (sky ramp, vent lift, cloud glide) or stand as glassy walls beside a sunken one (parted sea); spray rises wherever water falls (the foot
// of every curtain, every cascade step); the step between the two seas at the boundary is a vast curtain with a gap for the river. Built for the feature on the boundary into reach s, in absolute
// coordinates (FantasyMapViewSetpieces carries it with the reach and lifts it with the world). Meshes are in the Unity frame (z mirrored); FoilLab/FantasySheet, FantasySpray, FantasyBillow draw them.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public static class FantasyWaterworks
    {
        public sealed class Result { public Mesh sheets, curtain, spray; public float sheetFlow; }

        static (double, double) Edge(double x, double d)
        {
            double z = FantasyVoyage.RiverZ(x), m = FantasyVoyage.RiverSlope(x), l = Math.Sqrt(1 + m * m);
            return (x + (-m / l) * d, z + (1 / l) * d);
        }

        sealed class Strip
        {
            public readonly List<Vector3> P = new List<Vector3>(); public readonly List<Vector2> UV = new List<Vector2>(); public readonly List<int> I = new List<int>(); int _n;
            public void Pair(double x, double y0, double y1, double z, double u) { P.Add(new Vector3((float)x, (float)y0, (float)-z)); P.Add(new Vector3((float)x, (float)y1, (float)-z)); UV.Add(new Vector2((float)u, 0)); UV.Add(new Vector2((float)u, 1)); if (_n > 0) { int a = (_n - 1) * 2; I.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 }); } _n++; }
            public void Break() => _n = 0;   // a new strip (the other side of the river) starts here
            public Mesh ToMesh(string name)
            {
                if (P.Count == 0) return null;
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 }; m.SetVertices(P); m.SetUVs(0, UV); m.SetIndices(I, MeshTopology.Triangles, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
            }
        }

        /// <summary>The waterworks for the feature on the boundary into reach s, or null (no feature there, or the two seas are level).</summary>
        public static Result Build(int s, bool hi = true)
        {
            var f = FantasyVoyage.FeatureOf(s); double xs = s * FantasyVoyage.Reach, x0 = xs - f.before, x1 = xs + f.after;
            if (!(f.before + f.after > 0) || FantasyVoyage.Level(s) == FantasyVoyage.Level(s - 1)) return null;
            var R = new FRng(777 + s * 131); bool up = FantasyVoyage.Level(s) > FantasyVoyage.Level(s - 1);
            var spray = new List<(double x, double y, double z)>(); var res = new Result();
            bool wide = f.band > 60;   // the cascades: the whole gorge floor steps down; spray at each step, no side sheets
            if (!wide)
            {
                var sheets = new Strip();
                foreach (int side in new[] { -1, 1 })
                {
                    double run = 0; (double, double)? prev = null; sheets.Break();
                    for (double x = x0 - 10; x <= x1 + 10; x += hi ? 3 : 6)
                    {
                        double yb = FantasyVoyage.PathY(x), yo = FantasyVoyage.BaseY(x), d = f.band + (up ? 3 : 8);
                        var (ex, ez) = Edge(x, side * d);
                        if (prev.HasValue) run += Math.Sqrt((ex - prev.Value.Item1) * (ex - prev.Value.Item1) + (ez - prev.Value.Item2) * (ez - prev.Value.Item2)); prev = (ex, ez);
                        sheets.Pair(ex, yb, yo, ez, run);
                        if (Math.Abs(yb - yo) > 1.5 && R.Next() < (hi ? 0.5 : 0.25)) for (int i = 0; i < 3; i++) spray.Add((ex + R.Range(-2, 2), Math.Min(yb, yo), ez + R.Range(-2, 2)));
                    }
                }
                res.sheets = sheets.ToMesh($"ww.sheets.{s}");
                // water pours DOWN off a raised band (sky ramp, vent lift, glide); a sunken band's walls shimmer UP (parted sea)
                res.sheetFlow = up || FantasyVoyage.PathY(xs) > FantasyVoyage.BaseY(xs + 1) ? 1f : -1f;
                if (f.name == "parted sea") res.sheetFlow = -0.6f;
            }
            else
            {
                for (int i = 0; i < f.n; i++)
                {
                    double t = (i + 0.5 + f.pool * 0.25) / f.n, x = x0 + t * (x1 - x0) + 12;
                    for (int j = 0; j < (hi ? 90 : 40); j++) { var (ex, ez) = Edge(x + R.Range(-4, 6), R.Range(-40, 40)); spray.Add((ex, FantasyVoyage.PathY(x + 6), ez)); }
                }
            }
            // the open water steps between the two seas at the boundary: a vast waterfall curtain across the whole width, with a gap where the river's band runs through it
            {
                double lo = Math.Min(FantasyVoyage.Level(s - 1), FantasyVoyage.Level(s)), hiY = Math.Max(FantasyVoyage.Level(s - 1), FantasyVoyage.Level(s)), zc = FantasyVoyage.RiverZ(xs), gap = f.band + 10;
                var cur = new Strip();
                foreach (int side in new[] { -1, 1 })
                {
                    cur.Break();
                    for (double d = gap; d <= 520; d += hi ? 12 : 24)
                    {
                        double z = zc + side * d, xw = xs + 6 * Math.Sin(d * 0.05);   // a little ragged
                        cur.Pair(xw, lo - 1, hiY + 0.5, z, d);
                        if (R.Next() < (hi ? 0.6 : 0.3)) for (int i = 0; i < 2; i++) spray.Add((xw + R.Range(-3, 6), lo, z + R.Range(-5, 5)));
                    }
                }
                res.curtain = cur.ToMesh($"ww.curtain.{s}");
            }
            if (spray.Count > 0)
            {   // a quad per point: 4 vertices at the point, uv0 = corner, uv1 = aSeed (phase, spread x, spread z / lift, rate)
                var P = new List<Vector3>(); var C = new List<Vector2>(); var S = new List<Vector4>(); var I = new List<int>();
                foreach (var p in spray)
                {
                    var seed = new Vector4((float)R.Next(), (float)R.Next(), (float)R.Next(), (float)R.Range(0.25, 0.6)); int b = P.Count;
                    for (int c = 0; c < 4; c++) { P.Add(new Vector3((float)p.x, (float)p.y, (float)-p.z)); C.Add(new Vector2(c & 1, c >> 1)); S.Add(seed); }
                    I.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 });
                }
                var m = new Mesh { name = $"ww.spray.{s}", indexFormat = IndexFormat.UInt32 }; m.SetVertices(P); m.SetUVs(0, C); m.SetUVs(1, S); m.SetIndices(I, MeshTopology.Triangles, 0);
                m.bounds = new Bounds(new Vector3((float)xs, 0, 0), new Vector3(4000, 4000, 4000)); res.spray = m;   // the points move in the shader: never cull
            }
            return res;
        }

        /// <summary>Cloud Sea: two layered billow planes over the cloud surface (dy above the water, fbm scale, scroll speed, alpha), flat quads centred on the reach's middle.</summary>
        public static readonly (float dy, float sc, float sp, float al)[] Billows = { (1.6f, 0.012f, 0.6f, 0.55f), (4.2f, 0.007f, 0.35f, 0.4f) };
        public static Mesh BillowPlane(int k, float dy)
        {
            double mx = k * FantasyVoyage.Reach + FantasyVoyage.Reach / 2; float hx = (float)(FantasyVoyage.Reach + 120) / 2f, hz = 280f;
            float cx = (float)mx, cy = (float)FantasyVoyage.PathY(mx) + dy, cz = (float)-FantasyVoyage.RiverZ(mx);
            var m = new Mesh { name = $"ww.billow.{k}" };
            m.SetVertices(new[] { new Vector3(cx - hx, cy, cz - hz), new Vector3(cx + hx, cy, cz - hz), new Vector3(cx - hx, cy, cz + hz), new Vector3(cx + hx, cy, cz + hz) });
            m.SetIndices(new[] { 0, 2, 1, 1, 2, 3 }, MeshTopology.Triangles, 0); m.RecalculateBounds(); return m;
        }
    }
}
