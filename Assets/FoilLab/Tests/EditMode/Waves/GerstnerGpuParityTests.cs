// GerstnerGpuParityTests.cs — the CPU wave query and the GPU water surface are one sea. Runs Shaders/Include/
// FoilLabGerstner.hlsl (exactly what WaterRealistic's vertex stage evaluates) in a compute shader over a cloud of
// undisplaced mesh points, then asks WaveModel.SampleWave for the height at each DISPLACED point the GPU produced: the two
// must agree within 2 cm. The Sea spectrum (kernel DisplaceSea, fed by SeaField.FillGpu and WaveFieldUpload.Pack exactly as
// the app feeds the water) runs for the Lake, Bay and Ocean regimes from calm to a gale, at render times up to 4 hours, with a
// shore grid (wind-sea / swell attenuation, depth) in it. The legacy JONSWAP path keeps its own check. Needs a GPU (skipped
// under -nographics); SeaSpectrumTests mirrors the same shader maths in float on the CPU and runs everywhere.
using System;
using FoilLab.Sim;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab.Tests
{
    public class GerstnerGpuParityTests
    {
        const string CsPath = "Assets/FoilLab/Shaders/Compute/GerstnerParity.compute";
        const double Tolerance = 0.02;

        static ComputeShader Cs()
        {
            if (!SystemInfo.supportsComputeShaders || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("no GPU / compute support (run without -nographics)");
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>(CsPath);
            Assert.That(cs, Is.Not.Null, CsPath);
            return cs;
        }

        static WaveModel Sea(SeaRegime r, double windKt, ShelterGrid grid = null)
        {
            SeaSpectrumTests.Site(r, out double fetchKm, out double depth);
            var w = new WaveModel(WaveSpectrum.Sea);
            w.SetSeaState(SeaStateParams.For(r));
            w.SetSea(SeaConditions.Lake(windKt * SimMath.KT, -Math.PI / 2 + 0.4, fetchKm * 1000, depth));
            if (grid != null) w.SetShelter(grid);
            for (int i = 0; i < 400; i++) w.Update(0.5, windKt * SimMath.KT, -Math.PI / 2 + 0.4);   // settle the smoothing
            return w;
        }

        /// <summary>Largest |CPU − GPU| height (m) over n mesh points round (cx, cz), the water mesh's origin at (ox, oz).</summary>
        static double SeaMaxError(WaveModel w, double t, int n, double cx, double cz, double radius, double ox, double oz, out string worst)
        {
            var cs = Cs(); int kernel = cs.FindKernel("DisplaceSea");
            var a = new float[SeaField.MaxSlots * SeaField.GpuStride]; var b = new float[SeaField.MaxSlots * SeaField.GpuStride]; var cfg = new float[SeaField.GpuConfig];
            w.FillSea(t, ox, oz, a, b, cfg);
            var A = new Vector4[SeaField.MaxSlots]; var B = new Vector4[SeaField.MaxSlots];
            for (int i = 0; i < SeaField.MaxSlots; i++)
            {
                int o = i * SeaField.GpuStride;
                A[i] = new Vector4(a[o], a[o + 1], a[o + 2], a[o + 3]); B[i] = new Vector4(b[o], b[o + 1], b[o + 2], b[o + 3]);
            }
            cs.SetVectorArray("uSeaA", A); cs.SetVectorArray("uSeaB", B);
            cs.SetVector("uSeaCfg0", new Vector4(cfg[0], cfg[1], cfg[2], cfg[3]));
            cs.SetVector("uSeaCfg1", new Vector4(cfg[4], cfg[5], cfg[6], cfg[7]));
            cs.SetVector("uSeaCfg2", new Vector4(cfg[8], cfg[9], cfg[10], cfg[11]));
            var env = new Vector4[SeaField.EnvTerms];
            for (int e = 0; e < SeaField.EnvTerms; e++) { int o = 12 + 4 * e; env[e] = new Vector4(cfg[o], cfg[o + 1], cfg[o + 2], cfg[o + 3]); }
            cs.SetVectorArray("uSeaEnv", env);
            Texture2D tex;
            var g = w.Shelter;
            if (g != null)
            {
                var rgba = new float[g.N * g.N * 4]; WaveFieldUpload.Pack(g, rgba);
                tex = new Texture2D(g.N, g.N, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point };
                tex.SetPixelData(rgba, 0); tex.Apply(false, false);
                cs.SetVector("uWaveAttenXf", new Vector4((float)g.X0, (float)g.Z0, (float)g.Cell, g.N)); cs.SetFloat("uWaveAttenOn", 1);
            }
            else
            {
                tex = new Texture2D(2, 2, TextureFormat.RGBAFloat, false, true);
                cs.SetVector("uWaveAttenXf", new Vector4(0, 0, 1, 2)); cs.SetFloat("uWaveAttenOn", 0);
            }
            cs.SetTexture(kernel, "uWaveAtten", tex);

            var rnd = new System.Random(4321);
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++) pts[i] = new Vector2((float)(cx - ox + (rnd.NextDouble() * 2 - 1) * radius), (float)(cz - oz + (rnd.NextDouble() * 2 - 1) * radius));
            var inBuf = new ComputeBuffer(n, 8); var outBuf = new ComputeBuffer(n, 16);
            var res = new Vector4[n];
            try
            {
                inBuf.SetData(pts);
                cs.SetBuffer(kernel, "_In", inBuf); cs.SetBuffer(kernel, "_Out", outBuf); cs.SetInt("_Count", n);
                cs.Dispatch(kernel, (n + 63) / 64, 1, 1);
                outBuf.GetData(res);
            }
            finally { inBuf.Release(); outBuf.Release(); UnityEngine.Object.DestroyImmediate(tex); }

            double max = 0; worst = "";
            for (int i = 0; i < n; i++)
            {
                double x = ox + res[i].x, z = oz + res[i].z;
                w.SampleWave(x, z, t, true, out var s);   // what the boat rides there
                double e = Math.Abs(s.Height - res[i].y);
                if (e > max) { max = e; worst = $"local=({pts[i].x:F2},{pts[i].y:F2}) gpu=({x:F3},{res[i].y:F4},{z:F3}) cpu h={s.Height:F4} src=({s.SourceX:F2},{s.SourceZ:F2}) fw gpu {res[i].w:F3} cpu {s.Attenuation:F3}"; }
            }
            return max;
        }

        [TestCase(SeaRegime.Lake, 0)]
        [TestCase(SeaRegime.Lake, 8)]
        [TestCase(SeaRegime.Lake, 20)]
        [TestCase(SeaRegime.Lake, 40)]
        [TestCase(SeaRegime.Bay, 0)]
        [TestCase(SeaRegime.Bay, 12)]
        [TestCase(SeaRegime.Bay, 30)]
        [TestCase(SeaRegime.Ocean, 5)]
        [TestCase(SeaRegime.Ocean, 20)]
        [TestCase(SeaRegime.Ocean, 35)]
        public void SeaRegime_CpuQueryMatchesGpuSurface(SeaRegime r, double windKt)
        {
            var w = Sea(r, windKt);
            foreach (double t in new[] { 0.0, 37.25, 611.5, 3600.125, 14399.5 })
            {
                double e = SeaMaxError(w, t, 2048, 40, -25, 120, 32, -64, out string worst);
                TestContext.WriteLine($"{r} {windKt} kt, t {t}: max |cpu-gpu| {e * 100:F3} cm; Hs {w.Hs():F2} m");
                Assert.That(e, Is.LessThan(Tolerance), worst);
            }
        }

        [TestCase(SeaRegime.Lake)]
        [TestCase(SeaRegime.Bay)]
        [TestCase(SeaRegime.Ocean)]
        public void ShoreGrid_AttenuationShoalingAndDepthCap_MatchGpu(SeaRegime r)
        {
            // a 400 m square grid with a headland: land on the west third, shoaling toward it
            var g = new ShelterGrid(128, -200, -200, 400.0 / 128, 32);
            for (int j = 0; j < 128; j++)
            for (int i = 0; i < 128; i++)
            {
                double x = -200 + (i + 0.5) * g.Cell, z = -200 + (j + 0.5) * g.Cell;
                double land = -80 + 40 * Math.Sin(z / 60);
                g.Depth[j * 128 + i] = x < land ? 0f : (float)Math.Min(25, (x - land) * 0.15);
            }
            g.ComputeFetch(2000);
            var w = Sea(r, 22, g);
            double e = SeaMaxError(w, 20, 4096, -60, 0, 140, 0, 0, out string worst);
            Assert.That(e, Is.LessThan(Tolerance), worst);
        }

        // ---- the spectral FFT ocean (WaveModel.SetSpectral): FftOceanUpload's textures + uFft, kernel DisplaceFft ----------
        static WaveModel Fft(SeaRegime r, double windKt, ShelterGrid grid = null)
        {
            var w = Sea(r, windKt, grid);
            w.SetSpectral(true, synchronous: true);
            return w;
        }

        /// <summary>Largest |CPU − GPU| height (m) for the spectral ocean, as SeaMaxError.</summary>
        static double FftMaxError(WaveModel w, double t, int n, double cx, double cz, double radius, double ox, double oz, out string worst)
        {
            var cs = Cs(); int kernel = cs.FindKernel("DisplaceFft");
            var up = new FftOceanUpload();
            Texture2D tex;
            var g = w.Shelter;
            if (g != null)
            {
                var rgba = new float[g.N * g.N * 4]; WaveFieldUpload.Pack(g, rgba);
                tex = new Texture2D(g.N, g.N, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point };
                tex.SetPixelData(rgba, 0); tex.Apply(false, false);
                cs.SetVector("uWaveAttenXf", new Vector4((float)g.X0, (float)g.Z0, (float)g.Cell, g.N)); cs.SetFloat("uWaveAttenOn", 1);
            }
            else
            {
                tex = new Texture2D(2, 2, TextureFormat.RGBAFloat, false, true);
                cs.SetVector("uWaveAttenXf", new Vector4(0, 0, 1, 2)); cs.SetFloat("uWaveAttenOn", 0);
            }
            cs.SetTexture(kernel, "uWaveAtten", tex);
            cs.SetVector("_Origin", new Vector4((float)ox, (float)oz, 0, 0));
            var rnd = new System.Random(4321);
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++) pts[i] = new Vector2((float)(cx - ox + (rnd.NextDouble() * 2 - 1) * radius), (float)(cz - oz + (rnd.NextDouble() * 2 - 1) * radius));
            var inBuf = new ComputeBuffer(n, 8); var outBuf = new ComputeBuffer(n, 16);
            var res = new Vector4[n];
            try
            {
                up.Prepare(w.Ocean, t, ox, oz);
                up.Apply(cs, kernel);
                inBuf.SetData(pts);
                cs.SetBuffer(kernel, "_In", inBuf); cs.SetBuffer(kernel, "_Out", outBuf); cs.SetInt("_Count", n);
                cs.Dispatch(kernel, (n + 63) / 64, 1, 1);
                outBuf.GetData(res);
            }
            finally { inBuf.Release(); outBuf.Release(); UnityEngine.Object.DestroyImmediate(tex); up.Dispose(); }

            double max = 0; worst = "";
            for (int i = 0; i < n; i++)
            {
                double x = ox + res[i].x, z = oz + res[i].z;
                w.SampleWave(x, z, t, true, out var s);
                double e = Math.Abs(s.Height - res[i].y);
                if (e > max) { max = e; worst = $"local=({pts[i].x:F2},{pts[i].y:F2}) gpu=({x:F3},{res[i].y:F4},{z:F3}) cpu h={s.Height:F4} src=({s.SourceX:F2},{s.SourceZ:F2}) f1 gpu {res[i].w:F3} cpu {s.Attenuation:F3}"; }
            }
            return max;
        }

        [TestCase(SeaRegime.Lake, 8)]
        [TestCase(SeaRegime.Lake, 30)]
        [TestCase(SeaRegime.Bay, 12)]
        [TestCase(SeaRegime.Bay, 30)]
        [TestCase(SeaRegime.Ocean, 10)]
        [TestCase(SeaRegime.Ocean, 30)]
        public void SpectralOcean_CpuQueryMatchesGpuSurface(SeaRegime r, double windKt)
        {
            var w = Fft(r, windKt);
            try
            {
                foreach (double t in new[] { 0.0, 37.25, 611.517, 3600.125, 14399.5 })
                {
                    // mesh origin far from 0: the textures' origin in grid cells must carry it exactly
                    double e = FftMaxError(w, t, 2048, 40 + t, -25, 120, 32 + t, -64, out string worst);
                    TestContext.WriteLine($"FFT {r} {windKt} kt, t {t}: max |cpu-gpu| {e * 100:F3} cm; Hs {w.Hs():F2} m");
                    Assert.That(e, Is.LessThan(Tolerance), worst);
                }
            }
            finally { w.SetSpectral(false); }
        }

        [TestCase(SeaRegime.Bay)]
        [TestCase(SeaRegime.Ocean)]
        public void SpectralOcean_ShoreGrid_MatchesGpu(SeaRegime r)
        {
            var g = new ShelterGrid(128, -200, -200, 400.0 / 128, 32);
            for (int j = 0; j < 128; j++)
            for (int i = 0; i < 128; i++)
            {
                double x = -200 + (i + 0.5) * g.Cell, z = -200 + (j + 0.5) * g.Cell;
                double land = -80 + 40 * Math.Sin(z / 60);
                g.Depth[j * 128 + i] = x < land ? 0f : (float)Math.Min(25, (x - land) * 0.15);
            }
            g.ComputeFetch(2000);
            var w = Fft(r, 22, g);
            try
            {
                double e = FftMaxError(w, 20, 4096, -60, 0, 140, 0, 0, out string worst);
                Assert.That(e, Is.LessThan(Tolerance), worst);
            }
            finally { w.SetSpectral(false); }
        }

        /// <summary>Largest |CPU − GPU| height (m) over n points; also returns the worst point's description.</summary>
        static double LegacyMaxError(WaveModel w, double t, int n, double cx, double cz, double radius, out string worst)
        {
            var cs = Cs(); int kernel = cs.FindKernel("Displace");
            var ax = new double[WaveModel.NW]; var az = new double[WaveModel.NW]; var ak = new double[WaveModel.NW]; var aom = new double[WaveModel.NW];
            var ba = new double[WaveModel.NW]; var bha = new double[WaveModel.NW]; var bph = new double[WaveModel.NW]; var blam = new double[WaveModel.NW];
            w.FillUniforms(ax, az, ak, aom, ba, bha, bph, blam);
            var A = new Vector4[WaveModel.NW]; var B = new Vector4[WaveModel.NW];
            for (int i = 0; i < WaveModel.NW; i++)
            {
                A[i] = new Vector4((float)ax[i], (float)az[i], (float)ak[i], (float)aom[i]);
                B[i] = new Vector4((float)ba[i], (float)bha[i], (float)bph[i], (float)blam[i]);
            }
            cs.SetVectorArray("uWaveA", A); cs.SetVectorArray("uWaveB", B);
            cs.SetFloat("uTime", (float)t);
            Texture2D tex;
            var g = w.Shelter;
            if (g != null)
            {
                tex = new Texture2D(g.N, g.N, TextureFormat.RFloat, false, true) { filterMode = FilterMode.Point };
                tex.SetPixelData(g.Atten, 0); tex.Apply(false, false);
                cs.SetVector("uWaveAttenXf", new Vector4((float)g.X0, (float)g.Z0, (float)g.Cell, g.N)); cs.SetFloat("uWaveAttenOn", 1);
            }
            else
            {
                tex = new Texture2D(2, 2, TextureFormat.RFloat, false, true);
                cs.SetVector("uWaveAttenXf", new Vector4(0, 0, 1, 2)); cs.SetFloat("uWaveAttenOn", 0);
            }
            cs.SetTexture(kernel, "uWaveAtten", tex);

            var rnd = new System.Random(1234);
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++) pts[i] = new Vector2((float)(cx + (rnd.NextDouble() * 2 - 1) * radius), (float)(cz + (rnd.NextDouble() * 2 - 1) * radius));
            var inBuf = new ComputeBuffer(n, 8); var outBuf = new ComputeBuffer(n, 16);
            var res = new Vector4[n];
            try
            {
                inBuf.SetData(pts);
                cs.SetBuffer(kernel, "_In", inBuf); cs.SetBuffer(kernel, "_Out", outBuf); cs.SetInt("_Count", n);
                cs.Dispatch(kernel, (n + 63) / 64, 1, 1);
                outBuf.GetData(res);
            }
            finally { inBuf.Release(); outBuf.Release(); UnityEngine.Object.DestroyImmediate(tex); }

            double max = 0; worst = "";
            for (int i = 0; i < n; i++)
            {
                w.SampleWave(res[i].x, res[i].z, t, false, out var s);
                double e = Math.Abs(s.Height - res[i].y);
                if (e > max) { max = e; worst = $"p=({pts[i].x:F2},{pts[i].y:F2}) gpu=({res[i].x:F3},{res[i].y:F4},{res[i].z:F3}) cpu h={s.Height:F4} src=({s.SourceX:F2},{s.SourceZ:F2}) atten gpu {res[i].w:F3} cpu {s.Attenuation:F3}"; }
            }
            return max;
        }

        [Test]
        public void LegacyJonswap_CpuQueryMatchesGpuSurface()
        {
            var w = new WaveModel(WaveSpectrum.Jonswap, WaveMode.Chop);
            for (int i = 0; i < 400; i++) w.Update(1.0 / 60, 18 * SimMath.KT, -Math.PI / 2);
            double e = LegacyMaxError(w, 12.5, 2048, 0, 0, 80, out string worst);
            Assert.That(e, Is.LessThan(Tolerance), worst);
        }
    }
}
