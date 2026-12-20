// SettingsPanelView.cs - the settings form the pause overlay (and the legacy main menu) shows: one scrolling list.
//   Audio     master volume, effects (every boat sound), mute when the window is in the background
//   Display   window mode, vsync, frame cap, quality level, anti-aliasing, upscaling
//   Camera    chase and helm field of view, look sensitivity, invert Y, camera shake
//   Controls  auto-sheet, realistic small-cat controls, native WASD, gamepad rumble
// Audio, quality, AA and upscaling go through SailingSettings. The rest are the game's own options (FoilLab.Runtime FoilLabSettings,
// PlayerPrefs "foillab.opt.*"): this assembly cannot reference that one, so it writes the same keys and calls
// SailingSettings.ApplyGameOptions, which the runtime sets at boot (GameOptionsBridge) to push them to the engine and the camera.
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public static class SettingsPanelView
    {
        const string O = "foillab.opt.";
        static readonly int[] Caps = { 0, 30, 60, 90, 120, 144, 165, 240 };

        static string Pct(float v) => Mathf.RoundToInt(v * 100f).ToString(CultureInfo.InvariantCulture) + "%";
        static string Deg(float v) => Mathf.RoundToInt(v).ToString(CultureInfo.InvariantCulture) + "°";

        static bool GetB(string k, bool d) => PlayerPrefs.GetInt(O + k, d ? 1 : 0) == 1;
        static void SetB(string k, bool v) { PlayerPrefs.SetInt(O + k, v ? 1 : 0); Commit(k == "vsync" || k == "muteBg"); }
        static float GetF(string k, float d) => PlayerPrefs.GetFloat(O + k, d);
        static void SetF(string k, float v) { PlayerPrefs.SetFloat(O + k, v); Commit(false); }
        // camera and control options are read live by the game; only the display ones need the engine re-applied (a window reset)
        static void Commit(bool display) { PlayerPrefs.Save(); if (display) SailingSettings.ApplyGameOptions?.Invoke(); }

        /// <summary>Builds the form into <paramref name="parent"/> (which should have a fixed size; the list scrolls inside it).</summary>
        public static RectTransform Build(Transform parent)
        {
            SailingSettings.Init();
            var root = UIKit.Rect("SettingsForm", parent); UIKit.Stretch(root);
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 40f;
            var view = UIKit.Rect("Viewport", root); UIKit.Stretch(view); view.gameObject.AddComponent<RectMask2D>();
            var hit = view.gameObject.AddComponent<Image>(); hit.color = UIKit.Clear;   // wheel and drag over the gaps too
            var list = UIKit.Rect("List", view);
            list.anchorMin = new Vector2(0, 1); list.anchorMax = new Vector2(1, 1); list.pivot = new Vector2(0.5f, 1); list.sizeDelta = Vector2.zero;
            UIKit.VStack(list, 12, 0, 0, 16, 12);
            list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = view; scroll.content = list;

            Head(list, "Audio");
            UIKit.MakeSlider(list, "Master volume", 0, 1, SailingSettings.MasterVolume, Pct, v => SailingSettings.MasterVolume = v);
            UIKit.MakeSlider(list, "Effects", 0, 1, SailingSettings.SfxVolume, Pct, v => SailingSettings.SfxVolume = v);
            UIKit.MakeToggle(list, "Mute in background", GetB("muteBg", true), on => SetB("muteBg", on));

            Head(list, "Display");
            UIKit.MakeStepper(list, "Window", new List<string> { "Borderless", "Fullscreen", "Windowed" },
                Mathf.Clamp(PlayerPrefs.GetInt(O + "display", 0), 0, 2), i => { PlayerPrefs.SetInt(O + "display", i); Commit(true); });
            UIKit.MakeToggle(list, "VSync", GetB("vsync", false), on => SetB("vsync", on));
            var capNames = new List<string>(); foreach (var c in Caps) capNames.Add(c == 0 ? "Unlimited" : c + " fps");
            UIKit.MakeStepper(list, "Frame cap", capNames, Mathf.Max(0, System.Array.IndexOf(Caps, PlayerPrefs.GetInt(O + "fps", 120))),
                i => { PlayerPrefs.SetInt(O + "fps", Caps[i]); Commit(true); });
            UIKit.MakeStepper(list, "Quality", new List<string>(QualitySettings.names), SailingSettings.QualityLevel, i => SailingSettings.QualityLevel = i);
            UIKit.MakeStepper(list, "Anti-aliasing", new List<string> { "Off", "SMAA", "TAA" }, SailingSettings.AntiAliasing, i => SailingSettings.AntiAliasing = i);
            UIKit.MakeStepper(list, "Upscaling (DLSS)", new List<string> { "Off", "Quality", "Balanced", "Performance" }, SailingSettings.Upscaling, i => SailingSettings.Upscaling = i);

            Head(list, "Camera");
            UIKit.MakeSlider(list, "Chase field of view", 25, 55, GetF("chaseFov", 32f), Deg, v => SetF("chaseFov", v), true);
            UIKit.MakeSlider(list, "Helm field of view", 35, 75, GetF("helmFov", 45f), Deg, v => SetF("helmFov", v), true);
            UIKit.MakeSlider(list, "Look sensitivity", 0.2f, 3f, GetF("look", 1f), v => v.ToString("0.0", CultureInfo.InvariantCulture) + "x", v => SetF("look", v));
            UIKit.MakeToggle(list, "Invert look", GetB("invY", false), on => SetB("invY", on));
            UIKit.MakeToggle(list, "Camera shake", GetB("camShake", true), on => SetB("camShake", on));

            Head(list, "Controls");
            UIKit.MakeToggle(list, "Auto-sheet (wheel trims around it)", GetB("autoSheet", true), on => SetB("autoSheet", on));
            UIKit.MakeToggle(list, "Realistic small-cat crew", GetB("realCtl", false), on => SetB("realCtl", on));
            UIKit.MakeToggle(list, "Native WASD on small cats", GetB("nativeWasd", false), on => SetB("nativeWasd", on));
            UIKit.MakeToggle(list, "Gamepad rumble", GetB("padRumble", true), on => SetB("padRumble", on));
            return root;
        }

        static void Head(RectTransform list, string text) => UIKit.Size(UIKit.Eyebrow(list, text, UIKit.Accent).rectTransform, -1, 26);

        /// <summary>Height the legacy main menu sizes its host to (the list scrolls inside whatever it gets).</summary>
        public const float PreferredHeight = 26 * 3 + 62 * 6 + 54 + 46 + 12 * 10;
    }
}
