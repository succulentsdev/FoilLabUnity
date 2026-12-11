// VenueSetup.cs — batch entry for the harbour venues (Tools/VenueBake): creates any missing map profiles, then fills the lake lists of the
// scene's TerrainViews / EnvironmentView from Data/Baked (FoilLabFillLists) and saves the scene.
//   Unity.exe -batchmode -quit -projectPath FoilLab -executeMethod FoilLab.VenueSetup.Run
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FoilLab
{
    public static class VenueSetup
    {
        const string Scene = "Assets/FoilLab/Scenes/FoilLab.unity";

        [MenuItem("FoilLab/Set Up Harbour Venues")]
        public static void Run()
        {
            MapProfileGenerator.Create();
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            FoilLabFillLists.FillAll();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[FoilLab] Harbour venues set up: profiles created, lake lists filled, scene saved.");
        }
    }
}
