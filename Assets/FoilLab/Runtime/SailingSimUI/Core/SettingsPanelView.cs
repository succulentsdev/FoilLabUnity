// SettingsPanelView.cs - the settings form (audio, graphics, camera, hints) built once and reused by both the
// main menu's SETTINGS tab and the pause overlay. Reads/writes SailingSettings, which persists to PlayerPrefs.
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public static class SettingsPanelView
    {
        static string Pct(float v) => Mathf.RoundToInt(v * 100f).ToString(CultureInfo.InvariantCulture) + "%";

        /// <summary>Builds the form into <paramref name="parent"/> (which should have a fixed size; this stretches to fill it).</summary>
        public static RectTransform Build(Transform parent)
        {
            SailingSettings.Init();
            var root = UIKit.Rect("SettingsForm", parent); UIKit.Stretch(root);
            UIKit.VStack(root, 12);

            UIKit.Size(UIKit.Eyebrow(root, "Audio", UIKit.Accent).rectTransform, -1, 26);
            UIKit.MakeSlider(root, "Master volume", 0, 1, SailingSettings.MasterVolume, Pct, v => SailingSettings.MasterVolume = v);
            UIKit.MakeSlider(root, "Music", 0, 1, SailingSettings.MusicVolume, Pct, v => SailingSettings.MusicVolume = v);
            UIKit.MakeSlider(root, "Effects", 0, 1, SailingSettings.SfxVolume, Pct, v => SailingSettings.SfxVolume = v);

            UIKit.Size(UIKit.Eyebrow(root, "Graphics", UIKit.Accent).rectTransform, -1, 26);
            var names = new List<string>(QualitySettings.names);
            UIKit.MakeStepper(root, "Quality", names, SailingSettings.QualityLevel, i => SailingSettings.QualityLevel = i);
            UIKit.MakeStepper(root, "Anti-aliasing", new List<string> { "Off", "SMAA", "TAA" }, SailingSettings.AntiAliasing, i => SailingSettings.AntiAliasing = i);
            UIKit.MakeStepper(root, "Upscaling (DLSS)", new List<string> { "Off", "Quality", "Balanced", "Performance" }, SailingSettings.Upscaling, i => SailingSettings.Upscaling = i);

            UIKit.Size(UIKit.Eyebrow(root, "Camera & HUD", UIKit.Accent).rectTransform, -1, 26);
            UIKit.MakeSlider(root, "Camera sensitivity", 0.2f, 2f, SailingSettings.CameraSensitivity,
                v => v.ToString("0.00", CultureInfo.InvariantCulture) + "x", v => SailingSettings.CameraSensitivity = v);
            UIKit.MakeToggle(root, "Show control hints", SailingSettings.ShowControlHints, on => SailingSettings.ShowControlHints = on);
            return root;
        }

        /// <summary>Height the form needs, for sizing its host panel.</summary>
        public const float PreferredHeight = 26 * 3 + 62 * 6 + 54 + 46 + 12 * 10;
    }
}
