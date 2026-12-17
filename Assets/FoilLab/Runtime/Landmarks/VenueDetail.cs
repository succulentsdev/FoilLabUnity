// VenueDetail.cs — a venue's detailed downtown: OSM2World building meshes (setbacks, stepped tops, window decals) baked by
// Tools/VenueBake/bake_venue_detail.py into Resources/Skylines/<id>-detail.bytes ("FLDT", see the bake's docstring) with its
// textures under Resources/Skylines/Detail. Each part is one chunk x one texture; the bake lists the box-skyline (FLSK) footprints
// it covers so VenueSkyline drops those boxes, and towers OSM2World could not build keep theirs.
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public static class VenueDetail
    {
        public sealed class Part { public Mesh Mesh; public string Texture; public bool Overlay; }
        public sealed class Detail { public int SkylineBytes; public HashSet<int> Covered = new HashSet<int>(); public List<Part> Parts = new List<Part>(); }

        /// <summary>Resources/Skylines/&lt;id&gt;-detail bytes, or null.</summary>
        public static byte[] Load(string id)
        {
            var t = Resources.Load<TextAsset>("Skylines/" + id + "-detail"); if (t == null) return null;
            var b = t.bytes; Resources.UnloadAsset(t);   // the asset's own native copy (tens of MB) is not needed once the bytes are out; the next load reads it again
            return b;
        }

        /// <summary>Meshes in the Unity frame (z mirrored, winding flipped); colours are linear albedo tints over the texture.</summary>
        public static Detail Read(byte[] b)
        {
            var d = new Detail();
            using (var r = new BinaryReader(new MemoryStream(b)))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "FLDT") throw new InvalidDataException("not a detail bake");
                if (r.ReadUInt32() != 1) throw new InvalidDataException("detail bake version");
                d.SkylineBytes = (int)r.ReadUInt32();
                int nc = (int)r.ReadUInt32(); for (int i = 0; i < nc; i++) d.Covered.Add((int)r.ReadUInt32());
                int nt = (int)r.ReadUInt32(); var tex = new (string name, bool overlay)[nt];
                for (int i = 0; i < nt; i++) tex[i] = (Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16())), r.ReadByte() != 0);
                int np = (int)r.ReadUInt32();
                for (int p = 0; p < np; p++)
                {
                    int ti = r.ReadUInt16(); var o = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); int nv = (int)r.ReadUInt32();
                    // bulk: straight from the bake's bytes (little-endian) into MeshIo's interleaved scratch, one vertex buffer upload, no per-channel arrays
                    const float q = 1f / 64f;
                    var vs = MeshIo.ScratchCUv(nv);
                    int at = (int)r.BaseStream.Position;
                    var pos = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(new System.ReadOnlySpan<byte>(b, at, nv * 6)); at += nv * 6;
                    for (int i = 0; i < nv; i++) vs[i].P = new Vector3(o.x + pos[3 * i] * q, o.y + pos[3 * i + 1] * q, -(o.z + pos[3 * i + 2] * q));   // web -> Unity: z mirrored
                    for (int i = 0, k = at; i < nv; i++, k += 4) vs[i].N = new Vector3((sbyte)b[k], (sbyte)b[k + 1], -(sbyte)b[k + 2]) / 127f;
                    at += nv * 4;
                    var uv = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Vector2>(new System.ReadOnlySpan<byte>(b, at, nv * 8)); at += nv * 8;
                    for (int i = 0; i < nv; i++) vs[i].UV = uv[i];
                    for (int i = 0, k = at; i < nv; i++, k += 4) vs[i].C = new Color(b[k] / 63.75f, b[k + 1] / 63.75f, b[k + 2] / 63.75f, 1);   // 0..4: tint x texture
                    at += nv * 4;
                    r.BaseStream.Position = at;
                    int ni = (int)r.ReadUInt32(); at = (int)r.BaseStream.Position;
                    var src = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(new System.ReadOnlySpan<byte>(b, at, ni * 4)); var idx = MeshIo.ScratchIdx(ni);
                    for (int i = 0; i < ni; i += 3) { idx[i] = src[i]; idx[i + 1] = src[i + 2]; idx[i + 2] = src[i + 1]; }   // and the winding flipped
                    r.BaseStream.Position = at + ni * 4;
                    var mesh = MeshIo.CreateCUv($"detail {p} {tex[ti].name}", nv, ni, nv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16);
                    d.Parts.Add(new Part { Mesh = mesh, Texture = tex[ti].name, Overlay = tex[ti].overlay });
                }
                if (r.BaseStream.Position != b.Length) throw new InvalidDataException("detail bake: trailing bytes");
            }
            return d;
        }

        /// <summary>Wall textures the facade pipeline replaces: OSM2World's plaster / concrete / glass-facade / brick / metal cladding and untextured coloured walls.</summary>
        public static bool IsFacadePart(Part p)
        {
            if (p.Overlay) return false;
            string t = p.Texture ?? "";
            return t.Length == 0 || t.Contains("Plaster") || t.Contains("Concrete") || t.Contains("Facade") || t.Contains("Bricks") || t.Contains("Metal0");
        }

        /// <summary>The OSM2World window decals: dropped for buildings that take a facade set, since the set carries its own windows.</summary>
        public static bool IsWindowOverlay(Part p) => p.Overlay && (p.Texture ?? "").Contains("Windows");

        /// <summary>Splits a detail part into one mesh per CityFacadeLibrary set. Buildings are found as connected components of the mesh (corners
        /// weld to 6 cm), and each takes a set from its own height and position, so a building never changes facade mid-wall. Walls get a +-10 %
        /// tint in the vertex colour (the shader draws roofs flat gravel x that tint). A building with no set (-1) keeps the bake's colours.</summary>
        /// <summary>A vertex's weld cell (1/16 m) packed in a long: 21 bits a coordinate, +-65 km.</summary>
        internal static long WeldKey(Vector3 p)
        {
            long q(float a) => (Mathf.Clamp(Mathf.RoundToInt(a * 16f), -1048575, 1048575) + 1048576L) & 0x1FFFFF;
            return (q(p.x) << 42) | (q(p.y) << 21) | q(p.z);
        }

        public static List<(Mesh mesh, int facade, int bucket, Color glass)> SplitFacades(Mesh src, GeoFrame? downtown = null, List<Bounds> skinned = null)
        {   // downtown != null: only palette towers (DowntownPalette.Tower) take a set (glass / punched by palette, tint = Tint x Mul(albedo), glass retinted per bucket); the rest keep the bake's colours (-1).
            // Their footprints go to skinned so the window decals over them can be dropped (DropOverlayIn).
            var v = MeshIo.Verts(src); var nrm = MeshIo.Normals(src); var col = MeshIo.Colors(src); var idx = MeshIo.Tris(src); int nv = v.Count;   // shared read-back lists: nothing below calls another MeshIo reader
            var pid = new int[nv]; var map = new Dictionary<long, int>(nv);
            for (int i = 0; i < nv; i++)
            {
                long key = WeldKey(v[i]);   // packed long, not a (int, int, int) tuple: much faster to hash in Mono
                if (!map.TryGetValue(key, out int q)) map[key] = q = map.Count;
                pid[i] = q;
            }
            int P = map.Count; var par = new int[P]; for (int i = 0; i < P; i++) par[i] = i;
            int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
            for (int t = 0; t < idx.Count; t += 3) { int a = Find(pid[idx[t]]), b = Find(pid[idx[t + 1]]), c = Find(pid[idx[t + 2]]); par[b] = a; par[Find(c)] = a; }
            var minY = new float[P]; var maxY = new float[P]; var minX = new float[P]; var minZ = new float[P];
            var maxX = new float[P]; var maxZ = new float[P]; var sx = new float[P]; var sz = new float[P]; var cnt = new int[P];
            for (int i = 0; i < P; i++) { minY[i] = minX[i] = minZ[i] = float.MaxValue; maxY[i] = maxX[i] = maxZ[i] = float.MinValue; }
            for (int i = 0; i < nv; i++)
            {
                int r = Find(pid[i]);
                minY[r] = Mathf.Min(minY[r], v[i].y); maxY[r] = Mathf.Max(maxY[r], v[i].y); minX[r] = Mathf.Min(minX[r], v[i].x); minZ[r] = Mathf.Min(minZ[r], v[i].z);
                maxX[r] = Mathf.Max(maxX[r], v[i].x); maxZ[r] = Mathf.Max(maxZ[r], v[i].z); sx[r] += v[i].x; sz[r] += v[i].z; cnt[r]++;
            }
            const float S = (float)TerrainQueries.S;
            var fac = new int[P]; var tint = new Color[P]; var seen = new bool[P]; var bkt = new int[P]; var gl = new Color[P];
            var groups = new Dictionary<(int, int), List<int>>();
            for (int t = 0; t < idx.Count; t += 3)
            {
                int r = Find(pid[idx[t]]);
                if (!seen[r])
                {
                    seen[r] = true; uint h = CityFacades.Hash(minX[r], minZ[r], 0); float rh = Mathf.Max(maxY[r] - Mathf.Max(minY[r], 0f), 0f) / S;
                    bkt[r] = -1;
                    if (downtown.HasValue)
                    {
                        fac[r] = -1;
                        var web = new Vector2(sx[r] / cnt[r], -sz[r] / cnt[r]);
                        if (DowntownPalette.Tower(downtown.Value, web, rh, (uint)Mathf.RoundToInt(minY[r] * 4f), out var pal, out bool isGlass, out int pb, out var pbase)
                            && (fac[r] = CityFacades.PickTower(isGlass, rh, h)) >= 0)
                        {
                            tint[r] = CityFacades.Tint(h * 2246822519u + 3266489917u, fac[r]) * DowntownPalette.Mul(pal); tint[r].a = 1f;
                            if (isGlass) { bkt[r] = pb; gl[r] = pbase; } else bkt[r] = 0;
                            skinned?.Add(new Bounds(new Vector3((minX[r] + maxX[r]) * .5f, (minY[r] + maxY[r]) * .5f, (minZ[r] + maxZ[r]) * .5f), new Vector3(maxX[r] - minX[r], maxY[r] - minY[r], maxZ[r] - minZ[r])));
                        }
                    }
                    else { fac[r] = CityFacades.Pick(rh, h); tint[r] = CityFacades.Tint(h * 2246822519u + 3266489917u, fac[r]); }
                }
                var gk = (fac[r], bkt[r]);
                if (!groups.TryGetValue(gk, out var l)) groups[gk] = l = new List<int>();
                l.Add(t);
            }
            var res = new List<(Mesh, int, int, Color)>();
            var remap = new int[nv]; for (int i = 0; i < nv; i++) remap[i] = -1;   // one table for every group: a group clears only the entries it set
            var nvx = new List<Vector3>(); var nn = new List<Vector3>(); var nc = new List<Color>(); var ni = new List<int>(); var used = new List<int>();
            foreach (var kv in groups)
            {
                nvx.Clear(); nn.Clear(); nc.Clear(); ni.Clear(); used.Clear();
                int kf = kv.Key.Item1, kb = kv.Key.Item2; Color kg = default;
                foreach (int t in kv.Value) { if (kb > 0) { kg = gl[Find(pid[idx[t]])]; break; } }
                foreach (int t in kv.Value)
                    for (int k = 0; k < 3; k++)
                    {
                        int o = idx[t + k];
                        if (remap[o] < 0) { remap[o] = nvx.Count; used.Add(o); nvx.Add(v[o]); nn.Add(nrm[o]); nc.Add(kf >= 0 ? tint[Find(pid[o])] : col[o]); }
                        ni.Add(remap[o]);
                    }
                var m = MeshIo.CreateC(src.name + (kf >= 0 ? " f" + kf : ""), nvx, nn, nc, ni);
                for (int i = 0; i < used.Count; i++) remap[used[i]] = -1;
                res.Add((m, kf, kb, kg));
            }
            return res;
        }

        /// <summary>Removes the triangles of an overlay mesh (window decals, 4 cm proud of the wall) whose centre lies inside any skinned building's bounds. True when anything was removed.</summary>
        public static bool DropOverlayIn(Mesh m, List<Bounds> skinned)
        {
            if (skinned == null || skinned.Count == 0) return false;
            var v = MeshIo.Verts(m); var idx = MeshIo.Tris(m); var keep = MeshIo.Keep; keep.Clear(); var bb = new Bounds[skinned.Count];
            for (int i = 0; i < bb.Length; i++) { bb[i] = skinned[i]; bb[i].Expand(new Vector3(0.6f, 0.2f, 0.6f)); }
            for (int t = 0; t < idx.Count; t += 3)
            {
                var c = (v[idx[t]] + v[idx[t + 1]] + v[idx[t + 2]]) / 3f; bool drop = false;
                for (int i = 0; i < bb.Length && !drop; i++) drop = bb[i].Contains(c);
                if (!drop) { keep.Add(idx[t]); keep.Add(idx[t + 1]); keep.Add(idx[t + 2]); }
            }
            if (keep.Count == idx.Count) return false;
            m.SetTriangles(keep, 0); m.RecalculateBounds(); return true;
        }

        /// <summary>A material per texture from the props material: vertex-colour tint x the texture; window decals alpha-clip
        /// and draw no depth or shadow (they sit 4 cm proud of their wall).</summary>
        public static Material Material(Material baseMat, Part p, Dictionary<string, Material> cache)
        {
            string key = p.Texture + (p.Overlay ? "#o" : "");
            if (cache.TryGetValue(key, out var m)) return m;
            m = new Material(baseMat) { name = "detail " + key };
            m.SetFloat("_VertexColors", 1); m.SetColor("_BaseColor", Color.white); m.SetFloat("_Cull", (float)CullMode.Off);   // OSM2World roofs and walls are single sided either way
            if (!string.IsNullOrEmpty(p.Texture))
            {
                var t = Resources.Load<Texture2D>("Skylines/Detail/" + p.Texture);
                if (t == null) Debug.LogWarning("VenueDetail: missing texture " + p.Texture); else m.SetTexture("_Map", t);
            }
            if (p.Overlay) { m.SetFloat("_AlphaClip", 0.5f); m.SetShaderPassEnabled("DepthForwardOnly", false); m.SetShaderPassEnabled("ShadowCaster", false); }
            if (IsWindowOverlay(p)) { m.SetFloat("_WindowGlass", 1f); m.SetFloat("_EnvIntensity", 1f); }   // panes reflect the sky and catch the sun (Terrain.shader); frames stay matte
            return cache[key] = m;
        }
    }
}
