// HdrpRenderSmokeTests.cs — the HDRP port renders: load the main scene, let it run, render the main camera into a texture
// and write it to Logs/hdrp-smoke-*.png for a look. Fails on any error, exception or shader error logged while it runs,
// or on a frame that came out (nearly) black. Needs a graphics device: run without -nographics.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FoilLab.Tests
{
    public class HdrpRenderSmokeTests
    {
        readonly List<string> _errors = new List<string>();
        void OnLog(string msg, string stack, LogType t)
        {
            if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) _errors.Add(t + ": " + msg);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator MainScene_RendersWithoutErrors()
        {
            LogAssert.ignoreFailingMessages = true;
            Application.logMessageReceived += OnLog;
            try
            {
                Assert.That(GraphicsSettings.currentRenderPipeline, Is.Not.Null, "no render pipeline asset");
                Assert.That(GraphicsSettings.currentRenderPipeline.GetType().Name, Is.EqualTo("HDRenderPipelineAsset"));
                yield return SceneManager.LoadSceneAsync("FoilLab");
                for (int i = 0; i < 240; i++) yield return null;
                var cam = Camera.main;
                Assert.That(cam, Is.Not.Null, "no main camera");
                var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGBHalf);
                var req = new RenderPipeline.StandardRequest { destination = rt };
                Assert.That(RenderPipeline.SupportsRenderRequest(cam, req), "HDRP refuses a render request for the main camera");
                RenderPipeline.SubmitRenderRequest(cam, req);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBAFloat, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                double sum = 0; var px = tex.GetPixels();
                foreach (var c in px) sum += c.r + c.g + c.b;
                double mean = sum / (3.0 * px.Length);
                var ldr = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                for (int i = 0; i < px.Length; i++) px[i] = new Color(Mathf.LinearToGammaSpace(Mathf.Clamp01(px[i].r)), Mathf.LinearToGammaSpace(Mathf.Clamp01(px[i].g)), Mathf.LinearToGammaSpace(Mathf.Clamp01(px[i].b)));
                ldr.SetPixels(px); ldr.Apply();
                Directory.CreateDirectory("Logs");
                File.WriteAllBytes("Logs/hdrp-smoke-main.png", ldr.EncodeToPNG());
                Object.Destroy(tex); Object.Destroy(ldr); rt.Release();
                Debug.Log($"[FoilLab] HDRP smoke frame mean linear {mean:F4}");
                Assert.That(mean, Is.GreaterThan(0.01), "frame is (nearly) black");
            }
            finally { Application.logMessageReceived -= OnLog; }
            Assert.That(_errors, Is.Empty, string.Join("\n", _errors));
        }
    }
}
