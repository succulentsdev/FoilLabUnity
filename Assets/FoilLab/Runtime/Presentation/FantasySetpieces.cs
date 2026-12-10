// FantasySetpieces.cs — src/maps/fantasy/setpieces.js for Unity: what the Dreaming River's raft weaves through, per reach. Obstacles close on the outside of each bend, arches
// spanning the river, one colossal landmark the path bends toward, and the portal that frames the way in. Built in absolute coordinates along the reach's own path (FantasyVoyage
// RiverZ / PathY, so it bends differently every loop), merged into four meshes by material (rock, glow, portal rock, portal glow); FantasyMapViewSetpieces.cs places them and moves them
// with the raft. Same layout recipe and seeds as the web. Not yet: the cloud sea's scrolling billow planes and waterworks.cs (the sheets, walls and spray at a level change).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class FantasySetpieces
    {
        public enum Kind { Rock, Glow, PortalRock, PortalGlow }
        public sealed class Style { public int rock, rock2, glow; public string kind, portal, landmark; public float h0, h1, rs, c0, c1; }

        static Style S(int rock, int rock2, int glow, string kind, string portal, float h0, float h1, float rs, float c0, float c1, string landmark) =>
            new Style { rock = rock, rock2 = rock2, glow = glow, kind = kind, portal = portal, h0 = h0, h1 = h1, rs = rs, c0 = c0, c1 = c1, landmark = landmark };
        public static readonly Dictionary<string, Style> Styles = new Dictionary<string, Style>
        {
            ["astral-coral-reverie"] = S(0x6a2f5e, 0xff8fcf, 0xff6fd8, "coral", "lightring", 18, 50, 0.8f, 18, 34, "knot"),
            ["chromatic-mirage"] = S(0xb8562e, 0xf4b070, 0x8af0ff, "hoodoo", "stacks", 40, 120, 1, 14, 28, "arch2"),
            ["prismatic-salt-flats"] = S(0xdfe8ff, 0xa8c0ff, 0xe8f4ff, "crystal", "crystalarch", 25, 90, 1, 16, 32, "cluster"),
            ["sunken-megacity"] = S(0x27313c, 0x6a7a8a, 0xffc070, "tower", "overpass", 60, 160, 1, 12, 24, "megatower"),
            ["flooded-canopy"] = S(0x3a281a, 0x587a36, 0xc8ff90, "trunk", "rootarch", 40, 110, 1, 12, 24, "tree"),
            ["clockwork-lotus"] = S(0x3e3238, 0xd8a060, 0xffd080, "stone", "torii", 20, 60, 1, 18, 34, "lotus"),
            ["antarctic-labyrinth"] = S(0xcfe6f5, 0x7fb0d0, 0x9fe0ff, "ice", "icearch", 30, 100, 1, 12, 24, "spire"),
            ["bioluminescent-trench"] = S(0x0f1317, 0x1e2e36, 0x37e6ff, "basalt", "basaltgate", 40, 130, 1, 12, 24, "ribs"),
            ["volcanic-caldera"] = S(0x1a1210, 0x3a2018, 0xff6020, "basalt", "lavaarch", 30, 110, 1, 14, 28, "volcano"),
            ["cloud-sea"] = S(0xd8c8b0, 0x86a06a, 0xffe0a0, "island", "goldring", 20, 60, 1, 16, 32, "island"),
        };

        struct Frame { public double x, z, tx, tz, nx, nz, y, bend; }
        static Frame FrameAt(double x)
        {
            double z = FantasyVoyage.RiverZ(x), m = FantasyVoyage.RiverSlope(x), l = Math.Sqrt(1 + m * m), tx = 1 / l, tz = m / l;
            double c = FantasyVoyage.RiverCurv(x);
            return new Frame { x = x, z = z, tx = tx, tz = tz, nx = -tz, nz = tx, y = FantasyVoyage.PathY(x), bend = c > 0 ? 1 : c < 0 ? -1 : 1 };
        }
        const float TAU = FGeom.TAU;

        /// <summary>The reach's set pieces as meshes indexed by Kind (Unity frame, absolute coordinates; a mesh is null when empty).</summary>
        public static Mesh[] Build(int k)
        {
            string id = FantasyVoyage.IdOf(k); var s = Styles[id]; var R = new FRng(4242 + k * 977);
            var parts = new List<FGeo>[4]; for (int i = 0; i < 4; i++) parts[i] = new List<FGeo>();
            void Add(FGeo g, Kind kind, double x, double y, double z, double ry = 0) { g.RotY((float)ry).Translate((float)x, (float)y, (float)z); parts[(int)kind].Add(g); }
            FGeo Column(double h, double r, double seed, double lean = 0)
            {
                float fh = (float)h, fr = (float)r; int si = (int)(long)seed;
                switch (s.kind)
                {
                    case "crystal": return FGeom.FacetedPrism(fh, fr, 6, 0.16f, 0.05f, 0, (float)lean);
                    case "tower": return FGeom.Box(fr * 1.6f, fh, fr * 1.6f).Translate(0, fh / 2f, 0);
                    case "ice": return FGeom.TabularIceberg(fr * 5, Mathf.Min(fh * 0.28f, 26), fr * 3.4f, si);
                    case "basalt": return FGeom.CraggySpire(fr * 1.3f, fh, si, 3 + (si % 2));
                    case "trunk": return FGeom.JaggedColumn(fh, fr, 0.55f, 10, 12, 0.12f, seed, (float)lean);
                    case "coral": return FGeom.JaggedColumn(fh, fr * 0.65f, 1.15f, 9, 10, 0.35f, seed, (float)lean);
                    default: return FGeom.JaggedColumn(fh, fr, 0.45f, 9, 14, 0.28f, seed, (float)lean);
                }
            }
            (double, double) Side(Frame F, double d) => (F.x + F.nx * d, F.z + F.nz * d);
            double x0 = k * FantasyVoyage.Reach, x1 = (k + 1) * FantasyVoyage.Reach;
            double bendCorr = FGeom.CorridorClearance;

            // ---- obstacles: close on the outside of each bend, so the path visibly weaves between them ----
            double side = 1;
            for (double x = x0 + 70 + R.Next() * 20; x < x1 - 60; x += R.Range(22, 36))
            {
                var F = FrameAt(x); side = R.Next() < 0.75 ? -F.bend : -side;
                double h = R.Range(s.h0, s.h1) * (R.Next() < 0.15 ? 1.8 : 1), r = R.Range(3.5, 8) * s.rs * (s.kind == "tower" ? 1.6 : 1);
                double reach = s.kind == "ice" ? r * 3.1 : r;
                double d = side * (reach + Math.Max(bendCorr, R.Range(s.c0, s.c1)));
                var (px, pz) = Side(F, d);
                if (s.kind == "island") { Add(FGeom.FloatingIsland((float)(r * 2.4), (float)(r * 3.4), (int)(long)(k * 100 + x)), Kind.Rock, px, F.y + R.Range(16, 42), pz, R.Next() * TAU); continue; }
                double lean = R.Range(-0.12, 0.12);
                Add(Column(h, r, k * 100 + x, lean), Kind.Rock, px, F.y - 2, pz, R.Next() * TAU);
                if (s.kind == "basalt" && id == "volcanic-caldera") Add(FGeom.FissureRing((float)(r * 1.45), (int)(long)(x * 7)), Kind.Glow, px, F.y + 0.3, pz);
                if (R.Next() < 0.35 && s.kind != "ice" && s.kind != "basalt")
                {
                    var ring = FGeom.Torus((float)(r * 1.25), 0.5f, 6, 20).RotX(Mathf.PI / 2f);
                    Add(ring, Kind.Glow, px, F.y + h * R.Range(0.3, 0.8), pz);
                }
                if (R.Next() < 0.3)
                {
                    var (qx, qz) = Side(F, -side * (reach * 0.7 + Math.Max(bendCorr + 4, R.Range(22, 34))));
                    Add(Column(h * 0.6, r * 0.7, k * 100 + x + 1), Kind.Rock, qx, F.y - 2, qz, R.Next() * TAU);
                }
            }

            // ---- arches spanning the river ----
            for (int i = 0; i < 2; i++)
            {
                var F = FrameAt(x0 + FantasyVoyage.Reach * (0.3 + 0.4 * i) + R.Range(-30, 30)); double rad = R.Range(24, 34), tube = R.Range(3.5, 6), ry = Math.Atan2(-F.nz, F.nx);
                if (s.kind == "tower")
                {
                    foreach (int sg in new[] { -1, 1 })
                    {
                        var (px, pz) = Side(F, sg * 30); Add(FGeom.Box(5, 26, 5), Kind.Rock, px, F.y + 11, pz, ry);
                        var (dx, dz) = Side(F, sg * 21); Add(FGeom.Box(26, 3.2f, 10), Kind.Rock, dx, F.y + 24, dz, ry);
                    }
                    continue;
                }
                double wide = id == "bioluminescent-trench" ? 1.6 : 1;
                Add(FGeom.NaturalArch((float)(rad * 2.2 * wide), (float)(rad * 1.05 * wide), (float)(tube * 1.1), k * 31 + i), Kind.Rock, F.x, F.y - 2, F.z, ry);
            }

            // ---- the landmark the path bends toward ----
            {
                double far = s.landmark == "lotus" || s.landmark == "island" ? 1.6 : 1;
                double ext = s.landmark == "spire" ? 110 : s.landmark == "cluster" ? 40 : s.landmark == "megatower" ? 30 : s.landmark == "tree" ? 70 : s.landmark == "knot" ? 50 : s.landmark == "arch2" ? 80 : s.landmark == "lotus" ? 60 : s.landmark == "island" ? 100 : 0;
                var F = FrameAt(x0 + FantasyVoyage.Reach * R.Range(0.55, 0.72));
                double d = F.bend * (R.Range(85, 125) * far + ext * 0.6 + bendCorr); var (px, pz) = Side(F, d); double y = F.y;
                void Halo(double hr, double hy, double tilt = 0.25) => Add(FGeom.Torus((float)hr, 1.6f, 8, 48).RotX((float)(Math.PI / 2 - tilt)), Kind.Glow, px, hy, pz);
                switch (s.landmark)
                {
                    case "knot": Add(FGeom.TorusKnot().Scale(1, 2.2f, 1), Kind.Rock, px, y + 90, pz); Halo(60, y + 175); break;
                    case "arch2":
                        Add(FGeom.Torus(70, 12, 12, 48, Mathf.PI), Kind.Rock, px, y - 6, pz, R.Next() * TAU);
                        Add(FGeom.Torus(48, 8, 12, 48, Mathf.PI), Kind.Rock, px, y - 6, pz, R.Next() * TAU); Halo(30, y + 90); break;
                    case "cluster":
                        for (int i = 0; i < 6; i++)
                        {
                            var c = FGeom.FacetedPrism((float)R.Range(90, 240), (float)R.Range(9, 18), 6, 0.16f, 0.05f);
                            double cx = px + R.Range(-28, 28), cz = pz + R.Range(-28, 28);
                            c.Euler((float)R.Range(-0.25, 0.25), (float)(R.Next() * TAU), (float)R.Range(-0.25, 0.25)).Translate((float)cx, (float)(y - 4), (float)cz); parts[i % 2 == 1 ? 0 : 1].Add(c);
                        }
                        break;
                    case "megatower":
                        Add(FGeom.Box(36, 320, 36).Translate(0, 160, 0), Kind.Rock, px, y - 4, pz, R.Next() * TAU);
                        Add(FGeom.Cylinder(0.8f, 2.4f, 70, 6), Kind.Glow, px, y + 350, pz); Halo(46, y + 250, 0); Halo(38, y + 200, 0); break;
                    case "tree":
                        Add(FGeom.JaggedColumn(220, 22, 0.45f, 12, 16, 0.15f, k), Kind.Rock, px, y - 4, pz);
                        for (int i = 0; i < 5; i++) Add(FGeom.Icosahedron((float)R.Range(45, 70), 1), Kind.Glow, px + R.Range(-50, 50), y + R.Range(190, 250), pz + R.Range(-50, 50));
                        break;
                    case "lotus":
                        {
                            double ly = y + 120;
                            for (int i = 0; i < 14; i++)
                            {
                                var pg = FGeom.Sphere(1, 16, 10).Scale(10, 3, 36).Translate(0, 0, 34);
                                pg.Euler(-0.95f - (i % 2) * 0.3f, (float)((double)i / 14 * TAU), 0, "YXZ").Translate((float)px, (float)ly, (float)pz); parts[i % 2 == 1 ? 0 : 1].Add(pg);
                            }
                            Add(FGeom.Sphere(16, 20, 14), Kind.Glow, px, ly + 6, pz); Halo(80, ly - 6, 0); break;
                        }
                    case "spire":
                        Add(FGeom.TabularIceberg(170, 62, 110, k), Kind.Rock, px, y, pz, R.Next() * TAU);
                        Add(FGeom.TabularIceberg(90, 38, 70, k + 5), Kind.Rock, px + F.nx * 90, y, pz + F.nz * 90, R.Next() * TAU); break;
                    case "ribs":
                        for (int a = 0; a < 3; a++) { var Fi = FrameAt(x0 + FantasyVoyage.Reach * (0.38 + a * 0.12)); Add(FGeom.NaturalArch(96 + a * 10, 58 + a * 6, 7, k * 9 + a), Kind.Rock, Fi.x, Fi.y - 3, Fi.z, Math.Atan2(-Fi.nz, Fi.nx)); }
                        break;
                    case "volcano":
                        {
                            double vx = px + F.nx * F.bend * 120, vz = pz + F.nz * F.bend * 120;
                            Add(FGeom.CraggySpire(150, 210, k, 4, 12), Kind.Rock, vx, y - 6, vz);
                            for (int a = 0; a < 5; a++) { double an = a / 5.0 * TAU; Add(FGeom.CraggySpire(34, (float)R.Range(60, 120), k * 7 + a), Kind.Rock, vx + Math.Cos(an) * 150, y - 4, vz + Math.Sin(an) * 150); }
                            Add(FGeom.FissureRing(64, k), Kind.Glow, vx, y + 208, vz); break;
                        }
                    case "island":
                        {
                            Add(FGeom.FloatingIsland(95, 160, k), Kind.Rock, px, y + 236, pz);
                            var fall = FGeom.Plane(14, 230).Translate(0, -115 + 236, 0); var back = FGeom.Merge(new[] { fall, FGeom.Plane(14, 230).Translate(0, -115 + 236, 0).RotY(Mathf.PI) });
                            Add(back, Kind.Glow, px + 60, y, pz, R.Next() * TAU); break;
                        }
                    default: Add(Column(240, 22, k * 7 + 3), Kind.Rock, px, y - 4, pz, R.Next() * TAU); Halo(50, y + 200); break;
                }
            }

            // ---- the portal at the way in ----
            {
                var F = FrameAt(x0 + 6); double ry = Math.Atan2(-F.nz, F.nx), y = F.y;
                void Pair(double h, double r, double d) { foreach (int sg in new[] { -1, 1 }) { var (px, pz) = Side(F, sg * d); Add(Column(h, r, k * 13 + sg), Kind.PortalRock, px, y - 3, pz, R.Next() * TAU); } }
                void Arch(double rad, double tube, Kind kind = Kind.PortalRock, double sink = 3) => Add(FGeom.NaturalArch((float)(rad * 2), (float)rad, (float)tube, (int)(long)(k * 17 + rad)), kind, F.x, y - sink, F.z, ry);
                switch (s.portal)
                {
                    case "stacks": Pair(170, 14, 34); break;
                    case "crystalarch": Arch(32, 3.4); break;
                    case "overpass":
                        foreach (int sg in new[] { -1, 1 }) { var (px, pz) = Side(F, sg * 26); Add(FGeom.Box(6, 30, 6), Kind.PortalRock, px, y + 13, pz, ry); }
                        { var (dx, dz) = Side(F, -14); Add(FGeom.Box(30, 3.5f, 12), Kind.PortalRock, dx, y + 28, dz, ry + 0.06); }
                        break;
                    case "rootarch": Arch(28, 5); break;
                    case "torii":
                        {
                            foreach (int sg in new[] { -1, 1 }) { var (px, pz) = Side(F, sg * 17); Add(FGeom.Cylinder(1.6f, 1.9f, 32, 14), Kind.PortalRock, px, y + 14, pz); }
                            double across = Math.Atan2(F.nx, F.nz);
                            Add(FGeom.Box(5, 2.6f, 50), Kind.PortalRock, F.x, y + 31, F.z, across);
                            Add(FGeom.Box(3.6f, 1.6f, 42), Kind.PortalRock, F.x, y + 25.5, F.z, across); break;
                        }
                    case "icearch": Arch(28, 6); break;
                    case "basaltgate": Pair(120, 9, 30); break;
                    case "lavaarch":
                        Arch(32, 6);
                        Add(FGeom.FissureRing(10, k), Kind.PortalGlow, F.x + F.nx * 34, y + 0.3, F.z + F.nz * 34);
                        Add(FGeom.FissureRing(10, k + 1), Kind.PortalGlow, F.x - F.nx * 34, y + 0.3, F.z - F.nz * 34); break;
                    case "goldring": Add(FGeom.Torus(26, 1.8f, 10, 64), Kind.PortalGlow, F.x, y + 22, F.z, ry); break;
                    default: Arch(30, 4); break;   // (Coral) a sculpted coral arch
                }
            }

            var meshes = new Mesh[4];
            for (int i = 0; i < 4; i++) if (parts[i].Count > 0) meshes[i] = FGeo.ToMesh(parts[i], $"sp.{k}.{id}.{(Kind)i}");
            return meshes;
        }
    }
}
