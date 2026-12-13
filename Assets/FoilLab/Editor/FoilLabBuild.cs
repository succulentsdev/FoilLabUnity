// FoilLabBuild.cs — release player settings and the Windows build, from the menu (FoilLab ▸ Release) or batch mode:
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod FoilLab.FoilLabBuild.BuildWindowsCI -logFile build.log
// Output: Builds/Windows/FoilLab.exe (the folder SteamPipe's depot_build_win64.vdf uploads). -steam adds FOILLAB_STEAM,
// which compiles Runtime/Steam (needs the Steamworks.NET package).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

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

        /// <summary>Point Resources/FoilLabShaderRefs at every shader under Assets/FoilLab (and glTFast runtime shaders), so Shader.Find works in the player.</summary>
        [MenuItem("FoilLab/Release/Refresh shader references")]
        public static void RefreshShaderRefs()
        {
            const string path = "Assets/FoilLab/Resources/FoilLabShaderRefs.asset";
            var refs = AssetDatabase.LoadAssetAtPath<FoilLabShaderRefs>(path);
            if (refs == null) { refs = ScriptableObject.CreateInstance<FoilLabShaderRefs>(); AssetDatabase.CreateAsset(refs, path); }
            var roots = new List<string> { "Assets/FoilLab" };
            if (AssetDatabase.IsValidFolder("Packages/com.unity.cloud.gltfast/Runtime/Shader"))
                roots.Add("Packages/com.unity.cloud.gltfast/Runtime/Shader");
            refs.shaders = AssetDatabase.FindAssets("t:Shader", roots.ToArray())
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !p.Contains("/Built-In/") && !p.Contains("/URP/") && !p.Contains("/Export/"))
                .Select(AssetDatabase.LoadAssetAtPath<Shader>)
                .Concat(new[] { Shader.Find("HDRP/Lit") })
                .Where(x => x != null)
                .Distinct()
                .ToArray();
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

        [MenuItem("FoilLab/Release/Apply WebGL player settings")]
        public static void ApplyWebGLSettings()
        {
            PlayerSettings.companyName = Company;
            PlayerSettings.productName = Product;
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.runInBackground = true;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true;   // GitHub Pages serves static files without Content-Encoding headers
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
            PlayerSettings.WebGL.initialMemorySize = 64;
            PlayerSettings.WebGL.maximumMemorySize = 2048;
            PlayerSettings.WebGL.template = "PROJECT:FoilLab";
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Low);
            ApplyWebGLAudioSettings();
            RefreshShaderRefs();
            AssetDatabase.SaveAssets();
            Debug.Log($"FoilLabBuild: WebGL player settings applied ({Product} {Version}).");
        }

        [MenuItem("FoilLab/Release/Optimize WebGL Audio Imports")]
        public static void ApplyWebGLAudioSettings()
        {
            var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/FoilLab/Audio" });
            int updated = 0;
            foreach (var guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as AudioImporter;
                if (imp == null) continue;

                bool changed = false;
                string file = Path.GetFileName(path);
                if ((string.Equals(file, "parachute.wav", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(file, "cotton_flapping.wav", StringComparison.OrdinalIgnoreCase)) && !imp.forceToMono)
                {
                    imp.forceToMono = true;
                    changed = true;
                }

                var s = imp.defaultSampleSettings;
                AudioClipLoadType targetLoad = string.Equals(file, "parachute.wav", StringComparison.OrdinalIgnoreCase)
                    ? AudioClipLoadType.DecompressOnLoad
                    : AudioClipLoadType.CompressedInMemory;
                if (s.loadType != targetLoad ||
                    s.compressionFormat != AudioCompressionFormat.Vorbis ||
                    Mathf.Abs(s.quality - 0.55f) > 0.01f ||
                    s.sampleRateSetting != AudioSampleRateSetting.PreserveSampleRate)
                {
                    s.loadType = targetLoad;
                    s.compressionFormat = AudioCompressionFormat.Vorbis;
                    s.quality = 0.55f;
                    s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                    imp.defaultSampleSettings = s;
                    changed = true;
                }

                if (changed)
                {
                    imp.SaveAndReimport();
                    updated++;
                }
            }
            Debug.Log($"FoilLabBuild: WebGL audio import overrides checked ({guids.Length} clips, {updated} updated).");
        }

        /// <summary>Batch-mode entry to apply WebGL audio import overrides cleanly.</summary>
        public static void ApplyWebGLAudioSettingsCI()
        {
            ApplyWebGLAudioSettings();
            AssetDatabase.SaveAssets();
            EditorApplication.Exit(0);
        }

        [MenuItem("FoilLab/Release/Build WebGL (GitHub Pages)")]
        public static void BuildWebGLMenu() => BuildWebGL();

        /// <summary>Batch-mode entry: exits non-zero on failure.</summary>
        public static void BuildWebGLCI()
        {
            var ok = BuildWebGL();
            EditorApplication.Exit(ok ? 0 : 1);
        }

        public static bool BuildWebGL()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                Debug.LogError("FoilLabBuild: WebGL Build Support is not installed for this Unity Editor (" + Application.unityVersion + "). Install WebGL Build Support via Unity Hub (Installs > 6000.3.30f1 > Add modules).");
                return false;
            }
            ApplyWebGLSettings();
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) { Debug.LogError("FoilLabBuild: no scenes in Build Settings"); return false; }
            var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "WebGL"));
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = dir,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = BuildOptions.None,
            });
            if (report.summary.result == BuildResult.Succeeded)
            {
                File.WriteAllText(Path.Combine(dir, ".nojekyll"), "");
                var buildDir = Path.Combine(dir, "Build");
                if (Directory.Exists(buildDir))
                {
                    foreach (var f in Directory.GetFiles(buildDir))
                        Debug.Log($"FoilLabBuild: {Path.GetFileName(f)} = {new FileInfo(f).Length / (1024f * 1024f):F2} MB");
                }
            }
            var s = report.summary;
            Debug.Log($"FoilLabBuild: WebGL {s.result} — {s.totalErrors} errors, {s.totalWarnings} warnings, {s.totalSize / (1024 * 1024)} MB, {s.totalTime:mm\\:ss} -> {dir}");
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
