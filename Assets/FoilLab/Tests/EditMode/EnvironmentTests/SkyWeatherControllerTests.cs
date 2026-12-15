// SkyWeatherControllerTests.cs — edit-mode checks of the HDRP side of the sky (needs the Unity editor; not run by the
// pure C# harness). The controller builds its volume and bakes on the first frames; after that a frame must allocate
// nothing, and Release must hand the scene back (shader globals off, physical override cleared).
using System;
using FoilLab.Sim.Weather;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FoilLab.Tests
{
    public class SkyWeatherControllerTests
    {
        GameObject _root, _camGo;

        [SetUp]
        public void SetUp()
        {
            _camGo = new GameObject("Test Camera") { tag = "MainCamera" };
            _camGo.AddComponent<Camera>();
            _root = new GameObject("Test Sky");
        }

        [TearDown]
        public void TearDown()
        {
            if (_root != null) { var c = _root.GetComponent<SkyWeatherController>(); if (c != null) c.Release(); Object.DestroyImmediate(_root); }
            if (_camGo != null) Object.DestroyImmediate(_camGo);
        }

        static WeatherSim MakeSim(WeatherKind kind)
        {
            var w = new WeatherSim();
            w.Configure(VenueClimate.Bay, 37.86, -122.345, 0.2, 0);
            w.SetKind(kind);
            w.Clock.Set(2026, 196, 14.0, -7);
            w.Clock.TimeScale = 60;
            return w;
        }

        [TestCase(SkyQualityTier.HighPC, CloudSource.HdrpPresets)]
        [TestCase(SkyQualityTier.MidPCSteamDeck, CloudSource.HdrpPresets)]
        [TestCase(SkyQualityTier.HighPC, CloudSource.WeatherSimMap)]
        [TestCase(SkyQualityTier.MidPCSteamDeck, CloudSource.WeatherSimMap)]
        public void FrameAllocatesNothingOnceBuilt(SkyQualityTier tier, CloudSource source)
        {
            var w = MakeSim(WeatherKind.Squall);
            var c = _root.AddComponent<SkyWeatherController>(); c.useHdriSky = false;
            c.WeatherOverride = w; c.quality = tier; c.physical = true; c.cloudShadows = true; c.cloudSource = source;
            // warm up: build the volume and bakes, and finish at least one full cloud-map, shadow and sky-layer bake
            for (int i = 0; i < 400; i++) { w.Tick(1 / 60.0, 12, 250); c.Step(); }
            Assert.IsTrue(c.PhysicalApplied, "physical sky should be engaged");

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) { w.Tick(1 / 60.0, 12, 250); c.Step(); }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, allocated, "bytes allocated by 300 sky frames");
        }

        [Test]
        public void ReleaseHandsTheSceneBack()
        {
            var w = MakeSim(WeatherKind.FairCumulus);
            var c = _root.AddComponent<SkyWeatherController>(); c.useHdriSky = false;
            c.WeatherOverride = w; c.quality = SkyQualityTier.MidPCSteamDeck;
            for (int i = 0; i < 10; i++) { w.Tick(1 / 60.0, 10, 0); c.Step(); }
            Assert.IsTrue(c.PhysicalApplied);
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_FlPhysical"));
            Assert.IsTrue(EnvironmentView.ExternalSky);
            c.Release();
            Assert.IsFalse(c.PhysicalApplied);
            Assert.AreEqual(0f, Shader.GetGlobalFloat("_FlPhysical"));
            Assert.IsFalse(EnvironmentView.ExternalSky);
            Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector("_FlCloudShadowParams"));
        }

        [Test]
        public void TurningPhysicalOffRestores()
        {
            var w = MakeSim(WeatherKind.Clear);
            var c = _root.AddComponent<SkyWeatherController>(); c.useHdriSky = false;
            c.WeatherOverride = w; c.quality = SkyQualityTier.MidPCSteamDeck;
            c.Step();
            Assert.IsTrue(c.PhysicalApplied);
            c.physical = false; c.Step();
            Assert.IsFalse(c.PhysicalApplied);
            Assert.AreEqual(0f, Shader.GetGlobalFloat("_FlPhysical"));
        }

        [Test]
        public void VolumetricCloudsAndLightingAreTheDefault()
        {
            var c = _root.AddComponent<SkyWeatherController>();
            Assert.IsTrue(c.enableVolumetricClouds, "volumetric clouds on by default");
            Assert.IsTrue(c.volumetricLighting, "volumetric light shafts on by default");
            Assert.IsFalse(c.useHdriSky, "the HDRI skies are one F2 press away, not the default");
            Assert.AreEqual(CloudSource.HdrpPresets, c.cloudSource);
        }

        [TestCase(WeatherKind.Clear, "Sparse")]
        [TestCase(WeatherKind.Overcast, "Overcast")]
        [TestCase(WeatherKind.MarineFog, "Overcast")]
        [TestCase(WeatherKind.Squall, "Stormy")]
        public void WeatherPicksTheHdrpCloudPreset(WeatherKind kind, string expected)
        {
            var w = MakeSim(kind);
            for (int i = 0; i < 600; i++) w.Tick(1 / 30.0, 12, 250);   // let the blend reach the fixed weather
            Assert.AreEqual(expected, SkyWeatherController.PresetNameFor(w));
        }
    }
}
