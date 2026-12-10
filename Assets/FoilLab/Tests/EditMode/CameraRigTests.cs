// CameraRigTests.cs — EditMode tests for CameraModel per-boat profiles, station geometry (Helm, Low Water, Foil, Free),
// speed-based FOV scaling, HorizonLeveler critical damping, WaveSlamShake impulse/decay, and live FoilSim across all 16 classes.
using System;
using FoilLab;
using FoilLab.Sim;
using NUnit.Framework;

namespace FoilLab.Tests
{
    public class CameraRigTests
    {
        [Test]
        public void AllBoatClassesHaveValidCameraProfilesAndScaledOrbit()
        {
            Assert.GreaterOrEqual(BoatClasses.Ids.Length, 16, "Expected all 16 sailing classes");
            foreach (var id in BoatClasses.Ids)
            {
                var boat = BoatClasses.Create(id);
                var p = CameraModel.ProfileFor(boat);
                Assert.IsNotNull(p, id);
                Assert.AreEqual(id, p.ClassId, id);
                Assert.Greater(p.HullLength, 1.0, id);
                Assert.Greater(p.BeamOverall, 0.5, id);
                Assert.GreaterOrEqual(p.ChaseScale, 1.0, id);
                Assert.Greater(p.HelmEyeH, 0.4, id);
                Assert.That(p.HelmHFov, Is.InRange(75.0, 110.0), id);
                Assert.Greater(p.LowWaterClearance, p.LowWaterMinClearance, id);
                Assert.GreaterOrEqual(p.LowWaterMinClearance, 0.25, id);
                Assert.GreaterOrEqual(p.FoilCamRadius, 3.0, id);

                double orbitDist = Math.Sqrt(p.OrbitInitFwd * p.OrbitInitFwd + p.OrbitInitUp * p.OrbitInitUp + p.OrbitInitSide * p.OrbitInitSide);
                double chaseDist = Math.Sqrt((7.2 * p.ChaseScale) * (7.2 * p.ChaseScale) + (3.0 * p.ChaseScale) * (3.0 * p.ChaseScale));
                Assert.Greater(orbitDist, chaseDist * 1.4, $"{id}: Free view must start zoomed further out than Chase");
                Assert.Greater(p.OrbitInitSide, 9.5, $"{id}: Free view lateral standoff should be zoomed further out");
                Assert.Greater(p.MaxOrbitDist, orbitDist, id);
                Assert.Less(p.MinOrbitDist, orbitDist, id);
            }
        }

        [Test]
        public void HelmStationsReflectRealBoatErgonomicsHobieVsImocaVsAc()
        {
            var hobie = CameraModel.ProfileFor(BoatClasses.Create("hobie"));
            var imoca = CameraModel.ProfileFor(BoatClasses.Create("imoca"));
            var ac40 = CameraModel.ProfileFor(BoatClasses.Create("ac40"));
            var gitana = CameraModel.ProfileFor(BoatClasses.Create("gitana17"));

            Assert.AreEqual(CameraPoseMode.Sit, hobie.PoseMode);
            Assert.IsTrue(hobie.HasWire);
            Assert.AreEqual(CameraPoseMode.Stand, imoca.PoseMode);
            Assert.AreEqual(CameraPoseMode.Pod, ac40.PoseMode);
            Assert.AreEqual(CameraPoseMode.Stand, gitana.PoseMode);

            // IMOCA wheel is far aft behind coachroof with higher deck and slightly narrower sheltered FOV than open beach-cat Hobie
            Assert.Less(imoca.HelmX, -6.5);
            Assert.Greater(imoca.HelmDeckY, hobie.HelmDeckY);
            Assert.Greater(imoca.HelmEyeH, hobie.HelmEyeH);
            Assert.Less(imoca.HelmHFov, hobie.HelmHFov);

            // Larger foil & race boats get wider orbit envelope than Hobie
            Assert.Greater(ac40.ChaseScale, hobie.ChaseScale);
            Assert.Greater(gitana.ChaseScale, imoca.ChaseScale);
            Assert.Greater(gitana.MaxOrbitDist, ac40.MaxOrbitDist);
        }

        [Test]
        public void HobieHelmFollowsTrampHikeTrapezeAndTackCrossing()
        {
            var boat = BoatClasses.Create("hobie");
            var prof = CameraModel.ProfileFor(boat);

            var oTramp = new SimOutput { CrewMode = CrewMode.Tramp, CrewSide = 1, CrewLever = 0.9 };
            var oHike = new SimOutput { CrewMode = CrewMode.Hike, CrewSide = 1, CrewLever = 1.45 };
            var oTrap = new SimOutput { CrewMode = CrewMode.Trapeze, CrewSide = 1, CrewLever = 2.4 };

            var eTramp = CameraModel.ComputeHelmEye(prof, boat, oTramp, 1.0);
            var eHike = CameraModel.ComputeHelmEye(prof, boat, oHike, 1.0);
            var eTrap = CameraModel.ComputeHelmEye(prof, boat, oTrap, 1.0);

            Assert.Greater(eHike.EyeLocal.z, eTramp.EyeLocal.z, "Hiking moves skipper further outboard than tramp sitting");
            Assert.Greater(eTrap.EyeLocal.z, eHike.EyeLocal.z, "Trapeze wire moves skipper furthest outboard");
            Assert.Less(eTrap.EyeLocal.y, eTramp.EyeLocal.y, "Trapeze posture lowers eye height relative to sitting");

            // Port side mirrors Z cleanly and tack crossing (sideS == 0) crouches inboard
            var ePort = CameraModel.ComputeHelmEye(prof, boat, oTrap, -1.0);
            var eCross = CameraModel.ComputeHelmEye(prof, boat, oTrap, 0.0);
            Assert.AreEqual(-eTrap.EyeLocal.z, ePort.EyeLocal.z, 1e-9);
            Assert.AreEqual(0.0, eCross.EyeLocal.z, 1e-9);
        }

        [Test]
        public void LowWaterStaysJustAboveChopRegardlessOfDisplacementOrFoiling()
        {
            foreach (var id in new[] { "hobie", "ilca", "ac40", "imoca", "gitana17" })
            {
                var p = CameraModel.ProfileFor(BoatClasses.Create(id));
                double wSurf = 0.42, wFar = 0.55;

                CameraModel.ComputeLowWaterRel(p, 1.0, wSurf, wFar, ride: -0.08, out var dispCam, out var dispTgt);
                CameraModel.ComputeLowWaterRel(p, 1.0, wSurf, wFar, ride: 1.45, out var foilCam, out var foilTgt);
                CameraModel.ComputeLowWaterRel(p, 0.0, wSurf, wFar, ride: 0.40, out var midTackCam, out _);

                Assert.AreEqual(dispCam.y, foilCam.y, 1e-9, $"{id}: LowWater altitude must not float up with foil ride");
                Assert.AreEqual(dispTgt.y, foilTgt.y, 1e-9, $"{id}: LowWater target must stay locked to wave horizon");
                Assert.AreEqual(wSurf + p.LowWaterClearance, foilCam.y, 1e-9, id);
                Assert.GreaterOrEqual(foilCam.y, wSurf + p.LowWaterMinClearance, id);
                Assert.Greater(foilTgt.x - foilCam.x, 20.0, $"{id}: LowWater must look forward ahead of boat");
                Assert.Greater(midTackCam.x, p.HullLength * 0.55, $"{id}: LowWater mid-tack camera must clear bow tip");
            }
        }

        [Test]
        public void FoilViewPointsBackwardsAtBoatLeewardFoilAndScalesWithBoat()
        {
            var hobie = CameraModel.ProfileFor(BoatClasses.Create("hobie"));
            var ac75 = CameraModel.ProfileFor(BoatClasses.Create("ac75"));
            var gitana = CameraModel.ProfileFor(BoatClasses.Create("gitana17"));

            CameraModel.ComputeFoilRel(hobie, 1.0, 0.65, out var hCam, out var hTgt);
            CameraModel.ComputeFoilRel(ac75, 1.0, 1.10, out var aCam, out var aTgt);
            CameraModel.ComputeFoilRel(gitana, -1.0, 1.25, out var gCam, out var gTgt);

            Assert.Less(hTgt.x - hCam.x, -1.0, "Hobie foil cam must sit ahead of foil and look backwards");
            Assert.Less(aTgt.x - aCam.x, -1.5, "AC75 foil cam must sit ahead of foil and look backwards");
            Assert.Less(gTgt.x - gCam.x, -2.0, "Gitana foil cam must sit ahead of foil and look backwards");

            // Windward starboard (+1) -> camera & aim lie on leeward (-Z) side; windward port (-1) -> leeward (+Z)
            Assert.Less(hCam.z, 0.0);
            Assert.Less(aCam.z, 0.0);
            Assert.Greater(gCam.z, 0.0);

            Assert.Greater(ac75.FoilCamRadius, hobie.FoilCamRadius);
            Assert.Greater(gitana.FoilCamRadius, ac75.FoilCamRadius);

            foreach (var id in BoatClasses.Ids)
            {
                var boat = BoatClasses.Create(id);
                var p = CameraModel.ProfileFor(boat);
                double maxSegZ = id == "hobie" ? Foils.MOUNT_Z : 0.0;
                if (boat.Foil?.Main?.Segments != null)
                    foreach (var s in boat.Foil.Main.Segments)
                        maxSegZ = Math.Max(maxSegZ, Math.Max(Math.Abs(s.A.z), Math.Abs(s.B.z)));

                CameraModel.ComputeFoilRel(p, 1.0, 0.65, out var fcam, out var ftgt);
                Assert.Less(ftgt.x, fcam.x - 1.0, $"{id}: Foil view must point backwards at foil");
                Assert.Greater(Math.Abs(fcam.z), Math.Max(boat.Hull.BeamOverall * 0.5, maxSegZ) + 0.8,
                    $"{id}: Foil view lateral distance must clear hull beam and outboard foil tips");
            }
        }

        [Test]
        public void SpeedScalingIncreasesDynamicFovExceptOrbitAndIntro()
        {
            var ac40 = CameraModel.ProfileFor(BoatClasses.Create("ac40"));
            foreach (int preset in new[] { CameraModel.PresetFollow, CameraModel.PresetLowWater, CameraModel.PresetBow, CameraModel.PresetFpv })
            {
                double slow = CameraModel.ComputeTargetFov(preset, ac40, 4.0, 1.6);
                double fast = CameraModel.ComputeTargetFov(preset, ac40, 34.0, 1.6);
                Assert.Greater(fast, slow + 2.0, $"Preset {preset} should expand FOV dynamically at speed");
            }
            Assert.AreEqual(50.0, CameraModel.ComputeTargetFov(CameraModel.PresetOrbit, ac40, 35.0, 1.6), 1e-9);
            Assert.AreEqual(50.0, CameraModel.ComputeTargetFov(CameraModel.PresetIntro, ac40, 35.0, 1.6), 1e-9);

            double wideFpv = CameraModel.ComputeTargetFov(CameraModel.PresetFpv, ac40, 12.0, 2.0);
            double narrowFpv = CameraModel.ComputeTargetFov(CameraModel.PresetFpv, ac40, 12.0, 0.8);
            Assert.Greater(narrowFpv, wideFpv);
            Assert.That(narrowFpv, Is.InRange(46.0, 92.0));
        }

        [Test]
        public void HorizonLevelerDampsWithoutOvershootAndAppliesPerModeShare()
        {
            var prof = CameraModel.ProfileFor(BoatClasses.Create("hobie"));
            var hl = new HorizonLeveler();

            hl.Step(0.0, 0.0, 0.01);
            for (int i = 0; i < 60; i++)
            {
                hl.Step(0.45, 0.14, 1.0 / 60.0);
                Assert.LessOrEqual(hl.RollRad, 0.4501, "Critically damped horizon leveler must not overshoot");
                Assert.LessOrEqual(hl.PitchRad, 0.1401);
            }
            Assert.That(hl.RollRad, Is.EqualTo(0.45).Within(0.02));
            Assert.That(hl.EffectiveRollRad(CameraModel.PresetFpv, prof), Is.EqualTo(0.45 * prof.HelmRollShare).Within(0.02));
            Assert.That(hl.EffectiveRollRad(CameraModel.PresetFollow, prof), Is.EqualTo(0.45 * 0.08).Within(0.01));
            Assert.That(hl.EffectiveRollRad(CameraModel.PresetLowWater, prof), Is.EqualTo(0.45 * 0.10).Within(0.01));
            Assert.AreEqual(0.0, hl.EffectiveRollRad(CameraModel.PresetBow, prof), 1e-9);
            Assert.AreEqual(0.0, hl.EffectiveRollRad(CameraModel.PresetOrbit, prof), 1e-9);

            hl.Reset();
            Assert.AreEqual(0.0, hl.RollRad, 1e-9);
        }

        [Test]
        public void WaveSlamShakeSpikesOnHardSlamAndDecaysInCalmWater()
        {
            var shake = new WaveSlamShake();
            const double dt = 1.0 / 120.0;
            double t = 0.0;

            // Calm foiling flight -> zero trauma and near-zero shake
            for (int i = 0; i < 20; i++)
            {
                t += dt;
                shake.Step(new SimOutput { T = t, Ride = 0.65, U = 11.0, HullDepthMax = 0.0, Flight = 1.0 }, dt, t, CameraModel.PresetFollow, 1.0);
            }
            Assert.AreEqual(0.0, shake.Trauma, 1e-6);

            // Hard touchdown / slam into chop
            t += dt;
            shake.Step(new SimOutput { T = t, Ride = 0.25, U = 11.0, HullDepthMax = 0.16, Flight = 0.2 }, dt, t, CameraModel.PresetFollow, 1.0);
            t += dt;
            shake.Step(new SimOutput { T = t, Ride = 0.30, U = 10.5, HullDepthMax = 0.24, Flight = 0.05 }, dt, t, CameraModel.PresetFollow, 1.0);
            Assert.Greater(shake.Trauma, 0.20, "Touchdown wave slam must inject camera trauma");
            Assert.LessOrEqual(Math.Abs(shake.Offset.x), 0.07 + 1e-6);
            Assert.LessOrEqual(Math.Abs(shake.PitchDeg), 1.2 + 1e-6);

            double peakTrauma = shake.Trauma;
            for (int i = 0; i < 180; i++)
            {
                t += dt;
                shake.Step(new SimOutput { T = t, Ride = 0.65, U = 10.0, HullDepthMax = 0.0, Flight = 1.0 }, dt, t, CameraModel.PresetFollow, 1.0);
            }
            Assert.Less(shake.Trauma, peakTrauma * 0.05, "Trauma should decay quickly once flight stabilizes");

            // Disabled intensity / Orbit mode produces strictly zero shake
            shake.Step(new SimOutput { T = t + dt, Ride = 0.20, U = 12.0, HullDepthMax = 0.25, Flight = 0.0 }, dt, t + dt, CameraModel.PresetOrbit, 1.0);
            double orbitOffMag = Math.Sqrt(shake.Offset.x * shake.Offset.x + shake.Offset.y * shake.Offset.y + shake.Offset.z * shake.Offset.z);
            Assert.AreEqual(0.0, orbitOffMag, 1e-9);
            Assert.AreEqual(0.0, shake.PitchDeg, 1e-9);
        }

        [Test]
        public void LiveFoilSimAllClassesProduceFiniteCameraPosesInEveryMode()
        {
            var hl = new HorizonLeveler();
            var shake = new WaveSlamShake();

            foreach (var id in BoatClasses.Ids)
            {
                var sim = new FoilSim(id);
                var prof = CameraModel.ProfileFor(sim.Boat);
                hl.Reset();
                shake.Reset();
                SimOutput o = sim.Out;
                for (int i = 0; i < 15; i++)
                {
                    o = sim.Step(1.0 / FoilSim.Hz);
                    hl.Step(o.Roll, o.Pitch, 1.0 / FoilSim.Hz);
                    shake.Step(o, 1.0 / FoilSim.Hz, o.T, CameraModel.PresetLowWater, 1.0);
                }

                double s = o.CrewSide != 0 ? Math.Sign(o.CrewSide) : 1.0;
                var helm = CameraModel.ComputeHelmEye(prof, sim.Boat, o, s);
                CameraModel.ComputeLowWaterRel(prof, s, 0.15, 0.20, o.Ride, out var lwCam, out var lwTgt);
                CameraModel.ComputeFoilRel(prof, s, o.Ride, out var foilCam, out var foilTgt);
                double fovFpv = CameraModel.ComputeTargetFov(CameraModel.PresetFpv, prof, o.SpeedKt, 1.77);

                double sum = helm.EyeLocal.x + helm.EyeLocal.y + helm.EyeLocal.z
                    + lwCam.x + lwCam.y + lwCam.z + lwTgt.x + lwTgt.y + lwTgt.z
                    + foilCam.x + foilCam.y + foilCam.z + foilTgt.x + foilTgt.y + foilTgt.z
                    + fovFpv + hl.RollRad + shake.Offset.x;
                Assert.IsFalse(double.IsNaN(sum) || double.IsInfinity(sum), $"Non-finite camera pose for {id}");
            }
        }

        [Test]
        public void HelmMouseLookFollowsWithoutAutoReturnAndClampsImpossibleAngles()
        {
            double yaw = 0.0, pitch = 0.0;

            // Mouse look moves camera continuously along pointer delta
            CameraModel.AccumulateHelmLook(ref yaw, ref pitch, 40.0, 20.0, 0.45);
            Assert.AreEqual(18.0, yaw, 1e-6);
            Assert.AreEqual(-9.0, pitch, 1e-6);

            // Releasing / stopping mouse movement (zero delta) holds orientation without snapping back
            CameraModel.AccumulateHelmLook(ref yaw, ref pitch, 0.0, 0.0, 0.45);
            CameraModel.AccumulateHelmLook(ref yaw, ref pitch, 0.0, 0.0, 0.45);
            Assert.AreEqual(18.0, yaw, 1e-6);
            Assert.AreEqual(-9.0, pitch, 1e-6);

            // Huge deltas cannot twist the head backwards or flip vertically
            CameraModel.AccumulateHelmLook(ref yaw, ref pitch, 5000.0, 5000.0, 0.45);
            Assert.AreEqual(CameraModel.HelmMaxYawDeg, yaw, 1e-6);
            Assert.AreEqual(CameraModel.HelmMinPitchDeg, pitch, 1e-6);

            CameraModel.AccumulateHelmLook(ref yaw, ref pitch, -5000.0, -5000.0, 0.45);
            Assert.AreEqual(-CameraModel.HelmMaxYawDeg, yaw, 1e-6);
            Assert.AreEqual(CameraModel.HelmMaxPitchDeg, pitch, 1e-6);

            // Non-finite deltas or sensitivity must never produce NaN/Infinity
            yaw = 12.0; pitch = -5.0;
            CameraModel.AccumulateHelmLook(ref yaw, ref pitch, double.NaN, double.PositiveInfinity, 0.45);
            Assert.IsTrue(!double.IsNaN(yaw) && !double.IsInfinity(yaw));
            Assert.IsTrue(!double.IsNaN(pitch) && !double.IsInfinity(pitch));
            Assert.AreEqual(12.0, yaw, 1e-6);
            Assert.AreEqual(-5.0, pitch, 1e-6);
        }

#if UNITY_5_3_OR_NEWER
        [Test]
        public void CameraRigPresetEnumValuesAndCycleOrderMatchSceneSerialization()
        {
            Assert.AreEqual(0, (int)CameraRig.Preset.Follow);
            Assert.AreEqual(1, (int)CameraRig.Preset.Bow);
            Assert.AreEqual(2, (int)CameraRig.Preset.Fpv);
            Assert.AreEqual(3, (int)CameraRig.Preset.Orbit);
            Assert.AreEqual(4, (int)CameraRig.Preset.Intro);
            Assert.AreEqual(5, (int)CameraRig.Preset.LowWater);

            CollectionAssert.AreEqual(
                new[] { CameraRig.Preset.Follow, CameraRig.Preset.Fpv, CameraRig.Preset.LowWater, CameraRig.Preset.Bow, CameraRig.Preset.Orbit },
                CameraRig.CycleOrder);
            Assert.AreEqual("Chase", CameraRig.Label(CameraRig.Preset.Follow));
            Assert.AreEqual("Helm", CameraRig.Label(CameraRig.Preset.Fpv));
            Assert.AreEqual("Low Water", CameraRig.Label(CameraRig.Preset.LowWater));
            Assert.AreEqual("Foil", CameraRig.Label(CameraRig.Preset.Bow));
            Assert.AreEqual("Free", CameraRig.Label(CameraRig.Preset.Orbit));
        }
#endif
    }
}
