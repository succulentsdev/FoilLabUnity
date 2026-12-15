using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace FoilLab.Tests
{
    /// <summary>The pure placement rules of CdaForest: aspect, blue-noise spacing, determinism. No assets needed.</summary>
    public class CdaForestTests
    {
        static readonly Vector2 North = new Vector2(0f, 1f);

        [Test]
        public void SouthFacingSlopeIsDrierThanNorthFacing()
        {
            // a plane that falls toward +z only: with north = +z the ground faces north; flipping the plane makes it face south
            CdaForest.Height facesNorth = (x, z) => 100f - 0.4f * z, facesSouth = (x, z) => 100f + 0.4f * z;
            var n = CdaForest.Sample(facesNorth, new Vector2(10, 10), North, 0.7f);
            var s = CdaForest.Sample(facesSouth, new Vector2(10, 10), North, 0.7f);
            Assert.Less(n.South, 0f); Assert.Greater(s.South, 0f);
            Assert.Greater(s.Dry, n.Dry);
        }

        [Test]
        public void SpacingKeepsHalfTheRadiiApart()
        {
            var sp = new CdaForest.Spacing(8f, 18f); var pts = new List<(Vector2 p, float r)>();
            for (int i = 0; i < 4000; i++)
            {
                var p = new Vector2(CdaForest.Rand(i, 1, 9u, 0) * 120f, CdaForest.Rand(i, 2, 9u, 1) * 120f); float r = 3f + 6f * CdaForest.Rand(i, 3, 9u, 2);
                if (sp.TryAdd(p, r)) pts.Add((p, r));
            }
            Assert.Greater(pts.Count, 20);
            for (int a = 0; a < pts.Count; a++) for (int b = a + 1; b < pts.Count; b++)
                Assert.GreaterOrEqual((pts[a].p - pts[b].p).magnitude, 0.5f * (pts[a].r + pts[b].r) - 1e-4f);
        }

        [Test]
        public void PlantingIsDeterministic()
        {
            List<string> Run()
            {
                var l = new List<string>(); var rng = new System.Random(4716); CdaForest.Height h = (x, z) => 50f + 0.2f * x;
                for (int i = 0; i < 200; i++)
                {
                    var site = CdaForest.Sample(h, new Vector2(i * 3.1f, i * 1.7f), North, 0.7f);
                    var k = CdaForest.Pick(site, 20f, 18f, rng, true); l.Add(CdaForest.IdFor(k, 18f, rng) ?? "fir");
                }
                return l;
            }
            CollectionAssert.AreEqual(Run(), Run());
        }

        [Test]
        public void ShoreFringeStaysYoungAndShort()
        {
            var site = new CdaForest.Site { Age = 1f, Dry = 0.5f, Patch = 0.5f };
            Assert.Less(CdaForest.TargetHeight(site, 3f, 50f, 0.5f), CdaForest.TargetHeight(site, 40f, 50f, 0.5f));
            var rng = new System.Random(1);
            for (int i = 0; i < 200; i++) Assert.AreNotEqual(CdaForest.Kind.Stand, CdaForest.Pick(site, 4f, 25f, rng, true));
        }

        [Test]
        public void EverySpeciesIdIsKnownToTheImporter()
        {
            var ids = new List<string>(); foreach (var t in CdaForest.Open) ids.Add(t.id); foreach (var t in CdaForest.Stand) ids.Add(t.id); foreach (var t in CdaForest.Young) ids.Add(t.id); foreach (var t in CdaForest.Veterans) ids.Add(t.id); ids.AddRange(CdaForest.Clumps);
            var lib = Resources.Load<VenuePropLibrary>("BotdPropLibrary"); if (lib == null) Assert.Ignore("BotD not imported (local Asset Store content)");
            foreach (var id in ids) Assert.NotNull(lib.Find(id), id);
        }
    }
}
