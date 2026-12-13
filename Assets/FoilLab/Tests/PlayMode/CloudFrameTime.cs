using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
namespace FoilLab.Tests
{
    // Volumetric clouds off vs on: average CPU / GPU frame time and one chase + one sunward shot each. Output: Logs/cloudtime.txt, Logs/shots/vc-*.png
    public class CloudFrameTime
    {
        static void Shot(Camera cam, string path)
        {
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGBHalf);
            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(1280, 720, TextureFormat.RGBAFloat, false); t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); t.Apply();
            RenderTexture.active = prev;
            var px = t.GetPixels();
            for (int i = 0; i < px.Length; i++) px[i] = new Color(Mathf.LinearToGammaSpace(Mathf.Clamp01(px[i].r)), Mathf.LinearToGammaSpace(Mathf.Clamp01(px[i].g)), Mathf.LinearToGammaSpace(Mathf.Clamp01(px[i].b)));
            var l = new Texture2D(1280, 720, TextureFormat.RGB24, false); l.SetPixels(px); l.Apply();
            File.WriteAllBytes(path, l.EncodeToPNG()); rt.Release();
        }

        [UnityTest]
        public IEnumerator OffVsOn()
        {
            LogAssert.ignoreFailingMessages = true;
            Directory.CreateDirectory("Logs/shots");
            FoilLabLaunch.InGame = true;   // the scene boots to the menu otherwise, and the sky / weather driver is never built
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;   // wall frame time then tracks the GPU
            yield return SceneManager.LoadSceneAsync("FoilLab");
            for (int i = 0; i < 240; i++) yield return null;
            var cam = Camera.main;
            var rig = Object.FindFirstObjectByType<CameraRig>(); if (rig != null) rig.enabled = false;
            var runner = Object.FindFirstObjectByType<SimRunner>();
            var sky = Object.FindFirstObjectByType<SkyWeatherController>();
            var sb = new System.Text.StringBuilder();
            var hd = cam.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            var asset = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.HighDefinition.HDRenderPipelineAsset;
            sb.AppendLine("sky controller: " + (sky != null) + ", gpu timing supported: " + FrameTimingManager.IsFeatureEnabled());
            sb.AppendLine("HDRP asset: " + (asset != null ? asset.name : "null") + ", supportVolumetricClouds: " + (asset != null && asset.currentPlatformRenderPipelineSettings.supportVolumetricClouds));
            sb.AppendLine("camera HD data: " + (hd != null) + ", custom frame settings: " + (hd != null && hd.customRenderingSettings));
            var weather = sky != null ? sky.Weather : null;
            // (label, kind, coverage override, density override)
            var scenarios = new[] { ("default", FoilLab.Sim.Weather.WeatherKind.Auto, -1.0, -1.0), ("cumulus", FoilLab.Sim.Weather.WeatherKind.FairCumulus, 0.55, 0.85) };
            foreach (var (label, kind, cov, den) in scenarios)
            foreach (bool on in new[] { false, true })
            {
                if (weather != null) { weather.SetKind(kind); weather.CoverageOverride = cov; weather.DensityOverride = den; weather.Clock.Paused = true; }
                if (sky != null) sky.enableVolumetricClouds = on;
                for (int i = 0; i < 900; i++) yield return null;   // bakes (about 3 s) and temporal history settle
                var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                var vc = (UnityEngine.Rendering.HighDefinition.VolumetricClouds)typeof(SkyWeatherController).GetField("_vc", bf).GetValue(sky);
                var cl = (UnityEngine.Rendering.HighDefinition.CloudLayer)typeof(SkyWeatherController).GetField("_cl", bf).GetValue(sky);
                bool haveMap = (bool)typeof(SkyWeatherController).GetField("_haveMap", bf).GetValue(sky);
                sb.AppendLine($"[{label} vc={(on ? "on" : "off")}] controller._vc.enable: {vc.enable.value} (overridden {vc.enable.overrideState}, active {vc.active}), haveMap {haveMap}, cloudMap set {vc.cloudMap.value != null}, density {vc.densityMultiplier.value:F2}, CloudLayer opacity {cl.opacity.value:F2}, cumulus cover {(weather != null ? weather.Clouds.Cumulus.Coverage : -1):F2}");
                runner.GetInterpolatedPose(out var p, out var q);
                var fwd = q * Vector3.forward; fwd.y = 0; fwd.Normalize();
                var up = Vector3.up * 2f;
                var views = new[] { ("skyup", p + up, p + up + fwd * 900f + Vector3.up * 420f), ("skyback", p + up, p + up - fwd * 900f + Vector3.up * 420f) };
                foreach (var (name, pos, look) in views)
                {
                    for (int f = 0; f < 4; f++) { cam.transform.position = pos; cam.transform.LookAt(look); yield return null; }
                    Shot(cam, $"Logs/shots/vc-{label}-{(on ? "on" : "off")}-{name}.png");
                }
                cam.transform.position = views[0].Item2; cam.transform.LookAt(views[0].Item3);
                double cpu = 0, gpu = 0, wall = 0; int n = 0; var ft = new FrameTiming[1];
                for (int i = 0; i < 300; i++)
                {
                    FrameTimingManager.CaptureFrameTimings(); yield return null; wall += Time.unscaledDeltaTime * 1000.0;
                    if (FrameTimingManager.GetLatestTimings(1, ft) > 0) { cpu += ft[0].cpuFrameTime; gpu += ft[0].gpuFrameTime; n++; }
                }
                sb.AppendLine($"[{label} vc={(on ? "on" : "off")}] wall {wall / 300:F2} ms, cpu {cpu / System.Math.Max(1, n):F2} ms, gpu {gpu / System.Math.Max(1, n):F2} ms");
            }
            File.WriteAllText("Logs/cloudtime.txt", sb.ToString());
        }
    }
}
