// MenuFiles.cs — reads StreamingAssets/menu files (the menu's photos, world charts and height maps) the same way on every
// platform. Desktop and the editor read the file at once; a WebGL player has no file system, so it fetches the file over HTTP
// (UnityWebRequest) and calls back when the bytes arrive. Callers always go through Fetch, so the same code runs on both.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace SailingSim.UI
{
    public static class MenuFiles
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        static readonly Dictionary<string, byte[]> Cache = new Dictionary<string, byte[]>();
        static readonly Dictionary<string, List<Action<byte[]>>> Waiting = new Dictionary<string, List<Action<byte[]>>>();
        static Runner _runner;

        sealed class Runner : MonoBehaviour { }

        static string Url(string rel) => Application.streamingAssetsPath.TrimEnd('/') + "/menu/" + rel.Replace('\\', '/');

        static IEnumerator Get(string rel)
        {
            using (var rq = UnityWebRequest.Get(Url(rel)))
            {
                yield return rq.SendWebRequest();
                byte[] data = rq.result == UnityWebRequest.Result.Success ? rq.downloadHandler.data : null;
                if (data == null) Debug.LogWarning("MenuFiles: could not fetch " + rel + " (" + rq.error + ")");
                Cache[rel] = data;
                var list = Waiting[rel]; Waiting.Remove(rel);
                foreach (var cb in list) { try { cb(data); } catch (Exception e) { Debug.LogException(e); } }
            }
        }

        /// <summary>Read menu/<paramref name="rel"/>; <paramref name="done"/> gets the bytes, or null if the file is missing.</summary>
        public static void Fetch(string rel, Action<byte[]> done)
        {
            if (Cache.TryGetValue(rel, out var hit)) { done(hit); return; }
            if (Waiting.TryGetValue(rel, out var list)) { list.Add(done); return; }
            Waiting[rel] = new List<Action<byte[]>> { done };
            if (_runner == null)
            {
                var go = new GameObject("FoilLab MenuFiles") { hideFlags = HideFlags.HideAndDontSave };
                UnityEngine.Object.DontDestroyOnLoad(go);
                _runner = go.AddComponent<Runner>();
            }
            _runner.StartCoroutine(Get(rel));
        }

        /// <summary>Whether the file may exist (a player cannot ask the server without fetching it).</summary>
        public static bool Exists(string rel) => !Cache.TryGetValue(rel, out var hit) || hit != null;
#else
        static string Path_(string rel) => Path.Combine(Application.streamingAssetsPath, "menu", rel);

        public static void Fetch(string rel, Action<byte[]> done)
        {
            string p = Path_(rel);
            done(File.Exists(p) ? File.ReadAllBytes(p) : null);
        }

        public static bool Exists(string rel) => File.Exists(Path_(rel));
#endif
    }
}
