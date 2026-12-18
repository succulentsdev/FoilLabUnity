// VenueHouses.cs — single-family houses on a venue's residential OSM footprints (Point Loma first), drawn as GPU-instanced VenuePropLibrary
// House props (the house_mid_v1..v5[b] mid-detail Spanish colonial family, five layouts x two colourways, on every lot big enough to fit one; the plain house_ca_v1..v3 only on the small lots). The footprints are picked by Tools/VenueBake/bake_venue_houses.py into
// Resources/Skylines/<id>-houses.bytes ("FLHO", web frame, world m; see its header). Per house: yaw from the footprint's long side (random
// front end), a non-uniform scale that fits the model to the footprint (clamped), a +-5 % jitter, a wall-paint tint bucket and the variant, all
// from a hash of the footprint, so every run places the same house on the same lot.
// A replaced footprint is never drawn twice: its box in the skyline bake and every OSM2World detail triangle inside it are dropped, and in
// the far field (past NearRange m from a 200 m cell) a plain box on the same footprint stands in for the instanced houses (PropInstancer.SetSwitch).
// Each mid house has a far LOD, its own prop "<id>_far" on the same atlas, drawn from MidRange out to the box hand-off (the mid LOD is drawn out to MidRange).
// Opt-in: nothing changes unless Enabled, the library holds a House prop for the venue and the venue has a houses bake.
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace FoilLab
{
    public sealed class VenueHouses
    {
        /// <summary>Set false to keep the OSM boxes / OSM2World meshes and draw no house props.</summary>
        public static bool Enabled = true;
        // NearRange: the houses draw (instanced, per 200 m cell) out to this far, past it the plain boxes stand in. Each cell's switch distance gets
        // up to NearJitter m added (by cell) so the boxes do not all swap at once; PropInstancer adds NearHysteresis m of hysteresis on top.
        // MidRange: the mid-detail houses draw their mid LOD out to this far (per 200 m cell), past it their "_far" LOD (to NearRange and the box hand-off).
        public const float NearRange = 2000f, NearJitter = 120f, MidRange = 600f, Cell = 200f, Margin = 0.7f;   // world m
        public const string FarSuffix = "_far";
        const float S = (float)TerrainQueries.S;

        public sealed class House { public Vector2 C, Size; public float Yaw; public byte Source; public Vector2[] Foot; public uint Hash; }

        public readonly List<House> Houses = new List<House>();
        readonly Dictionary<(int, int), List<int>> _grid = new Dictionary<(int, int), List<int>>();
        readonly List<Vector2[]> _grown = new List<Vector2[]>();   // footprints grown by Margin, for the triangle / box tests
        Vector2 _min = new Vector2(float.MaxValue, float.MaxValue), _max = new Vector2(float.MinValue, float.MinValue);
        const float GridCell = 40f;

        public static byte[] Load(string id) { var t = Resources.Load<TextAsset>("Skylines/" + id + "-houses"); return t != null ? t.bytes : null; }

        public static VenueHouses Read(byte[] b)
        {
            var r0 = new VenueHouses();
            using (var r = new BinaryReader(new MemoryStream(b)))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "FLHO") throw new InvalidDataException("not a houses bake");
                if (r.ReadUInt32() != 1) throw new InvalidDataException("houses bake version");
                int n = (int)r.ReadUInt32();
                for (int i = 0; i < n; i++)
                {
                    var h = new House { C = new Vector2(r.ReadSingle(), r.ReadSingle()), Yaw = r.ReadSingle() };
                    h.Size = new Vector2(r.ReadSingle(), r.ReadSingle()); h.Source = r.ReadByte();
                    h.Foot = new Vector2[r.ReadUInt16()]; for (int j = 0; j < h.Foot.Length; j++) h.Foot[j] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    h.Hash = Hash(h.C);
                    r0.Add(h);
                }
                if (r.BaseStream.Position != b.Length) throw new InvalidDataException("houses bake: trailing bytes");
            }
            return r0;
        }

        static uint Hash(Vector2 c)
        {
            uint h = (uint)Mathf.RoundToInt(c.x * 8f) * 73856093u ^ (uint)Mathf.RoundToInt(c.y * 8f) * 19349663u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16; return h;
        }

        /// <summary>The houses to draw for a venue, or null when disabled / not baked / the library has no house prop (callers then change nothing).</summary>
        public static VenueHouses For(string venue, List<VenueHeroes.KeepOut> keep)
        {
            if (!Enabled) return null;
            var inst = PropInstancer.Ready; if (inst == null) return null;
            var any = false; foreach (var p in inst.Library.ForVenue(venue, VenuePropKind.House)) if (p.Length > 0f && p.Beam > 0f && p.Lods != null && p.Lods.Length > 0 && p.Lods[0].Mesh != null) { any = true; break; }
            var bytes = Load(venue); if (!any || bytes == null) return null;
            var all = Read(bytes); var v = new VenueHouses();
            foreach (var h in all.Houses) if (keep == null || !VenueHeroes.Inside(keep, h.C)) v.Add(h);
            return v.Houses.Count > 0 ? v : null;
        }

        void Add(House h)
        {
            int idx = Houses.Count; Houses.Add(h);
            var g = new Vector2[h.Foot.Length];
            for (int i = 0; i < g.Length; i++) { var d = h.Foot[i] - h.C; g[i] = h.C + d * (1f + Margin / Mathf.Max(d.magnitude, 1f)); }
            _grown.Add(g);
            var lo = new Vector2(float.MaxValue, float.MaxValue); var hi = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in g) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            _min = Vector2.Min(_min, lo); _max = Vector2.Max(_max, hi);
            for (int x = Mathf.FloorToInt(lo.x / GridCell); x <= Mathf.FloorToInt(hi.x / GridCell); x++)
                for (int z = Mathf.FloorToInt(lo.y / GridCell); z <= Mathf.FloorToInt(hi.y / GridCell); z++)
                {
                    if (!_grid.TryGetValue((x, z), out var l)) _grid[(x, z)] = l = new List<int>();
                    l.Add(idx);
                }
        }

        static bool InPoly(Vector2[] f, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = f.Length - 1; i < f.Length; j = i++)
                if ((f[i].y > p.y) != (f[j].y > p.y) && p.x < (f[j].x - f[i].x) * (p.y - f[i].y) / (f[j].y - f[i].y) + f[i].x) inside = !inside;
            return inside;
        }

        /// <summary>True when the web-frame point lies on (a margin around) a replaced house footprint.</summary>
        public bool Covers(Vector2 p)
        {
            if (p.x < _min.x || p.y < _min.y || p.x > _max.x || p.y > _max.y) return false;
            if (!_grid.TryGetValue((Mathf.FloorToInt(p.x / GridCell), Mathf.FloorToInt(p.y / GridCell)), out var l)) return false;
            foreach (int i in l) if (InPoly(_grown[i], p)) return true;
            return false;
        }

        /// <summary>Indices of skyline boxes standing on a replaced footprint (by the box's centroid).</summary>
        public HashSet<int> SkylineBoxes(List<VenueSkyline.Building> bs)
        {
            var s = new HashSet<int>();
            for (int i = 0; i < bs.Count; i++)
            {
                var f = bs[i].Foot; if (f.Length < 3 || bs[i].Height > 12f || bs[i].MinHeight > 0f) continue;
                var c = Vector2.zero; foreach (var p in f) c += p; c /= f.Length;
                if (Covers(c)) s.Add(i);
            }
            return s;
        }

        /// <summary>Drops the triangles whose centroid is on a replaced footprint from a Unity-frame detail mesh; true when any went.</summary>
        public bool Clip(Mesh m)
        {
            var b = m.bounds; if (b.max.x < _min.x || b.min.x > _max.x || -b.min.z < _min.y || -b.max.z > _max.y) return false;
            var v = MeshIo.Verts(m); var idx = MeshIo.Tris(m); var keep = MeshIo.Keep; keep.Clear();
            for (int t = 0; t < idx.Count; t += 3)
            {
                var c = (v[idx[t]] + v[idx[t + 1]] + v[idx[t + 2]]) / 3f;
                if (Covers(new Vector2(c.x, -c.z))) continue;   // Unity -> web
                keep.Add(idx[t]); keep.Add(idx[t + 1]); keep.Add(idx[t + 2]);
            }
            if (keep.Count == idx.Count) return false;
            m.SetTriangles(keep, 0); m.RecalculateBounds();
            return true;
        }

        /// <summary>World matrix fitting a house prop to a footprint: a model wider than deep (door on the long face) lies its width along the
        /// footprint's long side, the others their depth; 0.7-1.25 fit clamp, +-5 % jitter, random front end, all from the footprint hash.</summary>
        static Matrix4x4 Fit(VenuePropLibrary.Prop prop, House h, float ground)
        {
            float jitter = 0.95f + (h.Hash >> 16 & 255) / 255f * 0.10f, jitter2 = 0.95f + (h.Hash >> 24) / 255f * 0.10f;
            bool wide = prop.Beam > prop.Length * 1.02f;
            float sz, sx;
            if (wide) { sx = Mathf.Clamp(h.Size.x / prop.Beam, 0.7f, 1.25f) * jitter; sz = Mathf.Clamp(h.Size.y / prop.Length, 0.7f, 1.25f) * jitter2; }
            else { sz = Mathf.Clamp(h.Size.x / prop.Length, 0.7f, 1.25f) * jitter; sx = Mathf.Clamp(h.Size.y / prop.Beam, 0.7f, 1.25f) * jitter2; }
            float sy = Mathf.Clamp((sx + sz) * 0.5f, 0.85f, 1.15f);
            float yaw = h.Yaw + ((h.Hash >> 4 & 1) != 0 ? Mathf.PI : 0f);   // which end is the front
            var rot = Quaternion.Euler(0f, (wide ? 0f : 90f) + yaw * Mathf.Rad2Deg, 0f);
            return Matrix4x4.TRS(new Vector3(h.C.x, ground, -h.C.y), rot, new Vector3(sx, sy, sz));
        }

        public enum Mix { Generic, Mid }
        /// <summary>A mid house (about 12.5 x 11 m, ~135 m2) is used where the footprint has at least this area and short side (the 0.7 fit clamp then keeps it inside the lot); smaller lots get a plain house.</summary>
        public const float MidMinArea = 88f, MidMinShort = 7.5f;

        /// <summary>The house family for a footprint: a mid-detail colonial where it fits, else a plain California house (the small-lot fallback).</summary>
        public static Mix Choose(uint hash, float area, float shortSide) => area >= MidMinArea && shortSide >= MidMinShort ? Mix.Mid : Mix.Generic;

        /// <summary>Index (0..count-1) of the mid layout / colourway for a footprint, by hash.</summary>
        public static int PickMid(uint hash, int count) => (int)((hash >> 8) % (uint)count);

        /// <summary>Index of the generic variant for a footprint: equal split by hash among the variants whose own area is at most 1.3x the footprint
        /// (the 0.7-1.25 fit clamp then covers the rest); when none fits, the smallest.</summary>
        public static int PickVariant(uint hash, float footArea, IList<float> modelAreas)
        {
            var fit = new List<int>();
            for (int i = 0; i < modelAreas.Count; i++) if (modelAreas[i] <= footArea * 1.3f) fit.Add(i);
            if (fit.Count == 0) { int best = 0; for (int i = 1; i < modelAreas.Count; i++) if (modelAreas[i] < modelAreas[best]) best = i; return best; }
            return fit[(int)((hash >> 8) % (uint)fit.Count)];
        }

        /// <summary>Registers the instanced houses and each 200 m cell's far-field boxes. add is VenueProps' mesh callback; the box mesh it creates
        /// is a child of the PropInstancer's parent, found by name to switch it off while the cell's houses are drawn. Returns houses placed.</summary>
        public int Place(PropInstancer inst, TerrainQueries q, string venue, System.Action<string, Mesh, float, Material> add)
        {
            var variants = new List<VenuePropLibrary.Prop>(inst.Library.ForVenue(venue, VenuePropKind.House));
            variants.RemoveAll(p => p.Lods == null || p.Lods.Length == 0 || p.Lods[0].Mesh == null || p.Length <= 0f || p.Beam <= 0f);
            if (variants.Count == 0) return 0;
            var mids = variants.FindAll(p => p.Id.StartsWith("house_mid_v") && !p.Id.EndsWith(FarSuffix) && variants.Exists(f => f.Id == p.Id + FarSuffix));
            mids.Sort((x, y) => string.CompareOrdinal(x.Id, y.Id));
            var generic = variants.FindAll(p => p.Id == "house_ca_v1" || p.Id == "house_ca_v2" || p.Id == "house_ca_v3");   // small-lot fallback
            if (generic.Count == 0) generic = variants.FindAll(p => p.Id.StartsWith("house_ca_v"));
            if (generic.Count == 0) generic = variants.FindAll(p => !p.Id.StartsWith("house_mid_v"));   // no plain variants imported: whatever non-mid house props there are
            if (generic.Count == 0) generic = mids;
            var genAreas = generic.ConvertAll(g => g.Length * g.Beam);
            var perCell = new Dictionary<(int, int), List<(Matrix4x4 m, int bucket, VenuePropLibrary.Prop p)>>();
            var farLods = new Dictionary<(int, int), Dictionary<string, (VenuePropLibrary.Prop p, List<Matrix4x4> ms)>>();   // per cell, the far LODs of that cell's mid houses by prop id
            var farBoxes = new Dictionary<(int, int), List<VenueSkyline.Building>>();
            int placed = 0;
            foreach (var h in Houses)
            {
                if (q.IsWater(h.C.x, h.C.y)) continue;
                float gMin = float.MaxValue, gSum = 0;
                foreach (var p in h.Foot) { float y = (float)q.HeightAt(p.x, p.y); gMin = Mathf.Min(gMin, y); gSum += y; }
                float ground = (gSum / h.Foot.Length + gMin) * 0.5f - 0.2f;
                // mix by hash (see Choose): a mid colonial wherever the lot fits one (layout x colourway by hash), else a plain California house
                float area = h.Size.x * h.Size.y;
                var prop = mids.Count > 0 && Choose(h.Hash, area, h.Size.y) == Mix.Mid ? mids[PickMid(h.Hash, mids.Count)]
                    : generic[PickVariant(h.Hash, area, genAreas)];
                var m = Fit(prop, h, ground);
                var key = (Mathf.FloorToInt(h.C.x / Cell), Mathf.FloorToInt(h.C.y / Cell));
                if (!perCell.TryGetValue(key, out var l)) perCell[key] = l = new List<(Matrix4x4, int, VenuePropLibrary.Prop)>();
                l.Add((m, 0, prop));   // no tinted submeshes on these props: one bucket, so one draw call per variant per cell
                var far = prop.Id.StartsWith("house_mid_v") ? variants.Find(p => p.Id == prop.Id + FarSuffix) : null;
                if (far != null)
                {
                    if (!farLods.TryGetValue(key, out var fd)) farLods[key] = fd = new Dictionary<string, (VenuePropLibrary.Prop, List<Matrix4x4>)>();
                    if (!fd.TryGetValue(far.Id, out var fe)) fd[far.Id] = fe = (far, new List<Matrix4x4>());
                    fe.ms.Add(m);   // same matrix: the far LOD shares the mid LOD's frame (origin footprint centre on the ground)
                }
                if (!farBoxes.TryGetValue(key, out var fb)) farBoxes[key] = fb = new List<VenueSkyline.Building>();
                fb.Add(new VenueSkyline.Building { Foot = h.Foot, Height = 6.5f, MinHeight = 0f, Colour = default });
                placed++;
            }
            var host = inst.transform.parent;
            foreach (var kv in perCell)
            {
                string group = "houses " + kv.Key.Item1 + "," + kv.Key.Item2;
                var byProp = new Dictionary<(string, int), (VenuePropLibrary.Prop p, List<Matrix4x4> ms)>();
                foreach (var (m, bucket, p) in kv.Value)
                {
                    var k = (p.Id, bucket);
                    if (!byProp.TryGetValue(k, out var e)) byProp[k] = e = (p, new List<Matrix4x4>());
                    e.ms.Add(m);
                }
                foreach (var e in byProp) inst.AddMatrices(e.Value.p, e.Value.ms, e.Key.Item2, PropInstancer.Palette.Paint, group);
                if (farLods.TryGetValue(kv.Key, out var fd2)) foreach (var fe in fd2.Values) inst.AddMatrices(fe.p, fe.ms, 0, PropInstancer.Palette.Paint, group, MidRange);   // the far LODs: own cells, drawn only from MidRange on
                // far field: the plain boxes, one mesh per skyline chunk, switched off while the cell's houses draw
                var nameBase = "house boxes " + kv.Key.Item1 + "," + kv.Key.Item2; var names = new List<string>(); int n = 0;
                foreach (var (mesh, _) in VenueSkyline.BuildFacades(q, farBoxes[kv.Key], venue, null, false)) { string nm = nameBase + " #" + n++; names.Add(nm); add(nm, mesh, 0.002f, null); }
                if (host != null && names.Count > 0)
                {
                    var gos = new List<GameObject>(); foreach (var nm in names) { var t = host.Find(nm); if (t != null) gos.Add(t.gameObject); }
                    inst.SetSwitch(group, NearRange + NearJitter * ((uint)(kv.Key.Item1 * 73856093 ^ kv.Key.Item2 * 19349663) % 100u) / 100f, near => { foreach (var go in gos) if (go != null && go.activeSelf == near) go.SetActive(!near); });
                }
            }
            return placed;
        }
    }
}
