using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
namespace FoilLab.Tests
{
    public class WaterShotList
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
        public IEnumerator Shots()
        {
            LogAssert.ignoreFailingMessages = true;
            Directory.CreateDirectory("Logs/shots");
            yield return SceneManager.LoadSceneAsync("FoilLab");
            for (int i = 0; i < 240; i++) yield return null;
            var cam = Camera.main;
            var rig = Object.FindFirstObjectByType<CameraRig>(); if (rig != null) rig.enabled = false;
            var runner = Object.FindFirstObjectByType<SimRunner>();
            var env = Object.FindFirstObjectByType<EnvironmentView>();
            var fw = Object.FindFirstObjectByType<FirewatchView>();
            Light sun = RenderSettings.sun;
            if (sun == null) foreach (var lt in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (lt.type == LightType.Directional) { sun = lt; break; }
            var lights = new[] { "morning", "golden", "overcast", "night" };
            var angles = new[] { "chase", "low", "aerial", "sunward" };
            foreach (var lname in lights)
            {
                if (env != null) env.Day = lname != "night";
                if (fw != null && lname != "night") fw.SetSky(lname);
                for (int i = 0; i < 90; i++) yield return null;
                foreach (var a in angles)
                {
                    runner.GetInterpolatedPose(out var p, out var q);
                    var fwd = q * Vector3.forward; fwd.y = 0; fwd.Normalize();
                    var right = Vector3.Cross(Vector3.up, fwd);
                    var sf = sun != null ? sun.transform.forward : Vector3.forward; sf.y = 0; sf.Normalize();
                    Vector3 pos, look = p + Vector3.up * 1.2f;
                    switch (a)
                    {
                        case "chase": pos = p - fwd * 12f + Vector3.up * 3f; break;
                        case "low": pos = p + right * 9f - fwd * 3f + Vector3.up * 0.6f; break;
                        case "aerial": pos = p - fwd * 18f + right * 10f + Vector3.up * 20f; look = p; break;
                        default: pos = p + sf * 14f + Vector3.up * 2.5f; break;   // looking toward the sun across the water
                    }
                    for (int f = 0; f < 4; f++) { cam.transform.position = pos; cam.transform.LookAt(look); yield return null; }
                    Shot(cam, $"Logs/shots/{lname}-{a}.png");
                }
            }
        }
    }
}
