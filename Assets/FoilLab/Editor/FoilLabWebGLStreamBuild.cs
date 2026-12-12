using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    /// <summary>
    /// On WebGL builds, strips heavy Data/Baked TextAssets from the scene so they are excluded from
    /// the initial .data bundle, records their relative paths for runtime streaming, and copies them
    /// into Builds/WebGL/StreamingAssets/baked/ after the build completes.
    /// Desktop and Editor builds are untouched.
    /// </summary>
    public sealed class FoilLabWebGLStreamBuild : IPreprocessBuildWithReport, IProcessSceneWithReport, IPostprocessBuildWithReport
    {
        const string BakedPrefix = "Assets/FoilLab/Data/Baked/";
        static readonly HashSet<string> ExportedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        static readonly (string assetProp, string pathProp)[] LakeFields =
        {
            ("bake", "bakePath"),
            ("demNear", "demNearPath"),
            ("demMid", "demMidPath"),
            ("demFar", "demFarPath"),
            ("ground", "groundPath"),
            ("landmarks", "landmarksPath"),
        };

        static readonly (string assetProp, string pathProp)[] MapFields =
        {
            ("bake", "bakePath"),
            ("meta", "metaPath"),
            ("anim", "animPath"),
            ("wind", "windPath"),
            ("look", "lookPath"),
        };

        public int callbackOrder => 0;

        // Scene processing can run in a different process/domain than the post-build step, so the queued paths go through a file too.
        static string ListFile => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "FoilLabStreamPaths.txt"));
        static void Queue(string rel)
        {
            ExportedPaths.Add(rel);
            try { Directory.CreateDirectory(Path.GetDirectoryName(ListFile)); File.AppendAllText(ListFile, rel + "\n"); } catch (Exception) { }
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report != null && report.summary.platform == BuildTarget.WebGL)
            {
                ExportedPaths.Clear();
                try { if (File.Exists(ListFile)) File.Delete(ListFile); } catch (Exception) { }
            }
        }

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.WebGL) return;

            int stripped = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var tv in root.GetComponentsInChildren<TerrainView>(true))
                    stripped += StripTerrainView(tv);
                foreach (var ev in root.GetComponentsInChildren<EnvironmentView>(true))
                    stripped += StripEnvironmentView(ev);
                foreach (var fv in root.GetComponentsInChildren<FantasyMapView>(true))
                    stripped += StripFantasyMapView(fv);
            }
            Debug.Log($"FoilLabWebGLStreamBuild: stripped {stripped} baked asset references from scene '{scene.name}' ({ExportedPaths.Count} unique files queued for StreamingAssets/baked).");
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.WebGL) return;
            try { if (File.Exists(ListFile)) foreach (var l in File.ReadAllLines(ListFile)) if (l.Length > 0) ExportedPaths.Add(l.Trim()); } catch (Exception) { }
            if (ExportedPaths.Count == 0) { Debug.LogWarning("FoilLabWebGLStreamBuild: nothing queued for StreamingAssets/baked."); return; }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string dstRoot = Path.Combine(report.summary.outputPath, "StreamingAssets", "baked");
            long totalBytes = 0;
            int copied = 0;

            foreach (var rel in ExportedPaths)
            {
                string src = Path.Combine(projectRoot, (BakedPrefix + rel).Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(src))
                {
                    Debug.LogWarning("FoilLabWebGLStreamBuild: missing baked source file " + src);
                    continue;
                }
                string dst = Path.Combine(dstRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(src, dst, true);
                totalBytes += new FileInfo(dst).Length;
                copied++;
            }

            Debug.Log($"FoilLabWebGLStreamBuild: exported {copied} baked files ({totalBytes / (1024f * 1024f):F2} MB) to {dstRoot}");
        }

        static int StripTerrainView(TerrainView tv)
        {
            var so = new SerializedObject(tv);
            int count = 0;
            if (StripProp(so.FindProperty("bake"), so.FindProperty("bakePath"))) count++;
            count += StripArray(so.FindProperty("lakes"), LakeFields);
            if (count > 0) so.ApplyModifiedPropertiesWithoutUndo();
            return count;
        }

        static int StripEnvironmentView(EnvironmentView ev)
        {
            var so = new SerializedObject(ev);
            int count = 0;
            if (StripProp(so.FindProperty("terrainGround"), so.FindProperty("terrainGroundPath"))) count++;
            count += StripArray(so.FindProperty("lakes"), LakeFields);
            if (count > 0) so.ApplyModifiedPropertiesWithoutUndo();
            return count;
        }

        static int StripFantasyMapView(FantasyMapView fv)
        {
            var so = new SerializedObject(fv);
            int count = StripArray(so.FindProperty("maps"), MapFields);
            if (count > 0) so.ApplyModifiedPropertiesWithoutUndo();
            return count;
        }

        static int StripArray(SerializedProperty arr, (string assetProp, string pathProp)[] fields)
        {
            if (arr == null || !arr.isArray) return 0;
            int count = 0;
            for (int i = 0; i < arr.arraySize; i++)
            {
                var el = arr.GetArrayElementAtIndex(i);
                foreach (var (assetProp, pathProp) in fields)
                {
                    if (StripProp(el.FindPropertyRelative(assetProp), el.FindPropertyRelative(pathProp)))
                        count++;
                }
            }
            return count;
        }

        static bool StripProp(SerializedProperty assetProp, SerializedProperty pathProp)
        {
            if (assetProp == null || pathProp == null) return false;
            var obj = assetProp.objectReferenceValue;
            if (obj == null) return false;
            string assetPath = AssetDatabase.GetAssetPath(obj);
            if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith(BakedPrefix, StringComparison.OrdinalIgnoreCase))
                return false;

            string rel = assetPath.Substring(BakedPrefix.Length).Replace('\\', '/');
            pathProp.stringValue = rel;
            assetProp.objectReferenceValue = null;
            Queue(rel);
            return true;
        }
    }
}
