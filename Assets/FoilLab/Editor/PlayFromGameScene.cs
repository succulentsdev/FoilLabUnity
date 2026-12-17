// PlayFromGameScene.cs - pressing Play with LookDev_Sailing open starts the GAME scene (FoilLab.unity) instead.
// LookDev_Sailing's LookDevSailingRig hands the scene to Test Mode and runs its capture presets on every load, so a plain Play
// there always came up in Test Mode (and every venue launch reloaded straight back into it). Look-dev captures still run:
// the FoilLab > LookDev > Capture ... menu items mark their run (SessionState "FoilLabLookDevCap") and are left alone,
// as are batch-mode runs.
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FoilLab.EditorTools
{
    [InitializeOnLoad]
    public static class PlayFromGameScene
    {
        const string GameScene = "Assets/FoilLab/Scenes/FoilLab.unity";
        const string LookDevScene = "Assets/FoilLab/Scenes/LookDev_Sailing.unity";
        const string CaptureKey = "FoilLabLookDevCap";   // LookDevSailingCapture's own run flag

        static PlayFromGameScene()
        {
            EditorApplication.playModeStateChanged += OnState;
            EditorSceneManager.activeSceneChangedInEditMode += (a, b) => Apply();
            EditorApplication.delayCall += Apply;   // the scene already open when the editor loads / scripts reload
        }

        /// <summary>Set ahead of the Play press (playModeStartScene is read as Play starts). Capture runs clear it themselves.</summary>
        static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool redirect = !Application.isBatchMode && !SessionState.GetBool(CaptureKey, false) && EditorSceneManager.GetActiveScene().path == LookDevScene;
            EditorSceneManager.playModeStartScene = redirect ? AssetDatabase.LoadAssetAtPath<SceneAsset>(GameScene) : null;
        }

        /// <summary>LookDevSailingCapture calls this right before EnterPlaymode so its run stays in LookDev_Sailing.</summary>
        public static void Suspend() { EditorSceneManager.playModeStartScene = null; }

        static void OnState(PlayModeStateChange s)
        {
            if (s == PlayModeStateChange.ExitingEditMode)
            {
                bool redirect = !Application.isBatchMode && !SessionState.GetBool(CaptureKey, false)
                                && EditorSceneManager.GetActiveScene().path == LookDevScene;
                var game = redirect ? AssetDatabase.LoadAssetAtPath<SceneAsset>(GameScene) : null;
                EditorSceneManager.playModeStartScene = game;
                if (game != null) Debug.Log("[FoilLab] Play pressed in LookDev_Sailing: starting the game scene (FoilLab.unity). Look-dev captures run from FoilLab > LookDev.");
            }
            else if (s == PlayModeStateChange.EnteredEditMode) Apply();
        }
    }
}
