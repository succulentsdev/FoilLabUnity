// FoilLabSettings.cs — the player's options (display mode, resolution, VSync, frame cap, volume, camera), kept in
// PlayerPrefs and applied once before the first scene loads, then again whenever the options screen changes them.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class FoilLabSettings
    {
        const string P = "foillab.opt.";
        public enum Display { Borderless, Exclusive, Windowed }
        public static readonly int[] FrameCaps = { 0, 30, 60, 90, 120, 144, 165, 240 };   // 0 = unlimited

        public static Display Mode { get => (Display)PlayerPrefs.GetInt(P + "display", 0); set => PlayerPrefs.SetInt(P + "display", (int)value); }
        public static int Width { get => PlayerPrefs.GetInt(P + "w", 0); set => PlayerPrefs.SetInt(P + "w", value); }
        public static int Height { get => PlayerPrefs.GetInt(P + "h", 0); set => PlayerPrefs.SetInt(P + "h", value); }
        public static bool VSync { get => PlayerPrefs.GetInt(P + "vsync", 0) == 1; set => PlayerPrefs.SetInt(P + "vsync", value ? 1 : 0); }
        public static int FrameCap { get => PlayerPrefs.GetInt(P + "fps", 0); set => PlayerPrefs.SetInt(P + "fps", value); }
        public static float Volume { get => PlayerPrefs.GetFloat(P + "vol", 0.8f); set => PlayerPrefs.SetFloat(P + "vol", Mathf.Clamp01(value)); }
        public static bool MuteUnfocused { get => PlayerPrefs.GetInt(P + "muteBg", 1) == 1; set => PlayerPrefs.SetInt(P + "muteBg", value ? 1 : 0); }
        public static float LookSensitivity { get => PlayerPrefs.GetFloat(P + "look", 1f); set => PlayerPrefs.SetFloat(P + "look", Mathf.Clamp(value, 0.2f, 3f)); }
        /// <summary>Chase camera vertical FOV (deg). Narrower = a longer lens: the skyline fills more of the screen; the camera pulls back to keep the boat framed.</summary>
        public static float ChaseFov { get => PlayerPrefs.GetFloat(P + "chaseFov", 32f); set => PlayerPrefs.SetFloat(P + "chaseFov", Mathf.Clamp(value, 25f, 55f)); }
        /// <summary>Helm (first person) vertical FOV (deg). The Rail view keeps its own wide lens.</summary>
        public static float HelmFov { get => PlayerPrefs.GetFloat(P + "helmFov", 45f); set => PlayerPrefs.SetFloat(P + "helmFov", Mathf.Clamp(value, 35f, 75f)); }
        public static bool InvertY { get => PlayerPrefs.GetInt(P + "invY", 0) == 1; set => PlayerPrefs.SetInt(P + "invY", value ? 1 : 0); }
        public static bool ShowHud { get => PlayerPrefs.GetInt(P + "hud", 1) == 1; set => PlayerPrefs.SetInt(P + "hud", value ? 1 : 0); }
        public static bool CameraShake { get => PlayerPrefs.GetInt(P + "camShake", 1) == 1; set => PlayerPrefs.SetInt(P + "camShake", value ? 1 : 0); }
        /// <summary>Mouse steering moves the tiller (push / pull: the tiller goes the way the mouse goes, so the bow goes the other way). Off (default): direct heading, the bow goes the way the mouse goes.</summary>
        /// <summary>Gamepad rumble: slams, and a low buzz that follows the load on the tiller.</summary>
        public static bool PadRumble { get => PlayerPrefs.GetInt(P + "padRumble", 1) == 1; set => PlayerPrefs.SetInt(P + "padRumble", value ? 1 : 0); }
        public static bool RealisticTiller { get => PlayerPrefs.GetInt(P + "realTiller", 0) == 1; set => PlayerPrefs.SetInt(P + "realTiller", value ? 1 : 0); }
        public static bool SeenControls { get => PlayerPrefs.GetInt(P + "seenControls", 0) == 1; set => PlayerPrefs.SetInt(P + "seenControls", value ? 1 : 0); }

        /// <summary>Distinct resolutions the main display offers, largest first.</summary>
        public static List<Vector2Int> Resolutions()
        {
            var seen = new HashSet<Vector2Int>(); var list = new List<Vector2Int>();
            foreach (var r in Screen.resolutions) { var v = new Vector2Int(r.width, r.height); if (v.x >= 800 && seen.Add(v)) list.Add(v); }
            if (list.Count == 0) list.Add(new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height));
            list.Sort((a, b) => b.x != a.x ? b.x.CompareTo(a.x) : b.y.CompareTo(a.y));
            return list;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            // Dec 2026: the frame rate is uncapped by default (VSync off, no cap) so the FPS counter shows what the game
            // can really do. Older installs saved VSync on (the old default); clear that once. The Options screen can
            // still turn VSync or a cap back on, and that choice then sticks.
            if (PlayerPrefs.GetInt(P + "uncapped1", 0) == 0)
            {
                VSync = false; FrameCap = 0;
                PlayerPrefs.SetInt(P + "uncapped1", 1); PlayerPrefs.Save();
            }
            Apply(Application.isEditor);
            Application.focusChanged += f => { if (MuteUnfocused) AudioListener.volume = f ? Volume : 0f; };
        }

        /// <summary>Push the stored options to the engine. skipDisplay: leave the window alone (the editor's Game view).</summary>
        public static void Apply(bool skipDisplay = false)
        {
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync || FrameCap <= 0 ? -1 : FrameCap;
            AudioListener.volume = Volume;
            if (skipDisplay) return;
            var mode = Mode == Display.Exclusive ? FullScreenMode.ExclusiveFullScreen : Mode == Display.Windowed ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
            int w = Width, h = Height;
            if (w <= 0 || h <= 0) { w = Screen.currentResolution.width; h = Screen.currentResolution.height; if (mode == FullScreenMode.Windowed) { w = w * 3 / 4; h = h * 3 / 4; } }
            Screen.SetResolution(w, h, mode);
        }

        public static void Save() { PlayerPrefs.Save(); Apply(Application.isEditor); }
    }
}
