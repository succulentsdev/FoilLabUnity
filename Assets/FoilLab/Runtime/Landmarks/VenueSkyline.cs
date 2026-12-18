// VenueSkyline.cs — a venue's real waterfront skyline: OSM building footprints + heights baked by Tools/VenueBake/bake_venue_buildings.py
// into Resources/Skylines/<id>.bytes ("FLSK", web frame, world m), grounded on the DEM and extruded here into vertex-coloured meshes
// merged per CHUNK world m square (a few dozen draw calls for thousands of buildings, each chunk culled by its own LODGroup).
// Grounding: walls start SKIRT m below the lowest DEM sample of the footprint (no floating on slopes, no gap at the shore), the roof
// sits at the footprint's mean ground + height x 0.7. Footprints over water (piers, wharves) stand on a deck 0.8 m above the sea.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public static class VenueSkyline
    {
        public const float Chunk = 500f, Skirt = 1.5f, S = (float)TerrainQueries.S;
        public sealed class Building { public Vector2[] Foot; public float Height, MinHeight; public Color32 Colour; }

        /// <summary>Resources/Skylines/&lt;id&gt; bytes, or null.</summary>
        public static byte[] Load(string id)
        {
            var t = Resources.Load<TextAsset>("Skylines/" + id); if (t == null) return null;
            var b = t.bytes; Resources.UnloadAsset(t);   // the asset's native copy is not needed once the bytes are out; the next load reads it again
            return b;
        }

        public static List<Building> Read(byte[] b)
        {
            var list = new List<Building>();
            using (var r = new BinaryReader(new MemoryStream(b)))
            {
                if (new string(r.ReadChars(4)) != "FLSK") throw new InvalidDataException("not a skyline bake");
                if (r.ReadUInt32() != 1) throw new InvalidDataException("skyline bake version");
                int n = (int)r.ReadUInt32();
                for (int i = 0; i < n; i++)
                {
                    int k = r.ReadUInt16(); var bd = new Building { Height = r.ReadSingle(), MinHeight = r.ReadSingle(), Colour = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), 255), Foot = new Vector2[k] };
                    int at = (int)r.BaseStream.Position;   // bulk: the footprint's little-endian float pairs straight out of the bake's bytes
                    System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Vector2>(new System.ReadOnlySpan<byte>(b, at, k * 8)).CopyTo(bd.Foot);
                    r.BaseStream.Position = at + k * 8;
                    list.Add(bd);
                }
                if (r.BaseStream.Position != b.Length) throw new InvalidDataException("skyline bake: trailing bytes");
            }
            return list;
        }

        // linear albedo palettes for buildings with no OSM colour: low-rise by venue, then concrete mid-rise, glass towers
        static readonly Dictionary<string, Color[]> LowRise = new Dictionary<string, Color[]>
        {
            ["sandiego"] = new[] { new Color(.52f, .46f, .36f), new Color(.45f, .42f, .38f), new Color(.58f, .55f, .50f), new Color(.40f, .30f, .22f) },   // stucco, adobe tile
            ["auckland"] = new[] { new Color(.50f, .50f, .48f), new Color(.35f, .36f, .37f), new Color(.55f, .53f, .48f), new Color(.30f, .22f, .18f) },  // weatherboard villas
            ["newport"] = new[] { new Color(.52f, .52f, .50f), new Color(.30f, .32f, .33f), new Color(.38f, .33f, .27f), new Color(.24f, .12f, .09f) },   // clapboard, shingle, brick
            ["solent"] = new[] { new Color(.50f, .48f, .44f), new Color(.28f, .14f, .10f), new Color(.42f, .40f, .36f), new Color(.56f, .55f, .52f) },    // render, red brick
            ["kiel"] = new[] { new Color(.30f, .12f, .08f), new Color(.40f, .36f, .31f), new Color(.24f, .10f, .07f), new Color(.48f, .46f, .42f) },      // north German klinker brick
        };
        static readonly Color Concrete = new Color(.34f, .33f, .31f), Glass = new Color(.11f, .14f, .18f), GlassLight = new Color(.20f, .25f, .30f);

        /// <summary>Roofs read cartoonish when saturated (teal pyramids, orange tile) under golden hour: pull ~35 % of the chroma and ~25 % of the value.</summary>
        static Color MuteRoof(Color c)
        {
            float l = c.r * .2126f + c.g * .7152f + c.b * .0722f;
            return new Color(Mathf.Lerp(c.r, l, .35f) * .75f, Mathf.Lerp(c.g, l, .35f) * .75f, Mathf.Lerp(c.b, l, .35f) * .75f, 1f);
        }

        static Color Pick(string venue, Building b, int i)
        {
            if (b.Colour.r + b.Colour.g + b.Colour.b > 0) return ((Color)b.Colour).linear;
            uint h = (uint)(i * 2654435761u) ^ (uint)(b.Foot[0].x * 31 + b.Foot[0].y * 17);
            if (b.Height > 60) return (h & 1) == 0 ? Glass : GlassLight;
            if (b.Height > 25) return (h & 3) == 0 ? Glass : Concrete;
            var p = LowRise.TryGetValue(venue, out var pal) ? pal : LowRise["sandiego"];
            return p[(int)(h >> 3) % p.Length];
        }

        sealed class Buf { public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Vector3> N = new List<Vector3>(); public readonly List<Color> C = new List<Color>(); public readonly List<int> I = new List<int>(); public int Count; }

        /// <summary>One mesh per chunk (Unity world). Buildings whose footprint is degenerate, or listed in skip (drawn by
        /// VenueDetail instead), are left out; the rest keep the colours they have without the skip.</summary>
        public static List<Mesh> Build(TerrainQueries q, List<Building> bs, string venue, ICollection<int> skip = null)
        {
            var l = new List<Mesh>(); foreach (var (m, _) in BuildFacades(q, bs, venue, skip, false)) l.Add(m); return l;
        }

        /// <summary>As Build, but per chunk AND facade set: (mesh, CityFacadeLibrary entry index). With facades on (and a library packed) walls
        /// carry a +-10 % tint and roofs a flat gravel colour, and the mesh is drawn with CityFacades.Material(index); index -1 = the old
        /// vertex-colour look on the props material.</summary>
        public static List<(Mesh mesh, int facade)> BuildFacades(TerrainQueries q, List<Building> bs, string venue, ICollection<int> skip = null, bool facades = true, GeoFrame? g = null)
        {
            var chunks = new Dictionary<(int, int, int), Buf>();
            for (int bi = 0; bi < bs.Count; bi++)
            {
                if (skip != null && skip.Contains(bi)) continue;
                var b = bs[bi]; var f = b.Foot; if (f.Length < 3) continue;
                float area = 0; for (int i = 0; i < f.Length; i++) { var a = f[i]; var c = f[(i + 1) % f.Length]; area += a.x * c.y - c.x * a.y; }
                if (Mathf.Abs(area) < 1e-2f) continue;
                if (area > 0) { f = (Vector2[])f.Clone(); Array.Reverse(f); }   // web-frame (x, z) area < 0: up-facing roof, outward walls (-dz, dx)
                float gMin = float.MaxValue, gSum = 0; Vector2 cen = Vector2.zero; int water = 0;
                foreach (var p in f)
                {
                    float h = (float)q.HeightAt(p.x, p.y); if (q.IsWater(p.x, p.y)) { water++; h = 0.8f; }
                    gMin = Mathf.Min(gMin, h); gSum += h; cen += p;
                }
                cen /= f.Length; float gMean = gSum / f.Length;
                if (venue == "sandiego" && water * 5 >= f.Length * 2 && b.Height >= 4f) continue;   // a block standing 40 %+ out in the bay is an OSM pier / dock outline, not a building: it read as a stray box on the water
                float bot = b.MinHeight > 0 ? gMean + b.MinHeight * S : gMin - Skirt, top = gMean + b.Height * S;
                if (water == f.Length) bot = Mathf.Min(bot, -1.5f);   // pier pilings reach into the water
                if (!(top > bot + 0.5f) || float.IsNaN(top) || float.IsNaN(bot)) continue;
                uint fh = CityFacades.Hash(cen.x, cen.y, bi);
                // sandiego with facades: a downtown / shore box takes a punched-window or glass set by its palette (DowntownPalette.Tower, same threshold as the detail skin) instead of
                // CityFacades.Pick's flat wall_* / brick low-rise sets, which have no panes and so no lit rooms at night; shorter or OSM-coloured boxes keep Pick
                bool twr = false, twrGlass = false; Color twrPal = default;
                if (facades && venue == "sandiego" && g.HasValue && b.Colour.r + b.Colour.g + b.Colour.b == 0)
                    twr = DowntownPalette.Tower(g.Value, cen, b.Height, (uint)bi, out twrPal, out twrGlass, out _, out _);
                int fac = !facades ? -1 : twr ? CityFacades.PickTower(twrGlass, b.Height, fh) : CityFacades.Pick(b.Height, fh);
                var key = (Mathf.FloorToInt(cen.x / Chunk), Mathf.FloorToInt(cen.y / Chunk), fac);
                if (!chunks.TryGetValue(key, out var buf)) chunks[key] = buf = new Buf();
                var col = Pick(venue, b, bi); var roof = col * 0.72f; roof.a = 1; var foot = col * 0.55f; foot.a = 1;
                if (fac >= 0) { col = foot = roof = CityFacades.Tint(fh, fac); }
                if (twr && fac >= 0) { col = foot = roof = CityFacades.Tint(fh, fac) * DowntownPalette.Mul(twrPal); col.a = foot.a = roof.a = 1f; }
                else if (venue == "sandiego" && g.HasValue && b.Colour.r + b.Colour.g + b.Colour.b == 0 && DowntownPalette.Box(g.Value, cen, b.Height, bi, out var pal))
                {   // downtown towers: mixed white / glass / dark palette (facade tint multiplier, or the plain colour without a library)
                    if (fac >= 0) { col = foot = roof = CityFacades.Tint(fh, fac) * DowntownPalette.Mul(pal); col.a = foot.a = roof.a = 1f; }
                    else { col = pal; roof = pal * 0.8f; foot = pal * 0.55f; roof.a = foot.a = 1f; }
                }
                roof = MuteRoof(roof);
                // silhouette: towers step back near the top, every roof edge gets a dark cornice cap and the roof a mechanical penthouse
                // (cap and penthouse on the matte vertex-colour chunk, so they never take the facade's windows); low-rise stays a plain box
                bool tower = b.Height >= 25f && water == 0 && b.MinHeight <= 0;
                float topMain = top; Vector2[] tier = null;
                if (tower && b.Height >= 45f && ((fh >> 12) & 3) != 0)
                {
                    topMain = top - b.Height * S * (0.08f + ((fh >> 14) & 7) / 7f * 0.10f);
                    tier = Scale(f, cen, 0.78f - ((fh >> 17) & 3) * 0.04f);
                }
                Prism(buf, f, bot, topMain, foot, col, roof);
                if (tier != null) Prism(buf, tier, topMain, top, col, col, roof);
                if (tower)
                {
                    if (!chunks.TryGetValue((key.Item1, key.Item2, -1), out var trim)) chunks[(key.Item1, key.Item2, -1)] = trim = new Buf();
                    Prism(trim, Scale(f, cen, 1f + 0.35f / Mathf.Max(Radius(f, cen), 1f)), topMain - 0.45f, topMain + 0.3f, Cornice, Cornice, Cornice);
                    var top0 = tier ?? f;
                    if (tier != null) Prism(trim, Scale(tier, cen, 1f + 0.3f / Mathf.Max(Radius(tier, cen), 1f)), top - 0.4f, top + 0.25f, Cornice, Cornice, Cornice);
                    Penthouse(trim, top0, cen, top + (tier != null ? 0.25f : 0.3f), fh);
                    trim.Count++;
                }
                buf.Count++;
            }
            var meshes = new List<(Mesh, int)>();
            foreach (var kv in chunks)
            {
                var buf = kv.Value; if (buf.Count == 0) continue;
                int nv = buf.V.Count, ni = buf.I.Count; var vs = MeshIo.ScratchC(nv); var idx = MeshIo.ScratchIdx(ni);   // interleaved scratch, one vertex buffer upload per mesh
                for (int i = 0; i < nv; i++) { var p = buf.V[i]; vs[i].P = new Vector3(p.x, p.y, -p.z); var m = buf.N[i]; vs[i].N = new Vector3(m.x, m.y, -m.z); vs[i].C = buf.C[i]; }   // web -> Unity: z mirrored
                for (int i = 0; i < ni; i += 3) { idx[i] = buf.I[i]; idx[i + 1] = buf.I[i + 2]; idx[i + 2] = buf.I[i + 1]; }      // and the winding flipped
                var mesh = MeshIo.CreateC($"skyline {kv.Key.Item1},{kv.Key.Item2}" + (kv.Key.Item3 >= 0 ? $" f{kv.Key.Item3}" : "") + $" ({buf.Count})", nv, ni, IndexFormat.UInt32);
                meshes.Add((mesh, kv.Key.Item3));
            }
            return meshes;
        }

        static readonly Color Cornice = new Color(.035f, .037f, .04f), Plant = new Color(.20f, .20f, .19f), PlantRoof = new Color(.12f, .12f, .115f);

        /// <summary>Extruded footprint (web x, z, signed area &lt; 0): walls from y0 to y1 (foot colour at the bottom), an ear-clipped roof.</summary>
        static void Prism(Buf buf, Vector2[] f, float y0, float y1, Color foot, Color col, Color roof)
        {
            for (int i = 0; i < f.Length; i++)   // walls: darker at the foot (cheap contact shade)
            {
                var a = f[i]; var c = f[(i + 1) % f.Length]; var d = c - a; if (d.sqrMagnitude < 1e-4f) continue;
                var n = new Vector3(-d.y, 0, d.x).normalized; int v0 = buf.V.Count;
                buf.V.Add(new Vector3(a.x, y0, a.y)); buf.V.Add(new Vector3(c.x, y0, c.y)); buf.V.Add(new Vector3(c.x, y1, c.y)); buf.V.Add(new Vector3(a.x, y1, a.y));
                for (int k = 0; k < 4; k++) buf.N.Add(n);
                buf.C.Add(foot); buf.C.Add(foot); buf.C.Add(col); buf.C.Add(col);
                buf.I.Add(v0); buf.I.Add(v0 + 1); buf.I.Add(v0 + 2); buf.I.Add(v0); buf.I.Add(v0 + 2); buf.I.Add(v0 + 3);
            }
            int r0 = buf.V.Count;
            foreach (var p in f) { buf.V.Add(new Vector3(p.x, y1, p.y)); buf.N.Add(Vector3.up); buf.C.Add(roof); }
            foreach (int t in EarClip(f)) buf.I.Add(r0 + t);
        }

        static Vector2[] Scale(Vector2[] f, Vector2 c, float k) { var r = new Vector2[f.Length]; for (int i = 0; i < f.Length; i++) r[i] = c + (f[i] - c) * k; return r; }
        static float Radius(Vector2[] f, Vector2 c) { float r = 0; foreach (var p in f) r = Mathf.Max(r, Vector2.Distance(p, c)); return r; }

        /// <summary>Rooftop plant: a matte box (or two) square to the footprint's longest edge, 3-5.5 m tall (real), about a third of the roof.</summary>
        static void Penthouse(Buf buf, Vector2[] f, Vector2 c, float y, uint h)
        {
            Vector2 e = Vector2.right; float best = 0;
            for (int i = 0; i < f.Length; i++) { var d = f[(i + 1) % f.Length] - f[i]; if (d.sqrMagnitude > best) { best = d.sqrMagnitude; e = d.normalized; } }
            var p = new Vector2(-e.y, e.x); float ea = 0, pa = 0;
            foreach (var v in f) { ea = Mathf.Max(ea, Mathf.Abs(Vector2.Dot(v - c, e))); pa = Mathf.Max(pa, Mathf.Abs(Vector2.Dot(v - c, p))); }
            float hx = Mathf.Clamp(ea * (0.26f + ((h >> 20) & 3) * 0.05f), 1.2f, 9f), hy = Mathf.Clamp(pa * 0.36f, 1.2f, 7f), ht = (3f + ((h >> 22) & 7) * 0.35f) * S;
            var off = e * (ea * 0.12f * ((((h >> 25) & 1) == 0) ? 1 : -1));
            PlantBox(buf, c + off, e, p, hx, hy, y, y + ht);
            if (((h >> 26) & 3) == 0) PlantBox(buf, c - e * ea * 0.42f, e, p, hx * 0.35f, hy * 0.6f, y, y + ht * 0.7f);   // elevator overrun
        }

        static void PlantBox(Buf buf, Vector2 c, Vector2 e, Vector2 p, float hx, float hy, float y0, float y1)
        {
            var ring = new[] { c - e * hx - p * hy, c - e * hx + p * hy, c + e * hx + p * hy, c + e * hx - p * hy };   // signed area < 0 (web x, z)
            float a = 0; for (int i = 0; i < 4; i++) { var u = ring[i]; var w = ring[(i + 1) % 4]; a += u.x * w.y - w.x * u.y; }
            if (a > 0) Array.Reverse(ring);
            Prism(buf, ring, y0, y1, Plant, Plant, PlantRoof);
        }

        /// <summary>Ear clipping of a simple polygon (web x, z with signed area &lt; 0). Falls back to a fan if it runs out of ears.</summary>
        public static List<int> EarClip(Vector2[] p)
        {
            var tri = new List<int>(); var idx = new List<int>(); for (int i = 0; i < p.Length; i++) idx.Add(i);
            float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
            bool Inside(Vector2 x, Vector2 a, Vector2 b, Vector2 c) => Cross(a, b, x) <= 0 && Cross(b, c, x) <= 0 && Cross(c, a, x) <= 0;
            int guard = 0;
            while (idx.Count > 3 && guard++ < p.Length * p.Length)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    if (Cross(p[ia], p[ib], p[ic]) >= 0) continue;   // reflex (or flat) for this winding
                    bool ear = true;
                    foreach (int j in idx) if (j != ia && j != ib && j != ic && Inside(p[j], p[ia], p[ib], p[ic])) { ear = false; break; }
                    if (!ear) continue;
                    tri.Add(ia); tri.Add(ib); tri.Add(ic); idx.RemoveAt(i); clipped = true; break;
                }
                if (!clipped) break;
            }
            for (int i = 1; i + 1 < idx.Count; i++) { tri.Add(idx[0]); tri.Add(idx[i]); tri.Add(idx[i + 1]); }
            return tri;
        }
    }
}
