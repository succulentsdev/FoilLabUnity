// SeaSpectrumTests.cs — the multi-band Sea (SeaField behind WaveSpectrum.Sea) on the CPU, and a float mirror of the water
// shader's vertex stage (FoilLabGerstner.hlsl FL_SeaFactors / FL_SeaDispF fed by SeaField.FillGpu and WaveFieldUpload.Pack):
//   - each regime has its own bands (Lake: chop only; Bay: chop + 20–60 m swell; Ocean: chop + 60 m+ swell);
//   - the wind sea follows the fetch-limited growth law, fully developed Hs ≈ 2.3 m at 20 kt;
//   - dispersion carries the depth term; steepness stays capped (a ≤ λ/14 per wave, Σk·ha ≤ MaxKH);
//   - shore and fetch damping takes the sea to 0 at the waterline, and the lee shore is calm for the wind sea only;
//   - the boat rides the drawn surface: the physics and the drawn height are one surface, and the shader's float maths at
//     render time lands within 2 cm of the CPU's double maths for every regime, 0–30 kt, over 4 hours;
//   - no NaN from 0 to 40 kt, and the queries and the per-tick update allocate nothing.
// The GPU itself is checked by GerstnerGpuParityTests (needs a graphics device).
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class SeaSpectrumTests
    {
        static readonly SeaRegime[] Regimes = { SeaRegime.Lake, SeaRegime.Bay, SeaRegime.Ocean };

        // the profile values the maps ship (MapProfiles): CdA, SF Bay, open ocean
        internal static void Site(SeaRegime r, out double fetchKm, out double depth)
        {
            switch (r)
            {
                case SeaRegime.Bay: fetchKm = 15; depth = 8; break;
                case SeaRegime.Ocean: fetchKm = 500; depth = 3000; break;
                default: fetchKm = 10; depth = 40; break;
            }
        }

        internal static WaveModel Make(SeaRegime r, double windKt, ShelterGrid grid = null, double toward = -Math.PI / 2)
        {
            Site(r, out double fetchKm, out double depth);
            var w = new WaveModel(WaveSpectrum.Sea);
            w.SetSeaState(SeaStateParams.For(r));
            w.SetSea(SeaConditions.Lake(windKt * SimMath.KT, toward, fetchKm * 1000, depth));
            if (grid != null) w.SetShelter(grid);
            for (int i = 0; i < 400; i++) w.Update(0.5, windKt * SimMath.KT, toward);   // let the smoothed wind and heading settle
            return w;
        }

        // a straight shore along x = 0 (land at x < 0) with a beach ramp: 0 m at the waterline, deepening offshore to depthMax
        internal static ShelterGrid Shore(double depthMax)
        {
            const int n = 256; const double cell = 4;
            var g = new ShelterGrid(n, -200, -512, cell, 64);
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                double x = -200 + (i + 0.5) * cell;
                g.Depth[j * n + i] = x <= 0 ? 0f : (float)Math.Min(depthMax, 0.08 * x * (1 + x / 120));
            }
            g.ComputeFetch(4000);
            g.Rebuild(-Math.PI / 2, true);
            return g;
        }

        // ------------------------------------------------------------------------------------------------ bands and heights
        [Test]
        public void EachRegime_HasItsOwnBands()
        {
            var lake = Make(SeaRegime.Lake, 14).Sea; var bay = Make(SeaRegime.Bay, 14).Sea; var ocean = Make(SeaRegime.Ocean, 14).Sea;
            Assert.That(lake.SwellCount, Is.EqualTo(0), "the lake has no swell");
            Assert.That(lake.HsSwell, Is.EqualTo(0));
            for (int i = 0; i < lake.Displaced; i++) Assert.That(lake.Lam[i], Is.InRange(1.5 - 1e-9, 18 + 1e-9), "lake chop 1.5–18 m");
            Assert.That(bay.SwellCount, Is.GreaterThan(0));
            for (int i = 0; i < bay.SwellCount; i++) Assert.That(bay.Lam[i], Is.InRange(20 - 1e-9, 60 + 1e-9), "bay swell 20–60 m");
            for (int i = bay.SwellCount; i < bay.Displaced; i++) Assert.That(bay.Lam[i], Is.InRange(2 - 1e-9, 15 + 1e-9), "bay chop 2–15 m");
            for (int i = 0; i < ocean.SwellCount; i++) Assert.That(ocean.Lam[i], Is.GreaterThanOrEqualTo(60 - 1e-9), "ocean swell 60 m+");
            Assert.That(ocean.Lam[0], Is.GreaterThanOrEqualTo(150), "ocean swell reaches 150 m+");
            Assert.That(bay.HsSwell, Is.GreaterThan(0.2)); Assert.That(ocean.HsSwell, Is.GreaterThan(1));
            // the swell comes in at an angle to the wind sea
            double wd = Math.Atan2(bay.Dz[bay.SwellCount], bay.Dx[bay.SwellCount]), sd = Math.Atan2(bay.Dz[0], bay.Dx[0]);
            Assert.That(Math.Abs(Math.Atan2(Math.Sin(wd - sd), Math.Cos(wd - sd))), Is.GreaterThan(20 * Math.PI / 180), "bay swell crosses the chop");
            // detail waves come after the displaced ones and only bend the normals
            Assert.That(lake.DetailCount, Is.GreaterThan(0));
            for (int i = lake.Displaced; i < lake.Count; i++) Assert.That(lake.Band[i], Is.EqualTo(SeaField.BandDetail));
        }

        [Test]
        public void WindSea_FullyDevelopedHs_Is2Point3mAt20kt()
        {
            var o = Make(SeaRegime.Ocean, 20).Sea;
            Assert.That(o.HsWind, Is.EqualTo(0.214 * Math.Pow(20 * SimMath.KT, 2) / 9.81).Within(0.03));
            Assert.That(o.HsWind, Is.EqualTo(2.3).Within(0.1));
            Assert.That(o.HsTotal, Is.GreaterThan(o.HsWind), "the ocean swell adds to it");
            // fetch-limited on the lake: far smaller at the same wind, and it grows with the wind
            double l20 = Make(SeaRegime.Lake, 20).Sea.HsWind, l12 = Make(SeaRegime.Lake, 12).Sea.HsWind;
            Assert.That(l20, Is.InRange(0.3, 0.9));
            Assert.That(l12, Is.LessThan(l20));
            Assert.That(Make(SeaRegime.Ocean, 10).Sea.HsWind, Is.LessThan(o.HsWind * 0.4));
        }

        [Test]
        public void Dispersion_HasTheDepthTerm()
        {
            foreach (var r in Regimes)
            {
                var f = Make(r, 16).Sea;
                for (int i = 0; i < f.Count; i++)
                {
                    double k = f.K[i], om = f.Om[i];
                    Assert.That(om * om, Is.EqualTo(9.81 * k * Math.Tanh(k * f.RefDepth)).Within(1e-6 * om * om), $"{r} slot {i}");
                    Assert.That(k, Is.EqualTo(2 * Math.PI / f.Lam[i]).Within(1e-9));
                }
            }
            // the bay's longest swell is slower in its 8 m than in deep water
            var bay = Make(SeaRegime.Bay, 10).Sea;
            Assert.That(bay.Om[0], Is.LessThan(Math.Sqrt(9.81 * bay.K[0]) * 0.99));
        }

        [Test]
        public void Steepness_IsCapped_FromCalmToAGale()
        {
            foreach (var r in Regimes)
            for (double kt = 0; kt <= 40; kt += 5)
            {
                var f = Make(r, kt).Sea;
                double skh = 0;
                for (int i = 0; i < f.Displaced; i++)
                {
                    Assert.That(f.A[i], Is.LessThanOrEqualTo(f.Lam[i] / 14 + 1e-9), $"{r} {kt} kt slot {i} a/λ");
                    skh += f.K[i] * f.Ha[i];
                }
                Assert.That(skh, Is.LessThanOrEqualTo(f.Params.MaxKH + 1e-9), $"{r} {kt} kt Σk·ha");
            }
        }

        // ------------------------------------------------------------------------------------------------ shore and fetch
        [Test]
        public void ShoreAttenuation_GoesToZeroAtTheWaterline()
        {
            foreach (var r in Regimes)
            {
                Site(r, out _, out double depth);
                var w = Make(r, 25, Shore(Math.Min(depth, 22)), Math.PI);   // onshore wind (toward -x): the windward shore
                var f = w.Sea;
                f.BandFactors(-20, 0, out double fwLand, out double fsLand, out _);
                Assert.That(fwLand, Is.EqualTo(0), $"{r} land, wind sea"); Assert.That(fsLand, Is.EqualTo(0), $"{r} land, swell");
                for (int i = 0; i < 40; i++) Assert.That(Math.Abs(w.HeightAt(-30 - i, i * 3.1, 123.4 + i)), Is.LessThan(1e-12), $"{r} dry land");
                f.BandFactors(0.5, 0, out double fwEdge, out double fsEdge, out double hEdge);
                Assert.That(fwEdge, Is.LessThan(0.05), $"{r} wind sea at the waterline ({hEdge:F2} m deep)");
                Assert.That(fsEdge, Is.LessThan(0.05), $"{r} swell at the waterline");
                double Rms(double x) { double s = 0; for (int i = 0; i < 200; i++) { double h = w.HeightAt(x, -300 + i * 3, i * 0.37); s += h * h; } return Math.Sqrt(s / 200); }
                double near = Rms(3), mid = Rms(40), off = Rms(400);
                Assert.That(near, Is.LessThan(mid), $"{r} 3 m vs 40 m offshore");
                Assert.That(mid, Is.LessThanOrEqualTo(off * 1.6), $"{r} shoaling stays bounded");
                Assert.That(off, Is.GreaterThan(0.15 * f.HsTotal), $"{r} open water offshore");
            }
        }

        [Test]
        public void LeeShore_CalmsTheWindSea_NotTheSwell()
        {
            var w = Make(SeaRegime.Bay, 20, Shore(8), 0);   // offshore wind (toward +x, off the land); the bay swell comes in at 55° to it
            w.Sea.BandFactors(60, 0, out double fwLee, out double fsLee, out _);
            Assert.That(fwLee, Is.LessThan(0.3), "wind sea in the lee of the land");
            Assert.That(fsLee, Is.GreaterThan(fwLee), "the swell is not sheltered by the wind's lee");
        }

        // ------------------------------------------------------------------------------------------------ one surface
        [Test]
        public void RiddenSurface_IsTheDrawnSurface()
        {
            foreach (var r in Regimes)
            {
                var w = Make(r, 18, Shore(r == SeaRegime.Bay ? 8 : 22), Math.PI);
                for (int i = 0; i < 300; i++)
                {
                    double x = 2 + (3.7 * i) % 500, z = -400 + 2.9 * i, t = 17 + i * 0.731;
                    Assert.That(w.HeightAt(x, z, t, true), Is.EqualTo(w.HeightAt(x, z, t, false)), "phys and drawn are the same surface");
                    w.SampleWave(x, z, t, true, out var s);
                    w.Disp(s.SourceX, s.SourceZ, t, false, out double ox, out double oy, out double oz);
                    Assert.That(s.SourceX + ox, Is.EqualTo(x).Within(1e-4), $"{r} x residual");
                    Assert.That(s.SourceZ + oz, Is.EqualTo(z).Within(1e-4), $"{r} z residual");
                    Assert.That(s.Height, Is.EqualTo(oy).Within(1e-9));
                }
            }
        }

        [Test]
        public void SampleWave_NormalMatchesTheHeightField()
        {
            var w = Make(SeaRegime.Ocean, 22);
            for (int i = 0; i < 300; i++)
            {
                double x = 13.7 * Math.Sin(i * 0.7) + i * 0.11, z = 9.1 * Math.Cos(i * 1.3) - i * 0.05, t = i * 0.13;
                w.SampleWave(x, z, t, false, out var s);
                const double e = 0.02;
                double gx = (w.HeightAt(x + e, z, t) - w.HeightAt(x - e, z, t)) / (2 * e), gz = (w.HeightAt(x, z + e, t) - w.HeightAt(x, z - e, t)) / (2 * e);
                double il = 1 / Math.Sqrt(gx * gx + 1 + gz * gz);
                if (s.CrestFactor < 0.5)
                {
                    Assert.That(s.Normal.x, Is.EqualTo(-gx * il).Within(0.02));
                    Assert.That(s.Normal.y, Is.EqualTo(il).Within(0.02));
                    Assert.That(s.Normal.z, Is.EqualTo(-gz * il).Within(0.02));
                }
                Assert.That(s.CrestFactor, Is.InRange(0.0, 1.0));
            }
        }

        // ------------------------------------------------------------------------------------------------ CPU / GPU sync
        /// <summary>FoilLabGerstner.hlsl's FL_SeaFactors + FL_SeaDispF in float, fed exactly as the app feeds the shader.</summary>
        internal sealed class GpuMirror
        {
            readonly float[] _a = new float[SeaField.MaxSlots * SeaField.GpuStride], _b = new float[SeaField.MaxSlots * SeaField.GpuStride], _cfg = new float[SeaField.GpuConfig];
            float[] _tex; float _x0, _z0, _cell; int _n; bool _on;

            public void Load(WaveModel w, double t, double ox, double oz)
            {
                w.FillSea(t, ox, oz, _a, _b, _cfg);
                var g = w.Shelter; _on = g != null;
                if (g == null) return;
                if (_tex == null || _tex.Length != g.N * g.N * 4) _tex = new float[g.N * g.N * 4];
                for (int i = 0, n = g.N * g.N; i < n; i++) { _tex[4 * i] = g.Atten[i]; _tex[4 * i + 1] = g.SwellAtten[i]; _tex[4 * i + 2] = g.Depth[i]; }
                _x0 = (float)g.X0; _z0 = (float)g.Z0; _cell = (float)g.Cell; _n = g.N;
            }

            static float Shoal(float k0, float h)
            {
                float x = k0 * h;
                if (x >= 10f) return 1f;
                if (!(x > 1e-6f)) return 1e6f;
                float kh = x / MathF.Sqrt(MathF.Tanh(x));
                float n = 0.5f + kh / MathF.Sinh(2f * kh);
                return 1f / MathF.Sqrt(2f * n * MathF.Tanh(kh));
            }

            float Tex(int c, int i, int j) => _tex[4 * (j * _n + i) + c];

            void Fields(float px, float pz, out float wind, out float swell, out float depth)
            {
                wind = 1; swell = 1; depth = _cfg[2];
                float size = _n * _cell;
                if (!_on || px < _x0 || pz < _z0 || px > _x0 + size || pz > _z0 + size) return;
                float gx = (px - _x0) / _cell - 0.5f, gz = (pz - _z0) / _cell - 0.5f;
                float ix = MathF.Floor(gx), iz = MathF.Floor(gz), fx = gx - ix, fz = gz - iz;
                int ax = Math.Clamp((int)ix, 0, _n - 1), az = Math.Clamp((int)iz, 0, _n - 1), bx = Math.Clamp((int)ix + 1, 0, _n - 1), bz = Math.Clamp((int)iz + 1, 0, _n - 1);
                float B(int c) { float r0 = Tex(c, ax, az) + (Tex(c, bx, az) - Tex(c, ax, az)) * fx, r1 = Tex(c, ax, bz) + (Tex(c, bx, bz) - Tex(c, ax, bz)) * fx; return r0 + (r1 - r0) * fz; }
                wind = B(0); swell = B(1); depth = B(2);
            }

            // FL_SeaGroup: two envelope terms starting at cfg[o]
            float Group(float lx, float lz, int o)
            {
                float a = _cfg[o + 3], b = _cfg[o + 7];
                return MathF.Sqrt(MathF.Max(1f - a * a, 0f)) + a * MathF.Cos(_cfg[o] * lx + _cfg[o + 1] * lz + _cfg[o + 2])
                                                         + b * MathF.Cos(_cfg[o + 4] * lx + _cfg[o + 5] * lz + _cfg[o + 6]);
            }

            /// <summary>The vertex stage: displacement of the mesh vertex at local (lx, lz) = p − origin.</summary>
            public void Displace(float lx, float lz, out float dx, out float dy, out float dz)
            {
                float px = lx + _cfg[8], pz = lz + _cfg[9];
                Fields(px, pz, out float aw, out float asw, out float depth);
                float hs = MathF.Min(MathF.Max(depth, 0f), _cfg[2]), cap = _cfg[3] * hs;
                float fw = aw * MathF.Min(Math.Clamp(Shoal(_cfg[4], hs) * _cfg[6], 0f, 2f), cap);
                float fs = asw * MathF.Min(Math.Clamp(Shoal(_cfg[5], hs) * _cfg[7], 0f, 2f), cap);
                fw *= Group(lx, lz, 12); fs *= Group(lx, lz, 20);
                dx = dy = dz = 0;
                int n = (int)_cfg[0];
                for (int i = 0; i < n; i++)
                {
                    int o = SeaField.GpuStride * i;
                    float f = _a[o + 3] > 0.5f ? fs : fw;
                    float th = _a[o + 2] * (_a[o] * lx + _a[o + 1] * lz) + _b[o + 2];
                    float s = MathF.Sin(th), c = MathF.Cos(th);
                    dx -= f * _b[o + 1] * _a[o] * s;
                    dz -= f * _b[o + 1] * _a[o + 1] * s;
                    dy += f * _b[o] * c;
                }
            }
        }

        /// <summary>Where the boat floats (CPU, double) vs where the shader draws the same water point (float, render time), for
        /// every regime and wind, near the shore and offshore, from the start to 4 hours in.</summary>
        [Test]
        public void ShaderMirror_DrawsTheRiddenSurface_Within2cm_ForFourHours()
        {
            var gpu = new GpuMirror();
            double worst = 0; string where = "";
            foreach (var r in Regimes)
            foreach (double kt in new[] { 0.0, 6, 15, 30 })
            {
                var w = Make(r, kt, Shore(r == SeaRegime.Bay ? 8 : 22), Math.PI);
                var rnd = new Random(7 + (int)r * 31 + (int)kt);
                for (int k = 0; k < 400; k++)
                {
                    double t = k < 200 ? rnd.NextDouble() * 600 : rnd.NextDouble() * 4 * 3600;
                    double x = 1 + rnd.NextDouble() * 700, z = -450 + rnd.NextDouble() * 900;
                    // the water mesh's origin is camera-snapped (WaterUniformDriver.GridOff): within a few hundred metres of the boat
                    double ox = Math.Floor((x + (rnd.NextDouble() - 0.5) * 300) / 32) * 32, oz = Math.Floor((z + (rnd.NextDouble() - 0.5) * 300) / 32) * 32;
                    gpu.Load(w, t, ox, oz);
                    w.SampleWave(x, z, t, true, out var s);                                                                  // the boat's waterline point
                    gpu.Displace((float)(s.SourceX - ox), (float)(s.SourceZ - oz), out float dx, out float dy, out float dz); // the vertex at that source
                    double ex = s.SourceX + dx - x, ey = dy - s.Height, ez = s.SourceZ + dz - z;
                    double err = Math.Sqrt(ex * ex + ey * ey + ez * ez);
                    if (err > worst) { worst = err; where = $"{r} {kt} kt t={t:F0}s ({x:F0}, {z:F0})"; }
                }
            }
            TestContext.WriteLine($"worst CPU / shader-mirror gap {worst * 100:F3} cm at {where}");
            Assert.That(worst, Is.LessThan(0.02), where);
        }

        /// <summary>The drawn mesh is piecewise linear: at the dense grid's 0.25 m spacing next to the camera, the chord error of the
        /// displaced waves stays inside the 2 cm budget even with every crest lined up (Σ a·(kΔ)²/8 over the slots, about 1.1 cm
        /// worst for 30 kt lake chop), and is a third of a centimetre for random phases (the root sum of squares).</summary>
        [Test]
        public void DenseMesh_ChordError_StaysInside2cm()
        {
            const double spacing = 0.25;
            foreach (var r in Regimes)
            foreach (double kt in new[] { 10.0, 20, 30 })
            {
                var f = Make(r, kt).Sea;
                double e = 0, rss = 0;
                for (int i = 0; i < f.Displaced; i++) { double kd = f.K[i] * spacing, q = f.A[i] * kd * kd / 8; e += q; rss += q * q; }
                Assert.That(e, Is.LessThan(0.012), $"{r} {kt} kt worst-case chord error {e * 100:F2} cm");
                Assert.That(Math.Sqrt(rss), Is.LessThan(0.005), $"{r} {kt} kt typical chord error {Math.Sqrt(rss) * 100:F2} cm");
            }
        }

        // ------------------------------------------------------------------------------------------------ robustness
        [Test]
        public void NoNaN_FromCalmTo40kt()
        {
            foreach (var r in Regimes)
            for (double kt = 0; kt <= 40; kt += 2.5)
            {
                var w = Make(r, kt, Shore(r == SeaRegime.Bay ? 8 : 22), Math.PI);
                double crest = w.Sea.Crest();
                for (int i = 0; i < 200; i++)
                {
                    double x = -50 + i * 3.3, z = -300 + i * 2.1, t = i * 11.7;
                    w.SampleWave(x, z, t, true, out var s);
                    Assert.That(double.IsNaN(s.Height) || double.IsInfinity(s.Height), Is.False, $"{r} {kt} kt height");
                    Assert.That(Math.Abs(s.Height), Is.LessThanOrEqualTo(crest * 2 + 1e-9));
                    Assert.That(double.IsNaN(s.Normal.x + s.Normal.y + s.Normal.z), Is.False, $"{r} {kt} kt normal");
                    Assert.That(double.IsNaN(s.OrbitalVelocity.x + s.OrbitalVelocity.y + s.OrbitalVelocity.z), Is.False, $"{r} {kt} kt orbital");
                    Assert.That(s.CrestFactor, Is.InRange(0.0, 1.0));
                }
                Assert.That(double.IsNaN(w.Sea.HsTotal), Is.False);
            }
        }

        [Test]
        public void Queries_AndTheTickUpdate_AllocateNothing()
        {
            var w = Make(SeaRegime.Bay, 16, Shore(8), Math.PI);
            var a = new float[SeaField.MaxSlots * SeaField.GpuStride]; var b = new float[SeaField.MaxSlots * SeaField.GpuStride]; var cfg = new float[SeaField.GpuConfig];
            w.SampleWave(1, 2, 3, true, out _); w.FillSea(1, 0, 0, a, b, cfg); w.Update(1.0 / 120, 16 * SimMath.KT, Math.PI);
            w.VelocityAt(1, -0.5, 2, 3, true, out _, out _, out _);
            long before = GC.GetAllocatedBytesForCurrentThread();
            double acc = 0;
            for (int i = 0; i < 20000; i++)
            {
                w.SampleWave(5 + i * 0.01, -i * 0.02, i * 0.001, (i & 1) == 0, out var s); acc += s.Height;
                acc += w.HeightAt(i * 0.03, 7, i * 0.002);
                w.VelocityAt(i * 0.01, -0.5, 3, i * 0.001, true, out double vx, out _, out _); acc += vx;
            }
            for (int i = 0; i < 2000; i++)
            {
                w.Update(1.0 / 120, (16 + 4 * Math.Sin(i * 0.01)) * SimMath.KT, Math.PI + i * 1e-4);   // gusting and veering: the spectrum rebuilds
                w.FillSea(i / 120.0, 32, -64, a, b, cfg);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0), $"allocated {after - before} bytes");
            Assert.That(double.IsNaN(acc), Is.False);
        }

        [Test]
        public void ShelterGrid_LeeShoreIsCalm_WindwardShoreIsNot()
        {
            // land on the west half; wind blowing toward +x (from the land) -> the water next to the land is in its lee
            var g = new ShelterGrid(64, 0, 0, 10, 32);
            for (int j = 0; j < 64; j++) for (int i = 0; i < 64; i++) g.Depth[j * 64 + i] = i < 32 ? 0f : 20f;
            g.ComputeFetch(1000);
            g.Rebuild(0, true);                      // toward +x: from the west, off the land
            double lee = g.Attenuation(335, 320);
            g.Rebuild(Math.PI, true);                // toward -x: onshore wind, full fetch from the east
            double windward = g.Attenuation(335, 320);
            Assert.That(lee, Is.LessThan(0.35));
            Assert.That(windward, Is.GreaterThan(0.6));
            Assert.That(g.Attenuation(100, 300), Is.EqualTo(0).Within(1e-9), "land");
            Assert.That(g.Attenuation(-50, 300), Is.EqualTo(1).Within(1e-9), "off the grid = open water");
        }
    }
}
