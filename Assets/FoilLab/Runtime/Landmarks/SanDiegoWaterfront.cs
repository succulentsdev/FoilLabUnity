// SanDiegoWaterfront.cs — the Embarcadero / Harbor Drive foreground for San Diego Bay: a light concrete seawall with a rail along the DEM's
// own water edge, a narrow band of dark riprap at the waterline in front of it, and California fan palms lining Harbor Drive and the bayfront
// parks. The edge is found, not drawn: a corridor of points along Harbor Drive (real lat / lon) is pushed bay-ward until the DEM turns to
// water. Palms keep off water, the shore, every skyline footprint and the hero keep-outs. All of it is vertex colour on the shared props
// material, merged per CHUNK world m (one draw call per chunk and layer, each culled by its own LODGroup), deterministic in its seeds.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class SanDiegoWaterfront
    {
        const float S = (float)TerrainQueries.S, Chunk = 600f;
        // Harbor Drive, north to south (the inland side of the bayfront promenade), and the compass bearing that points at the bay there
        static readonly (double lat, double lon, double bay)[] Corridor =
        {
            (32.7262, -117.1738, 268), (32.7215, -117.1736, 268), (32.7180, -117.1735, 268), (32.7150, -117.1734, 268), (32.7122, -117.1738, 262),
            (32.7104, -117.1724, 225), (32.7092, -117.1706, 215), (32.7082, -117.1688, 210), (32.7070, -117.1668, 215), (32.7052, -117.1642, 215),
            (32.7036, -117.1612, 215), (32.7022, -117.1580, 210),
        };
        static readonly Color Seawall = new Color(.42f, .41f, .39f), Rail = new Color(.03f, .035f, .04f), Trunk = new Color(.13f, .105f, .08f), Boot = new Color(.09f, .075f, .05f);
        static readonly Color[] Rock = { new Color(.045f, .043f, .040f), new Color(.065f, .060f, .055f), new Color(.035f, .036f, .038f) };
        static readonly Color[] Frond = { new Color(.055f, .095f, .035f), new Color(.075f, .11f, .04f), new Color(.05f, .08f, .04f) };

        public static int Palms { get; private set; }
        public static int Rocks { get; private set; }

        public static void Build(TerrainQueries q, GeoFrame g, List<VenueHeroes.KeepOut> keep, List<VenueSkyline.Building> bs, Action<string, Mesh, float, Material> add, Material baseMat = null)
        {
            var shore = new Dictionary<(int, int), MeshKit>(); var palms = new Dictionary<(int, int), MeshKit>();
            var walls = new Dictionary<(int, int), MeshKit>(); var wallMat = VenueHeroes.WallMaterial(baseMat, "seawall");   // the seawall's wall faces on the packed colored-concrete PBR (flat colour when it is not packed)
            MeshKit At(Dictionary<(int, int), MeshKit> d, Vector2 p) { var key = (Mathf.FloorToInt(p.x / Chunk), Mathf.FloorToInt(p.y / Chunk)); if (!d.TryGetValue(key, out var k)) d[key] = k = new MeshKit(); return k; }
            var occ = new Occupancy(bs);
            var rng = new System.Random(4117); Palms = Rocks = 0;
            // authored palms (VenuePropLibrary palm_fan / palm_alt, instanced) when imported; the procedural fan palm is the fallback
            var inst = PropInstancer.Ready; var palmList = new List<VenuePropLibrary.Prop>(); if (inst != null) foreach (var pr in inst.Library.ForVenue("sandiego", VenuePropKind.Palm)) { if (pr.Lods[0].Triangles <= 60000) palmList.Add(pr); }   // palm_tall (366k tris) is too heavy to repeat along the waterfront   // every imported palm variant
            bool libPalms = palmList.Count > 0;
            var riprap = SurfaceMesh.For("shore_riprap", "sandiego", out var ripMat);
            void PlacePalm(Vector2 pp, float py)
            {
                if (!libPalms) { Palm(At(palms, pp), pp, py, rng); return; }
                var prop = palmList[rng.Next(palmList.Count)];
                float h = Mathf.Max(prop.Height, 4f) * S * (0.8f + 0.45f * (float)rng.NextDouble());   // the windmill palm source is a 1.3 m model: grown to a 4 m ornamental
                inst.Add(prop, new Vector3(pp.x, py - 0.1f, pp.y), (float)rng.NextDouble() * 6.283f, h, 0f, 0f, rng.Next(PropInstancer.Buckets), PropInstancer.Palette.Foliage);
            }

            // ---- the water edge along the corridor --------------------------------------------------------------------------------------
            var edge = new List<(Vector2 p, Vector2 bay, bool ok)>();
            for (int s = 0; s + 1 < Corridor.Length; s++)
            {
                var a = g.ToWeb(Corridor[s].lat, Corridor[s].lon); var b = g.ToWeb(Corridor[s + 1].lat, Corridor[s + 1].lon);
                float len = Vector2.Distance(a, b); int n = Mathf.Max(1, Mathf.CeilToInt(len / 5f));
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)n; var p = Vector2.Lerp(a, b, t);
                    var bay = g.Dir(Mathf.LerpAngle((float)Corridor[s].bay, (float)Corridor[s + 1].bay, t)).normalized;
                    edge.Add(FindEdge(q, p, bay));
                }
            }

            // The outer edge of Marina Park North faces the channel, across the basin from Harbor Drive.
            int parkStart = edge.Count;
            edge.Add(default);
            for (int j = 0; j <= 68; j++)
            {
                double latitude = 32.70842 - j * 0.00004;
                double longitude = -117.16955 + Math.Max(0, 32.70725 - latitude) * 1.63;
                edge.Add(FindEdge(q, g.ToWeb(latitude, longitude), g.Dir(latitude > 32.70725 ? 270 : 223)));
            }

            // ---- seawall, rail, riprap ----------------------------------------------------------------------------------------------------
            for (int i = 0; i + 1 < edge.Count; i++)
            {
                var (e0, bay0, ok0) = edge[i]; var (e1, _, ok1) = edge[i + 1];
                if (!ok0 || !ok1) continue;
                var d = e1 - e0; float L = d.magnitude; if (L < 0.5f || L > 12f) continue;   // a pier root or basin mouth: leave the gap
                var mid = (e0 + e1) * 0.5f; var land = mid - bay0 * 1.2f;
                if (keep != null && VenueHeroes.Inside(keep, mid) && VenueHeroes.Inside(keep, land)) continue;
                float yaw = Mathf.Atan2(d.y, d.x); var k = At(shore, mid);
                float top = Mathf.Max((float)q.HeightAt(land.x, land.y), 1.4f) + 0.5f;
                if (i % 3 == 0 && !(keep != null && VenueHeroes.Inside(keep, land)))
                {   // an Embarcadero lamp post every ~15 m behind the rail: a dark pole and (at low sun) a warm amber light, via HarborLights
                    var lp = land - bay0 * 0.4f; k.Beam(new Vector3(lp.x, top, lp.y), new Vector3(lp.x, top + 3.6f, lp.y), 0.06f, Rail);
                    HarborLights.Lamp(new Vector3(lp.x, top + 3.75f, lp.y));
                }
                // A tide-stained apron, rubber rubbing strips and pilings break up the concrete face.
                var face = mid + bay0 * 0.22f;
                k.BoxYaw(new Vector3(face.x, 0.08f, face.y), yaw, new Vector3(L * 0.52f, 0.54f, 0.31f), Rock[i % Rock.Length]);
                if (i % 2 == 0)
                {
                    var post = mid + bay0 * 0.62f;
                    k.BoxYaw(new Vector3(post.x, top * 0.46f, post.y), yaw, new Vector3(0.18f, top * 0.62f, 0.2f), Trunk);
                    k.BoxYaw(new Vector3(post.x, top * 1.08f, post.y), yaw, new Vector3(0.21f, 0.08f, 0.23f), Seawall);
                }
                if (i % 4 == 2 && !(keep != null && VenueHeroes.Inside(keep, land)))
                {   // a second, staggered row of promenade lamps ~6 m inland (every 20 m, offset from the rail row): the dense warm string seen from the water
                    var lp2 = land - bay0 * 6f; if (!q.IsWater(lp2.x, lp2.y) && !occ.Hit(lp2, 1f)) HarborLights.Lamp(new Vector3(lp2.x, top + 3.4f, lp2.y));
                }
                if (i > parkStart)
                {
                    var walk = mid - bay0 * 2.8f;
                    k.BoxYaw(new Vector3(walk.x, top - 0.23f, walk.y), yaw, new Vector3(L * 0.53f, 0.22f, 2.45f), Seawall * 0.78f);
                    var lawn = mid - bay0 * 6.4f;
                    float y = (float)q.HeightAt(lawn.x, lawn.y);
                    if (y > 0.25f && !occ.Hit(lawn, 2f))
                    {
                        k.BoxYaw(new Vector3(lawn.x, y, lawn.y), yaw, new Vector3(L * 0.54f, 0.52f, 1.7f), Frond[i % Frond.Length]);
                        if (i % 7 == 0) PlacePalm(lawn, y);
                    }
                }
                var wc = mid - bay0 * 0.55f;
                var rubber = mid + bay0 * .14f;
                k.BoxYaw(new Vector3(rubber.x, top * .68f, rubber.y), yaw, new Vector3(L * .51f, .09f, .13f), Rail);
                k.BoxYaw(new Vector3(rubber.x, .62f, rubber.y), yaw, new Vector3(L * .51f, .19f, .1f), Seawall * .32f);
                if (i % 6 == 0)
                {
                    var ladder = mid + bay0 * .86f;
                    var step = new Vector3(d.x, 0, d.y).normalized * .31f;
                    var origin = new Vector3(ladder.x, 0, ladder.y);
                    for (int side = -1; side <= 1; side += 2)
                        k.Beam(origin + step * side, origin + step * side + Vector3.up * (top + .55f), .045f, Rail);
                    for (float y = .3f; y < top; y += .34f)
                        k.Beam(origin - step + Vector3.up * y, origin + step + Vector3.up * y, .032f, Rail);
                }
                float wallShade = .9f + .03f * (i % 5);   // PBR wall: the vertex colour is a +-5 % shade per segment (about 1), flat fallback: the old darker grey
                (wallMat != null ? At(walls, wc) : k).BoxYaw(new Vector3(wc.x, (top - 2.2f) * 0.5f, wc.y), yaw, new Vector3(L * 0.5f + 0.05f, (top + 2.2f) * 0.5f, 0.55f), wallMat != null ? new Color(wallShade, wallShade, wallShade, 1f) : Seawall * (.51f + .025f * (i % 5)));   // wall face from 2.2 m under the water
                k.BoxYaw(new Vector3(wc.x, top + 0.06f, wc.y), yaw, new Vector3(L * 0.5f + 0.05f, 0.06f, 0.7f), Seawall * 1.05f);                 // coping
                var rc = mid - bay0 * 0.35f;
                k.Beam(new Vector3(rc.x - d.x * 0.5f, top + 0.75f, rc.y - d.y * 0.5f), new Vector3(rc.x + d.x * 0.5f, top + 0.75f, rc.y + d.y * 0.5f), 0.03f, Rail);
                if ((i & 1) == 0) k.Beam(new Vector3(rc.x, top, rc.y), new Vector3(rc.x, top + 0.75f, rc.y), 0.03f, Rail);
                // riprap: a band of dark rocks 0-4 m out from the wall foot, half awash
                if (riprap != null)
                {   // a sloped riprap blanket from the wall foot down into the water on the library's shared PBR surface
                    Vector3 R(Vector2 e, float outw) { var pp = e + bay0 * outw; return new Vector3(pp.x, Mathf.Max(0.55f - outw * 0.5f, -1.6f), pp.y); }
                    riprap.Quad(R(e0, -0.2f), R(e1, -0.2f), R(e1, 3.4f), R(e0, 3.4f), d);
                    continue;
                }
                int nr = 1 + (int)(L / 1.6f);
                for (int r = 0; r < nr; r++)
                {
                    float along = (float)rng.NextDouble(), outw = 0.3f + (float)rng.NextDouble() * 2.6f, sz = 0.35f + (float)rng.NextDouble() * 0.55f;
                    var rp = e0 + d * along + bay0 * outw; if (!q.IsWater(rp.x, rp.y)) continue;
                    var rot = Quaternion.Euler((float)rng.NextDouble() * 50f - 25f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 50f - 25f);
                    k.Box(new Vector3(rp.x, -0.15f + sz * 0.2f - outw * 0.12f, rp.y), rot * Vector3.right, rot * Vector3.up, rot * Vector3.forward,
                        new Vector3(sz, sz * 0.62f, sz * 0.8f), Rock[rng.Next(Rock.Length)]);
                    Rocks++;
                }
            }

            // ---- palms: two loose rows inland of the edge (promenade and the Harbor Drive median) ----------------------------------------------
            Vector2 last = new Vector2(1e9f, 1e9f);
            for (int i = 0; i < edge.Count; i += 2)
            {
                var (e, bay, ok) = edge[i]; if (!ok) continue;
                foreach (float back in new[] { 9f, 21f })
                {
                    if (rng.NextDouble() < 0.25) continue;
                    var p = e - bay * (back + (float)rng.NextDouble() * 3f) + new Vector2(-bay.y, bay.x) * ((float)rng.NextDouble() * 4f - 2f);
                    if ((p - last).sqrMagnitude < 6f * 6f) continue;
                    if (q.IsWater(p.x, p.y) || q.DistanceToShore(p.x, p.y) > -4.0 || q.HeightAt(p.x, p.y) < 0.3) continue;   // and never on ground at or under the waterline
                    if (keep != null && VenueHeroes.Inside(keep, p)) continue;
                    if (occ.Hit(p, 3f)) continue;
                    PlacePalm(p, (float)q.HeightAt(p.x, p.y));
                    last = p; Palms++;
                }
            }

            WaterlineWindows(edge, bs);
            BeachRocks(q, g, keep, occ);
            BreakwaterCoast(q, g, keep, occ, edge);
            RiprapChords(q, g, keep);
            int c = 0, tris = 0;
            foreach (var kv in shore) { var m = kv.Value.ToMesh("sd seawall"); tris += (int)m.GetIndexCount(0) / 3; add("sd seawall " + c++, m, 0.004f, null); }
            foreach (var kv in walls) { var m = kv.Value.ToMesh("sd seawall pbr"); tris += (int)m.GetIndexCount(0) / 3; add("sd seawall pbr " + c++, m, 0.004f, wallMat); }
            int pt = 0, pc = 0;
            foreach (var kv in palms) { var m = kv.Value.ToMesh("sd palms"); pt += (int)m.GetIndexCount(0) / 3; add("sd palms " + pc++, m, 0.006f, null); }
            if (riprap != null && !riprap.Empty) add("sd riprap", riprap.ToMesh("sd riprap"), 0.004f, ripMat);
            Debug.Log($"SanDiegoWaterfront: seawall + riprap {tris} tris in {c} draws ({Rocks} rocks), {Palms} palms {pt} tris in {pc} draws");
        }

        const float WindowReach = 140f;   // web m: low buildings within this of the water edge get lit storefront / window points
        const int WindowCap = 1800;       // total warm points (HarborLights is one additive quad-box each: cheap, but bound it)

        /// <summary>A scatter of warm lit-window / storefront points on the low buildings behind the seawall (ground floor to ~4 floors), so the waterline
        /// reads at night as a dense continuous band of lights. HarborLights only has Lamp (amber), so these are amber points; mixed warm white and a few
        /// cool ones need a coloured-point API (see report).</summary>
        static void WaterlineWindows(List<(Vector2 p, Vector2 bay, bool ok)> edge, List<VenueSkyline.Building> bs)
        {
            if (bs == null) return;
            const float Cell = 150f;
            var near = new HashSet<(int, int)>();   // 150 m cells touched by the water edge, dilated by one cell
            foreach (var (p, _, ok) in edge) { if (!ok) continue; int cx = Mathf.FloorToInt(p.x / Cell), cz = Mathf.FloorToInt(p.y / Cell); for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) near.Add((cx + dx, cz + dz)); }
            var edgePts = new List<Vector2>(); for (int i = 0; i < edge.Count; i += 4) if (edge[i].ok) edgePts.Add(edge[i].p);
            var rng = new System.Random(9031); int n = 0;
            foreach (var b in bs)
            {
                if (n >= WindowCap) break;
                if (b.Foot == null || b.Foot.Length < 3 || b.Height > 45f || b.Height < 4f) continue;   // towers get their own lit facade; this is the podium / low-rise string
                var c = Vector2.zero; foreach (var f in b.Foot) c += f; c /= b.Foot.Length;
                if (!near.Contains((Mathf.FloorToInt(c.x / Cell), Mathf.FloorToInt(c.y / Cell)))) continue;
                float dmin = 1e9f; foreach (var e in edgePts) dmin = Mathf.Min(dmin, (e - c).sqrMagnitude); if (dmin > WindowReach * WindowReach) continue;
                float fade = 1f - 0.5f * Mathf.Sqrt(dmin) / WindowReach;   // nearer the water = denser
                float top = Mathf.Min(b.Height - 1.2f, 15f);
                for (int i = 0; i < b.Foot.Length && n < WindowCap; i++)
                {
                    var p0 = b.Foot[i]; var p1 = b.Foot[(i + 1) % b.Foot.Length]; float L = Vector2.Distance(p0, p1); if (L < 4f) continue;
                    var nrm = new Vector2(p1.y - p0.y, p0.x - p1.x).normalized; if (Vector2.Dot(nrm, c - (p0 + p1) * 0.5f) > 0) nrm = -nrm;   // outward
                    for (float t = 3f; t < L - 1.5f; t += 6f + 4f * (float)rng.NextDouble())   // a point every ~8 m of wall
                    {
                        if (rng.NextDouble() > 0.65 * fade) continue;
                        float y = 2.6f + (float)rng.NextDouble() * Mathf.Max(top - 2.6f, 0.5f) * (rng.NextDouble() < 0.55 ? 0.35f : 1f);   // mostly the storefront / first floors
                        var pp = Vector2.Lerp(p0, p1, t / L) + nrm * 0.35f;
                        double pick = rng.NextDouble();   // storefronts and windows: mostly warm white, some amber, a few cool
                        HarborLights.Point(new Vector3(pp.x, y, pp.y), 0.45f, pick < 0.6 ? HarborLights.WarmWhite : pick < 0.88 ? HarborLights.Amber : HarborLights.Cool); n++;
                    }
                }
            }
        }

        public static int RockPatches { get; private set; }

        /// <summary>The library's beach_rock_patch (beach with scattered rocks) on San Diego's sandy shore outside the seawall corridor.</summary>
        static void BeachRocks(TerrainQueries q, GeoFrame g, List<VenueHeroes.KeepOut> keep, Occupancy occ)
        {
            RockPatches = 0; var inst = PropInstancer.Ready; var patch = inst?.Find("beach_rock_patch"); if (patch == null) return;
            var rng = new System.Random(5531);
            var c = g.ToWeb(32.7110, -117.1700);
            foreach (var pt in ShoreScatter.Scatter(q, c.x - 3500, c.x + 3500, c.y - 3500, c.y + 3500, seed: 5531, max: 500, step: 14, nearLand: -14, nearWater: 1.0, keep: 0.5))
            {
                var p = new Vector2(pt.X, pt.Z);
                if (q.BeachAt(p.x, p.y) < 0.25 || occ.Hit(p, 4f) || (keep != null && VenueHeroes.Inside(keep, p))) continue;
                float sc = S * (0.9f + 0.5f * (float)rng.NextDouble());
                inst.Add(patch, new Vector3(p.x, (float)q.HeightAt(p.x, p.y) - patch.Embed * sc, p.y), (float)rng.NextDouble() * 6.283f, sc);
                RockPatches++;
            }
            Debug.Log($"SanDiegoWaterfront: {RockPatches} beach rock patches");
        }

        public static int Breakwaters { get; private set; }
        public static int RiprapRocks { get; private set; }

        [Serializable] sealed class RipChord { public double lat, lon; public float hd, len; public int tier; }
        [Serializable] sealed class RipFile { public RipChord[] chords; }

        /// <summary>The riprap revetment along the baked shoreline chords (hero_S_shoreline_trim.py writes landmarks/sandiego-riprap.json): the decimated breakwater_riprap prop,
        /// its rock band on the water side, repeated along each chord. Same placement rule as BreakwaterCoast: centre 4.7 m (at scale 1) landward of the waterline, rock side toward the water.</summary>
        static void RiprapChords(TerrainQueries q, GeoFrame g, List<VenueHeroes.KeepOut> keep)
        {
            RiprapRocks = 0; var inst = PropInstancer.Ready; var prop = inst?.Find("breakwater_riprap"); if (prop == null) { Debug.Log("SanDiegoWaterfront: no breakwater_riprap prop (run the VenueProp importer)"); return; }
            RipFile f;
            try { var path = System.IO.Path.Combine(Application.streamingAssetsPath, "landmarks/sandiego-riprap.json"); if (!System.IO.File.Exists(path)) return; f = JsonUtility.FromJson<RipFile>(System.IO.File.ReadAllText(path)); }
            catch (Exception e) { Debug.LogWarning("SanDiegoWaterfront: riprap chords unreadable: " + e.Message); return; }
            if (f?.chords == null) return;
            const float Sc = 0.45f, RockOffset = 4.7f, Step = 34f;   // world units, as BreakwaterCoast (Sc is a world-unit scale there too)
            foreach (var c in f.chords)
            {
                var e = g.ToWeb(c.lat, c.lon); var t = g.Dir(c.hd); var n = g.Dir(c.hd + 90f);   // t along the chord, n toward the water
                int cnt = Mathf.Max(1, Mathf.CeilToInt(c.len * S / Step)); float step = c.len * S / cnt;
                for (int i = 0; i < cnt; i++)
                {
                    var p = e + t * (step * (i + 0.5f) - c.len * S * 0.5f); var ctr = p - n * (RockOffset * Sc);
                    if (keep != null && (VenueHeroes.Inside(keep, ctr) || VenueHeroes.Inside(keep, p))) continue;
                    float y = Mathf.Max((float)q.HeightAt(ctr.x, ctr.y), 0f) - prop.Embed * Sc - 0.55f * Sc;
                    inst.Add(prop, new Vector3(ctr.x, y, ctr.y), Mathf.Atan2(-n.y, -n.x), Sc);
                    RiprapRocks++;
                }
            }
            Debug.Log($"SanDiegoWaterfront: {RiprapRocks} riprap revetment segments from {f.chords.Length} chords");
        }

        /// <summary>The library's breakwater_coast (sand sloping into a rock revetment) as shore-parallel segments wherever San Diego has a real sandy
        /// shore: land behind it, open water in front, a straight enough edge. Piers, spits narrower than ~60 m, the seawall corridor and built-up
        /// ground are skipped, so the beach-to-rock transition only appears where one could exist.</summary>
        static void BreakwaterCoast(TerrainQueries q, GeoFrame g, List<VenueHeroes.KeepOut> keep, Occupancy occ, List<(Vector2 p, Vector2 bay, bool ok)> seawall)
        {
            Breakwaters = 0; var inst = PropInstancer.Ready; var prop = inst?.Find("breakwater_coast"); if (prop == null) return;
            const float Sc = 0.45f, Gap = 34f, RockOffset = 4.7f;   // prop: ~92 m long, rock band 4.7 m seaward of its centre (metres at scale 1)
            var c = g.ToWeb(32.7110, -117.1700); var taken = new Dictionary<(int, int), List<Vector2>>();
            bool Near(Vector2 p) { int cx = Mathf.FloorToInt(p.x / Gap), cz = Mathf.FloorToInt(p.y / Gap); for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) if (taken.TryGetValue((cx + i, cz + j), out var l)) foreach (var t in l) if ((t - p).sqrMagnitude < Gap * Gap) return true; return false; }
            bool Water(Vector2 p) => q.IsWater(p.x, p.y);
            for (float z = c.y - 10000; z < c.y + 10000 && Breakwaters < 600; z += 24)
                for (float x = c.x - 10000; x < c.x + 10000 && Breakwaters < 600; x += 24)
                {
                    if (q.IsWater(x, z)) continue; double d = q.DistanceToShore(x, z); if (d > -1.0 || d < -9.0) continue;
                    var p = new Vector2(x, z);
                    if (q.BeachAt(x, z) < 0.15) continue;
                    var n = new Vector2((float)(q.DistanceToShore(x + 6, z) - q.DistanceToShore(x - 6, z)), (float)(q.DistanceToShore(x, z + 6) - q.DistanceToShore(x, z - 6)));
                    if (n.sqrMagnitude < 1e-4f) continue; n.Normalize();      // toward the water
                    var t = new Vector2(-n.y, n.x); var e = p - n * (float)d;   // e = the waterline
                    if (Water(e - n * 3f) || !Water(e + n * 8f)) continue;
                    if (Water(e - n * 30f) || Water(e - n * 60f)) continue;   // a pier or a narrow spit: land must continue 60 m behind the shore
                    bool straight = true;
                    foreach (float s in new[] { -34f, -17f, 17f, 34f })
                    {
                        var side = e + t * s;
                        if (Water(side - n * 4f) || !Water(side + n * 10f) || Mathf.Abs((float)q.DistanceToShore(side.x, side.y)) > 14f) { straight = false; break; }
                    }
                    if (!straight || Near(e)) continue;
                    var ctr = e - n * (RockOffset * Sc);
                    if (occ.Hit(e - n * 8f, 6f) || (keep != null && (VenueHeroes.Inside(keep, ctr) || VenueHeroes.Inside(keep, e)))) continue;
                    bool onWall = false; foreach (var w in seawall) if (w.ok && (w.p - e).sqrMagnitude < 40f * 40f) { onWall = true; break; }
                    if (onWall) continue;
                    float y = Mathf.Max((float)q.HeightAt(ctr.x, ctr.y), 0f) - prop.Embed * Sc - 0.55f * Sc;
                    inst.Add(prop, new Vector3(ctr.x, y, ctr.y), Mathf.Atan2(-n.y, -n.x), Sc);   // the rock side (local -z) faces the water
                    var key = (Mathf.FloorToInt(e.x / Gap), Mathf.FloorToInt(e.y / Gap)); if (!taken.TryGetValue(key, out var l)) taken[key] = l = new List<Vector2>(); l.Add(e);
                    Breakwaters++;
                }
            Debug.Log($"SanDiegoWaterfront: {Breakwaters} breakwater_coast segments");
        }

        /// <summary>The DEM's water edge near p along the bay direction: march toward the bay from land, or back from the water.</summary>
        static (Vector2, Vector2, bool) FindEdge(TerrainQueries q, Vector2 p, Vector2 bay)
        {
            bool wet = q.IsWater(p.x, p.y); var dir = wet ? -bay : bay;
            for (float t = 1.5f; t < 200f; t += 1.5f)
            {
                var x = p + dir * t;
                if (q.IsWater(x.x, x.y) != wet)
                {
                    var e = wet ? x + bay * 0.75f : x - bay * 0.75f;   // the half step back: the boundary between the last two samples
                    return (e, bay, true);
                }
            }
            return (p, bay, false);
        }

        /// <summary>A California fan palm (Washingtonia): a slim, slightly leaning trunk, a dark boot of dead fronds, an arching crown.</summary>
        static void Palm(MeshKit k, Vector2 p, float y, System.Random rng)
        {
            float h = (13f + (float)rng.NextDouble() * 9f) * S, lean = (float)rng.NextDouble() * 0.06f, la = (float)rng.NextDouble() * Mathf.PI * 2f;
            var leanDir = new Vector3(Mathf.Cos(la), 0, Mathf.Sin(la));
            Vector3 prev = new Vector3(p.x, y - 0.5f, p.y);
            for (int s = 1; s <= 4; s++)
            {
                float t = s / 4f; var cur = new Vector3(p.x, y + h * t, p.y) + leanDir * (lean * h * t * t);
                k.Beam(prev, cur, Mathf.Lerp(0.24f, 0.17f, t), Trunk);
                prev = cur;
            }
            var top = prev;
            k.Beam(top - Vector3.up * 1.1f, top + Vector3.up * 0.2f, 0.32f, Boot);
            int nf = 18; float a0 = (float)rng.NextDouble() * Mathf.PI * 2f;
            for (int f = 0; f < nf; f++)
            {
                float a = a0 + f * Mathf.PI * 2f / nf + (float)rng.NextDouble() * 0.3f; var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float tier = f % 3;
                float up = 1.18f - .51f * tier + .16f * (float)rng.NextDouble();
                var color = Frond[rng.Next(Frond.Length)] * (1.45f - .26f * tier);
                var tangent = new Vector3(-dir.z, 0, dir.x);
                var axis = dir * Mathf.Cos(up) + Vector3.up * Mathf.Sin(up);
                var rib = top + axis * (1.0f + .18f * tier);
                k.Beam(top, rib, .048f, color);
                // Split fan leaves droop more in the lower tier. Reverse faces show the undersides.
                for (int leaf = -2; leaf <= 2; leaf++)
                {
                    var joint = rib + axis * .63f + tangent * (.19f * leaf);
                    var tip = joint + axis * (.94f - .1f * Mathf.Abs(leaf)) + tangent * (.16f * leaf)
                        - Vector3.up * (.42f + .44f * tier + .24f * (float)rng.NextDouble());
                    var l = joint - tangent * .12f;
                    var r = joint + tangent * .12f;
                    k.Panel(rib, l, tip, r, color);
                    k.Panel(rib, r, tip, l, color * .68f);
                }
            }
        }

        /// <summary>Skyline footprints in a coarse grid, for "is this spot inside (or within m of) a building".</summary>
        sealed class Occupancy
        {
            const float Cell = 40f;
            readonly Dictionary<(int, int), List<Vector2[]>> _g = new Dictionary<(int, int), List<Vector2[]>>();
            public Occupancy(List<VenueSkyline.Building> bs)
            {
                if (bs == null) return;
                foreach (var b in bs)
                {
                    if (b.Foot.Length < 3) continue;
                    Vector2 lo = b.Foot[0], hi = b.Foot[0]; foreach (var p in b.Foot) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
                    for (int x = Mathf.FloorToInt(lo.x / Cell); x <= Mathf.FloorToInt(hi.x / Cell); x++)
                        for (int z = Mathf.FloorToInt(lo.y / Cell); z <= Mathf.FloorToInt(hi.y / Cell); z++)
                        { if (!_g.TryGetValue((x, z), out var l)) _g[(x, z)] = l = new List<Vector2[]>(); l.Add(b.Foot); }
                }
            }
            public bool Hit(Vector2 p, float margin)
            {
                if (!_g.TryGetValue((Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell)), out var l)) return false;
                foreach (var f in l) if (InPoly(p, f) || NearEdge(p, f, margin)) return true;
                return false;
            }
            static bool InPoly(Vector2 p, Vector2[] f)
            {
                bool c = false;
                for (int i = 0, j = f.Length - 1; i < f.Length; j = i++)
                    if ((f[i].y > p.y) != (f[j].y > p.y) && p.x < (f[j].x - f[i].x) * (p.y - f[i].y) / (f[j].y - f[i].y) + f[i].x) c = !c;
                return c;
            }
            static bool NearEdge(Vector2 p, Vector2[] f, float m) { for (int i = 0; i < f.Length; i++) if (VenueProps.SegDist(p, f[i], f[(i + 1) % f.Length]) < m) return true; return false; }
        }
    }
}
