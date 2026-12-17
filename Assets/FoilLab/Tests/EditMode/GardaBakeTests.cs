// GardaBakeTests.cs — Lake Garda is baked by Tools/VenueBake (bake_venue_dem / _ground / _macro), not by the web's tools/bake_area_dem.py, so it has no
// web goldens (TerrainParityTests). Checks the Unity bake: the frame matches venues.json, the DEM levels have the denser sizes, the spawn (= origin) is
// open water well clear of every shore, the mountains stand where they should, the ground bake parses with 32-bit-sized grids, and the macro textures
// share each DEM's size.
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace FoilLab.Tests
{
    public class GardaBakeTests
    {
        static string Baked(string rel) => Path.Combine(Application.dataPath, "FoilLab", "Data", "Baked", rel);
        static TerrainQueries _q; static int _wn, _wm, _wf;

        static TerrainQueries Q()
        {
            if (_q != null) return _q;
            int Dem(string n, out byte[] rgba) { rgba = EnvironmentView.DecodeShorePng(File.ReadAllBytes(Baked(Path.Combine("areas", $"garda-{n}.png.bytes")))); return (int)Math.Round(Math.Sqrt(rgba.Length / 4)); }
            _wn = Dem("near", out var near); _wm = Dem("mid", out var mid); _wf = Dem("far", out var far);
            return _q = new TerrainQueries(near, _wn, mid, _wm, far, _wf, null);
        }

        [Test]
        public void FrameMatchesBakeConfig()
        {
            var c = (JObject)JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "..", "Tools", "VenueBake", "venues.json")))["garda"];
            var g = GeoFrame.For("garda").Value;
            Assert.AreEqual((double)c["lat"], g.Lat, 1e-9); Assert.AreEqual((double)c["lon"], g.Lon, 1e-9); Assert.AreEqual((double)c["bearing"], g.BearingDeg, 1e-9);
        }

        [Test]
        public void DemLevelsAreTheDenserBake()
        {
            Q(); Assert.AreEqual(1024, _wn, "near"); Assert.AreEqual(2048, _wm, "mid"); Assert.AreEqual(2048, _wf, "far");
        }

        [Test]
        public void WideDemIsTheRenderOnlyRing()
        {
            // garda-wide.png.bytes (+-22000 geo m, 21.5 m/px) is read by the macro bake and the ground mesh bake only: TerrainQueries stays near / mid / far
            var rgba = EnvironmentView.DecodeShorePng(File.ReadAllBytes(Baked(Path.Combine("areas", "garda-wide.png.bytes"))));
            int n = (int)Math.Round(Math.Sqrt(rgba.Length / 4));
            Assert.AreEqual(2048, n, "wide");
            int c = (n / 2 * n + n / 2) * 4;
            Assert.Greater(rgba[c + 2], 127, "wide DEM: origin is water");
            // same lake datum as the other levels: the wide DEM's origin pixel reads the same height (m, 0.1 m units) as the mid DEM's
            int Hmm(byte[] a, int k) => a[k] * 256 + a[k + 1];
            var mid = EnvironmentView.DecodeShorePng(File.ReadAllBytes(Baked(Path.Combine("areas", "garda-mid.png.bytes"))));
            int nm = (int)Math.Round(Math.Sqrt(mid.Length / 4));
            Assert.AreEqual(Hmm(mid, (nm / 2 * nm + nm / 2) * 4), Hmm(rgba, c), 20, "same datum as mid (2 m)");
        }

        [Test]
        public void SpawnIsOpenWaterClearOfEveryShore()
        {
            var q = Q();
            Assert.IsTrue(q.IsWater(0, 0), "origin is water");
            Assert.GreaterOrEqual(q.DistanceToShore(0, 0), 1000 * TerrainQueries.S, "spawn clear of shore (world m; the sheer-wall spawn is 1.1 km off the fjord wall)");
            Assert.LessOrEqual(q.HeightAt(0, 0), 0, "lake surface");
        }

        [Test]
        public void MountainsRiseAboveTheLake()
        {
            var q = Q(); double max = 0;
            for (double x = -30000; x <= 30000; x += 150) for (double z = -30000; z <= 30000; z += 150) max = Math.Max(max, q.HeightAt(x, z));
            Assert.Greater(max, 1500 * TerrainQueries.S, "Monte Baldo / Pizzocolo relief (world m above the lake)");
            Assert.IsFalse(double.IsNaN(max));
        }

        [Test]
        public void GroundBakeParsesWithDenseGrids()
        {
            byte[] raw;
            using (var gz = new GZipStream(new MemoryStream(File.ReadAllBytes(Baked("terrain-ground-garda.bytes"))), CompressionMode.Decompress))
            using (var ms = new MemoryStream()) { gz.CopyTo(ms); raw = ms.ToArray(); }
            using (var r = new BinaryReader(new MemoryStream(raw)))
            {
                Assert.AreEqual("FLTG", Encoding.ASCII.GetString(r.ReadBytes(4))); Assert.AreEqual(1u, r.ReadUInt32()); Assert.AreEqual(4u, r.ReadUInt32());
                var min = new[] { 100000, 500000, 700000, 500000 }; int k = 0;   // the wide and far rings each drop the cells the finer ring covers
                foreach (var name in new[] { "terrain.near", "terrain.mid", "terrain.wide", "terrain.far" })
                {
                    Assert.AreEqual(name, Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()))); r.ReadByte();
                    int nv = (int)r.ReadUInt32(), ni = (int)r.ReadUInt32();
                    Assert.Greater(nv, min[k++], name + " vertices"); Assert.AreEqual(0, ni % 3, name);
                    r.BaseStream.Seek((long)nv * 40, SeekOrigin.Current);   // pos, normal, colour, aDetail
                    r.BaseStream.Seek((long)ni * 4, SeekOrigin.Current);
                }
                Assert.AreEqual(raw.Length, r.BaseStream.Position, "trailing bytes");
            }
        }

        [TestCase("mid", "macro", 2048)] [TestCase("wide", "macro", 2048)] [TestCase("far", "macro", 2048)]
        [TestCase("mid", "rock", 2048)] [TestCase("wide", "rock", 2048)] [TestCase("far", "rock", 2048)]
        public void MacroTexturesShareTheDemSize(string level, string kind, int size)
        {
            var path = Path.Combine(Application.dataPath, "FoilLab", "Resources", "TerrainMacro", $"garda-{level}-{kind}.bytes");
            var png = File.ReadAllBytes(path);
            Assert.AreEqual(0x89, png[0]); Assert.AreEqual((byte)'P', png[1]);
            int w = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19], h = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
            Assert.AreEqual(size, w); Assert.AreEqual(size, h); Assert.AreEqual(6, png[25], "RGBA colour type");
            Assert.IsTrue(File.Exists(path + ".meta"));
        }
    }
}
