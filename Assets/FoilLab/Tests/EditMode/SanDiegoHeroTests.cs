// SanDiegoHeroTests.cs — the Blender hero set for San Diego Bay (Tools/VenueBake/blender_sandiego_heroes.py ->
// StreamingAssets/baked/landmarks/sandiego-heroes.bytes): it parses, every hero stands at its OSM footprint inside its own keep-out,
// the keep-outs clear the OSM boxes they replace (and only a few dozen), and the waterfront dressing builds with palms off the water.
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace FoilLab.Tests
{
    public class SanDiegoHeroTests
    {
        static TerrainQueries _q;
        static TerrainQueries Q()
        {
            if (_q != null) return _q;
            int Dem(string n, out byte[] rgba)
            {
                rgba = EnvironmentView.DecodeShorePng(File.ReadAllBytes(Path.Combine(Application.dataPath, "FoilLab", "Data", "Baked", "areas", $"sandiego-{n}.png.bytes")));
                return (int)System.Math.Round(System.Math.Sqrt(rgba.Length / 4));
            }
            int wn = Dem("near", out var near), wm = Dem("mid", out var mid), wf = Dem("far", out var far);
            return _q = new TerrainQueries(near, wn, mid, wm, far, wf, null);
        }

        [Test]
        public void HeroBakeParsesAndCoversTheFrontRow()
        {
            var hs = VenueHeroes.Load("sandiego"); Assert.IsNotNull(hs, "StreamingAssets/baked/" + VenueHeroes.Path("sandiego"));
            var names = hs.ConvertAll(h => h.Name);
            foreach (var n in new[] { "USS Midway", "Broadway Pier", "One America Plaza", "Emerald Plaza", "San Diego Convention Center", "Symphony Towers" }) CollectionAssert.Contains(names, n);
            Assert.IsTrue(names.Exists(n => n.StartsWith("Manchester Grand Hyatt")), "Hyatt"); Assert.IsTrue(names.Exists(n => n.StartsWith("Marriott Marquis")), "Marriott");
            int tris = 0;
            foreach (var h in hs)
            {
                Assert.Greater(h.Groups.Count, 0, h.Name);
                foreach (var g in h.Groups)
                {
                    Assert.AreEqual(0, g.I.Length % 3, h.Name + " " + g.Name); tris += g.I.Length / 3;
                    foreach (int i in g.I) Assert.Less(i, g.P.Length, h.Name + " index");
                    foreach (var p in g.P) { Assert.LessOrEqual(Mathf.Abs(p.x), h.KeepX + 1f, $"{h.Name}: outside its keep-out (x)"); Assert.LessOrEqual(Mathf.Abs(p.y), h.KeepY + 1f, $"{h.Name}: outside its keep-out (y)"); Assert.Less(p.z, 170f, h.Name); }
                }
            }
            Assert.Greater(tris, 0, "heroes have geometry");   // no triangle cap for San Diego (Grant, 2026-12-17): keep it reasonable, not budgeted
        }

        [Test]
        public void KeepOutsClearOnlyTheReplacedBoxesAndPropsBuild()
        {
            var v = VenueCatalog.Find("sandiego"); var q = Q(); var hs = VenueHeroes.Load("sandiego"); Assert.IsNotNull(hs);
            var keep = VenueHeroes.KeepOuts(hs, v.Frame);
            var bs = VenueSkyline.Read(VenueSkyline.Load("sandiego"));
            var cov = VenueHeroes.Covered(keep, bs);
            Assert.Greater(cov.Count, 8, "the OSM towers under the heroes"); Assert.Less(cov.Count, 120, "keep-outs too greedy");
            foreach (var h in hs) Assert.IsTrue(VenueHeroes.Inside(keep, v.Frame.ToWeb(h.Lat, h.Lon)), h.Name);

            var meshes = new List<Mesh>(); var names = new List<string>();
            VenueProps.Build(v, q, (n, m, lod, mt) => { names.Add(n); meshes.Add(m); });
            try
            {
                Assert.IsTrue(names.Exists(n => n.StartsWith("heroes")), "hero meshes");
                Assert.IsTrue(names.Exists(n => n.StartsWith("sd seawall")), "seawall");
                Assert.IsTrue(names.Exists(n => n.StartsWith("sd palms")), "palms");
                Assert.Greater(SanDiegoWaterfront.Palms, 40, "palms"); Assert.Greater(SanDiegoWaterfront.Rocks, 200, "riprap");
                foreach (var m in meshes) { var b = m.bounds; Assert.IsFalse(float.IsNaN(b.center.x + b.center.y + b.center.z + b.size.x), m.name); }
            }
            finally { foreach (var m in meshes) if (m != null) Object.DestroyImmediate(m); }
        }
    }
}
