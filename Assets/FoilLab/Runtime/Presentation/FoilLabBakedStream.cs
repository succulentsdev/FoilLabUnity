using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    /// <summary>
    /// Streams baked terrain and fantasy map files from StreamingAssets/baked/ on demand
    /// (used in WebGL builds where FoilLabWebGLStreamBuild strips TextAsset bakes from the initial bundle).
    /// </summary>
    public static class FoilLabBakedStream
    {
        static readonly Dictionary<string, byte[]> Cache = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Task<byte[]>> InFlight = new Dictionary<string, Task<byte[]>>(StringComparer.OrdinalIgnoreCase);

        public static string Url(string relPath)
        {
            string baseUrl = Application.streamingAssetsPath.Replace('\\', '/').TrimEnd('/');
            string rel = relPath.Replace('\\', '/').TrimStart('/');
            return $"{baseUrl}/baked/{rel}";
        }

        static string LocalPath(string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return null;
            string rel = relPath.Replace('\\', '/').TrimStart('/');
            string p = Path.Combine(Application.streamingAssetsPath, "baked", rel.Replace('/', Path.DirectorySeparatorChar));
#if UNITY_EDITOR
            if (!File.Exists(p))
            {
                string ed = Path.Combine(Application.dataPath, "FoilLab", "Data", "Baked", rel.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(ed)) return ed;
            }
#endif
            return p;
        }

        public static byte[] LoadSync(string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return null;
            if (Cache.TryGetValue(relPath, out var cached) && cached != null) return cached;
#if !UNITY_WEBGL || UNITY_EDITOR
            string local = LocalPath(relPath);
            if (!string.IsNullOrEmpty(local) && File.Exists(local))
            {
                var bytes = File.ReadAllBytes(local);
                Cache[relPath] = bytes;
                return bytes;
            }
#endif
            return null;
        }

        public static void ClearCache() => Cache.Clear();

        /// <summary>Drops one cached file (a loader that parsed it and keeps only the result). A later LoadSync reads it from disk again.</summary>
        public static void Release(string relPath) { if (!string.IsNullOrEmpty(relPath)) Cache.Remove(relPath); }

        public static void UnloadExcept(ICollection<string> keepPaths)
        {
            if (Cache.Count == 0) return;
            if (keepPaths == null || keepPaths.Count == 0) { Cache.Clear(); return; }
            var keep = new HashSet<string>(keepPaths, StringComparer.OrdinalIgnoreCase);
            var drop = new List<string>();
            foreach (var k in Cache.Keys) if (!keep.Contains(k)) drop.Add(k);
            foreach (var k in drop) Cache.Remove(k);
        }

        public static bool TryGet(string relPath, out byte[] data)
        {
            if (string.IsNullOrEmpty(relPath)) { data = null; return false; }
            if (Cache.TryGetValue(relPath, out data) && data != null) return true;
#if !UNITY_WEBGL || UNITY_EDITOR
            data = LoadSync(relPath);
            return data != null;
#else
            return false;
#endif
        }

        public static string TryGetText(string relPath)
        {
            return TryGet(relPath, out var data) ? Encoding.UTF8.GetString(data) : null;
        }

        public static Task<byte[]> LoadAsync(string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return Task.FromResult<byte[]>(null);
            if (Cache.TryGetValue(relPath, out var cached) && cached != null) return Task.FromResult(cached);
            if (InFlight.TryGetValue(relPath, out var pending)) return pending;

#if !UNITY_WEBGL || UNITY_EDITOR
            string local = LocalPath(relPath);
            if (!string.IsNullOrEmpty(local) && File.Exists(local))
            {
                var task = ReadLocalAsync(relPath, local);
                InFlight[relPath] = task;
                return task;
            }
#endif

            var tcs = new TaskCompletionSource<byte[]>();
            InFlight[relPath] = tcs.Task;

            string url = Url(relPath);
            if (!url.Contains("://")) url = new Uri(url).AbsoluteUri;

            var req = UnityWebRequest.Get(url);
            var op = req.SendWebRequest();
            op.completed += _ =>
            {
                byte[] result = null;
                try
                {
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        result = req.downloadHandler.data;
                        if (result != null) Cache[relPath] = result;
                    }
                    else
                    {
                        Debug.LogWarning($"FoilLabBakedStream: failed to load '{relPath}' ({url}): {req.error}");
                    }
                }
                finally
                {
                    req.Dispose();
                    InFlight.Remove(relPath);
                    tcs.TrySetResult(result);
                }
            };

            return tcs.Task;
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        static async Task<byte[]> ReadLocalAsync(string relPath, string localPath)
        {
            try
            {
                var bytes = await Task.Run(() => File.ReadAllBytes(localPath));
                if (bytes != null) Cache[relPath] = bytes;
                return bytes;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"FoilLabBakedStream: failed to read '{relPath}' ({localPath}): {ex.Message}");
                return null;
            }
            finally
            {
                InFlight.Remove(relPath);
            }
        }
#endif

        public static async Task LoadAllAsync(IEnumerable<string> relPaths)
        {
            if (relPaths == null) return;
            var tasks = new List<Task>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in relPaths)
            {
                if (string.IsNullOrEmpty(p) || !seen.Add(p) || Cache.ContainsKey(p)) continue;
                tasks.Add(LoadAsync(p));
            }
            if (tasks.Count > 0) await Task.WhenAll(tasks);
        }

        public static List<string> CollectVenuePaths(string lakeId, string mapId)
        {
            var paths = new List<string>();
            if (!string.IsNullOrEmpty(mapId))
            {
                string targetMap = mapId == FantasyVoyage.Id ? FantasyVoyage.IdOf(0) : mapId;
                foreach (var fv in UnityEngine.Object.FindObjectsByType<FantasyMapView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    fv.CollectStreamPaths(targetMap, paths);
            }
            else
            {
                string targetLake = string.IsNullOrEmpty(lakeId) ? "cda" : lakeId;
                foreach (var tv in UnityEngine.Object.FindObjectsByType<TerrainView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    tv.CollectStreamPaths(targetLake, paths);
                foreach (var ev in UnityEngine.Object.FindObjectsByType<EnvironmentView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    ev.CollectStreamPaths(targetLake, paths);
            }
            return paths;
        }

        public static void LoadSceneWithVenue(int sceneBuildIndex, string lakeId, string mapId)
        {
            var all = CollectVenuePaths(lakeId, mapId);
            UnloadExcept(all);
            var uncached = new List<string>();
            foreach (var p in all)
            {
                if (!string.IsNullOrEmpty(p) && !Cache.ContainsKey(p) && !uncached.Contains(p))
                {
#if !UNITY_WEBGL || UNITY_EDITOR
                    string local = LocalPath(p);
                    if (!string.IsNullOrEmpty(local) && File.Exists(local)) continue;
#endif
                    uncached.Add(p);
                }
            }
            if (uncached.Count == 0)
            {
                SceneManager.LoadScene(sceneBuildIndex);
                return;
            }

            var go = new GameObject("FoilLabStreamOverlay");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<StreamOverlay>().Begin(sceneBuildIndex, uncached);
        }

        sealed class StreamOverlay : MonoBehaviour
        {
            GUIStyle _boxStyle, _labelStyle;

            public async void Begin(int sceneBuildIndex, List<string> paths)
            {
                try
                {
                    await LoadAllAsync(paths);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("FoilLabBakedStream: venue preload failed: " + ex.Message);
                }
                Destroy(gameObject);
                SceneManager.LoadScene(sceneBuildIndex);
            }

            void OnGUI()
            {
                if (_boxStyle == null)
                {
                    var bg = new Texture2D(1, 1);
                    bg.SetPixel(0, 0, new Color(0.03f, 0.08f, 0.14f, 0.92f));
                    bg.Apply();
                    _boxStyle = new GUIStyle(GUI.skin.box) { normal = { background = bg } };
                    _labelStyle = new GUIStyle(GUI.skin.label)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        fontSize = 18,
                        fontStyle = FontStyle.Bold,
                        normal = { textColor = new Color(0.92f, 0.96f, 1f) },
                    };
                }
                float w = 280f, h = 64f;
                var rect = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
                GUI.Box(rect, GUIContent.none, _boxStyle);
                GUI.Label(rect, "Loading venue...", _labelStyle);
            }
        }
    }
}
