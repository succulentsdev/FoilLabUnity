using System;
using NUnit.Framework;
using UnityEngine;

namespace FoilLab.Tests
{
    public class FantasySetpieceTests
    {
        [Test]
        public void EveryReachBuildsFiniteSetpiecesClearOfTheRaft([NUnit.Framework.Range(0, 9)] int k)
        {
            var m = FantasySetpieces.Build(k);
            Assert.IsNotNull(m[(int)FantasySetpieces.Kind.Rock], "rock"); Assert.IsNotNull(m[(int)FantasySetpieces.Kind.PortalRock] ?? m[(int)FantasySetpieces.Kind.PortalGlow], "portal");
            int verts = 0;
            foreach (var mesh in m)
            {
                if (mesh == null) continue;
                Assert.AreEqual(0, (int)mesh.GetIndexCount(0) % 3, mesh.name + " triangles");
                foreach (var v in mesh.vertices) { Assert.IsFalse(float.IsNaN(v.x + v.y + v.z) || float.IsInfinity(v.x + v.y + v.z), mesh.name); }
                verts += mesh.vertexCount;
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            Assert.Greater(verts, 2000);
        }

        [Test]
        public void SolidsAreWoundOutward()
        {
            foreach (var g in new[] { FGeom.Sphere(5, 12, 8), FGeom.Torus(10, 2, 8, 16), FGeom.Box(2, 3, 4), FGeom.Icosahedron(4, 1), FGeom.Cylinder(1, 2, 5, 8), FGeom.FloatingIsland(40, 60, 3), FGeom.NaturalArch(60, 30, 5, 2), FGeom.TabularIceberg(60, 20, 40, 4), FGeom.CraggySpire(8, 50, 5) })
            {
                var f = g.Flat ? g : g.ToFlat(); double v = 0;
                for (int t = 0; t + 2 < f.I.Count; t += 3) v += Vector3.Dot(f.P[f.I[t]], Vector3.Cross(f.P[f.I[t + 1]], f.P[f.I[t + 2]]));
                Assert.Greater(v, 0, "signed volume");
            }
        }

        [Test]
        public void NothingStandsInTheRiverCorridorAtTheWaterline([NUnit.Framework.Range(0, 9)] int k)
        {
            double x0 = k * FantasyVoyage.Reach - 60, x1 = (k + 1) * FantasyVoyage.Reach + 60; int n = (int)((x1 - x0) / 2);
            var cx = new double[n]; var cz = new double[n]; var cy = new double[n];
            for (int i = 0; i < n; i++) { cx[i] = x0 + i * 2; cz[i] = FantasyVoyage.RiverZ(cx[i]); cy[i] = FantasyVoyage.PathY(cx[i]); }
            int checkedV = 0, close = 0; string first = null;
            foreach (var mesh in FantasySetpieces.Build(k))
            {
                if (mesh == null) continue;
                if (mesh.name.Contains("Portal")) { UnityEngine.Object.DestroyImmediate(mesh); continue; }   // the portals frame the way in: the raft passes through them (a gold ring dips below the water)
                foreach (var v in mesh.vertices)
                {
                    double wz = -v.z, best = double.MaxValue; int bi = 0;
                    for (int i = 0; i < n; i++) { double d = (cx[i] - v.x) * (cx[i] - v.x) + (cz[i] - wz) * (cz[i] - wz); if (d < best) { best = d; bi = i; } }
                    if (v.y < cy[bi] - 3.5 || v.y > cy[bi] + 6) continue;   // only what stands at the waterline
                    checkedV++;
                    if (Math.Sqrt(best) < 5.0) { close++; if (first == null) first = $"{mesh.name}: vertex ({v.x:F1}, {v.y:F1}, {wz:F1}) is {Math.Sqrt(best):F1} m from the river's centre line"; }
                }
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            Assert.Greater(checkedV, 50, "something stands at the waterline");
            // an S-bend can double back past a rock placed (as the web places it) on the outside of the bend; a wrong rotation or bend sign would put whole arches in the river
            Assert.LessOrEqual(close, checkedV / 100, first);
        }

        [Test]
        public void WaterworksExistWhereTheSeasStepAndAreFinite()
        {
            int built = 0;
            for (int s = 0; s < 10; s++)
            {
                var ww = FantasyWaterworks.Build(s);
                if (ww == null) { Assert.AreEqual(FantasyVoyage.Level(s), FantasyVoyage.Level(s - 1), "a level step has waterworks, reach " + s); continue; }
                built++;
                Assert.IsNotNull(ww.curtain, "curtain " + s); Assert.IsNotNull(ww.spray, "spray " + s);
                foreach (var m in new[] { ww.sheets, ww.curtain, ww.spray })
                {
                    if (m == null) continue;
                    foreach (var v in m.vertices) Assert.IsFalse(float.IsNaN(v.x + v.y + v.z) || float.IsInfinity(v.x + v.y + v.z), m.name);
                    Assert.AreEqual(0, (int)m.GetIndexCount(0) % 3, m.name);
                }
                Assert.AreEqual(0, ww.spray.vertexCount % 4, "a quad per spray point");
            }
            Assert.Greater(built, 3, "several reaches have a step");
            Assert.IsNotNull(FantasyWaterworks.BillowPlane(9, 1.6f), "cloud sea billow");
        }

        [Test]
        public void GorgesStandBackFromTheRiverAndOnlyThreeBiomesHaveOne()
        {
            int gorges = 0, close = 0, total = 0; string first = null;
            for (int k = 0; k < 10; k++)
            {
                var g = FantasyGorge.Build(k);
                if (g == null) { Assert.IsFalse(FantasyGorge.Envelopes.ContainsKey(FantasyVoyage.IdOf(k))); continue; }
                gorges++; Assert.IsNotNull(g.walls);
                double x0 = k * FantasyVoyage.Reach - 40, x1 = (k + 1) * FantasyVoyage.Reach + 40; int n = (int)((x1 - x0) / 2); var cx = new double[n]; var cz = new double[n];
                for (int i = 0; i < n; i++) { cx[i] = x0 + i * 2; cz[i] = FantasyVoyage.RiverZ(cx[i]); }
                foreach (var v in g.walls.vertices)
                {
                    Assert.IsFalse(float.IsNaN(v.x + v.y + v.z) || float.IsInfinity(v.x + v.y + v.z));
                    double best = double.MaxValue; for (int i = 0; i < n; i++) { double d = (cx[i] - v.x) * (cx[i] - v.x) + (cz[i] + v.z) * (cz[i] + v.z); if (d < best) best = d; }
                    if (Math.Sqrt(best) <= 60) { close++; first ??= $"{g.walls.name} vertex ({v.x:F0}, {v.y:F0}, {-v.z:F0}) is {Math.Sqrt(best):F0} m from the river"; }   // an S-bend can double back past a wall, as the web's do
                    total++;
                }
                if (FantasyGorge.Envelopes[FantasyVoyage.IdOf(k)].trees) Assert.IsNotNull(g.trees, "the hero gorge has a forest");
            }
            Assert.AreEqual(3, gorges);
            Assert.LessOrEqual(close, total / 8, first);   // the tight meanders of the ice labyrinth fold the inner wall back toward the river (as the web's do); a wrong side or sign would put half the wall there
        }
    }
}
