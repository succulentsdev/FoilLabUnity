// SailLoadMathTests.cs — the view-side scalars behind the GPU sail load. Pure C#: runs in Unity's EditMode runner and offline
// (Tools\OfflineCheck\run-tests.ps1 -Tests <this file>,Assets\FoilLab\Runtime\Presentation\SailLoadMath.cs).
using System;
using FoilLab;
using NUnit.Framework;

public class SailLoadMathTests
{
    const double KT = SailLoadMath.KT;

    [Test]
    public void DynamicPressureIsHalfRhoVSquared()
    {
        Assert.AreEqual(0.5 * 1.225 * 100, SailLoadMath.DynamicPressure(10), 1e-9);
        Assert.AreEqual(4 * SailLoadMath.DynamicPressure(5), SailLoadMath.DynamicPressure(10), 1e-9);
    }

    [Test]
    public void PressureIsNormalisedToTheReferenceWindAndCapped()
    {
        Assert.AreEqual(1.0, SailLoadMath.Q01(22 * KT, 22), 1e-9);
        Assert.AreEqual(0.25, SailLoadMath.Q01(11 * KT, 22), 1e-9);
        Assert.Less(SailLoadMath.Q01(6 * KT, 22), 0.08);
        Assert.AreEqual(1.5, SailLoadMath.Q01(60 * KT, 22), 1e-9);
        Assert.AreEqual(0.0, SailLoadMath.Q01(0, 22));
        Assert.AreEqual(0.0, SailLoadMath.Q01(double.NaN, 22));
    }

    [Test]
    public void TensionFallsAsTheSheetIsEasedAndIgnoresTheTack()
    {
        Assert.AreEqual(1.0, SailLoadMath.Tension(4 * SailLoadMath.D2R), 1e-9);
        Assert.AreEqual(0.0, SailLoadMath.Tension(70 * SailLoadMath.D2R), 1e-9);
        double last = 1;
        for (int deg = 6; deg <= 56; deg += 5) { double t = SailLoadMath.Tension(deg * SailLoadMath.D2R); Assert.LessOrEqual(t, last); last = t; }
        Assert.AreEqual(SailLoadMath.Tension(0.4), SailLoadMath.Tension(-0.4), 1e-12);
    }

    [Test]
    public void LoadFadesThroughTheCentrelineOnATack()
    {
        Assert.AreEqual(0.0, SailLoadMath.TackEnvelope(0), 1e-12);
        Assert.AreEqual(1.0, SailLoadMath.TackEnvelope(0.1), 1e-12);
        Assert.AreEqual(1.0, SailLoadMath.TackEnvelope(-0.1), 1e-12);
        double prev = 0;   // continuous across the crossing: no step larger than the sample spacing allows
        for (double a = -0.05; a <= 0.05; a += 0.001) { double e = SailLoadMath.TackEnvelope(a); if (a > -0.05) Assert.Less(Math.Abs(e - prev), 0.05); prev = e; }
    }

    [Test]
    public void FollowNeverOvershootsAndRisesFasterThanItFalls()
    {
        double up = 0, down = 1;
        for (int i = 0; i < 6; i++) { up = SailLoadMath.Follow(up, 1, 1 / 60.0, 0.18, 0.45); down = SailLoadMath.Follow(down, 0, 1 / 60.0, 0.18, 0.45); }
        Assert.Greater(up, 0); Assert.Less(up, 1);
        Assert.Greater(up, 1 - down);                                         // a gust loads quicker than a lull unloads
        Assert.AreEqual(0.3, SailLoadMath.Follow(0.3, 1, 0, 0.18, 0.45));     // paused: holds
        Assert.AreEqual(1.0, SailLoadMath.Follow(0.3, 1, 10, 0.18, 0.45), 1e-9);
        // a spike in the wind moves the value by a bounded step per frame, whatever its size
        Assert.Less(SailLoadMath.Follow(0.1, 1.5, 1 / 60.0, 0.18, 0.45) - 0.1, 0.13);
    }

    [Test]
    public void FlutterStaysInItsBandAndBelowTheStrobeLimit()
    {
        for (double kt = 0; kt <= 60; kt += 2)
        {
            double pulse = SailLoadMath.BandHz(kt * KT, 8, 24, 4, 6), ripple = SailLoadMath.BandHz(kt * KT, 8, 24, 10, 14);
            Assert.GreaterOrEqual(pulse, 4); Assert.LessOrEqual(pulse, 6);
            Assert.GreaterOrEqual(ripple, 10); Assert.LessOrEqual(ripple, 14);
            Assert.Less(ripple * 1.29, 25);                                   // the fast layer too: under 25 Hz, so 60 fps never strobes it
        }
        Assert.Greater(SailLoadMath.BandHz(22 * KT, 8, 24, 10, 14), SailLoadMath.BandHz(10 * KT, 8, 24, 10, 14));
    }

    [Test]
    public void PhaseAdvancesContinuouslyWhenTheFrequencyChanges()
    {
        double p = 0, hz = 10; int cycles = 0;
        for (int i = 0; i < 600; i++)
        {
            double before = p;
            hz = i == 300 ? 14 : hz;                                          // the wind jumps: the frequency changes, the phase does not
            p = SailLoadMath.Advance(p, hz, 1 / 60.0);
            Assert.GreaterOrEqual(p, 0); Assert.Less(p, SailLoadMath.TwoPi);
            double step = p - before; if (step < 0) { step += SailLoadMath.TwoPi; cycles++; }
            Assert.AreEqual(SailLoadMath.TwoPi * hz / 60.0, step, 1e-9);
        }
        Assert.AreEqual(5 * 10 + 5 * 14, cycles, 1);
        Assert.AreEqual(1.25, SailLoadMath.Advance(1.25, 12, 0));             // paused: the wave stands still
    }
}
