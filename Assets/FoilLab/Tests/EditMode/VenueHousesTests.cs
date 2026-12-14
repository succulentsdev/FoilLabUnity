// VenueHousesTests.cs — the Point Loma house footprints (Tools/VenueBake/bake_venue_houses.py) parse, are plausible dwellings, replace
// boxes deterministically, and the imported library holds both house variants at a sane real size.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace FoilLab.Tests
{
    public class VenueHousesTests
    {
        [Test]
        public void BakeParsesWithPlausibleFootprints()
        {
            var bytes = VenueHouses.Load("sandiego"); Assert.IsNotNull(bytes, "Resources/Skylines/sandiego-houses");
            int inside = 0; var vh = VenueHouses.Read(bytes); Assert.Greater(vh.Houses.Count, 1000, "Point Loma houses");
            foreach (var h in vh.Houses)
            {
                Assert.GreaterOrEqual(h.Foot.Length, 4); Assert.That(h.Size.x, Is.InRange(4f, 40f)); Assert.GreaterOrEqual(h.Size.x, h.Size.y);
                if (vh.Covers(h.C)) inside++;
            }
            Assert.Greater(inside, vh.Houses.Count * 0.9f, "footprint centroids are on their own footprint (concave outlines excepted)");
        }

        [Test]
        public void SkylineReplacementIsDeterministic()
        {
            var bs = VenueSkyline.Read(VenueSkyline.Load("sandiego"));
            var a = VenueHouses.Read(VenueHouses.Load("sandiego")).SkylineBoxes(bs); var b = VenueHouses.Read(VenueHouses.Load("sandiego")).SkylineBoxes(bs);
            Assert.AreEqual(a.Count, b.Count); Assert.Greater(a.Count, 100, "skyline boxes replaced"); Assert.Less(a.Count, bs.Count / 2);
        }

        [Test]
        public void LibraryHousesAreRealSizedWithLods()
        {
            var lib = VenuePropLibrary.Load(); Assert.IsNotNull(lib);
            int n = 0;
            foreach (var p in lib.ForVenue("sandiego", VenuePropKind.House))
            {
                n++; Assert.That(p.Length, Is.InRange(6f, 18f), p.Id); Assert.That(p.Beam, Is.InRange(6f, 18f), p.Id); Assert.That(p.Height, Is.InRange(3f, 9f), p.Id);
                Assert.Less(p.Lods[0].Triangles, 8000, p.Id);
            }
            Assert.GreaterOrEqual(n, 1);
        }

        [Test]
        public void MixIsMidColonialsWhereTheyFitAndPlainOnSmallLots()
        {
            var vh = VenueHouses.Read(VenueHouses.Load("sandiego"));
            int mid = 0, small = 0, midSmall = 0;
            foreach (var h in vh.Houses)
            {
                float area = h.Size.x * h.Size.y; var m = VenueHouses.Choose(h.Hash, area, h.Size.y);
                Assert.AreEqual(m, VenueHouses.Choose(h.Hash, area, h.Size.y), "deterministic");
                bool fits = area >= VenueHouses.MidMinArea && h.Size.y >= VenueHouses.MidMinShort;
                if (m == VenueHouses.Mix.Mid) { mid++; if (!fits) midSmall++; } else { small++; Assert.IsFalse(fits, "plain houses only on small lots"); }
            }
            float n = vh.Houses.Count;
            Assert.AreEqual(0, midSmall, "mid houses only where the lot fits one");
            Assert.That(mid / n, Is.InRange(0.80f, 0.97f), "the mid layouts are the large majority");
            Assert.That(small / n, Is.InRange(0.03f, 0.20f), "small lots fall back to the plain houses");
            Debug.Log($"[VenueHousesTests] mix of {n}: mid {mid} ({mid / n:P1}), plain small-lot {small} ({small / n:P1})");
        }

        [Test]
        public void MidPickSpreadsOverEveryLayoutAndColourway()
        {
            var seen = new int[10]; uint hsh = 12345u;
            for (int i = 0; i < 5000; i++) { hsh = hsh * 1664525u + 1013904223u; int k = VenueHouses.PickMid(hsh, 10); Assert.AreEqual(k, VenueHouses.PickMid(hsh, 10)); seen[k]++; }
            foreach (int c in seen) Assert.That(c, Is.InRange(380, 620), "roughly equal use");
        }

        [Test]
        public void NoColonialAndFiveMidLayoutsWithTwoColourwaysInTheLibrary()
        {
            var lib = VenuePropLibrary.Load(); Assert.IsNotNull(lib);
            var mids = new List<string>(); var all = new HashSet<string>();
            foreach (var p in lib.ForVenue("sandiego", VenuePropKind.House)) { all.Add(p.Id); if (p.Id.StartsWith("house_mid_v") && !p.Id.EndsWith(VenueHouses.FarSuffix)) mids.Add(p.Id); }
            Assert.IsFalse(all.Contains("house_spanish_colonial"), "the 4.5k-tri colonial is gone from San Diego");
            Assert.AreEqual(10, mids.Count, "5 layouts x 2 colourways");
            foreach (var id in mids) Assert.IsTrue(all.Contains(id + VenueHouses.FarSuffix), id + " has a far LOD prop");
            foreach (var id in new[] { "house_ca_v1", "house_ca_v2", "house_ca_v3" }) Assert.IsTrue(all.Contains(id), id + " (small-lot fallback)");
        }

        [Test]
        public void NoBungalowInTheLibrary()
        {
            var lib = VenuePropLibrary.Load(); Assert.IsNotNull(lib);
            foreach (var p in lib.ForVenue("sandiego", VenuePropKind.House)) Assert.AreNotEqual("house_bungalow", p.Id);
        }

        [Test]
        public void HouseRangesReachTheFarBoxHandover()
        {
            Assert.GreaterOrEqual(VenueHouses.NearRange, 2000f);
            var lib = VenuePropLibrary.Load(); Assert.IsNotNull(lib);
            var byId = new Dictionary<string, VenuePropLibrary.Prop>(); foreach (var p in lib.ForVenue("sandiego", VenuePropKind.House)) byId[p.Id] = p;
            foreach (var p in byId.Values)
            {
                float last = p.Lods[p.Lods.Length - 1].MaxDistance;
                if (p.Id.StartsWith("house_ca_v")) Assert.GreaterOrEqual(last, VenueHouses.NearRange, p.Id);
                else if (p.Id.StartsWith("house_mid_v") && !p.Id.EndsWith(VenueHouses.FarSuffix))
                {
                    Assert.GreaterOrEqual(last, VenueHouses.MidRange, p.Id); Assert.That(last, Is.EqualTo(VenueHouses.MidRange).Within(0.5f), p.Id + " mid LOD ends at the swap");
                    Assert.IsTrue(byId.TryGetValue(p.Id + VenueHouses.FarSuffix, out var far), p.Id + " far LOD");
                    Assert.GreaterOrEqual(far.Lods[far.Lods.Length - 1].MaxDistance, VenueHouses.NearRange, far.Id);
                    Assert.Less(far.Lods[0].Triangles, p.Lods[0].Triangles / 2, far.Id + " is a real reduction");
                    Assert.That(far.Beam, Is.EqualTo(p.Beam).Within(0.4f), far.Id); Assert.That(far.Length, Is.EqualTo(p.Length).Within(0.4f), far.Id);   // same frame: the swap does not shift or resize the house
                }
            }
        }

        [Test]
        public void VariantPickPrefersModelsThatFitTheFootprint()
        {
            var areas = new float[] { 80f, 100f, 120f, 140f };
            for (uint h = 0; h < 400; h++)
            {
                int i = VenueHouses.PickVariant(h << 8, 105f, areas);
                Assert.LessOrEqual(areas[i], 105f * 1.3f);
                Assert.AreEqual(i, VenueHouses.PickVariant(h << 8, 105f, areas), "deterministic");
            }
            Assert.AreEqual(0, VenueHouses.PickVariant(12345u, 30f, areas), "nothing fits: the smallest");
            var seen = new HashSet<int>(); for (uint h = 0; h < 50; h++) seen.Add(VenueHouses.PickVariant(h << 8, 200f, areas));
            Assert.AreEqual(4, seen.Count, "every variant is used on a big lot");
        }
    }
}
