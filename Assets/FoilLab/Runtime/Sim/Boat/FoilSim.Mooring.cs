// FoilSim.Mooring.cs — the Mooring's lines and fender boxes as forces, applied with the rest of the step's forces just before the
// integrator (both models). Lines pull only when taut (spring + damper along the line, tension capped); fenders push hull probe
// points (bow, shoulders, beam, quarters, transom corners) out of the dock rectangles with a damped spring and regularised rubbing
// friction. Heave, pitch and roll stay free, so a tied boat rides the waves. Nothing here allocates.
using System;
using static FoilLab.Sim.SimMath;

namespace FoilLab.Sim
{
    public sealed partial class FoilSim
    {
        /// <summary>Lines and fenders for a boat in a slip. Empty (the default) costs one bool per step.</summary>
        public readonly Mooring Moor = new Mooring();

        // hull probes as (x / length, z / half beam): a monohull's plan outline; multihulls' outer hulls run the full length
        static readonly double[] ProbeMonoX = { 0.5, 0.32, 0.32, 0, 0, -0.32, -0.32, -0.5, -0.5 }, ProbeMonoZ = { 0, 0.8, -0.8, 1, -1, 0.95, -0.95, 0.75, -0.75 };
        static readonly double[] ProbeMultiX = { 0.5, 0.5, 0.25, 0.25, 0, 0, -0.25, -0.25, -0.5, -0.5 }, ProbeMultiZ = { 1, -1, 1, -1, 1, -1, 1, -1, 1, -1 };
        static readonly double[] ProbeTriX = { 0.5, 0.5, 0.5, 0.25, 0.25, 0, 0, -0.25, -0.25, -0.5, -0.5, -0.5 }, ProbeTriZ = { 0, 1, -1, 1, -1, 1, -1, 1, -1, 0, 1, -1 };   // + the main hull's bow and stern
        const double ProbeY = 0.1;
        static double W2(double period) { double w = 2 * Math.PI / period; return w * w; }

        void ApplyMooring(double m, double dt)
        {
            var mo = Moor;
            double cps = _cps0, sps = _sps0;
            // ---- lines
            double kL = m * W2(mo.LinePeriod), cL = 2 * mo.LineZeta * Math.Sqrt(kL * m), tMax = mo.MaxTensionG * m * G;
            var lines = mo.Lines;
            for (int i = 0; i < lines.Length; i++)
            {
                ref var ln = ref lines[i];
                if (!ln.On) continue;
                if (dt > 0 && ln.Rest != ln.Target)
                    ln.Rest = ln.Rest > ln.Target ? Math.Max(ln.Target, ln.Rest - mo.HaulRate * dt) : Math.Min(ln.Target, ln.Rest + mo.HaulRate * dt);
                var pL = ToLevel(ln.Attach);
                double px = WorldX(pL), pz = WorldZ(pL);
                double dx = ln.Ax - px, dy = ln.Ay - pL.y, dz = ln.Az - pz;
                double L = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                ln.Length = L;
                if (!(L > 1e-6) || L <= ln.Rest) { ln.Tension = 0; continue; }
                double ux = dx / L, uy = dy / L, uz = dz / L;
                var vL = VelAt(pL);
                double vx = vL.x * cps + vL.z * sps, vz = -vL.x * sps + vL.z * cps;
                double toward = vx * ux + vL.y * uy + vz * uz;   // + : the tie point moves toward the cleat (the line slackens)
                double T = kL * (L - ln.Rest) - cL * toward;
                T = T < 0 ? 0 : T > tMax ? tMax : T;
                ln.Tension = T;
                if (T <= 0) continue;
                double fx = T * ux, fz = T * uz;
                // the pull acts at the CG's height: a deck-level line heeling the boat over is not what holds her in a slip (and on a
                // light cat at rest it can roll her past the capsize limit); yaw and surge / sway still come from where it is tied
                ApplyAt(new V3(pL.x, _cgPos.y, pL.z), new V3(fx * cps - fz * sps, T * uy, fx * sps + fz * cps));
            }

            // ---- fenders
            mo.Touching = 0; mo.TouchPen = 0;
            if (mo.FenderCount == 0) return;
            var hull = Boat.Hull;
            double len = hull.Length, hb = 0.5 * hull.BeamOverall;
            if (!mo.NearFenders(St.Px, St.Pz, 0.6 * len + hb)) return;
            var PX = hull.Count >= 3 ? ProbeTriX : hull.Count == 2 ? ProbeMultiX : ProbeMonoX;
            var PZ = hull.Count >= 3 ? ProbeTriZ : hull.Count == 2 ? ProbeMultiZ : ProbeMonoZ;
            double kF = m * W2(mo.FenderPeriod) / 3, cF = 2 * mo.FenderZeta * Math.Sqrt(kF * m / 3);   // ~3 probes share a contact
            for (int p = 0; p < PX.Length; p++)
            {
                var pL = ToLevel(new V3(PX[p] * len, ProbeY, PZ[p] * hb));
                double px = WorldX(pL), pz = WorldZ(pL);
                if (!mo.NearFenders(px, pz, 0)) continue;
                for (int b = 0; b < mo.FenderCount; b++)
                {
                    double pen = mo.Penetration(b, px, pz, out double nx, out double nz);
                    if (pen <= 0 || pen > mo.MaxPen) continue;
                    var vL = VelAt(pL);
                    double vx = vL.x * cps + vL.z * sps, vz = -vL.x * sps + vL.z * cps;
                    double vn = vx * nx + vz * nz;
                    double fn = kF * pen - cF * vn;
                    if (fn <= 0) continue;
                    mo.Touching++; if (pen > mo.TouchPen) mo.TouchPen = pen;
                    double tx = vx - vn * nx, tz = vz - vn * nz, vt = Math.Sqrt(tx * tx + tz * tz);
                    double ft = vt > 1e-4 ? mo.FenderMu * fn * Math.Min(1, vt / 0.2) / vt : 0;
                    double fx = fn * nx - ft * tx, fz = fn * nz - ft * tz;
                    ApplyAt(pL, new V3(fx * cps - fz * sps, 0, fx * sps + fz * cps));
                }
            }
        }
    }
}
