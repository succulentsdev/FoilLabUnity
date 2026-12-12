using NUnit.Framework;
using UnityEngine;

namespace FoilLab.Tests
{
    /// <summary>BoatMaterialDetails: the three procedural detail maps tile without a seam, stay neutral on average (no tilt, no
    /// roughness shift), carry a full mip chain, and the boat parts are classified as Docs/HDRP_BOAT_MATERIALS.md says.</summary>
    public class BoatMaterialDetailsTests
    {
        [Test]
        public void MapsAreSeamlessNeutralAndMipped([Values] BoatMaterialDetails.Pattern p)
        {
            const int s = BoatMaterialDetails.Size;
            var levels = BoatMaterialDetails.GenerateMips(p, s);
            Assert.AreEqual(9, levels.Count, "256 down to 1");
            var l0 = levels[0];
            double r = 0, g = 0, b = 0, seam = 0, inner = 0;
            foreach (var c in l0) { r += c.r; g += c.g; b += c.b; }
            r /= l0.Length; g /= l0.Length; b /= l0.Length;
            Assert.AreEqual(127.5, r, 2.0, "mean x slope");
            Assert.AreEqual(127.5, g, 2.0, "mean y slope");
            Assert.AreEqual(127.5, b, 3.0, "mean roughness offset");
            for (int y = 0; y < s; y++)
            {   // across the wrap (last column -> first) vs across the middle of the tile
                seam += Mathf.Abs(l0[y * s].r - l0[y * s + s - 1].r) + Mathf.Abs(l0[y * s].b - l0[y * s + s - 1].b);
                inner += Mathf.Abs(l0[y * s + s / 2].r - l0[y * s + s / 2 - 1].r) + Mathf.Abs(l0[y * s + s / 2].b - l0[y * s + s / 2 - 1].b);
            }
            Assert.LessOrEqual(seam, inner * 1.5 + s, "the tile edge jumps more than its interior");
            var top = levels[levels.Count - 1][0];
            Assert.AreEqual(128, top.r, 2); Assert.AreEqual(128, top.g, 2);
            Assert.GreaterOrEqual(top.b, 127, "a far mip is no smoother than the near one (Toksvig)");
        }

        [Test]
        public void FinishesMatchTheRealisticTargets()
        {
            var sh = Shader.Find("FoilLab/BoatLit");
            if (sh == null) Assert.Ignore("FoilLab/BoatLit not available");
            var m = new Material(sh);
            try
            {
                void Check(BoatMaterialDetails.Kind k, float smoothLo, float smoothHi, float metalLo, float slopeMax)
                {
                    m.SetFloat("_Roughness", 0.5f); m.SetFloat("_Metalness", 0f); BoatMaterialDetails.Set(m, k);
                    float sm = 1f - m.GetFloat("_Roughness"), me = m.GetFloat("_Metalness");
                    Assert.That(sm, Is.InRange(smoothLo - 0.001f, smoothHi + 0.001f), k + " smoothness"); Assert.GreaterOrEqual(me, metalLo, k + " metal");
                    Assert.LessOrEqual(m.GetVector("_Detail").x, slopeMax, k + " normal slope");
                }
                Check(BoatMaterialDetails.Kind.Carbon, 0.50f, 0.58f, 0f, 0.03f);
                Check(BoatMaterialDetails.Kind.Paint, 0.38f, 0.46f, 0f, 0.03f);
                Check(BoatMaterialDetails.Kind.NonSkid, 0.18f, 0.26f, 0f, 1f);
                Check(BoatMaterialDetails.Kind.Gelcoat, 0.85f, 0.90f, 0f, 0.01f);
                Check(BoatMaterialDetails.Kind.Foil, 0.85f, 0.90f, 0f, 0.01f);
                Check(BoatMaterialDetails.Kind.Anodized, 0.55f, 0.70f, 0.85f, 0.03f);
                Check(BoatMaterialDetails.Kind.Metal, 0.55f, 0.70f, 0.85f, 0.03f);
            }
            finally { Object.DestroyImmediate(m); }
        }

        [Test]
        public void PartsAreClassifiedByName()
        {
            var sh = Shader.Find("FoilLab/BoatLit");
            if (sh == null) Assert.Ignore("FoilLab/BoatLit not available");
            var m = new Material(sh);
            try
            {
                BoatMaterialDetails.Kind K(string renderer, string mat, float lum = 0.5f, float rough = 0.4f, float metal = 0f)
                {
                    m.name = mat; m.SetColor("_BaseColor", new Color(lum, lum, lum, 1)); m.SetFloat("_Roughness", rough); m.SetFloat("_Metalness", metal);
                    return BoatMaterialDetails.Classify(renderer, m);
                }
                Assert.AreEqual(BoatMaterialDetails.Kind.Paint, K("hull_ac75", "boat MeshStandardMaterial", 0.03f, 0.35f, 0.2f));
                Assert.AreEqual(BoatMaterialDetails.Kind.Paint, K("Mesh", "Deck_Gloss"));
                Assert.AreEqual(BoatMaterialDetails.Kind.NonSkid, K("Mesh", "Deck_NonSkid"));
                Assert.AreEqual(BoatMaterialDetails.Kind.NonSkid, K("pad_ac75", "boat MeshStandardMaterial", 0.06f, 0.9f));
                Assert.AreEqual(BoatMaterialDetails.Kind.Carbon, K("Mesh", "Satin_Carbon"));
                Assert.AreEqual(BoatMaterialDetails.Kind.Carbon, K("", "boat MeshStandardMaterial", 0.02f, 0.35f, 0.3f));
                Assert.AreEqual(BoatMaterialDetails.Kind.Anodized, K("Mesh", "Mast_Alloy", 0.5f, 0.3f, 1f));
                Assert.AreEqual(BoatMaterialDetails.Kind.Metal, K("winch_main", "boat MeshStandardMaterial", 0.6f, 0.3f, 0.9f));
                Assert.AreEqual(BoatMaterialDetails.Kind.Foil, K("foil_main", "boat MeshStandardMaterial", 0.03f, 0.3f));
                Assert.AreEqual(BoatMaterialDetails.Kind.Foil, K("FoilArm_Port", "Foil_HiMod_Carbon", 0.3f, 0.48f));
                Assert.AreEqual(BoatMaterialDetails.Kind.Carbon, K("FoilPockets", "Aero_Carbon_UD", 1f, 0.48f));
                Assert.AreEqual(BoatMaterialDetails.Kind.Carbon, K("", "boat MeshStandardMaterial", 0.02f, 0.48f, 0f));   // an unnamed Cup spar
                Assert.AreEqual(BoatMaterialDetails.Kind.None, K("Mesh", "Window_Tint"));
                Assert.AreEqual(BoatMaterialDetails.Kind.None, K("Mesh", "Hull_Antifouling"));
                Assert.AreEqual(BoatMaterialDetails.Kind.None, K("tramp_ac75", "boat MeshStandardMaterial", 0.03f, 0.8f));
                m.SetVector("_Cloth", new Vector4(1, 90, 0.6f, 0.25f));
                Assert.AreEqual(BoatMaterialDetails.Kind.Sail, K("", "boat MeshStandardMaterial"));
            }
            finally { Object.DestroyImmediate(m); }
        }
    }
}
