// VenueBridges.cs — the venue harbours' bridges (VenueCatalog.VenueBridge), real lat / lon through GeoFrame, world m = real x 0.7:
//   Girder      a (curved) concrete box girder on column pairs, rising to the navigation span (Coronado Bridge: 61 m clearance, a sweeping curve)
//   Truss       BridgeMesh's through truss, navigation span centred (Auckland Harbour Bridge)
//   Suspension  SuspensionMesh's two towers + girder approach viaducts out to each shore (Claiborne Pell Newport Bridge)
// Layout() is the one place piers are placed: Build() draws them and Piers() hands the same circles to VenueCatalog.Hazards, so the
// route tests check the pilings that are drawn. Visual only (the sim reads no colliders); the routes keep clear of every pier on water.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class VenueBridges
    {
        const float S = (float)TerrainQueries.S, Overrun = 150f * S, MaxHalf = 2600f * S, Step = 5f * S, Thick = 3.2f * S;
        static readonly Color Concrete = new Color(0.40f, 0.39f, 0.37f, 1), DeckCol = new Color(0.30f, 0.30f, 0.31f, 1), Rail = new Color(0.55f, 0.55f, 0.53f, 1);

        sealed class Layout
        {
            public readonly List<Vector2> Pts = new List<Vector2>(); public readonly List<float> Ys = new List<float>();   // deck centreline (web) + deck top (world m)
            public readonly List<(Vector2 c, float r, float top, float s)> Piers = new List<(Vector2, float, float, float)>();   // s: signed arc length from the centre
            public Vector2 Centre, Axis; public float T0, T1; public int Ci;   // straight kinds: span ends along the axis
        }

        /// <summary>Pier and tower circles (web frame, world m), on land or water.</summary>
        public static List<(Vector2 c, float r)> Piers(TerrainQueries q, GeoFrame g, VenueBridge b)
        {
            var l = Plan(q, g, b); var o = new List<(Vector2, float)>();
            if (l != null) foreach (var p in l.Piers) o.Add((p.c, p.r));
            return o;
        }

        public static Mesh Build(TerrainQueries q, GeoFrame g, VenueBridge b)
        {
            var l = Plan(q, g, b); if (l == null) return null;
            if (b.Kind == VenueBridgeKind.Truss)
                return BridgeMesh.Build(q, l.Centre, l.Axis, l.T0, l.T1, Truss(b), 0f);
            var k = new MeshKit();
            if (b.Kind == VenueBridgeKind.Suspension)   // towers, main and side spans from SuspensionMesh; the approaches are girder
            {
                var sm = SuspensionMesh.Build(q, l.Centre, l.Axis, b.Suspension);
                Girder(k, q, l, b.Width * S * 0.5f);
                return Merge(sm, k.ToMesh("approaches"), b.Name);
            }
            Girder(k, q, l, b.Width * S * 0.5f);
            return k.ToMesh(b.Name);
        }

        static BridgeMesh.Spec Truss(VenueBridge b) => new BridgeMesh.Spec { DeckTop = b.Clearance * S + 1f, TrussH = 9f, Width = b.Width * S, MaxSpan = b.MaxSpan * S };

        static Layout Plan(TerrainQueries q, GeoFrame g, VenueBridge b)
        {
            var c = g.ToWeb(b.Lat, b.Lon); var axis = g.Dir(b.AxisDeg);
            var l = new Layout { Centre = c, Axis = axis };
            if (b.Kind == VenueBridgeKind.Truss)
            {
                var banks = BridgeMesh.Banks(q, c, axis); if (!banks.HasValue) return null;
                l.T0 = banks.Value.t0; l.T1 = banks.Value.t1;
                float r = b.Width * S * 0.45f;
                foreach (var t in BridgeMesh.PierTs(l.T0, l.T1, b.MaxSpan * S, 0f)) l.Piers.Add((c + axis * t, r, b.Clearance * S, t));
                return l;
            }
            // centreline: march from the navigation span both ways (the heading turns linearly through CurveDeg) to the shore + Overrun
            var fwd = March(q, g, c, b, +1); var back = March(q, g, c, b, -1);
            back.Reverse(); l.Pts.AddRange(back); l.Pts.Add(c); l.Pts.AddRange(fwd);
            int ci = back.Count; l.Ci = ci; float sBack = back.Count * Step, sFwd = fwd.Count * Step;
            float nav = b.NavSpan * S * 0.5f, top = b.Kind == VenueBridgeKind.Suspension ? b.Suspension.DeckTop : b.Clearance * S + Thick, low = 8f * S;
            float tower = b.Kind == VenueBridgeKind.Suspension ? b.Suspension.Main * 0.5f + b.Suspension.Side : 0f;
            for (int i = 0; i < l.Pts.Count; i++)
            {
                float s = (i - ci) * Step, a = Mathf.Abs(s), end = s < 0 ? sBack : sFwd;
                float u = Mathf.Clamp01((a - Mathf.Max(nav, tower)) / Mathf.Max(1f, end - Mathf.Max(nav, tower)));
                l.Ys.Add(Mathf.Lerp(top, low, u * u * (3 - 2 * u)));
            }
            float span = b.MaxSpan * S, pr = b.Width * S * 0.4f;
            if (b.Kind == VenueBridgeKind.Suspension)
            {
                var sp = b.Suspension; float tr = sp.TowerSpacing * 0.5f + sp.LegSize;
                l.Piers.Add((c + axis * sp.Main * 0.5f, tr, sp.TowerH, sp.Main * 0.5f)); l.Piers.Add((c - axis * sp.Main * 0.5f, tr, sp.TowerH, -sp.Main * 0.5f));
                l.Piers.Add((c + axis * tower, pr, sp.DeckTop, tower)); l.Piers.Add((c - axis * tower, pr, sp.DeckTop, -tower));
                for (int dir = -1; dir <= 1; dir += 2)
                    for (float s = tower + span; s < (dir < 0 ? sBack : sFwd) - 1f; s += span) l.Piers.Add((At(l, ci, dir * s), pr, 0f, dir * s));
            }
            else
            {
                for (int dir = -1; dir <= 1; dir += 2)
                    for (float s = nav; s < (dir < 0 ? sBack : sFwd) - 1f; s += span) l.Piers.Add((At(l, ci, dir * s), pr, 0f, dir * s));
            }
            return l;
        }

        static List<Vector2> March(TerrainQueries q, GeoFrame g, Vector2 c, VenueBridge b, int dir)
        {
            var pts = new List<Vector2>(); var p = c; float s = 0, overrun = -1;
            while (s < MaxHalf)
            {
                s += Step;
                double h = b.AxisDeg + b.CurveDeg * (dir * s) / (2 * MaxHalf * 0.6);   // the full curve over about 60 % of the longest span
                p += g.Dir(h) * Step * dir; pts.Add(p);
                if (overrun < 0 && !q.IsWater(p.x, p.y) && q.DistanceToShore(p.x, p.y) < -20) overrun = s;
                if (overrun >= 0 && s - overrun >= Overrun) break;
            }
            return pts;
        }

        static Vector2 At(Layout l, int ci, float s)
        {
            float f = Mathf.Clamp(ci + s / Step, 0, l.Pts.Count - 1.001f); int i = (int)f; float t = f - i;
            return Vector2.Lerp(l.Pts[i], l.Pts[Mathf.Min(i + 1, l.Pts.Count - 1)], t);
        }

        static float YAt(Layout l, int ci, float s)
        {
            float f = Mathf.Clamp(ci + s / Step, 0, l.Ys.Count - 1.001f); int i = (int)f;
            return Mathf.Lerp(l.Ys[i], l.Ys[Mathf.Min(i + 1, l.Ys.Count - 1)], f - i);
        }

        /// <summary>The deck as a run of boxes along the centreline (suspension: only outside the side spans), parapets, and the column pairs.</summary>
        static void Girder(MeshKit k, TerrainQueries q, Layout l, float hw)
        {
            int ci = l.Ci;
            float skip = 0;
            foreach (var p in l.Piers) if (p.top > 0) skip = Mathf.Max(skip, Mathf.Abs(p.s) + 1f);   // the suspension spans draw their own deck
            for (int i = 0; i + 1 < l.Pts.Count; i += 4)
            {
                int j = Mathf.Min(i + 4, l.Pts.Count - 1);
                if (skip > 0 && Mathf.Abs(i - ci) * Step < skip && Mathf.Abs(j - ci) * Step < skip) continue;
                var a = new Vector3(l.Pts[i].x, l.Ys[i] - Thick * 0.5f, l.Pts[i].y); var b = new Vector3(l.Pts[j].x, l.Ys[j] - Thick * 0.5f, l.Pts[j].y);
                Deck(k, a, b, hw, Thick * 0.5f, DeckCol);
                var up = Vector3.up * (Thick * 0.5f + 0.5f); var side = Vector3.Cross((b - a).normalized, Vector3.up).normalized * (hw - 0.2f);
                k.Beam(a + up + side, b + up + side, 0.25f, Rail); k.Beam(a + up - side, b + up - side, 0.25f, Rail);
            }
            foreach (var p in l.Piers)
            {
                if (p.top > 0) continue;   // suspension towers and anchor piers come with SuspensionMesh
                float deckBot = YAt(l, ci, p.s) - Thick;
                float bot = Mathf.Min(-2f, (float)q.HeightAt(p.c.x, p.c.y) - 0.5f);
                if (q.HeightAt(p.c.x, p.c.y) > 0) bot = (float)q.HeightAt(p.c.x, p.c.y) - 1f;
                var t = (At(l, ci, p.s + Step) - At(l, ci, p.s - Step)).normalized; var across = new Vector2(-t.y, t.x);
                foreach (int side in new[] { -1, 1 })
                {
                    var cc = p.c + across * side * hw * 0.55f; float hh = (deckBot - bot) * 0.5f;
                    k.BoxYaw(new Vector3(cc.x, bot + hh, cc.y), Mathf.Atan2(t.y, t.x), new Vector3(1.4f, hh, 1.4f), Concrete);
                }
                k.BoxYaw(new Vector3(p.c.x, deckBot - 1f, p.c.y), Mathf.Atan2(across.y, across.x), new Vector3(hw * 0.75f, 1f, 1.2f), Concrete);   // pier cap
            }
        }

        static void Deck(MeshKit k, Vector3 a, Vector3 b, float hw, float hh, Color col)
        {
            var d = b - a; float len = d.magnitude; if (len < 1e-3f) return;
            var ex = d / len; var ez = Vector3.Cross(ex, Vector3.up).normalized; var ey = Vector3.Cross(ez, ex);
            k.Box((a + b) * 0.5f, ex, ey, ez, new Vector3(len * 0.5f + 0.3f, hh, hw), col);
        }

        static Mesh Merge(Mesh a, Mesh b, string name)
        {
            var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.CombineMeshes(new[] { new CombineInstance { mesh = a, transform = Matrix4x4.identity }, new CombineInstance { mesh = b, transform = Matrix4x4.identity } }, true, false);
            Object.DestroyImmediate(a); Object.DestroyImmediate(b);
            return m;
        }
    }
}
