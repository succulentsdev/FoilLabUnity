// VenuePropLibraryTests.cs — the authored venue props imported by Editor/VenuePropImporter.cs (Resources/VenuePropLibrary): every prop
// and surface is present, draws with shared, instanced HDRP/Lit materials without emission, has Read/Write off, keeps textures within
// 2048, and follows the pivot conventions (unit trees base at 0 / top at 1, boats' waterline inside the hull, rocks resting on y 0).
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FoilLab.Tests
{
    public class VenuePropLibraryTests
    {
        static readonly string[] PropIds =
        {
            "douglas_fir", "spruce_fir", "ponderosa_pine", "conifer_sapling", "dead_fir", "dead_fir_small", "dead_log",
            "boulder_mossy", "boulder_plain", "outcrop_mossy_large", "outcrop_mossy_medium", "palm_fan", "palm_alt",
            "sailboat_cruiser", "motor_yacht_40m", "cruise_ship", "aircraft_carrier", "frigate",
            "young_fir_1", "young_fir_2", "young_fir_3", "young_fir_4", "young_fir_5", "young_fir_6",
        };

        static VenuePropLibrary Lib()
        {
            var lib = VenuePropLibrary.Load();
            Assert.IsNotNull(lib, "Resources/VenuePropLibrary is missing: run FoilLab > Venue Props > Import from ArtSource");
            return lib;
        }

        static IEnumerable<Material> AllMaterials(VenuePropLibrary lib) =>
            lib.Props.SelectMany(p => p.Lods).SelectMany(l => l.Materials).Concat(lib.Surfaces.Select(s => s.Material)).Distinct();

        [Test]
        public void EveryApprovedPropAndSurfaceIsPresent()
        {
            var lib = Lib();
            foreach (var id in PropIds) Assert.IsNotNull(lib.Find(id), id);
            Assert.IsNotNull(lib.FindSurface("dock_planks"));
            Assert.IsNotNull(lib.FindSurface("shore_riprap"));
            foreach (var p in lib.Props)
            {
                Assert.IsNotEmpty(p.Lods, p.Id);
                float last = 0f;
                foreach (var l in p.Lods)
                {
                    Assert.IsNotNull(l.Mesh, p.Id);
                    Assert.AreEqual(l.Mesh.subMeshCount, l.Materials.Length, p.Id + ": one material per submesh");
                    Assert.Greater(l.MaxDistance, last, p.Id + ": LOD distances increase");
                    last = l.MaxDistance;
                }
                Assert.IsFalse(string.IsNullOrEmpty(p.Credit), p.Id + ": attribution recorded");
            }
        }

        [Test]
        public void MaterialsAreInstancedHdrpLitWithoutEmission()
        {
            foreach (var m in AllMaterials(Lib()))
            {
                Assert.IsNotNull(m);
                Assert.AreEqual("HDRP/Lit", m.shader.name, m.name);
                Assert.IsTrue(m.enableInstancing, m.name + ": instancing");
                var e = m.GetColor("_EmissiveColor");
                Assert.LessOrEqual(e.maxColorComponent, 0f, m.name + ": no emission");
                Assert.IsTrue(AssetDatabase.Contains(m), m.name + ": a shared material asset, not a runtime clone");
            }
        }

        [Test]
        public void SmoothnessStaysInItsPbrRange()
        {
            var lib = Lib();
            foreach (var p in lib.Props)
                foreach (var m in p.Lods.SelectMany(l => l.Materials))
                {
                    bool mask = m.GetTexture("_MaskMap") != null;
                    float hi = mask ? m.GetFloat("_SmoothnessRemapMax") : m.GetFloat("_Smoothness");
                    if (p.Kind == VenuePropKind.MooredBoat || p.Kind == VenuePropKind.Ship) Assert.LessOrEqual(hi, 0.80001f, $"{p.Id} {m.name}");
                    else
                    {
                        Assert.LessOrEqual(hi, 0.25001f, $"{p.Id} {m.name}: matte vegetation, wood and rock");
                        if (mask) Assert.AreEqual(0f, m.GetFloat("_MetallicRemapMax"), $"{p.Id} {m.name}: not metallic");
                        else Assert.AreEqual(0f, m.GetFloat("_Metallic"), $"{p.Id} {m.name}: not metallic");
                    }
                }
        }

        [Test]
        public void MeshesAndTexturesAreNotReadableAndCapped()
        {
            var lib = Lib();
            foreach (var l in lib.Props.SelectMany(p => p.Lods)) Assert.IsFalse(l.Mesh.isReadable, l.Mesh.name + ": Read/Write off");
            foreach (var m in AllMaterials(lib))
                foreach (var name in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap" })
                {
                    var t = m.GetTexture(name) as Texture2D;
                    if (t == null) continue;
                    Assert.LessOrEqual(Mathf.Max(t.width, t.height), 2048, $"{m.name} {name}");
                    Assert.IsFalse(t.isReadable, $"{t.name}: Read/Write off");
                    var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t));
                    var fmt = ti.GetPlatformTextureSettings("Standalone").format;
                    Assert.IsTrue(fmt == TextureImporterFormat.BC7 || fmt == TextureImporterFormat.BC5, $"{t.name}: {fmt}");
                }
        }

        [Test]
        public void PivotsFollowTheConventions()
        {
            foreach (var p in Lib().Props)
                foreach (var l in p.Lods)
                {
                    var b = l.Mesh.bounds;
                    switch (p.Kind)
                    {
                        case VenuePropKind.Conifer: case VenuePropKind.Palm: case VenuePropKind.Snag:
                            Assert.AreEqual(0f, b.min.y, 0.003f, l.Mesh.name + ": base at y 0");
                            Assert.AreEqual(1f, b.max.y, 0.08f, l.Mesh.name + ": unit height");
                            Assert.Less(new Vector2(b.center.x, b.center.z).magnitude, 0.35f * Mathf.Max(b.size.x, b.size.z), l.Mesh.name + ": trunk near the centre");
                            break;
                        case VenuePropKind.MooredBoat: case VenuePropKind.Ship:
                            Assert.Less(b.min.y, 0f, l.Mesh.name + ": keel below the waterline");
                            Assert.Greater(b.max.y, 0f, l.Mesh.name + ": topsides above it");
                            Assert.Greater(b.size.z, b.size.x, l.Mesh.name + ": length along z");
                            Assert.AreEqual(0f, b.center.x, 0.05f * b.size.x, l.Mesh.name + ": centred athwartships");
                            break;
                        default:
                            Assert.AreEqual(0f, b.min.y, 0.003f, l.Mesh.name + ": resting on y 0");
                            break;
                    }
                }
        }
    }
}
