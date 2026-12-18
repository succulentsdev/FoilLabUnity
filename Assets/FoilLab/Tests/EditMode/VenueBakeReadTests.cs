// VenueBakeReadTests.cs — the bulk bake readers (VenueHeroes.Read, VenueDetail.Read) and MeshIo's one-pass mesh creation give exactly what the
// old element-wise BinaryReader / SetVertices path gave, on small synthetic buffers in the same formats.
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab.Tests
{
    public class VenueBakeReadTests
    {
        static void Str(BinaryWriter w, string s) { var b = Encoding.UTF8.GetBytes(s); w.Write((ushort)b.Length); w.Write(b); }

        [TestCase(1u)]
        [TestCase(2u)]
        public void HeroBakeBulkReadMatchesElementwise(uint ver)
        {
            var rnd = new System.Random(7); float F() => (float)(rnd.NextDouble() * 200 - 100);
            var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("FLHS")); w.Write(ver);
            if (ver == 1) w.Write((byte)2); else w.Write((ushort)2);
            for (int h = 0; h < 2; h++)
            {
                Str(w, "hero " + h); w.Write(32.7 + h); w.Write(-117.1 - h); w.Write(F()); w.Write(F()); w.Write(F()); w.Write((byte)(h & 1));
                w.Write((byte)2);
                for (int g = 0; g < 2; g++)
                {
                    Str(w, g == 0 ? "stone" : "glass"); int nv = 5 + g * 3; w.Write((uint)nv);
                    for (int i = 0; i < nv * 6; i++) w.Write(F());
                    int ni = 9 + g * 3; w.Write((uint)ni); for (int i = 0; i < ni; i++) w.Write((uint)(i % nv));
                }
            }
            var bytes = ms.ToArray();
            var got = VenueHeroes.Read(bytes);
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                r.ReadBytes(4); r.ReadUInt32(); int nh = ver == 1 ? r.ReadByte() : r.ReadUInt16();
                Assert.AreEqual(nh, got.Count);
                for (int h = 0; h < nh; h++)
                {
                    var hero = got[h];
                    Assert.AreEqual(Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16())), hero.Name);
                    Assert.AreEqual(r.ReadDouble(), hero.Lat); Assert.AreEqual(r.ReadDouble(), hero.Lon);
                    Assert.AreEqual(r.ReadSingle(), hero.Heading); Assert.AreEqual(r.ReadSingle(), hero.KeepX); Assert.AreEqual(r.ReadSingle(), hero.KeepY);
                    Assert.AreEqual(r.ReadByte() != 0, hero.OnWater);
                    int ng = r.ReadByte(); Assert.AreEqual(ng, hero.Groups.Count);
                    for (int g = 0; g < ng; g++)
                    {
                        var gr = hero.Groups[g];
                        Assert.AreEqual(Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16())), gr.Name);
                        int nv = (int)r.ReadUInt32(); Assert.AreEqual(nv, gr.P.Length); Assert.AreEqual(nv, gr.N.Length);
                        for (int i = 0; i < nv; i++)
                        {
                            Assert.AreEqual(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), gr.P[i]);
                            Assert.AreEqual(new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()), gr.N[i]);
                        }
                        int ni = (int)r.ReadUInt32(); Assert.AreEqual(ni, gr.I.Length);
                        for (int i = 0; i < ni; i++) Assert.AreEqual((int)r.ReadUInt32(), gr.I[i]);
                    }
                }
            }
        }

        [TestCase(40)]    // 16-bit indices
        [TestCase(70000)] // 32-bit indices
        public void DetailBakeBulkReadMatchesElementwise(int nv)
        {
            var rnd = new System.Random(11);
            var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            w.Write(Encoding.ASCII.GetBytes("FLDT")); w.Write(1u); w.Write(123u);
            w.Write(2u); w.Write(4u); w.Write(9u);                       // covered skyline indices
            w.Write(1u); Str(w, "Plaster002"); w.Write((byte)0);         // one texture
            w.Write(1u);                                                  // one part
            w.Write((ushort)0); w.Write(10.5f); w.Write(-3.25f); w.Write(77f); w.Write((uint)nv);
            var pos = new short[nv * 3]; var nrm = new sbyte[nv * 3]; var uv = new float[nv * 2]; var col = new byte[nv * 4];
            for (int i = 0; i < pos.Length; i++) { pos[i] = (short)rnd.Next(-30000, 30000); w.Write(pos[i]); }
            for (int i = 0; i < nv; i++) { for (int k = 0; k < 3; k++) { nrm[i * 3 + k] = (sbyte)rnd.Next(-127, 128); w.Write(nrm[i * 3 + k]); } w.Write((sbyte)0); }
            for (int i = 0; i < uv.Length; i++) { uv[i] = (float)rnd.NextDouble() * 8; w.Write(uv[i]); }
            for (int i = 0; i < col.Length; i++) { col[i] = (byte)rnd.Next(0, 256); w.Write(col[i]); }
            int ni = 30; var idx = new int[ni]; w.Write((uint)ni);
            for (int i = 0; i < ni; i++) { idx[i] = rnd.Next(0, nv); w.Write((uint)idx[i]); }
            var d = VenueDetail.Read(ms.ToArray());
            Assert.AreEqual(1, d.Parts.Count); Assert.AreEqual(2, d.Covered.Count); Assert.AreEqual(123, d.SkylineBytes);
            var m = d.Parts[0].Mesh;
            Assert.AreEqual(nv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16, m.indexFormat);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>(); var c = new List<Color>(); var t = new List<int>();
            m.GetVertices(v); m.GetNormals(n); m.GetUVs(0, u); m.GetColors(c); m.GetTriangles(t, 0);
            Assert.AreEqual(nv, v.Count); Assert.AreEqual(nv, n.Count); Assert.AreEqual(nv, u.Count); Assert.AreEqual(nv, c.Count);
            var o = new Vector3(10.5f, -3.25f, 77f); const float q = 1f / 64f;
            for (int i = 0; i < nv; i++)
            {
                Assert.AreEqual(new Vector3(o.x + pos[3 * i] * q, o.y + pos[3 * i + 1] * q, -(o.z + pos[3 * i + 2] * q)), v[i]);
                Assert.AreEqual(new Vector3(nrm[3 * i], nrm[3 * i + 1], -nrm[3 * i + 2]) / 127f, n[i]);
                Assert.AreEqual(new Vector2(uv[2 * i], uv[2 * i + 1]), u[i]);
                Assert.AreEqual(new Color(col[4 * i] / 63.75f, col[4 * i + 1] / 63.75f, col[4 * i + 2] / 63.75f, 1), c[i]);
            }
            Assert.AreEqual(ni, t.Count);
            for (int i = 0; i < ni; i += 3) { Assert.AreEqual(idx[i], t[i]); Assert.AreEqual(idx[i + 2], t[i + 1]); Assert.AreEqual(idx[i + 1], t[i + 2]); }   // winding flipped
            Object.DestroyImmediate(m);
        }

        [Test]
        public void MeshIoCreateMatchesSetVerticesPath()
        {
            var v = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 2, 0), new Vector3(0, 0, 3) };
            var n = new List<Vector3> { Vector3.back, Vector3.back, Vector3.back, Vector3.up };
            var c = new List<Color> { new Color(.1f, .2f, .3f, 1), new Color(2.5f, 1, 0, 1), new Color(0, 0, 4, .5f), Color.white };
            var idx = new List<int> { 0, 1, 2, 0, 2, 3 };
            var a = MeshIo.CreateC("a", v, n, c, idx);
            var b = new Mesh { indexFormat = IndexFormat.UInt32 }; b.SetVertices(v); b.SetNormals(n); b.SetColors(c); b.SetTriangles(idx, 0); b.RecalculateBounds();
            var av = new List<Vector3>(); var an = new List<Vector3>(); var ac = new List<Color>(); var ai = new List<int>();
            a.GetVertices(av); a.GetNormals(an); a.GetColors(ac); a.GetTriangles(ai, 0);
            CollectionAssert.AreEqual(v, av); CollectionAssert.AreEqual(n, an); CollectionAssert.AreEqual(c, ac); CollectionAssert.AreEqual(idx, ai);
            Assert.AreEqual(b.bounds, a.bounds); Assert.AreEqual(b.GetVertexAttributeFormat(VertexAttribute.Color), a.GetVertexAttributeFormat(VertexAttribute.Color));
            Object.DestroyImmediate(a); Object.DestroyImmediate(b);
        }
    }
}
