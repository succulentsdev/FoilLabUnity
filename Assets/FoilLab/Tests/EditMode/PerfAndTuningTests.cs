// PerfAndTuningTests.cs — guards for the performance / tuning additions: FoilSim.Step allocates nothing once warm,
// the Burst wave job matches WaveModel.HeightAt, and a default BoatTuningPreset leaves the sim untouched.
using System;
using FoilLab.Sim;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace FoilLab.Tests
{
    public class PerfAndTuningTests
    {
        const double H = 1.0 / 120;
        static SimControls Ctl() => new SimControls { Tws = 15, Twa = 100, MainSheet = 78, JibSheet = 78, CrewMode = CrewMode.Trapeze, CrewX = -1, AutoRake = true, Rake = 4.0 };

        static (FoilSim sim, WaveModel waves) Make()
        {
            var waves = new WaveModel(WaveSpectrum.Jonswap); waves.SetMode(WaveMode.Calm);
            var sim = new FoilSim("hobie", Ctl(), waves);
            sim.Reset(new ResetOptions { Controls = ControlPatch.From(Ctl()), U0 = 5 });
            return (sim, waves);
        }

        [Test]
        public void Step_AllocatesNothing_WhenWarm()
        {
            var (sim, waves) = Make();
            for (int i = 0; i < 600; i++) { waves.Update(H, 15 * SimMath.KT, -Math.PI / 2); sim.Step(H); }   // warm lists / JIT
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 600; i++) { waves.Update(H, 15 * SimMath.KT, -Math.PI / 2); sim.Step(H); }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, bytes, "FixedUpdate path allocated " + bytes + " bytes over 600 steps");
        }

        [Test]
        public void BurstWaveJob_MatchesHeightAt()
        {
            var (_, waves) = Make();
            for (int i = 0; i < 240; i++) waves.Update(H, 15 * SimMath.KT, -Math.PI / 2);
            using (var s = new WaveSampler())
            {
                const int n = 64; s.Reserve(n);
                for (int i = 0; i < n; i++) s.Points[i] = new double2(i * 3.7 - 90, (i % 8) * 5.3 - 20);
                s.Schedule(waves, 2.0); s.Complete();
                for (int i = 0; i < n; i++)
                    Assert.AreEqual(waves.HeightAt(s.Points[i].x, s.Points[i].y, 2.0), s.Heights[i], 1e-4, "point " + i);
            }
        }

        [Test]
        public void DefaultTuningPreset_IsNeutral()
        {
            var preset = ScriptableObject.CreateInstance<BoatTuningPreset>();
            var a = new FoilSim("hobie", Ctl()); var b = new FoilSim("hobie", Ctl());
            preset.ApplyTo(b.Boat, null);
            a.Reset(new ResetOptions { Controls = ControlPatch.From(Ctl()), U0 = 5 }); b.Reset(new ResetOptions { Controls = ControlPatch.From(Ctl()), U0 = 5 });
            for (int i = 0; i < 1200; i++) { a.Step(H); b.Step(H); }
            Assert.AreEqual(a.Out.Px, b.Out.Px); Assert.AreEqual(a.Out.Ride, b.Out.Ride); Assert.AreEqual(a.Out.Roll, b.Out.Roll);
            UnityEngine.Object.DestroyImmediate(preset);
        }
        [Test]
        public void EveryClassHasAValidTuningAsset()
        {
            var neutral = ScriptableObject.CreateInstance<BoatTuningPreset>(); neutral.Revision = 0;
            string want = JsonUtility.ToJson(neutral);
            foreach (var id in BoatClasses.Ids)
            {
                var p = Resources.Load<BoatTuningPreset>("BoatTuning/" + id);
                Assert.IsNotNull(p, $"Resources/BoatTuning/{id}.asset");
                var copy = UnityEngine.Object.Instantiate(p); copy.Revision = 0;
                // since efb7a96 the shipped presets deliberately tune sail lag, mass and added surge; every other field must stay neutral
                copy.totalMass = neutral.totalMass; copy.sailFillTau = neutral.sailFillTau; copy.sheetSeconds = neutral.sheetSeconds; copy.addedSurge = neutral.addedSurge; copy.inertia = neutral.inertia;
                Assert.AreEqual(want, JsonUtility.ToJson(copy), $"{id}: only totalMass / sailFillTau / sheetSeconds / addedSurge / inertia may differ from neutral");
                UnityEngine.Object.DestroyImmediate(copy);
            }
            UnityEngine.Object.DestroyImmediate(neutral);
        }
    }
}
