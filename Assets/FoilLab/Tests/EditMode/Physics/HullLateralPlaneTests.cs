// HullLateralPlaneTests.cs — the Hobie 16's lateral plane spread over its 15 hull stations (Hydro.HullPlaneLiftK): slender-body lift
// from each station's live immersed draft, so the centre of lateral resistance follows the trim, a lifted hull sheds its grip station by
// station, and the yaw added mass is the strip-theory one (ρπT²/2·x² per station) rather than one strut's.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class HullLateralPlaneTests
    {
        const double H = 1.0 / 120.0;

        static SimControls Towed(double crewX) => new SimControls { Tws = 0.01, Twa = 90, MainSheet = 0, JibSheet = 0, CrewMode = CrewMode.Tramp, CrewX = crewX, SmallCatRealistic = true, CrewMassOverride = 80, TwoUp = TwoUp.Always };

        /// <summary>Tow her at `kt` with `sway` m/s of leeway-style sideslip and the heel pinned: the hulls' plane alone makes the side force.</summary>
        static (double clr, double f0, double f1, double bow, double stern) Tow(double crewX, double kt, double sway, double heelDeg)
        {
            var c = Towed(crewX);
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = kt * SimMath.KT, Model = PhysicsModel.Realism });
            double clr = 0, f0 = 0, f1 = 0, bow = 0, stern = 0; int n = 0;
            for (int i = 0; i < 20 / H; i++)
            {
                s.St.U = kt * SimMath.KT; s.St.W = sway; s.St.R = 0; s.St.Ph = heelDeg * SimMath.D2R; s.St.P = 0;
                s.Step(H);
                if (i * H < 12) continue;
                clr += s.HullPlaneClrX; f0 += s.HullPlaneSideForce(0); f1 += s.HullPlaneSideForce(1); bow += s.Out.BowImmersion; stern += s.Out.SternImmersion; n++;
            }
            return (clr / n, f0 / n, f1 / n, bow / n, stern / n);
        }

        [Test]
        public void ClrMovesForward_WhenTheBowIsMoreImmersed()
        {
            var fwd = Tow(0.4, 6, 0.5, 0); var aft = Tow(-1.4, 6, 0.5, 0);
            Console.WriteLine($"towed 6 kt, 0.5 m/s sway: crew x +0.4: bow imm {fwd.bow:0.000} stern {fwd.stern:0.000} CLR {fwd.clr:0.000} m | crew x -1.4: bow imm {aft.bow:0.000} stern {aft.stern:0.000} CLR {aft.clr:0.000} m");
            Assert.Greater(fwd.bow, aft.bow + 0.005, "crew forward buries the bow");
            Assert.Greater(fwd.clr, aft.clr + 0.03, "the lateral plane's centre follows the immersed hull forward");
        }

        [Test]
        public void WithTheWindwardHullFlying_TheLeeHullCarriesTheLateralForce()
        {
            var level = Tow(-0.3, 8, 0.5, 0);
            var flying = Tow(-0.3, 8, 0.5, 9);
            double tot0 = Math.Abs(level.f0) + Math.Abs(level.f1), tot1 = Math.Abs(flying.f0) + Math.Abs(flying.f1);
            double share0 = Math.Max(Math.Abs(level.f0), Math.Abs(level.f1)) / tot0, share1 = Math.Max(Math.Abs(flying.f0), Math.Abs(flying.f1)) / tot1;
            Console.WriteLine($"towed 8 kt: level F {level.f0:0} / {level.f1:0} N (share {share0:0.00}) | 9° heel F {flying.f0:0} / {flying.f1:0} N (share {share1:0.00})");
            Assert.Less(share0, 0.6, "both hulls down: they share it");
            Assert.Greater(share1, 0.9, "the windward hull out of the water: the lee hull carries it all");
        }

        /// <summary>Strip theory over both hulls on the drawn hull's own draft at waterline height `wl`: ∫ρπT²/2 dx (sway) and ∫ρπT²/2·(x−xg)² dx (yaw).</summary>
        static void Strip(double wl, double xg, out double sway, out double yaw)
        {
            var w = HullWaterlines.Find("hobie16", false); sway = 0; yaw = 0;
            int n = 400; double dx = (w.X1 - w.X0) / n;
            for (int i = 0; i < n; i++)
            {
                double x = w.X0 + (i + 0.5) * dx, t = Math.Max(0, wl - w.BottomY(x)), m = 0.5 * 1025 * Math.PI * t * t * dx;
                sway += 2 * m; yaw += 2 * m * (x - xg) * (x - xg);
            }
        }

        static void Rest(double swayCh, out double sway, out double yaw, out double xg)
        {
            var c = Towed(-0.3);
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 0, Model = PhysicsModel.Realism });
            s.Boat.Realism.SwayCh = swayCh;
            for (int i = 0; i < 8 / H; i++) { s.St.U = 0; s.St.W = 0; s.St.R = 0; s.Step(H); }
            xg = s.St.CgB.x; sway = s.St.MaSway; yaw = s.St.MaYaw;
        }

        [Test]
        public void YawAddedMass_IsTheStripTheoryOne()
        {
            Rest(1.0, out double sw1, out double yw1, out double xg); Rest(0.0, out double sw0, out double yw0, out _);   // the rudders' plates cancel
            double sway = sw1 - sw0, yaw = yw1 - yw0;
            // the waterline she floats at (crew and ghost aboard) is the one whose strip-theory sway added mass the sim reports; the yaw one then follows from the shape
            double lo = 0.12, hi = 0.30, ss, sy;
            for (int k = 0; k < 40; k++) { double mid = 0.5 * (lo + hi); Strip(mid, xg, out ss, out _); if (ss < sway) lo = mid; else hi = mid; }
            Strip(0.5 * (lo + hi), xg, out ss, out sy);
            Console.WriteLine($"hulls' added mass: sway {sway:0} kg, yaw {yaw:0} kg m²; strip theory at the matching {0.5 * (lo + hi):0.000} m waterline: sway {ss:0}, yaw {sy:0} (CG x {xg:0.00})");
            Assert.AreEqual(sy, yaw, 0.3 * sy, "yaw added mass within 30% of strip theory");
            Assert.Greater(yaw, 300, "more than the one mast-station strut it replaces (~300 kg m²)");
        }

        [Test]
        public void UpwindLeeway_StaysWhereTheStrutModelPutIt()
        {
            var c = new SimControls { Tws = 12, Twa = 50, MainSheet = 90, JibSheet = 90, CrewMode = CrewMode.Trapeze, CrewX = -0.3, SmallCatRealistic = true, CrewMassOverride = 80, TwoUp = TwoUp.Always };
            var s = new FoilSim("hobie16", c, null, new ResetOptions { Controls = ControlPatch.From(c), U0 = 3, Model = PhysicsModel.Realism });
            double lw = 0, kt = 0; int n = 0;
            for (int i = 0; i < (int)(50 / H); i++)
            {
                s.Step(H);
                if (i * H < 30) continue;
                lw += Math.Abs(s.Out.LeewayDeg); kt += s.Out.SpeedKt; n++;
            }
            lw /= n; kt /= n;
            Console.WriteLine($"12 kt TWA 50: {kt:0.00} kt, leeway {lw:0.00}° (strut model: 8.60 kt, 5.0°)");
            Assert.AreEqual(5.0, lw, 0.5);
            Assert.AreEqual(8.6, kt, 0.2);
        }
    }
}
