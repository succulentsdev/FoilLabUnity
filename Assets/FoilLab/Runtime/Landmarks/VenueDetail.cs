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
        public static byte[] Load(string id) { var t = Resources.Load<TextAsset>("Skylines/" + id + "-detail"); return t != null ? t.bytes : null; }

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
                    var v = new Vector3[nv]; var n = new Vector3[nv]; var uv = new Vector2[nv]; var c = new Color32[nv];
                    const float q = 1f / 64f;
                    for (int i = 0; i < nv; i++) v[i] = new Vector3(o.x + r.ReadInt16() * q, o.y + r.ReadInt16() * q, -(o.z + r.ReadInt16() * q));   // web -> Unity: z mirrored
                    for (int i = 0; i < nv; i++) { n[i] = new Vector3(r.ReadSByte(), r.ReadSByte(), -r.ReadSByte()) / 127f; r.ReadSByte(); }
                    for (int i = 0; i < nv; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    for (int i = 0; i < nv; i++) c[i] = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
                    int ni = (int)r.ReadUInt32(); var idx = new int[ni];
                    for (int i = 0; i < ni; i += 3) { idx[i] = (int)r.ReadUInt32(); idx[i + 2] = (int)r.ReadUInt32(); idx[i + 1] = (int)r.ReadUInt32(); }   // and the winding flipped
                    var cols = new Color[nv]; for (int i = 0; i < nv; i++) cols[i] = new Color(c[i].r / 63.75f, c[i].g / 63.75f, c[i].b / 63.75f, 1);   // 0..4: tint x texture
                    var mesh = new Mesh { name = $"detail {p} {tex[ti].name}", indexFormat = nv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                    mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetColors(cols); mesh.SetTriangles(idx, 0); mesh.RecalculateBounds();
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
        public static List<(Mesh mesh, int facade)> SplitFacades(Mesh src)
        {
            var v = src.vertices; var nrm = src.normals; var col = src.colors; var idx = src.triangles; int nv = v.Length;
            var pid = new int[nv]; var map = new Dictionary<(int, int, int), int>();
            for (int i = 0; i < nv; i++)
            {
                var key = (Mathf.RoundToInt(v[i].x * 16f), Mathf.RoundToInt(v[i].y * 16f), Mathf.RoundToInt(v[i].z * 16f));
                if (!map.TryGetValue(key, out int q)) map[key] = q = map.Count;
                pid[i] = q;
            }
            int P = map.Count; var par = new int[P]; for (int i = 0; i < P; i++) par[i] = i;
            int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
            for (int t = 0; t < idx.Length; t += 3) { int a = Find(pid[idx[t]]), b = Find(pid[idx[t + 1]]), c = Find(pid[idx[t + 2]]); par[b] = a; par[Find(c)] = a; }
            var minY = new float[P]; var maxY = new float[P]; var minX = new float[P]; var minZ = new float[P];
            for (int i = 0; i < P; i++) { minY[i] = minX[i] = minZ[i] = float.MaxValue; maxY[i] = float.MinValue; }
            for (int i = 0; i < nv; i++)
            {
                int r = Find(pid[i]);
                minY[r] = Mathf.Min(minY[r], v[i].y); maxY[r] = Mathf.Max(maxY[r], v[i].y); minX[r] = Mathf.Min(minX[r], v[i].x); minZ[r] = Mathf.Min(minZ[r], v[i].z);
            }
            const float S = (float)TerrainQueries.S;
            var fac = new int[P]; var tint = new Color[P]; var seen = new bool[P];
            var groups = new Dictionary<int, List<int>>();
            for (int t = 0; t < idx.Length; t += 3)
            {
                int r = Find(pid[idx[t]]);
                if (!seen[r])
                {
                    seen[r] = true; uint h = CityFacades.Hash(minX[r], minZ[r], 0);
                    fac[r] = CityFacades.Pick(Mathf.Max(maxY[r] - Mathf.Max(minY[r], 0f), 0f) / S, h);
                    tint[r] = CityFacades.Tint(h * 2246822519u + 3266489917u, fac[r]);
                }
                if (!groups.TryGetValue(fac[r], out var l)) groups[fac[r]] = l = new List<int>();
                l.Add(t);
            }
            var res = new List<(Mesh, int)>();
            foreach (var kv in groups)
            {
                var remap = new int[nv]; for (int i = 0; i < nv; i++) remap[i] = -1;
                var nvx = new List<Vector3>(); var nn = new List<Vector3>(); var nc = new List<Color>(); var ni = new List<int>();
                foreach (int t in kv.Value)
                    for (int k = 0; k < 3; k++)
                    {
                        int o = idx[t + k];
                        if (remap[o] < 0) { remap[o] = nvx.Count; nvx.Add(v[o]); nn.Add(nrm[o]); nc.Add(kv.Key >= 0 ? tint[Find(pid[o])] : col[o]); }
                        ni.Add(remap[o]);
                    }
                var m = new Mesh { name = src.name + (kv.Key >= 0 ? " f" + kv.Key : ""), indexFormat = IndexFormat.UInt32 };
                m.SetVertices(nvx); m.SetNormals(nn); m.SetColors(nc); m.SetTriangles(ni, 0); m.RecalculateBounds();
                res.Add((m, kv.Key));
            }
            return res;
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
            return cache[key] = m;
        }
    }
}
