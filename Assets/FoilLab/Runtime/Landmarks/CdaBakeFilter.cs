// CdaBakeFilter.cs — trims the web's CdA bakes (landmarks-high / terrain-high) before TerrainView draws them, where CdaProps rebuilds
// the waterfront from real data (CdaCity): the web bake's NIC / downtown / house boxes were its random fallback (the lidar footprints never
// reached that bake) and its resort, Hagadone HQ, boardwalk and slips sit 70-90 m off the OSM ones. Removed:
//  - landmarks.buildings / resortFacade / garage / glass / copperRoofs: every triangle except the Tubbs Hill fire lookout's;
//  - landmarks.structures: everything inside the resort + marina zone, and the roofs / parapets / HVAC capping the removed boxes;
//  - landmarks pilings / boats / masts / lamps / glows in that zone;
//  - every tree instance (landmarks pines / firs / deciduous / shrubs, terrain forest tiles, ridge lines) standing in a real building or dock.
// It also records the kept forest on a coarse grid (TreeAt) so CdaProps only plants conifers where the bake has none.
// Kept: the shore drape (sand, berm, lawns), NIC beach shack / dock / beached cats, City Park, riprap, everything outside these rules.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class CdaBakeFilter
    {
        /// <summary>Web-frame rect (world m) of the resort spit, the marina and the garage block: rebuilt wholesale from OSM.</summary>
        public static readonly Rect ResortZone = Rect.MinMaxRect(900, -312, 1215, 75);
        const double LookoutLat = 47.6674, LookoutLon = -116.7798; const float LookoutKeep = 40f;
        static readonly HashSet<string> Replaced = new HashSet<string> { "landmarks.buildings", "landmarks.resortFacade", "landmarks.garage", "landmarks.glass", "landmarks.copperRoofs" };
        static readonly HashSet<string> ZoneInstances = new HashSet<string> { "landmarks.pilings", "landmarks.boats", "landmarks.masts", "landmarks.lamps", "landmarks.canopies" };

        public const float TreeCell = 8f;
        static readonly HashSet<long> _trees = new HashSet<long>();
        public static int TreesRemoved, TrianglesRemoved, InstancesRemoved;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset() { _trees.Clear(); TreesRemoved = TrianglesRemoved = InstancesRemoved = 0; }

        /// <summary>True if the (filtered) bake has a tree within the 8 m cell at web (x, z).</summary>
        public static bool TreeAt(float x, float z) => _trees.Contains(Key(x, z));
        static long Key(float x, float z) => ((long)Mathf.FloorToInt(x / TreeCell) << 32) ^ (uint)Mathf.FloorToInt(z / TreeCell);

        static bool IsTree(string n) => n.StartsWith("terrain.trees") || n.StartsWith("terrain.ridgeTrees") || n == "landmarks.pines" || n == "landmarks.firs"
            || n == "landmarks.decid" || n == "landmarks.shrubs";

        public static void Apply(TerrainBake bake, CdaCity city)
        {
            if (bake == null || city == null) return;
            var g = GeoFrame.For("cda"); var lookout = g.HasValue ? g.Value.ToWeb(LookoutLat, LookoutLon) : new Vector2(1e6f, 1e6f);
            bool NearLookout(Vector2 p) => (p - lookout).sqrMagnitude < LookoutKeep * LookoutKeep;

            // the web's random boxes: their XZ hulls and top heights, so the caps in landmarks.structures go with them
            var boxes = new List<(Vector2[] hull, float top)>();
            foreach (var e in bake.Meshes) if (e.Name == "landmarks.buildings" && e.Kind == TerrainBake.Kind.Mesh) boxes.AddRange(Boxes(e));
            bool UnderRemovedRoof(Vector3 c)
            {
                var p = new Vector2(c.x, c.z);
                foreach (var (hull, top) in boxes)
                    if (c.y >= top - 0.35f && (CdaCity.Inside(p, hull) || CdaCity.EdgeDist(p, hull) < 1.3f) && !NearLookout(p)) return true;
                return false;
            }

            foreach (var e in bake.Meshes)
            {
                if (e.Kind == TerrainBake.Kind.Mesh && Replaced.Contains(e.Name)) KeepTriangles(e, c => NearLookout(new Vector2(c.x, c.z)));
                else if (e.Kind == TerrainBake.Kind.Mesh && e.Name == "landmarks.structures")
                    KeepTriangles(e, c => { var p = new Vector2(c.x, c.z); return NearLookout(p) || !(ResortZone.Contains(p) || UnderRemovedRoof(c) || InAstra(p, true)); });   // + the bake's piers / boardwalks / roofs under Astra's authored ones (two layers z-fight)
                else if (e.Kind == TerrainBake.Kind.Mesh && e.Name == "landmarks.shore" && AstraHulls().Count > 0)
                    KeepTriangles(e, c => !InAstra(new Vector2(c.x, c.z), false));   // the bake's sand / berm / lawn drape sits a few cm from Astra's beach and promenade slabs: drop it under them, the ground shader's sand / grass takes over
                else if (e.Kind == TerrainBake.Kind.Instanced && ZoneInstances.Contains(e.Name)) KeepInstances(e, p => !ResortZone.Contains(p));
                else if (e.Kind == TerrainBake.Kind.Instanced && IsTree(e.Name))
                {
                    int before = e.InstanceCount;
                    bool astra = CdaAstra.Enabled;   // Astra's lidar scatter plants the forest where it has points; the bake's forest stays everywhere else (hillsides, far shores, ridge lines)
                    KeepInstances(e, p => !city.Occupied(p.x, p.y) && !(e.Name.StartsWith("landmarks") && ResortZone.Contains(p)) && !(astra && CdaAstra.CoversTrees(p.x, p.y)));
                    TreesRemoved += before - e.InstanceCount;
                    for (int i = 0; i < e.InstanceCount; i++) { var p = InstancePos(e, i); _trees.Add(Key(p.x, p.y)); }
                }
                else if (e.Kind == TerrainBake.Kind.Points && e.Name == "landmarks.glows")
                    KeepPoints(e, c => { var p = new Vector2(c.x, c.z); return !ResortZone.Contains(p) && !UnderRemovedRoof(new Vector3(c.x, 1e4f, c.z)) && !InsideAny(p, boxes); });
            }
            Debug.Log($"CdaBakeFilter: {TrianglesRemoved} bake triangles, {InstancesRemoved} props and {TreesRemoved} trees cleared for the OSM waterfront; {boxes.Count} placeholder boxes");
        }

        // Astra's authored footprints (web frame), by kind; empty without the export
        static List<(Vector2[] poly, Rect bb, string kind)> _astra;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetAstra() { _astra = null; }
        static List<(Vector2[] poly, Rect bb, string kind)> AstraHulls()
        {
            if (_astra != null) return _astra;
            _astra = new List<(Vector2[], Rect, string)>();
            var man = CdaAstra.Enabled ? CdaAstra.Load() : null;
            if (man?.hulls != null)
                foreach (var h in man.hulls)
                {
                    if (h.hull == null || h.hull.Length < 6) continue;
                    var poly = new Vector2[h.hull.Length / 2];
                    for (int i = 0; i < poly.Length; i++) poly[i] = new Vector2(h.hull[i * 2], h.hull[i * 2 + 1]);
                    _astra.Add((poly, CdaCity.BoundsOf(poly), h.kind));
                }
            return _astra;
        }
        /// <summary>True if p is inside an authored dock / building footprint (and, with structuresOnly false, a beach / promenade one too).</summary>
        static bool InAstra(Vector2 p, bool structuresOnly)
        {
            foreach (var (poly, bb, kind) in AstraHulls())
            {
                if (structuresOnly && kind == "ground") continue;
                if (p.x < bb.xMin || p.x > bb.xMax || p.y < bb.yMin || p.y > bb.yMax) continue;
                if (CdaCity.Inside(p, poly)) return true;
            }
            return false;
        }

        static bool InsideAny(Vector2 p, List<(Vector2[] hull, float top)> boxes) { foreach (var b in boxes) if (CdaCity.Inside(p, b.hull) || CdaCity.EdgeDist(p, b.hull) < 2f) return true; return false; }

        static Vector3 Xf(float[] m, float x, float y, float z) => new Vector3(m[0] * x + m[4] * y + m[8] * z + m[12], m[1] * x + m[5] * y + m[9] * z + m[13], m[2] * x + m[6] * y + m[10] * z + m[14]);

        static Vector2 InstancePos(TerrainBake.MeshEntry e, int i)
        {
            var M = e.InstanceMatrix; int o = i * 16;
            var p = Xf(e.Matrix, M[o + 12], M[o + 13], M[o + 14]);
            return new Vector2(p.x, p.z);
        }

        static void KeepTriangles(TerrainBake.MeshEntry e, System.Func<Vector3, bool> keep)
        {
            var P = e.Get("position")?.Floats; if (P == null) return;
            int nv = P.Length / 3;
            uint[] idx = e.Index; if (idx == null) { idx = new uint[nv - nv % 3]; for (int i = 0; i < idx.Length; i++) idx[i] = (uint)i; }
            var kept = new List<uint>(idx.Length);
            for (int t = 0; t + 2 < idx.Length; t += 3)
            {
                Vector3 c = Vector3.zero;
                for (int k = 0; k < 3; k++) { int v = (int)idx[t + k] * 3; c += Xf(e.Matrix, P[v], P[v + 1], P[v + 2]); }
                if (keep(c / 3f)) { kept.Add(idx[t]); kept.Add(idx[t + 1]); kept.Add(idx[t + 2]); }
            }
            TrianglesRemoved += (idx.Length - kept.Count) / 3;
            if (kept.Count == 0) kept.AddRange(new uint[] { 0, 0, 0 });   // a degenerate triangle keeps the entry valid
            e.Index = kept.ToArray(); e.IndexType = TerrainBake.ArrayType.U32;
            if (e.Groups != null && e.Groups.Length > 0) e.Groups = new[] { new TerrainBake.Group { Start = 0, Count = e.Index.Length, Material = e.Groups[0].Material } };
        }

        static void KeepInstances(TerrainBake.MeshEntry e, System.Func<Vector2, bool> keep)
        {
            int n = e.InstanceCount; if (n == 0 || e.InstanceMatrix == null) return;
            var flags = new bool[n]; int m = 0;
            for (int i = 0; i < n; i++) if (flags[i] = keep(InstancePos(e, i))) m++;
            if (m == n) return;
            InstancesRemoved += n - m;
            e.InstanceMatrix = Compact(e.InstanceMatrix, flags, 16, m);
            if (e.InstanceColor != null) e.InstanceColor = Compact(e.InstanceColor, flags, 3, m);
            foreach (var a in e.Attrs)
                if (a.MeshPerAttribute > 0 && a.Count == n && a.Data is float[] f) { a.Data = Compact(f, flags, a.ItemSize, m); a.Count = m; }
            e.InstanceCount = m;
        }

        static void KeepPoints(TerrainBake.MeshEntry e, System.Func<Vector3, bool> keep)
        {
            var pos = e.Get("position"); if (pos?.Floats == null) return;
            int n = pos.Count; var flags = new bool[n]; int m = 0; var P = pos.Floats;
            for (int i = 0; i < n; i++) if (flags[i] = keep(Xf(e.Matrix, P[i * 3], P[i * 3 + 1], P[i * 3 + 2]))) m++;
            if (m == n) return;
            foreach (var a in e.Attrs) if (a.Count == n && a.Data is float[] f) { a.Data = Compact(f, flags, a.ItemSize, m); a.Count = m; }
        }

        static float[] Compact(float[] src, bool[] keep, int stride, int m)
        {
            var dst = new float[m * stride]; int o = 0;
            for (int i = 0; i < keep.Length; i++) if (keep[i]) { System.Array.Copy(src, i * stride, dst, o, stride); o += stride; }
            return dst;
        }

        /// <summary>Connected pieces of a merged box mesh (shared corner positions), each as its XZ convex hull and top y.</summary>
        static List<(Vector2[] hull, float top)> Boxes(TerrainBake.MeshEntry e)
        {
            var P = e.Get("position").Floats; int nv = P.Length / 3;
            var key = new Dictionary<(int, int, int), int>(); var parent = new int[nv];
            int Find(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
            for (int i = 0; i < nv; i++)
            {
                parent[i] = i;
                var k = (Mathf.RoundToInt(P[i * 3] * 20), Mathf.RoundToInt(P[i * 3 + 1] * 20), Mathf.RoundToInt(P[i * 3 + 2] * 20));
                if (key.TryGetValue(k, out int j)) parent[Find(i)] = Find(j); else key[k] = i;
            }
            uint[] idx = e.Index;
            if (idx != null) for (int t = 0; t + 2 < idx.Length; t += 3) { int a = Find((int)idx[t]); parent[Find((int)idx[t + 1])] = a; parent[Find((int)idx[t + 2])] = a; }
            else for (int t = 0; t + 2 < nv; t += 3) { int a = Find(t); parent[Find(t + 1)] = a; parent[Find(t + 2)] = a; }
            var groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < nv; i++) { int r = Find(i); if (!groups.TryGetValue(r, out var l)) groups[r] = l = new List<int>(); l.Add(i); }
            var res = new List<(Vector2[], float)>();
            foreach (var l in groups.Values)
            {
                var pts = new List<Vector2>(); float top = float.MinValue;
                foreach (int i in l) { var w = Xf(e.Matrix, P[i * 3], P[i * 3 + 1], P[i * 3 + 2]); pts.Add(new Vector2(w.x, w.z)); top = Mathf.Max(top, w.y); }
                var h = Hull(pts); if (h.Length >= 3) res.Add((h, top));
            }
            return res;
        }

        static Vector2[] Hull(List<Vector2> p)
        {
            p.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            var h = new List<Vector2>();
            float Cr(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
            for (int pass = 0; pass < 2; pass++)
            {
                int start = h.Count;
                for (int i = 0; i < p.Count; i++)
                {
                    var q = pass == 0 ? p[i] : p[p.Count - 1 - i];
                    while (h.Count >= start + 2 && Cr(h[h.Count - 2], h[h.Count - 1], q) <= 0) h.RemoveAt(h.Count - 1);
                    h.Add(q);
                }
                h.RemoveAt(h.Count - 1);
            }
            return h.ToArray();
        }
    }
}
