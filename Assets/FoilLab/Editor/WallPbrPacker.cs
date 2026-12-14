// WallPbrPacker.cs — Foil Lab / Pack Wall PBR Library. Extracts the flat seamless wall zips in ArtSource/ to ArtSource/Wall_PBR_Extracted/<Set>/ (outside Assets/)
// and packs each into Assets/FoilLab/Art/Materials/CityPBR/<Set>/ like CityPbrPacker (2048 max, trilinear, aniso 8, mipmaps, compressed):
//   _BaseColor.png sRGB;  _Normal.png OpenGL, Normal Map importer;  _Mask.png linear HDRP mask  R metallic 0 / G AO / B glass 0 (flat wall: no panes) / A smoothness = 1 - roughness
// (a constant when the pack has no roughness map). The .psd metallic maps are skipped. Sets land in Resources/CityFacadeLibrary.asset next to the CityPbrPacker sets.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FoilLab.EditorTools
{
    public static class WallPbrPacker
    {
        public const string Prefix = "wall_";
        const string OutRoot = "Assets/FoilLab/Art/Materials/CityPBR", LibPath = "Assets/FoilLab/Resources/CityFacadeLibrary.asset";
        // zip, set name, file-name keys (lower case, first match wins), real metres one tile covers, constant smoothness when no roughness map, tint range (+- fraction)
        struct Set { public string Zip, Name, Albedo, Normal, Ao, Rough; public float Tile, Smooth, Tint; }
        static readonly Set[] Sets =
        {
            new Set { Zip = "colored-concrete-wall-bl", Name = CityFacades.WallConcrete,    Albedo = "_albedo", Normal = "normal-ogl", Ao = "_ao", Rough = "roughness", Tile = 3f,   Smooth = 0.2f,  Tint = 0.08f },
            new Set { Zip = "stuccowallmaterialpbr",    Name = CityFacades.WallStucco,      Albedo = "_albedo", Normal = "normal-ogl", Ao = "_ao", Rough = null,        Tile = 3f,   Smooth = 0.2f,  Tint = 0.16f },   // no roughness map: matte plaster
            new Set { Zip = "redmortarbrickspbr",       Name = CityFacades.WallBrickRed,    Albedo = "_albedo", Normal = "normal-ogl", Ao = "_ao", Rough = "roughness", Tile = 1.5f, Smooth = 0.2f,  Tint = 0.06f },
            new Set { Zip = "yellowwornoutbrickspbr",   Name = CityFacades.WallBrickYellow, Albedo = "-albedo", Normal = "-normal", Ao = "-ao",  Rough = null,        Tile = 2f,   Smooth = 0.25f, Tint = 0.06f },
        };

        [MenuItem("Foil Lab/Pack Wall PBR Library")]
        public static void PackAll()
        {
            string art = CityPbrPacker.FindArtSource();
            if (art == null) { Debug.LogError("WallPbrPacker: ArtSource not found above the project"); return; }
            string extracted = Path.Combine(art, "Wall_PBR_Extracted"); Directory.CreateDirectory(extracted);
            var entries = new List<CityFacadeLibrary.Entry>();
            foreach (var s in Sets)
            {
                string dst = Path.Combine(extracted, s.Name), zip = Path.Combine(art, s.Zip + ".zip");
                if (!Directory.Exists(dst) || Directory.GetFiles(dst).Length == 0)
                {
                    if (!File.Exists(zip)) { Debug.LogWarning("WallPbrPacker: " + zip + " missing; " + s.Name + " skipped"); continue; }
                    Directory.CreateDirectory(dst);
                    using (var z = ZipFile.OpenRead(zip))
                        foreach (var en in z.Entries)
                        {
                            string n = en.Name.ToLowerInvariant();
                            if (n.Length == 0 || en.FullName.StartsWith("__MACOSX") || n.StartsWith("._") || !n.EndsWith(".png")) continue;   // .psd / preview.jpg not used
                            en.ExtractToFile(Path.Combine(dst, en.Name), true);   // flat, by file name only: no entry path is trusted
                        }
                }
                try { var e = Pack(dst, s); if (e.albedo != null) entries.Add(e); }
                catch (Exception ex) { Debug.LogError("WallPbrPacker: " + s.Name + ": " + ex.Message); }
            }
            Directory.CreateDirectory("Assets/FoilLab/Resources");
            var lib = AssetDatabase.LoadAssetAtPath<CityFacadeLibrary>(LibPath);
            if (lib == null) { lib = ScriptableObject.CreateInstance<CityFacadeLibrary>(); AssetDatabase.CreateAsset(lib, LibPath); }
            var all = lib.entries.Where(e => e.name == null || !e.name.StartsWith(Prefix)).ToList(); all.AddRange(entries);
            lib.entries = all.ToArray();
            EditorUtility.SetDirty(lib); AssetDatabase.SaveAssets();
            Debug.Log("WallPbrPacker: packed " + entries.Count + " wall sets into " + OutRoot + " (library now " + all.Count + " entries)");
        }

        static string Find(string dir, string key)
        {
            if (key == null) return null;
            foreach (var f in Directory.GetFiles(dir))
            {
                string n = Path.GetFileName(f).ToLowerInvariant();
                if (n.EndsWith(".png") && n.Contains(key)) return f;
            }
            return null;
        }

        static CityFacadeLibrary.Entry Pack(string dir, Set s)
        {
            string color = Find(dir, s.Albedo), nrm = Find(dir, s.Normal), ao = Find(dir, s.Ao), rough = Find(dir, s.Rough);
            if (color == null) { Debug.LogWarning("WallPbrPacker: " + s.Name + " has no albedo; skipped"); return default; }
            string outDir = OutRoot + "/" + s.Name; Directory.CreateDirectory(outDir);
            const int size = 2048;

            var c = CityPbrPacker.Fetch(color, size); var cp = new Color32[c.Length];
            for (int i = 0; i < cp.Length; i++) cp[i] = new Color32(CityPbrPacker.B(c[i].r), CityPbrPacker.B(c[i].g), CityPbrPacker.B(c[i].b), 255);
            string pAlb = CityPbrPacker.Write(outDir + "/" + s.Name + "_BaseColor.png", cp, size);

            string pNrm = null;
            if (nrm != null)
            {
                var n = CityPbrPacker.Fetch(nrm, size); var np = new Color32[n.Length];
                for (int i = 0; i < np.Length; i++) np[i] = new Color32(CityPbrPacker.B(n[i].r), CityPbrPacker.B(n[i].g), CityPbrPacker.B(n[i].b), 255);   // already OpenGL (+Y up)
                pNrm = CityPbrPacker.Write(outDir + "/" + s.Name + "_Normal.png", np, size);
            }

            Color[] R = rough != null ? CityPbrPacker.Fetch(rough, size) : null, A = ao != null ? CityPbrPacker.Fetch(ao, size) : null;
            var mp = new Color32[size * size];
            for (int i = 0; i < mp.Length; i++)
            {
                float sm = R != null ? 1f - R[i].r : s.Smooth;
                mp[i] = new Color32(0, A != null ? CityPbrPacker.B(A[i].r) : (byte)255, 0, CityPbrPacker.B(sm));   // R metallic 0, G AO, B glass 0, A smoothness
            }
            string pMask = CityPbrPacker.Write(outDir + "/" + s.Name + "_Mask.png", mp, size);

            AssetDatabase.Refresh();
            CityPbrPacker.Configure(pAlb, true, false); if (pNrm != null) CityPbrPacker.Configure(pNrm, false, true); CityPbrPacker.Configure(pMask, false, false);
            return new CityFacadeLibrary.Entry
            {
                name = s.Name, realMetres = s.Tile, tintRange = s.Tint,
                glassTint = new Color(0.02f, 0.03f, 0.04f, 0f), stoneTint = new Color(1f, 1f, 1f, 0f),   // alpha 0: keep the scan colour; no glass on a flat wall
                albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(pAlb),
                normal = pNrm != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(pNrm) : null,
                mask = AssetDatabase.LoadAssetAtPath<Texture2D>(pMask),
            };
        }
    }
}
