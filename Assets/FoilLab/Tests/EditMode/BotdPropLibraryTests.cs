using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FoilLab.Tests
{
    /// <summary>The locally imported Book of the Dead library (git-ignored Asset Store content): skipped on a clean clone.</summary>
    public class BotdPropLibraryTests
    {
        static VenuePropLibrary Lib()
        {
            var lib = Resources.Load<VenuePropLibrary>("BotdPropLibrary");
            if (lib == null) Assert.Ignore("BotD not imported (local Asset Store content)");
            return lib;
        }

        [Test]
        public void EveryLodHasMeshMaterialsAndRisingDistance()
        {
            foreach (var p in Lib().Props)
            {
                Assert.IsNotEmpty(p.Lods, p.Id); StringAssert.Contains("Book of the Dead", p.Credit, p.Id);
                float prev = 0f;
                foreach (var l in p.Lods) { Assert.NotNull(l.Mesh, p.Id); Assert.AreEqual(l.Mesh.subMeshCount, l.Materials.Length, p.Id); Assert.Greater(l.MaxDistance, prev, p.Id); prev = l.MaxDistance; }
            }
        }

        [Test]
        public void EveryConiferReachesTheFarMeshOrHasAStandIn()
        {
            foreach (var p in Lib().OfKind(VenuePropKind.Conifer))
            {
                float far = p.Lods[p.Lods.Length - 1].MaxDistance;
                bool standIn = false; foreach (var (heavy, _, _) in PropInstancer.StandIns) if (heavy == p.Id) standIn = true;
                Assert.IsTrue(far >= 1500f || standIn || far >= 400f && p.Id.StartsWith("botd_sapling"), $"{p.Id} ends at {far} m");
            }
        }

        [Test]
        public void ConifersAndSnagsAreUnitHeightOnTheGround()
        {
            foreach (var p in Lib().Props)
            {
                var b = p.Lods[0].Mesh.bounds;
                if (p.Kind == VenuePropKind.Conifer || p.Kind == VenuePropKind.Snag) { Assert.AreEqual(0f, b.min.y, 0.01f, p.Id); Assert.AreEqual(1f, b.max.y, 0.1f, p.Id); }
                else Assert.AreEqual(0f, b.min.y, 0.01f, p.Id);
            }
        }

        [Test]
        public void MaterialsAreInstancedCompiledStaticAndLocal()
        {
            foreach (var p in Lib().Props) foreach (var l in p.Lods)
            {
                StringAssert.StartsWith(BotdPropImporterPaths.Root, AssetDatabase.GetAssetPath(l.Mesh), p.Id); Assert.IsFalse(l.Mesh.isReadable, p.Id);
                foreach (var m in l.Materials)
                {
                    Assert.NotNull(m.shader, m.name); Assert.IsFalse(m.shader.name.StartsWith("Hidden/"), m.name); Assert.IsFalse(ShaderUtil.ShaderHasError(m.shader), m.name);
                    Assert.IsTrue(m.enableInstancing, m.name); StringAssert.StartsWith(BotdPropImporterPaths.Root, AssetDatabase.GetAssetPath(m), m.name);
                    if (m.HasProperty("_UseWind")) Assert.AreEqual(0f, m.GetFloat("_UseWind"), m.name);
                }
            }
        }

        [Test]
        public void TrackedAssetsNeverDependOnBotd()
        {
            var roots = new System.Collections.Generic.List<string> { "Assets/FoilLab/Resources/VenuePropLibrary.asset" };
            foreach (var g in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/FoilLab" })) roots.Add(AssetDatabase.GUIDToAssetPath(g));
            foreach (var root in roots) foreach (var d in AssetDatabase.GetDependencies(root, true)) StringAssert.DoesNotStartWith(BotdPropImporterPaths.Root, d, root);
        }
    }

    static class BotdPropImporterPaths { public const string Root = "Assets/ThirdParty/BotD"; }
}
