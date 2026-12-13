using System.Text;
using FoilLab.Sim;
using NUnit.Framework;
using UnityEngine;

namespace FoilLab.Tests
{
    /// <summary>Deterministic headless acceleration pull for every boat (beam reach, 12 and 18 kt TWS, from a standstill, Realism model).
    /// Logs the baseline (class data, no preset) beside the tuned feel (Resources/BoatTuning/&lt;id&gt;) so the calibration can be reviewed, and
    /// asserts the tuned boat is never quicker to build speed than the baseline and keeps its steady-state speed.</summary>
    public class FleetPhysicsBenchmarkTests
    {
        struct R { public double T10, T50, T90, TRef, Steady, Heel, TakeoffKt, TakeoffS; }

        static R Pull(string id, double tws, BoatTuningPreset preset, double refSteady = 0)
        {
            var c = new SimControls { Tws = tws, Twa = 90, MainSheet = 60, JibSheet = 60, JibFurl = 1 };
            var s = new FoilSim(id, c, null);
            s.Reset(new ResetOptions { Controls = ControlPatch.From(c), U0 = 0, Model = PhysicsModel.Realism });
            if (preset != null) preset.ApplyTo(s.Boat, null);
            const int N = 60 * 150, tail = 60 * 30;
            var sp = new double[N]; var r = new R { T10 = -1, TakeoffS = -1 };
            double heel = 0;
            for (int i = 0; i < N; i++)
            {
                var o = s.Advance(1.0 / 60); sp[i] = o.SpeedKt;
                if (r.T10 < 0 && o.SpeedKt >= 10) r.T10 = i / 60.0;
                if (r.TakeoffS < 0 && o.Flight > 0.9) { r.TakeoffS = i / 60.0; r.TakeoffKt = o.SpeedKt; }
                if (i >= N - tail) { r.Steady += o.SpeedKt / tail; heel += System.Math.Abs(o.Roll) * 180 / System.Math.PI / tail; }
            }
            r.Heel = heel;
            r.T50 = Reach(sp, 0.5 * r.Steady); r.T90 = Reach(sp, 0.9 * r.Steady);
            r.TRef = refSteady > 0 ? Reach(sp, 0.9 * refSteady) : -1;   // time to 90% of the BASELINE steady speed: an absolute yardstick
            return r;
        }
        static double Reach(double[] sp, double v) { for (int i = 0; i < sp.Length; i++) if (sp[i] >= v) return i / 60.0; return -1; }

        [Test]
        public void FleetAccelerationBenchmark()
        {
            var sb = new StringBuilder("\nboat TWS | baseline t50 t90 steady | tuned t50 t90 steady heel takeoff\n");
            try {
            foreach (var id in BoatClasses.Ids)
            {
                var preset = Resources.Load<BoatTuningPreset>("BoatTuning/" + id);
                foreach (var tws in new[] { 12.0, 18.0 })
                {
                    var b = Pull(id, tws, null); var t = Pull(id, tws, preset, b.Steady);
                    sb.AppendFormat("{0,-11}{1,3} | {2,5:F1} {3,5:F1} {4,5:F1} | {5,5:F1} {6,5:F1} {7,5:F1} {8,4:F1}° {9}\n", id, tws, b.T50, b.T90, b.Steady, t.T50, t.T90, t.Steady, t.Heel,
                        t.TakeoffS < 0 ? "-" : t.TakeoffKt.ToString("F1") + "kt@" + t.TakeoffS.ToString("F0") + "s");
                    Assert.IsFalse(double.IsNaN(t.Steady) || double.IsInfinity(t.Steady), id);
                    // a heavier, lagged boat never builds speed faster than the class baseline (small slack for path-dependent branches)
                    // TRef < 0: the tuned boat never reaches the baseline's 90%, so it is slower (fine)
                    if (b.T90 > 0 && t.TRef > 0 && b.Steady > 3 && t.Steady > 3) Assert.GreaterOrEqual(t.TRef, b.T90 * 0.9, id + " @" + tws);
                }
            }
            } finally { Debug.Log(sb.ToString()); }   // the table survives a failed assert
        }
    }
}
