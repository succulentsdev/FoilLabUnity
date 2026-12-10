using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FoilLab
{
    /// <summary>Adds FantasyTripFeature to the PC and Mobile renderer assets once (the trip pass only runs during the Dreaming River voyage).</summary>
    public static class FantasyTripSetup
    {
        [MenuItem("FoilLab/Add Trip Pass Feature")]
        public static void Run()
        {
            foreach (var path in new[] { "Assets/Settings/PC_Renderer.asset", "Assets/Settings/Mobile_Renderer.asset" })
            {
                var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(path); if (data == null) continue;
                bool has = false; foreach (var f in data.rendererFeatures) if (f is FantasyTripFeature) has = true;
                if (has) continue;
                var feat = ScriptableObject.CreateInstance<FantasyTripFeature>(); feat.name = "FantasyTrip";
                AssetDatabase.AddObjectToAsset(feat, data); data.rendererFeatures.Add(feat);
                typeof(ScriptableRendererData).GetMethod("OnValidate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(data, null);
                EditorUtility.SetDirty(data); Debug.Log("FantasyTripSetup: added to " + path);
            }
            AssetDatabase.SaveAssets();
        }
    }
}
