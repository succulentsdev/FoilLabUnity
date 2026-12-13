// ConiferKit.cs — North Idaho conifers as unit meshes (base at y 0, 1 tall, Unity frame), drawn with the bake's shared tree
// material (Terrain.shader _FL_TREE: vertex colours x per-instance tint) plus this kit's atlas: alpha-clipped needle sprays on
// light bough cards and a bark strip with its normal map on the trunk (_Map / _AlphaClip / _TreeNormal / _FoliageOn, see Apply).
//   Atlas (512 x 512, generated at runtime, no asset): u 0-0.25 bark (opaque; the corner texels are plain white so the bake's
//   uv-less far cones sample an opaque, neutral texel), u 0.25-1 needle sprays: Douglas fir in v 0.5-1, ponderosa tufts in v 0-0.5.
//   Mips keep the needles' alpha coverage, so cards don't thin out to nothing at distance.
// A bough is one card bent along its length and folded into a shallow V (wings hang off the spine), so it reads from the side and
// from below; normals point out from the crown (soft foliage wrap) and the material is drawn double-sided without the normal flip.
//   Douglas fir: dense narrow spire to near the ground, drooping sprays.  Grand fir: narrower and denser.  Ponderosa pine: long bare
//   orange-plated trunk, open rounded crown of upswept boughs ending in long-needle tufts.
// LOD 0 (~300-310 tris, was ~560 as solid fronds) for the near tiles, LOD 1 (~85-95 tris) further out; past that the bake's own low cone stays.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public static class ConiferKit
    {
        public const int Variants = 4;   // 0 Douglas fir, 1 ponderosa pine, 2 grand fir, 3 a second ponderosa
        public const float AlphaCut = 0.5f;
        static readonly Dictionary<int, Mesh> Cache = new Dictionary<int, Mesh>();
        static Texture2D _atlas, _normal;

        // linear vertex colours, in the bake's tree range (the atlas brightness, the material and the instance tint scale them)
        static readonly Color NeedleDeep = new Color(.018f, .038f, .014f), NeedleTip = new Color(.052f, .090f, .030f),
            PineNeedle = new Color(.036f, .062f, .021f), PineTip = new Color(.068f, .106f, .035f),
            FirBark = new Color(.085f, .060f, .045f), PineBark = new Color(.20f, .10f, .052f), PineBarkDark = new Color(.08f, .045f, .028f);

        const float BarkU0 = 0.02f, BarkU1 = 0.23f, CardU0 = 0.25f, FirV = 0.75f, PineV = 0.25f, HalfV = 0.24f;

        /// <summary>Puts the atlas on a tree material: map, alpha cut, normal map, foliage normals, double-sided.</summary>
        public static void Apply(Material m)
        {
            EnsureTextures();
            m.SetTexture("_Map", _atlas); m.SetFloat("_AlphaClip", AlphaCut);
            m.SetVector("_MapUv0", new Vector4(1, 0, 0, 0)); m.SetVector("_MapUv1", new Vector4(0, 1, 0, 0));
            m.SetTexture("_TreeNormal", _normal); m.SetFloat("_FoliageOn", 1);
            m.SetFloat("_Cull", (float)CullMode.Off);
        }

        public static Mesh Unit(int variant, int lod)
        {
            int key = variant * 4 + lod;
            if (Cache.TryGetValue(key, out var m) && m != null) return m;
            m = Build(variant, lod).ToMesh($"conifer v{variant} lod{lod}");
            Cache[key] = m;
            return m;
        }

        static Geo Build(int variant, int lod)
        {
            var g = new Geo(); var rng = new System.Random(9173 + variant * 31 + lod);
            switch (variant) { case 1: case 3: Ponderosa(g, rng, lod); break; case 2: Fir(g, rng, lod, true); break; default: Fir(g, rng, lod, false); break; }
            return g;
        }

        /// <summary>Appends one tree (unit mesh scaled to height h, crown radius scale k, yawed) to merged-mesh lists in the web
        /// frame (CdaProps' Buf: z not yet mirrored), colour multiplied by tint, with the atlas uvs.</summary>
        public static void AppendWeb(List<Vector3> V, List<Vector3> N, List<Color> C, List<Vector2> U, List<int> I, Vector3 basePos, float h, float k, float yaw, int variant, int lod, Color tint)
        {
            var g = Build(variant, lod);
            float cs = Mathf.Cos(yaw), sn = Mathf.Sin(yaw); int i0 = V.Count;
            for (int i = 0; i < g.V.Count; i++)
            {
                var p = g.V[i]; var n = g.N[i];
                float px = p.x * k * h, pz = -p.z * k * h, nx = n.x, nz = -n.z;   // unit (Unity frame) -> web frame: mirror z, then yaw, scale
                V.Add(basePos + new Vector3(px * cs - pz * sn, p.y * h, px * sn + pz * cs));
                N.Add(new Vector3(nx * cs - nz * sn, n.y, nx * sn + nz * cs));
                var c = g.C[i]; C.Add(new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b, 1));
                U.Add(g.U[i]);
            }
            for (int i = 0; i < g.I.Count; i += 3) { I.Add(i0 + g.I[i]); I.Add(i0 + g.I[i + 2]); I.Add(i0 + g.I[i + 1]); }   // the z mirror flips winding
        }

        sealed class Geo
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>(); public readonly List<Color> C = new List<Color>();
            public readonly List<Vector2> U = new List<Vector2>(); public readonly List<int> I = new List<int>();
            public int Vert(Vector3 p, Vector3 n, Color c, Vector2 uv) { V.Add(p); N.Add(n.normalized); C.Add(c); U.Add(uv); return V.Count - 1; }
            public void Tri(int a, int b, int c, Vector3 side)
            {
                if (Vector3.Dot(Vector3.Cross(V[b] - V[a], V[c] - V[a]), side) < 0) { I.Add(a); I.Add(c); I.Add(b); }
                else { I.Add(a); I.Add(b); I.Add(c); }
            }
            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
                m.SetVertices(V); m.SetNormals(N); m.SetColors(C); m.SetUVs(0, U); m.SetTriangles(I, 0); m.RecalculateBounds();
                m.UploadMeshData(false);
                return m;
            }
        }

        static float R01(System.Random r) => (float)r.NextDouble();

        /// <summary>Tapered trunk with the atlas' bark strip wrapped once round it (u) and stretched up it (v).</summary>
        static void Trunk(Geo g, float y1, float r0, float r1, int sides, Color bark, Color foot)
        {
            const int rings = 2; var idx = new int[rings + 1, sides + 1];
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings, y = -0.01f + (y1 + 0.01f) * t, r = Mathf.Lerp(r0, r1, t);
                var c = Color.Lerp(foot, bark, Mathf.Clamp01(t * 2f));
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * 6.2832f / sides; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    idx[j, i] = g.Vert(d * r + Vector3.up * y, d, c, new Vector2(Mathf.Lerp(BarkU0, BarkU1, i / (float)sides), 0.02f + 0.96f * t));
                }
            }
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < sides; i++)
                {
                    float a = (i + 0.5f) * 6.2832f / sides; var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    g.Tri(idx[j, i], idx[j, i + 1], idx[j + 1, i + 1], o); g.Tri(idx[j, i], idx[j + 1, i + 1], idx[j + 1, i], o);
                }
        }

        /// <summary>One bough card: from the trunk at height y, azimuth a, length L, half width w; droop (end drop x L; negative lifts
        /// it), `segs` bends along it; the spray band of the atlas centred on vC.</summary>
        static void Card(Geo g, float y, float a, float L, float droop, float w, int segs, Color inner, Color outer, float crownY, float crownH, float vC)
        {
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); var side = new Vector3(-dir.z, 0, dir.x);
            var ctr = Vector3.up * (crownY + crownH * 0.45f);
            var spine = new int[segs + 1]; var left = new int[segs + 1]; var right = new int[segs + 1];
            for (int s = 0; s <= segs; s++)
            {
                float t = s / (float)segs;
                var p = dir * (0.01f + L * t) + Vector3.up * (y - droop * L * t * t);
                var n = (p - ctr).normalized + Vector3.up * 0.15f;   // crown-out foliage normal, slightly lifted: soft wrap, no black undersides
                var c = Color.Lerp(inner, outer, t); c.a = 1;
                float ww = w * Mathf.Lerp(0.6f, 1f, Mathf.Sqrt(t));
                var hang = Vector3.up * (-ww * 0.45f);   // wings hang off the spine: a shallow V that shows from the side
                float u = Mathf.Lerp(CardU0 + 0.01f, 0.99f, t);
                spine[s] = g.Vert(p, n, c, new Vector2(u, vC));
                left[s] = g.Vert(p + side * ww + hang, n + side * 0.35f, c, new Vector2(u, vC + HalfV));
                right[s] = g.Vert(p - side * ww + hang, n - side * 0.35f, c, new Vector2(u, vC - HalfV));
            }
            for (int s = 0; s < segs; s++)
            {
                g.Tri(spine[s], spine[s + 1], left[s + 1], Vector3.up); g.Tri(spine[s], left[s + 1], left[s], Vector3.up);
                g.Tri(spine[s], right[s + 1], spine[s + 1], Vector3.up); g.Tri(spine[s], right[s], right[s + 1], Vector3.up);
            }
        }

        static void Fir(Geo g, System.Random rng, int lod, bool narrow)
        {
            float R = narrow ? 0.16f : 0.21f, y0 = narrow ? 0.07f : 0.10f, crownH = 1f - y0;
            Trunk(g, 0.88f, 0.020f, 0.005f, lod == 0 ? 6 : 4, FirBark, FirBark * 0.6f);
            int whorls = lod == 0 ? (narrow ? 15 : 14) : 6, per = lod == 0 ? 5 : 3, segs = 1;
            float a0 = R01(rng) * 6.28f;
            for (int k = 0; k < whorls; k++)
            {
                float t = (k + 0.3f * R01(rng)) / whorls, y = y0 + crownH * t * 0.92f;
                float L = R * Mathf.Pow(1f - t, 0.9f) * (0.85f + 0.3f * R01(rng)) + 0.025f;
                a0 += 2.4f;   // golden-angle stagger between whorls
                for (int b = 0; b < per; b++)
                {
                    float a = a0 + b * 6.2832f / per + (R01(rng) - 0.5f) * 0.8f;
                    float l = L * (0.85f + 0.3f * R01(rng));
                    Card(g, y, a, l, (narrow ? 0.28f : 0.38f) * (1f - t * 0.5f), l * (lod == 0 ? 0.6f : 0.7f) + 0.015f, segs, NeedleDeep, NeedleTip, y0, crownH, FirV);
                }
            }
            if (lod == 0) for (int b = 0; b < 3; b++) Card(g, y0 + crownH * 0.94f, a0 + b * 2.09f, 0.05f, 0.6f, 0.025f, 1, NeedleDeep, NeedleTip, y0, crownH, FirV);   // the leader
        }

        static void Ponderosa(Geo g, System.Random rng, int lod)
        {
            float R = 0.22f, y0 = 0.42f + 0.06f * R01(rng), crownH = 1f - y0;
            Trunk(g, 0.88f, 0.030f, 0.008f, lod == 0 ? 7 : 5, PineBark, PineBarkDark);
            int whorls = lod == 0 ? 12 : 6, per = lod == 0 ? 5 : 3, segs = 1;
            float a0 = R01(rng) * 6.28f;
            for (int k = 0; k < whorls; k++)
            {
                float t = (k + 0.4f * R01(rng)) / whorls, y = y0 + crownH * t * 0.9f;
                float L = R * Mathf.Sqrt(Mathf.Max(0.08f, 1f - Mathf.Pow((t - 0.38f) / 0.66f, 2f))) * (0.75f + 0.5f * R01(rng));   // rounded crown, widest low
                a0 += 2.4f;
                for (int b = 0; b < per; b++)
                {
                    if (lod == 0 && R01(rng) < 0.1f) continue;   // open crown: sky through it
                    float a = a0 + b * 6.2832f / per + (R01(rng) - 0.5f) * 1.1f;
                    float l = L * (0.75f + 0.45f * R01(rng));
                    Card(g, y, a, l, -0.22f - 0.12f * R01(rng), l * 0.65f + 0.025f, segs, PineNeedle * 0.75f, PineTip, y0, crownH, PineV);   // upswept, tufted end
                }
            }
            if (lod == 0) for (int b = 0; b < 3; b++) Card(g, 0.94f, a0 + b * 2.09f, 0.06f, -0.4f, 0.035f, 1, PineNeedle, PineTip, y0, crownH, PineV);
        }

        // ---- the atlas -------------------------------------------------------------------------------------------------------------------
        const int Tex = 512;

        static void EnsureTextures()
        {
            if (_atlas != null && _normal != null) return;
            var col = new Color[Tex * Tex]; var hgt = new float[Tex * Tex];
            var rng = new System.Random(5150);
            // bark strip (x 0-127): vertical plates split by dark furrows, cross-checked; the height drives the normal map
            int bw = (int)(Tex * CardU0);
            for (int y = 0; y < Tex; y++)
                for (int x = 0; x < bw; x++)
                {
                    float fx = x / (float)bw, fy = y / (float)Tex;
                    float wob = Mathf.PerlinNoise(fx * 3f, fy * 9f) * 0.35f;
                    float plates = Mathf.Abs(Mathf.Sin((fx * 9f + wob) * Mathf.PI));          // 9 plates round the trunk
                    float cracks = Mathf.Abs(Mathf.Sin((fy * 38f + Mathf.PerlinNoise(fx * 12f, fy * 4f) * 3f) * Mathf.PI));
                    float h = Mathf.Clamp01(Mathf.Pow(plates, 0.35f) * (0.65f + 0.35f * Mathf.Pow(cracks, 0.25f)) + (Mathf.PerlinNoise(fx * 40f, fy * 60f) - 0.5f) * 0.15f);
                    hgt[y * Tex + x] = h;
                    float b = Mathf.Lerp(0.35f, 1.0f, h) * (0.9f + 0.2f * Mathf.PerlinNoise(fx * 20f + 3f, fy * 20f));
                    col[y * Tex + x] = new Color(b, b * 0.95f, b * 0.9f, 1);
                }
            for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) { col[y * Tex + x] = Color.white; hgt[y * Tex + x] = 1; }   // uv (0,0): neutral, opaque
            // needle sprays (x 128-511): transparent background in the needles' own colour (no dark fringe when filtered)
            for (int y = 0; y < Tex; y++) for (int x = bw; x < Tex; x++) col[y * Tex + x] = new Color(0.75f, 0.77f, 0.6f, 0);
            FirSpray(col, rng, bw + 4, Tex - 6, Tex / 2 + 6, Tex - 6);
            PineTufts(col, rng, bw + 4, Tex - 6, 6, Tex / 2 - 6);

            _atlas = new Texture2D(Tex, Tex, TextureFormat.RGBA32, true, false) { name = "ConiferKit needle + bark atlas", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            WriteMips(_atlas, col, true);
            // normal map: bark relief from the height (central differences), flat on the needles
            var nrm = new Color[Tex * Tex];
            for (int y = 0; y < Tex; y++)
                for (int x = 0; x < Tex; x++)
                {
                    if (x >= bw - 1) { nrm[y * Tex + x] = new Color(0.5f, 0.5f, 1, 1); continue; }
                    float H(int xx, int yy) => hgt[Mathf.Clamp(yy, 0, Tex - 1) * Tex + Mathf.Clamp(xx, 0, bw - 2)];
                    float dx = (H(x + 1, y) - H(x - 1, y)) * 2.2f, dy = (H(x, y + 1) - H(x, y - 1)) * 2.2f;
                    var n = new Vector3(-dx, -dy, 1).normalized;
                    nrm[y * Tex + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1);
                }
            _normal = new Texture2D(Tex, Tex, TextureFormat.RGBA32, true, true) { name = "ConiferKit bark normal", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            WriteMips(_normal, nrm, false);
        }

        /// <summary>Anti-aliased stroke: max-composites alpha, colour from the stronger stroke.</summary>
        static void Stroke(Color[] px, Vector2 a, Vector2 b, float r0, float r1, Color c, int xMin, int xMax, int yMin, int yMax)
        {
            float len = Vector2.Distance(a, b); int steps = Mathf.Max(1, Mathf.CeilToInt(len / 0.7f));
            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps; var p = Vector2.Lerp(a, b, t); float r = Mathf.Lerp(r0, r1, t);
                int x0 = Mathf.Max(xMin, Mathf.FloorToInt(p.x - r - 1)), x1 = Mathf.Min(xMax, Mathf.CeilToInt(p.x + r + 1));
                int y0 = Mathf.Max(yMin, Mathf.FloorToInt(p.y - r - 1)), y1 = Mathf.Min(yMax, Mathf.CeilToInt(p.y + r + 1));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), p), al = Mathf.Clamp01(r + 0.5f - d);
                        int i = y * Tex + x; if (al > px[i].a) px[i] = new Color(c.r, c.g, c.b, al);
                    }
            }
        }

        /// <summary>Douglas fir spray: a leaf-shaped mass of flat needle rows (x = along the bough) round a main twig and alternate
        /// side twigs, densely filled so the card reads as foliage, not a fern frond; darker toward the twig (self-shadow).</summary>
        static void FirSpray(Color[] px, System.Random rng, int x0, int x1, int y0, int y1)
        {
            float cy = (y0 + y1) * 0.5f, half = (y1 - y0) * 0.5f, len = x1 - x0;
            float Hw(float t) => half * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp01(Mathf.Pow(t, 0.75f))), 0.6f) * (t < 0.05f ? t / 0.05f : 1f);   // outline
            // the needle mass: short needles scattered through the outline, roughly across the twig direction
            for (int k = 0; k < 5200; k++)
            {
                float t = 0.02f + 0.96f * (float)rng.NextDouble(), hw = Hw(t), vy = ((float)rng.NextDouble() * 2f - 1f) * hw * 0.95f;
                var at = new Vector2(x0 + t * len, cy + vy);
                float side = vy >= 0 ? 1f : -1f, ang = side * (0.9f + 0.5f * (float)rng.NextDouble()) + 0.3f * ((float)rng.NextDouble() - 0.5f);
                float nl = 5.5f + 3.5f * (float)rng.NextDouble();
                float shade = Mathf.Lerp(0.42f, 0.78f, Mathf.Abs(vy) / Mathf.Max(hw, 1f)) * (0.85f + 0.3f * (float)rng.NextDouble());
                Stroke(px, at, at + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * nl, 1.05f, 0.55f, new Color(shade, shade * 1.04f, shade * 0.78f), x0, x1, y0, y1);
            }
            // twigs on top, thin and dark
            var twig = new Color(0.30f, 0.22f, 0.16f);
            Stroke(px, new Vector2(x0, cy), new Vector2(x1 - 10, cy), 2.0f, 0.7f, twig, x0, x1, y0, y1);
            int n = 0;
            for (float s = 14; s < len - 20; s += 18f + 6f * (float)rng.NextDouble(), n++)
            {
                float t = s / len, sg = (n & 1) == 0 ? 1 : -1; var root = new Vector2(x0 + s, cy);
                float a = (35f + 15f * (float)rng.NextDouble()) * Mathf.Deg2Rad; var tip = root + new Vector2(Mathf.Cos(a), sg * Mathf.Sin(a)) * Hw(t + 0.06f) * 1.1f;
                Stroke(px, root, tip, 0.9f, 0.45f, twig, x0, x1, y0, y1);
            }
        }

        /// <summary>Ponderosa: a bare twig ending in a burst of long needles, smaller tufts part-way along.</summary>
        static void PineTufts(Color[] px, System.Random rng, int x0, int x1, int y0, int y1)
        {
            float cy = (y0 + y1) * 0.5f, half = (y1 - y0) * 0.5f, len = x1 - x0;
            var twig = new Color(0.36f, 0.26f, 0.18f);
            Stroke(px, new Vector2(x0, cy), new Vector2(x0 + len * 0.82f, cy - 4), 3f, 1.6f, twig, x0, x1, y0, y1);
            void Tuft(Vector2 c, float rad, int count)
            {
                for (int i = 0; i < count; i++)
                {
                    float a = ((float)rng.NextDouble() - 0.5f) * 3.4f;   // forward-facing burst, +-97 deg
                    float l = rad * (0.6f + 0.4f * (float)rng.NextDouble());
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); var bend = new Vector2(0, (float)rng.NextDouble() - 0.5f) * 0.25f * l;
                    float gg = 0.5f + 0.3f * (float)rng.NextDouble();
                    var mid = c + d * l * 0.5f + bend * 0.5f;
                    Stroke(px, c, mid, 1.3f, 1.1f, new Color(gg, gg, gg * 0.78f), x0, x1, y0, y1);
                    Stroke(px, mid, c + d * l + bend, 1.1f, 0.55f, new Color(gg * 1.05f, gg * 1.05f, gg * 0.8f), x0, x1, y0, y1);
                }
            }
            Tuft(new Vector2(x0 + len * 0.80f, cy - 4), Mathf.Min(half * 0.95f, len * 0.3f), 420);
            Tuft(new Vector2(x0 + len * 0.58f, cy - 3), half * 0.85f, 300);
            Tuft(new Vector2(x0 + len * 0.36f, cy - 2), half * 0.7f, 220);
            Tuft(new Vector2(x0 + len * 0.16f, cy), half * 0.5f, 120);
        }

        /// <summary>Box-filtered mip chain; with keepCoverage the alpha of each level is rescaled so the share of texels past the cut
        /// matches level 0 (needle cards keep their density at distance), and colour is coverage-weighted (no dark halos).</summary>
        static void WriteMips(Texture2D t, Color[] lvl0, bool keepCoverage)
        {
            int w = Tex; var cur = lvl0;
            float cov0 = 0; if (keepCoverage) { foreach (var c in lvl0) if (c.a > AlphaCut) cov0++; cov0 /= lvl0.Length; }
            for (int mip = 0; mip < t.mipmapCount; mip++)
            {
                var outp = cur;
                if (keepCoverage && mip > 0)
                {
                    float lo = 0.5f, hi = 6f;
                    for (int it = 0; it < 14; it++)
                    {
                        float k = (lo + hi) * 0.5f; int n = 0; foreach (var c in cur) if (c.a * k > AlphaCut) n++;
                        if (n / (float)cur.Length < cov0) lo = k; else hi = k;
                    }
                    float ks = (lo + hi) * 0.5f; outp = new Color[cur.Length];
                    for (int i = 0; i < cur.Length; i++) { var c = cur[i]; outp[i] = new Color(c.r, c.g, c.b, Mathf.Clamp01(c.a * ks)); }
                }
                t.SetPixels(outp, mip);
                if (w == 1) break;
                int nw = w / 2; var next = new Color[nw * nw];
                for (int y = 0; y < nw; y++)
                    for (int x = 0; x < nw; x++)
                    {
                        Color a = cur[(2 * y) * w + 2 * x], b = cur[(2 * y) * w + 2 * x + 1], c = cur[(2 * y + 1) * w + 2 * x], d = cur[(2 * y + 1) * w + 2 * x + 1];
                        float sa = a.a + b.a + c.a + d.a;
                        var rgb = sa > 1e-4f && keepCoverage ? (a * a.a + b * b.a + c * c.a + d * d.a) / sa : (a + b + c + d) * 0.25f;
                        next[y * nw + x] = new Color(rgb.r, rgb.g, rgb.b, sa * 0.25f);
                    }
                cur = next; w = nw;
            }
            t.Apply(false, true);
        }
    }
}
