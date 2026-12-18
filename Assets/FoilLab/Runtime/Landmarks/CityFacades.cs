// CityFacades.cs — packed city facade PBR sets (Assets/FoilLab/Art/Materials/CityPBR/<Set>/, made by Editor/CityPbrPacker.cs) and how the skyline uses them.
// One shared material per facade set (FoilLab/Terrain, _FL_FACADE: world-metre planar projection on walls, flat matte roofs), picked per building by
// height and a position hash, with a +-10 % warm/cool tint in the vertex colour so neighbours differ. No library asset = the old vertex-colour look.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class CityFacades
    {
        public const string Brick = "redbrickbuildingforcity", Concrete = "officebuildingfacadeforcity", BlueGlass = "officebuildingfacadeforcity2", Office = "OfficeBuildingFacadeForCityGood",
            Glass1 = "Facade001_2K-JPG", Glass5 = "Facade005_2K-JPG", Dark = "Facade023A_2K-JPG";
        // flat seamless wall sets (Editor/WallPbrPacker.cs): plain stucco / concrete low-rise, and two brick walls (registered, not picked yet)
        public const string WallStucco = "wall_stucco", WallConcrete = "wall_concrete", WallBrickRed = "wall_brick_red", WallBrickYellow = "wall_brick_yellow";
        static readonly string[] Tall = { BlueGlass, Dark, Office, Glass1, Glass5, BlueGlass, Dark };
        static readonly string[] Mid = { Office, Concrete, BlueGlass, Dark, Office, Concrete };   // no brick above LowRiseMetres
        static readonly string[] Low = { Brick, Brick, Concrete, WallStucco, WallConcrete, WallStucco };   // a set missing from the library is skipped by Pick
        public const float LowRiseMetres = 28f;

        static CityFacadeLibrary _lib; static bool _tried;
        public static CityFacadeLibrary Library { get { if (!_tried || _lib == null) { _lib = Resources.Load<CityFacadeLibrary>("CityFacadeLibrary"); _tried = _lib != null; } return _lib; } }

        /// <summary>Library entry index for a building of realHeight metres, deterministic in hash h; -1 when there is no library or set.</summary>
        public static int Pick(float realHeight, uint h)
        {
            var lib = Library; if (lib == null) return -1;
            var set = realHeight > 60f ? Tall : realHeight > LowRiseMetres ? Mid : Low;
            var have = new List<int>(set.Length);   // the sets actually packed (a folder may be missing from ArtSource)
            foreach (var n in set) { int k = lib.IndexOf(n); if (k >= 0) have.Add(k); }
            return have.Count == 0 ? -1 : have[(int)((h >> 4) % (uint)have.Count)];
        }

        static readonly string[] GlassSets = { BlueGlass, Glass1, Glass5 }, PunchedSets = { Concrete, Office };   // downtown towers: curtain wall vs punched windows

        /// <summary>Library entry for a downtown tower: a glazed curtain-wall set when glass, else a punched-window concrete / office set; falls back to Pick when none is packed.</summary>
        public static int PickTower(bool glass, float realHeight, uint h)
        {
            var lib = Library; if (lib == null) return -1;
            var set = glass ? GlassSets : PunchedSets; var have = new List<int>(set.Length);
            foreach (var n in set) { int k = lib.IndexOf(n); if (k >= 0) have.Add(k); }
            return have.Count == 0 ? Pick(realHeight, h) : have[(int)((h >> 4) % (uint)have.Count)];
        }

        public static uint Hash(float x, float z, int i) => (uint)(i * 2654435761u) ^ (uint)(Mathf.RoundToInt(x) * 73856093) ^ (uint)(Mathf.RoundToInt(z) * 19349663);

        /// <summary>Wall tint (linear, about 1): +-10 % warm/cool and +-8 % brightness from the hash.</summary>
        public static Color Tint(uint h) => TintRange(h, 0.10f);

        /// <summary>As Tint(h), with the range of library entry idx (stucco varies more than brick); idx -1 = the default range.</summary>
        public static Color Tint(uint h, int idx)
        {
            var lib = Library; float r = lib != null && idx >= 0 && idx < lib.entries.Length && lib.entries[idx].tintRange > 0f ? lib.entries[idx].tintRange : 0.10f;
            return TintRange(h, r);
        }

        static Color TintRange(uint h, float range)
        {
            float a = ((h & 255) / 255f - 0.5f) * 2f * range, b = (((h >> 8) & 255) / 255f - 0.5f) * 1.6f * range;
            return new Color(1f + a + b, 1f + b, 1f - a + b, 1f);
        }

        static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();
        /// <summary>The shared material of library entry idx, made from the props material (fog, tone mapping, vertex colours as the rest of the shore).</summary>
        public static Material Material(Material baseMat, int idx)
        {
            var e = Library.entries[idx];
            bool bay = FoilLabLaunch.Lake == "sandiego";   // the harbour skyline is read from the water: glass lifted out of near-black, cool sky sheen on the panes
            string key = bay ? e.name + "#bay" : e.name;
            if (Cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(baseMat) { name = "facade " + e.name };
            m.EnableKeyword("_FL_FACADE");
            m.SetTexture("_FacadeAlbedo", e.albedo); m.SetTexture("_FacadeNormal", e.normal); m.SetTexture("_FacadeMask", e.mask);
            m.SetFloat("_FacadeSize", e.realMetres * (float)TerrainQueries.S);   // world m = real x 0.7
            m.SetColor("_FacadeGlassTint", e.glassTint); m.SetColor("_FacadeStoneTint", e.stoneTint);
            m.SetFloat("_VertexColors", 1); m.SetColor("_BaseColor", Color.white); m.SetFloat("_EnvIntensity", 1f); m.SetFloat("_GlassRefl", 0.9f);
            if (bay) m.SetVector("_FacadeGlassRemap", new Vector4(0f, 1f, 0.14f, 0.30f));   // Fresnel floor, sky fill
            return Cache[key] = m;
        }

        /// <summary>The facade material of entry idx with its glass panes retinted to glass (linear rgb, the entry's own blend): one shared material per entry and tint bucket.</summary>
        public static Material Material(Material baseMat, int idx, int bucket, Color glass)
        {
            var b = Material(baseMat, idx); string key = b.name + "#t" + bucket;
            if (Cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(b) { name = key }; var gt = b.GetColor("_FacadeGlassTint");
            m.SetColor("_FacadeGlassTint", new Color(glass.r, glass.g, glass.b, Mathf.Max(gt.a, 0.9f)));
            return Cache[key] = m;
        }
    }
}
