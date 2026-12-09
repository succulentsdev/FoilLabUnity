// FoilLabBuild.cs — release player settings and the Windows build, from the menu (FoilLab ▸ Release) or batch mode:
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod FoilLab.FoilLabBuild.BuildWindowsCI -logFile build.log
// Output: Builds/Windows/FoilLab.exe (the folder SteamPipe's depot_build_win64.vdf uploads). -steam adds FOILLAB_STEAM,
// which compiles Runtime/Steam (needs the Steamworks.NET package).
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FoilLab
{
    public static class FoilLabBuild
    {
        public const string Company = "FoilLab", Product = "Foil Lab", Version = "1.0.0";
        const string IconPath = "Assets/FoilLab/Branding/AppIcon.png";
        const string SteamDefine = "FOILLAB_STEAM";
        static readonly NamedBuildTarget Standalone = NamedBuildTarget.Standalone;

        [MenuItem("FoilLab/Release/Apply release player settings")]
        public static void ApplyReleaseSettings()
        {
            PlayerSettings.companyName = Company;
            PlayerSettings.productName = Product;
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.forceSingleInstance = true;
            PlayerSettings.usePlayerLog = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.SetScriptingBackend(Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetManagedStrippingLevel(Standalone, ManagedStrippingLevel.Low);
            PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);       // release logs: no stack per Debug.Log
            PlayerSettings.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon != null) PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            else Debug.LogWarning("FoilLabBuild: no app icon at " + IconPath);
            RefreshShaderRefs();
            AssetDatabase.SaveAssets();
            Debug.Log($"FoilLabBuild: release player settings applied ({Product} {Version}).");
        }

        /// <summary>Point Resources/FoilLabShaderRefs at every shader under Assets/FoilLab, so Shader.Find works in the player.</summary>
        [MenuItem("FoilLab/Release/Refresh shader references")]
        public static void RefreshShaderRefs()
        {
            const string path = "Assets/FoilLab/Resources/FoilLabShaderRefs.asset";
            var refs = AssetDatabase.LoadAssetAtPath<FoilLabShaderRefs>(path);
            if (refs == null) { refs = ScriptableObject.CreateInstance<FoilLabShaderRefs>(); AssetDatabase.CreateAsset(refs, path); }
            refs.shaders = AssetDatabase.FindAssets("t:Shader", new[] { "Assets/FoilLab" })
                .Select(g => AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath(g))).Where(x => x != null).ToArray();
            EditorUtility.SetDirty(refs);
            Debug.Log($"FoilLabBuild: {refs.shaders.Length} shaders referenced for the player.");
        }

        [MenuItem("FoilLab/Release/Build Windows (x64)")]
        public static void BuildWindowsMenu() => BuildWindows(false);

        [MenuItem("FoilLab/Release/Build Windows (x64, Steam)")]
        public static void BuildWindowsSteamMenu() => BuildWindows(true);

        /// <summary>Batch-mode entry: exits non-zero on failure. Pass -steam for the Steamworks build.</summary>
        public static void BuildWindowsCI()
        {
            bool steam = Environment.GetCommandLineArgs().Contains("-steam");
            var ok = BuildWindows(steam);
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static bool BuildWindows(bool steam)
        {
            ApplyReleaseSettings();
            SetDefine(SteamDefine, steam);
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) { Debug.LogError("FoilLabBuild: no scenes in Build Settings"); return false; }
            var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Windows"));
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(dir, "FoilLab.exe"),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            });
            // never ship the debug-symbol folder Unity drops beside the player
            foreach (var d in Directory.Exists(dir) ? Directory.GetDirectories(dir, "*_BurstDebugInformation_DoNotShip") : new string[0]) Directory.Delete(d, true);
            if (steam) SetDefine(SteamDefine, false);
            var s = report.summary;
            Debug.Log($"FoilLabBuild: {s.result} — {s.totalErrors} errors, {s.totalWarnings} warnings, {s.totalSize / (1024 * 1024)} MB, {s.totalTime:mm\\:ss} → {dir}");
            return s.result == BuildResult.Succeeded;
        }

        static void SetDefine(string define, bool on)
        {
            var defs = PlayerSettings.GetScriptingDefineSymbols(Standalone).Split(';').Where(d => d.Length > 0 && d != define).ToList();
            if (on) defs.Add(define);
            PlayerSettings.SetScriptingDefineSymbols(Standalone, string.Join(";", defs));
        }
    }
}
