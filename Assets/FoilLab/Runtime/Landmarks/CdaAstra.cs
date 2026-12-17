// CdaAstra.cs — Astra's Coeur d'Alene (Sailborne-CDA.blend, Tools/VenueBake/export_cda_astra.py -> StreamingAssets/landmarks/cda-astra/):
//  - cda-astra-structures.glb / cda-astra-trees.glb: every authored building, dock, slip cover, beach, boardwalk, bridge and the hand-built Quiet Pine /
//    broadleaf trees, vertices already in Unity world coordinates (the glb loads at the origin) through glTFast, in 200 m LOD cells;
//  - cda-astra-protos.glb + cda-astra-scatter.bytes: the blend's lidar tree points (Trees / TreeScatter), drawn GPU-instanced (PropInstancer) as the
//    authored Quiet Pine / hardwood meshes at their lidar heights, a full and a decimated level each, instead of the web bake's trees and CdaProps' pines;
//  - cda-astra.json: footprint hulls (web frame) of every authored structure. CdaCity.Load removes the OSM buildings and piers they replace and stamps
//    their ground into the occupancy mask (no tree or prop under them).
// Absent files (a clean clone) leave the OSM waterfront + web bake as before. Set CdaAstra.Disabled = true for an A/B.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public static class CdaAstra
    {
        public const string Folder = "landmarks/cda-astra";
        public static bool Disabled;
        const float LodCell = 200f, StructureCut = 0.0012f, TreeCut = 0.0015f, NearLod = 250f, FarLod = 6000f;

        [Serializable] public sealed class Hull { public string name, kind; public float[] hull; public float z0, z1; }
        [Serializable] public sealed class Proto { public string id; public float height; public bool deciduous; public int tris; public string source; public int uses; }
        [Serializable] public sealed class Manifest { public int version; public Hull[] hulls; public Proto[] protos; public int scatter, authoredTrees; }

        public static int StructureNodes, AuthoredTrees, ScatterTrees, BuildingsReplaced, PiersReplaced;

        static Manifest _man; static bool _tried;
        static readonly List<(Vector2[] poly, Rect bb, string kind)> _polys = new List<(Vector2[], Rect, string)>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset() { _man = null; _tried = false; _polys.Clear(); StructureNodes = AuthoredTrees = ScatterTrees = BuildingsReplaced = PiersReplaced = 0; }

        static string PathOf(string file) => System.IO.Path.Combine(Application.streamingAssetsPath, Folder, file);

        /// <summary>The manifest, or null when the export is not in StreamingAssets.</summary>
        public static Manifest Load()
        {
            if (_tried) return _man;
            _tried = true;
            try
            {
                string p = PathOf("cda-astra.json");
                if (!File.Exists(p)) return null;
                var m = JsonUtility.FromJson<Manifest>(File.ReadAllText(p));
                if (m == null || m.version != 1 || m.hulls == null) return null;
                foreach (var h in m.hulls)
                {
                    if (h.hull == null || h.hull.Length < 6) continue;
                    var poly = new Vector2[h.hull.Length / 2];
                    for (int i = 0; i < poly.Length; i++) poly[i] = new Vector2(h.hull[i * 2], h.hull[i * 2 + 1]);
                    _polys.Add((poly, CdaCity.BoundsOf(poly), h.kind));
                }
                _man = m;
            }
            catch (Exception ex) { Debug.LogWarning("CdaAstra: " + ex.Message); }
            return _man;
        }

        public static bool Enabled => !Disabled && Load() != null;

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

        /// <summary>Drops the OSM buildings and piers the authored structures replace and marks their ground occupied. Called by CdaCity.Load.</summary>
        public static void ApplyToCity(CdaCity city)
        {
            if (city == null || !Enabled) return;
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
            Debug.Log($"CdaAstra: {BuildingsReplaced} OSM buildings and {PiersReplaced} piers replaced by {_polys.Count} authored footprints");
        }

        // ==================================================================================================================================
        /// <summary>Loads the authored structures, trees and the lidar scatter under parent (async: the OSM waterfront stays up until each part is in).</summary>
        public static async void Start(Transform parent, TerrainQueries q)
        {
            if (parent == null || !Enabled) return;
            if (GlbBoatView.Loader == null) { Debug.Log("CdaAstra: glTFast is not installed; keeping the OSM waterfront"); return; }
            try
            {
                var structures = await LoadGroup(parent, "cda-astra-structures.glb", "astra structures", StructureCut);
                if (structures != null) { StructureNodes = structures.childCount; CheckPlacement(structures); }
                var trees = await LoadGroup(parent, "cda-astra-trees.glb", "astra trees", TreeCut);
                if (trees != null) AuthoredTrees = trees.childCount;
                await Scatter(parent, q);
            }
            catch (Exception ex) { Debug.LogWarning("CdaAstra: " + ex); }
        }

        static async Task<Transform> LoadGroup(Transform parent, string file, string name, float cut)
        {
            string path = PathOf(file); if (!File.Exists(path)) return null;
            var holder = new GameObject(name).transform; holder.SetParent(parent, false); holder.gameObject.SetActive(false);   // nothing draws until it is all in
            if (!await GlbBoatView.Loader(path, holder)) { Debug.LogWarning("CdaAstra: could not load " + path); if (holder != null) UnityEngine.Object.Destroy(holder.gameObject); return null; }
            if (parent == null || holder == null) return null;
            holder.gameObject.SetActive(true);
            // one LODGroup per 200 m cell, culled below cut of the screen height: far waterfront costs nothing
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
                var lod = c.t.gameObject.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(cut, c.rs.ToArray()) }); lod.RecalculateBounds();
            }
            return holder;
        }

        /// <summary>The export puts the glb at the origin in Unity world coordinates; if glTFast's axis flip is not the one assumed (X), the union of the loaded
        /// bounds sits mirrored from the manifest's footprints, which this logs.</summary>
        static void CheckPlacement(Transform holder)
        {
            if (_polys.Count == 0) return;
            Vector2 lo = new Vector2(1e9f, 1e9f), hi = -lo;
            foreach (var (poly, bb, kind) in _polys) { lo = Vector2.Min(lo, bb.min); hi = Vector2.Max(hi, bb.max); }
            var want = new Vector3((lo.x + hi.x) * 0.5f, 0, -(lo.y + hi.y) * 0.5f);   // Unity Z = -web z
            bool any = false; Bounds got = default;
            foreach (var r in holder.GetComponentsInChildren<Renderer>()) { if (!any) { got = r.bounds; any = true; } else got.Encapsulate(r.bounds); }
            if (!any) return;
            float dx = got.center.x - want.x, dz = got.center.z - want.z;
            if (Mathf.Abs(dx) > 150f || Mathf.Abs(dz) > 150f) Debug.LogError($"CdaAstra: placement mismatch: structures centre ({got.center.x:F0}, {got.center.z:F0}) vs footprints ({want.x:F0}, {want.z:F0}); check glTFast's axis convention in blender_cda_astra.py");
            else Debug.Log($"CdaAstra: structures in ({StructureNodes} nodes), centre off the footprints by ({dx:F1}, {dz:F1}) m");
        }

        // ==================================================================================================================================
        static async Task Scatter(Transform parent, TerrainQueries q)
        {
            var pi = PropInstancer.Active; var man = Load(); string pp = PathOf("cda-astra-protos.glb"), sp = PathOf("cda-astra-scatter.bytes");
            if (pi == null || man == null || man.protos == null || man.protos.Length == 0 || !File.Exists(pp) || !File.Exists(sp)) return;
            var holder = new GameObject("astra tree prototypes").transform; holder.SetParent(parent, false); holder.gameObject.SetActive(false);   // meshes stay alive, nothing draws
            if (!await GlbBoatView.Loader(pp, holder)) { Debug.LogWarning("CdaAstra: could not load " + pp); return; }
            if (parent == null) return;
            var props = new List<VenuePropLibrary.Prop>(); var dec = new List<bool>(); var hts = new List<float>();
            foreach (var pr in man.protos)
            {
                var lods = new List<VenuePropLibrary.Lod>();
                for (int l = 0; l < 2; l++)
                {
                    var t = FindDeep(holder, pr.id + "_lod" + l); var mf = t != null ? t.GetComponentInChildren<MeshFilter>(true) : null; var mr = t != null ? t.GetComponentInChildren<MeshRenderer>(true) : null;
                    if (mf == null || mr == null || mf.sharedMesh == null) continue;
                    lods.Add(new VenuePropLibrary.Lod { Mesh = mf.sharedMesh, Materials = mr.sharedMaterials, MaxDistance = l == 0 ? NearLod : FarLod, CastShadows = l == 0, Triangles = (int)(mf.sharedMesh.triangles.Length / 3) });
                }
                if (lods.Count == 0) continue;
                props.Add(new VenuePropLibrary.Prop { Id = pr.id, Kind = VenuePropKind.Conifer, Height = pr.height, Lods = lods.ToArray() });
                dec.Add(pr.deciduous); hts.Add(pr.height);
            }
            if (props.Count == 0) { Debug.LogWarning("CdaAstra: no tree prototypes in " + pp); return; }
            var city = CdaCity.Load();
            byte[] b = File.ReadAllBytes(sp);
            if (b.Length < 12 || b[0] != 'F' || b[1] != 'L' || b[2] != 'A' || b[3] != 'T') { Debug.LogWarning("CdaAstra: bad scatter file"); return; }
            int n = BitConverter.ToInt32(b, 8); if (12 + n * 20 > b.Length) { Debug.LogWarning("CdaAstra: truncated scatter file"); return; }
            var lists = new Dictionary<(int, int, int), List<Matrix4x4>>(); int placed = 0, water = 0, built = 0;
            for (int i = 0; i < n; i++)
            {
                int o = 12 + i * 20; float x = BitConverter.ToSingle(b, o), z = BitConverter.ToSingle(b, o + 4), h = BitConverter.ToSingle(b, o + 8), rot = BitConverter.ToSingle(b, o + 12); uint v = BitConverter.ToUInt32(b, o + 16);
                if (q.IsWater(x, z)) { water++; continue; }
                if (city != null && city.Occupied(x, z)) { built++; continue; }
                int pick = Pick(props.Count, dec, hts, v == 1, h, x, z); if (pick < 0) continue;
                float y = (float)q.HeightAt(x, z) - 0.15f, sc = h * (float)TerrainQueries.S;
                var m = Matrix4x4.TRS(new Vector3(x, y, -z), Quaternion.Euler(0, rot * Mathf.Rad2Deg, 0), Vector3.one * sc);
                var key = (Mathf.FloorToInt(x / PropInstancer.ChunkSize), Mathf.FloorToInt(z / PropInstancer.ChunkSize), pick);
                if (!lists.TryGetValue(key, out var l)) lists[key] = l = new List<Matrix4x4>();
                l.Add(m); placed++;
            }
            foreach (var kv in lists) pi.AddMatrices(props[kv.Key.Item3], kv.Value, 0, PropInstancer.Palette.None, "astra trees " + kv.Key.Item1 + "," + kv.Key.Item2);
            ScatterTrees = placed;
            Debug.Log($"CdaAstra: {placed} lidar trees as {props.Count} authored Quiet Pine / hardwood meshes ({water} in water and {built} under buildings skipped)");
        }

        static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        /// <summary>One of the three prototypes (of the species class) nearest the tree's height, by a hash of its position so the stand never reshuffles.</summary>
        static int Pick(int count, List<bool> dec, List<float> hts, bool deciduous, float h, float x, float z)
        {
            int a = -1, b = -1, c = -1; float da = 1e9f, db = 1e9f, dc = 1e9f;
            for (int i = 0; i < count; i++)
            {
                if (dec[i] != deciduous) continue;
                float d = Mathf.Abs(Mathf.Log(Mathf.Max(h, 1f) / Mathf.Max(hts[i], 1f)));
                if (d < da) { c = b; dc = db; b = a; db = da; a = i; da = d; }
                else if (d < db) { c = b; dc = db; b = i; db = d; }
                else if (d < dc) { c = i; dc = d; }
            }
            if (a < 0) { for (int i = 0; i < count; i++) if (dec[i] != deciduous) { a = i; break; } if (a < 0) a = 0; return a; }
            uint hash = CdaForest.Hash(Mathf.RoundToInt(x * 4f), Mathf.RoundToInt(z * 4f), 5521u) % 3u;
            int pick = hash == 0 ? a : hash == 1 ? (b >= 0 ? b : a) : (c >= 0 ? c : a);
            return pick;
        }
    }
}
