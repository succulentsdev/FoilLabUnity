// Roads, rail and park / woodland trees for a venue from Resources/Skylines/<id>-roads.bytes (Tools/VenueBake/bake_venue_roads.py).
// Road ribbons are merged per CHUNK world m, draped on TerrainQueries.HeightAt, skipping any segment over water (bridges are built elsewhere).
// Trees (library palms and shrubs) are instanced via PropInstancer: sparse in lawns, denser in woodland, and along residential streets.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FoilLab
{
    public static class VenueRoads
    {
        const float Chunk = 500f, S = (float)TerrainQueries.S, Lift = 0.28f;
        static readonly float[] Width = { 6f, 9f, 14f, 22f, 3.6f };
        static readonly Color[] Col = { new Color(.17f, .17f, .17f), new Color(.14f, .14f, .145f), new Color(.12f, .12f, .125f), new Color(.10f, .10f, .105f), new Color(.24f, .22f, .20f) };
        public static int Roads, TreesPlaced;
        const int MaxStreetTrees = 9000;
        const int MaxStreetPalmTris = 6000;

        sealed class Buf { public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Color> C = new List<Color>(); public readonly List<int> I = new List<int>(); }

        public static void Build(TerrainQueries q, string id, List<VenueHeroes.KeepOut> keep, Action<string, Mesh, float, Material> add)
        {
            var ta = Resources.Load<TextAsset>("Skylines/" + id + "-roads"); if (ta == null) return;
            using var r = new BinaryReader(new MemoryStream(ta.bytes));
            if (new string(r.ReadChars(4)) != "FLRD" || r.ReadUInt32() != 1) { Debug.LogWarning("VenueRoads: bad bake " + id); return; }
            int nr = (int)r.ReadUInt32(), np = (int)r.ReadUInt32();
            var chunks = new Dictionary<(int, int), Buf>(); var inst = PropInstancer.Ready; var rng = new System.Random(9137);
            var palms = new List<VenuePropLibrary.Prop>(); VenuePropLibrary.Prop shrub = null;
            // street and park trees: only the light palms (fan 1.8k, alt 3.4k tris). Up to ~9,000 of them, all one LOD out to 600 m: the
            // short (27k) and windmill (34k) palms made the city's trees cost ~6x as much. The waterfront promenade keeps every species.
            if (inst != null) { foreach (var p in inst.Library.ForVenue(id, VenuePropKind.Palm)) if (p.Lods[0].Triangles <= MaxStreetPalmTris) palms.Add(p); shrub = inst.Find("shrub_bush"); }
            Roads = 0; TreesPlaced = 0;
            for (int i = 0; i < nr; i++)
            {
                int cls = r.ReadByte(), n = r.ReadUInt16(); var pts = new Vector2[n];
                for (int j = 0; j < n; j++) pts[j] = new Vector2(r.ReadSingle(), r.ReadSingle());
                float w = Width[cls] * S, carry = (float)rng.NextDouble() * 30f;
                for (int j = 0; j + 1 < n; j++)
                {
                    Vector2 a = pts[j], b = pts[j + 1]; var d = b - a; float len = d.magnitude; if (len < 0.2f) continue;
                    var m = (a + b) * 0.5f; if (q.IsWater(a.x, a.y) || q.IsWater(b.x, b.y) || q.IsWater(m.x, m.y)) continue;
                    if (keep != null && VenueHeroes.Inside(keep, m)) continue;
                    var dir = d / len; var nrm = new Vector2(-dir.y, dir.x) * (w * 0.5f); var ext = dir * 0.4f;
                    var key = (Mathf.FloorToInt(m.x / Chunk), Mathf.FloorToInt(m.y / Chunk));
                    if (!chunks.TryGetValue(key, out var buf)) chunks[key] = buf = new Buf();
                    Quad(buf, q, a - ext - nrm, a - ext + nrm, b + ext + nrm, b + ext - nrm, Col[cls]); Roads++;
                    // street trees on residential and secondary streets, both sides, every ~30 m
                    if (inst != null && cls <= 1 && palms.Count > 0 && TreesPlaced < MaxStreetTrees)
                    {
                        for (carry -= len; carry < 0; carry += 30f)
                        {
                            float t = 1f + carry / len; var p = Vector2.Lerp(a, b, Mathf.Clamp01(t)); int side = (TreesPlaced & 1) == 0 ? 1 : -1;
                            p += new Vector2(-dir.y, dir.x) * side * (w * 0.5f + 2.2f * S);
                            if (q.IsWater(p.x, p.y) || (keep != null && VenueHeroes.Inside(keep, p))) continue;
                            if (rng.NextDouble() < 0.35) continue;
                            var prop = palms[rng.Next(palms.Count)];
                            inst.Add(prop, new Vector3(p.x, (float)q.HeightAt(p.x, p.y) - 0.1f, p.y), (float)rng.NextDouble() * 6.283f, Mathf.Max(prop.Height, 4f) * S * (0.6f + 0.35f * (float)rng.NextDouble()), 0f, 0f, rng.Next(PropInstancer.Buckets), PropInstancer.Palette.Foliage);
                            TreesPlaced++;
                        }
                    }
                }
            }
            int c = 0; foreach (var kv in chunks) { add("roads " + c++, ToMesh(kv.Value), 0.003f, null); }
            // parks and woodland: seeded scatter inside each polygon
            for (int i = 0; i < np && inst != null; i++)
            {
                int kind = r.ReadByte(), n = r.ReadUInt16(); var poly = new Vector2[n];
                for (int j = 0; j < n; j++) poly[j] = new Vector2(r.ReadSingle(), r.ReadSingle());
                Vector2 lo = poly[0], hi = poly[0]; foreach (var p in poly) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
                float area = Mathf.Abs(Area(poly)); float per = kind == 1 ? 90f * S * S : 420f * S * S; int want = Mathf.Min(400, Mathf.CeilToInt(area / per));
                for (int tries = 0, got = 0; tries < want * 6 && got < want; tries++)
                {
                    var p = new Vector2(Mathf.Lerp(lo.x, hi.x, (float)rng.NextDouble()), Mathf.Lerp(lo.y, hi.y, (float)rng.NextDouble()));
                    if (!Inside(poly, p) || q.IsWater(p.x, p.y) || (keep != null && VenueHeroes.Inside(keep, p))) continue;
                    bool bush = shrub != null && (kind == 1 ? rng.NextDouble() < 0.45 : rng.NextDouble() < 0.25);
                    var prop = bush ? shrub : palms.Count > 0 ? palms[rng.Next(palms.Count)] : null; if (prop == null) continue;
                    float h = bush ? shrub.Height * S * (0.9f + 0.8f * (float)rng.NextDouble()) : Mathf.Max(prop.Height, 4f) * S * (0.7f + 0.5f * (float)rng.NextDouble());
                    inst.Add(prop, new Vector3(p.x, (float)q.HeightAt(p.x, p.y) - 0.1f, p.y), (float)rng.NextDouble() * 6.283f, h, 0f, 0f, rng.Next(PropInstancer.Buckets), PropInstancer.Palette.Foliage);
                    got++; TreesPlaced++;
                }
            }
            Debug.Log($"VenueRoads({id}): {Roads} road segments in {chunks.Count} chunks, {np} parks, {TreesPlaced} trees");
        }

        static void Quad(Buf b, TerrainQueries q, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color c)
        {
            int s = b.V.Count;
            foreach (var p in new[] { p0, p1, p2, p3 }) { b.V.Add(new Vector3(p.x, (float)q.HeightAt(p.x, p.y) + Lift, -p.y)); b.C.Add(c); }   // web -> Unity: z mirrored
            var v = b.V; float cr = Vector3.Cross(v[s + 1] - v[s], v[s + 2] - v[s]).y;
            if (cr >= 0) { b.I.Add(s); b.I.Add(s + 1); b.I.Add(s + 2); b.I.Add(s); b.I.Add(s + 2); b.I.Add(s + 3); }
            else { b.I.Add(s); b.I.Add(s + 2); b.I.Add(s + 1); b.I.Add(s); b.I.Add(s + 3); b.I.Add(s + 2); }
        }

        static Mesh ToMesh(Buf b)
        {
            var m = new Mesh { name = "roads", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(b.V); m.SetColors(b.C); var n = new List<Vector3>(b.V.Count); for (int i = 0; i < b.V.Count; i++) n.Add(Vector3.up);
            m.SetNormals(n); m.SetTriangles(b.I, 0); m.RecalculateBounds(); return m;
        }

        static float Area(Vector2[] p) { float a = 0; for (int i = 0; i < p.Length; i++) { var u = p[i]; var v = p[(i + 1) % p.Length]; a += u.x * v.y - v.x * u.y; } return a * 0.5f; }
        static bool Inside(Vector2[] p, Vector2 t)
        {
            bool c = false;
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                if ((p[i].y > t.y) != (p[j].y > t.y) && t.x < (p[j].x - p[i].x) * (t.y - p[i].y) / (p[j].y - p[i].y) + p[i].x) c = !c;
            return c;
        }
    }
}
