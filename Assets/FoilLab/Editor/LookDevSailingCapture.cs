// LookDevSailingCapture.cs — builds the LookDev_Sailing scene and drives its capture (see LookDevSailingRig for what is locked and shot).
//   Menu: FoilLab > LookDev > Create LookDev_Sailing scene   (copies FoilLab.unity, adds the rig, lists the scene in Build Settings)
//         FoilLab > LookDev > Capture sailing (all presets)  (opens the scene, plays, writes PNG + JSON to Temp/LookDevSailing/<stamp>, stops)
//         FoilLab > LookDev > Capture sailing (calm only)
//         FoilLab > LookDev > Capture overcast cloud-shadow check (calm)  (Overcast Grey, EV100 13, each view with and without the cloud shadow)
//         FoilLab > LookDev > Catamaran wake - Slow (3 kt, calm) | - Medium (9 kt) | - Fast (16 kt, stormy) | - All three  (Hobie 16)
//           (only the wake views: overhead and helm looking aft, crew hidden)
//         FoilLab > LookDev > Catamaran wake - Slow sweep (0.5, 1, 2, 3, 4 kt)  (the same views in the light-air sea at each speed)
//   Batch (editor closed): Unity.exe -batchmode -projectPath <p> -buildTarget Win64 -executeMethod FoilLab.EditorTools.LookDevSailingCapture.Batch
//         (no -nographics; env vars as in LookDevSailingRig, e.g. FOILLAB_LOOKDEV_PRESETS=calm, FOILLAB_LOOKDEV_SIZE=2560x1440)
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FoilLab.EditorTools
{
    [InitializeOnLoad]
    public static class LookDevSailingCapture
    {
        const string Src = "Assets/FoilLab/Scenes/FoilLab.unity", Dst = "Assets/FoilLab/Scenes/LookDev_Sailing.unity";
        const string Key = "FoilLabLookDevCap", ExitKey = "FoilLabLookDevCapExit";

        static LookDevSailingCapture() { if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick; }

        [MenuItem("FoilLab/LookDev/Create LookDev_Sailing scene")]
        public static void CreateScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogError("LookDevSailingCapture: stop Play first"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Dst) == null && !AssetDatabase.CopyAsset(Src, Dst)) { Debug.LogError("LookDevSailingCapture: copy failed"); return; }
            var scene = EditorSceneManager.OpenScene(Dst);
            if (Object.FindFirstObjectByType<LookDevSailingRig>() == null) new GameObject("LookDev Sailing Rig").AddComponent<LookDevSailingRig>();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            var list = EditorBuildSettings.scenes.ToList();
            if (!list.Any(s => s.path == Dst)) { list.Add(new EditorBuildSettingsScene(Dst, true)); EditorBuildSettings.scenes = list.ToArray(); }
            Debug.Log("LookDevSailingCapture: " + Dst + " ready (also in Build Settings so the Test Mode reload can find it)");
        }

        [MenuItem("FoilLab/LookDev/Capture sailing (all presets)")]
        public static void Capture() => Menu(null, null, null, false);

        // the Hobie 16 at 3 / 9 / 16 kt (wake_slow in calm, wake_medium in medium, wake_fast in heavy / stormy): 7_wake_overhead (high above and astern, boat + full wake) and 8_wake_helm_aft
        // (first person from the helm, looking back at the wake)
        // each speed is its own menu item so it can be iterated on alone
        [MenuItem("FoilLab/LookDev/Catamaran wake - Slow (3 kt, calm)")]
        public static void CaptureCatWakeSlow() => CatWake("wake_slow");

        [MenuItem("FoilLab/LookDev/Catamaran wake - Medium (9 kt)")]
        public static void CaptureCatWakeMedium() => CatWake("wake_medium");

        [MenuItem("FoilLab/LookDev/Catamaran wake - Fast (16 kt, stormy)")]
        public static void CaptureCatWakeFast() => CatWake("wake_fast");

        // the displacement range of a beach cat, where the wake is ripples and a calmed lane, not foam
        [MenuItem("FoilLab/LookDev/Catamaran wake - Slow sweep (0.5, 1, 2, 3, 4 kt)")]
        public static void CaptureCatWakeSweep() => CatWake("wake_0p5kt,wake_1kt,wake_2kt,wake_slow,wake_4kt");

        [MenuItem("FoilLab/LookDev/Catamaran wake - All three")]
        public static void CaptureCatWake() => CatWake("wake_slow,wake_medium,wake_fast");

        static void CatWake(string presets) => Menu(null, presets, null, false, "hobie16", "7_wake_overhead,8_wake_helm_aft,9_wake_overhead_close");

        // the same heading and sea (wake_medium: Medium sea, 9 kt preset) at each boat speed; FOILLAB_LOOKDEV_SPEED overrides the preset's speed
        [MenuItem("FoilLab/LookDev/Catamaran wake speed sweep - 3 kt (Medium sea)")]
        public static void CaptureSpeed3() => CatWakeSpeed("3");

        [MenuItem("FoilLab/LookDev/Catamaran wake speed sweep - 6 kt (Medium sea)")]
        public static void CaptureSpeed6() => CatWakeSpeed("6");

        [MenuItem("FoilLab/LookDev/Catamaran wake speed sweep - 9 kt (Medium sea)")]
        public static void CaptureSpeed9() => CatWakeSpeed("9");

        [MenuItem("FoilLab/LookDev/Catamaran wake speed sweep - 13 kt (Medium sea)")]
        public static void CaptureSpeed13() => CatWakeSpeed("13");

        [MenuItem("FoilLab/LookDev/Catamaran wake speed sweep - 16 kt (Medium sea)")]
        public static void CaptureSpeed16() => CatWakeSpeed("16");

        static void CatWakeSpeed(string kt) => Menu(null, "wake_medium", null, false, "hobie16", "7_wake_overhead,8_wake_helm_aft,9_wake_overhead_close", kt);

        [MenuItem("FoilLab/LookDev/Capture sailing (calm only)")]
        public static void CaptureCalm() => Menu(null, "calm", null, false);

        // an overcast day meters about a stop under full sun, hence EV100 13; the A/B pair shows what the deck's shadow takes off the
        // water and sails (sun glint, hard shadows)
        [MenuItem("FoilLab/LookDev/Capture overcast cloud-shadow check (calm)")]
        public static void CaptureOvercast() => Menu("Overcast Grey", "calm", "13", true);

        // Hobie 16 sail load: the same boat, views and seas with the GPU load, with the CPU cloth it replaced (the "before"), and luffing
        [MenuItem("FoilLab/LookDev/Hobie 16 sails - GPU load (6 and 20 kt)")]
        public static void CaptureSails() => Sails(null, null);
        [MenuItem("FoilLab/LookDev/Hobie 16 sails - CPU cloth, before (6 and 20 kt)")]
        public static void CaptureSailsBefore() => Sails("0", null);
        [MenuItem("FoilLab/LookDev/Hobie 16 sails - GPU load, luffing at 20 kt")]
        public static void CaptureSailsLuffing() => Sails(null, "20,0.85,6");

        static void Sails(string load, string preview)
        {
            System.Environment.SetEnvironmentVariable("FOILLAB_SAILLOAD", load);
            System.Environment.SetEnvironmentVariable("FOILLAB_SAIL_PREVIEW", preview);
            Menu(null, preview != null ? "heavy" : "calm,heavy", null, false, "hobie16", "2_bow,3_helm,4_macro");
        }

        // menu runs set the rig's env vars in this editor process (they outlive the play-mode domain reload); null clears one
        static void Menu(string look, string presets, string ev, bool cloudShadowAb, string boat = null, string views = null, string speed = null)
        {
            if (Refused()) return;
            System.Environment.SetEnvironmentVariable("FOILLAB_LOOKDEV_BOAT", boat);
            System.Environment.SetEnvironmentVariable("FOILLAB_LOOKDEV_VIEWS", views);
            System.Environment.SetEnvironmentVariable("FOILLAB_LOOKDEV_LOOK", look);
            System.Environment.SetEnvironmentVariable("FOILLAB_LOOKDEV_PRESETS", presets);
            System.Environment.SetEnvironmentVariable("FOILLAB_LOOKDEV_EV100", ev);
            System.Environment.SetEnvironmentVariable("FOILLAB_LOOKDEV_CLOUDSHADOW_AB", cloudShadowAb ? "1" : null);
            System.Environment.SetEnvironmentVariable("FOILLAB_LOOKDEV_SPEED", speed);
            Start(false);
        }

        // a capture started mid-compile shoots the editor's placeholder shaders; one started on failed scripts never reaches the rig
        static bool Refused()
        {
            if (EditorApplication.isCompiling) { Debug.LogWarning("LookDevSailingCapture: not started, scripts are still compiling; run it when the compile finishes"); return true; }
            if (EditorUtility.scriptCompilationFailed) { Debug.LogWarning("LookDevSailingCapture: not started, scripts failed to compile; fix the errors first"); return true; }
            return false;
        }

        public static void Batch() => Start(true);

        static void Start(bool exit)
        {
            if (Refused()) { if (exit) CaptureExit.Done("LookDevSailingCapture", 1); return; }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Dst) == null) CreateScene();
            if (EditorApplication.isPlaying) { Debug.LogError("LookDevSailingCapture: stop Play first"); return; }
            EditorSceneManager.OpenScene(Dst);
            FoilLabLaunch.TestMode = false;   // the rig does the Test Mode hand-off itself
            SessionState.SetBool(Key, true); SessionState.SetBool(ExitKey, exit);
            PlayFromGameScene.Suspend();   // a capture plays LookDev_Sailing itself, not the game-scene redirect
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || !LookDevSailingRig.Done) return;
            SessionState.SetBool(Key, false); EditorApplication.update -= Tick;
            System.Environment.SetEnvironmentVariable("FOILLAB_SAILLOAD", null); System.Environment.SetEnvironmentVariable("FOILLAB_SAIL_PREVIEW", null);   // a capture's sail settings must not outlive it in this editor
            Debug.Log("LookDevSailingCapture: done -> " + LookDevSailingRig.OutDir);
            if (SessionState.GetBool(ExitKey, false)) CaptureExit.Done("LookDevSailingCapture", 0);   // quits only a -batchmode run
            else { EditorApplication.ExitPlaymode(); EditorUtility.RevealInFinder(LookDevSailingRig.OutDir); }
        }
    }
}
