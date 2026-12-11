// FoilLabWaterGraphSpike.cs — menu FoilLab ▸ HDRP ▸ Water Graph Spike: sets up the HDRP Water Master Stack test
// (Docs/HDRP_WATER_GRAPH_SPIKE.md) in the open scene, and takes it out again.
//   Set Up: turns on supportWater in the FoilLab HDRP asset; copies HDRP's default Water.shadergraph to
//     Shaders/HdrpSpike/FoilLabSeaWater.shadergraph (once: the copy is where the Custom Function nodes get wired by hand);
//     makes a material from it; adds a "FoilLab Water Graph Spike" object with an infinite Ocean WaterSurface using that
//     material, HDRP's own bands and ripples turned down to nothing, and HdrpWaterGraphSpike.
//   Remove: deletes that object and turns supportWater back off (FoilLab ▸ HDRP ▸ Set Up Pipeline also turns it off).
// WaterSurface fields are set through SerializedObject by name, and a missing one is only a warning, so a renamed field in a
// later HDRP doesn't stop the setup.
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    static class FoilLabWaterGraphSpike
    {
        const string Dir = "Assets/FoilLab/Shaders/HdrpSpike";
        const string GraphPath = Dir + "/FoilLabSeaWater.shadergraph";
        const string MatPath = Dir + "/FoilLabSeaWater.mat";
        const string ObjName = "FoilLab Water Graph Spike";

        [MenuItem("FoilLab/HDRP/Water Graph Spike/Set Up")]
        static void SetUp()
        {
            SetSupportWater(true);
            if (AssetDatabase.LoadAssetAtPath<Shader>(GraphPath) == null)
            {
                string src = FindDefaultWaterGraph();
                if (src == null) { Debug.LogError("[FoilLab] HDRP's default Water.shadergraph not found under the HDRP package; duplicate it by hand to " + GraphPath); return; }
                if (!AssetDatabase.CopyAsset(src, GraphPath)) { Debug.LogError("[FoilLab] Could not copy " + src); return; }
                AssetDatabase.ImportAsset(GraphPath);
                Debug.Log("[FoilLab] Copied " + src + " to " + GraphPath + ". Wire the Custom Function nodes as Docs/HDRP_WATER_GRAPH_SPIKE.md says.");
            }
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(GraphPath);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (mat == null && shader != null) { mat = new Material(shader) { name = "FoilLabSeaWater" }; AssetDatabase.CreateAsset(mat, MatPath); }

            var go = GameObject.Find(ObjName);
            if (go == null)
            {
                go = new GameObject(ObjName);
                Undo.RegisterCreatedObjectUndo(go, "FoilLab Water Graph Spike");
            }
            var surface = go.GetComponent<WaterSurface>() ?? go.AddComponent<WaterSurface>();
            var so = new SerializedObject(surface);
            SetEnumByName(so, "surfaceType", "OceanSeaLake");
            SetEnumByName(so, "geometryType", "Infinite");
            SetFloat(so, "largeWindSpeed", 0f);
            SetFloat(so, "largeBand0Multiplier", 0f);
            SetFloat(so, "largeBand1Multiplier", 0f);
            SetBool(so, "ripples", false);
            SetFloat(so, "ripplesWindSpeed", 0f);
            SetFloat(so, "ripplesMotionMultiplier", 0f);
            SetBool(so, "foam", false);
            SetObj(so, "customMaterial", mat);
            so.ApplyModifiedProperties();
            if (go.GetComponent<HdrpWaterGraphSpike>() == null) go.AddComponent<HdrpWaterGraphSpike>();
            EditorSceneManager.MarkSceneDirty(go.scene);
            Selection.activeGameObject = go;
        }

        [MenuItem("FoilLab/HDRP/Water Graph Spike/Remove")]
        static void Remove()
        {
            var go = GameObject.Find(ObjName);
            if (go != null) { Undo.DestroyObjectImmediate(go); EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene()); }
            SetSupportWater(false);
        }

        static string FindDefaultWaterGraph()
        {
            foreach (var guid in AssetDatabase.FindAssets("Water t:Shader", new[] { "Packages/com.unity.render-pipelines.high-definition" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith("/Water.shadergraph")) return path;
            }
            return null;
        }

        static void SetSupportWater(bool on)
        {
            var asset = GraphicsSettings.defaultRenderPipeline as HDRenderPipelineAsset;
            if (asset == null) { Debug.LogWarning("[FoilLab] No HDRP asset is active."); return; }
            var so = new SerializedObject(asset);
            var p = so.FindProperty("m_RenderPipelineSettings.supportWater");
            if (p == null) { Debug.LogWarning("[FoilLab] HDRP asset has no supportWater"); return; }
            p.boolValue = on;
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            Debug.Log("[FoilLab] HDRP supportWater = " + on);
        }

        static SerializedProperty Prop(SerializedObject so, string name)
        {
            var p = so.FindProperty(name);
            if (p == null) Debug.LogWarning("[FoilLab] WaterSurface has no field " + name + " (set it in the Inspector)");
            return p;
        }
        static void SetFloat(SerializedObject so, string n, float v) { var p = Prop(so, n); if (p != null && p.propertyType == SerializedPropertyType.Float) p.floatValue = v; }
        static void SetBool(SerializedObject so, string n, bool v) { var p = Prop(so, n); if (p != null && p.propertyType == SerializedPropertyType.Boolean) p.boolValue = v; }
        static void SetEnumByName(SerializedObject so, string n, string v)
        {
            var p = Prop(so, n);
            if (p == null || p.propertyType != SerializedPropertyType.Enum) return;
            int i = System.Array.IndexOf(p.enumNames, v);
            if (i >= 0) p.enumValueIndex = i; else Debug.LogWarning("[FoilLab] WaterSurface." + n + " has no value " + v);
        }
        static void SetObj(SerializedObject so, string n, Object v) { var p = Prop(so, n); if (p != null && p.propertyType == SerializedPropertyType.ObjectReference) p.objectReferenceValue = v; }
    }
}
