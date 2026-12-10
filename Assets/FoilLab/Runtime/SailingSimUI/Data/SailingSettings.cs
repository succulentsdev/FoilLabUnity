// SailingSettings.cs - player options shared by the main menu and pause overlay. PlayerPrefs-backed.
// Master volume drives AudioListener.volume; Music / Sfx are stored for your mixer or audio code to read.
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
        static void ResetStatics() { _loaded = false; Changed = null; }
    }
}
