// CdaProps.cs — Lake Coeur d'Alene's waterfront rebuilt from real data (CdaCity: OSM footprints + lidar heights, piers, beaches, woods,
// islets, golf), built at load by LakeShoreProps and drawn with a handful of shared materials, merged per 500 m chunk with LODGroup culling:
//  - buildings: North Idaho houses in cedar / timber / slate / off-white siding under pitched shingle roofs (vertex colour), downtown and
//    NIC in red brick and cream stucco, condo towers and the resort in warm precast with dark low-metal glass (CityFacades sets with a CDA
//    palette: one material per set, never per building). Walls start 1.5 m below the lowest ground sample (no floating on slopes).
//  - the Coeur d'Alene Resort: the Blender hero (Tools/VenueBake/blender_cda_resort.py: cream stucco bays stepping up to the 18-storey
//    core, white balcony stacks, terracotta gables, dormers and chimneys) on the OSM tower footprint, on a lakeside podium / conference
//    wing under a terracotta mansard; downtown storefronts (dark glass, canvas awnings) on the street walls;
//  - docks: OSM piers (the floating boardwalk round the resort marina, its slip rows with finger slips and moored boats, the city, NIC and
//    Silver Beach docks) on dark pilings, and T / straight private docks off the homes east of Tubbs Hill, square to the shore; the resort
//    marina kit (Tools/VenueBake/blender_cda_marina.py): blue peaked canvas covers down the inner slip rows, terracotta-roofed kiosks at
//    the boardwalk corners, two-deck tour boats at the plaza dock;
//  - the floating green east of Tubbs Hill (turf island, white sand bunkers, flagstick), Kid Island and other islets the DEM leaves as water;
//  - North Idaho conifers (ponderosa pine, Douglas fir) in the OSM woods, on Tubbs Hill and the islands, only where the bake's forest has no
//    tree, never in water, on beaches, docks or buildings; dark granite outcrops along Tubbs Hill's water edge; light sand on the OSM beaches
//    outside the bake's NIC / City Beach drape.
// Frames: authored in the web frame (x, z; world m = real x 0.7), written to Unity with z mirrored and the winding flipped.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public static class CdaProps
    {
        const float S = (float)TerrainQueries.S, Chunk = 500f, Skirt = 1.5f;
        public delegate void Adder(string name, Mesh mesh, float lodThreshold, Material mat, bool castShadows);
        static SurfaceMesh _planks;
        public static int BuildingCount, DockCount, PrivateDockCount, SlipCount, BoatCount, TreeCount, IsletCount, CoverCount, KioskCount, TourBoatCount, StorefrontCount;

        // ---- palette (linear) ------------------------------------------------------------------------------------------------------------
        static readonly Color[] Siding = { new Color(.16f, .09f, .05f), new Color(.25f, .16f, .09f), new Color(.20f, .21f, .22f), new Color(.60f, .58f, .53f),
            new Color(.22f, .24f, .19f), new Color(.52f, .46f, .35f), new Color(.13f, .14f, .15f), new Color(.38f, .30f, .21f) };   // cedar, timber, slate, off-white, sage, cream, charcoal, tan
        static readonly Color[] Shingle = { new Color(.045f, .045f, .05f), new Color(.085f, .062f, .048f), new Color(.11f, .11f, .12f), new Color(.05f, .085f, .07f) };
        static readonly Color UtilWall = new Color(.30f, .29f, .27f), UtilRoof = new Color(.10f, .10f, .10f), Copper = new Color(.30f, .15f, .08f), CopperDark = new Color(.16f, .08f, .045f),
            Deck = new Color(.33f, .24f, .16f), DeckBoardwalk = new Color(.34f, .30f, .25f), DeckSide = new Color(.11f, .075f, .05f), Piling = new Color(.10f, .068f, .042f),
            Float = new Color(.12f, .12f, .115f), Cleat = new Color(.55f, .55f, .53f), Gelcoat = new Color(.62f, .62f, .60f), Canvas = new Color(.03f, .06f, .13f),
            Turf = new Color(.06f, .17f, .035f), GreenTurf = new Color(.10f, .26f, .05f), Bunker = new Color(.72f, .68f, .58f), Pole = new Color(.8f, .8f, .78f), Flag = new Color(.55f, .03f, .02f),
            Sand = new Color(.58f, .50f, .36f), Granite = new Color(.075f, .072f, .07f), IsletRock = new Color(.12f, .115f, .11f), ForestFloor = new Color(.06f, .055f, .035f),
            Bark = new Color(.07f, .045f, .03f);

        // ---- CDA facade materials: one per look, made from the packed CityPBR sets ------------------------------------------------------
        static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
        static Material Facade(Material baseMat, string look)
        {
            if (baseMat == null || CityFacades.Library == null) return null;
            if (Mats.TryGetValue(look, out var have) && have != null) return have;
            string set; Color stone, glass; float refl = 0.5f; Vector4 pbr;
            switch (look)
            {
                case "brick": set = CityFacades.Brick; stone = new Color(0, 0, 0, 0); glass = new Color(.0103f, .0185f, .0296f, .85f); pbr = new Vector4(.18f, .84f, .12f, 1); break;
                case "stucco": set = CityFacades.Concrete; stone = new Color(.60f, .51f, .34f, .72f); glass = new Color(.0103f, .0185f, .0296f, .85f); pbr = new Vector4(.20f, .84f, .12f, 1); break;
                case "resort": set = CityFacades.Concrete; stone = new Color(.64f, .57f, .44f, .85f); glass = new Color(.0103f, .0185f, .0296f, .92f); refl = 0.45f; pbr = new Vector4(.18f, .86f, .16f, 1); break;
                case "glass": set = CityFacades.Glass5; stone = new Color(.50f, .41f, .31f, .85f); glass = new Color(.0090f, .0150f, .0230f, .95f); refl = 0.4f; pbr = new Vector4(.20f, .85f, .2f, 1); break;   // lakefront condo: dark glass, warm precast
                default: set = CityFacades.Brick; stone = new Color(0, 0, 0, 0); glass = new Color(.0103f, .0185f, .0296f, .9f); refl = 0.45f; pbr = new Vector4(.22f, .85f, .2f, 1); break;   // condo
            }
            int idx = CityFacades.Library.IndexOf(set); if (idx < 0) idx = CityFacades.Library.IndexOf(CityFacades.Concrete); if (idx < 0) return null;
            var m = new Material(CityFacades.Material(baseMat, idx)) { name = "cda facade " + look };
            m.SetColor("_FacadeStoneTint", stone); m.SetColor("_FacadeGlassTint", glass); m.SetFloat("_GlassRefl", refl); m.SetVector("_FacadePbr", pbr);
            return Mats[look] = m;
        }

        // ---- merged web-frame triangles -> one Unity mesh ---------------------------------------------------------------------------------
        sealed class Buf
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>(); public readonly List<Color> C = new List<Color>(); public readonly List<int> I = new List<int>();
            public readonly List<Vector2> U = new List<Vector2>();   // atlas uvs (ConiferKit trees only; empty elsewhere)
            public int Items;
            /// <summary>Triangle facing n (web frame); n zero = its own normal, turned up.</summary>
            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Color ca, Color cb, Color cc)
            {
                var cr = Vector3.Cross(b - a, c - a); if (cr.sqrMagnitude < 1e-10f) return;
                if (!(n.sqrMagnitude > 0.25f)) { n = cr.normalized; if (n.y < 0) n = -n; }   // zero / NaN normals light to NaN and bloom into white blobs
                if (Vector3.Dot(cr, n) < 0) { var t = b; b = c; c = t; var tc = cb; cb = cc; cc = tc; }
                int i0 = V.Count; V.Add(a); V.Add(b); V.Add(c); N.Add(n); N.Add(n); N.Add(n); C.Add(ca); C.Add(cb); C.Add(cc); I.Add(i0); I.Add(i0 + 1); I.Add(i0 + 2);
            }
            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Color col) => Tri(a, b, c, n, col, col, col);
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color ca, Color cb, Color cc, Color cd)
            {
                var cr = Vector3.Cross(b - a, c - a); if (cr.sqrMagnitude < 1e-10f) cr = Vector3.Cross(c - a, d - a); if (cr.sqrMagnitude < 1e-10f) return;
                if (!(n.sqrMagnitude > 0.25f)) { n = cr.normalized; if (n.y < 0) n = -n; }
                if (Vector3.Dot(cr, n) < 0) { var t = b; b = d; d = t; var tc = cb; cb = cd; cd = tc; }
                int i0 = V.Count; V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                for (int k = 0; k < 4; k++) N.Add(n);
                C.Add(ca); C.Add(cb); C.Add(cc); C.Add(cd);
                I.Add(i0); I.Add(i0 + 1); I.Add(i0 + 2); I.Add(i0); I.Add(i0 + 2); I.Add(i0 + 3);
            }
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col) => Quad(a, b, c, d, n, col, col, col, col);
            /// <summary>Oriented box: centre, yaw (from +x toward +z), half extents.</summary>
            public void Box(Vector3 c, float yaw, Vector3 h, Color top, Color side)
            {
                float cs = Mathf.Cos(yaw), sn = Mathf.Sin(yaw); var ex = new Vector3(cs, 0, sn) * h.x; var ez = new Vector3(-sn, 0, cs) * h.z; var ey = Vector3.up * h.y;
                Vector3 P(int i, int j, int k) => c + ex * i + ey * j + ez * k;
                Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), Vector3.up, top);
                Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), ex.normalized, side);
                Quad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), -ex.normalized, side);
                Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), ez.normalized, side);
                Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), -ez.normalized, side);
            }
            public Mesh ToMesh(string name)
            {
                var v = new Vector3[V.Count]; var n = new Vector3[N.Count]; var idx = new int[I.Count];
                for (int i = 0; i < v.Length; i++) { var p = V[i]; v[i] = new Vector3(p.x, p.y, -p.z); var m = N[i]; n[i] = m.sqrMagnitude > 0.25f && !float.IsNaN(m.x + m.y + m.z) ? new Vector3(m.x, m.y, -m.z).normalized : Vector3.up; }
                for (int i = 0; i < idx.Length; i += 3) { idx[i] = I[i]; idx[i + 1] = I[i + 2]; idx[i + 2] = I[i + 1]; }
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetColors(C); if (U.Count == V.Count) mesh.SetUVs(0, U); mesh.SetTriangles(idx, 0); mesh.RecalculateBounds();
                return mesh;
            }
        }

        sealed class Chunks
        {
            readonly Dictionary<(int, int, string), Buf> _b = new Dictionary<(int, int, string), Buf>();
            readonly float _size;
            public Chunks(float size = Chunk) { _size = size; }
            public Buf At(Vector2 p, string key)
            {
                var k = (Mathf.FloorToInt(p.x / _size), Mathf.FloorToInt(p.y / _size), key);
                if (!_b.TryGetValue(k, out var b)) _b[k] = b = new Buf();
                return b;
            }
            public void Emit(string prefix, Func<string, Material> mat, float lod, bool cast, Adder add, Action<int, int, string> emitted = null)
            {
                foreach (var kv in _b) if (kv.Value.I.Count > 0)
                {
                    string name = $"{prefix} {kv.Key.Item3} {kv.Key.Item1},{kv.Key.Item2} ({kv.Value.Items})";
                    add(name, kv.Value.ToMesh($"{prefix} {kv.Key.Item3}"), lod, mat(kv.Key.Item3), cast);
                    emitted?.Invoke(kv.Key.Item1, kv.Key.Item2, name);
                }
            }
        }

        static uint Hash(Vector2 p, int i) => CityFacades.Hash(p.x, p.y, i);
        static float H01(uint h, int shift) => ((h >> shift) & 1023) / 1023f;
        static Vector3 W(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        // ==================================================================================================================================
        public static void Build(TerrainQueries q, GeoFrame g, Material baseMat, Adder add)
        {
            BuildingCount = DockCount = PrivateDockCount = SlipCount = BoatCount = TreeCount = IsletCount = CoverCount = KioskCount = TourBoatCount = StorefrontCount = 0;
            Kits.Clear();
            var city = CdaCity.Load(); if (city == null) return;
            var t0 = Time.realtimeSinceStartup;
            Buildings(q, city, baseMat, add);
            _planks = SurfaceMesh.For("dock_planks", "cda", out var plankMat);
            Docks(q, g, city, add);
            if (_planks != null && !_planks.Empty) add("cda finger decks", _planks.ToMesh("cda finger decks"), 0.003f, plankMat, false);
            _planks = null;
            var mounds = Islets(q, city, add);
            Conifers(q, city, mounds, baseMat, add);
            Shoreline(q, city, add);
            Debug.Log($"CdaProps: {BuildingCount} buildings ({StorefrontCount} storefronts), {DockCount} OSM docks + {PrivateDockCount} private docks, {SlipCount} finger slips ({CoverCount} covered), " +
                      $"{BoatCount} moored boats, {KioskCount} kiosks, {TourBoatCount} tour boats, " +
                      $"{TreeCount} conifers, {IsletCount} islets in {(Time.realtimeSinceStartup - t0) * 1000:F0} ms");
        }

        // ---- buildings -------------------------------------------------------------------------------------------------------------------
        static void Buildings(TerrainQueries q, CdaCity city, Material baseMat, Adder add)
        {
            var ch = new Chunks(); bool facades = Facade(baseMat, "brick") != null;
            for (int bi = 0; bi < city.Buildings.Count; bi++)
            {
                var b = city.Buildings[bi]; var f = b.Foot; if (f.Length < 3) continue;
                if (b.Hero == 1) { Resort(q, city, b, ch, facades); BuildingCount++; continue; }
                float gMin = float.MaxValue, gSum = 0; int water = 0;
                foreach (var p in f) { float h = (float)q.HeightAt(p.x, p.y); if (q.IsWater(p.x, p.y)) { water++; h = 0.8f; } gMin = Mathf.Min(gMin, h); gSum += h; }
                float gMean = gSum / f.Length, bot = b.MinHeight > 0 ? gMean + b.MinHeight * S : gMin - Skirt, eave = gMean + b.Eave * S, ridge = gMean + b.Ridge * S;
                if (water == f.Length) bot = Mathf.Min(bot, -1.5f);
                if (!(eave > bot + 0.5f) || float.IsNaN(eave)) continue;
                uint h0 = Hash(b.Centre, bi);
                string key; Color wall, roofC;
                switch (b.Cat)
                {
                    case CdaCity.Cat.House: key = "house"; wall = Siding[(int)(h0 >> 3) % Siding.Length]; roofC = Shingle[(int)(h0 >> 9) % Shingle.Length]; break;
                    case CdaCity.Cat.Utility: key = "house"; wall = UtilWall * (0.85f + 0.3f * H01(h0, 4)); roofC = UtilRoof; break;
                    case CdaCity.Cat.Resort: key = facades ? "resort" : "house"; wall = new Color(.41f, .37f, .31f); roofC = Copper; break;
                    case CdaCity.Cat.Tower: key = facades ? (((h0 >> 7) & 1) == 0 ? "glass" : "condo") : "house"; wall = new Color(.34f, .31f, .27f); roofC = UtilRoof; break;
                    default:   // downtown commercial and the NIC campus: warm red brick or cream stucco, painted masonry
                        key = !facades ? "house" : b.Eave > 22f ? (((h0 >> 7) & 1) == 0 ? "glass" : "condo") : (h0 >> 5) % 5 < (b.Cat == CdaCity.Cat.Campus ? 2u : 3u) ? "brick" : "stucco";
                        wall = new Color(.42f, .30f, .22f); roofC = UtilRoof; break;
                }
                bool tinted = key != "house"; if (tinted) wall = CityFacades.Tint(h0);
                var buf = ch.At(b.Centre, key); buf.Items++; BuildingCount++;
                var foot = tinted ? wall : wall * 0.72f; foot.a = 1;
                for (int i = 0; i < f.Length; i++)
                {
                    var a = f[i]; var c = f[(i + 1) % f.Length]; var d = c - a; if (d.sqrMagnitude < 1e-4f) continue;
                    var n = new Vector3(-d.y, 0, d.x).normalized;
                    buf.Quad(W(a, bot), W(c, bot), W(c, eave), W(a, eave), n, foot, foot, wall, wall);
                }
                bool pitched = b.Roof != CdaCity.Roof.Flat && ridge > eave + 0.4f && f.Length <= 12;
                if (pitched && tinted) { buf = ch.At(b.Centre, "house"); buf.Items++; }   // shingle / copper roofs over facade walls go on the vertex-colour material
                if (pitched) PitchedRoof(buf, f, eave, ridge, b.Roof == CdaCity.Roof.Hip, roofC, wall);
                else
                {
                    var tri = VenueSkyline.EarClip(f);
                    var rc = tinted ? wall : roofC;
                    for (int i = 0; i + 2 < tri.Count; i += 3) buf.Tri(W(f[tri[i]], eave), W(f[tri[i + 1]], eave), W(f[tri[i + 2]], eave), Vector3.up, rc);
                    if (b.Cat == CdaCity.Cat.Downtown || b.Cat == CdaCity.Cat.Campus) Parapet(buf, f, eave, 0.6f, tinted ? wall : wall * 0.85f);
                }
                if (b.Cat == CdaCity.Cat.Downtown && b.Eave >= 6f && water == 0) Storefronts(city, ch.At(b.Centre, "house"), f, gMean, h0);
            }
            ch.Emit("cda buildings", k => k == "house" ? null : Facade(baseMat, k), 0.0025f, true, add);
        }

        static readonly Color[] Awning = { new Color(.02f, .07f, .03f), new Color(.17f, .02f, .02f), new Color(.01f, .02f, .07f), new Color(.02f, .02f, .02f), new Color(.30f, .22f, .12f), new Color(.25f, .05f, .02f) };

        /// <summary>Downtown street fronts: a dark glass shop window with a pale sill and a canvas awning along each wall over 4.5 m whose
        /// outside is open (no neighbour footprint 3.5 m out: party walls stay blank).</summary>
        static void Storefronts(CdaCity city, Buf buf, Vector2[] f, float g, uint h0)
        {
            float ar = 0; for (int i = 0; i < f.Length; i++) { var a = f[i]; var c = f[(i + 1) % f.Length]; ar += a.x * c.y - c.x * a.y; }
            float sgn = ar > 0 ? -1f : 1f;   // the outward side of each edge
            var aw = Awning[(int)(h0 >> 11) % Awning.Length]; bool any = false;
            for (int i = 0; i < f.Length; i++)
            {
                var a = f[i]; var c = f[(i + 1) % f.Length]; var d = c - a; float len = d.magnitude; if (len < 4.5f) continue; d /= len;
                var o = new Vector2(d.y, -d.x) * sgn; var mid = (a + c) * 0.5f;
                if (city.Occupied(mid.x + o.x * 3.5f, mid.y + o.y * 3.5f)) continue;
                var n = new Vector3(o.x, 0, o.y);
                var p0 = a + d * 0.6f + o * 0.04f; var p1 = c - d * 0.6f + o * 0.04f;
                float y0 = g + 0.25f, y1 = g + 2.6f;
                buf.Quad(W(p0, y0), W(p1, y0), W(p1, y1), W(p0, y1), n, new Color(.012f, .016f, .02f));          // shop glass
                buf.Quad(W(p0, y0 - 0.25f), W(p1, y0 - 0.25f), W(p1, y0), W(p0, y0), n, new Color(.42f, .40f, .36f));   // stone sill / kick plate
                for (float t = 0.6f + 3.2f; t < len - 0.8f; t += 3.2f)   // mullions
                { var m = a + d * t + o * 0.06f; buf.Quad(W(m - d * 0.08f, y0), W(m + d * 0.08f, y0), W(m + d * 0.08f, y1), W(m - d * 0.08f, y1), n, new Color(.06f, .06f, .06f)); }
                var e0 = a + d * 0.4f; var e1 = c - d * 0.4f; var q0 = e0 + o * 1.3f; var q1 = e1 + o * 1.3f;
                buf.Quad(W(e0, y1 + 0.75f), W(e1, y1 + 0.75f), W(q1, y1 + 0.2f), W(q0, y1 + 0.2f), Vector3.zero, aw);   // the awning slope
                buf.Quad(W(q0, y1 + 0.2f), W(q1, y1 + 0.2f), W(q1, y1 - 0.12f), W(q0, y1 - 0.12f), n, aw * 0.8f);        // valance
                any = true;
            }
            if (any) StorefrontCount++;
        }

        static void Parapet(Buf buf, Vector2[] f, float y, float h, Color c)
        {
            for (int i = 0; i < f.Length; i++)
            {
                var a = f[i]; var b = f[(i + 1) % f.Length]; var d = b - a; if (d.sqrMagnitude < 1e-4f) continue;
                buf.Quad(W(a, y), W(b, y), W(b, y + h), W(a, y + h), new Vector3(-d.y, 0, d.x).normalized, c);
            }
        }

        /// <summary>Minimum-area oriented rectangle of a footprint: centre, long-axis unit u, half lengths a (along u) >= b.</summary>
        static void Obb(Vector2[] f, out Vector2 c, out Vector2 u, out float a, out float b)
        {
            float best = float.MaxValue; c = f[0]; u = Vector2.right; a = b = 1;
            for (int i = 0; i < f.Length; i++)
            {
                var d = f[(i + 1) % f.Length] - f[i]; if (d.sqrMagnitude < 1e-4f) continue; d.Normalize(); var v = new Vector2(-d.y, d.x);
                float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
                foreach (var p in f) { float pu = Vector2.Dot(p, d), pv = Vector2.Dot(p, v); u0 = Mathf.Min(u0, pu); u1 = Mathf.Max(u1, pu); v0 = Mathf.Min(v0, pv); v1 = Mathf.Max(v1, pv); }
                float ar = (u1 - u0) * (v1 - v0); if (ar >= best) continue;
                best = ar; c = d * ((u0 + u1) * 0.5f) + v * ((v0 + v1) * 0.5f);
                if (u1 - u0 >= v1 - v0) { u = d; a = (u1 - u0) * 0.5f; b = (v1 - v0) * 0.5f; } else { u = v; a = (v1 - v0) * 0.5f; b = (u1 - u0) * 0.5f; }
            }
        }

        /// <summary>Gable or hip roof over the footprint's oriented rectangle (ridge along the long axis), 0.35 m eave overhang.</summary>
        static void PitchedRoof(Buf buf, Vector2[] f, float eave, float ridge, bool hip, Color roof, Color wall)
        {
            Obb(f, out var c, out var u, out float a, out float b);
            var v = new Vector2(-u.y, u.x); const float o = 0.35f; float A = a + o, B = b + o;
            Vector2 L(float pu, float pv) => c + u * pu + v * pv;
            float yE = eave - o * (ridge - eave) / Mathf.Max(b, 0.5f);   // the overhang keeps the slope
            float rA = hip ? Mathf.Max(A - B, 0.2f) : A;
            Color dark = roof * 0.8f; dark.a = 1;
            buf.Quad(W(L(-A, -B), yE), W(L(A, -B), yE), W(L(rA, 0), ridge), W(L(-rA, 0), ridge), Vector3.zero, dark, dark, roof, roof);
            buf.Quad(W(L(-A, B), yE), W(L(A, B), yE), W(L(rA, 0), ridge), W(L(-rA, 0), ridge), Vector3.zero, dark, dark, roof, roof);
            if (hip)
            {
                buf.Tri(W(L(A, -B), yE), W(L(A, B), yE), W(L(rA, 0), ridge), Vector3.zero, dark, dark, roof);
                buf.Tri(W(L(-A, -B), yE), W(L(-A, B), yE), W(L(-rA, 0), ridge), Vector3.zero, dark, dark, roof);
            }
            else
                for (int s = -1; s <= 1; s += 2)   // gable ends: wall colour, flush with the end walls
                {
                    var n = new Vector3(u.x * s, 0, u.y * s);
                    buf.Tri(W(L(a * s, -b), eave), W(L(a * s, b), eave), W(L(a * s, 0), ridge), n, wall);
                }
        }

        // The Coeur d'Alene Resort: OSM tower footprint, five stepped tiers (the 18-storey core rising out of 16 / 13-storey wings),
        // a copper hip crown on each, dark-glass lobby band, and a lakeside podium / conference wing round the base.
        static void Resort(TerrainQueries q, CdaCity city, CdaCity.Building b, Chunks ch, bool facades)
        {
            Obb(b.Foot, out var c, out var u, out float a, out float w);
            var v = new Vector2(-u.y, u.x);
            float g0 = float.MaxValue, gs = 0; foreach (var p in b.Foot) { float h = (float)q.HeightAt(p.x, p.y); g0 = Mathf.Min(g0, h); gs += h; }
            float baseY = gs / b.Foot.Length, H = b.Eave * S, bot = g0 - Skirt;
            var wallBuf = ch.At(c, facades ? "resort" : "house"); var roofBuf = ch.At(c, "house"); wallBuf.Items++;
            var stone = facades ? CityFacades.Tint(77) : HeroStone;
            if (HeroResort(b, c, u, v, a, w, baseY, wallBuf, roofBuf)) goto podium;
            // tiers along the long axis: [u0, u1] in units of a, width factor, height factor
            var tiers = new[] { (-1f, -.62f, .78f, .64f), (-.62f, -.24f, .92f, .84f), (-.24f, .30f, 1f, 1f), (.30f, .66f, .9f, .86f), (.66f, 1f, .74f, .70f) };
            foreach (var (u0, u1, wf, hf) in tiers)
            {
                float top = baseY + H * hf, hw = w * wf;
                var cc = c + u * ((u0 + u1) * 0.5f * a); float ha = (u1 - u0) * 0.5f * a;
                Vector2 L(float pu, float pv) => cc + u * pu + v * pv;
                var ring = new[] { L(-ha, -hw), L(ha, -hw), L(ha, hw), L(-ha, hw) };
                for (int i = 0; i < 4; i++)
                {
                    var p0 = ring[i]; var p1 = ring[(i + 1) % 4]; var d = p1 - p0; var n = new Vector3(d.y, 0, -d.x).normalized;
                    if (Vector3.Dot(n, W(p0 - cc, 0)) < 0) n = -n;
                    wallBuf.Quad(W(p0, bot), W(p1, bot), W(p1, top), W(p0, top), n, stone);
                }
                wallBuf.Quad(W(ring[0], top), W(ring[1], top), W(ring[2], top), W(ring[3], top), Vector3.up, stone);
                // copper hip crown, a cornice band under it
                float rh = Mathf.Min(hw, ha) * 0.85f, o = 0.4f;
                roofBuf.Box(W(cc, top + 0.25f), Mathf.Atan2(u.y, u.x), new Vector3(ha + 0.3f, 0.25f, hw + 0.3f), stone * 0.9f, stone * 0.85f);
                var crown = new[] { L(-ha - o, -hw - o), L(ha + o, -hw - o), L(ha + o, hw + o), L(-ha - o, hw + o) };
                float yr = top + 0.5f + rh, ridgeA = Mathf.Max(ha - hw, 0.3f) * 0.9f;
                var r0 = W(cc + u * -ridgeA, yr); var r1 = W(cc + u * ridgeA, yr);
                roofBuf.Quad(W(crown[0], top + 0.5f), W(crown[1], top + 0.5f), r1, r0, Vector3.zero, CopperDark, CopperDark, Copper, Copper);
                roofBuf.Quad(W(crown[3], top + 0.5f), W(crown[2], top + 0.5f), r1, r0, Vector3.zero, CopperDark, CopperDark, Copper, Copper);
                roofBuf.Tri(W(crown[1], top + 0.5f), W(crown[2], top + 0.5f), r1, Vector3.zero, CopperDark, CopperDark, Copper);
                roofBuf.Tri(W(crown[0], top + 0.5f), W(crown[3], top + 0.5f), r0, Vector3.zero, CopperDark, CopperDark, Copper);
            }
            podium:
            // podium: the lobby, ballroom and conference wing round the base (3 storeys), shrunk until it stands on land
            for (float k = 1f; k > 0.55f; k -= 0.15f)
            {
                float pa = a * (1.05f + 0.35f * k), pb = w * (1.3f + 1.2f * k);
                Vector2 L(float pu, float pv) => c + u * pu + v * pv;
                var ring = new[] { L(-pa, -pb), L(pa, -pb), L(pa, pb), L(-pa, pb) };
                bool dry = true; foreach (var p in ring) if (q.IsWater(p.x, p.y)) dry = false;
                if (!dry) continue;
                float top = baseY + 10.5f * S;
                for (int i = 0; i < 4; i++)
                {
                    var p0 = ring[i]; var p1 = ring[(i + 1) % 4]; var d = p1 - p0; var n = new Vector3(d.y, 0, -d.x).normalized;
                    if (Vector3.Dot(n, W(p0 - c, 0)) < 0) n = -n;
                    wallBuf.Quad(W(p0, bot), W(p1, bot), W(p1, top), W(p0, top), n, stone);
                }
                // a terracotta mansard round the podium roof (the photos' red tiled eaves), the flat roof inside it, a dark glass lobby band
                float m0 = top - 1.1f, m1 = top + 1.0f;
                var outer = new[] { L(-pa - 0.5f, -pb - 0.5f), L(pa + 0.5f, -pb - 0.5f), L(pa + 0.5f, pb + 0.5f), L(-pa - 0.5f, pb + 0.5f) };
                var inner = new[] { L(-pa + 1.4f, -pb + 1.4f), L(pa - 1.4f, -pb + 1.4f), L(pa - 1.4f, pb - 1.4f), L(-pa + 1.4f, pb - 1.4f) };
                for (int i = 0; i < 4; i++)
                {
                    int j = (i + 1) % 4;
                    roofBuf.Quad(W(outer[i], m0), W(outer[j], m0), W(inner[j], m1), W(inner[i], m1), Vector3.zero, HeroRoof * 0.75f, HeroRoof * 0.75f, HeroRoof, HeroRoof);
                    var d = ring[j] - ring[i]; var n = new Vector3(d.y, 0, -d.x).normalized; if (Vector3.Dot(n, W(ring[i] - c, 0)) < 0) n = -n;
                    var o = new Vector2(n.x, n.z);
                    roofBuf.Quad(W(ring[i] + o * 0.05f, baseY + 0.3f), W(ring[j] + o * 0.05f, baseY + 0.3f), W(ring[j] + o * 0.05f, baseY + 3.0f), W(ring[i] + o * 0.05f, baseY + 3.0f), n, HeroDark);
                    roofBuf.Quad(W(ring[i] + o * 0.08f, baseY + 3.0f), W(ring[j] + o * 0.08f, baseY + 3.0f), W(ring[j] + o * 0.08f, baseY + 3.4f), W(ring[i] + o * 0.08f, baseY + 3.4f), n, HeroTrim);
                }
                roofBuf.Quad(W(inner[0], m1), W(inner[1], m1), W(inner[2], m1), W(inner[3], m1), Vector3.up, new Color(.13f, .13f, .12f));
                city.StampPoly(ring, 1.5f);
                break;
            }
        }

        // The Blender hero model (Tools/VenueBake/blender_cda_resort.py -> landmarks/cda-resort.bytes, "FLHM"): local metres, x along
        // the long axis, y across, z up, symmetric, 50 x 20 m; stretched to the OSM footprint. Window wall -> the resort facade
        // material; stucco / white trim / terracotta / dark glass -> vertex colours on the shared matte material. False when the file is missing.
        static readonly Color HeroStone = new Color(.62f, .55f, .42f), HeroTrim = new Color(.74f, .73f, .70f), HeroRoof = new Color(.42f, .11f, .045f),
            HeroDark = new Color(.018f, .022f, .027f);
        static bool HeroResort(CdaCity.Building b, Vector2 c, Vector2 u, Vector2 v, float a, float w, float baseY, Buf wallBuf, Buf roofBuf)
        {
            var kit = Kit("landmarks/cda-resort.bytes"); if (kit == null) return false;
            float sx = a / 25f, sy = w / 10f;   // footprint half-dims (web units) over the model's 25 x 10 m
            foreach (var kv in kit)
            {
                bool facade = kv.Key == "facade";
                var col = facade ? CityFacades.Tint(77) : kv.Key == "trim" ? HeroTrim : kv.Key == "roof" || kv.Key == "copper" ? HeroRoof : kv.Key == "dark" ? HeroDark : HeroStone;
                Stamp(facade ? wallBuf : roofBuf, kv.Value, c, u, v, sx, sy, S, baseY, col);
            }
            return true;
        }

        // ---- Blender kits ("FLHM": named groups of positions, normals, triangles; local metres, z up) ----------------------------------------
        sealed class Part { public Vector3[] P, N; public int[] I; }
        static readonly Dictionary<string, Dictionary<string, Part>> Kits = new Dictionary<string, Dictionary<string, Part>>();
        static Dictionary<string, Part> Kit(string path)
        {
            if (Kits.TryGetValue(path, out var have)) return have;
            Dictionary<string, Part> kit = null;
            byte[] d = FoilLabBakedStream.LoadSync(path);
            if (d != null && d.Length >= 9 && d[0] == (byte)'F' && d[1] == (byte)'L' && d[2] == (byte)'H' && d[3] == (byte)'M')
            {
                kit = new Dictionary<string, Part>();
                using var r = new System.IO.BinaryReader(new System.IO.MemoryStream(d));
                r.ReadBytes(4); r.ReadUInt32(); int ng = r.ReadByte();
                for (int gi = 0; gi < ng; gi++)
                {
                    string name = System.Text.Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()));
                    int nv = (int)r.ReadUInt32(); var pt = new Part { P = new Vector3[nv], N = new Vector3[nv] };
                    for (int i = 0; i < nv; i++) { pt.P[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); pt.N[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
                    int ni = (int)r.ReadUInt32(); pt.I = new int[ni]; for (int i = 0; i < ni; i++) pt.I[i] = (int)r.ReadUInt32();
                    kit[name] = pt;
                }
            }
            else Debug.LogWarning("CdaProps: no " + path + " (run its Tools/VenueBake Blender script)");
            return Kits[path] = kit;
        }

        /// <summary>A kit part into a web-frame buffer: local x along ax, y along ay (web units, scaled sx / sy), z up (scaled sz) from baseY.</summary>
        static void Stamp(Buf buf, Part pt, Vector2 o, Vector2 ax, Vector2 ay, float sx, float sy, float sz, float baseY, Color col)
        {
            var P = new Vector3[pt.P.Length]; var N = new Vector3[pt.N.Length];
            for (int i = 0; i < P.Length; i++)
            {
                var l = pt.P[i]; var h = o + ax * (l.x * sx) + ay * (l.y * sy); P[i] = new Vector3(h.x, baseY + l.z * sz, h.y);
                var m = pt.N[i]; var nh = ax * (m.x / sx) + ay * (m.y / sy); N[i] = new Vector3(nh.x, m.z / sz, nh.y).normalized;
            }
            for (int i = 0; i + 2 < pt.I.Length; i += 3) buf.Tri(P[pt.I[i]], P[pt.I[i + 1]], P[pt.I[i + 2]], N[pt.I[i]], col);
        }

        /// <summary>Every part of a kit piece ("cover", "kiosk", "tour"), coloured by its surface name.</summary>
        static void StampPiece(Buf buf, string piece, Vector2 o, Vector2 ax, float sx, float sy, float sz, float baseY)
        {
            var kit = Kit(MarinaKit); if (kit == null) return;
            var ay = new Vector2(-ax.y, ax.x);
            foreach (var kv in kit) if (kv.Key.StartsWith(piece + ".")) Stamp(buf, kv.Value, o, ax, ay, sx, sy, sz, baseY, KitColour(kv.Key.Substring(piece.Length + 1)));
        }
        const string MarinaKit = "landmarks/cda-marina-kit.bytes";
        static Color KitColour(string surface)
        {
            switch (surface)
            {
                case "canvas": return new Color(.012f, .11f, .48f);   // the marina's blue covers
                case "under": return new Color(.006f, .045f, .18f);
                case "frame": return new Color(.55f, .55f, .54f);
                case "stucco": return HeroStone;
                case "roof": return HeroRoof;
                case "trim": case "white": case "hull": return HeroTrim;
                case "stripe": return new Color(.008f, .015f, .06f);
                case "canopy": return new Color(.01f, .025f, .08f);
                case "deck": return new Color(.20f, .19f, .17f);
                default: return HeroDark;
            }
        }

        // ---- docks -----------------------------------------------------------------------------------------------------------------------
        static void Docks(TerrainQueries q, GeoFrame g, CdaCity city, Adder add)
        {
            var ch = new Chunks();
            var nicDock = g.ToWeb(47.67400, -116.79330);   // the web bake keeps its NIC swim / sail dock: skip the OSM copy
            foreach (var p in city.Piers)
            {
                bool nearNic = false; foreach (var pt in p.Pts) if ((pt - nicDock).sqrMagnitude < 35f * 35f) nearNic = true;
                if (nearNic || p.Pts.Length < 2) continue;
                var buf = ch.At(p.Pts[0], "dock"); buf.Items++; DockCount++;
                bool floating = p.Kind == CdaCity.PierKind.Floating || p.Kind == CdaCity.PierKind.Boardwalk;
                float w = Mathf.Clamp(p.Width, 1.2f, 6f) * S;
                if (p.Kind == CdaCity.PierKind.Boardwalk || p.Kind == CdaCity.PierKind.DeckArea) DeckArea(q, buf, p.Pts, p.Kind == CdaCity.PierKind.Boardwalk);
                else
                {
                    int n = p.Closed ? p.Pts.Length : p.Pts.Length - 1;
                    for (int i = 0; i < n; i++) Walk(q, buf, p.Pts[i], p.Pts[(i + 1) % p.Pts.Length], w, floating);
                    if (CdaBakeFilter.ResortZone.Contains(p.Pts[0]) && !p.Closed) Slips(q, city, ch, p, w);
                }
            }
            ResortKit(q, city, ch);
            PrivateDocks(q, city, ch);
            ch.Emit("cda docks", _ => null, 0.0035f, true, add);
        }

        /// <summary>Terracotta kiosks where the long slip piers leave the boardwalk (first and last row), and a two-deck tour boat alongside each
        /// short floating pier of the resort zone (the plaza dock), on the water side.</summary>
        static void ResortKit(TerrainQueries q, CdaCity city, Chunks ch)
        {
            if (Kit(MarinaKit) == null) return;
            CdaCity.Pier lo = null, hi = null;
            foreach (var p in city.Piers)
            {
                if (!CdaBakeFilter.ResortZone.Contains(p.Pts[0]) || p.Closed || p.Kind != CdaCity.PierKind.Fixed) continue;
                if ((p.Pts[p.Pts.Length - 1] - p.Pts[0]).magnitude < 90f) continue;
                if (lo == null || p.Pts[0].y < lo.Pts[0].y) lo = p; if (hi == null || p.Pts[0].y > hi.Pts[0].y) hi = p;
            }
            foreach (var p in new[] { lo, hi })
            {
                if (p == null) continue;
                var d = (p.Pts[1] - p.Pts[0]).normalized; var at = p.Pts[0] + d * 3.2f; var buf = ch.At(at, "dock");
                StampPiece(buf, "kiosk", at, d, S, S, S, 0.5f); KioskCount++; city.StampPoly(new[] { at + new Vector2(-1.5f, -1.5f), at + new Vector2(1.5f, -1.5f), at + new Vector2(1.5f, 1.5f), at + new Vector2(-1.5f, 1.5f) }, 0.5f);
            }
            foreach (var p in city.Piers)
            {
                if (!CdaBakeFilter.ResortZone.Contains(p.Pts[0]) || p.Closed || p.Kind != CdaCity.PierKind.Floating || p.Pts.Length < 3) continue;
                var a = p.Pts[0]; var b = p.Pts[p.Pts.Length - 1]; var d = (b - a).normalized; var side = new Vector2(-d.y, d.x); var m = (a + b) * 0.5f;
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    var o = m + side * (sgn * 6.5f); var bow = o + d * 9f; var stern = o - d * 9f;
                    if (!q.IsWater(o.x, o.y) || !q.IsWater(bow.x, bow.y) || !q.IsWater(stern.x, stern.y) || city.Occupied(o.x, o.y)) continue;
                    StampPiece(ch.At(o, "dock"), "tour", o, d, S, S, S, 0.0f); TourBoatCount++; city.StampSeg(stern, bow, 4f); break;
                }
            }
        }

        /// <summary>A dock walk from a to b: deck (ground + 0.35 m on land), dark fascia, pilings every 3 m (fixed) or a pontoon skirt and
        /// guide piles (floating), cleats along floating edges.</summary>
        static void Walk(TerrainQueries q, Buf buf, Vector2 a, Vector2 b, float w, bool floating)
        {
            var d = b - a; float len = d.magnitude; if (len < 0.3f) return; d /= len; var side = new Vector2(-d.y, d.x); float yaw = Mathf.Atan2(d.y, d.x);
            const float step = 3f; int n = Mathf.Max(1, Mathf.CeilToInt(len / step));
            for (int i = 0; i < n; i++)
            {
                float t0 = i * len / n, t1 = (i + 1) * len / n; var p0 = a + d * t0; var p1 = a + d * t1; var m = (p0 + p1) * 0.5f;
                bool wet = q.IsWater(m.x, m.y); float gy = (float)q.HeightAt(m.x, m.y);
                float y = wet ? (floating ? 0.35f : 0.75f) : Mathf.Max(gy + 0.3f, 0.45f);
                buf.Box(W(m, y - 0.1f), yaw, new Vector3((t1 - t0) * 0.5f + 0.02f, 0.1f, w * 0.5f), DeckTone(m), DeckSide);
                _planks?.Deck(m, yaw, (t1 - t0) * 0.5f, w * 0.5f, y + 0.008f);   // library dock_planks over the vertex-colour deck
                if (!wet) continue;
                if (floating) { buf.Box(W(m, y - 0.32f), yaw, new Vector3((t1 - t0) * 0.5f, 0.14f, w * 0.42f), Float, Float); if (i % 3 == 0) buf.Box(W(m + side * (w * 0.5f), y + 0.06f), yaw, new Vector3(0.12f, 0.05f, 0.05f), Cleat, Cleat); }
                if (!floating || i % 8 == 0)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        var at = p0 + side * (w * 0.5f - 0.12f) * s; float bed = Mathf.Min(-1.6f, (float)q.HeightAt(at.x, at.y) - 0.3f), top = floating ? y + 1.2f : y;
                        buf.Box(W(at, (top + bed) * 0.5f), yaw, new Vector3(0.16f, (top - bed) * 0.5f, 0.16f), Piling, Piling);
                    }
            }
        }

        /// <summary>Weathered cedar (warm, silvering in patches) or grey-brown composite, per 3 m section: decks read as planked wood.</summary>
        static Color DeckTone(Vector2 p)
        {
            uint h = Hash(p, 911); float k = H01(h, 3), v = 0.88f + 0.24f * H01(h, 13);
            var c = k < 0.55f ? Color.Lerp(Deck, new Color(.40f, .37f, .33f), H01(h, 23) * 0.45f) : new Color(.31f, .28f, .24f);
            c *= v; c.a = 1; return c;
        }

        /// <summary>A deck drawn as its own closed outline (the floating boardwalk, platform docks): filled top, fascia, pontoon skirt,
        /// guide piles every 22 m and cleats every 9 m along the edge.</summary>
        static void DeckArea(TerrainQueries q, Buf buf, Vector2[] poly, bool boardwalk)
        {
            var f = (Vector2[])poly.Clone(); float ar = 0; for (int i = 0; i < f.Length; i++) { var a = f[i]; var c = f[(i + 1) % f.Length]; ar += a.x * c.y - c.x * a.y; }
            if (ar > 0) Array.Reverse(f);
            float y = 0.45f; var top = boardwalk ? DeckBoardwalk : Deck;
            var tri = VenueSkyline.EarClip(f);
            for (int i = 0; i + 2 < tri.Count; i += 3) buf.Tri(W(f[tri[i]], y), W(f[tri[i + 1]], y), W(f[tri[i + 2]], y), Vector3.up, top);
            float run = 0, nextPile = 0, nextCleat = 4;
            for (int i = 0; i < f.Length; i++)
            {
                var a = f[i]; var c = f[(i + 1) % f.Length]; var d = c - a; float len = d.magnitude; if (len < 1e-3f) continue;
                var n = new Vector3(-d.y, 0, d.x) / len;
                buf.Quad(W(a, y - 0.55f), W(c, y - 0.55f), W(c, y), W(a, y), n, Float, Float, DeckSide, DeckSide);
                var dir = d / len; float yaw = Mathf.Atan2(dir.y, dir.x);
                while (nextPile < run + len) { var at = a + dir * (nextPile - run); if (q.IsWater(at.x, at.y)) buf.Box(W(at, -0.4f), yaw, new Vector3(0.16f, 2.0f, 0.16f), Piling, Piling); nextPile += 22f; }
                while (nextCleat < run + len) { var at = a + dir * (nextCleat - run); buf.Box(W(at, y + 0.05f), yaw, new Vector3(0.12f, 0.05f, 0.05f), Cleat, Cleat); nextCleat += 9f; }
                run += len;
            }
        }

        /// <summary>Resort marina slip rows: finger slips both sides of each long OSM pier where the water is clear, a moored boat in most.</summary>
        static void Slips(TerrainQueries q, CdaCity city, Chunks ch, CdaCity.Pier p, float w)
        {
            float total = 0; for (int i = 0; i + 1 < p.Pts.Length; i++) total += (p.Pts[i + 1] - p.Pts[i]).magnitude;
            if (total < 45f) return;
            var rng = new System.Random(p.Pts.Length * 7919 + Mathf.RoundToInt(p.Pts[0].x * 13));
            const float pitch = 4.6f, finger = 6.3f, fw = 0.65f;
            var inst = PropInstancer.Ready; var cruiser = inst?.Find("sailboat_cruiser"); if (cruiser != null && (cruiser.Venues == null || System.Array.IndexOf(cruiser.Venues, "cda") < 0)) cruiser = null;
            for (int i = 0; i + 1 < p.Pts.Length; i++)
            {
                var a = p.Pts[i]; var b = p.Pts[i + 1]; var d = b - a; float len = d.magnitude; if (len < pitch) continue; d /= len; var side = new Vector2(-d.y, d.x);
                for (float t = 3f; t < len - 2f; t += pitch)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        var root = a + d * t + side * (w * 0.5f * s); var tip = root + side * (finger * s); var mid = root + side * (finger * 0.55f * s);
                        if (!q.IsWater(tip.x, tip.y) || city.Occupied(tip.x, tip.y) || city.Occupied(mid.x + side.x * 1.5f * s, mid.y + side.y * 1.5f * s)) continue;
                        var buf = ch.At(root, "dock"); SlipCount++;
                        buf.Box(W((root + tip) * 0.5f, 0.27f), Mathf.Atan2(side.y, side.x), new Vector3(finger * 0.5f, 0.08f, fw * 0.5f), DeckTone(root), DeckSide);
                        _planks?.Deck((root + tip) * 0.5f, Mathf.Atan2(side.y, side.x), finger * 0.5f, fw * 0.5f, 0.355f);
                        buf.Box(W(tip, -0.3f), 0, new Vector3(0.12f, 1.3f, 0.12f), Piling, Piling);
                        bool covered = rng.NextDouble() < 0.6 && Kit(MarinaKit) != null;
                        if (covered) { StampPiece(buf, "cover", root + d * (pitch * 0.5f), side * s, S, S * 0.99f, S, 0.36f); CoverCount++; }   // the blue peaked canvas, bow-in over the slip
                        if (rng.NextDouble() < (covered ? 0.9 : 0.72))
                        {
                            var bp = root + d * (pitch * 0.5f) + side * (finger * 0.52f * s); float by = Mathf.Atan2(side.y * s, side.x * s), bl = 4.0f + (float)rng.NextDouble() * 2.5f; bool sailing = !covered && rng.NextDouble() < 0.18;
                            var mot = covered ? inst?.Find("motor_yacht_small") : null; if (mot != null && (mot.Venues == null || System.Array.IndexOf(mot.Venues, "cda") < 0)) mot = null;
                            if (mot != null) { VenueProps.PlaceMoored(inst, mot, bp, by, 5.0f + (float)rng.NextDouble() * 1.5f, rng); BoatCount++; }   // a cruiser under the cover: no mast through the canvas
                            else if (cruiser != null && !covered) { VenueProps.PlaceMoored(inst, cruiser, bp, by, bl, rng); BoatCount++; }   // authored sailboat on the shared HDRP material, at the waterline
                            else Boat(buf, bp, by, bl, sailing, rng);
                        }
                    }
                city.StampSeg(a + side * (w * 0.5f + finger * 0.5f), b + side * (w * 0.5f + finger * 0.5f), finger * 0.5f);
                city.StampSeg(a - side * (w * 0.5f + finger * 0.5f), b - side * (w * 0.5f + finger * 0.5f), finger * 0.5f);
            }
        }

        /// <summary>A moored boat: pointed white hull, a cabin with a navy canvas top, a mast on the sailboats.</summary>
        static void Boat(Buf buf, Vector2 c, float yaw, float len, bool sail, System.Random rng)
        {
            BoatCount++;
            var u = new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw)); var v = new Vector2(-u.y, u.x); float bw = len * 0.34f, yw = -0.05f, y1 = 0.45f + len * 0.02f;
            Vector2 L(float a, float b) => c + u * a + v * b;
            // sheer line (deck edge) and a narrower, shorter chine at the waterline: a V hull with a raked bow, not a box
            var deck = new[] { L(-len * 0.5f, -bw * 0.47f), L(-len * 0.1f, -bw * 0.5f), L(len * 0.28f, -bw * 0.4f), L(len * 0.5f, 0), L(len * 0.28f, bw * 0.4f), L(-len * 0.1f, bw * 0.5f), L(-len * 0.5f, bw * 0.47f) };
            var chine = new Vector2[deck.Length]; for (int i = 0; i < deck.Length; i++) { var o = deck[i] - c; chine[i] = c + u * (Vector2.Dot(o, u) * 0.9f) + v * (Vector2.Dot(o, v) * 0.72f); }
            float bowRise = len * 0.03f;
            var hull = Gelcoat * (0.85f + 0.15f * (float)rng.NextDouble()); var boot = rng.NextDouble() < 0.35 ? Canvas : new Color(.05f, .05f, .055f);
            for (int i = 0; i < deck.Length; i++)
            {
                int k = (i + 1) % deck.Length; if (k == 0) continue;   // transom separately
                float ya = y1 + (i == 3 ? bowRise : 0), yb = y1 + (k == 3 ? bowRise : 0);
                buf.Quad(W(chine[i], yw), W(chine[k], yw), W(deck[k], yb), W(deck[i], ya), Vector3.zero, boot, boot, hull, hull);
            }
            buf.Quad(W(chine[6], yw), W(chine[0], yw), W(deck[0], y1), W(deck[6], y1), W(-u, 0), hull * 0.8f);   // transom
            var teak = new Color(.20f, .15f, .10f);
            for (int i = 1; i < deck.Length - 1; i++) buf.Tri(W(deck[0], y1), W(deck[i], y1 + (i == 3 ? bowRise : 0)), W(deck[i + 1], y1 + (i + 1 == 3 ? bowRise : 0)), Vector3.zero, sail ? hull : teak);
            // cabin / console with a dark windscreen band; bimini canvas on some
            float cab = sail ? 0.45f : 0.6f, cl = len * (sail ? 0.2f : 0.13f);
            var cc = L(sail ? -len * 0.02f : len * 0.02f, 0);
            buf.Box(W(cc, y1 + cab * 0.5f), yaw, new Vector3(cl, cab * 0.5f, bw * 0.3f), hull, hull * 0.92f);
            buf.Box(W(cc + u * (cl * 0.15f), y1 + cab * 0.8f), yaw, new Vector3(cl * 0.88f, cab * 0.18f, bw * 0.305f), new Color(.02f, .025f, .03f), new Color(.02f, .025f, .03f));
            if (!sail && rng.NextDouble() < 0.4) buf.Box(W(L(-len * 0.18f, 0), y1 + 1.5f), yaw, new Vector3(len * 0.14f, 0.04f, bw * 0.42f), Canvas, Canvas);
            if (sail)
            {
                buf.Box(W(L(len * 0.08f, 0), y1 + len * 0.7f), yaw, new Vector3(0.06f, len * 0.7f, 0.06f), Pole * 0.85f, Pole * 0.85f);
                buf.Box(W(L(-len * 0.12f, 0), y1 + 1.2f), yaw, new Vector3(len * 0.2f, 0.12f, 0.12f), Canvas, Canvas);   // furled main under its cover
            }
        }

        /// <summary>Private wood docks off the lakefront homes east of Tubbs Hill (Sanders Beach to the golf course) and on the east shore:
        /// straight or T, square to the shore (the shore distance gradient), one per ~32 m of residential frontage.</summary>
        static void PrivateDocks(TerrainQueries q, CdaCity city, Chunks ch)
        {
            var homes = new List<Vector2>(); foreach (var b in city.Buildings) if (b.Cat == CdaCity.Cat.House) homes.Add(b.Centre);
            var rng = new System.Random(20261212); var placed = new List<Vector2>();
            for (float x = 1750; x < 4700; x += 4f)
                for (float z = -250; z < 1400; z += 4f)
                {
                    double ds = q.DistanceToShore(x, z); if (ds < -3.5 || ds > -1.0) continue;   // just inland of the waterline
                    var p = new Vector2(x, z); bool clash = false;
                    foreach (var o in placed) if ((o - p).sqrMagnitude < 32f * 32f) { clash = true; break; }
                    if (clash || city.InArea(CdaCity.AreaKind.Beach, p, 6) || city.InArea(CdaCity.AreaKind.Green, p, 40) || city.InArea(CdaCity.AreaKind.Park, p, 4)) continue;
                    bool home = false; foreach (var hpos in homes) if ((hpos - p).sqrMagnitude < 55f * 55f) { home = true; break; }
                    if (!home) continue;
                    var gr = new Vector2((float)(q.DistanceToShore(x + 2, z) - q.DistanceToShore(x - 2, z)), (float)(q.DistanceToShore(x, z + 2) - q.DistanceToShore(x, z - 2)));
                    if (gr.sqrMagnitude < 1e-4f) continue; var dir = gr.normalized;
                    float len = (12f + (float)rng.NextDouble() * 10f) * S; var end = p + dir * len;
                    bool ok = q.IsWater(end.x, end.y);
                    for (float t = 3f; t <= len + 4f && ok; t += 2f) { var s = p + dir * t; if (city.Occupied(s.x, s.y)) ok = false; }
                    if (!ok) continue;
                    var buf = ch.At(p, "dock"); buf.Items++; PrivateDockCount++; placed.Add(p);
                    Walk(q, buf, p, end, 1.8f * S, false);
                    if (rng.NextDouble() < 0.45) { var sd = new Vector2(-dir.y, dir.x) * (4.2f * S); Walk(q, buf, end - sd, end + sd, 2.2f * S, false); city.StampSeg(end - sd, end + sd, 2f); }
                    if (rng.NextDouble() < 0.5) Boat(buf, end - dir * 2.5f + new Vector2(-dir.y, dir.x) * 2.6f, Mathf.Atan2(dir.y, dir.x), 4.5f + (float)rng.NextDouble() * 2f, false, rng);
                    city.StampSeg(p, end, 1.6f);
                }
        }

        // ---- islets: the floating green, and islands the DEM leaves as open water (Kid Island) -------------------------------------------
        sealed class Mound { public Vector2[] Poly; public Rect Bounds; public float Peak, MaxEdge; }

        static List<Mound> Islets(TerrainQueries q, CdaCity city, Adder add)
        {
            var buf = new Buf(); var mounds = new List<Mound>();
            foreach (var isl in city.Areas)
            {
                if (isl.Kind != CdaCity.AreaKind.Islet) continue;
                int wet = 0; foreach (var p in isl.Pts) if (q.IsWater(p.x, p.y)) wet++;
                if (wet < isl.Pts.Length * 0.8f) continue;   // the DEM has it as land already (Blackwell Island, Harbor Island)
                var f = (Vector2[])isl.Pts.Clone(); float ar = 0; for (int i = 0; i < f.Length; i++) { var a = f[i]; var c = f[(i + 1) % f.Length]; ar += a.x * c.y - c.x * a.y; }
                if (ar > 0) Array.Reverse(f);
                bool green = false; foreach (var a in city.Areas) if (a.Kind == CdaCity.AreaKind.Green && isl.Bounds.Overlaps(a.Bounds) && CdaCity.Inside(CdaCity.BoundsOf(a.Pts).center, f)) green = true;
                IsletCount++;
                if (green) FloatingGreen(buf, city, f, isl.Bounds);
                else mounds.Add(MoundMesh(q, buf, f, isl.Bounds, Mathf.Abs(ar) * 0.5f));
            }
            if (buf.I.Count > 0) add("cda islets", buf.ToMesh("cda islets"), 0.002f, null, true);
            return mounds;
        }

        static void FloatingGreen(Buf buf, CdaCity city, Vector2[] f, Rect bb)
        {
            const float top = 0.55f;
            var tri = VenueSkyline.EarClip(f);
            for (int i = 0; i + 2 < tri.Count; i += 3) buf.Tri(W(f[tri[i]], top), W(f[tri[i + 1]], top), W(f[tri[i + 2]], top), Vector3.up, Turf);
            for (int i = 0; i < f.Length; i++)
            {
                var a = f[i]; var c = f[(i + 1) % f.Length]; var d = c - a; if (d.sqrMagnitude < 1e-4f) continue;
                buf.Quad(W(a, -0.6f), W(c, -0.6f), W(c, top), W(a, top), new Vector3(-d.y, 0, d.x).normalized, IsletRock, IsletRock, IsletRock * 1.3f, IsletRock * 1.3f);
            }
            foreach (var a in city.Areas)
            {
                if ((a.Kind != CdaCity.AreaKind.Green && a.Kind != CdaCity.AreaKind.Bunker) || !bb.Overlaps(a.Bounds) || !CdaCity.Inside(a.Bounds.center, f)) continue;
                var g = (Vector2[])a.Pts.Clone(); float ar = 0; for (int i = 0; i < g.Length; i++) { var p = g[i]; var c = g[(i + 1) % g.Length]; ar += p.x * c.y - c.x * p.y; }
                if (ar > 0) Array.Reverse(g);
                float y = a.Kind == CdaCity.AreaKind.Green ? top + 0.03f : top + 0.05f; var col = a.Kind == CdaCity.AreaKind.Green ? GreenTurf : Bunker;
                var t = VenueSkyline.EarClip(g);
                for (int i = 0; i + 2 < t.Count; i += 3) buf.Tri(W(g[t[i]], y), W(g[t[i + 1]], y), W(g[t[i + 2]], y), Vector3.up, col);
            }
            var pin = bb.center; foreach (var (k, p) in city.Points) if (k == 0 && CdaCity.Inside(p, f)) pin = p;
            buf.Box(W(pin, top + 1.05f), 0, new Vector3(0.025f, 1.05f, 0.025f), Pole, Pole);
            buf.Box(W(pin + new Vector2(0.3f, 0), top + 1.85f), 0, new Vector3(0.3f, 0.2f, 0.01f), Flag, Flag);
            city.StampPoly(f, 1f);
        }

        static Mound MoundMesh(TerrainQueries q, Buf buf, Vector2[] f, Rect bb, float area)
        {
            float maxEdge = 0; for (float x = bb.xMin; x < bb.xMax; x += 3) for (float z = bb.yMin; z < bb.yMax; z += 3) { var p = new Vector2(x, z); if (CdaCity.Inside(p, f)) maxEdge = Mathf.Max(maxEdge, CdaCity.EdgeDist(p, f)); }
            var m = new Mound { Poly = f, Bounds = bb, MaxEdge = Mathf.Max(maxEdge, 2f), Peak = Mathf.Clamp(Mathf.Sqrt(area) * 0.12f, 2.5f, 9f) };
            const float cell = 4f;
            for (float x = bb.xMin - cell; x < bb.xMax + cell; x += cell)
                for (float z = bb.yMin - cell; z < bb.yMax + cell; z += cell)
                {
                    Vector2 a = new Vector2(x, z), b = a + new Vector2(cell, 0), c = a + new Vector2(cell, cell), d = a + new Vector2(0, cell);
                    if (!CdaCity.Inside((a + c) * 0.5f, f)) continue;
                    float ya = MoundY(m, a), yb = MoundY(m, b), yc = MoundY(m, c), yd = MoundY(m, d);
                    Color Col(float y) => y < 1.2f ? IsletRock : Color.Lerp(IsletRock, ForestFloor, Mathf.Clamp01((y - 1.2f) / 1.5f));
                    buf.Quad(W(a, ya), W(b, yb), W(c, yc), W(d, yd), Vector3.zero, Col(ya), Col(yb), Col(yc), Col(yd));
                }
            return m;
        }

        static float MoundY(Mound m, Vector2 p)
        {
            if (!CdaCity.Inside(p, m.Poly)) return -1.2f;
            float e = CdaCity.EdgeDist(p, m.Poly) / m.MaxEdge;
            return -0.6f + (m.Peak + 0.6f) * Mathf.Pow(Mathf.Clamp01(e), 0.6f);
        }

        // ---- North Idaho conifers --------------------------------------------------------------------------------------------------------
        static void Conifers(TerrainQueries q, CdaCity city, List<Mound> mounds, Material baseMat, Adder add)
        {
            var inst = PropInstancer.Ready; if (inst != null && inst.Find("douglas_fir") == null) inst = null;
            var ch = new Chunks(inst != null ? TreeChunk : Chunk); var rng = new System.Random(4716);
            var g = GeoFrame.For("cda").Value;
            // Tubbs Hill (the city's forested headland) and the woods / islands OSM maps; the bake's lidar forest fills most of it already
            var zones = new List<(Vector2[] poly, Rect bb, float spacing)>();
            var tubbs = new[] { g.ToWeb(47.6702, -116.7835), g.ToWeb(47.6700, -116.7740), g.ToWeb(47.6652, -116.7712), g.ToWeb(47.6630, -116.7790), g.ToWeb(47.6662, -116.7845) };
            zones.Add((tubbs, CdaCity.BoundsOf(tubbs), 6.5f));
            foreach (var a in city.Areas) if (a.Kind == CdaCity.AreaKind.Wood || a.Kind == CdaCity.AreaKind.Islet) zones.Add((a.Pts, a.Bounds, a.Kind == CdaCity.AreaKind.Islet ? 6f : 7.5f));
            const int Cap = 9000; var near = new HashSet<long>();
            bool botd = inst != null && inst.HasBotd;   // Book of the Dead pines imported locally: site-aware blue-noise forest; else the plain grid below
            if (botd) BotdForest(q, city, mounds, inst, ch, zones, g);
            if (!botd) foreach (var (poly, bb, sp) in zones)
            {
                if (bb.width * bb.height > 6e6f) continue;   // a regional forest polygon far off: the bake's ridge trees cover it
                for (float x = bb.xMin; x < bb.xMax && TreeCount < Cap; x += sp)
                    for (float z = bb.yMin; z < bb.yMax && TreeCount < Cap; z += sp)
                    {
                        var p = new Vector2(x + ((float)rng.NextDouble() - 0.5f) * sp * 0.9f, z + ((float)rng.NextDouble() - 0.5f) * sp * 0.9f);
                        if (!CdaCity.Inside(p, poly)) continue;
                        long key = ((long)Mathf.FloorToInt(p.x / 5f) << 32) ^ (uint)Mathf.FloorToInt(p.y / 5f); if (near.Contains(key)) continue;
                        float y; Mound on = null; foreach (var m in mounds) if (m.Bounds.Contains(p) && CdaCity.Inside(p, m.Poly)) on = m;
                        if (on != null) { y = MoundY(on, p); if (y < 1.4f) continue; }
                        else
                        {
                            if (q.IsWater(p.x, p.y) || q.DistanceToShore(p.x, p.y) > -3.0 || q.BeachAt(p.x, p.y) > 0.15) continue;
                            if (CdaBakeFilter.TreeAt(p.x, p.y) && rng.NextDouble() < 0.8) continue;   // the bake's forest is here already
                            y = (float)q.HeightAt(p.x, p.y);
                            float sl = Mathf.Abs((float)(q.HeightAt(p.x + 3, p.y) - q.HeightAt(p.x - 3, p.y))) + Mathf.Abs((float)(q.HeightAt(p.x, p.y + 3) - q.HeightAt(p.x, p.y - 3)));
                            if (sl > 7f) continue;   // bare cliff
                        }
                        if (city.Occupied(p.x, p.y) || city.InArea(CdaCity.AreaKind.Beach, p, 3) || city.InArea(CdaCity.AreaKind.Green, p, 2) || city.InArea(CdaCity.AreaKind.Bunker, p, 2)) continue;
                        near.Add(key);
                        Conifer(ch.At(p, "trees"), p, y, rng, inst);
                    }
            }
            Material treeMat = null;
            if (baseMat != null) { treeMat = new Material(baseMat) { name = "cda conifers (needle cards)" }; ConiferKit.Apply(treeMat); treeMat.SetFloat("_Roughness", 0.8f); }   // one shared material for every tree chunk
            // the merged needle-card mesh stays as each chunk's far level (drawn past TreeNear); the library trees replace it inside
            ch.Emit("cda conifers", _ => treeMat, 0.004f, true, add, inst == null ? (Action<int, int, string>)null : (cx, cz, name) =>
            {
                var t = inst.transform.parent != null ? inst.transform.parent.Find(name) : null;
                if (t != null) inst.SetFar(TreeGroup(cx, cz), t.GetComponent<Renderer>(), TreeNear);
            });
            if (inst != null) Debug.Log($"CdaProps: library conifers {TreeLib} of {TreeCount} (douglas / spruce / ponderosa / young fir / sapling), far mesh past {TreeNear:F0} m");
        }

        public static int BotdTrees, BotdUnder, BotdRocks;

        /// <summary>The Book of the Dead forest: CdaForest's site analysis (aspect, ridge / draw, shore distance, stand openings, age cohorts)
        /// decides spacing, species and height; understory (stumps, logs, snags, saplings) and granite on the steep ground follow the trees.</summary>
        static void BotdForest(TerrainQueries q, CdaCity city, List<Mound> mounds, PropInstancer inst, Chunks ch, List<(Vector2[] poly, Rect bb, float spacing)> zones, GeoFrame g)
        {
            const int Cap = 14000; const float Stride = 3.2f;
            BotdTrees = BotdUnder = BotdRocks = 0;
            var north = (g.ToWeb(47.68, -116.78) - g.ToWeb(47.67, -116.78)).normalized;
            CdaForest.Height H = (x, z) => (float)q.HeightAt(x, z);
            var space = new CdaForest.Spacing(8f, 18f); var rockSpace = new CdaForest.Spacing(12f, 24f);
            var under = new System.Random(5521); int vets = 0, stumps = 0, logs = 0, snags = 0, falls = 0, saps = 0, rocks = 0;
            VenuePropLibrary.Prop P(string id) => inst.Find(id);
            string[] logIds = { "botd_log_long", "botd_log_mid", "botd_log_short" };
            foreach (var (poly, bb, _) in zones)
            {
                if (bb.width * bb.height > 6e6f) continue;
                for (float x = bb.xMin; x < bb.xMax && TreeCount < Cap; x += Stride)
                    for (float z = bb.yMin; z < bb.yMax && TreeCount < Cap; z += Stride)
                    {
                        int cx = Mathf.FloorToInt(x / Stride), cz = Mathf.FloorToInt(z / Stride);
                        var p = new Vector2(x + (CdaForest.Rand(cx, cz, 4716u, 0) - 0.5f) * Stride, z + (CdaForest.Rand(cx, cz, 4716u, 1) - 0.5f) * Stride);
                        if (!CdaCity.Inside(p, poly)) continue;
                        if (city.Occupied(p.x, p.y) || city.InArea(CdaCity.AreaKind.Beach, p, 3) || city.InArea(CdaCity.AreaKind.Green, p, 2) || city.InArea(CdaCity.AreaKind.Bunker, p, 2)) continue;
                        Mound on = null; foreach (var m in mounds) if (m.Bounds.Contains(p) && CdaCity.Inside(p, m.Poly)) on = m;
                        CdaForest.Site site; float inland, y;
                        if (on != null)
                        {   // an islet: flat, mid-dry, no shore gradient to read
                            y = MoundY(on, p); if (y < 1.4f) continue; inland = 12f;
                            site = new CdaForest.Site { P = p, Y = y, Dry = 0.5f, Patch = Mathf.PerlinNoise(p.x / 60f + 137.1f, p.y / 60f + 91.7f), Age = Mathf.PerlinNoise(p.x / 35f + 12.3f, p.y / 35f + 55.9f) };
                        }
                        else
                        {
                            if (q.IsWater(p.x, p.y) || q.BeachAt(p.x, p.y) > 0.15) continue;
                            inland = -(float)q.DistanceToShore(p.x, p.y); if (inland < 3.0f) continue;
                            site = CdaForest.Sample(H, p, north, S); y = site.Y;
                            if (site.Slope > 1.17f)
                            {   // bare cliff / talus: granite blocks sunk into the hill, never trees
                                if (rocks < 600 && CdaForest.Rand(cx, cz, 4716u, 2) < 0.5f && rockSpace.TryAdd(p, 10f * S))
                                {
                                    var rp = P(CdaForest.Rand(cx, cz, 4716u, 3) < 0.35f ? "botd_granite_l" : "botd_granite_m");
                                    if (rp != null)
                                    {
                                        float wantM = Mathf.Lerp(2.5f, 7f, CdaForest.Rand(cx, cz, 4716u, 4)), sc = wantM * S / Mathf.Max(0.5f, Mathf.Max(rp.Length, rp.Beam));
                                        float ry = y - rp.Embed * sc - Mathf.Clamp(site.Slope, 0f, 1.5f) * rp.Height * sc * 0.25f;
                                        inst.Add(rp, new Vector3(p.x, ry, p.y), CdaForest.Rand(cx, cz, 4716u, 5) * 6.283f, sc, (CdaForest.Rand(cx, cz, 4716u, 6) - 0.5f) * 10f, (CdaForest.Rand(cx, cz, 4716u, 7) - 0.5f) * 10f, 0, PropInstancer.Palette.None, TreeGroup(Mathf.FloorToInt(p.x / TreeChunk), Mathf.FloorToInt(p.y / TreeChunk)));
                                        rocks++; BotdRocks++;
                                    }
                                }
                                continue;
                            }
                        }
                        var rng = new System.Random((int)CdaForest.Hash(cx, cz, 4716u));
                        bool bakeTree = on == null && CdaBakeFilter.TreeAt(p.x, p.y);   // the bake's lidar forest is already here: only understory-sized trees add to it
                        float inlandM = inland / S, edgeM = CdaCity.EdgeDist(p, poly) / S;
                        float tgt = CdaForest.TargetHeight(site, inlandM, edgeM, (float)rng.NextDouble());
                        if (bakeTree) tgt = Mathf.Min(tgt, 9f);
                        if (site.Patch < 0.22f && rng.NextDouble() > 0.25) continue;   // an opening in the stand: a few saplings only
                        if (site.Patch < 0.22f) tgt = Mathf.Min(tgt, 9f);
                        if (inlandM < 8f && rng.NextDouble() > 0.35) continue;         // the wave-washed fringe is sparse
                        var kind = CdaForest.Pick(site, inlandM, tgt, rng, vets < 60);
                        string id = CdaForest.IdFor(kind, tgt, rng);
                        VenuePropLibrary.Prop lib;
                        if (id == null)
                        {   // fir: the existing firtreespack / douglas / spruce library trees
                            double r = rng.NextDouble(); id = r < 0.74 ? "young_fir_" + (1 + rng.Next(9)) : r < 0.87 ? "douglas_fir" : "spruce_fir";
                        }
                        lib = P(id); if (lib == null) continue;
                        bool clump = kind == CdaForest.Kind.Clump, sap = id.StartsWith("botd_sapling");
                        float hReal = Mathf.Clamp(tgt, lib.Height * 0.85f, lib.Height * 1.15f);
                        float rad = CdaForest.Radius(site, hReal, S, clump, sap);
                        if (!space.TryAdd(p, rad)) continue;
                        if (kind == CdaForest.Kind.Veteran) vets++;
                        float yaw = (float)rng.NextDouble() * 6.283f, h = hReal * S;
                        float yb = Mathf.Min(Mathf.Min(H(p.x - 0.6f, p.y), H(p.x + 0.6f, p.y)), Mathf.Min(H(p.x, p.y - 0.6f), H(p.x, p.y + 0.6f)));
                        if (on != null) yb = y; yb -= 0.1f;
                        string grp = TreeGroup(Mathf.FloorToInt(p.x / TreeChunk), Mathf.FloorToInt(p.y / TreeChunk));
                        bool pine = id.StartsWith("botd");
                        int variant = pine ? (rng.NextDouble() < 0.5 ? 1 : 3) : (rng.NextDouble() < 0.6 ? 0 : 2);
                        float olive = (float)rng.NextDouble(), lum = 0.85f + 0.35f * (float)rng.NextDouble();
                        var buf = ch.At(p, "trees"); buf.Items++; TreeCount++; TreeLib++; BotdTrees++;
                        ConiferKit.AppendWeb(buf.V, buf.N, buf.C, buf.U, buf.I, new Vector3(p.x, yb - 0.2f, p.y), h, 0.9f + 0.25f * (float)rng.NextDouble(), yaw, variant, 1, new Color((1.0f + 0.25f * olive) * lum, lum, (0.95f - 0.2f * olive) * lum));
                        inst.Add(lib, new Vector3(p.x, yb, p.y), yaw, h, 0f, 0f, rng.Next(PropInstancer.Buckets), PropInstancer.Palette.Foliage, grp);
                        var shrub = rng.NextDouble() < 0.4 ? P("shrub_bush") : null;
                        if (shrub != null) { float a = (float)rng.NextDouble() * 6.283f, d = 1.5f + 3f * (float)rng.NextDouble(); inst.Add(shrub, new Vector3(p.x + Mathf.Cos(a) * d, yb, p.y + Mathf.Sin(a) * d), (float)rng.NextDouble() * 6.283f, shrub.Height * S * (0.8f + 0.7f * (float)rng.NextDouble()), 0f, 0f, rng.Next(PropInstancer.Buckets), PropInstancer.Palette.Foliage, grp); }

                        // ---- understory, under mature stands only -------------------------------------------------------------------------
                        if (hReal < 12f || on != null) continue;
                        Vector2 Around(float min, float max) { float a = (float)under.NextDouble() * 6.283f, d = (min + (max - min) * (float)under.NextDouble()) * S; return p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d; }
                        bool Free(Vector2 v) => !q.IsWater(v.x, v.y) && !city.Occupied(v.x, v.y) && q.BeachAt(v.x, v.y) < 0.1 && -q.DistanceToShore(v.x, v.y) > 2.0;
                        float Ground(Vector2 v) => (float)q.HeightAt(v.x, v.y);
                        double u = under.NextDouble();
                        if (u < 0.05 && stumps < 400) { var sp = P(under.NextDouble() < 0.8 ? "botd_stump" : "botd_stump_base"); var v = Around(2, 6); if (sp != null && Free(v)) { float sc = S * (0.8f + 0.5f * (float)under.NextDouble()); inst.Add(sp, new Vector3(v.x, Ground(v) - sp.Embed * sc, v.y), (float)under.NextDouble() * 6.283f, sc, 0f, 0f, 0, PropInstancer.Palette.None, grp); stumps++; BotdUnder++; } }
                        else if (u < 0.11 && logs < 300 && site.Slope < 0.5f) { var lp = P(logIds[under.Next(logIds.Length)]); var v = Around(2, 8); if (lp != null && Free(v)) { float sc = S * (0.8f + 0.5f * (float)under.NextDouble()); inst.Add(lp, new Vector3(v.x, Ground(v) - lp.Embed * sc, v.y), (float)under.NextDouble() * 6.283f, sc, ((float)under.NextDouble() - 0.5f) * 6f, ((float)under.NextDouble() - 0.5f) * 6f, 0, PropInstancer.Palette.None, grp); logs++; BotdUnder++; } }
                        else if (u < 0.127 * (site.Dry > 0.65f && site.Convex > 0 ? 2 : 1) + 0.11 && snags < 80) { var sn = P(under.NextDouble() < 0.5 ? "botd_snag_02" : "botd_snag_03"); var v = Around(2, 10); if (sn != null && Free(v)) { inst.Add(sn, new Vector3(v.x, Ground(v) - 0.15f, v.y), (float)under.NextDouble() * 6.283f, Mathf.Min(sn.Height, (6f + 6f * (float)under.NextDouble())) * S, 0f, 0f, 0, PropInstancer.Palette.Foliage, grp); snags++; BotdUnder++; } }
                        else if (u < 0.135 && falls < 40 && site.Slope < 0.3f) { var ft = P("botd_fallen_tree"); var v = Around(3, 9); if (ft != null && Free(v)) { float sc = S * (0.55f + 0.4f * (float)under.NextDouble()); inst.Add(ft, new Vector3(v.x, Ground(v) - ft.Embed * sc, v.y), (float)under.NextDouble() * 6.283f, sc, 0f, 0f, 0, PropInstancer.Palette.None, grp); falls++; BotdUnder++; } }
                        else if (u > 0.9 && saps < 1500)
                        {   // regeneration in the light gaps beside the big trees
                            int n = 1 + under.Next(3);
                            for (int k = 0; k < n; k++) { var sp = P("botd_sapling_" + (1 + under.Next(4))); var v = Around(2, 6); if (sp != null && Free(v)) { inst.Add(sp, new Vector3(v.x, Ground(v) - 0.1f, v.y), (float)under.NextDouble() * 6.283f, sp.Height * S * (0.7f + 0.5f * (float)under.NextDouble()), 0f, 0f, under.Next(PropInstancer.Buckets), PropInstancer.Palette.Foliage, grp); saps++; BotdUnder++; } }
                        }
                    }
            }
            Debug.Log($"CdaProps: Book of the Dead forest {BotdTrees} trees ({TreeLib} library), {BotdUnder} understory (stumps {stumps}, logs {logs}, snags {snags}, fallen {falls}, saplings {saps}), {BotdRocks} granite blocks");
        }

        const float TreeChunk = 80f, TreeNear = 1500f;
        public static int TreeLib;
        static string TreeGroup(int cx, int cz) => "cda trees " + cx + "," + cz;

        /// <summary>Ponderosa pine (tall bare trunk, open rounded crown) or Douglas / grand fir (dense spire of drooping boughs), 14-32 m
        /// real: ConiferKit's needle-card trees (LOD 1, on one shared alpha-clipped, double-sided material), per-tree scale, crown width,
        /// yaw and a deep-pine to olive tint.</summary>
        static void Conifer(Buf buf, Vector2 p, float y, System.Random rng, PropInstancer inst = null)
        {
            buf.Items++; TreeCount++;
            bool pine = rng.NextDouble() < 0.55; float h = (14f + 18f * (float)(rng.NextDouble() * rng.NextDouble() + rng.NextDouble()) * 0.5f) * S, yaw = (float)rng.NextDouble() * 6.283f;
            VenuePropLibrary.Prop lib = null;
            if (inst != null)
            {   // library species and size: understory (young firs, saplings) now and then, otherwise ponderosa / Douglas / grand fir at 0.8-1.25x
                double r = rng.NextDouble();
                // firtreespack young firs ~3/4 of the time; douglasfir and Sprucepine only now and then for variance
                string id = r < 0.74 ? "young_fir_" + (1 + rng.Next(9)) : r < 0.87 ? "douglas_fir" : "spruce_fir";
                lib = inst.Find(id);
                if (lib != null) h = lib.Height * S * (0.8f + 0.45f * (float)rng.NextDouble());
            }
            int variant = pine ? (rng.NextDouble() < 0.5 ? 1 : 3) : (rng.NextDouble() < 0.6 ? 0 : 2);
            float olive = (float)rng.NextDouble(), lum = 0.85f + 0.35f * (float)rng.NextDouble();
            var tint = new Color((1.0f + 0.25f * olive) * lum, lum, (0.95f - 0.2f * olive) * lum);
            ConiferKit.AppendWeb(buf.V, buf.N, buf.C, buf.U, buf.I, new Vector3(p.x, y - 0.3f, p.y), h, 0.9f + 0.25f * (float)rng.NextDouble(), yaw, variant, 1, tint);
            if (lib != null)
            {
                string grp = TreeGroup(Mathf.FloorToInt(p.x / TreeChunk), Mathf.FloorToInt(p.y / TreeChunk));
                inst.Add(lib, new Vector3(p.x, y - 0.15f, p.y), yaw, h, 0f, 0f, rng.Next(PropInstancer.Buckets), PropInstancer.Palette.Foliage, grp);
                var shrub = rng.NextDouble() < 0.55 ? inst.Find("shrub_bush") : null;   // understory shrub beside the trunk
                if (shrub != null)
                {
                    float a = (float)rng.NextDouble() * 6.283f, d = 1.5f + 3f * (float)rng.NextDouble();
                    inst.Add(shrub, new Vector3(p.x + Mathf.Cos(a) * d, y - 0.1f, p.y + Mathf.Sin(a) * d), (float)rng.NextDouble() * 6.283f, shrub.Height * S * (0.8f + 0.7f * (float)rng.NextDouble()), 0f, 0f, rng.Next(PropInstancer.Buckets), PropInstancer.Palette.Foliage, grp);
                }
                TreeLib++;
            }
        }

        /// <summary>Tubbs Hill's shore: dark North Idaho granite / basalt (sRGB #3D3E40-#52504D) as angular, flat-faceted blocks, slabby and
        /// sunk ~45 % into the slope at the waterline, a few stacked as ledges. Face normals (no smoothing): crisp edges, not pebbles.</summary>
        static Mesh Outcrops(TerrainQueries q, List<ShoreScatter.Pt> pts)
        {
            var buf = new Buf(); var rng = new System.Random(7741);
            // a convex block: 8 corners of a jittered, top-clipped box, as 6 quads (12 tris); 1-3 per site
            foreach (var p in pts)
            {
                int n = 1 + (rng.NextDouble() < 0.45 ? 1 : 0) + (rng.NextDouble() < 0.15 ? 1 : 0);
                for (int k = 0; k < n; k++)
                {
                    float sc = p.Scale * (k == 0 ? 1f : 0.55f + 0.3f * (float)rng.NextDouble()) * S * 1.4f;
                    var c = new Vector2(p.X, p.Z) + (k == 0 ? Vector2.zero : new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * sc * 1.6f);
                    float y = (float)q.HeightAt(c.x, c.y);
                    float yaw = p.Yaw + k * 0.9f, cs = Mathf.Cos(yaw), sn = Mathf.Sin(yaw);
                    float hx = sc * (0.8f + 0.6f * (float)rng.NextDouble()), hz = sc * (0.5f + 0.4f * (float)rng.NextDouble()), hy = sc * (0.35f + 0.3f * (float)rng.NextDouble());
                    float tilt = ((float)rng.NextDouble() - 0.5f) * 0.6f;   // bedding plane dip
                    var corner = new Vector3[8];
                    for (int i = 0; i < 8; i++)
                    {
                        float sx = (i & 1) != 0 ? 1 : -1, sy = (i & 2) != 0 ? 1 : -1, sz = (i & 4) != 0 ? 1 : -1;
                        float jx = sx * hx * (0.7f + 0.45f * (float)rng.NextDouble()), jz = sz * hz * (0.7f + 0.45f * (float)rng.NextDouble());
                        float jy = sy * hy * (0.75f + 0.4f * (float)rng.NextDouble()) + jx * tilt;
                        if (sy > 0) { jx *= 0.82f; jz *= 0.82f; }   // tops narrower: weathered, blocky
                        corner[i] = new Vector3(c.x + jx * cs - jz * sn, y + jy - hy * 0.45f, c.y + jx * sn + jz * cs);   // ~45 % below grade
                    }
                    float tone = 0.048f + 0.032f * (float)rng.NextDouble();   // linear: sRGB ~#3D-#52
                    Color side = new Color(tone * 1.0f, tone * 1.0f, tone * 1.04f), top = new Color(tone * 1.18f, tone * 1.15f, tone * 1.08f), wet = side * 0.62f;
                    wet.a = 1;
                    Color Sd(Vector3 v) => v.y < 0.25f ? wet : side;   // the waterline band darker
                    var ctr = W(c, y);
                    void F(int a, int b, int cc, int d, Color ca)
                    {
                        var nn = Vector3.Cross(corner[b] - corner[a], corner[cc] - corner[a]);
                        if (Vector3.Dot(nn, (corner[a] + corner[cc]) * 0.5f - ctr) < 0) nn = -nn;
                        buf.Quad(corner[a], corner[b], corner[cc], corner[d], nn.normalized, Sd(corner[a]), Sd(corner[b]), Sd(corner[cc]), Sd(corner[d]));
                    }
                    F(2, 3, 7, 6, top); F(0, 1, 5, 4, side); F(0, 2, 6, 4, side); F(1, 3, 7, 5, side); F(0, 1, 3, 2, side); F(4, 5, 7, 6, side);
                    buf.Items++;
                }
            }
            return buf.ToMesh("cda tubbs outcrops");
        }

        /// <summary>Tubbs Hill's shore from the library: boulders and outcrops at the scatter points (sunk by their Embed plus the slope),
        /// a few logs and snags just inland. Deterministic (seeded), off the beaches, docks and buildings, snapped to the DEM.</summary>
        public static int ShoreRocks, ShoreLogs, ShoreSnags;
        static void ShoreLibrary(TerrainQueries q, CdaCity city, PropInstancer inst, List<ShoreScatter.Pt> pts)
        {
            var rng = new System.Random(8821); ShoreRocks = ShoreLogs = ShoreSnags = 0;
            string[] small = { "boulder_mossy", "boulder_plain" }, big = { "outcrop_mossy_medium", "outcrop_mossy_large" };
            var log = inst.Find("dead_log"); var snagA = inst.Find("dead_fir"); var snagB = inst.Find("dead_fir_small");
            float Slope(float x, float z) => (Mathf.Abs((float)(q.HeightAt(x + 2, z) - q.HeightAt(x - 2, z))) + Mathf.Abs((float)(q.HeightAt(x, z + 2) - q.HeightAt(x, z - 2)))) * 0.25f;
            foreach (var p in pts)
            {
                var prop = inst.Find(p.Scale > 2.3f ? big[rng.Next(2)] : small[rng.Next(2)]); if (prop == null) continue;
                float want = p.Scale * 2.4f * S, sc = Mathf.Clamp(want / Mathf.Max(0.5f, prop.Length), 0.22f, 1.0f) * (0.8f + 0.45f * (float)rng.NextDouble());
                float y = (float)q.HeightAt(p.X, p.Z) - prop.Embed * sc - Mathf.Clamp(Slope(p.X, p.Z), 0f, 1.2f) * prop.Height * sc * 0.3f;
                inst.Add(prop, new Vector3(p.X, y, p.Z), p.Yaw, sc, ((float)rng.NextDouble() - 0.5f) * 8f, ((float)rng.NextDouble() - 0.5f) * 8f);
                ShoreRocks++;
                var v = new Vector2(p.X, p.Z);
                var grass = inst.Find("grass_clump");
                if (grass != null && rng.NextDouble() < 0.4)   // a clump of shore grass against the rock, on dry ground
                {
                    var gp = v + new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 3.5f;
                    if (!q.IsWater(gp.x, gp.y) && q.BeachAt(gp.x, gp.y) < 0.1) inst.Add(grass, new Vector3(gp.x, (float)q.HeightAt(gp.x, gp.y) - grass.Embed * 2f, gp.y), (float)rng.NextDouble() * 6.283f, 2f + 2f * (float)rng.NextDouble(), 0f, 0f, rng.Next(PropInstancer.Buckets), PropInstancer.Palette.Foliage);
                }
                // a log at the water's edge now and then, a snag a few metres inland
                if (log != null && rng.NextDouble() < 0.035)
                {
                    float ls = (0.45f + 0.5f * (float)rng.NextDouble()) * S * 1.4f; var lp = v + new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 5f;
                    if (!q.IsWater(lp.x, lp.y) && !city.Occupied(lp.x, lp.y)) { inst.Add(log, new Vector3(lp.x, (float)q.HeightAt(lp.x, lp.y) - log.Embed * ls, lp.y), (float)rng.NextDouble() * 6.283f, ls, 0f, ((float)rng.NextDouble() - 0.5f) * 6f); ShoreLogs++; }
                }
                if ((snagA != null || snagB != null) && rng.NextDouble() < 0.03)
                {
                    var sp = snagA != null && (snagB == null || rng.NextDouble() < 0.5) ? snagA : snagB;
                    var inland = v + new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 14f;
                    if (!q.IsWater(inland.x, inland.y) && q.DistanceToShore(inland.x, inland.y) < -2.5 && q.BeachAt(inland.x, inland.y) < 0.1 && !city.Occupied(inland.x, inland.y) && !city.InArea(CdaCity.AreaKind.Beach, inland, 3))
                    { inst.Add(sp, new Vector3(inland.x, (float)q.HeightAt(inland.x, inland.y) - 0.15f, inland.y), (float)rng.NextDouble() * 6.283f, sp.Height * S * (0.8f + 0.45f * (float)rng.NextDouble())); ShoreSnags++; }
                }
            }
            Debug.Log($"CdaProps: library shoreline {ShoreRocks} boulders / outcrops, {ShoreLogs} logs, {ShoreSnags} snags");
        }

        // ---- shoreline contrast: Tubbs Hill's dark granite at the water, light sand on the OSM beaches ----------------------------------
        static void Shoreline(TerrainQueries q, CdaCity city, Adder add)
        {
            var g = GeoFrame.For("cda").Value;
            var lo = g.ToWeb(47.6705, -116.7850); var hi = g.ToWeb(47.6628, -116.7700);
            var rect = Rect.MinMaxRect(Mathf.Min(lo.x, hi.x), Mathf.Min(lo.y, hi.y), Mathf.Max(lo.x, hi.x), Mathf.Max(lo.y, hi.y));
            var pts = ShoreScatter.Scatter(q, rect.xMin, rect.xMax, rect.yMin, rect.yMax, seed: 1955, max: 1400, step: 3.2, nearLand: -7, nearWater: 1.2, keep: 0.5);
            var outcrops = new List<ShoreScatter.Pt>();
            foreach (var p in pts)
            {
                var v = new Vector2(p.X, p.Z);
                if (city.InArea(CdaCity.AreaKind.Beach, v, 5) || city.Occupied(p.X, p.Z) || q.BeachAt(p.X, p.Z) > 0.2 || CdaBakeFilter.ResortZone.Contains(v)) continue;
                var o = p; o.Scale = 1.1f + p.Scale * 1.3f; outcrops.Add(o);
            }
            var pi = PropInstancer.Ready;
            if (pi != null && pi.Find("boulder_mossy") != null) ShoreLibrary(q, city, pi, outcrops);   // authored boulders, logs and snags (instanced)
            else if (outcrops.Count > 0) add("cda tubbs outcrops", Outcrops(q, outcrops), 0.003f, null, true);

            var sand = new Buf();
            foreach (var a in city.Areas)
            {
                if (a.Kind != CdaCity.AreaKind.Beach || a.Bounds.xMax < 1000f || a.Bounds.width * a.Bounds.height > 4e5f) continue;   // NIC / City Beach: the bake's drape
                const float cell = 3f;
                for (float x = a.Bounds.xMin; x < a.Bounds.xMax; x += cell)
                    for (float z = a.Bounds.yMin; z < a.Bounds.yMax; z += cell)
                    {
                        Vector2 p0 = new Vector2(x, z), p1 = p0 + new Vector2(cell, 0), p2 = p0 + new Vector2(cell, cell), p3 = p0 + new Vector2(0, cell);
                        if (!CdaCity.Inside((p0 + p2) * 0.5f, a.Pts)) continue; if (q.IsWater(p0.x, p0.y) || q.IsWater(p1.x, p1.y) || q.IsWater(p2.x, p2.y) || q.IsWater(p3.x, p3.y)) continue;   // sand only on dry DEM cells: no slab floating in the shallows
                        float Y(Vector2 p) => Mathf.Max((float)q.HeightAt(p.x, p.y), 0f) + 0.12f;
                        float y0 = Y(p0), y1 = Y(p1), y2 = Y(p2), y3 = Y(p3); if (Mathf.Max(Mathf.Max(y0, y1), Mathf.Max(y2, y3)) > 5f) continue;
                        Color C(float yy) => Color.Lerp(Sand * 0.78f, Sand, Mathf.Clamp01(yy / 0.8f));   // wet sand darker at the waterline
                        sand.Quad(W(p0, y0), W(p1, y1), W(p2, y2), W(p3, y3), Vector3.zero, C(y0), C(y1), C(y2), C(y3));
                    }
            }
            if (sand.I.Count > 0) add("cda beaches", sand.ToMesh("cda beaches"), 0.002f, null, false);

            // The Spokane River outlet to the resort: the three OSM beaches (Independence Point x 55-386, City Beach x 363-826, the strip beside the resort x 861-921; the cda-city bake): the library's shoreline_beach_rocks
            // surface (shore_riprap) laid just over the bake's vertex-colour sand. Left out where the surface is not imported.
            var rocky = SurfaceMesh.For("shore_riprap", "cda", out var rockyMat);
            if (rocky != null)
            {
                foreach (var a in city.Areas)
                {
                    if (a.Kind != CdaCity.AreaKind.Beach || a.Bounds.xMax >= CdaBakeFilter.ResortZone.xMax || a.Bounds.yMin < -600f || a.Bounds.width * a.Bounds.height < 400f) continue;
                    const float cell = 3f;
                    for (float x = a.Bounds.xMin; x < a.Bounds.xMax; x += cell)
                        for (float z = a.Bounds.yMin; z < a.Bounds.yMax; z += cell)
                        {
                            Vector2 p0 = new Vector2(x, z), p1 = p0 + new Vector2(cell, 0), p2 = p0 + new Vector2(cell, cell), p3 = p0 + new Vector2(0, cell);
                            if (!CdaCity.Inside((p0 + p2) * 0.5f, a.Pts) || q.IsWater(p0.x, p0.y) || q.IsWater(p1.x, p1.y) || q.IsWater(p2.x, p2.y) || q.IsWater(p3.x, p3.y)) continue;
                            float Y(Vector2 p) => Mathf.Max((float)q.HeightAt(p.x, p.y), 0f) + 0.16f;
                            if (Mathf.Max(Mathf.Max(Y(p0), Y(p1)), Mathf.Max(Y(p2), Y(p3))) > 5f) continue;
                            rocky.Quad(new Vector3(p0.x, Y(p0), p0.y), new Vector3(p1.x, Y(p1), p1.y), new Vector3(p2.x, Y(p2), p2.y), new Vector3(p3.x, Y(p3), p3.y), Vector2.right);
                        }
                }
                if (!rocky.Empty) add("cda beach rocks", rocky.ToMesh("cda beach rocks"), 0.002f, rockyMat, false);
            }
        }
    }
}
