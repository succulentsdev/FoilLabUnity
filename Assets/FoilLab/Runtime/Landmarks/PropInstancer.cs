// PropInstancer.cs — draws VenuePropLibrary props (trees, palms, rocks, moored boats, harbour ships) GPU-instanced.
// Placement code calls Add(prop, webPos, webYaw, scale, ...) in the web frame (x, y up, z mirrored to Unity's -z, yaw from +x toward +z, the
// MeshKit / CdaProps convention); instances are grouped by (group, prop, tint bucket), and every frame each group draws the LOD its distance
// from the camera selects with Graphics.RenderMeshInstanced, one call per submesh per 1023 instances, on the library's SHARED materials.
// Per-instance tint is a handful of buckets per prop (a MaterialPropertyBlock colour on the prop's TintSubmeshes only): never a cloned material.
// A group may carry a far-fallback renderer (the old merged mesh): it is drawn only past NearRange, the library only inside it.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class PropInstancer : MonoBehaviour
    {
        public enum Palette { None, Foliage, Canvas }

        /// <summary>The instancer of the venue being built (set by LakeShoreProps), or null.</summary>
        public static PropInstancer Active;
        public const float ChunkSize = 160f;
        public const int Buckets = 4;
        /// <summary>Last frame: instances, triangles and draw calls the library props cost (ShotTool's perf line).</summary>
        public static int DrawnInstances, DrawnTriangles, DrawCalls;

        static readonly Color[] FoliageTints = { Color.white, new Color(1.10f, 1.05f, .90f), new Color(.88f, .96f, .98f), new Color(.96f, .90f, .84f) };
        static readonly Color[] HullTints = { Color.white, new Color(.80f, .84f, .90f), new Color(.94f, .92f, .84f), new Color(.62f, .66f, .72f) };
        static readonly Color[] CanvasTints = { Color.white, new Color(.10f, .17f, .32f), new Color(.45f, .06f, .05f), new Color(.14f, .16f, .15f) };

        public VenuePropLibrary Library;
        public int Registered { get; private set; }

        sealed class Group { public string Key; public Bounds Bounds; public bool Has; public Renderer Far; public System.Action<bool> OnNear; public bool Nearest; public float NearRange = float.MaxValue; public readonly List<Cell> Cells = new List<Cell>(); }
        sealed class Cell
        {
            public Group G; public VenuePropLibrary.Prop Prop; public int Bucket; public Palette Pal;
            public readonly List<Matrix4x4> List = new List<Matrix4x4>(); public Matrix4x4[] Arr; public Bounds B; public bool Has;
            public MaterialPropertyBlock[][] Mpb;   // [lod][submesh], tinted submeshes only
        }

        readonly Dictionary<string, Group> _groups = new Dictionary<string, Group>();
        readonly Dictionary<(string, string, int), Cell> _cells = new Dictionary<(string, string, int), Cell>();
        readonly List<Cell> _all = new List<Cell>();

        public static PropInstancer Create(Transform parent)
        {
            var go = new GameObject("venue props (instanced)"); go.transform.SetParent(parent, false);
            var pi = go.AddComponent<PropInstancer>(); pi.Library = VenuePropLibrary.Load();
            Active = pi; return pi;
        }

        /// <summary>The active instancer when the library is imported, else null (callers keep their procedural fallback).</summary>
        public static PropInstancer Ready => Active != null && Active.Library != null && Active.Library.Props.Length > 0 ? Active : null;

        void OnDestroy() { if (Active == this) Active = null; }

        public VenuePropLibrary.Prop Find(string id) => Library != null ? Library.Find(id) : null;

        public static Color TintOf(Palette p, int bucket) => p == Palette.Foliage ? FoliageTints[bucket % FoliageTints.Length] : p == Palette.Canvas ? CanvasTints[bucket % CanvasTints.Length] : Color.white;

        /// <summary>Far-fallback for a group: renderer drawn past nearRange m from the group's bounds, replaced by the library props inside it.</summary>
        public void SetFar(string group, Renderer far, float nearRange)
        {
            if (!_groups.TryGetValue(group, out var g)) return;
            g.Far = far; g.NearRange = nearRange;
        }

        /// <summary>Group variant for instances drawn in place of an external renderer (TerrainView's bake batches): onNear(true) while the
        /// group's nearest point is inside nearRange m (the library draws), onNear(false) past it (the caller draws its own level).</summary>
        public void SetSwitch(string group, float nearRange, System.Action<bool> onNear)
        {
            if (!_groups.TryGetValue(group, out var g)) return;
            g.OnNear = onNear; g.NearRange = nearRange; g.Nearest = true;
        }

        /// <summary>Adds ready-made world matrices (unit-height mesh convention: the matrix carries the scale) to a group.</summary>
        public void AddMatrices(VenuePropLibrary.Prop prop, IList<Matrix4x4> ms, int bucket, Palette pal, string group)
        {
            if (prop == null || prop.Lods == null || prop.Lods.Length == 0 || prop.Lods[0].Mesh == null || ms.Count == 0) return;
            if (!_groups.TryGetValue(group, out var g)) _groups[group] = g = new Group { Key = group };
            var key = (group, prop.Id, bucket);
            if (!_cells.TryGetValue(key, out var c)) { _cells[key] = c = new Cell { G = g, Prop = prop, Bucket = bucket, Pal = pal }; g.Cells.Add(c); _all.Add(c); }
            var mb = prop.Lods[0].Mesh.bounds;
            foreach (var m in ms)
            {
                c.List.Add(m); Registered++;
                float sc = Mathf.Max(m.GetColumn(0).magnitude, m.GetColumn(1).magnitude, m.GetColumn(2).magnitude);
                var wb = new Bounds(m.MultiplyPoint3x4(mb.center), Vector3.one * (2f * mb.extents.magnitude * sc));
                if (c.Has) c.B.Encapsulate(wb); else { c.B = wb; c.Has = true; }
                if (g.Has) g.Bounds.Encapsulate(wb); else { g.Bounds = wb; g.Has = true; }
            }
            c.Arr = null;
        }

        public bool Has(string group) => _groups.ContainsKey(group);

        /// <summary>Adds one instance. webPos is the web frame (x, y up, z); yaw is the bow / facing direction from +x toward +z (radians);
        /// scale is uniform (a tree's height in m, a rock's or boat's scale on its authored metres); roll is degrees about the bow axis.</summary>
        public void Add(VenuePropLibrary.Prop prop, Vector3 webPos, float yaw, float scale, float rollDeg = 0f, float pitchDeg = 0f, int bucket = 0, Palette pal = Palette.None, string group = null)
        {
            if (prop == null || prop.Lods == null || prop.Lods.Length == 0 || prop.Lods[0].Mesh == null) return;
            group ??= Mathf.FloorToInt(webPos.x / ChunkSize) + "," + Mathf.FloorToInt(webPos.z / ChunkSize);
            if (!_groups.TryGetValue(group, out var g)) _groups[group] = g = new Group { Key = group };
            var key = (group, prop.Id, bucket);
            if (!_cells.TryGetValue(key, out var c)) { _cells[key] = c = new Cell { G = g, Prop = prop, Bucket = bucket, Pal = pal }; g.Cells.Add(c); _all.Add(c); }
            var rot = Quaternion.Euler(0, 90f + yaw * Mathf.Rad2Deg, 0) * Quaternion.Euler(pitchDeg, 0, rollDeg);
            var pos = new Vector3(webPos.x, webPos.y, -webPos.z);
            var m = Matrix4x4.TRS(pos, rot, Vector3.one * scale);
            c.List.Add(m); c.Arr = null; Registered++;
            var mb = prop.Lods[0].Mesh.bounds; var wb = new Bounds(m.MultiplyPoint3x4(mb.center), Vector3.one * (2f * mb.extents.magnitude * scale));
            if (c.Has) c.B.Encapsulate(wb); else { c.B = wb; c.Has = true; }
            if (g.Has) g.Bounds.Encapsulate(wb); else { g.Bounds = wb; g.Has = true; }
        }

        /// <summary>Instances registered per prop id (for logs and tests).</summary>
        public Dictionary<string, int> Counts()
        {
            var d = new Dictionary<string, int>();
            foreach (var c in _all) { d.TryGetValue(c.Prop.Id, out int n); d[c.Prop.Id] = n + c.List.Count; }
            return d;
        }

        /// <summary>Highest (world y) of any instance's centre: the floating-prop checks use the matrices directly.</summary>
        public IEnumerable<(VenuePropLibrary.Prop prop, Matrix4x4 m)> Instances()
        {
            foreach (var c in _all) foreach (var m in c.List) yield return (c.Prop, m);
        }

        MaterialPropertyBlock Block(Cell c, int lod, int sub)
        {
            if (c.Pal == Palette.None || c.Bucket == 0) return null;
            var p = c.Prop; bool tinted = p.TintSubmeshes != null && System.Array.IndexOf(p.TintSubmeshes, sub) >= 0;
            // boats: the low 2 bits of the bucket tint the sail cover (TintSubmeshes), the next 2 the hull paint (every other submesh)
            bool hull = !tinted && p.Kind == VenuePropKind.MooredBoat && c.Pal == Palette.Canvas;
            if (!tinted && !hull) return null;
            c.Mpb ??= new MaterialPropertyBlock[p.Lods.Length][];
            c.Mpb[lod] ??= new MaterialPropertyBlock[p.Lods[lod].Mesh.subMeshCount];
            var b = c.Mpb[lod][sub];
            if (b == null)
            {
                var mat = p.Lods[lod].Materials[Mathf.Min(sub, p.Lods[lod].Materials.Length - 1)];
                var baseCol = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
                var t = hull ? HullTints[(c.Bucket >> 2) % HullTints.Length] : TintOf(c.Pal, c.Bucket & 3); var col = new Color(baseCol.r * t.r, baseCol.g * t.g, baseCol.b * t.b, baseCol.a);
                b = c.Mpb[lod][sub] = new MaterialPropertyBlock(); b.SetColor("_BaseColor", col); b.SetColor("_Color", col);
            }
            return b;
        }

        static float Dist(Bounds b, Vector3 cp)
        {
            float d2 = b.SqrDistance(cp);
            foreach (var f in TerrainView.LodFocus) d2 = Mathf.Min(d2, b.SqrDistance(f));
            return Mathf.Sqrt(d2);
        }

        void LateUpdate()
        {
            DrawnInstances = DrawnTriangles = DrawCalls = 0;
            var cam = Camera.main; if (cam == null) return;
            var cp = cam.transform.position;
            foreach (var g in _groups.Values)
            {
                if (!g.Has) continue;
                // a group with a far fallback is near only when all of it is in range, so no tree is dropped at the fringe
                bool near = g.Nearest ? Dist(g.Bounds, cp) < g.NearRange
                    : g.Far == null || Dist(new Bounds(g.Bounds.center, Vector3.zero), cp) + g.Bounds.extents.magnitude <= g.NearRange;
                if (g.Far != null) g.Far.enabled = !near;
                g.OnNear?.Invoke(near);
                if (!near) continue;
                foreach (var c in g.Cells) DrawCell(c, cp);
            }
        }

        // Material.name allocates a new string on every read: decide once per material, not per submesh per frame
        readonly Dictionary<Material, bool> _sailMat = new Dictionary<Material, bool>();
        bool IsSailMaterial(Material m)
        {
            if (!_sailMat.TryGetValue(m, out bool sail)) _sailMat[m] = sail = m.name.Contains("sails");
            return sail;
        }

        void DrawCell(Cell c, Vector3 cp)
        {
            if (c.List.Count == 0) return;
            float d = Dist(c.B, cp); var lods = c.Prop.Lods; int li = -1;
            for (int i = 0; i < lods.Length; i++) if (lods[i].Mesh != null && d <= lods[i].MaxDistance) { li = i; break; }
            if (li < 0) return;
            var lod = lods[li]; c.Arr ??= c.List.ToArray();
            int subs = lod.Mesh.subMeshCount;
            for (int s = 0; s < subs; s++)
            {
                var mat = lod.Materials != null && lod.Materials.Length > 0 ? lod.Materials[Mathf.Min(s, lod.Materials.Length - 1)] : null;
                if (mat == null) continue;
                if (c.Prop.Id == "j80_sailboat" && IsSailMaterial(mat)) continue;   // moored: the sails are down (their own submesh / material)
                if (!mat.enableInstancing) mat.enableInstancing = true;
                var rp = new RenderParams(mat) { worldBounds = c.B, shadowCastingMode = lod.CastShadows ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, layer = gameObject.layer, matProps = Block(c, li, s) };
                for (int start = 0; start < c.Arr.Length; start += 1023)
                {
                    int n = Mathf.Min(1023, c.Arr.Length - start);
                    Graphics.RenderMeshInstanced(rp, lod.Mesh, s, c.Arr, n, start);
                    DrawCalls++;
                }
            }
            DrawnInstances += c.Arr.Length;
            DrawnTriangles += c.Arr.Length * (lod.Triangles > 0 ? lod.Triangles : (int)(lod.Mesh.GetIndexCount(0) / 3));
        }
    }
}
