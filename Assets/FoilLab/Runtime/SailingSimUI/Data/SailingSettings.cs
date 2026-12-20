// SailingSettings.cs - player options shared by the main menu and pause overlay. PlayerPrefs-backed.
// Master volume drives AudioListener.volume (and is mirrored to the runtime's own "foillab.opt.vol", which re-applies it when the window
// regains focus). Sfx is read by the boat audio (GameOptionsBridge). Music is stored only: the game has no music yet.
using System;
using UnityEngine;

namespace SailingSim.UI
{
    public static class SailingSettings
    {
        const string P = "SailingSim.";
        static bool _loaded;
        static float _master = 0.8f, _music = 0.7f, _sfx = 0.9f, _camSens = 1f;
        static int _quality = -1;
        static bool _hints = true;

        public static event Action Changed;
        /// <summary>Set by FoilLab.Runtime at boot: push the game's own "foillab.opt.*" options (display, camera, controls) to the engine.</summary>
        public static Action ApplyGameOptions;

        public static float MasterVolume { get { Load(); return _master; } set { Load(); _master = Mathf.Clamp01(value); Commit(); } }
        public static float MusicVolume { get { Load(); return _music; } set { Load(); _music = Mathf.Clamp01(value); Commit(); } }
        public static float SfxVolume { get { Load(); return _sfx; } set { Load(); _sfx = Mathf.Clamp01(value); Commit(); } }
        /// <summary>0.2 - 2.0. Scales showroom drag and (if you read it) the game camera.</summary>
        public static float CameraSensitivity { get { Load(); return _camSens; } set { Load(); _camSens = Mathf.Clamp(value, 0.2f, 2f); Commit(); } }
        public static bool ShowControlHints { get { Load(); return _hints; } set { Load(); _hints = value; Commit(); } }
        public static int QualityLevel
        {
            get { Load(); return _quality < 0 ? QualitySettings.GetQualityLevel() : _quality; }
            set { Load(); _quality = Mathf.Clamp(value, 0, QualitySettings.names.Length - 1); Commit(); }
        }

        // main-camera AA (0 Off, 1 SMAA, 2 TAA) and upscaling (0 Off, 1 Quality, 2 Balanced, 3 Performance). The HDRP camera setup
        // (HdrpCameraSetup, in FoilLab.Runtime) reads the same PlayerPrefs keys, so they are stored there directly; SailingSim.UI cannot
        // reference that assembly. GraphicsSettingsBridge applies a change to the camera.
        public const string AaKey = "FoilLab.AA", UpscaleKey = "FoilLab.Upscale";
        public static int AntiAliasing
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(AaKey, 1), 0, 2);
            set { PlayerPrefs.SetInt(AaKey, Mathf.Clamp(value, 0, 2)); Changed?.Invoke(); }
        }
        public static int Upscaling
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(UpscaleKey, 0), 0, 3);
            set { PlayerPrefs.SetInt(UpscaleKey, Mathf.Clamp(value, 0, 3)); Changed?.Invoke(); }
        }

        static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            _master = PlayerPrefs.GetFloat(P + "master", _master);
            _music = PlayerPrefs.GetFloat(P + "music", _music);
            _sfx = PlayerPrefs.GetFloat(P + "sfx", _sfx);
            _camSens = PlayerPrefs.GetFloat(P + "camSens", _camSens);
            _hints = PlayerPrefs.GetInt(P + "hints", 1) == 1;
            _quality = PlayerPrefs.GetInt(P + "quality", -1);
            Apply();
        }

        /// <summary>Call once at startup (MainMenuController does) so saved values take effect before the menu is touched.</summary>
        public static void Init() { Load(); }

        static void Apply()
        {
            AudioListener.volume = _master;
            PlayerPrefs.SetFloat("foillab.opt.vol", _master);   // one master volume: the runtime's focus handler restores this value
            if (_quality >= 0 && _quality < QualitySettings.names.Length && _quality != QualitySettings.GetQualityLevel())
                QualitySettings.SetQualityLevel(_quality, true);
        }

        static void Commit()
        {
            PlayerPrefs.SetFloat(P + "master", _master);
            PlayerPrefs.SetFloat(P + "music", _music);
            PlayerPrefs.SetFloat(P + "sfx", _sfx);
            PlayerPrefs.SetFloat(P + "camSens", _camSens);
            PlayerPrefs.SetInt(P + "hints", _hints ? 1 : 0);
            PlayerPrefs.SetInt(P + "quality", _quality);
            Apply();
            Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _loaded = false; Changed = null; ApplyGameOptions = null; }

        // after the runtime's own BeforeSceneLoad options pass, so the saved master volume holds from the first frame of the menu
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { Load(); }
    }
}
