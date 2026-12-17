// WakeSpectralSourcesTests.cs: the spectral wake's sources (WakeSpectralSourcesCore): footprint volume and segment count of a
// synthetic hull, nothing from a flown hull, and the deposit blobs' energy against the white-water laws. Pure C# (FoilLab.Sim
// types plus the core of WakeSpectralSources.cs), so Tools/OfflineCheck/run-tests.ps1 can run it with that file added.
using System;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class WakeSpectralSourcesTests
    {
        const double Dx = 120.0 / 1024, Dt = 1.0 / 60, Kt = 0.514444;

        /// <summary>Hull along +x (stern at index 0, bow at 32, the driver's order), sine-shaped area, moving ahead at speed.</summary>
        static HullSection[] SineHull(double speed, double length = 4.9, double bMax = 0.15, double aMax = 0.034)
        {
            var s = new HullSection[33];
            for (int k = 0; k < 33; k++)
            {
                double u = (double)k / 32, sh = Math.Max(Math.Sin(Math.PI * u), 0);
                s[k] = new HullSection { X = 10 + (u - 0.5) * length, Z = 10, HalfBeam = bMax * Math.Sqrt(sh), Area = aMax * sh, Surge = speed, Spacing = length / 32 };
            }
            return s;
        }

        /// <summary>Constant section, so the stern station is a real transom (draft Area / (1.4 HalfBeam)).</summary>
        static HullSection[] BoxHull(double speed, double area = 0.05, double halfBeam = 0.15)
        {
            var s = new HullSection[33];
            for (int k = 0; k < 33; k++)
                s[k] = new HullSection { X = 10 + (k / 32.0 - 0.5) * 4.0, Z = 10, HalfBeam = halfBeam, Area = area, Surge = speed, Spacing = 0.125 };
            return s;
        }

        [Test]
        public void FlownHullGivesNoSegmentsAndNoTransomBlob()
        {
            var hull = SineHull(5);
            for (int k = 0; k < hull.Length; k++) { hull[k].Area = 0; hull[k].HalfBeam = 0; }
            var segs = new WakeFootprintSegment[102]; var pts = new WakeFootprintPoint[16]; var blobs = new WakeBlob[16];
            WakeSpectralSourcesCore.BuildFootprint(hull, 1, default, Dx, 0, 0, segs, pts, out int s, out int p);
            WakeSpectralSourcesCore.BuildBlobs(hull, 1, default, 1, 0, Dt, Dx, 0, 0, blobs, out int c);
            Assert.AreEqual(0, s); Assert.AreEqual(0, p); Assert.AreEqual(0, c);
        }

        [Test]
        public void SyntheticHullHasTheRightSegmentCountAndVolume()
        {
            double length = 4.9, aMax = 0.034, vol = aMax * length * 2 / Math.PI;   // integral of aMax sin(pi u) over the length
            var hull = SineHull(5, length, 0.15, aMax);
            var segs = new WakeFootprintSegment[102]; var pts = new WakeFootprintPoint[16];
            WakeSpectralSourcesCore.BuildFootprint(hull, 1, default, Dx, 0, 0, segs, pts, out int count, out int points);
            Assert.AreEqual(32, count, "wet stations 1..31, plus the dry stations either side that close the ends");
            Assert.AreEqual(0, points);
            double sum = 0; int n = (int)(20 / Dx);
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    sum += WakeSpectralReference.FootprintAt(x + 0.5f, z + 0.5f, new ReadOnlySpan<WakeFootprintSegment>(segs, 0, count), default);
            Assert.AreEqual(1.0, sum * Dx * Dx / vol, 0.03);
        }

        [Test]
        public void TwoHullsFillTwoRunsOfSegments()
        {
            var a = SineHull(5); var b = SineHull(5);
            for (int k = 0; k < 33; k++) b[k].Z += 2.3;
            var both = new HullSection[66]; a.CopyTo(both, 0); b.CopyTo(both, 33);
            var segs = new WakeFootprintSegment[102]; var pts = new WakeFootprintPoint[16];
            WakeSpectralSourcesCore.BuildFootprint(both, 2, default, Dx, 0, 0, segs, pts, out int count, out _);
            Assert.AreEqual(64, count);
        }

        [Test]
        public void RudderBlobEnergyIsBladePowerTimesDt()
        {
            double u = 9 * Kt, chord = 0.2, depth = 0.5;
            long ox = 100, oz = -40;
            var blade = new WakeBlade { X = 12.0, Z = 7.0, VelX = u, VelZ = 0, Chord = chord, Depth = depth };
            var blobs = new WakeBlob[16];
            WakeSpectralSourcesCore.BuildBlobs(default, 0, new[] { blade }, 1, 0, Dt, Dx, ox, oz, blobs, out int count);
            Assert.AreEqual(1, count);
            var b = blobs[0];
            double power = WakeWhiteWater.BladePower(u, 0.12 * chord, depth);
            Assert.Greater(power, 0, "a Hobie rudder at 9 kt ventilates at least partly");
            double hl = b.HalfLength * Dx, hw = b.HalfWidth * Dx;   // texels back to metres
            Assert.AreEqual(Math.Max(u * Dt, 1.5 * Dx), hl, 1e-4);
            Assert.AreEqual(WakeWhiteWater.SprayHalfWidth(u), hw, 1e-4);
            double joules = b.Foam / WakeWhiteWater.FoamPerJoule * (16.0 / 15) * (16.0 / 15) * hl * hw;
            Assert.AreEqual(power * Dt, joules, power * Dt * 2e-3, "integrated foam energy");
            Assert.AreEqual(power * Dt, b.Bubbles / WakeWhiteWater.BubblesPerJoule * (16.0 / 15) * (16.0 / 15) * hl * hw, power * Dt * 2e-3, "bubbles");
            Assert.AreEqual(power * Dt, b.Agitation / WakeWhiteWater.AgitationPerJoule * (16.0 / 15) * (16.0 / 15) * hl * hw, power * Dt * 2e-3, "agitation");
            // centred half a frame's move behind the blade, in window texels; direction of travel
            Assert.AreEqual((12.0 - 0.5 * u * Dt) / Dx - ox, b.Cx, 1e-3);
            Assert.AreEqual(7.0 / Dx - oz, b.Cz, 1e-3);
            Assert.AreEqual(1, b.DirX, 1e-6); Assert.AreEqual(0, b.DirZ, 1e-6);
        }

        [Test]
        public void SlowBladeLaysNothing()
        {
            var blade = new WakeBlade { X = 1, Z = 1, VelX = 0.2, VelZ = 0, Chord = 0.2, Depth = 0.5 };
            WakeSpectralSourcesCore.BuildBlobs(default, 0, new[] { blade }, 1, 0, Dt, Dx, 0, 0, new WakeBlob[16], out int count);
            Assert.AreEqual(0, count);
        }

        [Test]
        public void BladeLaysAPointFootprintOfItsVolume()
        {
            double u = 9 * Kt, chord = 0.2, depth = 0.5;
            var blade = new WakeBlade { X = 12.0, Z = 7.0, VelX = u, VelZ = 0, Chord = chord, Depth = depth };
            var segs = new WakeFootprintSegment[102]; var pts = new WakeFootprintPoint[16];
            WakeSpectralSourcesCore.BuildFootprint(default, 0, new[] { blade }, Dx, 5, 6, segs, pts, out int s, out int p);
            Assert.AreEqual(0, s); Assert.AreEqual(1, p);
            double volume = WakeSpectralReference.AppendageVolume(chord, 0.12 * chord, depth, u);
            double sigma = pts[0].Sigma * Dx;
            Assert.AreEqual(volume, pts[0].Peak * 2 * Math.PI * sigma * sigma, volume * 1e-4);
            Assert.AreEqual(12.0 / Dx - 5, pts[0].X, 1e-3); Assert.AreEqual(7.0 / Dx - 6, pts[0].Z, 1e-3);
        }

        [Test]
        public void TransomFoamIsScaledByDryButBubblesAreNot()
        {
            double u = 4.0;
            var hull = BoxHull(u);
            var blobs = new WakeBlob[16];
            WakeSpectralSourcesCore.BuildBlobs(hull, 1, default, 1, 0, Dt, Dx, 0, 0, blobs, out int count);
            Assert.AreEqual(2, count, "the transom blob, then the hull's friction wake");
            var b = blobs[0];
            double draft = 0.05 / (1.4 * 0.15), power = WakeWhiteWater.TransomPower(u, 0.15, draft), dry = WakeWhiteWater.TransomDry(u, draft);
            Assert.That(dry, Is.GreaterThan(0).And.LessThan(1), "chosen to be partly dry");
            double hl = b.HalfLength * Dx, hw = b.HalfWidth * Dx, area = (16.0 / 15) * (16.0 / 15) * hl * hw;
            Assert.AreEqual(Math.Max(0.15, 1.5 * Dx), hw, 1e-4);
            Assert.AreEqual(power * Dt, b.Bubbles / WakeWhiteWater.BubblesPerJoule * area, power * Dt * 2e-3, "bubbles take all of it");
            Assert.AreEqual(power * Dt, b.Agitation / WakeWhiteWater.AgitationPerJoule * area, power * Dt * 2e-3, "agitation too");
            Assert.AreEqual(dry * power * Dt, b.Foam / WakeWhiteWater.FoamPerJoule * area, power * Dt * 2e-3, "foam only the dry share");
            Assert.AreEqual(hull[0].X / Dx - 0.5 * u * Dt / Dx, b.Cx, 1e-3, "at the stern station, half a frame back");
        }

        [Test]
        public void SlowHullLaysNoTransomBlob()
        {
            WakeSpectralSourcesCore.BuildBlobs(BoxHull(0.25), 1, default, 1, 0, Dt, Dx, 0, 0, new WakeBlob[16], out int count);
            Assert.AreEqual(0, count);
        }

        [Test]
        public void HullFrictionWakeStirsButNeverWhitens()
        {
            double u = 4.0;
            var hull = BoxHull(u);
            var blobs = new WakeBlob[16];
            WakeSpectralSourcesCore.BuildBlobs(hull, 1, default, 1, 0, Dt, Dx, 0, 0, blobs, out int count);
            Assert.AreEqual(2, count);
            var b = blobs[1];
            double t = 0.05 / (1.4 * 0.15), girth = Math.PI * Math.Sqrt(0.5 * (0.15 * 0.15 + t * t));
            double power = WakeWhiteWater.HullFrictionPower(u, 4.0, 33 * girth * 0.125);
            double hl = b.HalfLength * Dx, hw = b.HalfWidth * Dx, area = (16.0 / 15) * (16.0 / 15) * hl * hw;
            Assert.AreEqual(Math.Max(0.15, 1.5 * Dx), hw, 1e-4, "a beam wide");
            Assert.AreEqual(0, b.Foam, 0, "skin friction does not whiten");
            Assert.AreEqual(power * Dt, b.Bubbles / (WakeWhiteWater.BubblesPerJoule * WakeWhiteWater.HullWakeShare) * area, power * Dt * 2e-3, "bubbles");
            Assert.AreEqual(power * Dt, b.Agitation / (WakeWhiteWater.AgitationPerJoule * WakeWhiteWater.HullWakeShare) * area, power * Dt * 2e-3, "agitation");
            Assert.AreEqual(blobs[0].Cx, b.Cx, 1e-6, "same place as the transom blob");
        }

        [Test]
        public void HullFrictionPowerIsIttc57()
        {
            double u = 9 * Kt, l = 4.9, s = 1.5;
            double cf = 0.075 / Math.Pow(Math.Log10(u * l / 1.19e-6) - 2, 2);
            Assert.That(cf, Is.GreaterThan(0.0025).And.LessThan(0.0029));
            Assert.AreEqual(0.5 * 1000 * cf * s * u * u * u, WakeWhiteWater.HullFrictionPower(u, l, s), 1e-6);
            Assert.Zero(WakeWhiteWater.HullFrictionPower(0, l, s));
            Assert.Zero(WakeWhiteWater.HullFrictionPower(u, l, 0));
        }

        [Test]
        public void SlowBladeBandIsAtLeastOneAndAHalfTexels()
        {
            double u = 5 * Kt;
            var blade = new WakeBlade { X = 12.0, Z = 7.0, VelX = u, VelZ = 0, Chord = 0.2, Depth = 0.3 };
            var blobs = new WakeBlob[16];
            WakeSpectralSourcesCore.BuildBlobs(default, 0, new[] { blade }, 1, 0, Dt, Dx, 0, 0, blobs, out int count);
            Assert.AreEqual(1, count, "a 0.3 m deep blade at 5 kt ventilates a little");
            Assert.Less(WakeWhiteWater.SprayHalfWidth(u), 1.5 * Dx);
            Assert.AreEqual(1.5 * Dx, blobs[0].HalfWidth * Dx, 1e-4);
        }
    }
}
