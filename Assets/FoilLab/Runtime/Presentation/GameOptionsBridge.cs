// GameOptionsBridge.cs - connects the pause settings form (SailingSim.UI, which cannot see this assembly) to the game:
// SailingSettings.ApplyGameOptions re-applies FoilLabSettings (window, vsync, frame cap; the camera reads its own keys live), and the
// Effects slider sets every boat audio controller's volume, now and in each scene loaded later.
using SailingSim.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    static class GameOptionsBridge
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SailingSettings.ApplyGameOptions = () => FoilLabSettings.Apply(Application.isEditor);
            SailingSettings.Changed -= ApplySfx; SailingSettings.Changed += ApplySfx;
            SceneManager.sceneLoaded -= OnLoaded; SceneManager.sceneLoaded += OnLoaded;
            ApplySfx();
        }

        static void OnLoaded(Scene s, LoadSceneMode m) => ApplySfx();

        static void ApplySfx()
        {
            float v = SailingSettings.SfxVolume;
            foreach (var a in Object.FindObjectsByType<SailingAudio.SailingAudioController>(FindObjectsSortMode.None)) a.Volume = v;
        }
    }
}
