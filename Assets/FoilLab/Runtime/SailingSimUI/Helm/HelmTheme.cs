// HelmTheme.cs - design tokens for the Helm UI (menu, boat selector, venue selector, HUD). Three design languages share one
// token set so every screen is built once and re-skinned by swapping the theme:
//   Glass      - "Regatta Glass": dark frosted glass, hairlines, nautical cyan + amber, soft radii (flight-sim cockpit calm)
//   Broadcast  - SailGP / race-broadcast telemetry: near-black slabs, square cut, signal-yellow accent edge, condensed caps
//   ChartRoom  - nautical chart minimalism: warm chart-paper panels, navy ink, brass accent, serif display, thin rules
// The pick persists in PlayerPrefs ("foillab.ui.theme"); FOILLAB_UI_THEME=glass|broadcast|chartroom overrides it (captures).
using System;
using TMPro;
using UnityEngine;

namespace SailingSim.UI.Helm
{
    public enum HelmThemeId { Glass = 0, Broadcast = 1, ChartRoom = 2 }
    public enum HelmCorner { Round, Square }
    public enum HelmTextRole { Display, Title, Heading, Body, Label, Caption, Number, NumberLarge }

    public sealed class HelmTheme
    {
        public HelmThemeId Id; public string Name, Tagline;

        // colour
        public Color Scrim;          // full-screen vignette / gradient behind panels
        public Color Panel, PanelHi; // panel fill (alpha = glass), hovered / raised fill
        public Color Line, LineHi;   // hairline borders, focused border
        public Color Text, TextDim, TextFaint;
        public Color Accent, AccentInk, AccentSoft;   // primary accent, text drawn on it, 15 % tint fill
        public Color Accent2;        // secondary (amber / red / signal)
        public Color Good, Warn, Danger;

        // shape
        public HelmCorner Corner; public int Radius, RadiusSmall;
        public bool AccentEdge;      // a 3 px accent strip on the left of selected / key panels (Broadcast)
        public bool CapsLabels;      // labels / buttons upper-case
        public float LabelTracking;  // TMP characterSpacing for labels

        // type: OS font families tried in order (Windows ships Segoe UI, Bahnschrift, Consolas, Georgia), else Liberation Sans
        public string[] SansFamilies, DisplayFamilies, MonoFamilies;
        public FontStyles DisplayStyle = FontStyles.Bold;
        public float DisplaySize = 64, TitleSize = 40, HeadingSize = 24, BodySize = 18, LabelSize = 13, CaptionSize = 12, NumberSize = 22, NumberLargeSize = 96;
        public float MonoEm = 0.58f; // <mspace> width for tabular numerals in sans fonts

        // motion (unscaled seconds)
        public float Fast = 0.14f, Med = 0.24f, Slow = 0.38f;
        public float SlidePx = 24f;

        // ------------------------------------------------------------------ presets
        public static HelmTheme Create(HelmThemeId id)
        {
            switch (id)
            {
                case HelmThemeId.Broadcast: return new HelmTheme
                {
                    Id = id, Name = "Broadcast", Tagline = "Race-broadcast telemetry",
                    Scrim = new Color(0, 0, 0, 0.55f),
                    Panel = new Color(0.016f, 0.02f, 0.027f, 0.86f), PanelHi = new Color(0.075f, 0.085f, 0.105f, 0.94f),
                    Line = new Color(1, 1, 1, 0.085f), LineHi = Hex("#FFD21A"),
                    Text = Hex("#FFFFFF"), TextDim = Hex("#B4BAC2"), TextFaint = Hex("#6B727C"),
                    Accent = Hex("#FFD21A"), AccentInk = Hex("#0A0A0A"), AccentSoft = new Color(1f, 0.82f, 0.1f, 0.14f),
                    Accent2 = Hex("#FF3B3B"), Good = Hex("#29E07A"), Warn = Hex("#FF9F1A"), Danger = Hex("#FF3B3B"),
                    Corner = HelmCorner.Square, Radius = 0, RadiusSmall = 0, AccentEdge = true, CapsLabels = true, LabelTracking = 6f,
                    SansFamilies = new[] { "Bahnschrift", "Segoe UI", "Arial" },
                    DisplayFamilies = new[] { "Bahnschrift", "Segoe UI", "Arial" },
                    MonoFamilies = new[] { "Bahnschrift", "Consolas" },
                    DisplayStyle = FontStyles.Bold | FontStyles.Italic,
                    DisplaySize = 76, TitleSize = 46, HeadingSize = 26, NumberLargeSize = 110, MonoEm = 0.56f,
                    Fast = 0.10f, Med = 0.18f, Slow = 0.28f, SlidePx = 40f,
                };
                case HelmThemeId.ChartRoom: return new HelmTheme
                {
                    Id = id, Name = "Chart Room", Tagline = "Nautical chart minimalism",
                    Scrim = new Color(0.03f, 0.07f, 0.12f, 0.35f),
                    Panel = new Color(0.955f, 0.937f, 0.898f, 0.88f), PanelHi = new Color(1f, 0.985f, 0.95f, 0.96f),
                    Line = new Color(0.055f, 0.133f, 0.212f, 0.22f), LineHi = Hex("#B8862B"),
                    Text = Hex("#0E2236"), TextDim = Hex("#4A5C6E"), TextFaint = Hex("#8A97A3"),
                    Accent = Hex("#B8862B"), AccentInk = Hex("#FFF8EA"), AccentSoft = new Color(0.72f, 0.53f, 0.17f, 0.14f),
                    Accent2 = Hex("#C8402E"), Good = Hex("#2E7D5B"), Warn = Hex("#C77A1E"), Danger = Hex("#C8402E"),
                    Corner = HelmCorner.Round, Radius = 4, RadiusSmall = 3, AccentEdge = false, CapsLabels = true, LabelTracking = 4f,
                    SansFamilies = new[] { "Segoe UI", "Arial" },
                    DisplayFamilies = new[] { "Georgia", "Cambria", "Times New Roman" },
                    MonoFamilies = new[] { "Consolas", "Cascadia Mono", "Courier New" },
                    DisplayStyle = FontStyles.Normal,
                    DisplaySize = 66, TitleSize = 42, MonoEm = 0.6f,
                    Fast = 0.16f, Med = 0.28f, Slow = 0.42f, SlidePx = 16f,
                };
                default: return new HelmTheme
                {
                    Id = HelmThemeId.Glass, Name = "Regatta Glass", Tagline = "Frosted glass, nautical cyan",
                    Scrim = new Color(0.01f, 0.03f, 0.06f, 0.45f),
                    Panel = new Color(0.04f, 0.075f, 0.12f, 0.70f), PanelHi = new Color(0.09f, 0.15f, 0.23f, 0.82f),
                    Line = new Color(1, 1, 1, 0.14f), LineHi = Hex("#5FE3F5"),
                    Text = Hex("#F2F6FA"), TextDim = Hex("#93A6BC"), TextFaint = Hex("#5A6E86"),
                    Accent = Hex("#3FD8F0"), AccentInk = Hex("#032A33"), AccentSoft = new Color(0.25f, 0.85f, 0.94f, 0.14f),
                    Accent2 = Hex("#FFB547"), Good = Hex("#3DDC97"), Warn = Hex("#FFB547"), Danger = Hex("#FF5C6C"),
                    Corner = HelmCorner.Round, Radius = 14, RadiusSmall = 8, AccentEdge = false, CapsLabels = true, LabelTracking = 3.5f,
                    SansFamilies = new[] { "Segoe UI Variable Display", "Segoe UI", "Arial" },
                    DisplayFamilies = new[] { "Segoe UI Variable Display", "Segoe UI", "Arial" },
                    MonoFamilies = new[] { "Cascadia Mono", "Consolas" },
                    DisplayStyle = FontStyles.Bold,
                };
            }
        }

        // ------------------------------------------------------------------ current theme
        const string PrefKey = "foillab.ui.theme", MigrateKey = "foillab.ui.theme.broadcastDefault";
        static HelmTheme _current;
        public static event Action<HelmTheme> Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _current = null; Changed = null; _fonts = new TMP_FontAsset[3, 3]; }

        public static HelmTheme Current
        {
            get
            {
                if (_current != null) return _current;
                var env = Environment.GetEnvironmentVariable("FOILLAB_UI_THEME");
                HelmThemeId id;
                if (!string.IsNullOrEmpty(env) && TryParse(env, out id)) { }
                else
                {
                    // Broadcast is the house style (Grant's pick, 2026-12-20): move every older saved pick over to it once
                    if (PlayerPrefs.GetInt(MigrateKey, 0) == 0) { PlayerPrefs.SetInt(PrefKey, (int)HelmThemeId.Broadcast); PlayerPrefs.SetInt(MigrateKey, 1); PlayerPrefs.Save(); }
                    id = (HelmThemeId)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, (int)HelmThemeId.Broadcast), 0, 2);
                }
                return _current = Create(id);
            }
        }

        public static void Set(HelmThemeId id)
        {
            PlayerPrefs.SetInt(PrefKey, (int)id); PlayerPrefs.Save();
            _current = Create(id);
            Changed?.Invoke(_current);
        }

        public static bool TryParse(string s, out HelmThemeId id)
        {
            s = s.Trim().ToLowerInvariant().Replace(" ", "").Replace("-", "");
            if (s == "glass" || s == "regattaglass" || s == "0") { id = HelmThemeId.Glass; return true; }
            if (s == "broadcast" || s == "1") { id = HelmThemeId.Broadcast; return true; }
            if (s == "chartroom" || s == "chart" || s == "2") { id = HelmThemeId.ChartRoom; return true; }
            id = HelmThemeId.Glass; return false;
        }

        // ------------------------------------------------------------------ fonts (built once per theme x kind)
        static TMP_FontAsset[,] _fonts = new TMP_FontAsset[3, 3];
        public TMP_FontAsset SansFont => Font(0, SansFamilies);
        public TMP_FontAsset DisplayFont => Font(1, DisplayFamilies);
        public TMP_FontAsset MonoFont => Font(2, MonoFamilies);

        TMP_FontAsset Font(int kind, string[] families)
        {
            var f = _fonts[(int)Id, kind];
            if (f != null) return f;
            if (families != null)
                foreach (var fam in families)
                {
                    try { f = TMP_FontAsset.CreateFontAsset(fam, "Regular"); } catch { f = null; }
                    if (f != null) break;
                }
            if (f == null) f = UIKit.ResolvedFont;
            else
            {
                f.name = "Helm " + Name + " " + kind; f.hideFlags = HideFlags.HideAndDontSave;
                var fb = UIKit.ResolvedFont;   // missing glyphs (ā, arrows) fall back to the default face
                if (fb != null && fb != f) { if (f.fallbackFontAssetTable == null) f.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset>(); f.fallbackFontAssetTable.Add(fb); }
            }
            return _fonts[(int)Id, kind] = f;
        }

        public float SizeOf(HelmTextRole r)
        {
            switch (r)
            {
                case HelmTextRole.Display: return DisplaySize;
                case HelmTextRole.Title: return TitleSize;
                case HelmTextRole.Heading: return HeadingSize;
                case HelmTextRole.Label: return LabelSize;
                case HelmTextRole.Caption: return CaptionSize;
                case HelmTextRole.Number: return NumberSize;
                case HelmTextRole.NumberLarge: return NumberLargeSize;
                default: return BodySize;
            }
        }

        public static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }
        public static Color A(Color c, float a) { c.a = a; return c; }
    }
}
