// SeaLookTests.cs — the decoupled sea-state controls behind WaterPreset / WaterVisualTuner:
//   - whitecaps are thresholded in σ of the sea's own crest compression (FoldRms), so a σ threshold of ~2.4 reaches a sparse
//     but real fraction of the surface in every regime at a sailing breeze, and none of it in light air with a high threshold;
//   - FoldRms is the rms of 1 − J the CPU surface actually produces (the unit is right);
//   - the wind sea is short-crested: its energy-weighted heading spread is well off the wind (no parallel rows);
//   - WindOverrideMs builds the sea from its own wind, and WithSwell adds a swell to a regime that had none.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class SeaLookTests
    {
        static readonly SeaRegime[] Regimes = { SeaRegime.Lake, SeaRegime.Bay, SeaRegime.Ocean };

        static void Compression(WaveModel w, out double rms, out double fracOver, double sigma)
        {
            int n = 0, over = 0; double s2 = 0, t = 37.3;
            for (int j = 0; j < 60; j++)
            for (int i = 0; i < 60; i++)
            {
                w.SampleWave(i * 3.7 - 110, j * 3.3 - 100, t + 0.11 * i, false, out var s);
                double c = s.CrestFactor;   // clamp(1 − J, 0, 1)
                s2 += c * c; n++;
                if (c / Math.Max(w.FoldRms, 1e-6) > sigma) over++;
            }
            rms = Math.Sqrt(s2 / n); fracOver = over / (double)n;
        }

        [Test]
        public void FoldRms_MatchesTheSurfacesCompression([ValueSource(nameof(Regimes))] SeaRegime r)
        {
            var w = SeaSpectrumTests.Make(r, 16);
            Assert.That(w.FoldRms, Is.GreaterThan(0.02), "the sea has a compression scale");
            Compression(w, out double rms, out _, 99);
            // CrestFactor is clamped at 0 (only the compressed half of 1 − J survives), so its rms is ~1/√2 of the full rms
            Assert.That(rms, Is.InRange(0.4 * w.FoldRms, 1.2 * w.FoldRms), $"{r}: sampled rms {rms:0.###} vs FoldRms {w.FoldRms:0.###}");
        }

        [Test]
        public void Whitecaps_ReachableAtSailingWind_AbsentInLightAirAtCalmThreshold([ValueSource(nameof(Regimes))] SeaRegime r)
        {
            var med = SeaSpectrumTests.Make(r, 15);
            Compression(med, out _, out double fMed, 2.4);
            Assert.That(fMed, Is.InRange(0.001, 0.2), $"{r} 15 kt: fraction of crests over 2.4σ = {fMed:0.####}");
            var calm = SeaSpectrumTests.Make(r, 6);
            Compression(calm, out _, out double fCalm, 4.5);
            Assert.That(fCalm, Is.LessThan(0.01), $"{r} 6 kt: fraction over the calm preset's 4.5σ = {fCalm:0.####}");
        }

        [Test]
        public void WindSea_IsShortCrested([ValueSource(nameof(Regimes))] SeaRegime r)
        {
            var w = SeaSpectrumTests.Make(r, 15);
            var f = w.Sea; double e = 0, ss = 0, b = w.Base;
            for (int i = f.SwellCount; i < f.Displaced; i++)
            {
                double ang = Math.Atan2(f.Dz[i], f.Dx[i]) - b, sn = Math.Sin(ang), a2 = f.A[i] * f.A[i];
                e += a2; ss += a2 * sn * sn;
            }
            double rmsSpread = Math.Asin(Math.Sqrt(ss / e)) / SimMath.D2R;
            Assert.That(rmsSpread, Is.GreaterThan(10), $"{r}: energy-weighted rms heading off the wind = {rmsSpread:0.#}°");
        }

        [Test]
        public void WindOverride_BuildsTheSeaFromItsOwnWind()
        {
            var a = SeaSpectrumTests.Make(SeaRegime.Ocean, 26);
            var b = new WaveModel(WaveSpectrum.Sea);
            b.SetSeaState(SeaStateParams.For(SeaRegime.Ocean));
            SeaSpectrumTests.Site(SeaRegime.Ocean, out double fetchKm, out double depth);
            b.SetSea(SeaConditions.Lake(5 * SimMath.KT, -Math.PI / 2, fetchKm * 1000, depth));
            b.WindOverrideMs = 26 * SimMath.KT;
            for (int i = 0; i < 400; i++) b.Update(0.5, 5 * SimMath.KT, -Math.PI / 2);   // the boat sails in 5 kt
            Assert.That(b.Hs(), Is.EqualTo(a.Hs()).Within(0.02 * a.Hs()));
            b.WindOverrideMs = double.NaN;
            for (int i = 0; i < 400; i++) b.Update(0.5, 5 * SimMath.KT, -Math.PI / 2);
            Assert.That(b.Hs(), Is.LessThan(0.5 * a.Hs()), "override off: back to the sailing wind's sea");
        }

        [Test]
        public void WithSwell_AddsASwellToTheLake()
        {
            var p = SeaStateParams.For(SeaRegime.Lake).WithSwell(0.8, 70, 30);
            var w = new WaveModel(WaveSpectrum.Sea);
            w.SetSeaState(p);
            w.SetSea(SeaConditions.Lake(12 * SimMath.KT, -Math.PI / 2, 10000, 40));
            for (int i = 0; i < 200; i++) w.Update(0.5, 12 * SimMath.KT, -Math.PI / 2);
            Assert.That(w.Sea.SwellCount, Is.EqualTo(6));
            Assert.That(w.Sea.HsSwell, Is.EqualTo(0.8).Within(0.12));
            Assert.That(w.Sea.Displaced, Is.LessThanOrEqualTo(SeaField.MaxDisplaced));
        }

        [Test]
        public void WindSeaScale_ScalesTheChopOnly()
        {
            var p = SeaStateParams.For(SeaRegime.Bay);
            var w1 = new WaveModel(WaveSpectrum.Sea); w1.SetSeaState(p);
            p.WindSeaScale = 0.5;
            var w2 = new WaveModel(WaveSpectrum.Sea); w2.SetSeaState(p);
            foreach (var w in new[] { w1, w2 })
            {
                w.SetSea(SeaConditions.Lake(15 * SimMath.KT, -Math.PI / 2, 15000, 8));
                for (int i = 0; i < 200; i++) w.Update(0.5, 15 * SimMath.KT, -Math.PI / 2);
            }
            Assert.That(w2.Sea.HsWind, Is.EqualTo(0.5 * w1.Sea.HsWind).Within(0.1 * w1.Sea.HsWind));
            Assert.That(w2.Sea.HsSwell, Is.EqualTo(w1.Sea.HsSwell).Within(1e-6));
        }
    }
}
