// FoilLabHdrpSetup.cs — one-shot URP -> HDRP project conversion (FoilLab > HDRP > Set Up Pipeline, or batchmode
// -executeMethod FoilLab.FoilLabHdrpSetup.RunBatch). Idempotent:
//   1. Assets/Settings/FoilLabHDRP.asset (forward-only lit, custom passes on) as the default and every quality level's pipeline.
//   2. Resources/FoilLabHDRPVolume.asset: the legacy look the FoilLab shaders expect. They light and tone-map themselves (three.js
//      parity), so HDRP's exposure is fixed at EV 0 and its tonemapper is off; HDRP's sky and fog are off (the scene draws its
//      own); Bloom stays, driven by FirewatchView / FoilLabGraphicsPanel as URP's was. The physical sky (SkyWeatherController)
//      overrides it at runtime with a priority-100 volume (PB sky, volumetric clouds, fog, Fixed EV100, ACES), so the
//      pipeline asset supports volumetrics and volumetric clouds.
//   3. The scenes: every Volume gets a copy of that profile, every Camera an HDAdditionalCameraData, every Light an
//      HDAdditionalLightData.
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    public static class FoilLabHdrpSetup
    {
        public const string AssetPath = "Assets/Settings/FoilLabHDRP.asset";
        public const string ProfilePath = "Assets/FoilLab/Resources/FoilLabHDRPVolume.asset";

        [MenuItem("FoilLab/HDRP/Set Up Pipeline")]
        public static void Run()
        {
            var asset = EnsurePipelineAsset();
            GraphicsSettings.defaultRenderPipeline = asset;
            int cur = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = null; }
            QualitySettings.SetQualityLevel(cur, false);
            var profile = EnsureProfile();
            foreach (var guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/FoilLab/Scenes" }))
                ConvertScene(AssetDatabase.GUIDToAssetPath(guid), profile);
            AssetDatabase.SaveAssets();
            Debug.Log("[FoilLab] HDRP set up: " + AssetPath + ", " + ProfilePath);
        }

        public static void RunBatch() { Run(); }

        static HDRenderPipelineAsset EnsurePipelineAsset()
        {
            var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }
            var so = new SerializedObject(asset);
            Set(so, "m_RenderPipelineSettings.supportedLitShaderMode", 1);   // ForwardOnly: every FoilLab material is forward
            Set(so, "m_RenderPipelineSettings.supportCustomPass", true);
            Set(so, "m_RenderPipelineSettings.supportSSAO", true);         // contact darkening on the boats (BoatLit / BoatSail read it)
            Set(so, "m_RenderPipelineSettings.supportSSR", false);
            Set(so, "m_RenderPipelineSettings.supportSSGI", false);
            Set(so, "m_RenderPipelineSettings.supportVolumetrics", true);       // HDRP fog + local fog (SkyWeatherController)
            Set(so, "m_RenderPipelineSettings.supportVolumetricClouds", true);  // volumetric clouds from the weather sim
            Set(so, "m_RenderPipelineSettings.supportMotionVectors", true);   // TAA (HdrpCameraSetup.ApplyAntialiasing)
            Set(so, "m_RenderPipelineSettings.supportWater", true);    // HDRP Water support (no longer drawn; the custom water is the ocean)
            Set(so, "m_RenderPipelineSettings.supportShadowMask", false);
            Set(so, "m_RenderPipelineSettings.supportSubsurfaceScattering", false);
            Set(so, "m_RenderPipelineSettings.supportWaterExclusion", false);
            Set(so, "m_RenderPipelineSettings.supportWaterDecals", false);
            Set(so, "m_RenderPipelineSettings.supportDistortion", false);
            Set(so, "m_RenderPipelineSettings.supportTransparentBackface", false);
            Set(so, "m_RenderPipelineSettings.supportTransparentDepthPrepass", false);
            Set(so, "m_RenderPipelineSettings.supportTransparentDepthPostpass", false);
            Set(so, "m_RenderPipelineSettings.supportDecals", false);
            Set(so, "m_RenderPipelineSettings.lightProbeSystem", 0);
            Set(so, "m_RenderPipelineSettings.supportProbeVolumeScenarioBlending", false);
            Set(so, "m_RenderPipelineSettings.lightLoopSettings.cookieAtlasSize", 512);
            Set(so, "m_RenderPipelineSettings.lightLoopSettings.reflectionProbeTexCacheSize", 512);
            Set(so, "m_RenderPipelineSettings.lightLoopSettings.maxDecalsOnScreen", 1);
            Set(so, "m_RenderPipelineSettings.hdShadowInitParams.punctualLightShadowAtlas.shadowAtlasResolution", 512);
            Set(so, "m_RenderPipelineSettings.hdShadowInitParams.areaLightShadowAtlas.shadowAtlasResolution", 512);
            Set(so, "m_RenderPipelineSettings.hdShadowInitParams.cachedPunctualLightShadowAtlas", 512);
            Set(so, "m_RenderPipelineSettings.hdShadowInitParams.cachedAreaLightShadowAtlas", 512);
            Set(so, "m_RenderPipelineSettings.decalSettings.atlasWidth", 256);
            Set(so, "m_RenderPipelineSettings.decalSettings.atlasHeight", 256);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            return asset;
        }

        static void Set(SerializedObject so, string path, int v) { var p = so.FindProperty(path); if (p != null) p.intValue = v; else Debug.LogWarning("[FoilLab] HDRP asset has no " + path); }
        static void Set(SerializedObject so, string path, bool v) { var p = so.FindProperty(path); if (p != null) p.boolValue = v; else Debug.LogWarning("[FoilLab] HDRP asset has no " + path); }

        static VolumeProfile EnsureProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath));
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            var exp = Get<Exposure>(profile); exp.mode.Override(ExposureMode.Fixed); exp.fixedExposure.Override(0f);
            Get<Tonemapping>(profile).mode.Override(TonemappingMode.None);
            var bloom = Get<Bloom>(profile); bloom.intensity.Override(0.2f); bloom.threshold.Override(1.2f); bloom.scatter.Override(0.7f);
            Get<Fog>(profile).enabled.Override(false);
            var ve = Get<VisualEnvironment>(profile); ve.skyType.Override(0);
            Get<ScreenSpaceReflection>(profile).enabled.Override(false);
            Get<ContactShadows>(profile).enable.Override(false);
            // SSAO for the boats (Docs/HDRP_BOAT_MATERIALS.md): a cockpit-sized radius, a little on the sun as well (the boat shaders get
            // no HDRP sun shadows), no temporal accumulation (the pipeline has no motion vectors, so it would smear)
            var ao = Get<ScreenSpaceAmbientOcclusion>(profile);
            ao.intensity.Override(0.9f); ao.radius.Override(0.45f); ao.directLightingStrength.Override(0.25f); ao.temporalAccumulation.Override(false);
            // no temporal accumulation means the noise has to be beaten spatially: full-res, more horizon steps, a wider denoise blur (custom quality, not the preset)
            ao.quality.levelAndOverride = (0, true);
            ao.stepCount = 10; ao.fullResolution = true; ao.maximumRadiusInPixels = 80;
            ao.spatialBilateralAggressiveness.Override(0.6f); ao.blurSharpness.Override(0.3f);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        static T Get<T>(VolumeProfile p) where T : VolumeComponent
        {
            if (p.TryGet(out T c)) return c;
            c = p.Add<T>(true);
            c.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(c, p);
            return c;
        }

        static void ConvertScene(string path, VolumeProfile profile)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            // the URP camera / light data components are now missing scripts
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            foreach (var v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None)) v.sharedProfile = profile;
            foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!c.TryGetComponent<HDAdditionalCameraData>(out var hd)) hd = c.gameObject.AddComponent<HDAdditionalCameraData>();
                hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
                hd.backgroundColorHDR = c.backgroundColor;
            }
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!l.TryGetComponent<HDAdditionalLightData>(out _)) l.gameObject.AddComponent<HDAdditionalLightData>();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
