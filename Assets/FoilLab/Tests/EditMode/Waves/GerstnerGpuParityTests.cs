// GerstnerGpuParityTests.cs — the CPU wave query and the GPU water surface are one sea. Runs Shaders/Include/
// FoilLabGerstner.hlsl (exactly what WaterRealistic's vertex stage evaluates) in a compute shader over a cloud of
// undisplaced points, then asks WaveModel.SampleWave for the height at each DISPLACED point the GPU produced: the two
// must agree within 2 cm, across wind speeds (steepness up to the MaxKH cap), wavelength scales and a shelter grid with
// land in it. Needs a GPU (skipped under -nographics).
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

        static WaveModel Sea(double windKt, double fetchKm, double depth, double lenScale)
        {
            var w = new WaveModel(WaveSpectrum.Sea);
            w.SetSea(SeaConditions.Lake(windKt * SimMath.KT, -Math.PI / 2 + 0.4, fetchKm * 1000, depth));
            w.SetLengthScale(lenScale);
            for (int i = 0; i < 400; i++) w.Update(1.0 / 60, windKt * SimMath.KT, -Math.PI / 2 + 0.4);   // settle the smoothing
            return w;
        }

        /// <summary>Largest |CPU − GPU| height (m) over n points; also returns the worst point's description.</summary>
        static double MaxError(WaveModel w, double t, int n, double cx, double cz, double radius, out string worst)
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

        [TestCase(6, 8, 30, 1.0)]
        [TestCase(14, 10, 40, 1.0)]
        [TestCase(25, 30, 60, 1.0)]
        [TestCase(35, 60, 150, 1.0)]     // storm: steepness at the MaxKH cap
        [TestCase(18, 10, 40, 0.5)]      // short, steep chop
        [TestCase(18, 10, 40, 2.5)]      // long swell
        public void SeaSpectrum_CpuQueryMatchesGpuSurface(double windKt, double fetchKm, double depth, double lenScale)
        {
            var w = Sea(windKt, fetchKm, depth, lenScale);
            foreach (double t in new[] { 0.0, 37.25, 611.5 })
            {
                double e = MaxError(w, t, 2048, 40, -25, 120, out string worst);
                TestContext.WriteLine($"U {windKt} kt, F {fetchKm} km, h {depth} m, L×{lenScale}, t {t}: max |cpu-gpu| {e * 100:F3} cm; Hs {w.Hs():F2} m");
                Assert.That(e, Is.LessThan(Tolerance), worst);
            }
        }

        [Test]
        public void LegacyJonswap_CpuQueryMatchesGpuSurface()
        {
            var w = new WaveModel(WaveSpectrum.Jonswap, WaveMode.Chop);
            for (int i = 0; i < 400; i++) w.Update(1.0 / 60, 18 * SimMath.KT, -Math.PI / 2);
            double e = MaxError(w, 12.5, 2048, 0, 0, 80, out string worst);
            Assert.That(e, Is.LessThan(Tolerance), worst);
        }

        [Test]
        public void ShelterGrid_ShoreAttenuationMatchesGpu()
        {
            var w = Sea(20, 15, 30, 1.0);
            // a 400 m square lake grid with a headland: land on the west third, shoaling toward it
            var g = new ShelterGrid(128, -200, -200, 400.0 / 128, 32);
            for (int j = 0; j < 128; j++)
            for (int i = 0; i < 128; i++)
            {
                double x = -200 + (i + 0.5) * g.Cell, z = -200 + (j + 0.5) * g.Cell;
                double land = -80 + 40 * Math.Sin(z / 60);
                g.Depth[j * 128 + i] = x < land ? 0f : (float)Math.Min(25, (x - land) * 0.15);
            }
            g.ComputeFetch(2000);
            w.SetShelter(g);
            double e = MaxError(w, 20, 4096, -60, 0, 140, out string worst);
            Assert.That(e, Is.LessThan(Tolerance), worst);
        }
    }
}
