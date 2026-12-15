// CdaCityBakeTests.cs: the Lake Coeur d'Alene waterfront bakes (Tools/VenueBake/bake_cda_city.py -> landmarks/cda-city.bytes,
// blender_cda_resort.py -> landmarks/cda-resort.bytes) parse, and hold the real town: OSM footprints, the 18-storey Resort tower.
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
        public void ResortHeroMeshHasItsFiveGroups()
        {
            var d = Bytes("landmarks/cda-resort.bytes");
            Assert.That(System.Text.Encoding.ASCII.GetString(d, 0, 4), Is.EqualTo("FLHM"));
            using var r = new BinaryReader(new MemoryStream(d));
            r.ReadBytes(4); Assert.That(r.ReadUInt32(), Is.EqualTo(1u));
            int ng = r.ReadByte(); Assert.That(ng, Is.EqualTo(5));   // facade, stone, trim, roof, dark
            for (int g = 0; g < ng; g++)
            {
                r.ReadBytes(r.ReadUInt16());
                int nv = (int)r.ReadUInt32(); Assert.That(nv, Is.GreaterThan(0));
                for (int i = 0; i < nv; i++)
                {
                    float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle(), nx = r.ReadSingle(), ny = r.ReadSingle(), nz = r.ReadSingle();
                    Assert.That(Mathf.Abs(x), Is.LessThanOrEqualTo(27f)); Assert.That(Mathf.Abs(y), Is.LessThanOrEqualTo(12f)); Assert.That(z, Is.InRange(-2.1f, 80f));
                    Assert.That(nx * nx + ny * ny + nz * nz, Is.EqualTo(1f).Within(1e-3f), "unit normals (zero normals bloom into NaN blobs)");
                }
                int ni = (int)r.ReadUInt32(); Assert.That(ni % 3, Is.Zero);
                for (int i = 0; i < ni; i++) Assert.That(r.ReadUInt32(), Is.LessThan((uint)nv));
            }
            Assert.That(r.BaseStream.Position, Is.EqualTo(d.Length));
        }
    }
}
