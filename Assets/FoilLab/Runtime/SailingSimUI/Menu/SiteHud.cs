// SiteHud.cs - foil-lab's in-game UI (ui.js / style.css / menu.js) in uGUI, on the site's 1920x1080 canvas:
//   bottom-left dock     Menu, the camera buttons (Follow / Foil / Helm / Orbit) with the C key, the telemetry strip
//   right-hand panel     the collapsible "Foil Lab." controls (SiteHudPanel.cs; the host adds the sections)
//   top centre           the foil switcher and its blurb (Hobie only)
//   left / bottom        the takeoff demo's stage card and the toast line (SiteHudTop.cs)
// Like the rest of SailingSim.UI it knows nothing about the sim: everything comes through ISiteHudHost (the bridge's
// SiteHudHost wires it to SimRunner, ManualHelm, CameraRig and friends). H hides the whole HUD.
using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    /// <summary>One telemetry reading (ui.js setTelemetry). Angles in degrees, + = bow up / heeling to leeward.</summary>
    public struct SiteTelemetry
    {
        public float SpeedKt, RideCm, PitchDeg, RollDeg, LiftPct, RakeDeg, RudderDeg, WindKt, Puff, ShiftDeg, Flight;
        public bool Vent, AutoRake;
    }

    /// <summary>What SiteHud needs from the game. Called from Update; keep the getters cheap.</summary>
    public interface ISiteHudHost
    {
        bool ReadTelemetry(ref SiteTelemetry t);
        /// <summary>The panel's eyebrow, e.g. "Hobie 14 Turbo".</summary>
        string BoatName { get; }
        /// <summary>follow / bow / fpv / orbit; anything else (an intro shot, Low Water) lights no button.</summary>
        string Camera { get; }
        void SetCamera(string id);
        void OpenMenu();
        /// <summary>The foil switcher and the panel's Foil design row only apply to the Hobie.</summary>
        bool HasFoilChoice { get; }
        /// <summary>0..3 = J, Z, T, N.</summary>
        int Foil { get; }
        void SetFoil(int index);
        string FoilName(int index);
        string FoilBlurb(int index);
        /// <summary>null when you sail, "auto" on the autopilot loop, "demo" while the takeoff demo drives.</summary>
        string Driven { get; }
        /// <summary>The collapsed pill's summary, e.g. "14.0 kt · J foil".</summary>
        string Summary { get; }
    }

    public sealed partial class SiteHud : MonoBehaviour
    {
        public static readonly Color Track = new Color(237 / 255f, 232 / 255f, 220 / 255f, 0.16f), Wet = UIKit.Hex("#7FB2DE"), Solid = new Color(10 / 255f, 14 / 255f, 20 / 255f, 0.92f);
        // style.css --glass, a hover tint, --warn, --bad
        public static readonly Color Glass = new Color(12 / 255f, 18 / 255f, 26 / 255f, 0.55f), GlassHot = new Color(24 / 255f, 32 / 255f, 44 / 255f, 0.7f),
                                     Warn = UIKit.Hex("#C9973F"), Bad = UIKit.Hex("#FF6B5B");
        const float Edge = 16f, PanelW = 340f;

        ISiteHudHost _host;
        Canvas _canvas; RectTransform _root; CanvasGroup _group;
        bool _visible = true; float _slowAt;

        public ISiteHudHost Host => _host;
        public bool Visible => _visible;

        /// <summary>Zero-setup entry (as SailingHUDController.Create): builds the HUD for a host. Add the panel's sections
        /// afterwards with Section / Seg / Range / Pick / Note / DemoRow.</summary>
        public static SiteHud Create(Transform parent, ISiteHudHost host)
        {
            var go = new GameObject("SiteHud"); go.SetActive(false);
            if (parent != null) go.transform.SetParent(parent, false);
            var h = go.AddComponent<SiteHud>(); h._host = host;
            go.SetActive(true);
            return h;
        }

        void Awake()
        {
            SailingSettings.Init();
            UIInput.EnsureEventSystem();
            _canvas = UIKit.MakeCanvas("SiteHudCanvas", 6); _canvas.transform.SetParent(transform, false);
            _root = UIKit.Rect("Root", _canvas.transform); UIKit.Stretch(_root);
            _group = UIKit.Group(_root);
            BuildTop();
            BuildDock();
            BuildPanel();
            BuildToast();
        }

        void Update()
        {
            if (UIInput.WasPressed(UIKey.H)) _visible = !_visible;
            float a = Mathf.MoveTowards(_group.alpha, _visible ? 1f : 0f, Time.unscaledDeltaTime / 0.25f);
            if (a != _group.alpha) _group.alpha = a;
            _group.blocksRaycasts = _group.interactable = _visible;
            if (_host == null) return;

            bool slow = Time.unscaledTime >= _slowAt;
            if (slow) _slowAt = Time.unscaledTime + 0.1f;   // ui.js feeds the strip every 100 ms
            UpdateDock(slow);
            UpdatePanel(slow);
            UpdateTop(slow);
            UpdateToast();
        }

        // ------------------------------------------------------------------ shared helpers
        /// <summary>A rounded box whose 1 px border always exists (so a pressed state can light it).</summary>
        static Image Btn(Transform parent, string name, int radius, Color fill, Color border, out Image borderImg, bool raycast = true)
        {
            var b = SiteKit.Box(parent, name, radius, fill, Color.white, raycast);
            borderImg = b.transform.Find("Border").GetComponent<Image>();
            borderImg.color = border;
            return b;
        }

        static float TextW(TMPro.TMP_Text t, string s) => Mathf.Ceil(t.GetPreferredValues(s).x);

        static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        /// <summary>Centre a fixed-size child (an icon) at (x, y) from its parent's top-left corner.</summary>
        static void CentreAt(RectTransform rt, float x, float y)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, -y);
        }

        // ui.js signed / minus: U+2212 for negatives, no sign on a zero
        internal static string Signed(float v, int dp)
        {
            string r = Mathf.Abs(v).ToString(dp == 0 ? "0" : "0." + new string('0', dp), CultureInfo.InvariantCulture);
            if (Math.Round(Mathf.Abs(v), dp) == 0) return r;
            return (v > 0 ? "+" : "−") + r;
        }
        internal static string Minus(string s) => s.Replace("-", "−");
    }
}
