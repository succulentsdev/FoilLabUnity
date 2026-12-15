// ConiferMaterials.cs — the conifer look in material form (called by VenuePropImporter for every Conifer prop material):
//   foliage (alpha-clipped cards): FoilLab/ConiferFoliage (HDRP/Lit fork that reads the baked vertex-alpha canopy AO), Material Type Translucent
//   with the "FoilLab Conifer Foliage" diffusion profile (warm olive-gold transmission: the low sun lights the needle tips from behind),
//   double sided with the crown's outward normals kept on both faces (no flip), alpha clip with mip coverage preserved (texture import).
//   bark: the same shader, opaque, rough and dark, normal map pushed so the furrows read.
// The diffusion profile asset is created once, hashed, and registered in HDRP's default volume (the list the materials resolve against).
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    public static class ConiferMaterials
    {
        public const string ProfilePath = "Assets/FoilLab/Art/VenueProps/Trees/FoilLab Conifer Foliage.asset";

        public static void Tune(Material m, bool clip, string srcName)
        {
            bool billboard = srcName.Contains("Billboard");
            if (!clip)
            {   // bark: rough, dark, deeply furrowed
                var c = m.GetColor("_BaseColor"); m.SetColor("_BaseColor", new Color(c.r * 0.78f, c.g * 0.74f, c.b * 0.72f, 1f));
                if (m.GetTexture("_NormalMap") != null) m.SetFloat("_NormalScale", Mathf.Max(m.GetFloat("_NormalScale"), 1.5f));
                if (m.GetTexture("_MaskMap") != null) { m.SetFloat("_SmoothnessRemapMin", 0.02f); m.SetFloat("_SmoothnessRemapMax", 0.16f); }
                else m.SetFloat("_Smoothness", 0.08f);
                return;
            }
            m.SetFloat("_Smoothness", 0.12f);
            if (billboard) return;   // far cross-cards: no transmission cost, still the stand tint
            var profile = Profile();
            m.SetFloat("_MaterialID", 5f);          // Translucent
            m.SetFloat("_TransmissionEnable", 1f);
            m.SetFloat("_Thickness", 0.35f); m.SetVector("_ThicknessRemap", new Vector4(0f, 1f, 0f, 0f));
            SetProfile(m, profile);
        }

        public static DiffusionProfileSettings Profile()
        {
            var p = AssetDatabase.LoadAssetAtPath<DiffusionProfileSettings>(ProfilePath);
            if (p == null)
            {
                p = ScriptableObject.CreateInstance<DiffusionProfileSettings>(); p.name = "FoilLab Conifer Foliage";
                AssetDatabase.CreateAsset(p, ProfilePath);
                p.scatteringDistance = new Color(0.45f, 0.55f, 0.18f);   // thin needle sprays: short, green-gold scatter
                p.transmissionTint = new Color(0.86f, 0.74f, 0.22f);     // warm olive-gold light through the needle tips
                p.worldScale = 0.5f;
                EditorUtility.SetDirty(p);
                var thick = p.GetType().GetField("profile", BindingFlags.NonPublic | BindingFlags.Instance);
                var prof = thick?.GetValue(p);
                var remap = prof?.GetType().GetField("thicknessRemap", BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic);
                if (remap != null) { remap.SetValue(prof, new Vector2(0f, 1.2f)); thick.SetValue(p, prof); EditorUtility.SetDirty(p); }
                AssetDatabase.SaveAssets();
                var table = AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => { try { return a.GetTypes(); } catch { return Type.EmptyTypes; } }).FirstOrDefault(t => t.Name == "DiffusionProfileHashTable");
                table?.GetMethod("UpdateDiffusionProfileHashNow", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(null, new object[] { p });
                AssetDatabase.SaveAssets();
            }
            Register(p);
            return p;
        }

        static void Register(DiffusionProfileSettings p)
        {
            var vp = GraphicsSettings.GetRenderPipelineSettings<HDRPDefaultVolumeProfileSettings>()?.volumeProfile;
            var utils = typeof(HDRenderPipeline).Assembly.GetType("UnityEngine.Rendering.HighDefinition.VolumeUtils");
            var add = utils?.GetMethod("TryAddDiffusionProfiles", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (vp == null || add == null) { Debug.LogWarning("ConiferMaterials: could not register the foliage diffusion profile; add it to HDRP's default volume's Diffusion Profile List"); return; }
            add.Invoke(null, new object[] { vp, new[] { p } });
            EditorUtility.SetDirty(vp);
        }

        public static void SetProfile(Material m, DiffusionProfileSettings p)
        {
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(p));
            var hdu = typeof(HDRenderPipeline).Assembly.GetType("UnityEngine.Rendering.HighDefinition.HDUtils");
            var conv = hdu?.GetMethod("ConvertGUIDToVector4", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            var prof = p.GetType().GetField("profile", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(p);
            uint hash = prof != null ? (uint)prof.GetType().GetField("hash").GetValue(prof) : 0u;
            if (conv != null) m.SetVector("_DiffusionProfileAsset", (Vector4)conv.Invoke(null, new object[] { guid }));
            m.SetFloat("_DiffusionProfileHash", BitConverter.ToSingle(BitConverter.GetBytes(hash), 0));
        }

        [MenuItem("FoilLab/Venue Props/Re-import the three conifers")]
        public static void ReimportConifers()
        {
            var ids = new System.Collections.Generic.List<string> { "douglas_fir", "spruce_fir" };
            for (int k = 1; k <= 9; k++) ids.Add("young_fir_" + k);
            VenuePropImporter.ImportOnly(ids.ToArray());
        }
    }
}
