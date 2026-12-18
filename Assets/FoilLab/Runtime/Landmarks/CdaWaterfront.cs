// CdaWaterfront.cs — modelled Coeur d'Alene waterfront dressing (ArtSource/blend/cda-waterfront/ -> StreamingAssets/landmarks/cda-waterfront/):
// loads EVERY *.glb in that folder (vertices already in Unity world coordinates, loaded at the origin, same convention as cda-astra) through glTFast,
// in 200 m LOD cells like CdaAstra.LoadGroup, and reads the matching <name>.json footprint manifests (same schema as cda-astra.json: version 1, hulls
// with name / kind / hull in the web frame). Hull kind "building" / "dock" drop the OSM buildings / piers underneath (ApplyToCity); every hull stamps its
// ground in the occupancy mask. Several authors drop glb + json pairs in the folder; nothing else needs registering.
// Absent folder (a clean clone) leaves the OSM waterfront + Astra set as before. Set CdaWaterfront.Disabled = true for an A/B.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public static class CdaWaterfront
    {
        public const string Folder = "landmarks/cda-waterfront";
        public static bool Disabled;
        const float LodCell = 200f, Cut = 0.0012f;

        [Serializable] public sealed class Hull { public string name, kind; public float[] hull; public float z0, z1; }
        [Serializable] public sealed class Manifest { public int version; public Hull[] hulls; }

        public static int Files, Nodes, BuildingsReplaced, PiersReplaced;

        static bool _tried;
        static readonly List<(Vector2[] poly, Rect bb, string kind)> _polys = new List<(Vector2[], Rect, string)>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset() { _tried = false; _polys.Clear(); Files = Nodes = BuildingsReplaced = PiersReplaced = 0; }

        static string Dir => System.IO.Path.Combine(Application.streamingAssetsPath, Folder);
        static string[] Glbs() => Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*.glb") : new string[0];

        /// <summary>Reads every manifest once; true when the folder holds any glb.</summary>
        static bool Load()
        {
            if (!_tried)
            {
                _tried = true;
                foreach (var g in Glbs())
                {
                    Files++;
                    string j = System.IO.Path.ChangeExtension(g, ".json"); if (!File.Exists(j)) continue;
                    try
                    {
                        var m = JsonUtility.FromJson<Manifest>(File.ReadAllText(j));
                        if (m == null || m.version != 1 || m.hulls == null) continue;
                        foreach (var h in m.hulls)
                        {
                            if (h.hull == null || h.hull.Length < 6) continue;
                            var poly = new Vector2[h.hull.Length / 2];
                            for (int i = 0; i < poly.Length; i++) poly[i] = new Vector2(h.hull[i * 2], h.hull[i * 2 + 1]);
                            _polys.Add((poly, CdaCity.BoundsOf(poly), h.kind));
                        }
                    }
                    catch (Exception ex) { Debug.LogWarning("CdaWaterfront: " + j + ": " + ex.Message); }
                }
            }
            return Files > 0;
        }

        public static bool Enabled => !Disabled && Load();

        static bool InHull(Vector2 p, float pad, bool buildings, bool docks)
        {
            foreach (var (poly, bb, kind) in _polys)
            {
                if (!(kind == "building" && buildings) && !(kind == "dock" && docks)) continue;
                if (p.x < bb.xMin - pad || p.x > bb.xMax + pad || p.y < bb.yMin - pad || p.y > bb.yMax + pad) continue;
                if (CdaCity.Inside(p, poly) || CdaCity.EdgeDist(p, poly) <= pad) return true;
            }
            return false;
        }

        /// <summary>Drops the OSM buildings / piers the modelled structures replace and stamps every footprint occupied. Called by CdaCity.Load.</summary>
        public static void ApplyToCity(CdaCity city)
        {
            if (city == null || !Enabled || _polys.Count == 0) return;
            BuildingsReplaced = city.Buildings.RemoveAll(b =>
            {
                if (InHull(b.Centre, 1f, true, true)) return true;
                int inside = 0; foreach (var v in b.Foot) if (InHull(v, 0.5f, true, true)) inside++;
                return inside * 5 >= b.Foot.Length * 3;
            });
            PiersReplaced = city.Piers.RemoveAll(p =>
            {
                int inside = 0; foreach (var v in p.Pts) if (InHull(v, 3f, false, true)) inside++;
                return inside * 5 >= p.Pts.Length * 3;
            });
            city.RebuildMask();
            foreach (var (poly, bb, kind) in _polys) city.StampPoly(poly, 1f);
            Debug.Log($"CdaWaterfront: {BuildingsReplaced} OSM buildings and {PiersReplaced} piers replaced by {_polys.Count} modelled footprints from {Files} glb(s)");
        }

        /// <summary>Loads every glb in the folder under parent (async; the rest of the waterfront stays up meanwhile).</summary>
        public static async void Start(Transform parent)
        {
            if (parent == null || !Enabled) return;
            if (GlbBoatView.Loader == null) { Debug.Log("CdaWaterfront: glTFast is not installed"); return; }
            try
            {
                foreach (var g in Glbs())
                {
                    var t = await LoadGroup(parent, g, "waterfront " + System.IO.Path.GetFileNameWithoutExtension(g));
                    if (t != null) Nodes += t.childCount;
                }
                Debug.Log($"CdaWaterfront: {Files} glb(s), {Nodes} LOD cells");
            }
            catch (Exception ex) { Debug.LogWarning("CdaWaterfront: " + ex); }
        }

        static async Task<Transform> LoadGroup(Transform parent, string path, string name)
        {
            var holder = new GameObject(name).transform; holder.SetParent(parent, false); holder.gameObject.SetActive(false);   // nothing draws until it is all in
            if (!await GlbBoatView.Loader(path, holder)) { Debug.LogWarning("CdaWaterfront: could not load " + path); if (holder != null) UnityEngine.Object.Destroy(holder.gameObject); return null; }
            if (parent == null || holder == null) return null;
            holder.gameObject.SetActive(true);
            var cells = new Dictionary<(int, int), (Transform t, List<Renderer> rs)>();
            var kids = new List<Transform>(); foreach (Transform t in holder) kids.Add(t);
            foreach (var k in kids)
            {
                var rs = k.GetComponentsInChildren<Renderer>(true); if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                var key = (Mathf.FloorToInt(b.center.x / LodCell), Mathf.FloorToInt(b.center.z / LodCell));
                if (!cells.TryGetValue(key, out var cell)) { var go = new GameObject($"{name} {key.Item1},{key.Item2}"); go.transform.SetParent(holder, false); cells[key] = cell = (go.transform, new List<Renderer>()); }
                k.SetParent(cell.t, true);
                foreach (var r in rs) { r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = true; cell.rs.Add(r); }
            }
            foreach (var c in cells.Values)
            {
                var lod = c.t.gameObject.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(Cut, c.rs.ToArray()) }); lod.RecalculateBounds();
            }
            return holder;
        }
    }
}
