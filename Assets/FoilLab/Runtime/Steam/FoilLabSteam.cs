// FoilLabSteam.cs — Steamworks for the Steam build (compiled only with FOILLAB_STEAM, which FoilLabBuild's Steam build sets;
// needs the Steamworks.NET package, com.rlabrecque.steamworks.net). Relaunches through Steam when started outside it,
// pumps callbacks, and unlocks the achievements below from the sim. Set AppId to the app's ID from Steamworks.
// Achievement API names must match the ones created in the Steamworks partner site (Stats & Achievements).
using FoilLab.Sim;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    public sealed class FoilLabSteam : MonoBehaviour
    {
        public const uint AppId = 480;   // TODO: replace 480 (Valve's Spacewar test app) with the real App ID before release
        public static bool Ready { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
#if !UNITY_EDITOR
            if (SteamAPI.RestartAppIfNecessary(new AppId_t(AppId))) { Application.Quit(); return; }
#endif
            if (!Packsize.Test() || !DllCheck.Test()) { Debug.LogError("FoilLabSteam: Steamworks binaries mismatch"); return; }
            try { Ready = SteamAPI.Init(); } catch (System.DllNotFoundException e) { Debug.LogError("FoilLabSteam: " + e.Message); Ready = false; }
            if (!Ready) { Debug.LogWarning("FoilLabSteam: SteamAPI.Init failed (is Steam running?)"); return; }
            var go = new GameObject("FoilLabSteam"); DontDestroyOnLoad(go); go.AddComponent<FoilLabSteam>();
            SceneManager.sceneLoaded += (s, m) => Hook();
        }

        static SimRunner _runner;
        static bool _wasCapsized;
        static void Hook()
        {
            if (_runner != null) _runner.Stepped -= OnStep;
            _runner = FindFirstObjectByType<SimRunner>();
            if (_runner != null) _runner.Stepped += OnStep;
            if (Ready) SteamFriends.SetRichPresence("steam_display", FoilLabLaunch.InGame ? "#Sailing" : "#Menu");
        }

        static void OnStep(SimOutput o)
        {
            if (o.Flight > 0.5) Unlock("FIRST_FLIGHT");
            if (o.Flight > 0.5 && o.SpeedKt >= 20) Unlock("FOIL_20KT");
            if (o.SpeedKt >= 35) Unlock("SPEED_35KT");
            if (o.Capsized && !_wasCapsized) Unlock("FIRST_CAPSIZE");
            _wasCapsized = o.Capsized;
            if (FoilLabLaunch.Lake != "cda") Unlock("NEW_WATERS");
        }

        static readonly System.Collections.Generic.HashSet<string> _done = new System.Collections.Generic.HashSet<string>();
        static void Unlock(string id)
        {
            if (!Ready || _done.Contains(id)) return;
            _done.Add(id);   // one Steam call per achievement per session
            if (!SteamUserStats.GetAchievement(id, out bool have) || have) return;
            SteamUserStats.SetAchievement(id);
            SteamUserStats.StoreStats();
        }

        void Update() { if (Ready) SteamAPI.RunCallbacks(); }
        void OnApplicationQuit() { if (Ready) { SteamAPI.Shutdown(); Ready = false; } }
    }
}
