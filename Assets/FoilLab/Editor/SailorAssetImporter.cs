// SailorAssetImporter.cs — import settings + HDRP materials for the rigged sailor in Assets/FoilLab/Art/Characters/Sailor.
// SK_Sailor.fbx (built from ArtSource by the Blender scripts in ArtSource/characters/sailor) imports as a Unity Humanoid with its own
// Avatar, no imported materials/cameras/lights/animation. Textures: *_Normal -> normal map, *_Mask (HDRP R metal, G AO, B detail mask,
// A smoothness) -> linear. Menu FoilLab > Characters > Build Sailor Materials writes the two HDRP/Lit materials (Body, Gear) and remaps
// the FBX's slots onto them.
using UnityEditor;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine;

namespace FoilLab.EditorTools
{
    public sealed class SailorAssetImporter : AssetPostprocessor
    {
        public const string Folder = "Assets/FoilLab/Art/Characters/Sailor/";
        public const string ModelPath = Folder + "SK_Sailor.fbx";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var m = (ModelImporter)assetImporter;
            m.animationType = ModelImporterAnimationType.Human;
            m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            m.importAnimation = false; m.importCameras = false; m.importLights = false; m.importBlendShapes = false;
            m.importVisibility = false; m.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            m.globalScale = 1f; m.useFileScale = true; m.bakeAxisConversion = true;
            m.meshCompression = ModelImporterMeshCompression.Off; m.isReadable = false;
            m.optimizeGameObjects = false;        // SailorRigController drives bones directly
            m.importNormals = ModelImporterNormals.Import; m.importTangents = ModelImporterTangents.CalculateMikk;
            m.skinWeights = ModelImporterSkinWeights.Standard;   // 4 bones per vertex
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var t = (TextureImporter)assetImporter;
            t.maxTextureSize = 2048; t.mipmapEnabled = true; t.textureCompression = TextureImporterCompression.CompressedHQ;
            if (assetPath.EndsWith("_Normal.png")) t.textureType = TextureImporterType.NormalMap;
            else { t.textureType = TextureImporterType.Default; t.sRGBTexture = !assetPath.EndsWith("_Mask.png"); }
        }

        [MenuItem("FoilLab/Characters/Build Sailor Materials")]
        public static void BuildMaterials()
        {
            var body = Lit("M_Sailor_Body", "T_Sailor_Body", new Vector2(0f, 1f));
            var gear = Lit("M_Sailor_Gear", "T_Sailor_Gear", new Vector2(0f, 1f));
            var mi = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            if (mi == null) { Debug.LogError("[FoilLab] Sailor: " + ModelPath + " not found"); return; }
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Sailor_Body"), body);
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Sailor_Gear"), gear);
            mi.SaveAndReimport();
            BuildRuntimePrefab();
            Debug.Log("[FoilLab] Sailor materials built and remapped");
        }

        public const string PrefabPath = "Assets/FoilLab/Resources/Sailor/SailorRig.prefab";   // SailorRigController.ResourcePath

        /// <summary>Resources prefab the runtime loads: the imported FBX as is (Humanoid avatar, remapped materials).</summary>
        public static void BuildRuntimePrefab()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null) return;
            if (!AssetDatabase.IsValidFolder("Assets/FoilLab/Resources/Sailor")) AssetDatabase.CreateFolder("Assets/FoilLab/Resources", "Sailor");
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try { PrefabUtility.SaveAsPrefabAsset(inst, PrefabPath); }
            finally { Object.DestroyImmediate(inst); }
        }

        static Material Lit(string name, string tex, Vector2 smoothRemap)
        {
            string path = Folder + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("HDRP/Lit");
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Textures/" + tex + "_BaseColor.png"));
            m.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Textures/" + tex + "_Normal.png"));
            m.SetFloat("_NormalScale", 1f);
            m.SetTexture("_MaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "Textures/" + tex + "_Mask.png"));
            m.SetFloat("_SmoothnessRemapMin", smoothRemap.x); m.SetFloat("_SmoothnessRemapMax", smoothRemap.y);
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            return m;
        }
    }
}
