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
        public enum Palette { None, Foliage, Canvas, Paint }

        /// <summary>The instancer of the venue being built (set by LakeShoreProps), or null.</summary>
        public static PropInstancer Active;
        public const float ChunkSize = 160f;
        public const int Buckets = 4;
        /// <summary>Last frame: instances, triangles and draw calls the library props cost (ShotTool's perf line).</summary>
        public static int DrawnInstances, DrawnTriangles, DrawCalls;

        static readonly Color[] FoliageTints = { Color.white, new Color(1.10f, 1.05f, .90f), new Color(.88f, .96f, .98f), new Color(.96f, .90f, .84f) };
        static readonly Color[] HullTints = { Color.white, new Color(.80f, .84f, .90f), new Color(.94f, .92f, .84f), new Color(.62f, .66f, .72f) };
        static readonly Color[] PaintTints = { Color.white, new Color(.96f, .90f, .78f), new Color(.80f, .86f, .90f), new Color(.88f, .86f, .84f) };   // house wall paint: cream, pale blue, light grey
        static readonly Color[] CanvasTints = { Color.white, new Color(.10f, .17f, .32f), new Color(.45f, .06f, .05f), new Color(.14f, .16f, .15f) };

        public VenuePropLibrary Library;
        /// <summary>The locally imported Book of the Dead props (Resources/BotdPropLibrary; null on a clean clone, where the placement falls back to the main library).</summary>
        public VenuePropLibrary Extra;
        public int Registered { get; private set; }

        sealed class Group { public string Key; public Bounds Bounds; public bool Has; public Renderer Far; public System.Action<bool> OnNear; public bool Nearest; public float NearRange = float.MaxValue; public bool WasNear; public readonly List<Cell> Cells = new List<Cell>(); }
        sealed class Cell
        {
            public Group G; public VenuePropLibrary.Prop Prop; public int Bucket; public Palette Pal;
            public readonly List<Matrix4x4> List = new List<Matrix4x4>(); public Matrix4x4[] Arr; public Bounds B; public bool Has;
            public MaterialPropertyBlock[][] Mpb;   // [lod][submesh], tinted submeshes only
            public float MinDist;   // not drawn closer than this (a far stand-in for a prop with its own near LODs)
            public Cell Far; public float FarFrom, FarTo;   // a light stand-in prop's cell drawn in this one's place from FarFrom to FarTo m (StandIns)
        }

        // Heavy single-LOD imports with no far level of their own: past `from` m from the camera the same instances draw as a light
        // library prop of the same kind, scaled to the same length (all moored boats share the origin: centred, waterline y 0, bow +z).
        // A 9.5-22 m motor yacht is 85k tris and a J/80 67k; the dense San Diego basins hold hundreds of them within the 900 m draw range.
        public static readonly (string heavy, string light, float from)[] StandIns =
        {
            ("motor_yacht_small", "motor_yacht_40m", 60f),    // 84.7k -> 8.5k tris, same flybridge-yacht proportions (was 110 m; perf audit)
            ("j80_sailboat", "sailboat_cruiser", 80f),        // 66.9k -> 2.9k tris, a sloop under a sail cover (was 110 m; perf audit)
            ("douglas_fir", "young_fir_1", 200f),             // single-LOD trees (220 m): past 200 m the same instances draw as firtreespack's LOD chain out to its billboard
            ("spruce_fir", "young_fir_2", 200f),
            ("botd_pine_004_2", "botd_pine_004_1", 120f),      // Book of the Dead pines without a billboard level: the same instances draw as a sibling with one
            ("botd_pine_002_m2", "botd_pine_002_m", 120f),
            ("botd_pine_002_m3", "botd_pine_002_m", 120f),
            ("botd_pine_004_young", "botd_pine_002_s2", 120f),
            ("botd_snag_02", "dead_fir", 120f),
            ("botd_snag_03", "dead_fir_small", 120f),
        };
        // Small props (palms, shrubs, moored boats, buoys, debris, wildlife) cast sun shadows only within this many m of the camera: past it
        // their shadow is a few texels of the far cascades but still redraws every instance into them. Trees, rocks and ships keep theirs.
        const float SmallShadowReach = 300f;
        static bool IsSmall(VenuePropKind k) => k == VenuePropKind.Palm || k == VenuePropKind.Bush || k == VenuePropKind.Grass || k == VenuePropKind.Debris
            || k == VenuePropKind.Buoy || k == VenuePropKind.MooredBoat || k == VenuePropKind.Wildlife || k == VenuePropKind.House;

        readonly Dictionary<string, Group> _groups = new Dictionary<string, Group>();
        readonly Dictionary<(string, string, int), Cell> _cells = new Dictionary<(string, string, int), Cell>();
        readonly List<Cell> _all = new List<Cell>();

        public static PropInstancer Create(Transform parent)
        {
            var go = new GameObject("venue props (instanced)"); go.transform.SetParent(parent, false);
            var pi = go.AddComponent<PropInstancer>(); pi.Library = VenuePropLibrary.Load(); VenueProps.BuildStep("PropInstancer.Botd"); pi.Extra = Resources.Load<VenuePropLibrary>("BotdPropLibrary");
            Active = pi; return pi;
        }

        /// <summary>The active instancer when the library is imported, else null (callers keep their procedural fallback).</summary>
        public static PropInstancer Ready => Active != null && Active.Library != null && Active.Library.Props.Length > 0 ? Active : null;

        void OnDestroy() { if (Active == this) Active = null; }

        public VenuePropLibrary.Prop Find(string id) => (Library != null ? Library.Find(id) : null) ?? (Extra != null ? Extra.Find(id) : null);

        /// <summary>True when the BotD library is imported and its first prop has a mesh.</summary>
        public bool HasBotd => Extra != null && Extra.Props.Length > 0 && Extra.Props[0] != null && Extra.Props[0].Lods != null && Extra.Props[0].Lods.Length > 0 && Extra.Props[0].Lods[0].Mesh != null;

        public static Color TintOf(Palette p, int bucket) => p == Palette.Foliage ? FoliageTints[bucket % FoliageTints.Length] : p == Palette.Canvas ? CanvasTints[bucket % CanvasTints.Length] : p == Palette.Paint ? PaintTints[bucket % PaintTints.Length] : Color.white;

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
        public void AddMatrices(VenuePropLibrary.Prop prop, IList<Matrix4x4> ms, int bucket, Palette pal, string group, float minDist = 0f)
        {
            if (prop == null || prop.Lods == null || prop.Lods.Length == 0 || prop.Lods[0].Mesh == null || ms.Count == 0) return;
            if (!_groups.TryGetValue(group, out var g)) _groups[group] = g = new Group { Key = group };
            var key = (group, prop.Id, bucket);
            if (!_cells.TryGetValue(key, out var c)) { _cells[key] = c = new Cell { G = g, Prop = prop, Bucket = bucket, Pal = pal, MinDist = minDist }; g.Cells.Add(c); _all.Add(c); }
            var mb = prop.Lods[0].Mesh.bounds;
            foreach (var m in ms)
            {
                c.List.Add(m); Registered++;
                float sc = Mathf.Max(m.GetColumn(0).magnitude, m.GetColumn(1).magnitude, m.GetColumn(2).magnitude);
                var wb = new Bounds(m.MultiplyPoint3x4(mb.center), Vector3.one * (2f * mb.extents.magnitude * sc));
                if (c.Has) c.B.Encapsulate(wb); else { c.B = wb; c.Has = true; }
                if (g.Has) g.Bounds.Encapsulate(wb); else { g.Bounds = wb; g.Has = true; }
                AddStandIn(c, m, sc, bucket, pal);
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
            AddStandIn(c, m, scale, bucket, pal);
        }

        void AddStandIn(Cell c, Matrix4x4 m, float scale, int bucket, Palette pal)
        {
            var prop = c.Prop; VenuePropLibrary.Prop light = null; float from = 0f;
            foreach (var (heavy, l, f) in StandIns) if (heavy == prop.Id) { light = Find(l); from = f; break; }
            if (light == null || light.Lods == null || light.Lods.Length == 0 || light.Lods[0].Mesh == null) return;
            bool tree = prop.Kind == VenuePropKind.Conifer;   // trees are matched by height (their unit-height matrices carry it), boats by length
            // tree meshes are unit height and their matrices carry the height, so a stand-in tree is the same matrix; boats are authored in metres, so scale by length
            float num = tree ? 1f : prop.Length, den = tree ? 1f : light.Length;
            if (num <= 0f || den <= 0f) return;
            c.Far ??= new Cell { G = c.G, Prop = light, Bucket = bucket, Pal = pal };   // not in g.Cells / _all: drawn only through c
            c.FarFrom = from; c.FarTo = 0f; foreach (var l in prop.Lods) if (l.Mesh != null) c.FarTo = Mathf.Max(c.FarTo, l.MaxDistance);   // the heavy prop's own draw range
            if (tree) foreach (var l in light.Lods) if (l.Mesh != null) c.FarTo = Mathf.Max(c.FarTo, l.MaxDistance);   // ...or the stand-in's, out to its billboard
            float k = num / den;
            var lm = m * Matrix4x4.Scale(Vector3.one * k);
            var f2 = c.Far; f2.List.Add(lm); f2.Arr = null;
            var mb = light.Lods[0].Mesh.bounds; var wb = new Bounds(lm.MultiplyPoint3x4(mb.center), Vector3.one * (2f * mb.extents.magnitude * scale * k));
            if (f2.Has) f2.B.Encapsulate(wb); else { f2.B = wb; f2.Has = true; }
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
                var baseCol = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : mat.HasProperty("baseColorFactor") ? mat.GetColor("baseColorFactor") : Color.white;   // baseColorFactor: glTFast materials (CdaAstra trees)
                var t = hull ? HullTints[(c.Bucket >> 2) % HullTints.Length] : TintOf(c.Pal, c.Bucket & 3); var col = new Color(baseCol.r * t.r, baseCol.g * t.g, baseCol.b * t.b, baseCol.a);
                b = c.Mpb[lod][sub] = new MaterialPropertyBlock(); b.SetColor("_BaseColor", col); b.SetColor("_Color", col); if (mat.HasProperty("baseColorFactor")) b.SetColor("baseColorFactor", col);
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
                bool near = g.Nearest ? Dist(g.Bounds, cp) < g.NearRange + (g.WasNear ? NearHysteresis : 0f)
                    : g.Far == null || Dist(new Bounds(g.Bounds.center, Vector3.zero), cp) + g.Bounds.extents.magnitude <= g.NearRange;
                g.WasNear = near;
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

        /// <summary>A SetSwitch group that is near stays near this many m past its range (no flicker at the edge).</summary>
        public const float NearHysteresis = 40f;

        /// <summary>SkylineCapture: cells this says yes to are not drawn (the half of the map behind the capture camera).</summary>
        public static System.Func<Bounds, bool> Hide;

        void DrawCell(Cell c, Vector3 cp)
        {
            if (c.List.Count == 0 || (Hide != null && Hide(c.B))) return;
            float d = Dist(c.B, cp);
            if (d < c.MinDist) return;
            if (c.Far != null && d > c.FarFrom) { if (d > c.FarTo) return; d = Dist(c.Far.B, cp); c = c.Far; }   // the light stand-in, same instances, same range
            var lods = c.Prop.Lods; int li = -1;
            for (int i = 0; i < lods.Length; i++) if (lods[i].Mesh != null && d <= lods[i].MaxDistance) { li = i; break; }
            if (li < 0) return;
            var lod = lods[li]; c.Arr ??= c.List.ToArray();
            bool cast = lod.CastShadows && (d <= SmallShadowReach || !IsSmall(c.Prop.Kind));
            int subs = lod.Mesh.subMeshCount;
            for (int s = 0; s < subs; s++)
            {
                var mat = lod.Materials != null && lod.Materials.Length > 0 ? lod.Materials[Mathf.Min(s, lod.Materials.Length - 1)] : null;
                if (mat == null) continue;
                if (c.Prop.Id == "j80_sailboat" && IsSailMaterial(mat)) continue;   // moored: the sails are down (their own submesh / material)
                if (!mat.enableInstancing) mat.enableInstancing = true;
                var rp = new RenderParams(mat) { worldBounds = c.B, shadowCastingMode = cast ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, layer = gameObject.layer, matProps = Block(c, li, s) };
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
