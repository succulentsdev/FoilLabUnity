#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using FoilLab.SailingAudio;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace FoilLab.Tests
{
    public class SailingAudioTests : IBoatAudioTelemetry
    {
        BoatAudioData data;
        public bool TryGetAudioData(out BoatAudioData sample) { sample = data; return true; }

        [UnityTest]
        public IEnumerator SailingMixFollowsContactWindAndManeuvers()
        {
            bool inGame = FoilLabLaunch.InGame;
            float scale = Time.timeScale;
            var host = new GameObject("Audio test");
            host.SetActive(false);
            try
            {
                Time.timeScale = 1;
                FoilLabLaunch.InGame = true;
                var profile = AssetDatabase.LoadAssetAtPath<SailingAudioProfile>("Assets/FoilLab/Audio/Sailing/SailingAudioProfile.asset");
                var controller = host.AddComponent<SailingAudioController>();
                typeof(SailingAudioController).GetField("profile", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(controller, profile);
                controller.SetTelemetry(this);
                data = new BoatAudioData { ApparentWindSpeed = 4, BoomAngle = 22, SmallCat = true };
                host.SetActive(true);
                AudioSource Loop(LoopLayer layer) => host.transform.Find("Loop_" + layer.name).GetComponent<AudioSource>();
                bool Has(string name) => System.Array.Exists(host.GetComponentsInChildren<AudioSource>(),
                    s => !s.loop && s.clip != null && s.clip.name == name);

                yield return new WaitForSecondsRealtime(1);
                var wake = Loop(profile.hullCruise);
                Assert.Greater(Loop(profile.hullIdle).volume, .03f);
                Assert.Zero(Loop(profile.windLow).volume);
                Assert.Less(wake.volume, .001f);
                float idlePitch = wake.pitch;
                data.ForwardSpeed = 7f * .514444f;
                data.ApparentWindSpeed = 14;
                yield return new WaitForSecondsRealtime(1);
                Assert.Less(wake.volume, .001f);
                Assert.Greater(Loop(profile.hullIdle).volume, 5f * (Loop(profile.windLow).volume + Loop(profile.windMid).volume));
                data.ForwardSpeed = 6;
                data.ApparentWindSpeed = 10;
                yield return new WaitForSecondsRealtime(1);
                Assert.Greater(wake.volume, .1f);
                Assert.Greater(wake.pitch, idlePitch);
                Assert.Less(Loop(profile.hullIdle).volume, .02f);
                data.Maneuver = 2;
                data.BoomAngle = -30;
                data.GybeSlam = true;
                yield return null;
                Assert.IsTrue(Has("Boom"));
                yield return new WaitForSecondsRealtime(.25f);
                Assert.Greater(Loop(profile.sheetPulleyLoop).volume, .01f);
                Assert.IsTrue(Has(profile.sailSnap.clips[0].name));
                data.Slam = .9f;
                yield return null;
                Assert.IsFalse(Has("Bow"));
                data.Airborne = 1;
                yield return new WaitForSecondsRealtime(1.3f);
                Assert.Less(wake.volume, .01f);
                Assert.Zero(Loop(profile.windMid).volume);
                Assert.Zero(Loop(profile.windHigh).volume);
                data.Airborne = 0;
                yield return new WaitForSecondsRealtime(1);
                Assert.Greater(wake.volume, .1f);
                Time.timeScale = 0;
                yield return new WaitForSecondsRealtime(.45f);
                Assert.Zero(wake.volume);
            }
            finally
            {
                Time.timeScale = scale;
                FoilLabLaunch.InGame = inGame;
                Object.Destroy(host);
            }
        }
    }
}
#endif
