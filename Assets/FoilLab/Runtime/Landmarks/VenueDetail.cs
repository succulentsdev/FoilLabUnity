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
            if (p.Overlay) { m.SetFloat("_AlphaClip", 0.5f); m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("ShadowCaster", false); }
            return cache[key] = m;
        }
    }
}
