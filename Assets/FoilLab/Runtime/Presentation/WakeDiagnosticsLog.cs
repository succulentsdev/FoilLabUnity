// WakeDiagnosticsLog.cs — the hull wake log (WakeDiagnostics.log): every logEvery seconds of sim time, one block in Logs/wake.log
// (editor; persistentDataPath in a player) and the Console. Per hull: wet flag, speed through the water, Froude number on wet
// length, wet length, immersion, waterplane area and displaced volume from the emitter's sections, the emitter half-breadths, slam;
// then the wide wake's raw height (simulated metres, heightScale not applied) from one GPU snapshot: the highest crest and deepest
// trough on lines across the hull at 0.12 / 0.25 / 0.52 / 0.81 of the wet length and 0.5 / 1 / 2 lengths astern, each also as
// height over immersion. Every number on one line comes from the same snapshot; no maxima from different snapshots are summed.
// The lines are wide enough to cross both hulls of a cat or a trimaran's floats. Allocates only the strings it writes.
using System;
using System.IO;
using System.Text;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    internal sealed class WakeDiagnosticsLog
    {
        static readonly double[] Along = { 0.12, 0.25, 0.52, 0.81 };
        static readonly double[] Astern = { 0.5, 1, 2 };
        const int Samples = 61;
        readonly StringBuilder _sb = new StringBuilder(4096);
        double _next = double.NegativeInfinity;
        string _path;
        bool _opened;

        public void Reset() => _next = double.NegativeInfinity;

        public void Update(WakeDiagnostics diag, FoilSim sim, WaterUniformDriver d, WakeWaveSimulator wave, LocalHullFluid local)
        {
            if (diag == null || !diag.log || sim == null || d == null) return;
            double t = d.SeaTime;
            if (t < _next && t > _next - 60) return;   // a clock reset starts over
            _next = t + Math.Max(0.1, diag.logEvery);
            var o = sim.Out;
            var sb = _sb; sb.Clear();
            sb.Append("[wake] t=").Append(t.ToString("F2")).Append("s class=").Append(sim.Boat.Id)
              .Append(HullWaterlines.Enabled ? " geometry=model" : " geometry=law")
              .Append(" volume x").Append(o.HullVolumeScale.ToString("F2")).Append(" (buoy ").Append((o.Buoy / (SimMath.RHO_WATER * 9.81)).ToString("F3")).Append("m3)")
              .Append(' ').Append(diag.Describe());
            var p = wave != null ? wave.Planner : null;
            if (p != null) sb.Append(" | budget=").Append(p.DisplacementBudget.ToString("0.##")).Append(" stamps mound=").Append(p.MoundImpulses).Append(" flank=").Append(p.FlankImpulses)
                             .Append(" point=").Append(p.PointImpulses).Append(" stern=").Append(p.SternImpulses).Append(" gridStamps=").Append(p.StampCount)
                             .Append(" whiteWater=").Append(p.WhiteWater.ToString("0.##"));
            sb.Append(" | bow flow L/s in=").Append((1000 * d.BowIncomingFlow).ToString("F2"))
              .Append(" film=").Append((1000 * d.BowFilmFlow).ToString("F2"))
              .Append(" spray=").Append((1000 * d.BowDropletFlow).ToString("F2"))
              .Append(" retained=").Append((1000 * d.BowRetainedFlow).ToString("F2"));
            var b = local != null ? local.Latest : null;
            if (b.HasValue)
                sb.Append(" | local t=").Append(b.Value.SimulationTime.ToString("F2")).Append(" residual=")
                  .Append(b.Value.FieldVolumeM3.ToString("F4")).Append("m3 energy=").Append(b.Value.WaveEnergyJoules.ToString("F0"))
                  .Append("J in=").Append(b.Value.InjectedVolumeM3.ToString("F4")).Append(" out=").Append(b.Value.RemovedVolumeM3.ToString("F4"));
            var snap = wave != null ? wave.Snapshot : null;
            int n = p != null ? p.N : 0;
            if (snap != null && snap.Length == n * n)
            {
                double peak = double.NegativeInfinity, trough = double.PositiveInfinity, sum = 0;
                for (int i = 0; i < snap.Length; i++) { double h = snap[i]; if (h > peak) peak = h; if (h < trough) trough = h; sum += h * h; }
                sb.Append(" | wide snapshot age=").Append((t - wave.SnapshotTime).ToString("F2")).Append("s peak=").Append(peak.ToString("F3"))
                  .Append(" trough=").Append(trough.ToString("F3")).Append(" rms=").Append(Math.Sqrt(sum / snap.Length).ToString("F4"))
                  .Append(" heightScale=").Append(wave.heightScale.ToString("0.##"));
            }
            else { snap = null; sb.Append(" | wide snapshot none"); }
            sb.Append('\n');

            for (int h = 0; h < d.HullFxCount; h++)
            {
                var e = d.Hulls[h];
                double dx = e.Stern.x - e.Bow.x, dz = e.Stern.z - e.Bow.z, L = Math.Sqrt(dx * dx + dz * dz);
                double fr = L > 0.05 ? e.Speed / Math.Sqrt(9.81 * L) : 0;
                double plane = 0, volume = 0;
                if (h < o.HullCount)
                    for (int k = 0; k < FoilSim.SectionCount; k++)
                    {
                        var s = o.HullSections[h * FoilSim.SectionCount + k];
                        plane += 2 * s.HalfBeam * s.Spacing; volume += s.Area * s.Spacing;
                    }
                sb.Append("  hull").Append(h).Append(e.Ama ? " ama" : "").Append(" wet=").Append(e.Wet ? 1 : 0)
                  .Append(" U=").Append(e.Speed.ToString("F2")).Append("m/s Fr=").Append(fr.ToString("F2"))
                  .Append(" WL=").Append(L.ToString("F2")).Append("m imm=").Append(e.Immersion.ToString("F3"))
                  .Append(" plane=").Append(plane.ToString("F2")).Append("m2 vol=").Append(volume.ToString("F3"))
                  .Append("m3 A=").Append(e.SectionArea.ToString("F3"))
                  .Append("m2 load=").Append(BowMound.DisplacementLoad(e.Speed, e.Immersion, e.SectionArea, L).ToString("F4"))
                  .Append(" hb=").Append(e.HalfBeam.ToString("F3")).Append(" sh/mid/ex=").Append(e.ShoulderBeam.ToString("F3"))
                  .Append('/').Append(e.MidBeam.ToString("F3")).Append('/').Append(e.ExitBeam.ToString("F3"))
                  .Append(" slam=").Append(e.Slam.ToString("F2"))
                  .Append(" white=").Append(WhiteWater.Power(e.Speed, L, e.Wet ? e.Immersion : 0).ToString("F2"))
                  .Append(" stern=").Append(WhiteWater.SternWash(fr).ToString("F2")).Append('\n');
                if (snap == null || !(L > 0.05)) continue;
                double fx = -dx / L, fz = -dz / L, rx = -fz, rz = fx, draft = e.Wet && e.Immersion > 0.005 ? e.Immersion : 0;
                sb.Append("    across (m, h/imm): ");
                foreach (double a in Along) Line(sb, snap, n, wave, e.Bow.x - fx * a * L, e.Bow.z - fz * a * L, rx, rz, Math.Max(2, 0.6 * L), a.ToString("0.00") + "WL", draft);
                foreach (double a in Astern) Line(sb, snap, n, wave, e.Stern.x - fx * a * L, e.Stern.z - fz * a * L, rx, rz, Math.Max(2, 0.6 * (a + 1) * L), a.ToString("0.#") + "L astern", draft);
                sb.Append('\n');
            }
            string text = sb.ToString();
            Debug.Log(text);
            if (!_opened)
            {
                _opened = true;
                string dir = Application.isEditor ? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs") : Application.persistentDataPath;
                try { Directory.CreateDirectory(dir); _path = Path.Combine(dir, "wake.log"); } catch { _path = null; }
            }
            if (_path != null) try { File.AppendAllText(_path, text); } catch { }
        }

        static void Line(StringBuilder sb, float[] snap, int n, WakeWaveSimulator wave, double cx, double cz, double rx, double rz,
            double half, string label, double draft)
        {
            double hi = double.NegativeInfinity, lo = double.PositiveInfinity, hiAt = 0, loAt = 0;
            for (int i = 0; i < Samples; i++)
            {
                double off = -half + 2 * half * i / (Samples - 1);
                if (!Sample(snap, n, wave, cx + rx * off, cz + rz * off, out double h)) continue;
                if (h > hi) { hi = h; hiAt = off; }
                if (h < lo) { lo = h; loAt = off; }
            }
            sb.Append(label).Append(' ');
            if (double.IsInfinity(hi)) { sb.Append("off-grid  "); return; }
            sb.Append('+').Append(hi.ToString("F3")).Append('@').Append(hiAt.ToString("F1")).Append(' ')
              .Append(lo.ToString("F3")).Append('@').Append(loAt.ToString("F1"))
              .Append(draft > 0 ? " (" + (hi / draft).ToString("F2") + "/" + (lo / draft).ToString("F2") + ")  " : " (dry)  ");
        }

        static bool Sample(float[] d, int n, WakeWaveSimulator wave, double x, double z, out double h)
        {
            h = 0;
            double u = (x - wave.SnapshotX) / wave.SnapshotDx - 0.5, v = (z - wave.SnapshotZ) / wave.SnapshotDx - 0.5;
            if (!(u >= 0 && v >= 0 && u < n - 1 && v < n - 1)) return false;
            int i = (int)u, j = (int)v, k = j * n + i;
            double a = u - i, c = v - j;
            h = ((1 - a) * d[k] + a * d[k + 1]) * (1 - c) + ((1 - a) * d[k + n] + a * d[k + n + 1]) * c;
            return !(double.IsNaN(h) || double.IsInfinity(h));
        }
    }
}
