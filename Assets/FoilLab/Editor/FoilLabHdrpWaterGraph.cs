// FoilLabHdrpWaterGraph.cs: builds the HDRP Water material that HdrpOceanSwitch (F12) draws the ocean with, so nobody wires
// Shader Graph by hand. FoilLab > HDRP > HDRP Water > Build; it also runs by itself after a script reload when the graph or the
// material is missing or out of date. Docs/HDRP_WATER_TOGGLE.md.
//   1. Copies HDRP's default Water.shadergraph (from the HDRP package) to Shaders/HdrpWater/FoilLabSeaWater.shadergraph and
//      rewires it to FoilLabSeaWaterSG.hlsl (FoilLabShaderGraphPatch): our waves, wake and bow ridge in place of HDRP's simulation.
//   2. Makes Resources/FoilLabHdrpOcean.mat from it (HdrpOceanSwitch loads it by name).
//   3. Turns Water on in the HDRP asset (Water support; Exclusion, Decals and Horizontal Deformation stay off).
// The custom FoilLab water is not touched and stays the default.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    public static class FoilLabHdrpWaterGraph
    {
        public const string Folder = "Assets/FoilLab/Shaders/HdrpWater";
        public const string GraphPath = Folder + "/FoilLabSeaWater.shadergraph";
        public const string HlslPath = Folder + "/FoilLabSeaWaterSG.hlsl";
        public const string MaterialPath = "Assets/FoilLab/Resources/" + HdrpOceanSwitch.MaterialResource + ".mat";
        const string HdrpPackage = "Packages/com.unity.render-pipelines.high-definition";
        const string AutoFailedKey = "FoilLab.HdrpWaterGraph.AutoFailed";

        [MenuItem("FoilLab/HDRP/HDRP Water/Build")]
        public static void BuildMenu()
        {
            if (Build(out var msg)) EditorUtility.DisplayDialog("HDRP Water", msg + "\n\nPress F12 in Play mode to switch the ocean.", "OK");
            else EditorUtility.DisplayDialog("HDRP Water", "Not built: " + msg + "\n\nThe FoilLab water is unchanged.", "OK");
        }

        [MenuItem("FoilLab/HDRP/HDRP Water/Select Material")]
        static void SelectMaterial() { Selection.activeObject = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath); }

        [InitializeOnLoadMethod]
        static void AutoBuild()
        {
            EditorApplication.delayCall += () =>
            {
                if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (UpToDate() || SessionState.GetBool(AutoFailedKey, false)) return;
                if (!Build(out var msg)) { SessionState.SetBool(AutoFailedKey, true); Debug.LogWarning("[FoilLab] HDRP Water not built: " + msg + " (FoilLab > HDRP > HDRP Water > Build to retry)"); }
            };
        }

        static bool UpToDate()
        {
            if (!File.Exists(GraphPath) || AssetDatabase.LoadAssetAtPath<Material>(MaterialPath) == null) return false;
            if (!FoilLabShaderGraphPatch.IsCurrent(File.ReadAllText(GraphPath))) return false;
            var hd = GraphicsSettings.defaultRenderPipeline as HDRenderPipelineAsset;
            return hd == null || hd.currentPlatformRenderPipelineSettings.supportWater;
        }

        public static bool Build(out string message)
        {
            try
            {
                string hlslGuid = AssetDatabase.AssetPathToGUID(HlslPath);
                if (string.IsNullOrEmpty(hlslGuid)) { message = HlslPath + " is missing"; return false; }
                string src = FindHdrpWaterGraph();
                if (src == null) { message = "HDRP's Water.shadergraph was not found in " + HdrpPackage; return false; }
                string text = File.ReadAllText(Path.GetFullPath(src));
                string patched = FoilLabShaderGraphPatch.Patch(text, hlslGuid, out var report);
                File.WriteAllText(GraphPath, patched);
                AssetDatabase.ImportAsset(GraphPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(GraphPath);
                if (shader == null) { message = "the patched graph did not import as a shader (see the Console)"; return false; }
                string errors = ShaderErrors(shader);

                var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
                if (mat == null) { mat = new Material(shader) { name = HdrpOceanSwitch.MaterialResource }; AssetDatabase.CreateAsset(mat, MaterialPath); }
                else mat.shader = shader;
                ValidateHdrpMaterial(mat);
                EditorUtility.SetDirty(mat);

                bool waterWasOff = EnableHdrpWater();
                AssetDatabase.SaveAssets();
                message = "copied " + src + " -> " + GraphPath + "; " + report + "; material " + MaterialPath
                    + (waterWasOff ? "; turned Water on in the HDRP asset" : "")
                    + (errors != null ? "\nSHADER ERRORS (the F12 switch will refuse until fixed):\n" + errors : "");
                if (errors != null) Debug.LogError("[FoilLab] HDRP Water built with shader errors: " + message, shader);
                else Debug.Log("[FoilLab] HDRP Water built: " + message, mat);
                SessionState.SetBool(AutoFailedKey, false);
                return errors == null;
            }
            catch (Exception e)
            {
                message = e.Message;
                Debug.LogException(e);
                return false;
            }
        }

        /// <summary>The default Water.shadergraph shipped in the HDRP package (HDRP makes new water graphs from it).</summary>
        static string FindHdrpWaterGraph()
        {
            string best = null;
            foreach (var guid in AssetDatabase.FindAssets("Water t:Shader", new[] { HdrpPackage }))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (!p.EndsWith("/Water.shadergraph", StringComparison.Ordinal)) continue;
                if (best == null || p.Contains("/Runtime/")) best = p;
            }
            return best;
        }

        static string ShaderErrors(Shader shader)
        {
            if (!ShaderUtil.ShaderHasError(shader)) return null;
            var sb = new System.Text.StringBuilder();
            foreach (var m in ShaderUtil.GetShaderMessages(shader))
                if (m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                    sb.Append("  ").Append(m.message).Append(" (").Append(m.file).Append(':').Append(m.line).Append(")\n");
            return sb.Length > 0 ? sb.ToString() : "  (errors: open " + GraphPath + " in the Inspector)";
        }

        /// <summary>HDRP's own material set-up for a Shader Graph material (keywords and passes), called by reflection so this file
        /// needs no reference to the HDRP editor assembly.</summary>
        static void ValidateHdrpMaterial(Material mat)
        {
            var t = Type.GetType("UnityEditor.Rendering.HighDefinition.HDMaterial, Unity.RenderPipelines.HighDefinition.Editor");
            var m = t?.GetMethod("ValidateMaterial", new[] { typeof(Material) });
            if (m == null) return;
            try { m.Invoke(null, new object[] { mat }); }
            catch (Exception e) { Debug.LogWarning("[FoilLab] HDMaterial.ValidateMaterial: " + e.Message); }
        }

        /// <summary>Water support on in the default HDRP asset. True if it was off.</summary>
        static bool EnableHdrpWater()
        {
            var hd = GraphicsSettings.defaultRenderPipeline as HDRenderPipelineAsset;
            if (hd == null) return false;
            var so = new SerializedObject(hd);
            var p = so.FindProperty("m_RenderPipelineSettings.supportWater");
            if (p == null || p.boolValue) return false;
            p.boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hd);
            return true;
        }
    }
}
