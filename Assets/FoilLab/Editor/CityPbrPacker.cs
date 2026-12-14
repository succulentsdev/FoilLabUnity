// CityPbrPacker.cs — Foil Lab / Pack City PBR Library. Reads ArtSource/City_PBR (or ArtSource/PBR_Zips/City_PBR) zips and folders, extracts the raw
// sources to ArtSource/City_PBR_Extracted/<Set>/ (outside Assets/), and packs each set into Assets/FoilLab/Art/Materials/CityPBR/<Set>/:
//   _BaseColor.png  sRGB;  _Normal.png  OpenGL (green flipped when only a DirectX map exists), Normal Map importer;
//   _Mask.png  linear HDRP mask  R metallic (glass 0.4-0.5, else 0) / G AO (1) / B glass mask (derived: the scan window mask, else its low-roughness pixels) / A smoothness (glass 0.90-0.95, stone 0.20-0.25)
// 2048, trilinear, aniso 8, mipmaps. Then rebuilds Resources/CityFacadeLibrary.asset, which the skyline reads.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;

namespace FoilLab.EditorTools
{
    public static class CityPbrPacker
    {
        const string OutRoot = "Assets/FoilLab/Art/Materials/CityPBR", LibPath = "Assets/FoilLab/Resources/CityFacadeLibrary.asset";
        // per set: real metres one tile covers (window rows x ~3 m a storey, so floor bands stay readable across the bay), the glass / stone palette
        // (linear; alpha = how far it replaces the scan colour) and the mask recipe: metallic and smoothness on glass, smoothness on stone / brick
        struct Recipe { public float Tile, GlassMetal, GlassSmooth, StoneSmooth; public Color Glass, Stone; }
        static Color Hex(string h, float a) { ColorUtility.TryParseHtmlString(h, out var c); return new Color(Mathf.GammaToLinearSpace(c.r), Mathf.GammaToLinearSpace(c.g), Mathf.GammaToLinearSpace(c.b), a); }
        static readonly Dictionary<string, Recipe> Recipes = new Dictionary<string, Recipe>
        {
            [CityFacades.Glass1] = new Recipe { Tile = 12f, GlassMetal = 0.18f, GlassSmooth = 0.86f, StoneSmooth = 0.22f, Glass = Hex("#222830", 1f), Stone = Hex("#8C857B", 0.7f) },   // dark charcoal-blue curtain wall
            [CityFacades.Glass5] = new Recipe { Tile = 8f, GlassMetal = 0.18f, GlassSmooth = 0.86f, StoneSmooth = 0.22f, Glass = Hex("#1B2E30", 1f), Stone = Hex("#8C857B", 0.7f) },    // dark sea-green tile glass
            [CityFacades.Dark] = new Recipe { Tile = 26f, GlassMetal = 0.18f, GlassSmooth = 0.86f, StoneSmooth = 0.20f, Glass = Hex("#1B2E30", 1f), Stone = Hex("#8C857B", 0.8f) },     // dark teal tower
            [CityFacades.BlueGlass] = new Recipe { Tile = 22f, GlassMetal = 0.20f, GlassSmooth = 0.88f, StoneSmooth = 0.20f, Glass = Hex("#1A2633", 1f), Stone = Hex("#8C857B", 0.8f) }, // deep navy-slate tower
            [CityFacades.Office] = new Recipe { Tile = 26f, GlassMetal = 0.15f, GlassSmooth = 0.83f, StoneSmooth = 0.20f, Glass = Hex("#1A2633", 1f), Stone = Hex("#A69E92", 0.9f) },    // mid sandstone precast, navy glass
            [CityFacades.Concrete] = new Recipe { Tile = 20f, GlassMetal = 0.15f, GlassSmooth = 0.82f, StoneSmooth = 0.20f, Glass = Hex("#222830", 1f), Stone = Hex("#9A9387", 0.9f) }, // muted limestone
            [CityFacades.Brick] = new Recipe { Tile = 16f, GlassMetal = 0f, GlassSmooth = 0.80f, StoneSmooth = 0.22f, Glass = Hex("#222830", 0.6f), Stone = Hex("#8C857B", 0f) },     // low-rise brick: matte, panes only mildly glossy
        };

        [MenuItem("Foil Lab/Pack City PBR Library")]
        public static void PackAll()
        {
            string art = FindArtSource();
            if (art == null) { Debug.LogError("CityPbrPacker: ArtSource not found above the project"); return; }
            string extracted = Path.Combine(art, "City_PBR_Extracted"); Directory.CreateDirectory(extracted);
            foreach (var root in new[] { Path.Combine(art, "City_PBR"), Path.Combine(art, "PBR_Zips", "City_PBR") })
            {
                if (!Directory.Exists(root)) continue;
                foreach (var zip in Directory.GetFiles(root, "*.zip"))
                {
                    string dst = Path.Combine(extracted, Path.GetFileNameWithoutExtension(zip));
                    if (Directory.Exists(dst) && Directory.GetFiles(dst).Length > 0) continue;
                    Directory.CreateDirectory(dst);
                    using (var z = ZipFile.OpenRead(zip))
                        foreach (var en in z.Entries)
                        {
                            if (en.Name.Length == 0 || en.FullName.StartsWith("__MACOSX") || en.Name.StartsWith("._")) continue;
                            en.ExtractToFile(Path.Combine(dst, en.Name), true);   // flat, by file name only: no entry path is trusted
                        }
                }
                foreach (var dir in Directory.GetDirectories(root))
                {
                    string dst = Path.Combine(extracted, Path.GetFileName(dir));
                    if (Directory.Exists(dst)) continue;
                    Directory.CreateDirectory(dst);
                    foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
                }
            }
            var sources = new HashSet<string>();   // sets still in ArtSource: an extracted copy whose zip / folder was removed is dropped
            foreach (var root in new[] { Path.Combine(art, "City_PBR"), Path.Combine(art, "PBR_Zips", "City_PBR") })
                if (Directory.Exists(root)) { foreach (var z in Directory.GetFiles(root, "*.zip")) sources.Add(Path.GetFileNameWithoutExtension(z)); foreach (var d in Directory.GetDirectories(root)) sources.Add(Path.GetFileName(d)); }
            foreach (var dir in Directory.GetDirectories(extracted)) if (!sources.Contains(Path.GetFileName(dir))) Directory.Delete(dir, true);
            var entries = new List<CityFacadeLibrary.Entry>();
            foreach (var dir in Directory.GetDirectories(extracted))
            {
                string name = Path.GetFileName(dir);
                try { var e = Pack(dir, name); if (e.albedo != null) entries.Add(e); }
                catch (Exception ex) { Debug.LogError("CityPbrPacker: " + name + ": " + ex.Message); }
            }
            Directory.CreateDirectory("Assets/FoilLab/Resources");
            var lib = AssetDatabase.LoadAssetAtPath<CityFacadeLibrary>(LibPath);
            if (lib == null) { lib = ScriptableObject.CreateInstance<CityFacadeLibrary>(); AssetDatabase.CreateAsset(lib, LibPath); }
            foreach (var old in lib.entries) if (old.name != null && old.name.StartsWith(WallPbrPacker.Prefix)) entries.Add(old);   // wall sets belong to Foil Lab / Pack Wall PBR Library
            lib.entries = entries.ToArray();
            EditorUtility.SetDirty(lib); AssetDatabase.SaveAssets();
            Debug.Log("CityPbrPacker: packed " + entries.Count + " facade sets into " + OutRoot);
        }

        internal static string FindArtSource()
        {
            for (var d = new DirectoryInfo(Application.dataPath); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "ArtSource");
                if (Directory.Exists(p)) return p;
            }
            return null;
        }

        static string Find(string dir, params string[] pats)
        {
            var files = Directory.GetFiles(dir);
            foreach (var pat in pats)
                foreach (var f in files)
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    if (!(n.EndsWith(".png") || n.EndsWith(".jpg") || n.EndsWith(".jpeg") || n.EndsWith(".tga")) || n.Contains("preview")) continue;
                    if (n.Contains(pat)) return f;
                }
            return null;
        }

        internal static Color[] Fetch(string path, int size)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!t.LoadImage(File.ReadAllBytes(path), false)) throw new IOException("cannot decode " + path);
            var o = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    o[y * size + x] = t.width == size && t.height == size ? t.GetPixel(x, y) : t.GetPixelBilinear((x + 0.5f) / size, (y + 0.5f) / size);
            UnityEngine.Object.DestroyImmediate(t);
            return o;
        }

        static CityFacadeLibrary.Entry Pack(string dir, string name)
        {
            string color = Find(dir, "_color", "albedo", "basecolor");
            string nGL = Find(dir, "normalgl", "normal_opengl"), nDX = nGL == null ? Find(dir, "normaldx", "normal_directx") : null;
            string rough = Find(dir, "roughness"), metal = Find(dir, "metalness", "metallic"), ao = Find(dir, "ambientocclusion", "_ao_", "_ao.");
            if (color == null) { Debug.LogWarning("CityPbrPacker: " + name + " has no colour map; skipped"); return default; }
            string outDir = OutRoot + "/" + name; Directory.CreateDirectory(outDir);
            const int size = 2048;

            var c = Fetch(color, size); var cp = new Color32[c.Length];
            if (!Recipes.TryGetValue(name, out var rc)) rc = new Recipe { Tile = 20f, GlassMetal = 0.4f, GlassSmooth = 0.9f, StoneSmooth = 0.22f, Glass = Hex("#4A6B82", 1f), Stone = Hex("#CFC6B8", 0.5f) };
            for (int i = 0; i < cp.Length; i++) cp[i] = new Color32(B(c[i].r), B(c[i].g), B(c[i].b), 255);
            string pAlb = Write(outDir + "/" + name + "_BaseColor.png", cp, size);

            string pNrm = null;
            if (nGL != null || nDX != null)
            {
                var n = Fetch(nGL ?? nDX, size); var np = new Color32[n.Length];
                for (int i = 0; i < np.Length; i++) np[i] = new Color32(B(n[i].r), B(nDX != null ? 1f - n[i].g : n[i].g), B(n[i].b), 255);
                pNrm = Write(outDir + "/" + name + "_Normal.png", np, size);
            }

            string win = Find(dir, "window_mask");
            Color[] R = rough != null ? Fetch(rough, size) : null, A = ao != null ? Fetch(ao, size) : null, W = win != null ? Fetch(win, size) : null;
            var mp = new Color32[size * size];
            for (int i = 0; i < mp.Length; i++)
            {
                // glass mask: the scan's window mask when there is one, else the low-roughness (glossy) pixels of the scan
                float g = W != null ? SmoothThreshold(0.35f, 0.65f, W[i].r) : R != null ? 1f - SmoothThreshold(0.12f, 0.40f, R[i].r) : 0f;
                float sm = Mathf.Lerp(rc.StoneSmooth, rc.GlassSmooth, g);   // curtain-wall glass 0.90-0.96, stone / mullion / brick 0.15-0.30
                mp[i] = new Color32(B(g * rc.GlassMetal), A != null ? B(A[i].r) : (byte)255, B(g), B(sm));   // R metallic, G AO, B glass mask (the detail-mask slot), A smoothness
            }
            string pMask = Write(outDir + "/" + name + "_Mask.png", mp, size);

            AssetDatabase.Refresh();
            Configure(pAlb, true, false); if (pNrm != null) Configure(pNrm, false, true); Configure(pMask, false, false);
            return new CityFacadeLibrary.Entry
            {
                name = name, realMetres = rc.Tile, glassTint = rc.Glass, stoneTint = rc.Stone,
                albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(pAlb),
                normal = pNrm != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(pNrm) : null,
                mask = AssetDatabase.LoadAssetAtPath<Texture2D>(pMask),
            };
        }

        static float SmoothThreshold(float lower, float upper, float value)
        {
            float t = Mathf.InverseLerp(lower, upper, value);
            return Mathf.SmoothStep(0f, 1f, t);
        }

        internal static byte B(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);

        internal static string Write(string path, Color32[] px, int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            t.SetPixels32(px); t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            return path;
        }

        internal static void Configure(string path, bool srgb, bool normal)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = srgb;
            ti.alphaSource = srgb ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = true; ti.streamingMipmaps = false;
            ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 8; ti.wrapMode = TextureWrapMode.Repeat;
            ti.mipMapBias = 0f;   // never negative: no shimmer on the window grid
            ti.maxTextureSize = 2048; ti.isReadable = false;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }
    }
}
