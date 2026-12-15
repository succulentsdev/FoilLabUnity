// CdaCityBakeTests.cs: the Lake Coeur d'Alene waterfront bakes (Tools/VenueBake/bake_cda_city.py -> landmarks/cda-city.bytes,
// the Blender resort / marina props) parse, and hold the real town: OSM footprints, the 18-storey Resort tower.
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace FoilLab.Tests
{
    public class CdaCityBakeTests
    {
        static byte[] Bytes(string rel)
        {
            var p = Path.Combine(Application.streamingAssetsPath, "baked", rel);
            Assume.That(File.Exists(p), "missing " + p);
            return File.ReadAllBytes(p);
        }

        [Test]
        public void CityBakeParsesWithTheRealWaterfront()
        {
            var c = CdaCity.Read(Bytes("landmarks/cda-city.bytes"));
            Assert.That(c.Buildings.Count, Is.GreaterThan(4000), "OSM building footprints");
            Assert.That(c.Piers.Count, Is.GreaterThan(100), "OSM docks and piers");
            int heroes = 0; foreach (var b in c.Buildings) if (b.Hero == 1) { heroes++; Assert.That(b.Eave, Is.InRange(55f, 70f), "Resort tower height (65.8 m)"); }
            Assert.That(heroes, Is.EqualTo(1), "one Coeur d'Alene Resort Tower");
        }

        [Test]
        public void ResortAndMarinaPropsAreImportedFromBlender()
        {
            var lib = Resources.Load<VenuePropLibrary>("VenuePropLibrary");
            Assert.That(lib, Is.Not.Null);
            // id, long axis (m, along z), max height
            foreach (var (id, len, maxH) in new[] { ("cda_resort", 52.8f, 72f), ("cda_slip_cover", 9.4f, 6f), ("cda_kiosk", 4.5f, 6.5f), ("cda_tour_boat", 24f, 8f) })
            {
                var p = lib.Find(id); Assert.That(p, Is.Not.Null, id + " imported (FoilLab > Venue Props, or VenuePropImporter.ImportOnly)");
                Assert.That(p.Venues, Does.Contain("cda"));
                var m = p.Lods[0].Mesh; Assert.That(m, Is.Not.Null); Assert.That(m.bounds.size.z, Is.EqualTo(len).Within(0.6f), id + " long axis on z");
                Assert.That(m.bounds.size.y, Is.LessThan(maxH), id + " height");
                foreach (var mat in p.Lods[0].Materials) Assert.That(mat, Is.Not.Null, id + " materials");
            }
            Assert.That(lib.Find("cda_resort").Lods[0].Mesh.bounds.min.y, Is.EqualTo(0f).Within(0.01f), "grounded at y 0");
        }
    }
}
