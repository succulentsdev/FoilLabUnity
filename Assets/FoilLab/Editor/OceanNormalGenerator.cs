// OceanNormalGenerator.cs - bakes Resources/FoilLabOceanNormal.png: a seamlessly tileable slope map for WaterRealistic's ripple layers.
// A random-phase isotropic spectrum (height PSD ~ k^-3.5, band-limited well under Nyquist) is inverse-FFT'd (periodic by construction),
// differentiated spectrally to X / Y slopes, normalised to unit rms and stored as RG = slope / 4 * 0.5 + 0.5 (decode: (rg * 2 - 1) * 4).
// Replaces the old three-cosine detailLayer, whose plane-wave interference drew a hexagonal "quilted" lattice in smooth reflections.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FoilLab.EditorTools
{
    public static class OceanNormalGenerator
    {
        const int N = 1024;
        const string Path_ = "Assets/FoilLab/Resources/FoilLabOceanNormal.png";

        [MenuItem("FoilLab/Bake Ocean Normal Map")]
        public static void Bake()
        {
            var rng = new System.Random(20260613);
            var hRe = new double[N * N]; var hIm = new double[N * N];
            const double kMin = 3, kMax = N * 0.22;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    double kx = x < N / 2 ? x : x - N, ky = y < N / 2 ? y : y - N, k = Math.Sqrt(kx * kx + ky * ky);
                    if (k < kMin || k > kMax) continue;
                    double amp = Math.Pow(k, -1.75) * (0.6 + 0.8 * rng.NextDouble()) * Math.Min(1.0, (kMax - k) / (0.25 * kMax));   // soft roll-off at the band edge
                    double ph = rng.NextDouble() * 2 * Math.PI;
                    hRe[y * N + x] = amp * Math.Cos(ph); hIm[y * N + x] = amp * Math.Sin(ph);
                }
            // slopes: i * k * h, in the frequency domain
            var sxRe = new double[N * N]; var sxIm = new double[N * N]; var syRe = new double[N * N]; var syIm = new double[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    double kx = x < N / 2 ? x : x - N, ky = y < N / 2 ? y : y - N; int i = y * N + x;
                    sxRe[i] = -kx * hIm[i]; sxIm[i] = kx * hRe[i];
                    syRe[i] = -ky * hIm[i]; syIm[i] = ky * hRe[i];
                }
            Fft2(sxRe, sxIm); Fft2(syRe, syIm);   // real parts are the periodic slope fields
            double ss = 0; for (int i = 0; i < N * N; i++) ss += sxRe[i] * sxRe[i] + syRe[i] * syRe[i];
            double rms = Math.Sqrt(ss / (2.0 * N * N));
            var px = new Color32[N * N];
            for (int i = 0; i < N * N; i++)
            {
                double a = Math.Max(-1, Math.Min(1, sxRe[i] / rms / 4.0)), b = Math.Max(-1, Math.Min(1, syRe[i] / rms / 4.0));
                px[i] = new Color32((byte)Math.Round((a * 0.5 + 0.5) * 255), (byte)Math.Round((b * 0.5 + 0.5) * 255), 128, 255);
            }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false, true); tex.SetPixels32(px);
            Directory.CreateDirectory(Path.GetDirectoryName(Path_));
            File.WriteAllBytes(Path_, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(Path_, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(Path_);
            imp.textureType = TextureImporterType.Default; imp.sRGBTexture = false; imp.mipmapEnabled = true; imp.wrapMode = TextureWrapMode.Repeat;
            imp.filterMode = FilterMode.Trilinear; imp.anisoLevel = 8; imp.alphaSource = TextureImporterAlphaSource.None;
            imp.textureCompression = TextureImporterCompression.Uncompressed; imp.npotScale = TextureImporterNPOTScale.None; imp.maxTextureSize = N;
            imp.SaveAndReimport();
            Debug.Log("FoilLab: baked " + Path_ + " (" + N + "x" + N + ", slope rms " + rms.ToString("0.###") + " before normalisation)");
        }

        static void Fft2(double[] re, double[] im)
        {
            var r = new double[N]; var m = new double[N];
            for (int y = 0; y < N; y++) { Array.Copy(re, y * N, r, 0, N); Array.Copy(im, y * N, m, 0, N); Fft1(r, m); Array.Copy(r, 0, re, y * N, N); Array.Copy(m, 0, im, y * N, N); }
            for (int x = 0; x < N; x++)
            {
                for (int y = 0; y < N; y++) { r[y] = re[y * N + x]; m[y] = im[y * N + x]; }
                Fft1(r, m);
                for (int y = 0; y < N; y++) { re[y * N + x] = r[y]; im[y * N + x] = m[y]; }
            }
        }

        static void Fft1(double[] re, double[] im)   // in-place radix-2
        {
            for (int i = 1, j = 0; i < N; i++)
            {
                int bit = N >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit;
                if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
            }
            for (int len = 2; len <= N; len <<= 1)
            {
                double ang = 2 * Math.PI / len, wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < N; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        double xr = re[b] * cr - im[b] * ci, xi = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - xr; im[b] = im[a] - xi; re[a] += xr; im[a] += xi;
                        double t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t;
                    }
                }
            }
        }
    }
}
