// VenueProps.cs — hero landmarks, bridges, marinas and the OSM skyline for the VenueCatalog harbours, built at load by LakeShoreProps
// (same material, LODGroup culling). Everything is placed from real lat / lon through GeoFrame and stands on TerrainQueries.HeightAt;
// world m = real x 0.7. The skyline bake already drops OSM footprints inside each hero landmark's keep-out (venues.json exclude).
// Marinas fill only sheltered water (4-180 m off the shore) at least LaneClear from every route leg, so no moored boat sits in a race lane.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class VenueProps
    {
        const float S = (float)TerrainQueries.S;
        public const float LaneClear = 90f;
        public const string MidwayStandIn = "uss midway blocks";
        const string MidwayHero = "USS Midway";   // the hero bake's Midway (and Navy Pier): kept for its keep-out, not drawn; the glb is the ship
        static readonly Color White = new Color(.62f, .62f, .60f), Sandstone = new Color(.42f, .34f, .24f), Granite = new Color(.30f, .29f, .28f), Brick = new Color(.26f, .11f, .07f),
            Red = new Color(.45f, .04f, .03f), Lantern = new Color(.05f, .06f, .07f), NavyGrey = new Color(.22f, .24f, .26f), DeckGrey = new Color(.12f, .12f, .13f),
            Concrete = new Color(.46f, .45f, .43f), Timber = new Color(.22f, .16f, .10f), Hull = new Color(.60f, .60f, .58f), Roof = new Color(.18f, .10f, .08f);

        // startup cost per build step, logged once per Build: "[VenueProps sandiego] Heroes 3120 ms 640 MB, ..." (mono / native = heap growth in MB over the step; Unity's Mono has no per-thread allocation counter)
        static readonly System.Diagnostics.Stopwatch StepClock = new System.Diagnostics.Stopwatch(); static string _step; static long _stepGc, _stepNative; static int _stepCollections; static System.Text.StringBuilder _steps;
        internal static void BuildStep(string next, string label = "VenueProps")
        {
            long gc = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong(), nat = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong(); int gcs = GC.CollectionCount(0);   // collections: a proxy for garbage churn
            if (_step != null) _steps.Append($"{_step} {StepClock.ElapsedMilliseconds} ms mono {(gc - _stepGc) >> 20} native {(nat - _stepNative) >> 20} gcs {gcs - _stepCollections}, ");
            else _steps = new System.Text.StringBuilder();
            if (next == null) { Debug.Log($"[{label}] build steps: {_steps}"); _step = null; return; }
            _step = next; _stepGc = gc; _stepNative = nat; _stepCollections = gcs; StepClock.Restart();
        }

        /// <summary>Build every prop for a venue; add(name, mesh, lodThreshold, material) parents and draws it (material null: the
        /// shared props material). Detail parts get their own textured materials made from baseMat (none when baseMat is null).</summary>
        public static void Build(VenueDef v, TerrainQueries q, Action<string, Mesh, float, Material> add, Material baseMat = null)
        {
            var g = v.Frame;
            BuildStep("Bridges");
            foreach (var b in v.Bridges) { if (b.Name == "Coronado Bridge") continue; // drawn by the San Diego hero bake (coronado_bridge.py); the catalog entry still feeds route pier avoidance
                var m = VenueBridges.Build(q, g, b); if (m != null) add(b.Name, m, 0.002f, null); else Debug.LogWarning($"VenueProps: {b.Name} centre is not on water"); }
            BuildStep("Load");
            var sky = VenueSkyline.Load(v.Id); var db = VenueDetail.Load(v.Id); BuildStep("Load.DetailRead");
            var detail = db != null ? VenueDetail.Read(db) : null;
            if (detail != null && (sky == null || detail.SkylineBytes != sky.Length)) { Debug.LogWarning($"VenueProps: {v.Id} detail bake is stale against its skyline bake; rebake it"); foreach (var p in detail.Parts) { if (Application.isPlaying) UnityEngine.Object.Destroy(p.Mesh); else UnityEngine.Object.DestroyImmediate(p.Mesh); } detail = null; }
            // Blender hero landmarks (VenueHeroes): their keep-out boxes clear the skyline boxes and detail triangles they replace
            BuildStep("Load.Heroes"); var heroes = VenueHeroes.Load(v.Id); BuildStep("Load.KeepOuts"); var keep = heroes != null ? VenueHeroes.KeepOuts(heroes, g) : null;
            BuildStep("Load.SkylineRead"); var bs = sky != null ? VenueSkyline.Read(sky) : null;
            BuildStep("Skyline");
            var houses = VenueHouses.For(v.Id, keep);   // OSM house footprints that draw as instanced library houses instead of boxes / OSM2World meshes (null: off)
            if (bs != null)
            {
                ICollection<int> skip = detail?.Covered;
                BuildStep("Skyline.Covered"); if (keep != null) { var s = VenueHeroes.Covered(keep, bs); if (detail != null) s.UnionWith(detail.Covered); skip = s; }
                if (houses != null) { var s = new HashSet<int>(skip ?? new int[0]); s.UnionWith(houses.SkylineBoxes(bs)); skip = s; }
                BuildStep("Skyline.Facades"); int i = 0; foreach (var (m, f) in VenueSkyline.BuildFacades(q, bs, v.Id, skip, baseMat != null, g)) add("skyline " + i++, m, 0.004f, f >= 0 ? CityFacades.Material(baseMat, f) : null);
            }
            BuildStep("Detail");
            if (detail != null)
            {
                var mats = new Dictionary<string, Material>(); int i = 0;
                if (keep != null) VenueHeroes.ClipBuildings(detail.Parts.ConvertAll(pt => pt.Mesh), keep);   // a hero replaces its whole OSM2World building, not just the triangles inside its box
                BuildStep("Detail.Parts"); long tHc = 0, tKc = 0, tRc = 0, tSp = 0, t0; double tick = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                bool facades = DetailFacades && baseMat != null && CityFacades.Library != null;   // false: OSM2World detail keeps its own materials / textures; the generic facade library only dresses the plain box skyline
                bool towers = !facades && DowntownTowerFacades && v.Id == "sandiego" && baseMat != null && CityFacades.Library != null;
                var skinned = towers ? new List<Bounds>() : null; var overlays = towers ? new List<VenueDetail.Part>() : null;
                foreach (var p in detail.Parts)
                {
                    t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (houses != null && houses.Clip(p.Mesh) && p.Mesh.GetIndexCount(0) == 0) { tHc += System.Diagnostics.Stopwatch.GetTimestamp() - t0; Dispose(p.Mesh); continue; }
                    tHc += System.Diagnostics.Stopwatch.GetTimestamp() - t0; t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (keep != null && VenueHeroes.Clip(p.Mesh, keep) && p.Mesh.GetIndexCount(0) == 0) { tKc += System.Diagnostics.Stopwatch.GetTimestamp() - t0; Dispose(p.Mesh); continue; }
                    tKc += System.Diagnostics.Stopwatch.GetTimestamp() - t0; t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    if (!facades && v.Id == "sandiego") DowntownPalette.Recolor(p.Mesh, p, g);
                    tRc += System.Diagnostics.Stopwatch.GetTimestamp() - t0;   // mixed white / glass / dark / grey towers instead of one tan
                    if (towers && VenueDetail.IsWindowOverlay(p)) { overlays.Add(p); continue; }   // decals over skinned towers are dropped below, once every wall part has reported its footprints
                    if (towers && VenueDetail.IsFacadePart(p))
                    {   // downtown towers (>= 40 m, palette box): window-grid facade skin tinted by DowntownPalette; every other building in the part keeps its OSM2World look
                        t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                        foreach (var (m, f, bk, gc) in VenueDetail.SplitFacades(p.Mesh, g, skinned)) add("detail " + i++, m, 0.004f, f < 0 ? VenueDetail.Material(baseMat, p, mats) : bk > 0 ? CityFacades.Material(baseMat, f, bk, gc) : CityFacades.Material(baseMat, f));
                        tSp += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                        Dispose(p.Mesh); continue;
                    }
                    if (facades && VenueDetail.IsWindowOverlay(p)) { Dispose(p.Mesh); continue; }   // the facade sets carry their own windows
                    if (facades && VenueDetail.IsFacadePart(p))
                    {
                        foreach (var (m, f, _, _) in VenueDetail.SplitFacades(p.Mesh)) add("detail " + i++, m, 0.004f, f >= 0 ? CityFacades.Material(baseMat, f) : VenueDetail.Material(baseMat, p, mats));
                        Dispose(p.Mesh); continue;
                    }
                    add("detail " + i++, p.Mesh, 0.004f, baseMat != null ? VenueDetail.Material(baseMat, p, mats) : null);
                }
                Debug.Log($"[VenueProps] detail parts {detail.Parts.Count}: house clip {tHc * tick:F0} ms, hero clip {tKc * tick:F0} ms, recolor {tRc * tick:F0} ms, tower facades {tSp * tick:F0} ms");
                BuildStep("Detail.Overlays");
                if (overlays != null) foreach (var p in overlays)
                {
                    if (VenueDetail.DropOverlayIn(p.Mesh, skinned) && p.Mesh.GetIndexCount(0) == 0) { Dispose(p.Mesh); continue; }
                    add("detail " + i++, p.Mesh, 0.004f, VenueDetail.Material(baseMat, p, mats));
                }
            }
            BuildStep("Houses");
            if (houses != null && PropInstancer.Ready is PropInstancer houseInst) Debug.Log($"VenueHouses({v.Id}): {houses.Place(houseInst, q, v.Id, add)} of {houses.Houses.Count} house footprints drawn as library houses");
            BuildStep("Landmarks");
            var k = new MeshKit();
            switch (v.Id)
            {
                case "sandiego": SanDiego(k, q, g); NavyPier(k, g); SanDiegoAirfields.Build(k, q, g); break;
                case "auckland": Auckland(k, q, g); break;
                case "newport": Newport(k, q, g); break;
                case "solent": Solent(k, q, g); break;
                case "kiel": Kiel(k, q, g); break;
            }
            if (k.Boxes > 0) add("landmarks", k.ToMesh(v.Id + " landmarks"), 0.0015f, null);
            if (v.Id == "sandiego") HarborLights.Clear();
            if (v.Id == "sandiego") { var mk2 = new MeshKit(); MidwayBlocks(mk2, g); add(MidwayStandIn, mk2.ToMesh("uss midway blocks"), 0.0015f, null); }
            BuildStep("Heroes");
            if (heroes != null) Debug.Log($"VenueHeroes: {v.Id} {heroes.Count} heroes, {VenueHeroes.Build(heroes.FindAll(h => h.Name != MidwayHero && !(v.Id == "sandiego" && SanDiegoAssets.Replaces(h.Name))), q, g, add, baseMat)} tris, {keep.Count} keep-outs");
            BuildStep("Waterfront");
            if (v.Id == "sandiego") SanDiegoWaterfront.Build(q, g, keep, bs, add, baseMat);
            BuildStep("Roads");
            if (v.Id == "sandiego") VenueRoads.Build(q, v.Id, keep, add);
            if (v.Id == "sandiego") { HarborLights.Emit(add); Debug.Log($"HarborLights: {HarborLights.Count} lights"); }
            BuildStep("Marinas");
            var lanes = Lanes(v); var mk = new MeshKit();
            int boats = 0;
            var planks = SurfaceMesh.For("dock_planks", v.Id, out var plankMat);   // the library's timber decking on the marina docks (vertex-colour boxes stay under it)
            var grid = new SlipGrid();
            foreach (var (lat, lon, heading, len, rows, style) in Marinas(v.Id))
            {   // a basin is several parallel main docks (RowGap apart), each with a finger and a boat at every slip
                var cc = g.ToWeb(lat, lon); var dd = g.Dir(heading); var across = new Vector2(-dd.y, dd.x);
                for (int r = 0; r < rows; r++)
                    boats += Marina(mk, q, cc + across * ((r - (rows - 1) * 0.5f) * RowGap), dd, len * S, lanes, v.Id.Length * 7919 + (int)(lat * (v.Id == "sandiego" ? 10000 : 1000)) + r * 131,
                        detailed: v.Id == "sandiego", venue: v.Id, planks: planks, style: style, grid: grid);
            }
            if (v.Id == "sandiego") Debug.Log($"San Diego slips: {boats} moored boats");
            if (mk.Boxes > 0) add("marinas", mk.ToMesh(v.Id + " marinas"), 0.004f, null);
            if (planks != null && !planks.Empty) add("marina decks", planks.ToMesh(v.Id + " marina decks"), 0.004f, plankMat);
            BuildStep("SetPiecesHarborLife");
            if (v.Id == "sandiego") SanDiegoSetPieces.Build(q, g, keep, bs, lanes);
            if (v.Id == "sandiego") HarborLife.Build(q, g, keep, lanes);   // moorings, channel markers, extra navy berths, ambient traffic (StreamingAssets/landmarks/sandiego-harborlife.json)
            BuildStep(null);
            var pi = PropInstancer.Active; if (pi != null) Debug.Log($"PropInstancer({v.Id}): {pi.Registered} library instances: {string.Join(", ", System.Linq.Enumerable.Select(pi.Counts(), kv => kv.Key + " " + kv.Value))}");
        }

        static void Yacht(MeshKit k, Vector2 center, float yaw, float length, System.Random rng)
        {
            k.SetFrame(center, yaw);
            bool sail = rng.NextDouble() < 0.76;
            float half = length * 0.5f;
            float beam = length * (sail ? 0.148f : 0.18f);
            var canvas = rng.NextDouble() < 0.6 ? new Color(.018f, .044f, .09f) : Roof;
            var hull = rng.NextDouble() < 0.18 ? NavyGrey : Hull * (0.7f + 0.3f * (float)rng.NextDouble());
            Vector3 Gunwale(float t, int side)
            {
                float width = beam * (1f - .97f * Mathf.Pow(t, 3.5f) - .34f * Mathf.Pow(1f - t, 3f));
                return new Vector3(length * (t - .5f), .78f + .23f * t * t, side * width);
            }
            Vector3 Chine(Vector3 v) => new Vector3(v.x * .96f, -.43f, v.z * .72f);
            const int sections = 10;
            for (int i = 0; i < sections; i++)
            {
                float t = i / (float)sections;
                float next = (i + 1f) / sections;
                var a = Gunwale(t, 1);
                var b = Gunwale(next, 1);
                var c = Gunwale(next, -1);
                var d = Gunwale(t, -1);
                k.Panel(a, b, c, d, White);
                k.Panel(Chine(a), Chine(b), b, a, hull);
                k.Panel(Chine(c), Chine(d), d, c, hull);
                k.Beam(a, b, .038f, NavyGrey);
                k.Beam(c, d, .038f, NavyGrey);
                if (i == 0) k.Panel(Chine(d), Chine(a), a, d, hull);
                if (i == sections - 1) k.Panel(Chine(b), Chine(c), c, b, hull);
            }
            k.BoxYaw(new Vector3(-0.45f, 0.98f, 0), 0, new Vector3(half * 0.46f, 0.25f, beam * 0.72f), White);
            k.BoxYaw(new Vector3(-0.45f, 1.19f, 0), 0, new Vector3(half * 0.42f, 0.11f, beam * 0.74f), NavyGrey);
            k.BoxYaw(new Vector3(-0.45f, 1.36f, 0), 0, new Vector3(half * 0.46f, 0.07f, beam * 0.76f), White);
            k.BoxYaw(new Vector3(-half * 0.62f, 1.51f, 0), 0, new Vector3(0.72f, 0.15f, beam * 0.8f), canvas);
            if (sail)
            {
                var mast = new Vector3(0.54f, length * (1.22f + (float)rng.NextDouble() * 0.3f), 0);
                k.Beam(new Vector3(0.54f, 1, 0), mast, 0.065f, White);
                k.Beam(new Vector3(-half * 0.74f, 2.1f, 0), new Vector3(0.54f, 2.1f, 0), 0.14f, canvas);
                k.Beam(new Vector3(half, 0.9f, 0), mast, 0.026f, White);
                k.Beam(new Vector3(-half, 0.8f, 0), mast, 0.019f, NavyGrey);
                k.Beam(mast * 0.65f + Vector3.right * .189f - Vector3.forward, mast * 0.65f + Vector3.right * .189f + Vector3.forward, 0.035f, White);
            }
            k.SetFrame(Vector2.zero, 0);
        }

        static void Dispose(UnityEngine.Object o) { if (o == null) return; if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o); }

        // marina basins: lat, lon, compass heading of the main dock, length (real m), parallel docks, style (0 cruising / sail, 1 mixed with some yachts, 2 yacht harbour with large yachts at the dock ends)
        const float RowGap = 30f;
        static (double lat, double lon, double heading, float len, int rows, int style) M(double lat, double lon, double h, float len, int rows = 1, int style = 0) => (lat, lon, h, len, rows, style);
        public static IEnumerable<(double lat, double lon, double heading, float len, int rows, int style)> Marinas(string id)
        {
            switch (id)
            {
                case "sandiego": return new[] {
                    // Shelter Island and Point Loma yacht basins (OSM leisure=marina): San Diego YC, Half Moon, Shelter Cove, Island Palms, Southwestern YC, Kona Kai, Point Loma Marina
                    M(32.71874, -117.22883, 300, 330, 3, 0), M(32.71706, -117.22480, 300, 230, 2, 1), M(32.71594, -117.22568, 300, 260, 3, 0), M(32.71990, -117.22176, 300, 200, 2, 1),
                    M(32.71447, -117.22818, 300, 250, 3, 1), M(32.71454, -117.23401, 300, 330, 3, 0), M(32.71101, -117.23149, 300, 420, 4, 1), M(32.72447, -117.22397, 300, 120, 2, 0),
                    // Harbor Island: West Marina / Marina Cortez, Cabrillo Isle, Sunroad Resort Marina (the yacht harbours)
                    M(32.72500, -117.20500, 290, 380, 3, 2), M(32.72720, -117.20740, 290, 200, 2, 2),   // + Marina Cortez
                    M(32.72590, -117.20090, 90, 250, 3, 2), M(32.72566, -117.19137, 95, 520, 4, 2),
                    // downtown: Marriott Marquee Marina (A-J docks), Embarcadero Marina Park North (Seaport Village)
                    M(32.70645, -117.16630, 127, 298, 1, 1), M(32.70762, -117.16765, 128, 245, 1, 1), M(32.70714, -117.16800, 128, 175, 1, 1), M(32.70605, -117.16690, 128, 205, 1, 1),
                    M(32.70935, -117.17270, 90, 180, 1, 1), M(32.70935, -117.17325, 90, 158, 1, 1),   // Tuna Harbor / Fish Market: E-W basin, mixed (sportfishing) boats
                    M(32.70400, -117.16400, 160, 150, 1, 1),   // Embarcadero Marina Park South (moved from 650 m west of the real park)
                    // Coronado: Glorietta Bay Marina, Coronado Yacht Club, Ferry Landing / Tidelands marina, Coronado Cays (two yacht basins)
                    M(32.67280, -117.17420, 20, 170, 2, 1), M(32.67620, -117.17330, 20, 140, 1, 1), M(32.69900, -117.17350, 150, 120, 1, 1), M(32.62580, -117.13540, 40, 260, 3, 2), M(32.62950, -117.13250, 40, 200, 2, 2),   // Coronado Yacht Club on Glorietta's north shore; Ferry Landing marina at the real landing
                    // Chula Vista: Bayside / South Bay marina
                    M(32.62430, -117.10450, 162, 200, 2, 1), M(32.62190, -117.10020, 162, 180, 2, 1),
                    // National City: Pier 32 Marina (six N-S docks)
                    M(32.65120, -117.10850, 0, 150, 5, 1) };
                case "auckland": return new[] { M(-36.8395, 174.7470, 20.0, 600f), M(-36.8250, 174.7980, 110.0, 200f) };                                    // Westhaven, Devonport
                case "newport": return new[] { M(41.4870, -71.3225, 20.0, 380f), M(41.4910, -71.3265, 15.0, 220f), M(41.4790, -71.3320, 30.0, 200f) };       // Newport Harbor, Goat Island, Ida Lewis
                case "solent": return new[] { M(50.7620, -1.2965, 170.0, 300f), M(50.7650, -1.2925, 170.0, 220f) };                                         // Cowes Yacht Haven, East Cowes
                case "kiel": return new[] { M(54.4255, 10.1745, 20.0, 380f), M(54.4045, 10.2210, 120.0, 260f) };                                            // Schilksee Olympic harbour, Laboe
            }
            return Array.Empty<(double, double, double, float, int, int)>();
        }

        /// <summary>Boat footprints already placed (several circles per hull), so basins that overlap never stack boats.</summary>
        public sealed class SlipGrid
        {
            readonly Dictionary<(int, int), List<(Vector2 p, float r)>> _g = new Dictionary<(int, int), List<(Vector2, float)>>();
            static (int, int) Key(Vector2 p) => (Mathf.FloorToInt(p.x / 8f), Mathf.FloorToInt(p.y / 8f));
            bool Free(Vector2 p, float r)
            {
                var (cx, cz) = Key(p);
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                    if (_g.TryGetValue((cx + dx, cz + dz), out var l)) foreach (var (q, rr) in l) if ((q - p).sqrMagnitude < (r + rr) * (r + rr)) return false;
                return true;
            }
            /// <summary>A hull along axis (unit) of length len and beam, centred at c: three circles along its length.</summary>
            public bool FreeHull(Vector2 c, Vector2 axis, float len, float beam) { for (int i = -1; i <= 1; i++) if (!Free(c + axis * (i * len * 0.33f), beam * 0.5f)) return false; return true; }
            public void AddHull(Vector2 c, Vector2 axis, float len, float beam)
            {
                for (int i = -1; i <= 1; i++) { var p = c + axis * (i * len * 0.33f); var k = Key(p); if (!_g.TryGetValue(k, out var l)) _g[k] = l = new List<(Vector2, float)>(); l.Add((p, beam * 0.5f)); }
            }
        }

        /// <summary>Every route leg of the venue (web frame).</summary>
        public static List<(Vector2 a, Vector2 b)> Lanes(VenueDef v)
        {
            var l = new List<(Vector2, Vector2)>();
            foreach (var r in v.Routes) { var gs = VenueCatalog.Gates(v, r); for (int i = 0; i + 1 < gs.Length; i++) l.Add((new Vector2((float)gs[i].X, (float)gs[i].Z), new Vector2((float)gs[i + 1].X, (float)gs[i + 1].Z))); }
            return l;
        }

        public static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b - a; float t = d.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude) : 0; return Vector2.Distance(p, a + d * t);
        }

        static bool Clear(Vector2 p, List<(Vector2 a, Vector2 b)> lanes) { foreach (var l in lanes) if (SegDist(p, l.a, l.b) < LaneClear) return false; return true; }

        /// <summary>A main dock with finger piers both sides and boats in the slips, only where the water is sheltered and off the lanes.</summary>
        /// <summary>Extra chance (0..0.3) that a moored boat carries a mast: San Diego's harbour is a busy sailboat marina.</summary>
        public static float MastBoost;
        /// <summary>true: OSM2World detail buildings are re-skinned with the CityFacades library (the old look). Default false: their own OSM2World textures.</summary>
        public static bool DetailFacades = false;
        /// <summary>San Diego only: downtown detail towers (>= 40 m, inside DowntownPalette's box) get the CityFacades window-grid skin tinted by their palette colour, and lose their window decals. False: the old flat palette colour.</summary>
        public static bool DowntownTowerFacades = true;
        public static int Marina(MeshKit k, TerrainQueries q, Vector2 c, Vector2 dir, float len, List<(Vector2 a, Vector2 b)> lanes, int seed, List<Vector2> placed = null, bool detailed = false, string venue = null, SurfaceMesh planks = null, int style = 0, SlipGrid grid = null)
        {
            var inst = venue != null ? PropInstancer.Ready : null;   // authored boats (VenuePropLibrary) in the slips when imported; the procedural hull is the fallback
            var sail = LibBoat(inst, "sailboat_cruiser", venue); var motor = LibBoat(inst, "motor_yacht_40m", venue);
            var j80 = LibBoat(inst, "j80_sailboat", venue);   // a few racing keelboats among the cruisers (its sails are not drawn: moored)
            var rope = LibBoat(inst, "rope_coil", venue); var buoy = LibBoat(inst, "channel_buoy", venue);
            var rng = new System.Random(seed); var across = new Vector2(-dir.y, dir.x); float yaw = Mathf.Atan2(dir.y, dir.x); int boats = 0;
            bool Ok(Vector2 p) { if (!q.IsWater(p.x, p.y)) return false; double d = q.DistanceToShore(p.x, p.y); return d > 4 && d < 180 && Clear(p, lanes) && !MarinaSite.Reserved(venue, q, p); }   // the walkable guest pier (PlayerMarina) owns its footprint
            var small = LibBoat(inst, "motor_yacht_small", venue);
            if (detailed && sail != null && grid != null) return DenseMarina(k, q, c, dir, len, lanes, rng, planks, inst, sail, j80, motor, small, rope, buoy, grid, style, Ok);
            for (float s = -len * 0.5f; s <= len * 0.5f; s += 9f)
            {
                var m = c + dir * s; if (!Ok(m)) continue;
                k.BoxYaw(new Vector3(m.x, 0.35f, m.y), yaw, new Vector3(4.6f, 0.25f, 1.2f), Timber);
                planks?.Deck(m, yaw, 4.55f, 1.17f, 0.61f);
                if (rope != null && ((int)(s / 9f) % 3) == 0)   // a rope coil on the deck every third bay
                {
                    var rp = m + across * ((rng.NextDouble() < 0.5 ? -1f : 1f) * 0.7f);
                    inst.Add(rope, new Vector3(rp.x, 0.61f - rope.Embed * 1.5f, rp.y), (float)rng.NextDouble() * 6.283f, 1.5f);
                }
                if (detailed)
                {
                    k.SetFrame(m, yaw);
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        k.BoxYaw(new Vector3(0, .44f, sign * 1.23f), 0, new Vector3(4.5f, .08f, .05f), NavyGrey);
                        k.BoxYaw(new Vector3(-3.8f, .54f, sign * 1.28f), 0, new Vector3(.14f, 1.18f, .14f), DeckGrey);
                        k.BoxYaw(new Vector3(-3.8f, 1.76f, sign * 1.28f), 0, new Vector3(.16f, .08f, .16f), White);
                    }
                    k.SetFrame(Vector2.zero, 0);
                }
                foreach (int side in new[] { -1, 1 })
                {
                    if (((int)(s / 9f) & 1) == 0)   // a finger every other bay
                    {
                        var f = m + across * side * 6f; if (Ok(f) && Ok(m + across * side * 11f)) { k.BoxYaw(new Vector3(f.x, 0.3f, f.y), yaw + Mathf.PI / 2, new Vector3(5.5f, 0.2f, 0.5f), Timber); planks?.Deck(f, yaw + Mathf.PI / 2, 5.45f, 0.47f, 0.51f); }
                    }
                    if (rng.NextDouble() < 0.18) continue;   // an empty slip
                    var bp = m + across * side * (6f + (float)rng.NextDouble() * 1.5f) + dir * 4.5f; if (!Ok(bp)) continue;
                    float bl = 5.5f + (float)rng.NextDouble() * 4f, by = Mathf.Atan2(across.y * side, across.x * side);
                    if (detailed)
                    {
                        if (bl * .5f + 1.3f > Vector2.Dot(bp - m, across * side)) continue;
                        if (!Ok(bp + across * side * (bl * 0.5f)) || !Ok(bp - across * side * (bl * 0.5f))) continue;
                        if (sail != null)
                        {
                            double pick = rng.NextDouble();
                            if (j80 != null && pick < 0.10) PlaceMoored(inst, j80, bp, by, bl, rng);
                            else PlaceMoored(inst, sail, bp, by, bl, rng);
                        }
                        else Yacht(k, bp, by, bl, rng);
                        boats++;
                        placed?.Add(bp);
                        continue;
                    }
                    k.BoxYaw(new Vector3(bp.x, 0.55f, bp.y), by, new Vector3(bl * 0.5f, 0.65f, bl * 0.17f), Hull);
                    k.BoxYaw(new Vector3(bp.x, 1.35f, bp.y), by, new Vector3(bl * 0.18f, 0.35f, bl * 0.12f), White);
                    if (rng.NextDouble() < 0.7 + MastBoost) k.Beam(new Vector3(bp.x, 1.1f, bp.y), new Vector3(bp.x, 1.1f + bl * 1.3f, bp.y), 0.07f, White);   // sailboat mast
                    boats++; placed?.Add(bp);
                }
            }
            if (motor != null && detailed && len >= 290f * S) boats += OuterYacht(inst, motor, q, c, dir, len, lanes, rng);
            if (buoy != null && detailed)
            {   // two channel buoys off the dock's outer end, on sheltered water clear of the lanes
                for (int e = 0; e < 2; e++)
                {
                    var bpos = c + dir * ((e == 0 ? 0.5f : -0.5f) * len + (e == 0 ? 1f : -1f) * (35f + 20f * (float)rng.NextDouble())) + across * (((float)rng.NextDouble() - 0.5f) * 30f);
                    double sd = q.IsWater(bpos.x, bpos.y) ? q.DistanceToShore(bpos.x, bpos.y) : 0;
                    if (sd > 12 && sd < 260 && Clear(bpos, lanes)) inst.Add(buoy, new Vector3(bpos.x, -0.3f, bpos.y), (float)rng.NextDouble() * 6.283f, 2.2f);
                }
            }
            return boats;
        }

        /// <summary>A San Diego-style basin: a main dock with a finger pier between every pair of slips (3.7 m pitch), a boat in nearly every slip
        /// (cruising sailboats, a few J/80s, and in mixed / yacht harbours small luxury yachts), and large yachts bows-out at the dock ends.</summary>
        static int DenseMarina(MeshKit k, TerrainQueries q, Vector2 c, Vector2 dir, float len, List<(Vector2 a, Vector2 b)> lanes, System.Random rng, SurfaceMesh planks, PropInstancer inst,
            VenuePropLibrary.Prop sail, VenuePropLibrary.Prop j80, VenuePropLibrary.Prop motor, VenuePropLibrary.Prop small, VenuePropLibrary.Prop rope, VenuePropLibrary.Prop buoy, SlipGrid grid, int style, Func<Vector2, bool> Ok)
        {
            var across = new Vector2(-dir.y, dir.x); float yaw = Mathf.Atan2(dir.y, dir.x); int boats = 0;
            // the main dock: decked bays with rails and posts
            for (float s = -len * 0.5f; s <= len * 0.5f; s += 9f)
            {
                var m = c + dir * s; if (!Ok(m)) continue;
                k.BoxYaw(new Vector3(m.x, 0.35f, m.y), yaw, new Vector3(4.6f, 0.25f, 1.2f), Timber);
                planks?.Deck(m, yaw, 4.55f, 1.17f, 0.61f);
                if (rope != null && ((int)(s / 9f) % 3) == 0) { var rp = m + across * ((rng.NextDouble() < 0.5 ? -1f : 1f) * 0.7f); inst.Add(rope, new Vector3(rp.x, 0.61f - rope.Embed * 1.5f, rp.y), (float)rng.NextDouble() * 6.283f, 1.5f); }
                k.SetFrame(m, yaw);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    k.BoxYaw(new Vector3(0, .44f, sign * 1.23f), 0, new Vector3(4.5f, .08f, .05f), NavyGrey);
                    k.BoxYaw(new Vector3(-3.8f, .54f, sign * 1.28f), 0, new Vector3(.14f, 1.18f, .14f), DeckGrey);
                    k.BoxYaw(new Vector3(-3.8f, 1.76f, sign * 1.28f), 0, new Vector3(.16f, .08f, .16f), White);
                }
                k.SetFrame(Vector2.zero, 0);
            }
            const float pitch = 3.7f;
            float sailRatio = sail.Beam / Mathf.Max(1f, sail.Length), yachtRatio = (small ?? motor) != null ? (small ?? motor).Beam / Mathf.Max(1f, (small ?? motor).Length) : 0.2f;
            for (float s = -len * 0.5f + 1.5f; s <= len * 0.5f; s += pitch)
            {
                var m = c + dir * s; if (!Ok(m)) continue;
                foreach (int side in new[] { -1, 1 })
                {
                    if (rng.NextDouble() < 0.05) continue;   // an empty slip
                    bool yachtSlip = (small != null || motor != null) && rng.NextDouble() < (style == 2 ? 0.45 : style == 1 ? 0.22 : 0.06);
                    // five distinct yacht sizes from the one small-yacht model (plus the 40 m yacht left to the dock ends)
                    float[] sizes = { 9.5f, 11.5f, 14f, 17.5f, 22f }; double[] cum = { 0.30, 0.58, 0.80, 0.94, 1.0 };
                    double sz = rng.NextDouble(); int si = 0; while (si < 4 && sz > cum[si]) si++;
                    var yachtProp = small ?? motor;
                    float bl = yachtSlip ? sizes[si] * (0.96f + 0.08f * (float)rng.NextDouble()) : 6.5f + 3.2f * (float)rng.NextDouble();
                    bool race = !yachtSlip && j80 != null && rng.NextDouble() < 0.06; if (race) bl = 6.8f + 1.4f * (float)rng.NextDouble();
                    float beam = bl * (yachtSlip ? yachtRatio : race ? j80.Beam / Mathf.Max(1f, j80.Length) : sailRatio);
                    var axis = across * side; var bp = m + axis * (1.5f + bl * 0.5f);
                    if (!Ok(bp) || !Ok(bp + axis * (bl * 0.5f))) continue;
                    if (!grid.FreeHull(bp, axis, bl, beam)) continue;
                    // the finger pier at this slip's stern side, as long as the boat
                    var fp = m - dir * (pitch * 0.5f) + axis * (1.2f + bl * 0.4f);
                    k.BoxYaw(new Vector3(fp.x, 0.3f, fp.y), yaw + Mathf.PI / 2, new Vector3(bl * 0.4f, 0.16f, 0.2f), Timber);
                    float by = Mathf.Atan2(axis.y, axis.x);
                    PlaceMoored(inst, yachtSlip ? yachtProp : race ? j80 : sail, bp, by, bl, rng);
                    grid.AddHull(bp, axis, bl, beam); boats++;
                }
            }
            // large yachts bows-out at the dock ends of the yacht harbours (and the bigger mixed ones)
            if (motor != null && (style == 2 || (style == 1 && len >= 290f * S))) boats += OuterYacht(inst, motor, q, c, dir, len, lanes, rng);
            if (buoy != null)
                for (int e = 0; e < 2; e++)
                {
                    var bpos = c + dir * ((e == 0 ? 0.5f : -0.5f) * len + (e == 0 ? 1f : -1f) * (35f + 20f * (float)rng.NextDouble())) + across * (((float)rng.NextDouble() - 0.5f) * 30f);
                    double sd = q.IsWater(bpos.x, bpos.y) ? q.DistanceToShore(bpos.x, bpos.y) : 0;
                    if (sd > 12 && sd < 260 && Clear(bpos, lanes)) inst.Add(buoy, new Vector3(bpos.x, -0.3f, bpos.y), (float)rng.NextDouble() * 6.283f, 2.2f);
                }
            return boats;
        }

        static VenuePropLibrary.Prop LibBoat(PropInstancer inst, string id, string venue)
        {
            var p = inst?.Find(id);
            return p != null && p.Venues != null && Array.IndexOf(p.Venues, venue) >= 0 ? p : null;
        }

        /// <summary>A library boat in a slip: bow along yaw (web frame), uniformly scaled to length world m, at the waterline (y 0), with a
        /// little yaw / roll and a sail-cover tint bucket; the shared materials are never cloned.</summary>
        public static void PlaceMoored(PropInstancer inst, VenuePropLibrary.Prop p, Vector2 at, float yaw, float length, System.Random rng)
        {
            float jitter = ((float)rng.NextDouble() - 0.5f) * 0.07f, roll = ((float)rng.NextDouble() - 0.5f) * 3f;
            inst.Add(p, new Vector3(at.x, 0f, at.y), yaw + jitter, length / Mathf.Max(1f, p.Length), roll, 0f, rng.Next(PropInstancer.Buckets) + PropInstancer.Buckets * rng.Next(2), PropInstancer.Palette.Canvas);   // sail-cover x hull-paint tint buckets
        }

        /// <summary>A motor yacht moored bows-out at the outer T-head of a main dock: only when the water along its hull is sheltered and off the lanes.</summary>
        static int OuterYacht(PropInstancer inst, VenuePropLibrary.Prop yacht, TerrainQueries q, Vector2 c, Vector2 dir, float len, List<(Vector2 a, Vector2 b)> lanes, System.Random rng)
        {
            float scale = S * (0.85f + 0.15f * (float)rng.NextDouble()), half = yacht.Length * scale * 0.5f, beamHalf = yacht.Beam * scale * 0.5f;
            var across = new Vector2(-dir.y, dir.x);
            foreach (int end in new[] { 1, -1 })
            {
                var d = dir * end; var at = c + d * (len * 0.5f + half + 3f);
                bool ok = true;
                for (float t = -half; t <= half && ok; t += half * 0.5f)
                    foreach (float w in new[] { -beamHalf, 0f, beamHalf })
                    {
                        var p = at + d * t + across * w;
                        if (!q.IsWater(p.x, p.y)) { ok = false; break; }
                        double sd = q.DistanceToShore(p.x, p.y); if (sd < 6 || sd > 220 || !Clear(p, lanes)) { ok = false; break; }
                    }
                if (!ok) continue;
                PlaceMoored(inst, yacht, at, Mathf.Atan2(d.y, d.x), yacht.Length * scale, rng);
                return 1;
            }
            return 0;
        }

        // ---- building blocks (web frame, world m) ----
        static float H(TerrainQueries q, Vector2 p) => (float)q.HeightAt(p.x, p.y);
        static float Yaw(GeoFrame g, double compass) { var d = g.Dir(compass); return Mathf.Atan2(d.y, d.x); }

        /// <summary>Octagonal prism (two boxes 45 degrees apart).</summary>
        static void Oct(MeshKit k, Vector2 p, float y0, float y1, float r, Color c)
        {
            float hh = (y1 - y0) * 0.5f; float a = r * 0.92f;
            k.BoxYaw(new Vector3(p.x, y0 + hh, p.y), 0, new Vector3(a, hh, a), c); k.BoxYaw(new Vector3(p.x, y0 + hh, p.y), Mathf.PI / 4, new Vector3(a, hh, a), c);
        }

        /// <summary>A round lighthouse tower: tapered body (optional colour bands), gallery, glazed lantern, cap. Heights real m.</summary>
        static void Lighthouse(MeshKit k, Vector2 p, float baseY, float heightReal, float radiusReal, Color body, Color band, int bands)
        {
            float h = heightReal * S, r = radiusReal * S; int seg = Mathf.Max(3, bands * 2);
            for (int i = 0; i < seg; i++)
            {
                float y0 = baseY + h * i / seg, y1 = baseY + h * (i + 1) / seg, rr = r * (1f - 0.3f * (i + 0.5f) / seg);
                Oct(k, p, y0, y1, rr, bands > 0 && (i & 1) == 1 ? band : body);
            }
            float top = baseY + h;
            Oct(k, p, top, top + 0.4f, r * 0.95f, DeckGrey);                     // gallery
            Oct(k, p, top + 0.4f, top + 0.4f + 2.2f * S * 1.4f, r * 0.55f, Lantern);   // lantern glazing
            Oct(k, p, top + 0.4f + 3.1f, top + 1.4f + 3.1f, r * 0.62f, Red);       // cap
        }

        static void House(MeshKit k, Vector2 p, float y, float yaw, float wReal, float dReal, float hReal, Color wall, Color roof)
        {
            float w = wReal * S * 0.5f, d = dReal * S * 0.5f, h = hReal * S;
            k.BoxYaw(new Vector3(p.x, y + h * 0.5f, p.y), yaw, new Vector3(w, h * 0.5f, d), wall);
            k.BoxYaw(new Vector3(p.x, y + h + 0.9f, p.y), yaw, new Vector3(w * 1.04f, 0.9f, d * 0.75f), roof);
            k.BoxYaw(new Vector3(p.x, y + h + 2.0f, p.y), yaw, new Vector3(w * 1.0f, 0.5f, d * 0.4f), roof);
        }

        // ---- venues ----
        static void SanDiego(MeshKit k, TerrainQueries q, GeoFrame g)
        {
            // Point Loma lighthouses are now heroes in the San Diego hero bake (point_loma.py); the crude versions that were here are gone.
        }

        // USS Midway (CV-41) at Navy Pier, bow to the west, island to starboard on the pier (north) side. The ship itself is the
        // assets/landmarks glb (LakeShoreProps.LoadMidway); MidwayBlocks is its box stand-in, shown until (or if never) that loads.
        // Centerline from the OSM footprint (way 25965018): the starboard deck edge lies along Navy Pier's south face, bow due west.
        public const double MidwayLat = 32.71382, MidwayLon = -117.1752, MidwayHeading = 270;
        const float MidwayLengthReal = 295.2f, MidwayGlbLength = 196.815f;   // CV-41 as built (1945); the glb's bow-to-stern extent

        /// <summary>Where the Midway glb goes in Unity world: its origin (waterline, midships) at y 0, bow (glb +z) along MidwayHeading.</summary>
        public static (Vector3 pos, Quaternion rot, float scale) MidwayPose(GeoFrame g)
        {
            var mid = g.ToWeb(MidwayLat, MidwayLon); var ax = g.Dir(MidwayHeading);   // web frame: z south, so Unity z = -web z
            return (new Vector3(mid.x, 0f, -mid.y), Quaternion.Euler(0f, Mathf.Atan2(ax.x, -ax.y) * Mathf.Rad2Deg, 0f), MidwayLengthReal * S / MidwayGlbLength);
        }

        static void MidwayBlocks(MeshKit k, GeoFrame g)
        {
            var mid = g.ToWeb(MidwayLat, MidwayLon); float yaw = Yaw(g, MidwayHeading); var ax = g.Dir(MidwayHeading); var ac = new Vector2(-ax.y, ax.x);
            k.BoxYaw(new Vector3(mid.x, 1.8f, mid.y), yaw, new Vector3(96f, 5.8f, 12f), NavyGrey);                 // hull to the hangar deck
            k.BoxYaw(new Vector3(mid.x + ax.x * 98f, 2.5f, mid.y + ax.y * 98f), yaw, new Vector3(8f, 5f, 7f), NavyGrey);   // bow
            k.BoxYaw(new Vector3(mid.x, 9.6f, mid.y), yaw, new Vector3(100f, 2.2f, 15f), NavyGrey);                // hangar
            k.BoxYaw(new Vector3(mid.x - ax.x * 4f + ac.x * 3f, 12.3f, mid.y - ax.y * 4f + ac.y * 3f), yaw + 0.06f, new Vector3(104f, 0.5f, 25f), DeckGrey);   // angled flight deck
            var isl = mid + ax * 10f + ac * 21f;
            k.BoxYaw(new Vector3(isl.x, 19f, isl.y), yaw, new Vector3(14f, 6.5f, 3.2f), NavyGrey);                 // island
            k.Beam(new Vector3(isl.x, 25f, isl.y), new Vector3(isl.x, 38f, isl.y), 0.5f, NavyGrey);                 // mast
            for (int i = 0; i < 7; i++)   // parked aircraft on deck
            {
                var a = mid - ax * (70f - i * 18f) - ac * 9f;
                k.BoxYaw(new Vector3(a.x, 13.4f, a.y), yaw, new Vector3(5f, 0.6f, 0.8f), NavyGrey); k.BoxYaw(new Vector3(a.x, 13.4f, a.y), yaw, new Vector3(1.2f, 0.25f, 4.5f), NavyGrey);
            }
        }

        static void NavyPier(MeshKit k, GeoFrame g)
        {
            var pier = g.ToWeb(32.71446, -117.17478);   // Navy Pier (OSM): 333 x 67 m, square to the Embarcadero, from Harbor Drive to 32.71416..32.71476
            k.BoxYaw(new Vector3(pier.x, 1.2f, pier.y), Yaw(g, 270), new Vector3(166.5f * S, 1.6f, 33.3f * S), Concrete);
        }

        static void Auckland(MeshKit k, TerrainQueries q, GeoFrame g)
        {
            var st = g.ToWeb(-36.8485, 174.7622); float y = H(q, st);   // Sky Tower: 328 m, shaft to the pod at 186-220 m, mast to the tip
            Oct(k, st, y - 2f, y + 186f * S, 6f * S, Concrete);
            foreach (int leg in new[] { 0, 1, 2 }) { float a = leg * 2.094f; var f = st + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 9f * S; Oct(k, f, y - 2f, y + 40f * S, 2.6f * S, Concrete); }
            Oct(k, st, y + 182f * S, y + 192f * S, 15f * S, Concrete);
            Oct(k, st, y + 192f * S, y + 197f * S, 13f * S, Lantern);     // glazed observation level
            Oct(k, st, y + 197f * S, y + 220f * S, 10f * S, Concrete);
            Oct(k, st, y + 220f * S, y + 268f * S, 3f * S, White);
            Oct(k, st, y + 268f * S, y + 328f * S, 1.2f * S, White);
            var br = g.ToWeb(-36.8317, 174.8325);                          // Bean Rock Lighthouse (1871): timber cottage on piles on a reef
            Oct(k, br, -3f, 1.2f, 6f, Granite);
            for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3; var f = br + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 3f; k.Beam(new Vector3(f.x, 1f, f.y), new Vector3(f.x, 4.5f, f.y), 0.2f, Timber); }
            House(k, br, 4.5f, 0, 6.5f, 6.5f, 4f, White, Roof);
            Lighthouse(k, br, 4.5f + 4f * S + 1.6f, 2, 1.2f, White, White, 0);
        }

        static void Newport(MeshKit k, TerrainQueries q, GeoFrame g)
        {
            var ch = g.ToWeb(41.4622, -71.3626); Lighthouse(k, ch, H(q, ch) - 0.5f, 10, 3f, Granite, Granite, 0);   // Castle Hill Light (1890): squat granite tower on the rocks
            var ri = g.ToWeb(41.4954, -71.3428); float ry = H(q, ri);   // Rose Island Light (1870): Second Empire house, tower through the mansard
            House(k, ri, ry - 0.5f, Yaw(g, 20), 9, 9, 7, White, Roof);
            Lighthouse(k, ri, ry + 7f * S + 1.5f, 5, 1.6f, White, White, 0);
            var fa = g.ToWeb(41.4780, -71.3400); float fy = H(q, fa); float r = 120f * S, yaw0 = Yaw(g, 25);   // Fort Adams: five granite curtain walls and bastions
            for (int i = 0; i < 5; i++)
            {
                float a0 = yaw0 + i * Mathf.PI * 2 / 5, a1 = a0 + Mathf.PI * 2 / 5;
                var p0 = fa + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r; var p1 = fa + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r; var m = (p0 + p1) * 0.5f; var d = p1 - p0;
                float gy = Mathf.Min(H(q, m), fy) - 1.5f;
                k.BoxYaw(new Vector3(m.x, gy + 4.5f, m.y), Mathf.Atan2(d.y, d.x), new Vector3(d.magnitude * 0.5f, 4.5f + 1.5f, 6f), Granite);
                float by = H(q, p0) - 1.5f;
                k.BoxYaw(new Vector3(p0.x, by + 5f, p0.y), a0 + Mathf.PI / 4, new Vector3(11f, 5f + 1.5f, 11f), Granite);
            }
        }

        static void Solent(MeshKit k, TerrainQueries q, GeoFrame g)
        {
            var rys = g.ToWeb(50.7660, -1.3010); float y = H(q, rys); float yaw = Yaw(g, 10);   // Cowes Castle, the Royal Yacht Squadron: crenellated block, round tower, the start line's flagstaff
            k.BoxYaw(new Vector3(rys.x, y + 3.5f, rys.y), yaw, new Vector3(20f * S, 5f, 10f * S), White);
            for (int i = -3; i <= 3; i++) { var c = rys + g.Dir(10) * i * 4f; k.BoxYaw(new Vector3(c.x, y + 9f, c.y), yaw, new Vector3(1f, 0.6f, 7.2f), White); }
            var tw = rys + g.Dir(100) * 9f; Oct(k, tw, y - 1f, y + 12f * S + 1f, 6f * S, White);
            var fs = rys + g.Dir(190) * 14f; k.Beam(new Vector3(fs.x, y, fs.y), new Vector3(fs.x, y + 25f * S, fs.y), 0.18f, White);
            k.Beam(new Vector3(fs.x - 3f, y + 14f, fs.y), new Vector3(fs.x + 3f, y + 14f, fs.y), 0.1f, White);
            var cc = g.ToWeb(50.8197, -1.3082); float cy = H(q, cc);   // Calshot Castle (1540): round keep in an octagonal curtain on the spit
            Oct(k, cc, cy - 1f, cy + 12f * S, 9f * S, Granite);
            for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4; var p = cc + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 19f * S; k.BoxYaw(new Vector3(p.x, cy + 1.5f, p.y), a + Mathf.PI / 2, new Vector3(5.5f * S, 3f, 1.6f), Granite); }
            var sp = g.ToWeb(50.7955, -1.1085); float sy = H(q, sp);   // Spinnaker Tower, Portsmouth (170 m): two white legs, the viewing decks, the spinnaker sail of steel arcs
            var dir = g.Dir(0); var ac = new Vector2(-dir.y, dir.x);
            foreach (int side in new[] { -1, 1 }) { var f = sp + ac * side * 18f * S; k.Beam(new Vector3(f.x, sy - 1f, f.y), new Vector3(sp.x, sy + 100f * S, sp.y), 2.2f, White); }
            Oct(k, sp, sy + 100f * S, sy + 112f * S, 7f * S, White);
            k.Beam(new Vector3(sp.x, sy + 112f * S, sp.y), new Vector3(sp.x, sy + 170f * S, sp.y), 0.8f, White);
            Vector3 prev = default;
            for (int i = 0; i <= 12; i++)
            {
                float t = i / 12f, h = sy + (10f + 150f * t) * S, out_ = Mathf.Sin(t * Mathf.PI) * 32f * S;
                var p = sp + dir * out_; var cur = new Vector3(p.x, h, p.y);
                if (i > 0) k.Beam(prev, cur, 0.9f, White);
                prev = cur;
            }
        }

        static void Kiel(MeshKit k, TerrainQueries q, GeoFrame g)
        {
            var lb = g.ToWeb(54.4121, 10.2307); float y = H(q, lb); float yaw = Yaw(g, 345);   // Marine-Ehrenmal Laboe: 72 m klinker tower, a ship's stern flaring at the top
            for (int i = 0; i < 12; i++)
            {
                float t0 = i / 12f, t1 = (i + 1) / 12f, w = Mathf.Lerp(6f, 9.5f, t1 * t1) * S, d = Mathf.Lerp(9f, 6f, t1) * S;
                var c = lb + g.Dir(345) * (t1 * t1 * 6f * S);
                k.BoxYaw(new Vector3(c.x, y - 1f + (t0 + t1) * 0.5f * 72f * S, c.y), yaw, new Vector3(d, (t1 - t0) * 0.5f * 72f * S + 0.5f, w), Brick);
            }
            var hall = lb + g.Dir(165) * 25f; k.BoxYaw(new Vector3(hall.x, y + 3f, hall.y), yaw, new Vector3(10f, 4f, 20f), Brick);
            var u = g.ToWeb(54.4130, 10.2350); float uy = Mathf.Max(H(q, u), 0.5f);   // U-995 on the beach below it
            k.BoxYaw(new Vector3(u.x, uy + 2.2f, u.y), Yaw(g, 60), new Vector3(33f * S, 2.1f, 3f), NavyGrey); k.BoxYaw(new Vector3(u.x, uy + 5f, u.y), Yaw(g, 60), new Vector3(4f, 1.6f, 1.4f), NavyGrey);
            var fo = g.ToWeb(54.3936, 10.1953);   // Friedrichsort Lighthouse: red and white tower on a caisson in the narrows
            Oct(k, fo, -3f, 2.5f, 7f, Concrete); Lighthouse(k, fo, 2.5f, 32, 3f, Red, White, 4);
            var kl = g.ToWeb(54.4997, 10.2733);   // Kiel Lighthouse at the mouth, with its pilot station
            Oct(k, kl, -3f, 3f, 12f, Concrete); House(k, kl + g.Dir(90) * 5f, 3f, 0, 12, 10, 6, Red, Roof); Lighthouse(k, kl, 3f, 33, 3.6f, Red, White, 2);
        }
    }
}
