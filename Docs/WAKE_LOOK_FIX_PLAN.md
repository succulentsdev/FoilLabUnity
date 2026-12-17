# Physical wake: look fixes (plan for one implementing agent)

2026-12-16. Follows `Docs/WAKE_OVERHAUL_PLAN.md` (the physical wake, `_FLPhysicalWake` / `WakeSolver.Spectral`). Four problems from
Grant's low-sun captures at sailing speed, checked against `Docs/Reference/hobie16_wake_references/` (medium and high speed):

1. Crests lit like thin white noodles.
2. The water right behind the sterns is a glassy mirror (bright specular mounds), not rough, pale and aerated.
3. White water sparse and broken: rudder trails are flecks, they do not widen or merge, almost nothing between the hulls.
4. The far wake is too regular and lasts too long; lines can end at the 120 m window's edge.

No solver math changes. `FoilLabWakeSpectral.compute` is not touched; `WakeSpectralReference.cs` only gains one pure law and two
constants in `WakeWhiteWater` (nothing the solver or `check-wakemath` computes with), and one existing look constant changes.

## 0. Rules for the implementer

- Work in `C:\Users\Grant\Desktop\FoilLabUnity\FoilLab-hdrp` only. No Unity editor, no Unity MCP, no Play, no captures. Do not commit.
- Other sessions have uncommitted edits in `WaterRealistic.shader`, `FoilLabWake.hlsl`, `FoilLabKelvin.hlsl`, `WakeWaveSimulator.cs`
  and `harness_wake.hlsl`. Change only the lines named here. Never edit `LocalHullFluid.cs`, `FoilLabLocalFluid.compute`,
  `WaterUniformDriver.cs`, `FoilLabWaterPressure.hlsl`, `FoilLabWakeSpectral.compute`.
- Every file in this plan is **LF** (checked). Use the Edit tool for every change. Do **not** use `sed`/`awk` in Git Bash or
  PowerShell `Set-Content` on these files (they rewrite line endings or encoding).
- Line numbers below are as of this plan; match on the quoted text, not the number.
- Legacy rule: with `_FLPhysicalWake = 0` and `_WakeLayerDebug = 0` every edited shader expression must give the same value as
  before. Every edit is a ternary or `if` on `FL_PhysicalWake()` whose false side is the original text verbatim, or a factor
  `* 1.0` / term `+ 0.0` that is exact in IEEE float. Section 7 lists this edit by edit; state it in your report.
- If anything here disagrees with the code you find, stop and report instead of improvising.

## 1. What is wrong, and why (findings)

| # | Cause | Where |
|---|---|---|
| 1 | `wakeCrest = smoothstep(0.004, 0.042, h) * smoothstep(0.012, 0.19, curvature)` saturates at the physical wake's real 5 to 11 cm heights and `k^2 H` curvatures (a 3 m wave of 5 cm: 0.22 /m), so every crest top gets a thin pale rim | `WaterRealistic.shader:679-681` |
| 2a | In physical mode the Kelvin **slick** (the slow boat's glassy triangle between the two sterns) still cuts the ambient ripples to 25 to 35 % (`capSlope`, `slope`, `o.slope *= 1 - 0.7 slick`) for ~4 m behind the transoms, and the **lane** calms them by up to 40 % for `U x 14 s` (64 m at 9 kt) | `FoilLabKelvin.hlsl:260-261`, `WaterRealistic.shader:774-775` |
| 2b | Nothing in physical mode adds unresolved roughness where the field is agitated: the stern hump (8 cm, `WAKE_OVERHAUL_PLAN` 4) is a smooth mound that mirrors the low sun | `WaterRealistic.shader:903-909, 985, 997` |
| 2c | The pale lane: field bubbles go through `1 - exp(-0.23 b)` (max 0.37 at b = 2) and then `dilution x tailK`, both driven by the **foam's** youth. Bubbles laid without foam (the transom's wet share) have youth 0, so `tailK = 0` and they never show | `FoilLabWake.hlsl:89, 189-190` |
| 3a | Rudder blob half-width floor is 0.06 m (0.5 texel). Below about 7.5 kt (`SprayHalfWidth < 1.5 dx` = 0.176 m on the 1024 grid) the band is narrower than the texel spacing, so the quartic is sampled at texel centres that sometimes miss it: beads and gaps as the track crosses texel rows at a slant. Along the track the deposit **is** continuous (half-length >= max(U dt, 1.5 dx), centre spacing U dt: ripple under 13 %) | `WakeSpectralSources.cs:81` |
| 3b | Spreading is weaker than the overhaul plan says: agitation is laid only in the 0.2 to 0.4 m rudder and transom bands and decays in 1.5 s, so a trail's added variance is at most `2 x 0.08 m^2/s x 1.5 s` = 0.24 m^2 (sigma 0.49 m), and less as agitation diffuses itself. Plan section 4's "0.97 m at 15 m, trails touch three lengths back" assumed agitation held at 1. No source stirs the hull's own lane at all | compute `Foam` kernel; `WakeWhiteWater.AgitationLife` |
| 3c | The lace renderer was built for the wide legacy mask: field foam maps through `1 - exp(-0.55 f)` (the plan's "foam 1 = full cover" reads as 42 %), then age erosion, clumping in ~11 m noise patches and the tail cut all thin it again, although the field's foam already decays with `FoamLife`. On a 0.4 m trail the 11 m clumps cut it into pieces: flecks | `FoilLabWake.hlsl:87, 137, 140` |
| 4 | Physics: the linear solver keeps every wave; viscosity is negligible at these wavelengths and nothing couples the wake to the ambient sea (refraction by orbital currents, wave-wave scattering, wind-sea breaking). In calm water a real wake does persist. In a 15 kt sea a Hobie's 2 to 5 cm wake waves fall below the sea's own slopes (Cox-Munk at 7.7 m/s: rms slope about 0.2) within a few boat lengths. The window's round fade (43 to 60 m from the window centre, i.e. from ~31 m abeam of the boat) then truncates lines that are still at full strength | `FoilLabWaterPressure.hlsl:22` (not edited) |

## 2. The fixes in one view

| Fix | Physics or look | Files |
|---|---|---|
| A. Crest highlight from steepness `sqrt(H x curvature)` (the same `kH = -a/g` the solver's breaking test uses), lit from 0.22 to 0.40 | look (gate is physical) | `FoilLabWakeLayers.hlsl`, `WaterRealistic.shader` |
| B. Hull skin-friction wake: one more deposit blob per wet hull, ITTC-57 friction power, a beam wide, stirs (bubbles + agitation), never whitens | physics (power, width); look (`HullWakeShare`) | `WakeSpectralReference.cs` (`WakeWhiteWater`), `WakeSpectralSources.cs`, tests |
| C. Rudder band at least 1.5 texels wide | numerics (fixes aliasing) | `WakeSpectralSources.cs`, tests |
| D. `AgitationLife` 1.5 s to 3.0 s | look constant | `WakeSpectralReference.cs` |
| E. Agitated water is rough: GGX alpha^2 from agitation; the Kelvin lane stops calming where the field is agitated; the slick fades above Froude 0.34 to 0.5 | look (roughness from Cox-Munk magnitude) | `FoilLabWakeLayers.hlsl`, `WaterRealistic.shader`, `FoilLabKelvin.hlsl` |
| F. Physical-mode foam and bubble mapping in the lace renderer | look | `FoilLabWakeLayers.hlsl`, `FoilLabWake.hlsl` |
| G. Far-wake fade and along-crest patchiness in a wind sea, by distance from the boat | look only (stated as such) | `FoilLabWakeLayers.hlsl`, `WaterRealistic.shader`, `WakeWaveSimulator.cs` (one global) |

## 3. Edits, in order

### Step 1. `Assets/FoilLab/Runtime/Sim/Waves/WakeSpectralReference.cs` (class `WakeWhiteWater`, LF)

1a. Look constant change, line 422:

    before: public const double FoamLife = 4.0, BubbleLife = 2.5, YouthLife = 4.0, AgitationLife = 1.5;
    after:  public const double FoamLife = 4.0, BubbleLife = 2.5, YouthLife = 4.0, AgitationLife = 3.0;

Why: the medium-speed photo shows each trail widening from ~0.5 m to ~1.5 to 2 m over 15 to 20 m (3 to 4 s at 9 kt). That needs
`integral K dt = sigma^2 / 2` of about 0.28 m^2; with `SpreadDiffusivity` 0.08 m^2/s at agitation 1 that is ~3.5 s of agitation.
3.0 s also sets how long the stirred lane stays rough (fix E): full to ~5 m, gone by ~26 m at 9 kt. The diffusion number does not
depend on it (stability unchanged). Update the summary comment on line 421 only if it mentions 1.5 (it does not).

1b. Add, directly after the `LocalHandoff` constant (line 432), a look constant:

```csharp
        /// <summary>Share of a hull's skin-friction power (HullFrictionPower) that stirs the surface: laid as bubbles and agitation,
        /// none as foam. A wet hull's boundary layer rolls up behind the stern as a turbulent, lightly aerated lane about a beam
        /// wide (the pale, rough strip behind each hull in the medium-speed photos), not as white water.</summary>
        public const double HullWakeShare = 0.25;
```

1c. Add, directly after `public const double MaxDiffusionNumber = 0.2;` (line 446), a physical constant and, after
`TransomPower` (ends line 506), the law:

```csharp
        /// <summary>Kinematic viscosity of sea water at 15 C, m^2/s.</summary>
        public const double KinematicViscosity = 1.19e-6;
```

```csharp
        /// <summary>W dissipated in a hull's turbulent skin-friction wake: the ITTC-57 friction drag times speed,
        /// 1/2 rho Cf S U^3 with Cf = 0.075 / (log10 Re - 2)^2, Re = U L / nu (floored at 1e5). wetLength m, wettedArea m^2.</summary>
        public static double HullFrictionPower(double speed, double wetLength, double wettedArea)
        {
            if (!(speed > 0) || !(wetLength > 0) || !(wettedArea > 0)) return 0;
            double lg = Math.Log10(Math.Max(speed * wetLength / KinematicViscosity, 1e5)) - 2;
            return 0.5 * Rho * 0.075 / (lg * lg) * wettedArea * speed * speed * speed;
        }
```

Hand values (sine hull of the tests: 4.9 m, half-beam 0.15 m, area 0.034 m^2, S about 2.1 m^2; Cf 0.0033 / 0.0030 / 0.0027):

| Speed | Friction power per hull | J/m^2 over a 0.35 m band | Bubbles and agitation laid (x 0.02 x 0.25) |
|---|---|---|---|
| 3 kt | 12 W | 23 | 0.12 |
| 5 kt | 53 W | 58 | 0.29 |
| 9 kt | 280 W | 172 | 0.86 |

So a slow hull leaves an almost calm lane (the Kelvin look survives), a sailing hull a stirred one. For scale: 280 W is the same
order as the rudder (301 W at 9 kt) and five times the transom (54 W); skin friction is most of a Hobie's drag at 9 kt.

### Step 2. `Assets/FoilLab/Runtime/Presentation/WakeSpectralSources.cs` (class `WakeSpectralSourcesCore`, LF)

2a. Rudder band floor (line 81):

    before: double halfWidth = Math.Max(WakeWhiteWater.SprayHalfWidth(u), MinSprayHalfWidth);
    after:  double halfWidth = Math.Max(WakeWhiteWater.SprayHalfWidth(u), Math.Max(MinSprayHalfWidth, minHalf));

Why: the same 1.5-texel rule the half-length already follows, for the same reason (a quartic of half-width 1.5 texels summed over
texel centres varies under 3 % with the sub-texel offset; at 0.5 texel it drops to zero). Energy is unchanged:
`BlobCentreEnergy` normalises by the half-width used. At 9 kt the spray band (0.209 m) is already wider, so nothing changes there.
Update the doc comment on line 63: `half-width max(SprayHalfWidth, 0.06 m)` -> `half-width max(SprayHalfWidth, 0.06 m, 1.5 dx)`.

2b. `Make` gets an optional stir share (lines 110-121). Signature and two lines:

    before: static WakeBlob Make(double x, double z, double dirX, double dirZ, double power, double foamShare, double dt,
                double halfLength, double halfWidth, double dx, long ox, long oz)
    after:  static WakeBlob Make(double x, double z, double dirX, double dirZ, double power, double foamShare, double dt,
                double halfLength, double halfWidth, double dx, long ox, long oz, double stirShare = 1.0)

    before: Bubbles = (float)(WakeWhiteWater.BubblesPerJoule * centre),
            Agitation = (float)(WakeWhiteWater.AgitationPerJoule * centre),
    after:  Bubbles = (float)(WakeWhiteWater.BubblesPerJoule * centre * stirShare),
            Agitation = (float)(WakeWhiteWater.AgitationPerJoule * centre * stirShare),

Existing callers pass nothing (1.0), so blade and transom blobs are unchanged.

2c. The hull friction-wake blob. In `BuildBlobs`, in the per-hull loop, directly after the existing transom line (line 106)

    blobs[count++] = Make(s.X - 0.5 * vx * dt, s.Z - 0.5 * vz * dt, vx / u, vz / u, power, dry, dt, halfLength, halfWidth, dx, ox, oz);

insert:

```csharp
                // the hull's skin-friction wake: a turbulent lane a beam wide behind the stern; stirs (bubbles, agitation), never whitens
                double wetArea = 0, maxHalf = 0, fore = best;
                for (int k = 0; k < hull.Length; k++)
                {
                    var st = hull[k];
                    if (!(st.Area > 1e-7) || !(st.HalfBeam > 0)) continue;
                    double t = st.Area / (TransomDraftBeams * st.HalfBeam);
                    wetArea += Math.PI * Math.Sqrt(0.5 * (st.HalfBeam * st.HalfBeam + t * t)) * st.Spacing;   // wetted half-ellipse girth x station spacing
                    maxHalf = Math.Max(maxHalf, st.HalfBeam);
                    fore = Math.Max(fore, st.X * fwdX + st.Z * fwdZ);
                }
                double friction = WakeWhiteWater.HullFrictionPower(u, Math.Max(fore - best, s.Spacing), wetArea);
                if (friction > 0 && count < blobs.Length)
                    blobs[count++] = Make(s.X - 0.5 * vx * dt, s.Z - 0.5 * vz * dt, vx / u, vz / u, friction, 0.0, dt, halfLength,
                        Math.Max(maxHalf, minHalf), dx, ox, oz, WakeWhiteWater.HullWakeShare);
```

(`best` is the stern's along-track coordinate from the loop above; `s`, `vx`, `vz`, `u`, `halfLength`, `minHalf` are already in
scope.) Update the method's doc comment (lines 61-66) with one sentence: "Then, per wet hull, a friction-wake blob at the same place:
power HullFrictionPower (ITTC-57 over the wet stations' girth x spacing), half-width max(widest HalfBeam, 1.5 dx), no foam, bubbles
and agitation times HullWakeShare." Capacity: 3 hulls x 2 + blades fits the 16 blobs.

Same centre and direction as the transom blob, so it shares its continuity (fix 3a's analysis).

### Step 3. `Assets/FoilLab/Tests/EditMode/WakeSpectralSourcesTests.cs` (LF)

3a. In `TransomFoamIsScaledByDryButBubblesAreNot`, the count assert (line 127, the one right after the `BuildBlobs(hull, 1, ...)` call):

    before: Assert.AreEqual(1, count);
    after:  Assert.AreEqual(2, count, "the transom blob, then the hull's friction wake");

(blobs[0] is still the transom; the rest of the test is unchanged.) `FlownHullGivesNoSegmentsAndNoTransomBlob` and
`SlowHullLaysNoTransomBlob` still expect 0 (a flown hull has no stern, a slow hull is skipped before either blob).

3b. Add three tests at the end of the class:

```csharp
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
```

### Step 4. `Assets/FoilLab/Shaders/Include/FoilLabWakeLayers.hlsl` (LF; this file is the physical wake's own)

Add, after `bool FL_PhysicalWake() { return _FLPhysicalWake > 0.5; }` (line 26) and before `#endif`:

```hlsl
// ---- physical-wake look (Docs/WAKE_LOOK_FIX_PLAN.md). Used only behind FL_PhysicalWake(). ----
uniform float4 _FLWakeBoat;              // xy: the boat's web-frame xz (WakeWaveSimulator.StepSpectral); unset reads 0, never read then

#define FLWL_CREST_STEEP_LO    0.22   // crest steepness kH where the lit crest starts (breaking onset is 0.30, WakeWhiteWater.BreakOnset)
#define FLWL_CREST_STEEP_HI    0.40   // ... and where it is full (Stokes limit 0.44)
#define FLWL_WAKE_ALPHA2       0.06   // GGX alpha^2 of a fully agitated wake: rms slope ~0.17 a side (alpha^2 = 2 sigma^2), a little
                                      // above a 15 kt wind sea (Cox-Munk: sigma^2 ~0.021 a side)
#define FLWL_ROUGH_AGIT_LO     0.15   // agitation where the stirred water starts to roughen ...
#define FLWL_ROUGH_AGIT_HI     0.70   // ... and is fully rough (9 kt: full to ~5 m behind the stern, gone by ~26 m)
#define FLWL_PHYS_FOAM_GAIN    1.6    // field foam to cover: 1 - exp(-1.6 f): f 1 -> 0.80, 2 -> 0.96, 0.47 (transom, 9 kt) -> 0.53
#define FLWL_PHYS_AIR_GAIN     0.9    // field bubbles to cover: 1 - exp(-0.9 b): b 0.86 (hull wake, 9 kt) -> 0.54, 2 -> 0.83
#define FLWL_PHYS_ERO          0.5    // the lace's age erosion, halved: the field's foam already decays with FoamLife
#define FLWL_PHYS_CLUMP        0.5    // the lace's clumping into ~11 m patches, halved: it cut 0.4 m trails into pieces
#define FLWL_PHYS_AIR_KEEP     0.75   // bubble layer strength; the field's bubbles carry their own age (BubbleLife), so no youth gate
#define FLWL_FAR_START_M       20.0   // far-wake fade (look): starts this far from the boat ...
#define FLWL_FAR_END_M         55.0   // ... and is complete here, before the window's own round fade (from ~31 m abeam)
#define FLWL_FAR_WIND_KT       12.0   // full fade from this wind; none in calm water, where a wake really does persist
#define FLWL_FAR_PATCH_FREQ    0.08   // 1/m: ~12 m patches fixed in the water, the scale of the wind sea that modulates the crests
#define FLWL_FAR_PATCH_LO      0.25   // patch strength runs 0.25 .. 1.75 (mean 1)

// A crest is lit only as it nears breaking. For one wave of height H and wavenumber k the curvature at the crest is k^2 H, so
// its steepness kH (= -a/g, the solver's breaking measure) is sqrt(H x curvature). Arguments in metres and 1/m, scale applied.
float FL_PhysWakeCrest(float height, float curvature)
{
    return smoothstep(FLWL_CREST_STEEP_LO, FLWL_CREST_STEEP_HI, sqrt(max(height, 0.0) * max(curvature, 0.0)));
}

// Unresolved roughness of stirred water, as a GGX alpha^2 increment, from the field's agitation (0..1).
float FL_PhysWakeRough2(float agitation)
{
    return FLWL_WAKE_ALPHA2 * smoothstep(FLWL_ROUGH_AGIT_LO, FLWL_ROUGH_AGIT_HI, agitation);
}

// Far wake (look, not physics): the linear field keeps every wave and nothing in it lets the ambient sea scramble them. In a wind
// sea a small boat's wake lines sink into the sea's own slopes within a few lengths and their crests come and go along their
// length; in calm water they persist. distBack: m from the boat; windKt: uWindSpeed; n: 0..1 noise fixed in the water.
float FL_PhysFarFade(float distBack, float windKt, float n)
{
    float sea = saturate(windKt / FLWL_FAR_WIND_KT);
    float far = smoothstep(FLWL_FAR_START_M, FLWL_FAR_END_M, distBack);
    float patches = lerp(1.0, FLWL_FAR_PATCH_LO + 2.0 * (1.0 - FLWL_FAR_PATCH_LO) * n,
                         sea * smoothstep(0.25 * FLWL_FAR_START_M, FLWL_FAR_START_M, distBack));
    return patches * (1.0 - sea * far);
}
```

Also extend the header comment's `_FLPhysicalWake` paragraph with one line: "the look helpers at the end (FL_PhysWakeCrest,
FL_PhysWakeRough2, FL_PhysFarFade) apply only then."

### Step 5. `Assets/FoilLab/Runtime/Presentation/WakeWaveSimulator.cs` (LF)

5a. After line 139 `static readonly int IdPhysicalWake = Shader.PropertyToID("_FLPhysicalWake");` add:

    static readonly int IdWakeBoat = Shader.PropertyToID("_FLWakeBoat");

5b. In `StepSpectral`, after `Shader.SetGlobalFloat(IdPhysicalWake, 1f);` (line 440) add:

    Shader.SetGlobalVector(IdWakeBoat, new Vector4((float)d.BoatPosX, (float)d.BoatPosZ, 0f, 0f));   // the far-wake fade's origin

Why a new global: `uBoatPos` is a material property set by `EnvironmentView`, not a global, and `_FLBowData` drops flown hulls.
`BoatPosX/Z` is in the same web frame as `WakeCentreX/Z`, from which the window (and `_WakeGridParams`) is placed. Legacy never sets
or reads it.

### Step 6. `Assets/FoilLab/Shaders/Include/FoilLabWake.hlsl` (LF), inside `FL_WakeEvalDir`

6a. Line 87:

    before: float fieldC = 1.0 - exp(-max(fieldFoam, 0.0) * 0.55);
    after:  float fieldC = 1.0 - exp(-max(fieldFoam, 0.0) * (FL_PhysicalWake() ? FLWL_PHYS_FOAM_GAIN : 0.55));

6b. Line 89:

    before: float fieldBubbles = 1.0 - exp(-max(0.23 * fieldAir + 0.13 * kelvinAir, 0.0));
    after:  float fieldBubbles = 1.0 - exp(-max((FL_PhysicalWake() ? FLWL_PHYS_AIR_GAIN : 0.23) * fieldAir + 0.13 * kelvinAir, 0.0));

6c. Line 137:

    before: float cP = cE * lerp(1.0, smoothstep(0.16, 0.70, pn), smoothstep(0.03, 0.43, ageN));
    after:  float cP = cE * lerp(1.0, smoothstep(0.16, 0.70, pn), smoothstep(0.03, 0.43, ageN) * (FL_PhysicalWake() ? FLWL_PHYS_CLUMP : 1.0));

6d. Line 140:

    before: float ero = pow(smoothstep(0.02, 0.8, ageN), 0.7) * look.z;
    after:  float ero = pow(smoothstep(0.02, 0.8, ageN), 0.7) * look.z * (FL_PhysicalWake() ? FLWL_PHYS_ERO : 1.0);

6e. Line 190:

    before: o.air = airC * breakup * dilution * tailK;
    after:  o.air = FL_PhysicalWake() ? airC * breakup * FLWL_PHYS_AIR_KEEP : airC * breakup * dilution * tailK;

What it does: at 9 kt the rudder trail (foam 2, youth 1) reads 0.96 cover, so `dens` reaches ~0.8 and the solid `sheet` term
takes over right behind the blade (as in the photos); as it ages the lace still opens up, but over the field's own `FoamLife` rather
than twice. The hull lane's bubbles (no foam, youth 0) now show as a pale, broken-up lane (`breakup` keeps it patchy) that fades
with `BubbleLife`. `tailK` still frays the foam's end (lace to ~6 s with `YouthLife` 4 s).

### Step 7. `Assets/FoilLab/Shaders/Include/FoilLabKelvin.hlsl` (LF), inside `FL_Kelvin`

7a. After line 152 `float slickN = 0.0, slickSide = 1.0, slickOut = 1.0;` add:

    float frMax = 0.0;   // the fastest hull's length Froude number (physical wake: the slick fades out above 0.34)

7b. After line 168 `float fr = U / sqrt(9.81 * L);` add:

    frMax = max(frMax, fr);

7c. Between line 260 (`o.slick = ... ;`) and line 261 (`o.slope *= 1.0 - 0.7 * o.slick;`) add:

    if (FL_PhysicalWake()) o.slick *= 1.0 - smoothstep(0.34, 0.5, frMax);   // a sailing cat's stern waves cross and break there: no glassy triangle

Why Froude 0.34 to 0.5: the same band at which `FL_KelvinWhiteWater` hands a legacy wake over to white water; for the Hobie
(4.9 m) 4.6 to 6.7 kt. The slick is the slow displacement hull's feature; at 9 kt the solver has 0.45 g just behind the sterns
(`WAKE_OVERHAUL_PLAN` 4), over the 0.3 g breaking onset. The wedge chop and ridges (`chop`, the `rw` ridge slope) are then no
longer scaled down by the slick, which is what roughens the triangle between the sterns.

### Step 8. `Assets/FoilLab/Shaders/WaterRealistic.shader` (LF)

8a. Line 657, after `float wakeCrest = 0.0;` add:

    float wakeAgit = 0.0;   // physical wake: the field's agitation (A) here, 0..1

8b. Line 675, after `wakeYouth = wf.b;` add:

    wakeAgit = wf.a * wm;

8c. After line 678 (`float curvature = (4.0*h0 - hE - hW - hN - hS) / (texM*texM);`) add:

```hlsl
                    float farK = 1.0;   // physical wake: far-wake fade and patchiness in a wind sea (look: FL_PhysFarFade)
                    if (FL_PhysicalWake())
                        farK = FL_PhysFarFade(length(wakeWebXZ - _FLWakeBoat.xy), uWindSpeed,
                                              noised((wakeWebXZ - uWakeMaskDrift * uTime) * FLWL_FAR_PATCH_FREQ).x);
```

8d. Lines 679-681:

    before:
                    wakeCrest = smoothstep(0.004, 0.042, h0 * _WakeHeightScale)
                        * smoothstep(0.012, 0.19, curvature * _WakeHeightScale)
                        * wm * (1.0 - smoothstep(texM, 4.0*texM, footprint));
    after:
                    wakeCrest = (FL_PhysicalWake() ? FL_PhysWakeCrest(h0 * _WakeHeightScale, curvature * _WakeHeightScale)
                                                   : smoothstep(0.004, 0.042, h0 * _WakeHeightScale)
                                                     * smoothstep(0.012, 0.19, curvature * _WakeHeightScale))
                        * wm * (1.0 - smoothstep(texM, 4.0*texM, footprint)) * farK;

Expected: at 9 kt the crests 0 to 3 m behind the sterns (0.45 g) are fully lit, beside the hulls (0.32 g) about half, 10 to 40 m
back (0.19 g) not at all; at 16 kt the steep far wake (0.66 g) lights again until the far fade takes it. The discrete Laplacian
under-reads short waves (by 1 % at 2 m, 4 % at 1 m), which only errs toward fewer lit crests.

8e. Line 685:

    before: float fadeW = (_WakeHeightScale * wm * wideLOD * (FL_PhysicalWake() ? 1.0 : 1.65)) * (1.0 - smoothstep(6.0 * texM, 24.0 * texM, footprint));
    after:  float fadeW = (_WakeHeightScale * wm * wideLOD * (FL_PhysicalWake() ? farK : 1.65)) * (1.0 - smoothstep(6.0 * texM, 24.0 * texM, footprint));

(`fadeW` scales both `wg` and `wgR`, so the shading normal and the mirror warp fade together. Foam, the vertex displacement and the
physics read-back are not faded: foam has its own life, and a 2 to 5 cm displacement at 20+ m does not read.)

8f. After line 773 `kelvin = FL_Kelvin(wakeWebXZ, uWakeMaskDrift, uTime, footprint);` (before the `capSlope *=` line) add:

    if (FL_PhysicalWake()) kelvin.lane *= 1.0 - saturate(wakeAgit);   // stirred water is not calm: the lane calms only once the turbulence has decayed

(Physically sensible both ways: right behind the boat the turbulent lane is rough; once agitation has decayed the lane's damped
ripples return, as the long slicks behind ships do.)

8g. Before line 903 `float rough = clamp(sqrt(0.0022 + ...` add:

    float wakeRough2 = FL_PhysicalWake() ? FL_PhysWakeRough2(wakeAgit) : 0.0;   // stirred wake water: unresolved roughness (alpha^2)

8h. Line 909:

    before: rough = clamp(sqrt(rough * rough + varAlpha + aaVar + rFloor), 0.03, 0.65);   // Kaplanyan-style variance addition
    after:  rough = clamp(sqrt(rough * rough + varAlpha + aaVar + rFloor + wakeRough2), 0.03, 0.65);   // Kaplanyan-style variance addition

8i. Line 985:

    before: float a2 = max(0.000022, pow(rs,4.0) + varAlpha*varAlpha + 0.00085*windOpt + specAA + 2.0 * rFloor + pow(roughCP, 4.0));
    after:  float a2 = max(0.000022, pow(rs,4.0) + varAlpha*varAlpha + 0.00085*windOpt + specAA + 2.0 * rFloor + pow(roughCP, 4.0) + wakeRough2);

8j. Line 997:

    before: float un = _LeanUnres + rFloor + 0.5 * specAA + 5.4e-6;   // + sun disc (0.27°) and specular AA
    after:  float un = _LeanUnres + rFloor + 0.5 * specAA + 5.4e-6 + 0.5 * wakeRough2;   // + sun disc (0.27°), specular AA, stirred wake (sigma^2 = alpha^2 / 2)

Effect of 8g to 8j: where the field is agitated (the hull lanes, rudder trails and, after spreading, much of the water between and
behind the hulls) the probe reflection blurs and the sun glint spreads into a broad dull sheen, so the stern hump no longer mirrors
the low sun as a bright mound; looking away from the sun the stirred water reads paler and greyer. The existing `churn` normal
ripple (line 698, already driven by `wf.a`) now covers the wider agitated area too and supplies the resolved part close to the camera.

### Step 9. `Tools/OfflineCheck/harness_wake.hlsl` (LF)

Make the new helpers compile offline. Replace line 15-16:

    before:
    float keep = FL_WakeLayerKeep(3) + (FL_PhysicalWake() ? 1.0 : 0.0) + FL_KelvinWhiteWater();
    return float4(k.slope + f, k.height + k.lane + k.slick, w.foam + w.air + w.airDepth + w.foamTexture + w.youth + k.foam + k.air + keep);
    after:
    float keep = FL_WakeLayerKeep(3) + (FL_PhysicalWake() ? 1.0 : 0.0) + FL_KelvinWhiteWater();
    float phys = FL_PhysWakeCrest(0.05, 2.0) + FL_PhysWakeRough2(0.5) + FL_PhysFarFade(30.0, 15.0, 0.5) + _FLWakeBoat.x;
    return float4(k.slope + f, k.height + k.lane + k.slick, w.foam + w.air + w.airDepth + w.foamTexture + w.youth + k.foam + k.air + keep + phys);

### Step 10. `Docs/WAKE_OVERHAUL_PLAN.md` (LF): keep the design doc true

- Section 3.3: add a bullet after "Transoms": "**Hull friction wake.** Power `= 1/2 rho Cf S U^3` (ITTC-57, S from the wet stations'
  girth x spacing), band half-width the widest wet half-beam (at least 1.5 dx); no foam, bubbles and agitation times
  `HullWakeShare`." Change "Blades." half-width text to "not under 0.06 m or 1.5 dx".
- Section 5 table: `AgitationLife` 1.5 -> 3.0 s; add a row `HullWakeShare | 0.25 | how stirred and pale each hull's lane is`.
- Section 3.4: add one line: "Physical-mode look helpers and constants: `FoilLabWakeLayers.hlsl` (see `WAKE_LOOK_FIX_PLAN.md`)."

## 4. Checks (offline; all must pass before reporting)

From the HDRP root in PowerShell:

    powershell -File Tools\OfflineCheck\check-cs.ps1 -Project FoilLab.Runtime
    powershell -File Tools\OfflineCheck\check-cs.ps1 -Project FoilLab.Tests.EditMode
    powershell -File Tools\OfflineCheck\run-tests.ps1 -Tests "Assets\FoilLab\Tests\EditMode\WakeSpectralSourcesTests.cs,Assets\FoilLab\Runtime\Presentation\WakeSpectralSources.cs"
    powershell -File Tools\OfflineCheck\run-tests.ps1 -Tests Assets\FoilLab\Tests\EditMode\WakeSpectralReferenceTests.cs
    powershell -File Tools\OfflineCheck\check-hlsl.ps1 -File Tools\OfflineCheck\harness_wake.hlsl
    powershell -File Tools\OfflineCheck\check-hlsl.ps1 -File Assets\FoilLab\Resources\FoilLabWakeSpectral.compute
    powershell -File Tools\OfflineCheck\check-wakemath.ps1 -Quick

(The csproj files already list `WakeSpectralSources.cs`, `WakeSpectralField.cs` and the tests, so no `-ExtraFiles` is needed. The
compute and `check-wakemath` are untouched by this plan; run them to show that.) `WaterRealistic.shader` is ShaderLab and cannot be
compiled offline: re-read every edited line in it for balanced parentheses, declared names (`noised`, `uWakeMaskDrift`, `uTime`,
`uWindSpeed`, `_FLWakeBoat`, `FLWL_*` all come from earlier in the file or its includes) and scope (`farK` inside the
`FL_WaveWakeOn()` branch only; `wakeAgit`, `wakeRough2` at function scope before their uses).

What offline checks cannot show: any of the look. Everything in sections 2 and 3 marked look needs a capture.

## 5. Captures (Grant's call; editor needed)

Turn the wake on with `FoilLab/Wake/Physical wake` (or `FOILLAB_PHYSICAL_WAKE=1`); same low-sun view as the reported shots, full
resolution, every frame, real-speed motion, one view per run. Speed sweep 3 / 6 / 9 / 13 / 16 kt (`LookDevSailingCapture`), one
change per capture, against the slow, medium and high-speed photos. Isolate with `_WakeLayerDebug`: 1 field foam, 2 field bubbles,
6 Kelvin lane. What to look for and which constant moves it:

| Look | Expected after this plan | Tune |
|---|---|---|
| Crest rims | only the steep crests near the sterns pale, none 10 m+ back at 9 kt | `FLWL_CREST_STEEP_LO/HI` |
| Behind the sterns | rough grey sheen, no mirror mounds; pale patchy lane per hull | `FLWL_WAKE_ALPHA2`, `HullWakeShare`, `FLWL_PHYS_AIR_GAIN` |
| Rudder trails | solid white at the blade, continuous, widening to ~1.5 m and lace by ~15 m | `FLWL_PHYS_FOAM_GAIN`, `AgitationLife`, `FoamPerJoule` |
| Between the hulls | rough stirred water, trails meeting ~3 lengths back, little white | `AgitationLife`, `SpreadDiffusivity` |
| Far wake (15 kt wind) | lines patchy past ~10 m, gone by ~55 m, no straight end at the window | `FLWL_FAR_*` |
| Slow boat (3 kt) | unchanged Kelvin look: calm lane, slick between the hulls | (slick gate is Froude 0.34-0.5) |

## 6. Not now

- **Damping the solver for the ambient sea** (an eddy viscosity from the wind sea in `Advance`): no measured rate to ground it, and it
  would change the compute, the reference and the wake-math checks for what is a look question. Fix G does it in the shader, labelled
  as look.
- **Sampling the wake at the water's Lagrangian position** so its lines ride the swell's orbital displacement (the real scrambler).
  Promising, but it moves the wake relative to the hull by up to the sea's horizontal displacement; needs its own design.
- **Fading the wake's vertex displacement** with fix G: it lives in `FoilLabWaterPressure.hlsl` (other sessions' edits) and does not read.
- **More white between the hulls from crossing stern waves.** The field breaks only 0.06 m^2 at 9 kt (plan section 4), so the
  centreline makes little foam. A separate foam-per-joule for breaking crests would whiten it, but look at layer 1 in a capture first.
- **Retuning `FoamPerJoule`, `BubblesPerJoule`, `FoamLife`** or `heightScale` before the captures above.

## 7. Legacy exactness, edit by edit (`_FLPhysicalWake = 0`, `_WakeLayerDebug = 0`)

| Edit | Why it reduces exactly |
|---|---|
| 4 (new helpers, `_FLWakeBoat`) | only called behind `FL_PhysicalWake()` |
| 5 (`_FLWakeBoat` global) | set only in `StepSpectral` |
| 6a, 6b | ternary picks the literal 0.55 / 0.23 |
| 6c, 6d | `x * 1.0` |
| 6e | false side is the original expression verbatim |
| 7a, 7b | `frMax` read only in 7c |
| 7c | `if` not taken |
| 8a, 8b | `wakeAgit` read only behind `FL_PhysicalWake()` (8f, 8g) |
| 8c | `farK = 1.0` |
| 8d | false side is the original product; then `* 1.0` |
| 8e | ternary picks 1.65 |
| 8f | `if` not taken |
| 8g to 8j | `wakeRough2 = 0.0`; `x + 0.0` and `x + 0.5 * 0.0` |
| 2a, 2b, 2c, 1a, 1b, 1c | C# blob builder and white-water constants are used by the Spectral solver only (`AgitationLife` feeds `_Decay.w` in `WakeSpectralField` only) |
