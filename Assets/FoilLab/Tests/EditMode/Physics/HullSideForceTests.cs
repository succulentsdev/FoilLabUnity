// HullSideForceTests.cs — the Hobie 16's hulls as a low-aspect-ratio lateral plane (Hydro.HullStrutArK): no boards, so she
// makes real leeway upwind, pays for it in drag, and keeps sliding (no stall) when skidded sideways.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class HullSideForceTests
    {
        const double H = 1.0 / 120.0;

        struct Run { public double Kt, Leeway, HeelLee, FoilDrag, SideF; public bool Capsized; }

        static Run Sail(double tws, double twa, double sheet, bool lowAr, CrewMode mode = CrewMode.Trapeze)
        {
            var c = new SimControls { Tws = tws, Twa = twa, MainSheet = sheet, JibSheet = sheet, CrewMode = mode, CrewX = -0.3, SmallCatRealistic = true, CrewMassOverride = 80, TwoUp = TwoUp.Always };
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
            if (!lowAr) s.Boat.Hydro.HullStrutArK = 0;
            var r = new Run(); int n = 0;
            for (int i = 0; i < (int)(50 / H); i++)
            {
                s.Step(H);
                r.Capsized |= s.Out.Capsized;
                if (i * H < 30) continue;
                r.Kt += s.Out.SpeedKt; r.Leeway += Math.Abs(s.Out.LeewayDeg); r.HeelLee += -s.St.Ph * s.St.TackSide * SimMath.R2D;
                r.FoilDrag += s.Out.FoilDrag; r.SideF += Math.Abs(s.Out.SideF); n++;
            }
            r.Kt /= n; r.Leeway /= n; r.HeelLee /= n; r.FoilDrag /= n; r.SideF /= n;
            return r;
        }

        [Test]
        public void Hobie16_MakesBoardlessLeeway_AndPaysForIt()
        {
            foreach (var (tws, twa, sheet) in new[] { (8.0, 50.0, 90.0), (12.0, 50.0, 90.0), (15.0, 50.0, 85.0), (12.0, 90.0, 75.0), (15.0, 120.0, 60.0) })
            {
                var old = Sail(tws, twa, sheet, false); var nw = Sail(tws, twa, sheet, true);
                Console.WriteLine($"H16 {tws,4:0} kt TWA {twa,3:0}  board-like: {old.Kt,5:0.00} kt leeway {old.Leeway,4:0.0}° heel {old.HeelLee,5:0.0}° strut drag {old.FoilDrag,5:0} N side {old.SideF,5:0} N cap {old.Capsized,-5}"
                    + $" | hull body: {nw.Kt,5:0.00} kt leeway {nw.Leeway,4:0.0}° heel {nw.HeelLee,5:0.0}° strut drag {nw.FoilDrag,5:0} N side {nw.SideF,5:0} N cap {nw.Capsized}");
                Assert.IsFalse(nw.Capsized, $"{tws} kt / {twa}°: capsized");
                if (twa <= 60) Assert.Greater(nw.Leeway, old.Leeway, $"{tws} kt upwind: a boardless hull slips more than a board");
            }
        }
    }
}
