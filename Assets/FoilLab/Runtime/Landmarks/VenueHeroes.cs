// VenueHeroes.cs — a venue's front-row hero landmarks, modelled in Blender (Tools/VenueBake/blender_<id>_heroes.py) and streamed from
// StreamingAssets/baked/landmarks/<id>-heroes.bytes ("FLHS", see the script's header) through FoilLabBakedStream. Each hero is authored in
// local real metres (x along its heading, y to its left, z up) at a real lat / lon, placed through GeoFrame (world = real x 0.7) on the DEM
// (or the water line), and merged per material across the venue: curtain-wall glass and punched-window precast take CityFacades sets (the
// facade shader's window grid, interior mapping and pane warble), everything else is vertex colour on the shared props material. A handful
// of draw calls for the whole front row. Each hero's keep-out box clears the OSM skyline boxes and detail triangles it replaces.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public static class VenueHeroes
    {
        const float S = (float)TerrainQueries.S;

        public sealed class Group { public string Name; public Vector3[] P, N; public int[] I; }
        public sealed class Hero { public string Name; public double Lat, Lon; public float Heading, KeepX, KeepY; public bool OnWater; public List<Group> Groups = new List<Group>(); }

        /// <summary>A hero's keep-out: an oriented box in the web frame (world m).</summary>
        public readonly struct KeepOut
        {
            public readonly Vector2 C, U, V; public readonly float Hx, Hy;
            public KeepOut(Vector2 c, Vector2 u, Vector2 v, float hx, float hy) { C = c; U = u; V = v; Hx = hx; Hy = hy; }
            public bool Contains(Vector2 p) { var d = p - C; return Mathf.Abs(Vector2.Dot(d, U)) < Hx && Mathf.Abs(Vector2.Dot(d, V)) < Hy; }
            public bool Near(Vector2 p, float pad) { var d = p - C; return Mathf.Abs(Vector2.Dot(d, U)) < Hx + pad && Mathf.Abs(Vector2.Dot(d, V)) < Hy + pad; }
            /// <summary>Share (0..1) of a polygon's area (web frame) inside the box.</summary>
            public float Overlap(Vector2[] poly)
            {
                var a = new List<Vector2>(poly.Length); foreach (var p in poly) { var d = p - C; a.Add(new Vector2(Vector2.Dot(d, U), Vector2.Dot(d, V))); }
                float whole = Area(a); if (whole < 1e-4f) return 0f;
                for (int e = 0; e < 4 && a.Count > 2; e++)
                {
                    int ax = e >> 1; float sg = (e & 1) == 0 ? 1f : -1f, lim = ax == 0 ? Hx : Hy; var o = new List<Vector2>(a.Count + 2);
                    for (int i = 0; i < a.Count; i++)
                    {
                        var p = a[i]; var q = a[(i + 1) % a.Count]; float dp = lim - sg * (ax == 0 ? p.x : p.y), dq = lim - sg * (ax == 0 ? q.x : q.y);
                        if (dp >= 0) o.Add(p);
                        if ((dp >= 0) != (dq >= 0)) o.Add(p + (q - p) * (dp / (dp - dq)));
                    }
                    a = o;
                }
                return a.Count > 2 ? Area(a) / whole : 0f;
            }
            static float Area(List<Vector2> p) { float s = 0; for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; s += a.x * b.y - b.x * a.y; } return Mathf.Abs(s) * 0.5f; }
        }

        public static string Path(string id) => "landmarks/" + id + "-heroes.bytes";

        /// <summary>The venue's hero set, or null when it has none (or the bake is missing / not streamed yet).</summary>
        public static List<Hero> Load(string id)
        {
            var d = FoilLabBakedStream.LoadSync(Path(id));
            if (d == null) return null;
            var list = Read(d);
            FoilLabBakedStream.Release(Path(id));   // the parsed copy is all that is used: do not keep the raw 100+ MB file for the session
            return list;
        }

        public static List<Hero> Read(byte[] b)
        {
            var list = new List<Hero>();
            using (var r = new BinaryReader(new MemoryStream(b)))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "FLHS") throw new InvalidDataException("not a hero bake");
                uint ver = r.ReadUInt32(); if (ver != 1 && ver != 2) throw new InvalidDataException("hero bake version");
                int nh = ver == 1 ? r.ReadByte() : r.ReadUInt16();
                for (int h = 0; h < nh; h++)
                {
                    var hero = new Hero { Name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16())), Lat = r.ReadDouble(), Lon = r.ReadDouble(), Heading = r.ReadSingle(), KeepX = r.ReadSingle(), KeepY = r.ReadSingle(), OnWater = r.ReadByte() != 0 };
                    int ng = r.ReadByte();
                    for (int g = 0; g < ng; g++)
                    {
                        var gr = new Group { Name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16())) };
                        // bulk: reinterpret the bake's little-endian bytes in place (a ReadSingle per float cost ~1 s on San Diego's heroes)
                        int nv = (int)r.ReadUInt32(); int at = (int)r.BaseStream.Position;
                        var pn = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Vector3>(new ReadOnlySpan<byte>(b, at, nv * 24));   // P0 N0 P1 N1 ...
                        gr.P = new Vector3[nv]; gr.N = new Vector3[nv];
                        for (int i = 0; i < nv; i++) { gr.P[i] = pn[2 * i]; gr.N[i] = pn[2 * i + 1]; }
                        r.BaseStream.Position = at + nv * 24;
                        int ni = (int)r.ReadUInt32(); at = (int)r.BaseStream.Position;
                        gr.I = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(new ReadOnlySpan<byte>(b, at, ni * 4)).ToArray();
                        r.BaseStream.Position = at + ni * 4;
                        hero.Groups.Add(gr);
                    }
                    list.Add(hero);
                }
                if (r.BaseStream.Position != b.Length) throw new InvalidDataException("hero bake: trailing bytes");
            }
            return list;
        }

        public static List<KeepOut> KeepOuts(List<Hero> hs, GeoFrame g)
        {
            var l = new List<KeepOut>();
            foreach (var h in hs) l.Add(new KeepOut(g.ToWeb(h.Lat, h.Lon), g.Dir(h.Heading), g.Dir(h.Heading - 90), h.KeepX * S, h.KeepY * S));
            return l;
        }

        /// <summary>Uniform grid over a keep-out list: each keep-out is registered in every cell its bounding circle (plus a pad) touches, so a point query tests a handful of boxes, not all of them.</summary>
        sealed class KeepGrid
        {
            const float Cell = 240f;
            readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>();
            static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;
            public KeepGrid(List<KeepOut> ks, float pad)
            {
                for (int i = 0; i < ks.Count; i++)
                {
                    var k = ks[i]; float r = Mathf.Sqrt(k.Hx * k.Hx + k.Hy * k.Hy) + pad;
                    int x0 = Mathf.FloorToInt((k.C.x - r) / Cell), x1 = Mathf.FloorToInt((k.C.x + r) / Cell), y0 = Mathf.FloorToInt((k.C.y - r) / Cell), y1 = Mathf.FloorToInt((k.C.y + r) / Cell);
                    for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++)
                    {
                        if (!_cells.TryGetValue(Key(x, y), out var l)) _cells[Key(x, y)] = l = new List<int>(4);
                        l.Add(i);
                    }
                }
            }
            public List<int> At(Vector2 p) => _cells.TryGetValue(Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell)), out var l) ? l : null;
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<List<KeepOut>, KeepGrid> Grids = new System.Runtime.CompilerServices.ConditionalWeakTable<List<KeepOut>, KeepGrid>();
        static KeepGrid GridOf(List<KeepOut> ks) { lock (Grids) { if (!Grids.TryGetValue(ks, out var g)) { g = new KeepGrid(ks, 0f); Grids.Add(ks, g); } return g; } }

        public static bool Inside(List<KeepOut> ks, Vector2 p)
        {
            var l = GridOf(ks).At(p); if (l == null) return false;
            for (int i = 0; i < l.Count; i++) if (ks[l[i]].Contains(p)) return true;
            return false;
        }

        /// <summary>FLSK skyline indices a hero replaces: footprint centroid in a keep-out, or the keep-out covers at least FootFrac of the footprint (a box that only pokes out of one side survived a centroid test).</summary>
        public static HashSet<int> Covered(List<KeepOut> ks, List<VenueSkyline.Building> bs)
        {
            var s = new HashSet<int>(); var padGrid = new KeepGrid(ks, 400f * S);   // a footprint's centroid is within its own half-length (<= ~400 m) of any box it overlaps
            for (int i = 0; i < bs.Count; i++)
            {
                var f = bs[i].Foot; if (f.Length == 0) continue;
                var c = Vector2.zero; foreach (var p in f) c += p;
                c /= f.Length;
                if (Inside(ks, c)) { s.Add(i); continue; }
                var cand = padGrid.At(c); if (cand == null) continue;
                float fr2 = 0f; foreach (var p in f) fr2 = Mathf.Max(fr2, (p - c).sqrMagnitude);
                float fr = Mathf.Sqrt(fr2);
                foreach (int ki in cand)
                {
                    var k = ks[ki]; float reach = fr + Mathf.Sqrt(k.Hx * k.Hx + k.Hy * k.Hy);   // bounding circles apart: no overlap, skip the clip
                    if ((c - k.C).sqrMagnitude > reach * reach) continue;
                    if (k.Overlap(f) >= FootFrac) { s.Add(i); break; }
                }
            }
            return s;
        }

        const float FootFrac = 0.2f;   // share of an FLSK footprint inside a keep-out that counts it as covered
        const float TriFrac = 0.12f;   // share of an OSM2World building's triangles (centroid in a keep-out) ... 
        const float RoofFrac = 0.2f;   // ... or of its roof area, past which the whole building is the hero's and goes
        const float BubblePad = 150f;  // real m around a keep-out within which detail triangles are grouped into buildings

        /// <summary>Drops the OSM2World buildings a hero replaces, whole. A building is the set of detail triangles (across every part) joined by shared
        /// vertices; if at least TriFrac of its triangles or RoofFrac of its roof area have their centroid in a keep-out, every one of its triangles goes.
        /// Clip() alone removed only the triangles inside the box and left the rest of a tower, podium or roof fan beside / over the hero. Run before Clip().</summary>
        public static void ClipBuildings(IList<Mesh> parts, List<KeepOut> ks)
        {
            if (ks == null || ks.Count == 0 || parts.Count == 0) return;
            float pad = BubblePad * S; var nearGrid = new KeepGrid(ks, pad * 1.5f);
            var root = new int[parts.Count][];   // root[p][t]: vertex id of triangle t's first corner, -1 outside the bubbles; each pass re-reads a part into MeshIo's shared lists (no per-part array copies kept)
            var ids = new Dictionary<long, int>(); var dsu = new List<int>();
            int Id(Vector3 v)
            {
                long q(float a) => Mathf.Clamp(Mathf.RoundToInt(a * 20f), -1048575, 1048575) + 1048576L;
                long key = (q(v.x) << 42) | (q(v.y) << 21) | q(v.z);
                if (ids.TryGetValue(key, out int id)) return id;
                id = dsu.Count; dsu.Add(id); ids[key] = id; return id;
            }
            int Find(int x) { while (dsu[x] != x) { dsu[x] = dsu[dsu[x]]; x = dsu[x]; } return x; }
            for (int p = 0; p < parts.Count; p++)
            {
                var m = parts[p]; var v = MeshIo.Verts(m); var idx = MeshIo.Tris(m);
                root[p] = new int[idx.Count / 3];
                for (int t = 0; t < idx.Count; t += 3)
                {
                    var c = (v[idx[t]] + v[idx[t + 1]] + v[idx[t + 2]]) / 3f; var w = new Vector2(c.x, -c.z); bool near = false;
                    var cl = nearGrid.At(w); if (cl != null) foreach (int ki in cl) if (ks[ki].Near(w, pad)) { near = true; break; }
                    if (!near) { root[p][t / 3] = -1; continue; }
                    int a = Id(v[idx[t]]), b = Id(v[idx[t + 1]]), d = Id(v[idx[t + 2]]);
                    int ra = Find(a), rb = Find(b), rd = Find(d); dsu[rb] = ra; dsu[Find(rd)] = ra;
                    root[p][t / 3] = a;
                }
            }
            int n = dsu.Count; var tri = new int[n]; var hit = new int[n]; var roof = new float[n]; var roofHit = new float[n];
            for (int p = 0; p < parts.Count; p++)
            {
                var v = MeshIo.Verts(parts[p]); var idx = MeshIo.Tris(parts[p]);
                for (int t = 0; t < idx.Count; t += 3)
                {
                    if (root[p][t / 3] < 0) continue;
                    int r = Find(root[p][t / 3]);
                    Vector3 a = v[idx[t]], b = v[idx[t + 1]], c = v[idx[t + 2]]; var nrm = Vector3.Cross(b - a, c - a); float len = nrm.magnitude;
                    float ra = len > 1e-9f && Mathf.Abs(nrm.y) / len > 0.7f ? Mathf.Abs(nrm.y) * 0.5f : 0f;   // horizontal triangles only: roof area
                    var cen = (a + b + c) / 3f; bool inside = Inside(ks, new Vector2(cen.x, -cen.z));
                    tri[r]++; roof[r] += ra; if (inside) { hit[r]++; roofHit[r] += ra; }
                }
            }
            for (int p = 0; p < parts.Count; p++)
            {
                var idx = MeshIo.Tris(parts[p]); List<int> keep = null;
                for (int t = 0; t < idx.Count; t += 3)
                {
                    bool gone = false;
                    if (root[p][t / 3] >= 0) { int r = Find(root[p][t / 3]); gone = hit[r] > 0 && (hit[r] >= TriFrac * tri[r] || roofHit[r] >= RoofFrac * roof[r]); }
                    if (gone && keep == null) { keep = MeshIo.Keep; keep.Clear(); for (int u = 0; u < t; u++) keep.Add(idx[u]); }
                    if (keep != null && !gone) { keep.Add(idx[t]); keep.Add(idx[t + 1]); keep.Add(idx[t + 2]); }
                }
                if (keep != null) { parts[p].SetTriangles(keep, 0); parts[p].RecalculateBounds(); }
            }
        }

        /// <summary>Drops the triangles of a Unity-frame mesh whose centroid lies in a keep-out (OSM2World detail under a hero). False when none did.</summary>
        public static bool Clip(Mesh m, List<KeepOut> ks)
        {
            var v = MeshIo.Verts(m); var idx = MeshIo.Tris(m); var keep = MeshIo.Keep; keep.Clear();
            for (int t = 0; t < idx.Count; t += 3)
            {
                var c = (v[idx[t]] + v[idx[t + 1]] + v[idx[t + 2]]) / 3f;
                if (Inside(ks, new Vector2(c.x, -c.z))) continue;   // Unity -> web
                keep.Add(idx[t]); keep.Add(idx[t + 1]); keep.Add(idx[t + 2]);
            }
            if (keep.Count == idx.Count && idx.Count > 0) return false;   // (a mesh ClipBuildings emptied reads as clipped, so the caller disposes it)
            m.SetTriangles(keep, 0); m.RecalculateBounds();
            return true;
        }

        // ---- materials ------------------------------------------------------------------------------------------------------------------
        // linear albedo of the vertex-colour groups: mid-value coastal stone and concrete, matte dark metal, naval grey, flight-deck asphalt
        static readonly Dictionary<string, Color> Flat = new Dictionary<string, Color>
        {
            ["stone"] = new Color(.42f, .39f, .34f),         // sandstone / limestone, muted so golden-hour sun does not push it to copper
            ["metal"] = new Color(.017f, .020f, .024f),      // #23272B mullions, crowns, masts
            ["concrete"] = new Color(.323f, .305f, .270f),   // #9A968E
            ["steel"] = new Color(.069f, .080f, .098f),      // #4A5058 naval grey hull
            ["deck"] = new Color(.027f, .032f, .039f),       // #2E3238 weathered asphalt
            ["paint"] = new Color(.40f, .39f, .35f),         // deck markings, kept under white so they never clip
            ["fabric"] = new Color(.78f, .78f, .76f),        // Sails Pavilion membrane: bright white sails
            ["darkglass"] = new Color(.012f, .016f, .021f),
            ["roof"] = new Color(.147f, .144f, .136f),       // tar / gravel
            ["glass"] = new Color(.045f, .085f, .115f),      // no facade library: cool blue-teal reflective glass
            ["precast"] = new Color(.45f, .40f, .33f),
            ["sand"] = new Color(.48f, .41f, .32f),          // muted beige precast (Hyatt gets its warmer cream from DowntownPalette's Hyatt override)
            ["window"] = new Color(.030f, .020f, .014f),     // Hyatt glazing: warm dark brown (~#3A2F29 against the reference), matte enough not to mirror the sky
            ["terracotta"] = new Color(.515f, .162f, .080f), // Seaport Village hip and gable roofs (~#CB8463 lit)
            ["stucco"] = new Color(.58f, .54f, .46f),        // off-white plaster (Seaport Village's brighter plaster comes from its DowntownPalette override)
            ["wood"] = new Color(.061f, .034f, .021f),       // Seaport Village dark timber
            ["foliage"] = new Color(.030f, .070f, .026f),    // waterline tree strip: dense green crowns
            ["turquoise"] = new Color(.018f, .300f, .270f),  // Hyatt roof accents: verdigris / turquoise
        };

        // a hero's facade look: (facade set, glass tint (linear, a = blend), stone tint, sky reflection, glass mask remap).
        // The packed scan masks hold stone at ~0.65-0.72 and glass at 0.88 (Glass1: all 1), so unremapped a wall is ~75 % "glass" and the
        // stone tint never shows: the remap stretches the span back to 0 .. 1 (x = stone, y = glass), z lifts the glass' Fresnel floor so a
        // pane keeps a sky reflection head-on (0.05 is near-black at midday), w adds sky fill so panes stay readable in shade. Palette:
        // Hyatt #B8AE9E sandstone and navy bands; Marriott mirrored blue; Emerald Plaza teal glass over grey-green spandrels.
        static (string set, Color glass, Color stone, float refl, Vector4 remap) Look(string hero, string group)
        {
            if (group == "window")   // Manchester Grand Hyatt glazing: the all-glass scan (every texel a pane, so every bay gets FL_Interior's rooms and the night lamps) tinted warm dark brown so the day look stays the old
            {                        // flat "window" colour (~#3A2F29); refl 0.05 + Fresnel floor 0.03 + no sky fill = a matte dark pane that mirrors little sky; stone tint = the same brown for any unmasked texel
                bool scan = CityFacades.Library.IndexOf(CityFacades.Glass1) >= 0;
                return (scan ? CityFacades.Glass1 : CityFacades.BlueGlass, new Color(.030f, .020f, .014f, 1f), new Color(.030f, .020f, .014f, 1f), 0.05f, new Vector4(0f, 1f, .03f, 0f));
            }
            if (group == "precast") return (CityFacades.Office, new Color(.016f, .031f, .056f, .95f), new Color(.60f, .56f, .48f, 1f), 0.7f, new Vector4(0f, 1f, .12f, .22f));
            if (hero.StartsWith("Emerald")) return (CityFacades.BlueGlass, new Color(.014f, .056f, .042f, 1f), new Color(.22f, .26f, .24f, .85f), 0.9f, new Vector4(0f, 1f, .18f, .30f));
            if (hero.StartsWith("Marriott"))   // mirrored blue curtain wall: the all-glass scan when it is packed, else the navy-slate set with dark blue-grey spandrels between the panes
            {
                bool scan = CityFacades.Library.IndexOf(CityFacades.Glass1) >= 0;
                return (scan ? CityFacades.Glass1 : CityFacades.BlueGlass, new Color(.028f, .048f, .074f, 1f), new Color(.07f, .09f, .12f, 1f), 1.0f, new Vector4(0f, 1f, .22f, .34f));
            }
            return (CityFacades.BlueGlass, new Color(.018f, .034f, .054f, 1f), new Color(.36f, .34f, .31f, .85f), 0.8f, new Vector4(0f, 1f, .18f, .30f));
        }

        static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
        static Material FacadeMat(Material baseMat, (string set, Color glass, Color stone, float refl, Vector4 remap) look, Vector4 flood = default)
        {
            string key = look.set + look.glass + look.stone + look.refl + look.remap + "|f" + flood;
            if (Mats.TryGetValue(key, out var m) && m != null) return m;
            int idx = CityFacades.Library.IndexOf(look.set); if (idx < 0) return null;
            m = new Material(CityFacades.Material(baseMat, idx)) { name = "hero facade " + look.set };
            m.SetColor("_FacadeGlassTint", look.glass); m.SetColor("_FacadeStoneTint", look.stone); m.SetFloat("_GlassRefl", look.refl); m.SetVector("_FacadeGlassRemap", look.remap);
            m.SetVector("_FacadePbr", new Vector4(.20f, .87f, .16f, 1));   // matte stone 0.20, glass smoothness 0.87 / metallic 0.16
            m.SetVector("_FacadeFlood", flood);   // night floodlight wash (Terrain.shader): rgb warm, a strength, 0 = off
            return Mats[key] = m;
        }

        // The solid wall groups drawn with a packed PBR set instead of a flat colour: walls (n.y < 0.5) take the set projected in world metres, roofs, coping and slab tops keep the
        // group's flat colour. Tints are calibrated so a wall lands on the group's flat palette with the texture's grain on top: tint = (target - (1 - a) * set mean * 1.15) / (a * shader luma factor).
        // sand / stone / concrete use the colored-concrete set (wall_concrete), stucco the stucco set. Set UseWallPbr = false for the old flat look.
        public static bool UseWallPbr = true;
        static readonly Dictionary<string, (string set, Color tint)> WallPbr = new Dictionary<string, (string, Color)>
        {
            ["sand"] = (CityFacades.WallConcrete, new Color(1.20f, 1.04f, .84f, .55f)),         // muted beige precast
            ["stone"] = (CityFacades.WallConcrete, new Color(.80f, .76f, .68f, .75f)),          // limestone / sandstone
            ["concrete"] = (CityFacades.WallConcrete, new Color(.616f, .611f, .569f, .75f)),     // poured grey concrete
            ["stucco"] = (CityFacades.WallStucco, new Color(1.00f, .95f, .83f, .8f)),         // off-white plaster (~.5 albedo, not paper white)
            ["seawall"] = (CityFacades.WallConcrete, new Color(.830f, .843f, .834f, .75f)),      // SanDiegoWaterfront wall faces: weathered grey concrete
        };

        /// <summary>The wall-PBR material for a flat group ("sand", "stone", "concrete", "stucco", "seawall"), or null when the set is not packed or UseWallPbr is off.</summary>
        public static Material WallMaterial(Material baseMat, string group)
        {
            if (!UseWallPbr || baseMat == null || CityFacades.Library == null || !WallPbr.TryGetValue(group, out var w)) return null;
            return FacadeMat(baseMat, (w.set, new Color(.02f, .03f, .04f, 0f), w.tint, 0.5f, new Vector4(0f, 1f, .12f, .22f)));
        }

        static bool WallPbrHero(string name) => !(name.StartsWith("USS Midway") || name.StartsWith("Maritime Museum") || name.StartsWith("North Embarcadero"));   // ships and timber piers keep their own look

        sealed class Buf { public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>(); public readonly List<Color> C = new List<Color>(); public readonly List<int> I = new List<int>(); public Material Mat; public string Name; }

        /// <summary>Places every hero and hands add() one merged mesh per material (material null: the shared props material). Returns the triangle count.</summary>
        public static int Build(List<Hero> hs, TerrainQueries q, GeoFrame g, Action<string, Mesh, float, Material> add, Material baseMat)
        {
            bool facades = baseMat != null && CityFacades.Library != null;
            var solid = new Dictionary<string, Buf>();
            var lit = facades && Application.isPlaying && FoilLabLaunch.Lake == "sandiego" ? Shader.Find("HDRP/Lit") : null;
            var bufs = new Dictionary<Material, Buf>(); var flat = new Buf { Name = "heroes" };
            var solidMat = new Dictionary<string, Material>();
            var frames = new MeshKit();
            int tris = 0;
            // Heroes are merged per material per ~700 m tile (not one bay-wide mesh per material), so the camera and every shadow cascade cull the far tiles
            const float TileM = 700f;
            var order = new List<int>(hs.Count); var tk = new long[hs.Count];
            for (int i = 0; i < hs.Count; i++)
            {
                var cc = g.ToWeb(hs[i].Lat, hs[i].Lon); tk[i] = ((long)Mathf.FloorToInt(cc.x / (TileM * S)) << 32) ^ (uint)Mathf.FloorToInt(cc.y / (TileM * S)); order.Add(i);
            }
            order.Sort((a, b) => { int d = tk[a].CompareTo(tk[b]); return d != 0 ? d : a.CompareTo(b); });
            int tileNo = 0; long curTile = long.MinValue;
            void Flush()
            {
                string sfx = " t" + tileNo++;
                foreach (var b in bufs.Values) { b.Name += sfx; Emit(b, add); }
                foreach (var b in solid.Values) { b.Name += sfx; Emit(b, add); }
                flat.Name += sfx; Emit(flat, add);
                bufs.Clear(); solid.Clear(); flat = new Buf { Name = "heroes" };
            }
            foreach (int oi in order)
            {
                var h = hs[oi];
                if (tk[oi] != curTile) { if (curTile != long.MinValue) Flush(); curTile = tk[oi]; }
                var c = g.ToWeb(h.Lat, h.Lon); var u = g.Dir(h.Heading); var v = g.Dir(h.Heading - 90);
                float baseY = h.OnWater ? 0f : Ground(q, c, u, v, h.KeepX * S * 0.8f, h.KeepY * S * 0.8f);
                var tint = CityFacades.Tint((uint)(oi * 2654435761u));
                DowntownPalette.Hero(h.Name, out var ht);   // named downtown look (Harbor Club near-black, the Grande pale blue-green, Hilton dark blue): wall multiplier + facade glass / stone tints
                if (ht != null) tint *= ht.WallMul;
                foreach (var gr in h.Groups)
                {
                    bool hyWin = gr.Name == "window" && h.Name.StartsWith("Manchester Grand Hyatt");   // the Hyatt's glazing strips go through the facade shader (lit rooms at night); other heroes' "window" stays flat
                    bool fac = facades && (gr.Name == "glass" || gr.Name == "precast" || hyWin);
                    Buf buf = flat; Color col = Flat.TryGetValue(gr.Name, out var fc) ? fc : Flat["concrete"]; Color flatCol = col;
                    var wallMat = !fac && facades && WallPbrHero(h.Name) ? WallMaterial(baseMat, gr.Name) : null;
                    if (wallMat != null) { if (!bufs.TryGetValue(wallMat, out buf)) bufs[wallMat] = buf = new Buf { Mat = wallMat, Name = "heroes " + gr.Name + " pbr" }; col = tint; }
                    if (fac)
                    {
                        var look = Look(h.Name, gr.Name);
                        if (ht != null && !hyWin) look = (look.set, ht.HasGlass ? ht.Glass : look.glass, ht.HasStone ? ht.Stone : look.stone, ht.Refl >= 0f ? ht.Refl : look.refl, look.remap);
                        var m = FacadeMat(baseMat, look, h.Name.StartsWith("Marriott Marquis") && !h.Name.Contains("Meeting") ? new Vector4(1f, .72f, .36f, .5f) : default);   // the twin towers glow gold by night (a .5: about the lit rooms' own average; raise for more glow)
                        if (m != null) { if (!bufs.TryGetValue(m, out buf)) bufs[m] = buf = new Buf { Mat = m, Name = "heroes " + m.name }; col = tint; }
                        else { buf = flat; if (hyWin) fac = false; }   // no facade set packed: the Hyatt glazing falls back to its plain HDRP/Lit group below
                    }
                    if (!fac && wallMat == null && lit != null)
                    {
                        if (!solid.TryGetValue(gr.Name, out buf))
                        {
                            if (solidMat.TryGetValue(gr.Name, out var shared)) { solid[gr.Name] = buf = new Buf { Name = shared.name, Mat = shared }; goto haveBuf; }
                            var material = new Material(lit) { name = "San Diego " + gr.Name };
                            material.SetColor("_BaseColor", col.gamma);
                            bool metal = gr.Name == "metal" || gr.Name == "steel";
                            material.SetFloat("_Metallic", metal ? 0.72f : 0f);
                            material.SetFloat("_Smoothness", gr.Name == "darkglass" ? 0.89f : gr.Name == "glass" ? 0.93f : gr.Name == "turquoise" ? 0.55f : gr.Name == "foliage" ? 0.12f : gr.Name == "window" ? 0.35f : metal ? 0.55f : gr.Name == "terracotta" ? 0.3f : 0.24f);
                            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(material);
                            solidMat[gr.Name] = material; solid[gr.Name] = buf = new Buf { Name = material.name, Mat = material };
                        }
                    }
                    haveBuf:
                    int v0 = buf.V.Count;
                    for (int i = 0; i < gr.P.Length; i++)
                    {
                        var p = gr.P[i]; var n = gr.N[i];
                        var w = c + u * (p.x * S) + v * (p.y * S); var nw = u * n.x + v * n.y;
                        buf.V.Add(new Vector3(w.x, baseY + p.z * S, -w.y));            // web -> Unity: z mirrored
                        buf.N.Add(new Vector3(nw.x, n.z, -nw.y).normalized);
                        buf.C.Add(wallMat != null && n.z >= 0.5f ? flatCol : col);   // wall PBR: roofs, coping and slab tops keep the group's flat colour
                    }
                    for (int i = 0; i < gr.I.Length; i += 3) { buf.I.Add(v0 + gr.I[i]); buf.I.Add(v0 + gr.I[i + 2]); buf.I.Add(v0 + gr.I[i + 1]); }   // and the winding flipped
                    if (fac && lit != null && !hyWin) FrameWalls(frames, buf.V, v0, gr, h.Name.StartsWith("Marriott"));
                    tris += gr.I.Length / 3;
                }
                {   // red aviation obstacle light on the roof of each crown tower (HarborLights fades it in at low sun)
                    float top = 0f; foreach (var gr in h.Groups) foreach (var pp in gr.P) top = Mathf.Max(top, pp.z);
                    foreach (var (lat, lon) in HarborLights.Crowns)
                        if (Vector2.Distance(c, g.ToWeb(lat, lon)) < HarborLights.CrownRadius) { HarborLights.Crown(new Vector3(c.x, baseY + top * S + 1.4f, c.y)); Debug.Log($"HarborLights: crown light on {h.Name} at {baseY + top * S:0} m"); break; }
                    CrownLights.Add(h, c, u, v, baseY, S);   // lit crown outlines (Marriott towers, Hyatt): fade in with the harbor lights
                }
            }
            if (curTile != long.MinValue) Flush();
            if (lit != null) Debug.Log($"San Diego facade trim: {frames.Boxes} beams");
            if (frames.Boxes > 0) add("Hotel facade frames", frames.ToMesh("Hotel facade frames"), 0.008f, null);
            return tris;
        }

        // Rectangular curtain-wall panels are triangulated. Use the lower horizontal edge
        // once per panel and the opposite corner to recover its vertical span.
        static void FrameWalls(MeshKit kit, List<Vector3> vertices, int offset, Group group, bool curved)
        {
            Vector3 Web(int index) => Vector3.Scale(vertices[offset + group.I[index]], new Vector3(1, 1, -1));
            Color trim = group.Name == "precast" ? Flat["stone"] : new Color(.115f, .135f, .15f);
            for (int i = 0; i < group.I.Length; i += 3)
            {
                for (int j = 0; j < 3; j++)
                {
                    var a = Web(i + j);
                    var b = Web(i + (j + 1) % 3);
                    var c = Web(i + (j + 2) % 3);
                    float height = c.y - a.y;
                    float width = Vector3.Distance(a, b);
                    if (height < 6 || width < 1.2f || Mathf.Abs(a.y - b.y) > 0.01f) continue;
                    var rise = Vector3.up * height;
                    if (Mathf.Min(Vector3.Distance(a + rise, c), Vector3.Distance(b + rise, c)) > 0.15f) continue;
                    int bays = Mathf.Max(1, Mathf.RoundToInt(width / (group.Name == "precast" ? 4.2f : 6.3f)));
                    for (int bay = 0; bay < bays; bay++)
                    {
                        Vector3 foot = Vector3.Lerp(a, b, (float)bay / bays);
                        kit.Beam(foot, foot + rise, curved ? .065f : .14f, trim);
                    }
                    for (float y = curved ? 2.66f : 7.98f; y < height - 0.5f; y += curved ? 2.66f : 7.98f)
                        kit.Beam(a + Vector3.up * y, b + Vector3.up * y, .105f, trim);
                    kit.Beam(a + rise, b + rise, .23f, Flat["concrete"]);
                }
            }
        }

        static void Emit(Buf b, Action<string, Mesh, float, Material> add)
        {
            if (b.I.Count == 0) return;
            var m = MeshIo.CreateC(b.Name, b.V, b.N, b.C, b.I, b.V.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16);
            add(b.Name, m, 0.0015f, b.Mat);
        }

        /// <summary>The lowest dry DEM height over a hero's footprint (a 5 x 5 grid): walls skirt below it, so nothing floats on the slope.</summary>
        static float Ground(TerrainQueries q, Vector2 c, Vector2 u, Vector2 v, float hx, float hy)
        {
            float lo = float.MaxValue;
            for (int i = -2; i <= 2; i++)
                for (int j = -2; j <= 2; j++)
                {
                    var p = c + u * (hx * i / 2f) + v * (hy * j / 2f);
                    float y = q.IsWater(p.x, p.y) ? 0.8f : (float)q.HeightAt(p.x, p.y);
                    lo = Mathf.Min(lo, y);
                }
            return lo;
        }
    }
}
