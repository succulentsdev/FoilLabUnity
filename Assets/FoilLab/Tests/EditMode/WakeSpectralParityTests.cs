// WakeSpectralParityTests.cs — the GPU solver (WakeSpectralField + FoilLabWakeSpectral.compute) against the CPU reference
// (WakeSpectralReference) on the same towed synthetic hull. Runs in Unity only (needs compute shaders); Assert.Ignore otherwise.
// Docs/WAKE_OVERHAUL_PLAN.md 6.D. Tolerances: height and eta 1e-4 m, phi and w 1e-3, a 2e-2.
using System;
using FoilLab.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab.Tests
{
    public class WakeSpectralParityTests
    {
        const int N = 256;
        const double W = 30.0;
        const int Frames = 20;

        static HullSection[] Hull(double bowX, double z, double length = 4.9, double bMax = 0.15, double aMax = 0.034, int count = 33)
        {
            var s = new HullSection[count];
            for (int k = 0; k < count; k++)
            {
                double u = (double)k / (count - 1), sh = Math.Max(Math.Sin(Math.PI * u), 0);
                s[k] = new HullSection { X = bowX - u * length, Z = z, HalfBeam = bMax * Math.Sqrt(sh), Area = aMax * sh, Spacing = length / (count - 1) };
            }
            return s;
        }

        static float[] Read(RenderTexture rt, int channels)
        {
            var req = AsyncGPUReadback.Request(rt);
            req.WaitForCompletion();
            Assert.IsFalse(req.hasError, "GPU readback failed for " + rt.name);
            var data = req.GetData<float>();
            Assert.AreEqual(rt.width * rt.height * channels, data.Length, "unexpected readback size for " + rt.name);
            return data.ToArray();
        }

        static double MaxDiff(float[] gpu, int gpuStride, int gpuChannel, float[] cpu)
        {
            double worst = 0;
            for (int i = 0; i < cpu.Length; i++)
                worst = Math.Max(worst, Math.Abs(gpu[i * gpuStride + gpuChannel] - cpu[i]));
            return worst;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GpuMatchesCpuReference(bool withPoint)
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("compute shaders are not supported on this device");
            var cs = Resources.Load<ComputeShader>("FoilLabWakeSpectral");
            if (cs == null) Assert.Ignore("Resources/FoilLabWakeSpectral.compute not found");

            var field = new WakeSpectralField();
            try
            {
                field.Init(N, W, cs);
                if (!field.Supported) Assert.Ignore("WakeSpectralField is not supported on this device (formats or kernels)");

                var cpu = new WakeSpectralReference(N, W);
                cpu.Clear();
                // identical settings (the defaults already agree; copy them so a change to either side cannot slip by)
                cpu.Depth = field.Depth; cpu.FilterTime = field.FilterTime;
                cpu.SpongeShare = field.SpongeShare; cpu.SpongeRate = field.SpongeRate;
                cpu.HeightClamp = field.HeightClamp; cpu.BreakingLoss = field.BreakingLoss;
                cpu.SettleOnClear = field.SettleOnClear;

                double dx = field.Dx;
                var dts = new[] { 1.0 / 30, 1.0 / 50, 1.0 / 20, 1.0 / 40, 1.0 / 25 };
                var seg = new WakeFootprintSegment[WakeSpectralField.MaxSegments];
                var pts = new WakeFootprintPoint[WakeSpectralField.MaxPoints];
                double x = 5000.17, z = 1000.3;   // away from zero so whole-texel origins are large and the shifts are real
                double stepTexels = 3.37;         // hull move per frame (a few texels, fractional so the window shifts unevenly)
                double prevX = x, prevZ = z;
                var frame = new WakeSpectralField.Frame();

                for (int fr = 0; fr < Frames; fr++)
                {
                    double dt = dts[fr % dts.Length];
                    x += stepTexels * dx;
                    long ox = (long)Math.Floor((x - W / 4 - W / 2) / dx + 0.5), oz = (long)Math.Floor((z - W / 2) / dx + 0.5);
                    int segs = WakeSpectralReference.BuildHullSegments(Hull(x + 2.45, z), dx, ox, oz, seg);
                    int np = 0;
                    if (withPoint && fr >= 3)
                        pts[np++] = WakeSpectralReference.Point(x - 3.0, z + 0.4, 0.002, dx, ox, oz);
                    double leadX = fr == 0 ? 0 : (x - prevX) / dx, leadZ = fr == 0 ? 0 : (z - prevZ) / dx;
                    prevX = x; prevZ = z;

                    cpu.Step(dt, ox, oz, new ReadOnlySpan<WakeFootprintSegment>(seg, 0, segs),
                        new ReadOnlySpan<WakeFootprintPoint>(pts, 0, np), leadX, leadZ);

                    frame.Dt = dt; frame.OriginX = ox; frame.OriginZ = oz; frame.CarryX = 0; frame.CarryZ = 0;
                    frame.LeadX = leadX; frame.LeadZ = leadZ;
                    frame.Segments = seg; frame.SegmentCount = segs;
                    frame.Points = pts; frame.PointCount = np;
                    frame.Blobs = null; frame.BlobCount = 0;
                    field.Step(in frame);   // Graphics.ExecuteCommandBuffer: executed before it returns
                }

                var state = Read(field.State, 4);   // (eta, phi, w, a), texture row y = z: index z * N + x like the reference
                var height = Read(field.Height, 1);
                double dEta = MaxDiff(state, 4, 0, cpu.Eta), dPhi = MaxDiff(state, 4, 1, cpu.Phi);
                double dVel = MaxDiff(state, 4, 2, cpu.Vel), dAcc = MaxDiff(state, 4, 3, cpu.Acc);
                double dHeight = MaxDiff(height, 1, 0, cpu.Height);

                double peak = 0;
                for (int i = 0; i < cpu.Height.Length; i++) peak = Math.Max(peak, Math.Abs(cpu.Height[i]));
                string msg = $"[WakeSpectralParity point={withPoint}] max |GPU-CPU|: height {dHeight:E3} m, eta {dEta:E3} m, phi {dPhi:E3}, w {dVel:E3}, a {dAcc:E3} (CPU peak |H| {peak:E3} m)";
                Debug.Log(msg);
                TestContext.WriteLine(msg);

                Assert.Greater(peak, 1e-3, "the CPU reference produced no wake, the comparison would be vacuous");
                Assert.Less(dHeight, 1e-4, "height (m)");
                Assert.Less(dEta, 1e-4, "eta (m)");
                Assert.Less(dPhi, 1e-3, "phi");
                Assert.Less(dVel, 1e-3, "w");
                Assert.Less(dAcc, 2e-2, "a");
            }
            finally
            {
                field.Release();
            }
        }

        // The Legacy-mode check (the solver switch publishes the same globals as before) needs a scene with WakeWaveSimulator
        // and the water driver running, so it is not an edit-mode unit test; it is covered by the editor check in plan section 8.
    }
}
