// VenuePropPreview.cs — a contact sheet of every VenuePropLibrary prop rendered through HDRP in a throwaway scene: a fixed-exposure
// noon sun over a gradient sky, each prefab at its real size on a grey ground plane at y 0 (trees, rocks) or a blue water plane at
// y 0 (boats, so the waterline and freeboard show), seen at three-quarters from the starboard bow. For checking materials (pink),
// pivots, scale and orientation after an import.
// Batch: -executeMethod FoilLab.VenuePropPreview.RenderBatch with FOILLAB_PREVIEW_OUT=<png path>.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    public static class VenuePropPreview
    {
        const int W = 480, H = 360, Cols = 5;

        [MenuItem("FoilLab/Venue Props/Render preview sheet")]
        public static void RenderMenu() => Render(Path.Combine(Application.dataPath, "../Temp/VenuePropPreview.png"));

        public static void RenderBatch()
        {
            int code = 0;
            try
            {
                var outPath = Environment.GetEnvironmentVariable("FOILLAB_PREVIEW_OUT");
                Render(string.IsNullOrEmpty(outPath) ? Path.Combine(Application.dataPath, "../Temp/VenuePropPreview.png") : outPath);
            }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorTools.CaptureExit.Done("VenuePropPreview", code);
        }

        public static void Render(string outPath)
        {
            var lib = AssetDatabase.LoadAssetAtPath<VenuePropLibrary>("Assets/FoilLab/Resources/VenuePropLibrary.asset");
            if (lib == null) throw new Exception("no VenuePropLibrary: import first");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = new GameObject("Sun"); var light = sun.AddComponent<Light>(); sun.AddComponent<HDAdditionalLightData>();
            light.type = LightType.Directional; light.lightUnit = LightUnit.Lux; light.intensity = 100000f; light.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var exposure = profile.Add<Exposure>(true); exposure.mode.Override(ExposureMode.Fixed); exposure.fixedExposure.Override(14.5f);
            var env = profile.Add<VisualEnvironment>(true); env.skyType.Override((int)SkyType.Gradient);
            var sky = profile.Add<GradientSky>(true);
            sky.top.Override(new Color(0.25f, 0.45f, 0.9f)); sky.middle.Override(new Color(0.6f, 0.7f, 0.85f)); sky.bottom.Override(new Color(0.4f, 0.4f, 0.4f));
            var vol = new GameObject("Volume").AddComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = profile;

            var camGo = new GameObject("Camera"); var cam = camGo.AddComponent<Camera>(); var hdCam = camGo.AddComponent<HDAdditionalCameraData>();
            hdCam.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color; hdCam.backgroundColorHDR = new Color(0.45f, 0.6f, 0.8f) * 2f;
            cam.fieldOfView = 30f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 5000f;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            cam.targetTexture = rt;

            var groundMat = new Material(Shader.Find("HDRP/Lit")); groundMat.SetColor("_BaseColor", new Color(0.35f, 0.33f, 0.3f)); groundMat.SetFloat("_Smoothness", 0.1f); HDMaterial.ValidateMaterial(groundMat);
            var waterMat = new Material(Shader.Find("HDRP/Lit")); waterMat.SetColor("_BaseColor", new Color(0.05f, 0.18f, 0.32f)); waterMat.SetFloat("_Smoothness", 0.6f); HDMaterial.ValidateMaterial(waterMat);
            var plane = GameObject.CreatePrimitive(PrimitiveType.Plane); UnityEngine.Object.DestroyImmediate(plane.GetComponent<Collider>());

            var props = lib.Props.Where(p => p.Prefab != null).ToArray();
            int rows = (props.Length + Cols - 1) / Cols;
            var sheet = new Texture2D(W * Cols, H * rows, TextureFormat.RGBA32, false);
            var read = new Texture2D(W, H, TextureFormat.RGBA32, false);
            for (int i = 0; i < props.Length; i++)
            {
                var p = props[i];
                var go = (GameObject)PrefabUtility.InstantiatePrefab(p.Prefab);
                // every LOD drawn by its own renderer: show only LOD 0
                var lg = go.GetComponent<LODGroup>(); if (lg != null) { var lods = lg.GetLODs(); for (int l = 1; l < lods.Length; l++) foreach (var r in lods[l].renderers) r.enabled = false; lg.enabled = false; }
                var rends = go.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
                var b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds);
                bool boat = p.Kind == VenuePropKind.MooredBoat || p.Kind == VenuePropKind.Ship;
                plane.GetComponent<Renderer>().sharedMaterial = boat ? waterMat : groundMat;
                float span = Mathf.Max(b.size.x, b.size.z) * 3f + 4f; plane.transform.localScale = new Vector3(span / 10f, 1f, span / 10f); plane.transform.position = Vector3.zero;
                float radius = b.extents.magnitude;
                var dir = Quaternion.Euler(boat ? 14f : 8f, boat ? -140f : -150f, 0f) * Vector3.forward;   // from forward of the starboard beam (bow +z, starboard +x)
                cam.transform.position = b.center - dir * (radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f);
                cam.transform.rotation = Quaternion.LookRotation(dir);
                for (int f = 0; f < 4; f++) cam.Render();   // a few frames so HDRP's history-based effects settle
                RenderTexture.active = rt; read.ReadPixels(new Rect(0, 0, W, H), 0, 0); read.Apply(); RenderTexture.active = null;
                int cx = (i % Cols) * W, cy = (rows - 1 - i / Cols) * H;
                sheet.SetPixels(cx, cy, W, H, read.GetPixels());
                UnityEngine.Object.DestroyImmediate(go);
                Debug.Log($"VenuePropPreview: {p.Id} bounds {b.size} at {b.center}");
            }
            sheet.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
            File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            File.WriteAllText(Path.ChangeExtension(outPath, ".txt"), string.Join("\n", props.Select((p, i) => $"{i / Cols},{i % Cols}: {p.Id}")));
            Debug.Log($"VenuePropPreview: {props.Length} props -> {outPath}");
        }
    }
}
