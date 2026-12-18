// HdriSkyImporter.cs — imports the sky HDRIs (.hdr / .exr) in Assets/FoilLab/Art/Sky as HDRP cubemaps (lat-long, specular convolution,
// BC6H HQ, clamp, mips) and builds Resources/FoilLabHdriSky.asset. Each picture is first read once as a readable 2D lat-long to find the
// sun (or moon) disc and the upper-hemisphere irradiance, so the directional light lands on the sun in the image whatever the file is.
// Menu: FoilLab > Sky > Build HDRI Library. Presets are ordered by sun height, night first.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FoilLab.EditorTools
{
    public sealed class HdriSkyPostprocessor : AssetPostprocessor
    {
        public const string Folder = "Assets/FoilLab/Art/Sky/";
        public static bool Analyzing;

        public static bool IsSky(string p) => p.StartsWith(Folder) && (p.EndsWith(".hdr") || p.EndsWith(".exr"));

        void OnPreprocessTexture()
        {
            if (!IsSky(assetPath)) return;
            var t = (TextureImporter)assetImporter;
            if (Analyzing) ConfigureReadable(t); else Configure(t);
        }

        public static void ConfigureReadable(TextureImporter t)
        {
            t.textureType = TextureImporterType.Default; t.textureShape = TextureImporterShape.Texture2D;
            t.sRGBTexture = false; t.isReadable = true; t.mipmapEnabled = false; t.maxTextureSize = 2048;
            t.textureCompression = TextureImporterCompression.Uncompressed; t.wrapMode = TextureWrapMode.Clamp;
        }

        public static void Configure(TextureImporter t)
        {
            t.textureType = TextureImporterType.Default;
            t.textureShape = TextureImporterShape.TextureCube;
            t.generateCubemap = TextureImporterGenerateCubemap.Cylindrical;   // lat-long
            // Convolution Type = None: the specular convolution made every import take minutes (it ground the editor to a halt), and
            // HDRP's HDRI sky and ambient probe do their own filtering. Not in the public TextureImporter API, so set the serialized field.
            var so = new SerializedObject(t);
            var conv = so.FindProperty("m_CubemapConvolution");
            if (conv != null) { conv.intValue = 0; so.ApplyModifiedPropertiesWithoutUndo(); }
            t.sRGBTexture = false;
            t.isReadable = false;
            t.mipmapEnabled = true;
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Trilinear;
            t.textureCompression = TextureImporterCompression.CompressedHQ;   // BC6H for HDR
            t.maxTextureSize = 2048;   // sources are 4000x2000 / 4096x2048 half-float EXRs; 2048 keeps imports fast
            t.crunchedCompression = false;
        }
    }

    public static class HdriSkyLibraryBuilder
    {
        static string Label(string file)
        {
            switch (file)
            {
                case "DuskPretty": return "Golden hour";
                case "Dusk": return "Sunset";
                case "AfternoonSunny": return "Clear afternoon";
                case "AfternoonCloudy": return "Overcast afternoon";
                case "Afternoon": return "Bright afternoon";
                case "cloudyblueskyhdri": return "Cloudy blue sky";
                case "cloudyblueskywithyellow": return "Cloudy, yellow light";
                case "manycloudsbutbluesky": return "Many clouds, blue sky";
                case "nighthdri": return "Night";
                case "partlycloudy": return "Partly cloudy";
                case "purebluesky": return "Pure blue sky";
                case "semicloudysky": return "Semi-cloudy";
                default: return file;
            }
        }

        // Only HDRI sky 5/12 ships (VisualPresets.Combos); every HDRI in the library is loaded with it (64 MB each), so the rest stay out.
        static bool Shipped(string file) => file == "cloudyblueskywithyellow";

        // build the library once on load when it is missing (first open after the HDRIs are added)
        [InitializeOnLoadMethod]
        static void BuildIfMissing()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (AssetDatabase.LoadAssetAtPath<HdriSkyLibrary>("Assets/FoilLab/Resources/FoilLabHdriSky.asset") == null
                    && AssetDatabase.FindAssets("t:Texture", new[] { "Assets/FoilLab/Art/Sky" }).Length > 0) Build();
            };
        }

        [MenuItem("FoilLab/Sky/Build HDRI Library")]
        public static void Build()
        {
            var files = new List<string>();
            foreach (var g in AssetDatabase.FindAssets("t:Texture", new[] { "Assets/FoilLab/Art/Sky" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (HdriSkyPostprocessor.IsSky(p) && Shipped(Path.GetFileNameWithoutExtension(p))) files.Add(p);
            }
            var list = new List<HdriSkyPreset>();
            foreach (var path in files)
            {
                HdriSkyPreset preset = null;
                try
                {
                    HdriSkyPostprocessor.Analyzing = true;
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    if (tex != null) preset = Analyze(tex, Path.GetFileNameWithoutExtension(path));
                }
                finally
                {
                    HdriSkyPostprocessor.Analyzing = false;
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                }
                var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
                if (preset == null || cube == null) { Debug.LogWarning("HDRI " + path + " did not analyse / import as a Cubemap"); continue; }
                preset.cubemap = cube;
                list.Add(preset);
            }
            list.Sort((a, b) => Key(a).CompareTo(Key(b)));
            var lib = ScriptableObject.CreateInstance<HdriSkyLibrary>();
            lib.presets = list.ToArray();
            const string outPath = "Assets/FoilLab/Resources/FoilLabHdriSky.asset";
            AssetDatabase.DeleteAsset(outPath);
            AssetDatabase.CreateAsset(lib, outPath);
            AssetDatabase.SaveAssets();
            foreach (var p in list) Debug.Log($"HDRI {p.name}: sun yaw {p.sunYawDeg:F1} elev {p.sunElevationDeg:F1} {p.sunKelvin:F0}K sun {p.sunLux:F0} lux, sky {p.skyLux:F0} lux, EV {p.ev100:F1}");
            Debug.Log("FoilLab HDRI library: " + list.Count + " presets -> " + outPath);
        }

        static float Key(HdriSkyPreset p) => p.name == "Night" ? -90f : p.sunElevationDeg;   // night first, then by sun height

        static HdriSkyPreset Analyze(Texture2D tex, string file)
        {
            int W = tex.width, H = tex.height;
            var px = tex.GetPixels();   // editor-time only
            var lum = new float[px.Length];
            float max = 0f;
            for (int i = 0; i < px.Length; i++)
            {
                float l = 0.2126f * px[i].r + 0.7152f * px[i].g + 0.0722f * px[i].b;
                if (float.IsNaN(l) || float.IsInfinity(l) || l < 0f) l = 0f;
                lum[i] = l; if (l > max) max = l;
            }
            // median of the upper hemisphere (sampled)
            var samp = new List<float>();
            for (int y = H / 2; y < H; y += 4) for (int x = 0; x < W; x += 4) samp.Add(lum[y * W + x]);
            samp.Sort();
            float med = Mathf.Max(samp[samp.Count / 2], 1e-6f);

            // disc: centroid of pixels above half the peak, upper hemisphere only
            double sw = 0, sx = 0, sy = 0; int discPx = 0;
            for (int y = H / 2; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float l = lum[y * W + x];
                    if (l >= max * 0.5f) { sw += l; sx += l * x; sy += l * y; discPx++; }
                }
            double cx = sx / sw, cy = sy / sw;
            double u = (cx + 0.5) / W, v = (cy + 0.5) / H;
            double a = 2 * System.Math.PI * (1 - u), el = (v - 0.5) * System.Math.PI;   // HDRP DirectionToLatLongCoordinate, inverted
            double dx = System.Math.Sin(a) * System.Math.Cos(el), dz = -System.Math.Cos(a) * System.Math.Cos(el);
            float yaw = (float)(System.Math.Atan2(dx, dz) * 180 / System.Math.PI); if (yaw < 0) yaw += 360f;
            float elev = (float)(el * 180 / System.Math.PI);

            // cosine-weighted upper-hemisphere irradiance, split into sky and "disc" (pixels > 40x the median)
            double sky = 0, disc = 0;
            for (int y = H / 2; y < H; y++)
            {
                double e = ((y + 0.5) / H - 0.5) * System.Math.PI;
                double dw = System.Math.Cos(e) * (2 * System.Math.PI / W) * (System.Math.PI / H) * System.Math.Sin(e);
                for (int x = 0; x < W; x++)
                {
                    float l = lum[y * W + x];
                    if (l > med * 40f) disc += l * dw; else sky += l * dw;
                }
            }
            bool night = file.ToLowerInvariant().Contains("night");
            bool directSun = !night && max > med * 60f;   // a real sun disc vs a hidden / overcast one
            float s = Mathf.Sin(Mathf.Max(elev, 0f) * Mathf.Deg2Rad);
            var p = new HdriSkyPreset { name = Label(file), sunYawDeg = yaw, sunElevationDeg = elev };
            float warm = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elev / 30f));
            if (night)
            {   // the bright disc is the moon: faint cool light, the sky scaled to moonlit-night illuminance
                p.sunKelvin = 4100f; p.sunLux = 0.25f; p.skyLux = 0.05f; p.ev100 = 0f; p.sunElevationDeg = Mathf.Max(elev, 5f);
            }
            else
            {
                p.sunKelvin = Mathf.Lerp(2300f, 5800f, warm);
                float directLux = 110000f * Mathf.Pow(Mathf.Max(s, 0.02f), 0.6f) * (directSun ? 1f : 0.2f);   // ~24k lux at 4.5 deg, ~87k at 42 deg
                p.skyLux = (directSun ? 18000f : 28000f) * Mathf.Lerp(0.12f, 1f, Mathf.Clamp01(elev / 40f));
                // the disc still in the picture lights the ambient probe: take that share off the directional light
                float ambientFromDisc = sky > 0 ? (float)(disc / sky) * p.skyLux : 0f;
                p.sunLux = Mathf.Max(directLux - ambientFromDisc, directLux * 0.35f);
                p.ev100 = Mathf.Lerp(9.5f, directSun ? 14.5f : 12.5f, Mathf.Clamp01(elev / 40f));
            }
            p.upperHemisphereIrradiance = Mathf.Max((float)sky, 1e-4f);
            return p;
        }
    }
}
