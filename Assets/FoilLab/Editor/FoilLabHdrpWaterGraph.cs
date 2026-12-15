// FoilLabHdrpWaterGraph.cs: keeps the HDRP Water material that HdrpOceanSwitch (F12) draws the ocean with, so nobody wires
// Shader Graph by hand. It runs by itself after a script reload when the graph or the material is missing or out of date;
// FoilLab > HDRP > HDRP Water > Build forces a fresh copy (after an HDRP upgrade). Docs/HDRP_WATER_TOGGLE.md.
//   1. Resources/FoilLabSeaWater.shadergraph is HDRP 17.3's default Water.shadergraph rewired to FoilLabSeaWaterSG.hlsl
//      (FoilLabShaderGraphPatch): our waves, wake and bow ridge in place of HDRP's simulation. It ships in the repo; if it is
//      missing or from an older patch, it is made again from the Water.shadergraph in the HDRP package.
//   2. Makes Resources/FoilLabHdrpOcean.mat from it (HdrpOceanSwitch loads it by name, or makes one from the graph if missing).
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
        public const string GraphPath = "Assets/FoilLab/Resources/" + HdrpOceanSwitch.ShaderResource + ".shadergraph";
        public const string HlslPath = Folder + "/FoilLabSeaWaterSG.hlsl";
        public const string MaterialPath = "Assets/FoilLab/Resources/" + HdrpOceanSwitch.MaterialResource + ".mat";
        const string HdrpPackage = "Packages/com.unity.render-pipelines.high-definition";
        // keyed by patch version, so a fixed patch retries in an editor session where an older one failed
        static readonly string AutoFailedKey = "FoilLab.HdrpWaterGraph.AutoFailed." + FoilLabShaderGraphPatch.Version;

        [MenuItem("FoilLab/HDRP/HDRP Water/Build")]
        public static void BuildMenu()
        {
            if (Build(true, out var msg)) EditorUtility.DisplayDialog("HDRP Water", msg + "\n\nPress F12 in Play mode to switch the ocean.", "OK");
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
                if (!Build(false, out var msg)) { SessionState.SetBool(AutoFailedKey, true); Debug.LogWarning("[FoilLab] HDRP Water not built: " + msg + " (FoilLab > HDRP > HDRP Water > Build to retry)"); }
            };
        }

        static bool UpToDate()
        {
            if (!File.Exists(GraphPath) || AssetDatabase.LoadAssetAtPath<Material>(MaterialPath) == null) return false;
            if (!FoilLabShaderGraphPatch.IsCurrent(File.ReadAllText(GraphPath))) return false;
            var hd = GraphicsSettings.defaultRenderPipeline as HDRenderPipelineAsset;
            return hd == null || hd.currentPlatformRenderPipelineSettings.supportWater;
        }

        /// <summary>freshGraph: copy HDRP's Water.shadergraph again even if the shipped graph is current (the menu does).</summary>
        public static bool Build(bool freshGraph, out string message)
        {
            try
            {
                string report = "graph already current";
                string src = null;
                if (freshGraph || !File.Exists(GraphPath) || !FoilLabShaderGraphPatch.IsCurrent(File.ReadAllText(GraphPath)))
                {
                    string hlslGuid = AssetDatabase.AssetPathToGUID(HlslPath);
                    if (string.IsNullOrEmpty(hlslGuid)) { message = HlslPath + " is missing"; return false; }
                    src = FindHdrpWaterGraph();
                    if (src == null) { message = "HDRP's Water.shadergraph was not found in " + HdrpPackage; return false; }
                    string text = File.ReadAllText(PhysicalPath(src));
                    string patched = FoilLabShaderGraphPatch.Patch(text, hlslGuid, out report);
                    if (!File.Exists(GraphPath) || File.ReadAllText(GraphPath).Replace("\r\n", "\n") != patched)
                        File.WriteAllText(GraphPath, patched);
                    AssetDatabase.ImportAsset(GraphPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                }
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
                message = (src != null ? "copied " + src + " -> " : "") + GraphPath + "; " + report + "; material " + MaterialPath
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

        /// <summary>Disk path of a package asset (packages live in Library/PackageCache, not under Packages/).</summary>
        static string PhysicalPath(string assetPath)
        {
            var pi = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(assetPath);
            if (pi != null && !string.IsNullOrEmpty(pi.resolvedPath) && assetPath.StartsWith(pi.assetPath, StringComparison.Ordinal))
                return Path.Combine(pi.resolvedPath, assetPath.Substring(pi.assetPath.Length).TrimStart('/'));
            return Path.GetFullPath(assetPath);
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

        /// <summary>HDRP's own material set-up (keywords and passes). For a Water graph HDRP 17.3 has nothing to set, so this
        /// is a no-op today; it is kept for later HDRP versions.</summary>
        static void ValidateHdrpMaterial(Material mat)
        {
            try { HDMaterial.ValidateMaterial(mat); }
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
