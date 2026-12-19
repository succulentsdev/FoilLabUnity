// SanDiegoAssets.cs — Blender-modelled San Diego landmarks (ArtSource/blend/sandiego-waterfront/ -> StreamingAssets/landmarks/sandiego-assets/).
// Each <id>.glb is one landmark modelled in Blender in real metres: X east, Y north, Z up, origin at the manifest's lat / lon, Z = 0 the bay's
// water line (the DEM datum), so ground and seawall heights come from the DEM in Blender, not from here. <id>.json next to it:
//   {"version":1, "lat":32.7087, "lon":-117.1701, "replaces":["Seaport Village", ...]}
// The holder is placed like the USS Midway glb (VenueProps.MidwayPose): at the anchor's web point, uniform world scale S, turned so Blender east /
// north land on web east / north. glTF export (Y up) + glTFast map Blender (x, y, z) to Unity local (-x, z, -y); the yaw below takes that local
// frame onto web east / north (web frame: Unity z = -web z).
// Every hero named in "replaces" stops drawing but keeps its keep-out (VenueProps filters VenueHeroes.Build, keep-outs come from the full list), so
// the OSM buildings, detail meshes and waterfront props under it stay cleared. Absent folder: the hero bake draws as before. Disabled = true for an A/B.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public static class SanDiegoAssets
    {
        public const string Folder = "landmarks/sandiego-assets";
        public static bool Disabled;
        const float Cut = 0.0012f;
        const float S = (float)TerrainQueries.S;

        [Serializable] sealed class Manifest { public int version; public double lat, lon; public string[] replaces; }

        static bool _tried;
        static readonly List<(string glb, Manifest m)> _assets = new List<(string, Manifest)>();
        static readonly HashSet<string> _replaced = new HashSet<string>();
        public static int Loaded;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset() { _tried = false; _assets.Clear(); _replaced.Clear(); Loaded = 0; }

        static void Load()
        {
            if (_tried) return; _tried = true;
            string dir = Path.Combine(Application.streamingAssetsPath, Folder); if (Disabled || !Directory.Exists(dir)) return;
            foreach (var g in Directory.GetFiles(dir, "*.glb"))
            {
                string j = Path.ChangeExtension(g, ".json"); if (!File.Exists(j)) { Debug.LogWarning("SanDiegoAssets: no manifest for " + g); continue; }
                try
                {
                    var m = JsonUtility.FromJson<Manifest>(File.ReadAllText(j)); if (m == null || m.version != 1) continue;
                    _assets.Add((g, m)); if (m.replaces != null) foreach (var n in m.replaces) _replaced.Add(n);
                }
                catch (Exception ex) { Debug.LogWarning("SanDiegoAssets: " + j + ": " + ex.Message); }
            }
        }

        /// <summary>True when a Blender asset replaces this hero (VenueProps skips drawing it, keeps its keep-out).</summary>
        public static bool Replaces(string heroName) { Load(); return heroName != null && _replaced.Contains(heroName); }

        /// <summary>Loads every landmark glb under parent (async; the hero bake stays up meanwhile, minus the replaced heroes).</summary>
        public static async void Start(Transform parent, GeoFrame g)
        {
            Load(); if (parent == null || _assets.Count == 0) return;
            if (GlbBoatView.Loader == null) { Debug.Log("SanDiegoAssets: glTFast is not installed"); return; }
            double b = g.BearingDeg * Math.PI / 180;
            float yaw = Mathf.Atan2(-(float)Math.Cos(b), -(float)Math.Sin(b)) * Mathf.Rad2Deg;   // local (-E, z, -N) -> Unity world (S(E sinB + N cosB), y, S(N sinB - E cosB))
            foreach (var (path, m) in _assets)
            {
                string id = Path.GetFileNameWithoutExtension(path);
                var holder = new GameObject("sd asset " + id); holder.transform.SetParent(parent, false); holder.SetActive(false);
                var w = g.ToWeb(m.lat, m.lon);
                holder.transform.localPosition = new Vector3(w.x, 0f, -w.y); holder.transform.localRotation = Quaternion.Euler(0f, yaw, 0f); holder.transform.localScale = Vector3.one * S;
                try { if (!await GlbBoatView.Loader(path, holder.transform)) { Debug.LogWarning("SanDiegoAssets: could not load " + path); UnityEngine.Object.Destroy(holder); continue; } }
                catch (Exception ex) { Debug.LogWarning("SanDiegoAssets: " + id + ": " + ex.Message); if (holder != null) UnityEngine.Object.Destroy(holder); continue; }
                if (holder == null) return;
                var rs = holder.GetComponentsInChildren<Renderer>(true);
                // glTFast leaves its meshes CPU-readable: a second copy of every vertex in RAM (sv_buildings alone 32 MB). Static landmarks: nothing reads them back
                foreach (var mf in holder.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null && mf.sharedMesh.isReadable) mf.sharedMesh.UploadMeshData(true);
                foreach (var r in rs) { r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true; }
                if (rs.Length > 0) { var lod = holder.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(Cut, rs) }); lod.RecalculateBounds(); }
                holder.SetActive(true); Loaded++;
                Debug.Log($"SanDiegoAssets: {id} in ({rs.Length} renderers) at web ({w.x:F1}, {w.y:F1}), replaces {(m.replaces == null ? 0 : m.replaces.Length)} hero(es)");
            }
        }
    }
}
