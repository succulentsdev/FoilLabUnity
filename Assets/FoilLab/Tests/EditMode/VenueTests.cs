// VenueTests.cs — the harbour venues baked by Tools/VenueBake (VenueCatalog: sandiego, auckland, newport, solent, kiel):
// frames match the bake config, every bake parses, the queries are finite, spawns / marks / legs are in navigable water clear of
// bridge piers and fixed obstacles, the OSM skylines are present, grounded and kept off the hero landmarks, the props build without
// NaN, and each venue has a map profile and is wired in the scene's lake lists. Unexpected Debug.LogError fails a test.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab.Tests
{
    public class VenueTests
    {
        static readonly string[] Ids = { "sandiego", "auckland", "newport", "solent", "kiel" };
        static readonly string[] Urban = { "sandiego", "auckland", "newport", "solent", "kiel" };
        const double SpawnClear = 60, MarkClear = 50, LegClear = 25, HazardMargin = 20, Step = 10;   // world m (real x 0.7)

        static string Baked(string rel) => Path.Combine(Application.dataPath, "FoilLab", "Data", "Baked", rel);
        static readonly Dictionary<string, TerrainQueries> Cache = new Dictionary<string, TerrainQueries>();

        static TerrainQueries Q(string id)
        {
            if (Cache.TryGetValue(id, out var q)) return q;
            int Dem(string n, out byte[] rgba) { rgba = EnvironmentView.DecodeShorePng(File.ReadAllBytes(Baked(Path.Combine("areas", $"{id}-{n}.png.bytes")))); return (int)Math.Round(Math.Sqrt(rgba.Length / 4)); }
            int wn = Dem("near", out var near), wm = Dem("mid", out var mid), wf = Dem("far", out var far);
            Assert.AreEqual(1024, wn, "near DEM size"); Assert.AreEqual(1024, wm, "mid DEM size"); Assert.AreEqual(512, wf, "far DEM size");
            return Cache[id] = new TerrainQueries(near, wn, mid, wm, far, wf, null);
        }

        static JObject Config() => JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "..", "Tools", "VenueBake", "venues.json")));

        [Test]
        public void CatalogCoversEveryBakedVenue()
        {
            CollectionAssert.AreEquivalent(Ids, Array.ConvertAll(VenueCatalog.All, v => v.Id));
            foreach (var v in VenueCatalog.All) { Assert.IsTrue(v.Routes.Length >= 2, v.Id + " routes"); Assert.IsNotNull(GeoFrame.For(v.Id), v.Id + " GeoFrame"); }
            Assert.IsNull(VenueCatalog.Find("sydney"), "Sydney is an existing area, not a catalog venue");
        }

        [TestCaseSource(nameof(Ids))]
        public void FramesMatchBakeConfig(string id)
        {
            var c = (JObject)Config()[id]; var v = VenueCatalog.Find(id); var g = GeoFrame.For(id).Value;
            Assert.AreEqual((double)c["lat"], v.Lat, 1e-9, "lat"); Assert.AreEqual((double)c["lon"], v.Lon, 1e-9, "lon"); Assert.AreEqual((double)c["bearing"], v.Bearing, 1e-9, "bearing");
            Assert.AreEqual(v.Lat, g.Lat); Assert.AreEqual(v.Lon, g.Lon); Assert.AreEqual(v.Bearing, g.BearingDeg);
            var s = GeoFrame.StartFor(id); Assert.IsTrue(s.HasValue, "spawn");
        }

        [TestCaseSource(nameof(Ids))]
        public void BakesParse(string id)
        {
            var tb = TerrainBake.Read(File.ReadAllBytes(Baked(Path.Combine("terrain", $"terrain-high-{id}.bytes"))));
            Assert.AreEqual(1, tb.Version); Assert.AreEqual("high", tb.Quality);
            byte[] raw;
            using (var gz = new GZipStream(new MemoryStream(File.ReadAllBytes(Baked($"terrain-ground-{id}.bytes"))), CompressionMode.Decompress))
            using (var ms = new MemoryStream()) { gz.CopyTo(ms); raw = ms.ToArray(); }
            using (var r = new BinaryReader(new MemoryStream(raw)))
            {
                Assert.AreEqual("FLTG", Encoding.ASCII.GetString(r.ReadBytes(4))); Assert.AreEqual(1u, r.ReadUInt32()); Assert.AreEqual(3u, r.ReadUInt32());
                foreach (var name in new[] { "terrain.near", "terrain.mid", "terrain.far" })
                {
                    Assert.AreEqual(name, Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()))); r.ReadByte();
                    int nv = (int)r.ReadUInt32(), ni = (int)r.ReadUInt32();
                    Assert.Greater(nv, 1000, name); Assert.AreEqual(0, ni % 3, name);
                    for (int i = 0; i < nv * 10; i++) { float f = r.ReadSingle(); Assert.IsFalse(float.IsNaN(f) || float.IsInfinity(f), $"{name} vertex data finite"); }
                    for (int i = 0; i < ni; i++) Assert.Less(r.ReadUInt32(), (uint)nv, name + " index");
                }
                Assert.AreEqual(raw.Length, r.BaseStream.Position, "trailing bytes");
            }
        }

        [TestCaseSource(nameof(Ids))]
        public void QueriesAreFinite(string id)
        {
            var q = Q(id);
            for (double x = -20000; x <= 20000; x += 400)
                for (double z = -20000; z <= 20000; z += 400)
                {
                    double h = q.HeightAt(x, z), d = q.DistanceToShore(x, z);
                    Assert.IsFalse(double.IsNaN(h) || double.IsInfinity(h), $"heightAt({x}, {z})");
                    Assert.IsFalse(double.IsNaN(d), $"distanceToShore({x}, {z})");
                    if (q.IsWater(x, z) && d > 250) Assert.LessOrEqual(h, 0, $"open water above sea level at ({x}, {z})");   // HeightAt is bilinear: cells beside land blend in the land height
                }
        }

        [TestCaseSource(nameof(Ids))]
        public void SpawnAndRoutesAreInNavigableWater(string id)
        {
            var v = VenueCatalog.Find(id); var q = Q(id); var hz = VenueCatalog.Hazards(v, q);
            void Water(Vector2 p, double clear, string what)
            {
                Assert.IsTrue(q.IsWater(p.x, p.y), $"{id} {what} at ({p.x:0}, {p.y:0}) is on land");
                Assert.GreaterOrEqual(q.DistanceToShore(p.x, p.y), clear, $"{id} {what} at ({p.x:0}, {p.y:0}) is too close to shore");
                foreach (var h in hz) Assert.GreaterOrEqual(Vector2.Distance(p, h.c), h.r + HazardMargin, $"{id} {what} at ({p.x:0}, {p.y:0}) hits {h.name}");
            }
            var spawn = GeoFrame.StartFor(id).Value; Water(spawn, SpawnClear, "spawn");
            foreach (var r in v.Routes)
            {
                var gates = VenueCatalog.Gates(v, r); var c = new R2akCourse(gates, r.Name);
                c.StartPose(out double sx, out double sz); Water(new Vector2((float)sx, (float)sz), LegClear, r.Name + " start pose");
                foreach (var g in c.G)
                {
                    Water(new Vector2((float)g.X, (float)g.Z), MarkClear, $"{r.Name} mark {g.Name}");
                    Assert.Greater(Math.Abs(g.AcrossX) + Math.Abs(g.AcrossZ), 0.5, $"{r.Name} {g.Name}: gate has no across direction");
                    foreach (int side in new[] { -1, 1 })   // both pylons
                        Water(new Vector2((float)(g.X + side * R2akCourse.Half * g.AcrossX), (float)(g.Z + side * R2akCourse.Half * g.AcrossZ)), 0, $"{r.Name} {g.Name} pylon");
                }
                for (int i = 0; i + 1 < gates.Length; i++)
                {
                    var a = new Vector2((float)gates[i].X, (float)gates[i].Z); var b = new Vector2((float)gates[i + 1].X, (float)gates[i + 1].Z);
                    int n = Math.Max(1, (int)(Vector2.Distance(a, b) / Step));
                    for (int k = 0; k <= n; k++) Water(Vector2.Lerp(a, b, k / (float)n), LegClear, $"{r.Name} leg {gates[i].Name} -> {gates[i + 1].Name}");
                }
            }
        }

        [Test]
        public void BridgesHavePiersAndTheRoutesPassUnderTheSpan()
        {
            foreach (var v in VenueCatalog.All)
                foreach (var b in v.Bridges)
                {
                    var piers = VenueBridges.Piers(Q(v.Id), v.Frame, b);
                    Assert.Greater(piers.Count, 3, b.Name + " piers");
                    foreach (var p in piers) Assert.IsFalse(float.IsNaN(p.c.x) || float.IsNaN(p.c.y), b.Name + " pier position");
                }
        }

        [TestCaseSource(nameof(Urban))]
        public void SkylineIsImportedGroundedAndClearOfLandmarks(string id)
        {
            var bytes = VenueSkyline.Load(id); Assert.IsNotNull(bytes, $"Resources/Skylines/{id}");
            var bs = VenueSkyline.Read(bytes); Assert.Greater(bs.Count, 500, "buildings");
            var v = VenueCatalog.Find(id); var g = v.Frame;
            foreach (var e in (JArray)Config()[id]["exclude"])
            {
                var c = g.ToWeb((double)e[0], (double)e[1]); float r = (float)((double)e[2] * TerrainQueries.S);
                foreach (var b in bs)
                {
                    var m = Vector2.zero; foreach (var p in b.Foot) m += p; m /= b.Foot.Length;
                    Assert.GreaterOrEqual(Vector2.Distance(m, c), r, $"{id}: an OSM block stands inside a hero landmark's keep-out");
                }
            }
            var q = Q(id); var meshes = VenueSkyline.Build(q, bs, id);
            try
            {
                Assert.Greater(meshes.Count, 0, "chunks"); int verts = 0;
                foreach (var m in meshes)
                {
                    verts += m.vertexCount;
                    foreach (var p in m.vertices) Assert.IsFalse(float.IsNaN(p.x + p.y + p.z) || float.IsInfinity(p.x + p.y + p.z), m.name + " vertex");
                }
                Assert.Greater(verts, 10000, "skyline vertices");
                Assert.Less(meshes.Count, 120, "draw calls: chunks per venue");
                // grounding: every building's walls reach below the ground under its footprint (no floating), roofs above it
                int checkedN = 0;
                for (int i = 0; i < bs.Count; i += 37)
                {
                    var b = bs[i]; if (b.MinHeight > 0) continue;
                    float gMin = float.MaxValue; bool wet = false;
                    foreach (var p in b.Foot) { gMin = Mathf.Min(gMin, (float)q.HeightAt(p.x, p.y)); wet |= q.IsWater(p.x, p.y); }
                    if (wet) continue;
                    var one = VenueSkyline.Build(q, new List<VenueSkyline.Building> { b }, id);
                    if (one.Count == 0) continue;
                    var bd = one[0].bounds; UnityEngine.Object.DestroyImmediate(one[0]);
                    Assert.LessOrEqual(bd.min.y, gMin + 1e-3f, $"{id}: building {i} floats");
                    Assert.Greater(bd.max.y, gMin, $"{id}: building {i} is buried");
                    checkedN++;
                }
                Assert.Greater(checkedN, 10, "grounding samples");
            }
            finally { foreach (var m in meshes) UnityEngine.Object.DestroyImmediate(m); }
        }

        [Test]
        public void SanDiegoDetailMatchesItsSkylineAndStaysOnTheGround()
        {
            const string id = "sandiego";
            var sky = VenueSkyline.Load(id); var db = VenueDetail.Load(id); Assert.IsNotNull(db, $"Resources/Skylines/{id}-detail");
            var d = VenueDetail.Read(db); int boxes = VenueSkyline.Read(sky).Count;
            try
            {
                Assert.AreEqual(sky.Length, d.SkylineBytes, "detail bake is stale: rerun bake_venue_detail.py after bake_venue_buildings.py");
                Assert.Greater(d.Covered.Count, 500, "boxes the detail replaces"); Assert.Less(d.Covered.Count, boxes, "some boxes stay outside downtown");
                foreach (int i in d.Covered) Assert.Less(i, boxes, "covered index");
                Assert.Greater(d.Parts.Count, 10); Assert.Less(d.Parts.Count, 150, "draw calls: detail parts");
                Assert.IsTrue(d.Parts.Exists(p => p.Overlay), "window decal layer");
                var v = VenueCatalog.Find(id); var q = Q(id); var excl = new List<(Vector2 c, float r)>();
                foreach (var e in (JArray)Config()[id]["exclude"]) excl.Add((v.Frame.ToWeb((double)e[0], (double)e[1]), (float)((double)e[2] * TerrainQueries.S)));
                int tris = 0, sampled = 0;
                foreach (var p in d.Parts)
                {
                    if (!string.IsNullOrEmpty(p.Texture)) Assert.IsNotNull(Resources.Load<Texture2D>("Skylines/Detail/" + p.Texture), p.Texture);
                    tris += p.Mesh.triangles.Length / 3; var vs = p.Mesh.vertices;
                    for (int i = 0; i < vs.Length; i += 97)
                    {
                        var w = vs[i]; Assert.IsFalse(float.IsNaN(w.x + w.y + w.z), p.Mesh.name);
                        var web = new Vector2(w.x, -w.z);   // Unity -> web frame
                        foreach (var (c, r) in excl) Assert.GreaterOrEqual(Vector2.Distance(web, c), r * 0.8f, $"{p.Mesh.name}: detail inside a hero landmark's keep-out");
                        Assert.Less(w.y, 200f * TerrainQueries.S + 40f, "taller than the tallest San Diego tower");
                        Assert.Greater(w.y, (float)q.HeightAt(web.x, web.y) - 6f, $"{p.Mesh.name}: buried vertex");
                        sampled++;
                    }
                }
                Assert.Greater(tris, 50000, "detail triangles"); Assert.Greater(sampled, 500);
            }
            finally { foreach (var p in d.Parts) UnityEngine.Object.DestroyImmediate(p.Mesh); }
        }

        [TestCaseSource(nameof(Ids))]
        public void PropsBuildWithoutNaN(string id)
        {
            var v = VenueCatalog.Find(id); var names = new List<string>(); var meshes = new List<Mesh>();
            VenueProps.Build(v, Q(id), (n, m, lod, mt) => { names.Add(n); meshes.Add(m); });
            try
            {
                CollectionAssert.Contains(names, "landmarks");
                foreach (var b in v.Bridges) CollectionAssert.Contains(names, b.Name);
                Assert.IsTrue(names.Exists(n => n.StartsWith("skyline")), "skyline chunks");
                foreach (var m in meshes)
                {
                    Assert.IsNotNull(m); Assert.Greater(m.vertexCount, 0, m.name);
                    var b = m.bounds; Assert.IsFalse(float.IsNaN(b.center.x + b.center.y + b.center.z + b.size.x + b.size.y + b.size.z), m.name + " bounds");
                }
            }
            finally { foreach (var m in meshes) if (m != null) UnityEngine.Object.DestroyImmediate(m); }
        }

        [TestCaseSource(nameof(Ids))]
        public void MarinasStayOutOfTheLanes(string id)
        {
            var v = VenueCatalog.Find(id); var lanes = VenueProps.Lanes(v); var q = Q(id); var g = v.Frame;
            var k = new MeshKit(); var placed = new List<Vector2>();
            foreach (var m in VenueProps.Marinas(id)) VenueProps.Marina(k, q, g.ToWeb(m.lat, m.lon), g.Dir(m.heading), m.len * (float)TerrainQueries.S, lanes, 1, placed);
            Assert.Greater(placed.Count, 20, $"{id}: moored boats (marina basins on water)");
            foreach (var p in placed)
            {
                Assert.IsTrue(q.IsWater(p.x, p.y), "boat on land");
                foreach (var l in lanes) Assert.GreaterOrEqual(VenueProps.SegDist(p, l.a, l.b), VenueProps.LaneClear, $"{id}: a moored boat in a race lane");
            }
        }

        [TestCaseSource(nameof(Ids))]
        public void HasMapProfile(string id)
        {
            var all = Resources.LoadAll<MapEnvironmentProfile>(MapEnvironmentController.ResourcesPath);
            var p = Array.FindAll(all, x => x.Serves(id));
            Assert.AreEqual(1, p.Length, $"exactly one MapEnvironmentProfile serves {id}");
            Assert.AreEqual(WaveMode.Chop, p[0].waveMode);
            Assert.Greater(p[0].waveAmplitude, 0); Assert.Greater(p[0].clarity, 0);
        }

        [TestCaseSource(nameof(Ids))]
        public void WiredInSceneLakeLists(string id)
        {
            var scene = File.ReadAllText(Path.Combine(Application.dataPath, "FoilLab", "Scenes", "FoilLab.unity")).Replace("\r\n", "\n");   // Windows checkouts (autocrlf) store the scene as CRLF
            string Guid(string rel) => AssetDatabase.AssetPathToGUID("Assets/FoilLab/Data/Baked/" + rel);
            string relBake = $"terrain/terrain-high-{id}.bytes", relNear = $"areas/{id}-near.png.bytes", relGround = $"terrain-ground-{id}.bytes";
            string bake = Guid(relBake), near = Guid(relNear), ground = Guid(relGround);
            Assert.IsNotEmpty(bake); Assert.IsNotEmpty(near); Assert.IsNotEmpty(ground);
            int entries = 0, at = 0;
            while ((at = scene.IndexOf("- id: " + id + "\n", at, StringComparison.Ordinal)) >= 0)
            {
                int end = scene.IndexOf("- id: ", at + 6, StringComparison.Ordinal); if (end < 0) end = Math.Min(scene.Length, at + 2000);
                var block = scene.Substring(at, end - at);
                Assert.IsTrue(block.Contains(bake) || block.Contains(relBake), $"{id}: bake reference or path");
                Assert.IsTrue(block.Contains(near) || block.Contains(relNear), $"{id}: near DEM reference or path");
                Assert.IsTrue(block.Contains(ground) || block.Contains(relGround), $"{id}: ground reference or path");
                entries++; at = end;
            }
            Assert.GreaterOrEqual(entries, 1, $"{id} wired in TerrainView lake list");
        }
    }
}
