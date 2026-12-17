// GardaProps.cs — Lake Garda shore dressing seen from mid-lake (1.5-30 km): Italian lakeside towns (pastel waterfront rows, gable terracotta roofs,
// campanili, harbour moles), tall cypress spikes, Isola del Garda (neo-gothic villa + dark park), the Torri del Benaco Scaliger castle, the Gargnano
// limonaie, and a hillside broadleaf forest belt. Garda-only so the other lakes' TownMesh is untouched. Procedural boxes (merged, vertex-coloured):
// these are distant fallbacks, built for silhouette and colour. All positions are real lat / lon through GeoFrame, then snapped to the DEM shore.
// Units: web frame, world metres = real x 0.7 (TerrainQueries.S). Vertex colours are LINEAR (as TownMesh): C() converts from sRGB.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class GardaProps
    {
        const float S = (float)TerrainQueries.S;

        static Color C(int r, int g, int b, float k = 1f) { var c = new Color(r / 255f, g / 255f, b / 255f, 1).linear; return new Color(c.r * k, c.g * k, c.b * k, 1); }
        static readonly Color[] Walls = { C(232, 216, 176), C(214, 170, 100), C(222, 170, 150), C(235, 205, 130), C(210, 140, 110), C(225, 222, 210), C(200, 150, 90), C(238, 226, 196) };
        static readonly Color StoneWhite = C(232, 228, 215), Limestone = C(190, 180, 160), CypressCol = C(16, 34, 20), PineCol = C(26, 48, 28), Terracotta = C(165, 80, 50);
        static readonly Color Dark = C(40, 30, 26), Copper = C(95, 140, 120), Villa = C(236, 226, 204), Ochre = C(205, 160, 90);

        public struct TownDef { public string Name; public double Lat, Lon; public float RadiusReal; public int Houses; public float BellReal; public int Cap; public int Seed; public bool Mole; }

        // lat / lon: waterfront or harbour of each town (Wikipedia comune centroids sit inland, so these are the lakefront and are snapped to the DEM shore).
        // Distances (in the comments below) are from the OLD mid-lake origin (45.630 N, 10.655 E); the spawn is now 45.8657 N, 10.8494 E in the northern fjord, so these towns are 10-35 km away (drawn as skyline).
        public static readonly TownDef[] Towns =
        {
            new TownDef { Name = "Toscolano-Maderno", Lat = 45.6385, Lon = 10.6040, RadiusReal = 900, Houses = 340, BellReal = 45, Cap = 1, Seed = 101, Mole = true },   // 4.0 km W
            new TownDef { Name = "Gargnano",          Lat = 45.6915, Lon = 10.6600, RadiusReal = 650, Houses = 240, BellReal = 42, Cap = 0, Seed = 102, Mole = true },   // 6.9 km N
            new TownDef { Name = "Bogliaco",          Lat = 45.6820, Lon = 10.6580, RadiusReal = 330, Houses = 90,  BellReal = 30, Cap = 0, Seed = 103, Mole = true },   // 5.8 km N
            new TownDef { Name = "Salo",              Lat = 45.6075, Lon = 10.5225, RadiusReal = 1100, Houses = 400, BellReal = 50, Cap = 0, Seed = 104, Mole = true }, // 10.6 km WSW
            new TownDef { Name = "San Felice del Benaco", Lat = 45.5995, Lon = 10.5530, RadiusReal = 450, Houses = 140, BellReal = 36, Cap = 1, Seed = 105, Mole = true }, // 8.4 km WSW (Portese below)
            new TownDef { Name = "Portese",           Lat = 45.5985, Lon = 10.5575, RadiusReal = 300, Houses = 80,  BellReal = 28, Cap = 0, Seed = 106, Mole = true },   // 8.1 km WSW
            new TownDef { Name = "Torri del Benaco",  Lat = 45.6085, Lon = 10.6735, RadiusReal = 520, Houses = 160, BellReal = 38, Cap = 0, Seed = 107, Mole = true },   // 2.8 km SE
            new TownDef { Name = "Garda",             Lat = 45.5785, Lon = 10.7040, RadiusReal = 800, Houses = 290, BellReal = 46, Cap = 1, Seed = 108, Mole = true },   // 7.3 km SE
            new TownDef { Name = "Bardolino",         Lat = 45.5500, Lon = 10.7160, RadiusReal = 800, Houses = 270, BellReal = 40, Cap = 0, Seed = 109, Mole = true },   // 10.6 km SSE
            new TownDef { Name = "Castelletto di Brenzone", Lat = 45.6870, Lon = 10.7215, RadiusReal = 300, Houses = 75, BellReal = 32, Cap = 0, Seed = 110, Mole = true }, // 8.4 km NE (uncertain)
            new TownDef { Name = "Punta San Vigilio", Lat = 45.5985, Lon = 10.6850, RadiusReal = 140, Houses = 14, BellReal = 20, Cap = 0, Seed = 111, Mole = false },  // 4.1 km SSE
        };

        // ---------------------------------------------------------------- terrain helpers
        static double Slope(TerrainQueries q, double x, double z, double e = 6)
        {
            double gx = (q.HeightAt(x + e, z) - q.HeightAt(x - e, z)) / (2 * e), gz = (q.HeightAt(x, z + e) - q.HeightAt(x, z - e)) / (2 * e);
            return Math.Sqrt(gx * gx + gz * gz);
        }
        static Vector2 OffshoreDir(TerrainQueries q, double x, double z)
        {
            const double e = 10; var v = new Vector2((float)(q.DistanceToShore(x + e, z) - q.DistanceToShore(x - e, z)), (float)(q.DistanceToShore(x, z + e) - q.DistanceToShore(x, z - e)));
            return v.sqrMagnitude < 1e-8f ? Vector2.right : v.normalized;
        }
        /// <summary>Nearest land point to p whose inland distance (real m) is in [minD, maxD], searched in rings out to radius (world m); p itself if none.</summary>
        static Vector2 SnapShore(TerrainQueries q, Vector2 p, float minD, float maxD, float radius)
        {
            for (float r = 0; r <= radius; r += 20)
                for (int a = 0, n = r == 0 ? 1 : 24; a < n; a++)
                {
                    double ang = a * 6.2832 / n; double x = p.x + r * Math.Cos(ang), z = p.y + r * Math.Sin(ang);
                    if (q.IsWater(x, z)) continue;
                    double d = -q.DistanceToShore(x, z) / S; if (d < minD || d > maxD) continue;
                    return new Vector2((float)x, (float)z);
                }
            return p;
        }
        static float Yaw(Vector2 dir) => Mathf.Atan2(dir.y, dir.x);

        // ---------------------------------------------------------------- building parts
        /// <summary>Gabled house: walls (with a pale cornice) and two tilted roof slabs, ridge along the yaw axis. Dimensions in world m.</summary>
        static void House(MeshKit k, Vector3 c, float yaw, float hl, float hw, float wallH, float roofH, Color wall, Color roof)
        {
            k.BoxYaw(c + Vector3.up * (wallH * 0.5f), yaw, new Vector3(hl, wallH * 0.5f, hw), wall);
            k.BoxYaw(c + Vector3.up * (wallH - 0.15f), yaw, new Vector3(hl + 0.12f, 0.15f, hw + 0.12f), Color.Lerp(wall, Color.white, 0.25f));   // cornice
            var u = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)); var v = new Vector3(-Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
            for (int s = -1; s <= 1; s += 2)
            {
                var e = c + v * (s * (hw + 0.35f)) + Vector3.up * (wallH - 0.1f); var r = c + Vector3.up * (wallH + roofH);
                var d = r - e; float len = d.magnitude; var ex = d / len; var ez = u; var ey = Vector3.Cross(ez, ex);
                if (ey.y < 0) { ez = -ez; ey = Vector3.Cross(ez, ex); }
                k.Box((e + r) * 0.5f + ey * 0.12f, ex, ey, ez, new Vector3(len * 0.5f + 0.1f, 0.12f, hl + 0.35f), roof);
            }
        }

        static void Merlons(MeshKit k, Vector3 a, Vector3 b, float yaw, Color col)
        {
            float len = (b - a).magnitude; int n = Mathf.Max(1, Mathf.RoundToInt(len / (1.7f * S)));
            for (int i = 0; i <= n; i++) k.BoxYaw(Vector3.Lerp(a, b, i / (float)n), yaw, new Vector3(0.45f * S, 0.6f * S, 0.45f * S), col);
        }

        /// <summary>Square bell tower with belfry arches, clock faces and either a pyramidal (cap 0, terracotta) or onion (cap 1, copper) spire. hReal = total height, real m.</summary>
        static void Campanile(MeshKit k, Vector3 b, float hReal, int cap, Color stone, System.Random rng)
        {
            float H = hReal * S, hs = 2.6f * S, shaft = H * 0.62f, bel = H * 0.14f, capH = H * 0.24f;
            k.BoxYaw(b + Vector3.up * (2f * S), 0, new Vector3(hs * 1.2f, 2f * S, hs * 1.2f), Color.Lerp(stone, Limestone, 0.5f));
            k.BoxYaw(b + Vector3.up * (4f * S + (shaft - 4f * S) * 0.5f), 0, new Vector3(hs, (shaft - 4f * S) * 0.5f, hs), stone);
            k.BoxYaw(b + Vector3.up * (shaft * 0.45f), 0, new Vector3(hs * 1.06f, 0.25f * S, hs * 1.06f), Color.Lerp(stone, Color.white, 0.2f));       // string course
            k.BoxYaw(b + Vector3.up * shaft, 0, new Vector3(hs * 1.1f, 0.3f * S, hs * 1.1f), Color.Lerp(stone, Color.white, 0.2f));
            float by = shaft + bel * 0.5f;
            k.BoxYaw(b + Vector3.up * by, 0, new Vector3(hs * 0.94f, bel * 0.5f, hs * 0.94f), Color.Lerp(stone, Color.white, 0.12f));                    // belfry
            for (int f = 0; f < 4; f++)
            {
                float a = f * Mathf.PI * 0.5f; var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (hs * 0.94f);
                k.BoxYaw(b + o + Vector3.up * by, a, new Vector3(0.12f * S, bel * 0.32f, 0.7f * S), Dark);                                               // arch opening
                if (f < 2) k.BoxYaw(b + o * 1.0f + Vector3.up * (shaft * 0.8f), a, new Vector3(0.1f * S, 0.9f * S, 0.9f * S), C(240, 235, 220));          // clock face
            }
            k.BoxYaw(b + Vector3.up * (shaft + bel), 0, new Vector3(hs * 1.08f, 0.3f * S, hs * 1.08f), Color.Lerp(stone, Color.white, 0.2f));
            float y0 = shaft + bel + 0.3f * S; var roof = cap == 1 ? Copper : Terracotta;
            if (cap == 0)
            {
                int steps = 8; for (int i = 0; i < steps; i++) { float t0 = i / (float)steps, hh = capH * 0.8f / steps; float w = hs * 1.12f * (1 - t0) + 0.1f; k.BoxYaw(b + Vector3.up * (y0 + (i + 0.5f) * hh), 0, new Vector3(w, hh * 0.5f, w), roof); }
            }
            else
            {
                float[] prof = { 0.95f, 1.12f, 1.12f, 0.92f, 0.62f, 0.38f, 0.2f, 0.1f }; float hh = capH * 0.8f / prof.Length;
                for (int i = 0; i < prof.Length; i++) k.BoxYaw(b + Vector3.up * (y0 + (i + 0.5f) * hh), 0, new Vector3(hs * prof[i], hh * 0.5f, hs * prof[i]), roof);
            }
            float ty = y0 + capH * 0.8f;
            k.BoxYaw(b + Vector3.up * (ty + 1.0f * S), 0, new Vector3(0.12f * S, 1.0f * S, 0.12f * S), Dark);                                               // finial cross
            k.BoxYaw(b + Vector3.up * (ty + 1.4f * S), 0, new Vector3(0.5f * S, 0.1f * S, 0.1f * S), Dark);
        }

        /// <summary>Cupressus sempervirens: a very narrow stepped spike, 15-25 m (real).</summary>
        static void Cypress(MeshKit k, Vector3 b, System.Random rng, float hMin = 15, float hMax = 25)
        {
            float H = (hMin + (hMax - hMin) * (float)rng.NextDouble()) * S, w = (1.0f + 0.5f * (float)rng.NextDouble()) * S; float yaw = (float)rng.NextDouble() * 6.28f;
            var col = Color.Lerp(CypressCol, C(26, 48, 28), (float)rng.NextDouble() * 0.6f);
            float[] top = { 0.22f, 0.45f, 0.68f, 0.86f, 1f }, hw = { 0.7f, 1f, 0.82f, 0.5f, 0.2f }; float prev = 0;
            for (int i = 0; i < top.Length; i++)
            {
                float h0 = prev * H, h1 = top[i] * H; prev = top[i];
                k.BoxYaw(b + Vector3.up * ((h0 + h1) * 0.5f - 0.2f), yaw, new Vector3(w * hw[i], (h1 - h0) * 0.5f + 0.1f, w * hw[i]), col);
            }
        }

        static void Pine(MeshKit k, Vector3 b, System.Random rng)   // stone / umbrella pine: slim trunk, flat dark crown
        {
            float H = (13 + 6 * (float)rng.NextDouble()) * S, w = (5 + 3 * (float)rng.NextDouble()) * S; float yaw = (float)rng.NextDouble() * 6.28f;
            k.BoxYaw(b + Vector3.up * (H * 0.35f), yaw, new Vector3(0.35f * S, H * 0.35f, 0.35f * S), Dark);
            k.BoxYaw(b + Vector3.up * (H * 0.82f), yaw, new Vector3(w, H * 0.1f, w * 0.9f), PineCol);
            k.BoxYaw(b + Vector3.up * (H * 0.95f), yaw + 0.6f, new Vector3(w * 0.6f, H * 0.07f, w * 0.55f), PineCol);
        }

        static void Mole(MeshKit k, TerrainQueries q, Vector2 shore, Vector2 n, float lenReal)
        {
            float len = lenReal * S; var mid = shore + n * (len * 0.5f - 4 * S);
            if (q.IsWater(shore.x - n.x * 5, shore.y - n.y * 5)) return;
            k.BoxYaw(new Vector3(mid.x, 0.1f, mid.y), Yaw(n), new Vector3(len * 0.5f, 0.9f, 1.8f * S), Limestone);
            var tip = shore + n * (len - 4 * S);
            k.BoxYaw(new Vector3(tip.x, 1.6f, tip.y), Yaw(n), new Vector3(0.5f * S, 1.2f, 0.5f * S), StoneWhite);   // harbour light
        }

        // ---------------------------------------------------------------- towns
        static void BuildTown(TerrainQueries q, GeoFrame g, TownDef t, MeshKit k, MeshKit cyp, HashSet<long> occ, List<(Vector2 c, float r)> centres, ref int houses, ref int bells)
        {
            var rng = new System.Random(t.Seed);
            bool tiny = t.RadiusReal < 200;
            var c = SnapShore(q, g.ToWeb(t.Lat, t.Lon), tiny ? 4 : 8, tiny ? 60 : 45, 700 * S);
            float R = t.RadiusReal * S; centres.Add((c, R));
            var n0 = OffshoreDir(q, c.x, c.y);
            // campanile + church nave on the first gentle land 15-70 m inland, near the centre
            Vector2 bell = c; bool found = false;
            for (float r = 6 * S; r < R * 0.5f && !found; r += 5 * S)
                for (int a = 0; a < 16 && !found; a++)
                {
                    double ang = a * 0.3927 + rng.NextDouble() * 0.2; double x = c.x + r * Math.Cos(ang), z = c.y + r * Math.Sin(ang);
                    if (q.IsWater(x, z)) continue; double dR = -q.DistanceToShore(x, z) / S;
                    if (dR < 14 || dR > 90 || Slope(q, x, z, 8) > 0.30) continue;
                    bell = new Vector2((float)x, (float)z); found = true;
                }
            var tan0 = new Vector2(-n0.y, n0.x); float yaw0 = Yaw(tan0);
            if (found)
            {
                float gy = (float)q.HeightAt(bell.x, bell.y) - 0.4f;
                Campanile(k, new Vector3(bell.x, gy, bell.y), t.BellReal, t.Cap, rng.NextDouble() < 0.5 ? C(214, 190, 150) : C(226, 214, 190), rng); bells++;
                var nave = bell + tan0 * (12 * S);
                if (!q.IsWater(nave.x, nave.y)) House(k, new Vector3(nave.x, (float)q.HeightAt(nave.x, nave.y) - 0.4f, nave.y), yaw0, 14 * S, 6 * S, 11 * S, 3.5f * S, C(232, 222, 196), C(150, 75, 48));
                for (int dx = -2; dx <= 2; dx++) for (int dz = -2; dz <= 2; dz++) occ.Add(((long)Mathf.FloorToInt(bell.x / 6 + dx) << 32) ^ (uint)Mathf.FloorToInt(bell.y / 6 + dz));
                for (int i = 0; i < 6; i++)   // churchyard cypresses
                {
                    var p = bell - tan0 * (8 * S) + new Vector2((float)(rng.NextDouble() - 0.5), (float)(rng.NextDouble() - 0.5)) * (16 * S);
                    if (q.IsWater(p.x, p.y)) continue; Cypress(cyp, new Vector3(p.x, (float)q.HeightAt(p.x, p.y), p.y), rng, 18, 26);
                }
            }
            // houses on a jittered grid: dense 3-5 storey rows along the water, then 2-3 storeys, climbing only where the slope is gentle
            float step = 11f * S; int before = houses;
            for (float dz = -R; dz <= R; dz += step)
                for (float dx = -R; dx <= R; dx += step)
                {
                    double x = c.x + dx + (rng.NextDouble() - 0.5) * 2 * S, z = c.y + dz + (rng.NextDouble() - 0.5) * 2 * S;
                    double rr = Math.Sqrt((x - c.x) * (x - c.x) + (z - c.y) * (z - c.y)); if (rr > R || houses - before >= t.Houses * 2) continue;
                    if (q.IsWater(x, z)) continue;
                    double d = -q.DistanceToShore(x, z) / S; if (d < 3) continue;
                    double fall = 1 - (rr / R) * (rr / R), keep, maxSlope; int zone;
                    if (d < 40) { zone = 0; keep = 0.92 * (0.4 + 0.6 * fall); maxSlope = 0.40; }
                    else if (d < 160) { zone = 1; keep = 0.60 * fall; maxSlope = 0.32; }
                    else { zone = 2; keep = 0.28 * fall; maxSlope = 0.26; }
                    if (rng.NextDouble() > keep) continue;
                    double sl = Slope(q, x, z, 6); if (sl > maxSlope) continue;
                    long key = ((long)Mathf.FloorToInt((float)x / 6) << 32) ^ (uint)Mathf.FloorToInt((float)z / 6); if (!occ.Add(key)) continue;
                    Vector2 dir;
                    if (zone == 2 && sl > 0.05) { double gx = q.HeightAt(x + 6, z) - q.HeightAt(x - 6, z), gz = q.HeightAt(x, z + 6) - q.HeightAt(x, z - 6); dir = new Vector2((float)-gz, (float)gx).normalized; }   // along the contour
                    else { var n = OffshoreDir(q, x, z); dir = new Vector2(-n.y, n.x); }
                    float yaw = Yaw(dir) + ((float)rng.NextDouble() - 0.5f) * 0.12f;
                    float hl = (zone == 0 ? 5.5f + 2.5f * (float)rng.NextDouble() : 4.5f + 2.5f * (float)rng.NextDouble()) * S, hw = (4f + 1.5f * (float)rng.NextDouble()) * S;
                    float cs = Mathf.Cos(yaw), sn = Mathf.Sin(yaw); float hmin = float.MaxValue, hmax = float.MinValue; bool bad = false;
                    foreach (var (sx, sz) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
                    {
                        float px = (float)x + cs * hl * sx - sn * hw * sz, pz = (float)z + sn * hl * sx + cs * hw * sz;
                        if (q.IsWater(px, pz)) { bad = true; break; }
                        float hh = (float)q.HeightAt(px, pz); hmin = Mathf.Min(hmin, hh); hmax = Mathf.Max(hmax, hh);
                    }
                    if (bad) continue;
                    float storeys = zone == 0 ? 3 + (float)rng.NextDouble() * 2.2f : zone == 1 ? 2 + (float)rng.NextDouble() * 1.6f : 2 + (float)rng.NextDouble();
                    float wallH = Mathf.Floor(storeys) * 3.2f * S + (hmax - hmin) + 0.4f, roofH = (3f + 0.7f * (float)rng.NextDouble()) * S * (1.4f * hw / (4.5f * S)) * 0.55f;
                    var wall = Walls[rng.Next(Walls.Length)]; var roof = Color.Lerp(Terracotta, C(120, 60, 42), (float)rng.NextDouble() * 0.6f);
                    House(k, new Vector3((float)x, hmin - 0.4f, (float)z), yaw, hl, hw, wallH, roofH, wall, roof); houses++;
                }
            // a few cypress spikes in gardens and along the terraces above town
            int nc = Mathf.Clamp(t.Houses / 5, 6, 60);
            for (int tries = 0, got = 0; tries < nc * 25 && got < nc; tries++)
            {
                double ang = rng.NextDouble() * 6.2832, rr = R * (0.3 + 1.1 * Math.Sqrt(rng.NextDouble())); double x = c.x + rr * Math.Cos(ang), z = c.y + rr * Math.Sin(ang);
                if (q.IsWater(x, z) || -q.DistanceToShore(x, z) / S < 6 || Slope(q, x, z) > 0.45) continue;
                long key = ((long)Mathf.FloorToInt((float)x / 6) << 32) ^ (uint)Mathf.FloorToInt((float)z / 6); if (occ.Contains(key)) continue;
                Cypress(cyp, new Vector3((float)x, (float)q.HeightAt(x, z), (float)z), rng); got++;
            }
            if (t.Mole)
            {
                var p = c; var n = n0; for (int i = 0; i < 160 && !q.IsWater(p.x, p.y); i++) p += n * (3 * S);
                var sh = p - n * (3 * S); Mole(k, q, sh, n, 55);
            }
        }

        // ---------------------------------------------------------------- Isola del Garda
        static void Isola(TerrainQueries q, GeoFrame g, MeshKit k, MeshKit cyp, System.Random rng, ref string log)
        {
            // 45.5936 N, 10.5871 E (Wikipedia "Isola del Garda" 45°35'37"N 10°35'14"E). The art brief's 10.6024 E is ~1.2 km too far east.
            var p0 = g.ToWeb(45.5936, 10.5871); Vector2 c = SnapShore(q, p0, 0, 1e6f, 700 * S);
            if (q.IsWater(c.x, c.y)) { log += "Isola del Garda: no DEM land within 700 m (skipped); "; return; }
            var ax = g.Dir(20); float yaw = Yaw(ax); var along = ax; var across = new Vector2(-ax.y, ax.x);
            float gy = (float)q.HeightAt(c.x, c.y) - 0.5f; Vector3 V(float a, float b, float y = 0) => new Vector3(c.x + (along.x * a + across.x * b) * S, gy + y * S, c.y + (along.y * a + across.y * b) * S);
            // main villa: 3 storeys, pale with ochre bands, crenellated parapet, two towers, lower arcaded wing, terrace
            k.BoxYaw(V(0, 0, 7.5f), yaw, new Vector3(23 * S, 7.5f * S, 9 * S), Villa);
            k.BoxYaw(V(0, 0, 5.5f), yaw, new Vector3(23.3f * S, 0.5f * S, 9.3f * S), Ochre);
            k.BoxYaw(V(0, 0, 10.5f), yaw, new Vector3(23.3f * S, 0.5f * S, 9.3f * S), Ochre);
            k.BoxYaw(V(0, 0, 15.3f), yaw, new Vector3(23.6f * S, 0.4f * S, 9.6f * S), Color.Lerp(Villa, Color.white, 0.3f));
            Merlons(k, V(-23, 9.4f, 15.9f), V(23, 9.4f, 15.9f), yaw, Villa); Merlons(k, V(-23, -9.4f, 15.9f), V(23, -9.4f, 15.9f), yaw, Villa);
            for (int i = -5; i <= 5; i++) { k.BoxYaw(V(i * 4f, 9.1f, 9.5f), yaw, new Vector3(0.9f * S, 1.4f * S, 0.15f * S), Dark); k.BoxYaw(V(i * 4f, 9.1f, 4f), yaw, new Vector3(0.9f * S, 1.4f * S, 0.15f * S), Dark); }   // window rows
            for (int s = -1; s <= 1; s += 2)
            {
                float tx = s * 26f; float th = s < 0 ? 26f : 19f; float tw = s < 0 ? 5.5f : 4.5f;                                                                       // corner towers
                k.BoxYaw(V(tx, 4, th * 0.5f), yaw, new Vector3(tw * S, th * 0.5f * S, tw * S), Villa);
                k.BoxYaw(V(tx, 4, th), yaw, new Vector3((tw + 0.7f) * S, 0.5f * S, (tw + 0.7f) * S), Ochre);
                Merlons(k, V(tx - tw - 0.6f, 4 - tw - 0.6f, th + 0.9f), V(tx + tw + 0.6f, 4 - tw - 0.6f, th + 0.9f), yaw, Villa);
                Merlons(k, V(tx - tw - 0.6f, 4 + tw + 0.6f, th + 0.9f), V(tx + tw + 0.6f, 4 + tw + 0.6f, th + 0.9f), yaw, Villa);
                Merlons(k, V(tx - tw - 0.6f, 4 - tw, th + 0.9f), V(tx - tw - 0.6f, 4 + tw, th + 0.9f), yaw, Villa);
                Merlons(k, V(tx + tw + 0.6f, 4 - tw, th + 0.9f), V(tx + tw + 0.6f, 4 + tw, th + 0.9f), yaw, Villa);
            }
            k.BoxYaw(V(0, -17, 4.5f), yaw, new Vector3(18 * S, 4.5f * S, 5 * S), Color.Lerp(Villa, Ochre, 0.25f));                                                   // lower wing
            for (int i = -4; i <= 4; i++) k.BoxYaw(V(i * 4f, -22.2f, 3f), yaw, new Vector3(0.9f * S, 2.4f * S, 0.12f * S), Dark);                                       // arcade
            k.BoxYaw(V(0, -17, 9.4f), yaw, new Vector3(18.5f * S, 0.4f * S, 5.4f * S), Terracotta);
            k.BoxYaw(V(0, 14, 1.2f), yaw, new Vector3(26 * S, 1.2f * S, 3 * S), Limestone);                                                                              // terrace wall
            // park: dark cypress, stone pines and holm oak over the island's land
            var seen = new HashSet<long>(); int cy = 0, pi = 0;
            for (int tries = 0; tries < 6000 && cy + pi < 260; tries++)
            {
                double ang = rng.NextDouble() * 6.2832, rr = 520 * S * Math.Sqrt(rng.NextDouble()); double x = c.x + rr * Math.Cos(ang), z = c.y + rr * Math.Sin(ang);
                if (q.IsWater(x, z)) continue;
                var rel = new Vector2((float)x - c.x, (float)z - c.y); if (Mathf.Abs(Vector2.Dot(rel, along)) < 30 * S && Mathf.Abs(Vector2.Dot(rel, across)) < 26 * S) continue;   // villa footprint
                long key = ((long)Mathf.FloorToInt((float)x / 5) << 32) ^ (uint)Mathf.FloorToInt((float)z / 5); if (!seen.Add(key)) continue;
                var b = new Vector3((float)x, (float)q.HeightAt(x, z), (float)z);
                if (rng.NextDouble() < 0.58) { Cypress(cyp, b, rng, 14, 24); cy++; } else { Pine(cyp, b, rng); pi++; }
            }
            // small harbour on the island: a stone jetty and a boathouse toward the nearest open water
            var n = OffshoreDir(q, c.x, c.y); var sh = c; for (int i = 0; i < 400 && !q.IsWater(sh.x, sh.y); i++) sh += n * (2 * S);
            sh -= n * (2 * S); Mole(k, q, sh, n, 45);
            var bh = sh - n * (9 * S); if (!q.IsWater(bh.x, bh.y)) House(k, new Vector3(bh.x, (float)q.HeightAt(bh.x, bh.y) - 0.4f, bh.y), Yaw(new Vector2(-n.y, n.x)), 6 * S, 4 * S, 4.5f * S, 2 * S, Villa, Terracotta);
            log += $"Isola del Garda ({p0.magnitude / S / 1000:F1} km, villa + {cy} cypress + {pi} pines); ";
        }

        // ---------------------------------------------------------------- Torri del Benaco: Scaliger castle
        static void TorriCastle(TerrainQueries q, GeoFrame g, MeshKit k, ref string log)
        {
            // castle by the harbour, ~45.6082 N, 10.6742 E (Wikipedia gives the comune at 45.617 N, 10.683 E; snapped to the shore)
            var p0 = g.ToWeb(45.6082, 10.6742); var c = SnapShore(q, p0, 4, 70, 600 * S);
            if (q.IsWater(c.x, c.y)) { log += "Torri castle: not on land; "; return; }
            var n = OffshoreDir(q, c.x, c.y); var tan = new Vector2(-n.y, n.x); float yaw = Yaw(tan); float gy = (float)q.HeightAt(c.x, c.y) - 0.8f;
            Vector3 P(float a, float b, float y) => new Vector3(c.x + (tan.x * a + n.x * b) * S, gy + y * S, c.y + (tan.y * a + n.y * b) * S);
            Color st = C(200, 190, 168);
            k.BoxYaw(P(0, 0, 5), yaw, new Vector3(30 * S, 5 * S, 12 * S), st);                                                 // walled court 60 x 24, walls 10 m
            k.BoxYaw(P(0, -2, 10.8f), yaw, new Vector3(30.4f * S, 0.8f * S, 12.4f * S), C(215, 205, 185));
            k.BoxYaw(P(-6, -4, 12.5f), yaw, new Vector3(14 * S, 2.5f * S, 5 * S), C(160, 75, 48));                              // roofs of the hall inside
            Merlons(k, P(-30, 12.2f, 11.8f), P(30, 12.2f, 11.8f), yaw, st); Merlons(k, P(-30, -12.2f, 11.8f), P(30, -12.2f, 11.8f), yaw, st);
            Merlons(k, P(-30, -12.2f, 11.8f), P(-30, 12.2f, 11.8f), yaw, st); Merlons(k, P(30, -12.2f, 11.8f), P(30, 12.2f, 11.8f), yaw, st);
            foreach (var (a, b, h, w) in new[] { (-27f, -9f, 29f, 4.5f), (27f, 9f, 21f, 4f), (28f, -10f, 18f, 3.6f) })        // three towers: the keep, the harbour tower, the gate tower
            {
                k.BoxYaw(P(a, b, h * 0.5f), yaw, new Vector3(w * S, h * 0.5f * S, w * S), st);
                k.BoxYaw(P(a, b, h), yaw, new Vector3((w + 0.8f) * S, 0.6f * S, (w + 0.8f) * S), C(215, 205, 185));
                float o = w + 0.8f, y = h + 1.1f;
                Merlons(k, P(a - o, b - o, y), P(a + o, b - o, y), yaw, st); Merlons(k, P(a - o, b + o, y), P(a + o, b + o, y), yaw, st);
                Merlons(k, P(a - o, b - o, y), P(a - o, b + o, y), yaw, st); Merlons(k, P(a + o, b - o, y), P(a + o, b + o, y), yaw, st);
            }
            k.BoxYaw(P(4, -4, 9), yaw, new Vector3(7 * S, 4 * S, 4 * S), Color.Lerp(st, Walls[0], 0.4f));                         // courtyard building
            log += $"Torri castle ({p0.magnitude / S / 1000:F1} km); ";
        }

        // ---------------------------------------------------------------- Gargnano limonaie
        static void Limonaie(TerrainQueries q, GeoFrame g, MeshKit k, ref string log)
        {
            // ~45.6990 N, 10.6685 E, the terraced shore north of Gargnano (uncertain by a few hundred metres; snapped to the shore). Stepped terraces
            // of white stone pillars (lemon houses) with a dark timber roof frame, climbing the slope from just above the water.
            var p0 = g.ToWeb(45.6990, 10.6685); var c = SnapShore(q, p0, 6, 40, 900 * S);
            if (q.IsWater(c.x, c.y)) { log += "limonaie: not on land; "; return; }
            var n = OffshoreDir(q, c.x, c.y); var tan = new Vector2(-n.y, n.x); if (Vector2.Dot(tan, g.North) < 0) tan = -tan;
            int pillars = 0;
            for (int grp = 0; grp < 4; grp++)
            {
                var gc = c + tan * ((grp * 75 - 60) * S);
                if (q.IsWater(gc.x, gc.y)) continue;
                for (int tier = 0; tier < 4; tier++)
                {
                    float inl = (8 + tier * 12) * S; var tc = gc - n * inl; float yaw = Yaw(tan);
                    if (q.IsWater(tc.x, tc.y) || Slope(q, tc.x, tc.y, 8) > 0.9) continue;
                    float gy = (float)q.HeightAt(tc.x, tc.y) - 0.5f;
                    k.BoxYaw(new Vector3(tc.x, gy + 2.2f * S, tc.y) - new Vector3(n.x, 0, n.y) * (2.8f * S), yaw, new Vector3(25 * S, 2.2f * S, 0.8f * S), Limestone);   // rear retaining wall
                    float topY = gy + 8f * S;
                    for (int i = -5; i <= 5; i++)
                    {
                        var pp = tc + tan * (i * 4.8f * S); if (q.IsWater(pp.x, pp.y)) continue;
                        float py = (float)q.HeightAt(pp.x, pp.y) - 0.5f;
                        k.BoxYaw(new Vector3(pp.x, (py + topY) * 0.5f, pp.y), yaw, new Vector3(0.75f * S, (topY - py) * 0.5f, 0.75f * S), StoneWhite); pillars++;
                    }
                    k.BoxYaw(new Vector3(tc.x, topY + 0.3f * S, tc.y), yaw, new Vector3(26 * S, 0.3f * S, 3.2f * S), Dark);                                              // timber roof frame
                }
            }
            log += $"limonaie ({p0.magnitude / S / 1000:F1} km, {pillars} pillars); ";
        }

        // ---------------------------------------------------------------- hillside forest belt
        sealed class Soup
        {
            public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Color> Col = new List<Color>(); public readonly List<int> I = new List<int>();
            public void Crown(Vector3 b, float rad, float h, float rot, Color col)
            {
                int i0 = V.Count; var ring = col; var top = new Color(col.r * 1.3f, col.g * 1.3f, col.b * 1.25f, 1); var bot = new Color(col.r * 0.45f, col.g * 0.45f, col.b * 0.45f, 1);
                V.Add(new Vector3(b.x, b.y - 0.3f, -b.z)); Col.Add(bot);                                  // 0 bottom apex (Unity space: z negated)
                V.Add(new Vector3(b.x, b.y + h, -b.z)); Col.Add(top);                                     // 1 top apex
                for (int j = 0; j < 6; j++)
                {
                    float a = rot + j * 1.0472f; V.Add(new Vector3(b.x + Mathf.Cos(a) * rad, b.y + h * 0.42f, -(b.z + Mathf.Sin(a) * rad))); Col.Add(ring);
                }
                for (int j = 0; j < 6; j++)
                {
                    int a = i0 + 2 + j, bb = i0 + 2 + (j + 1) % 6;
                    I.Add(i0 + 1); I.Add(a); I.Add(bb);       // top cap: clockwise seen from outside in Unity space (the web->Unity z flip reverses the web sense)
                    I.Add(i0); I.Add(bb); I.Add(a);
                }
            }
            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.SetVertices(V); m.SetColors(Col); m.SetTriangles(I, 0); m.RecalculateNormals(); m.RecalculateBounds(); return m;
            }
        }

        /// <summary>Broadleaf clumps (holm oak low, beech high) 80-1350 m above the lake on slopes under 38 degrees, within +-8 km geo of the origin.
        /// Each instance is a 14-24 m wide canopy clump, so ~50k of them read as continuous forest at 2-6 km. Returns the clump count.</summary>
        static int Forest(TerrainQueries q, List<(Vector2 c, float r)> towns, Action<string, Mesh> emit)
        {
            const int Chunks = 3, MaxTotal = 55000; float half = 5400f, step = 28f; var rng = new System.Random(20261217);
            var soups = new Soup[Chunks * Chunks]; for (int i = 0; i < soups.Length; i++) soups[i] = new Soup();
            var counts = new int[soups.Length]; int total = 0; float chunk = 2 * half / Chunks;
            for (float z = -half; z < half && total < MaxTotal; z += step)
                for (float x = -half; x < half && total < MaxTotal; x += step)
                {
                    double px = x + (rng.NextDouble() - 0.5) * step, pz = z + (rng.NextDouble() - 0.5) * step; double r = rng.NextDouble(), r2 = rng.NextDouble();
                    if (q.IsWater(px, pz)) continue;
                    double h = q.HeightAt(px, pz), hr = h / S; if (hr < 80 || hr > 1350) continue;
                    double keep = hr < 250 ? 0.40 + 0.6 * (hr - 80) / 170 * 0.7 : hr < 1000 ? 0.95 : 0.95 * (1350 - hr) / 350;
                    if (r > keep) continue;
                    double gx = (q.HeightAt(px + 10, pz) - q.HeightAt(px - 10, pz)) / 20, gz = (q.HeightAt(px, pz + 10) - q.HeightAt(px, pz - 10)) / 20, sl = Math.Sqrt(gx * gx + gz * gz);
                    if (sl > 0.78) continue;                                   // > 38 degrees: bare limestone
                    if (sl > 0.55 && r2 > (0.78 - sl) / 0.23 * 0.9 + 0.1) continue;   // thin out towards the cliff band
                    bool nearTown = false; foreach (var (tc, tr) in towns) { double dx = px - tc.x, dz = pz - tc.y; double lim = hr < 200 ? tr * 1.6 : tr * 1.0; if (dx * dx + dz * dz < lim * lim) { nearTown = true; break; } }
                    if (nearTown) continue;
                    double curv = h - 0.25 * (q.HeightAt(px + 25, pz) + q.HeightAt(px - 25, pz) + q.HeightAt(px, pz + 25) + q.HeightAt(px, pz - 25)); curv /= S;   // real m: > 0 convex spur, < 0 gully
                    double hm = Math.Min(Math.Min(q.HeightAt(px + 8, pz), q.HeightAt(px - 8, pz)), Math.Min(q.HeightAt(px, pz + 8), q.HeightAt(px, pz - 8)));
                    float t = Mathf.Clamp01((float)((hr - 500) / 600));       // holm oak (dark) -> beech (fresher) -> alpine-edge
                    var baseCol = Color.Lerp(Color.Lerp(C(30, 50, 25), C(52, 78, 34), t), C(88, 104, 56), Mathf.Clamp01((float)((hr - 1050) / 300)));
                    float shade = Mathf.Clamp(1f + (float)curv * 0.025f, 0.62f, 1.22f) * (0.92f + 0.16f * (float)rng.NextDouble());
                    float rad = (7 + 5 * (float)rng.NextDouble()) * S, ht = (9 + 6 * (float)rng.NextDouble()) * S * (hr > 1100 ? 0.7f : 1f);
                    int ci = Mathf.Clamp((int)((px + half) / chunk), 0, Chunks - 1) + Chunks * Mathf.Clamp((int)((pz + half) / chunk), 0, Chunks - 1);
                    soups[ci].Crown(new Vector3((float)px, (float)Math.Min(h, hm + 2) - 0.5f, (float)pz), rad, ht, (float)rng.NextDouble() * 1.0472f, new Color(baseCol.r * shade, baseCol.g * shade, baseCol.b * shade, 1));
                    counts[ci]++; total++;
                }
            for (int i = 0; i < soups.Length; i++) if (counts[i] > 0) emit("garda forest " + i, soups[i].ToMesh("garda forest " + i));
            return total;
        }

        // ---------------------------------------------------------------- entry
        /// <summary>Adds the Garda props (towns / landmarks of the lake, forest belt within +-8 km of the spawn). add(name, mesh, lodThreshold).</summary>
        public static void Build(TerrainQueries q, GeoFrame g, Action<string, Mesh, float> add)
        {
            var town = new MeshKit(); var cyp = new MeshKit(); var land = new MeshKit(); var occ = new HashSet<long>(); var centres = new List<(Vector2 c, float r)>();
            int houses = 0, bells = 0; string log = "";
            foreach (var t in Towns) BuildTown(q, g, t, town, cyp, occ, centres, ref houses, ref bells);
            // the spawn is now in the northern fjord: the towns nearest it (drawn by ShoreBoulders.Garda with TownMesh houses) keep the forest belt off their roofs
            foreach (var (la, lo, rr) in new[] { (45.8865, 10.8410, 330f), (45.8743, 10.8750, 260f), (45.8128, 10.7917, 240f), (45.7647, 10.8085, 300f) }) centres.Add((g.ToWeb(la, lo), rr * S));
            Isola(q, g, land, cyp, new System.Random(4242), ref log);
            TorriCastle(q, g, land, ref log);
            Limonaie(q, g, land, ref log);
            add("garda towns", town.ToMesh("garda towns"), 0.0004f);
            add("garda cypress", cyp.ToMesh("garda cypress"), 0.0006f);
            add("garda landmarks", land.ToMesh("garda landmarks"), 0.0004f);
            int forest = Forest(q, centres, (n, m) => add(n, m, 0.002f));
            Debug.Log($"GardaProps: {houses} houses, {bells} campanili, {forest} forest clumps, {town.Boxes + cyp.Boxes + land.Boxes} boxes; {log}");
        }
    }
}
