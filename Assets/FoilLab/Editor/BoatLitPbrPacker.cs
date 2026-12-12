// BoatLitPbrPacker.cs — packs scanned PBR sets (ArtSource/PBR_Extracted/<Material>/) into FoilLab/BoatLit detail maps.
// Menu: Foil Lab / Pack PBR Library to BoatLit. Per material folder it writes Assets/FoilLab/Art/Materials/BoatPBR/<Material>_BoatDetail.png
//   R,G = surface slope from the OpenGL normal map (gradient = -n.xy / n.z, scaled so the 99th-percentile slope = 1, encoded 0.5 + 0.5 s)
//   B   = roughness as BoatLit reads it: an offset about the scan's mean roughness (0.5 + 0.5 off); the mean is kept in BoatPbrLibrary and the
//         material's _Roughness supplies the level, so a rule's smoothness is exact on average
//   A   = cavity / AO (1 = open): AO map, else the height / displacement map stretched to 0.4-1, else 1
// plus <Material>_Albedo.png (sRGB) when a colour map exists, then sets importers (linear detail, trilinear, aniso 16, repeat, 2048) and
// rebuilds Resources/BoatPbrLibrary.asset. Raw scans stay outside Assets/. Skipped on purpose: building facade sets.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FoilLab.EditorTools
{
    public static class BoatLitPbrPacker
    {
        const string OutDir = "Assets/FoilLab/Art/Materials/BoatPBR";
        const string LibPath = "Assets/FoilLab/Resources/BoatPbrLibrary.asset";
        static readonly string[] SkipContains = { "facade", "building" };

        [MenuItem("Foil Lab/Pack PBR Library to BoatLit")]
        public static void PackAll()
        {
            string src = FindSourceRoot();
            if (src == null) { Debug.LogError("BoatLitPbrPacker: ArtSource/PBR_Extracted not found above the project"); return; }
            Directory.CreateDirectory(OutDir);
            var entries = new List<BoatPbrLibrary.Entry>();
            foreach (var dir in Directory.GetDirectories(src))
            {
                string name = Path.GetFileName(dir);
                if (Array.Exists(SkipContains, s => name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                try { var e = Pack(dir, name); if (e.detail != null) entries.Add(e); }
                catch (Exception ex) { Debug.LogError("BoatLitPbrPacker: " + name + ": " + ex.Message); }
            }
            var lib = AssetDatabase.LoadAssetAtPath<BoatPbrLibrary>(LibPath);
            if (lib == null) { lib = ScriptableObject.CreateInstance<BoatPbrLibrary>(); AssetDatabase.CreateAsset(lib, LibPath); }
            lib.entries = entries.ToArray();
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            Debug.Log("BoatLitPbrPacker: packed " + entries.Count + " materials into " + OutDir);
        }

        static string FindSourceRoot()
        {
            for (var d = new DirectoryInfo(Application.dataPath); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "ArtSource", "PBR_Extracted");
                if (Directory.Exists(p)) return p;
            }
            return null;
        }

        static string Find(string dir, params string[] patterns)
        {
            var files = Directory.GetFiles(dir);
            foreach (var pat in patterns)
                foreach (var f in files)
                {
                    string n = Path.GetFileName(f).ToLowerInvariant();
                    if (!(n.EndsWith(".png") || n.EndsWith(".jpg") || n.EndsWith(".jpeg") || n.EndsWith(".tga")) || n.Contains("preview")) continue;
                    if (n.Contains(pat)) return f;
                }
            return null;
        }

        static Texture2D Load(string path)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);   // raw bytes, no colour-space conversion
            if (!t.LoadImage(File.ReadAllBytes(path), false)) throw new IOException("cannot decode " + path);
            return t;
        }

        // sample a map at the output size (nearest when equal, bilinear otherwise)
        static Color[] Fetch(Texture2D t, int size)
        {
            var o = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    o[y * size + x] = t.width == size && t.height == size ? t.GetPixel(x, y) : t.GetPixelBilinear((x + 0.5f) / size, (y + 0.5f) / size);
            return o;
        }

        static BoatPbrLibrary.Entry Pack(string dir, string name)
        {
            string nGL = Find(dir, "normalgl", "normal_opengl", "normal_gl");
            string nDX = nGL == null ? Find(dir, "normaldx", "normal_directx", "normal_direct", "normal_dx") : null;
            string nAny = nGL ?? nDX ?? Find(dir, "normal");
            string rough = Find(dir, "roughness"), gloss = rough == null ? Find(dir, "gloss") : null;
            string ao = Find(dir, "ambientocclusion", "_ao_", "_ao.", "_ao");
            string height = ao == null ? Find(dir, "displacement", "height") : null;
            string color = Find(dir, "_color", "albedo", "basecolor", "diffuse");
            if (nAny == null) { Debug.LogWarning("BoatLitPbrPacker: " + name + " has no normal map; skipped"); return default; }

            var tn = Load(nAny); int size = Mathf.Min(2048, Mathf.Max(tn.width, tn.height));
            var N = Fetch(tn, size); UnityEngine.Object.DestroyImmediate(tn);
            bool flipG = nGL == null && nDX != null;
            float[] R = FetchGray(rough ?? gloss, size, gloss != null), C = FetchGray(ao ?? height, size, false);
            float meanR = 0.5f;
            if (R != null) { double s = 0; foreach (var v in R) s += v; meanR = (float)(s / R.Length); }
            if (ao == null && C != null) StretchTo(C, 0.4f);

            var gx = new float[size * size]; var gy = new float[size * size];
            var mags = new float[size * size];
            for (int i = 0; i < N.Length; i++)
            {
                float nx = N[i].r * 2f - 1f, ny = N[i].g * 2f - 1f;
                if (flipG) ny = -ny;
                float nz = Mathf.Max(Mathf.Sqrt(Mathf.Max(0f, 1f - nx * nx - ny * ny)), 0.2f);
                gx[i] = -nx / nz; gy[i] = -ny / nz;
                mags[i] = Mathf.Max(Mathf.Abs(gx[i]), Mathf.Abs(gy[i]));
            }
            var sorted = (float[])mags.Clone(); Array.Sort(sorted);
            float scale = Mathf.Max(sorted[(int)(sorted.Length * 0.99f)], 1e-3f);

            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++)
            {
                float off = R != null ? Mathf.Clamp(R[i] - meanR, -1f, 1f) : 0f;
                px[i] = new Color32(Enc(Mathf.Clamp(gx[i] / scale, -1f, 1f)), Enc(Mathf.Clamp(gy[i] / scale, -1f, 1f)), Enc(off),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(C != null ? C[i] : 1f) * 255f));
            }
            string detailPath = Write(name + "_BoatDetail.png", px, size);

            string albedoPath = null;
            if (color != null)
            {
                var tc = Load(color); int cs = Mathf.Min(2048, Mathf.Max(tc.width, tc.height));
                var cc = Fetch(tc, cs); UnityEngine.Object.DestroyImmediate(tc);
                var cp = new Color32[cs * cs];
                for (int i = 0; i < cp.Length; i++) cp[i] = new Color32((byte)Mathf.RoundToInt(cc[i].r * 255f), (byte)Mathf.RoundToInt(cc[i].g * 255f), (byte)Mathf.RoundToInt(cc[i].b * 255f), 255);
                albedoPath = Write(name + "_Albedo.png", cp, cs);
            }
            AssetDatabase.Refresh();
            Configure(detailPath, false);
            if (albedoPath != null) Configure(albedoPath, true);
            return new BoatPbrLibrary.Entry
            {
                name = name, meanRoughness = meanR,
                detail = AssetDatabase.LoadAssetAtPath<Texture2D>(detailPath),
                albedo = albedoPath != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath) : null,
            };
        }

        static float[] FetchGray(string path, int size, bool invert)
        {
            if (path == null) return null;
            var t = Load(path); var c = Fetch(t, size); UnityEngine.Object.DestroyImmediate(t);
            var o = new float[c.Length];
            for (int i = 0; i < o.Length; i++) { float g = c[i].r; o[i] = invert ? 1f - g : g; }
            return o;
        }

        static void StretchTo(float[] a, float lo)
        {
            var s = (float[])a.Clone(); Array.Sort(s);
            float p5 = s[(int)(s.Length * 0.05f)], p95 = s[(int)(s.Length * 0.95f)], d = Mathf.Max(p95 - p5, 1e-4f);
            for (int i = 0; i < a.Length; i++) a[i] = Mathf.Lerp(lo, 1f, Mathf.Clamp01((a[i] - p5) / d));
        }

        static byte Enc(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f + 0.5f * v) * 255f);

        static string Write(string file, Color32[] px, int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            t.SetPixels32(px); t.Apply();
            string path = OutDir + "/" + file;
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
            return path;
        }

        static void Configure(string path, bool srgb)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = srgb;
            ti.alphaSource = srgb ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = true;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 16;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.maxTextureSize = 2048;
            ti.isReadable = false;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }
    }
}
