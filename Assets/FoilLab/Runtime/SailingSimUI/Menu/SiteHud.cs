// SiteHud.cs - foil-lab's in-game UI (ui.js / style.css / menu.js) in uGUI, on the site's 1920x1080 canvas:
//   bottom-left dock     Menu, the camera buttons (Follow / Foil / Helm / Orbit) with the C key, the telemetry strip
//   right-hand panel     the collapsible "Foil Lab." controls (SiteHudPanel.cs; the host adds the sections)
//   top centre           the foil switcher and its blurb (Hobie only)
//   left / bottom        the takeoff demo's stage card and the toast line (SiteHudTop.cs)
// Like the rest of SailingSim.UI it knows nothing about the sim: everything comes through ISiteHudHost (the bridge's
// SiteHudHost wires it to SimRunner, ManualHelm, CameraRig and friends). H hides the whole HUD.
using System;
using SailingSim.UI.Helm;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SailingSim.UI
{
    /// <summary>One telemetry reading (ui.js setTelemetry). Angles in degrees, + = bow up / heeling to leeward.</summary>
    public struct SiteTelemetry
    {
        public float SpeedKt, RideCm, PitchDeg, RollDeg, LiftPct, RakeDeg, RudderDeg, WindKt, Puff, ShiftDeg, Flight;
        public bool Vent, AutoRake;
        /// <summary>Tiller load at the extension (N, + pushes toward larger RudderDeg); HasTiller false: the class has no tiller model, no bar.</summary>
        public float TillerN; public bool HasTiller;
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
        /// <summary>The top banner's two lines (venue / stage over wind and phase). Return the same string instances until the text changes:
        /// the HUD fades the banner in whenever either differs from last time. False = nothing to show.</summary>
        bool ReadBanner(ref string title, ref string detail);
    }

    public sealed partial class SiteHud : MonoBehaviour
    {
        public static readonly Color Track = new Color(237 / 255f, 232 / 255f, 220 / 255f, 0.16f), Wet = UIKit.Hex("#7FB2DE"), Solid = new Color(10 / 255f, 14 / 255f, 20 / 255f, 0.92f);
        // style.css --glass, a hover tint, --warn, --bad
        public static readonly Color Glass = new Color(12 / 255f, 18 / 255f, 26 / 255f, 0.55f), GlassHot = new Color(24 / 255f, 32 / 255f, 44 / 255f, 0.7f),
                                     Warn = UIKit.Hex("#C9973F"), Bad = UIKit.Hex("#FF6B5B");
        const float Edge = 16f, PanelW = 340f;

        const string DevPref = "foillab.hud.dev";

        ISiteHudHost _host;
        HelmTheme _th;
        // canvas split: _canvas (root) holds only static chrome (menu button, camera group, telemetry plate + captions, hint); each nested
        // canvas below rebuilds on its own, so a number changing never re-batches the static chrome and the dev panel never touches the numbers.
        Canvas _canvas; RectTransform _root; CanvasGroup _group;
        RectTransform _cvTop, _cvPanel, _cvNotes, _cvBanner, _cvOverlay;
        SiteHudBanner _banner; string _bannerTitle, _bannerDetail;
        bool _visible = true, _dev, _flagsOn = true; float _slowAt, _panelSlowAt;

        public ISiteHudHost Host => _host;
        public bool Visible => _visible;
        /// <summary>Hide every piece of UI for clean footage (the Hide UI button); H brings it back.</summary>
        public void HideAll() { _visible = false; SailingSim.UI.UiVisibility.Hidden = true; }
        void OnDestroy() { SailingSim.UI.UiVisibility.Hidden = false; }
        /// <summary>The dev group (right panel, foil switcher, camera buttons), toggled with ` (backquote; Tab is first-person / deck walk).</summary>
        public bool DevShown => _dev;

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
            _th = HelmTheme.Current;
            _canvas = UIKit.MakeCanvas("SiteHudCanvas", 6); _canvas.transform.SetParent(transform, false);
            _root = UIKit.Rect("Root", _canvas.transform); UIKit.Stretch(_root);
            _group = UIKit.Group(_root);
            _dev = PlayerPrefs.GetInt(DevPref, 0) != 0;
            BuildDock();                 // static chrome + the telemetry plate (its numbers sit on nested canvases)
            _cvTop = (RectTransform)HelmKit.NestedCanvas(_root, "Top").transform; BuildTop();
            _cvPanel = (RectTransform)HelmKit.NestedCanvas(_root, "PanelCanvas").transform; BuildPanel();
            _cvNotes = (RectTransform)HelmKit.NestedCanvas(_root, "Notes").transform; BuildToast();
            _cvBanner = (RectTransform)HelmKit.NestedCanvas(_root, "Banner").transform; _banner = new SiteHudBanner(_cvBanner, _th);
            _cvOverlay = (RectTransform)HelmKit.NestedCanvas(_root, "Overlay").transform;   // last = drawn on top: select lists open here
            ApplyDev();
        }

        void ApplyDev()
        {
            _cams.gameObject.SetActive(_dev);
            _cvTop.gameObject.SetActive(_dev);
            _cvPanel.gameObject.SetActive(_dev);
            _slowAt = _panelSlowAt = 0; _dockKey = -1;   // refresh everything the moment the group shows
        }

        void SetDev(bool on)
        {
            if (_dev == on) return;
            _dev = on; PlayerPrefs.SetInt(DevPref, on ? 1 : 0);
            ApplyDev();
        }

        void Update()
        {
            if (UIInput.WasPressed(UIKey.H)) _visible = !_visible;
            SailingSim.UI.UiVisibility.Hidden = !_visible;   // IMGUI overlays follow the same switch
            var kb = Keyboard.current;
            if (_visible && kb != null && kb.backquoteKey.wasPressedThisFrame) SetDev(!_dev);

            float target = _visible ? 1f : 0f;
            if (_group.alpha != target)
            {
                _group.alpha = Mathf.MoveTowards(_group.alpha, target, Time.unscaledDeltaTime / 0.25f);
                if (_group.alpha > 0 && !_canvas.enabled) _canvas.enabled = true;
            }
            if (_flagsOn != _visible) { _flagsOn = _visible; _group.blocksRaycasts = _group.interactable = _visible; }
            if (_group.alpha <= 0f && !_visible)
            {
                if (_canvas.enabled) _canvas.enabled = false;   // fully hidden: no rebuilds, no draw, no work below
                return;
            }
            if (_host == null) return;

            float now = Time.unscaledTime;
            bool slow = now >= _slowAt;
            if (slow) _slowAt = now + 0.1f;   // ui.js feeds the strip every 100 ms
            UpdateDock(slow);
            if (_dev)
            {
                bool pslow = now >= _panelSlowAt;
                if (pslow) _panelSlowAt = now + 0.25f;   // panel rows and status lines: 4 Hz is plenty
                UpdatePanel(pslow);
                UpdateTop(pslow);
            }
            if (slow) PollBanner();
            _banner.Tick(now);
            UpdateCard();
            UpdateToast();
        }

        void PollBanner()
        {
            string t = _bannerTitle, d = _bannerDetail;
            if (!_host.ReadBanner(ref t, ref d)) return;
            if (t != _bannerTitle || d != _bannerDetail) { _bannerTitle = t; _bannerDetail = d; _banner.Show(t, d, Time.unscaledTime); }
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

        internal static void SetCol(Graphic g, Color c) { if (g.color != c) g.color = c; }

        /// <summary>Centre a fixed-size child (an icon) at (x, y) from its parent's top-left corner.</summary>
        static void CentreAt(RectTransform rt, float x, float y)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, -y);
        }
    }
}
