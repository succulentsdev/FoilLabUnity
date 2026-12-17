// HelmMenu.cs - the Helm UI shell: one overlay canvas, persistent chrome (wordmark, tabs, key hints, loadout summary), a content
// area that hosts one IHelmScreen per page (each on its own nested canvas so a screen never dirties the chrome), page transitions,
// back-stack, theme switching (F8) and the launch fade. Everything is built in code from HelmTheme tokens; a theme change rebuilds
// the whole canvas on the next frame. Nothing here allocates per frame: the summary string is rebuilt only when the pick changes.
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SailingSim.UI.Helm
{
    /// <summary>Display strings for the launch pick (shared by the chrome summary and the Home setup card).</summary>
    public static class HelmMenuText
    {
        public static string TimeName(TimeOfDayPick t) => t == TimeOfDayPick.Sunrise ? "Sunrise" : t == TimeOfDayPick.Sunset ? "Sunset" : "Midday";

        /// <summary>False for calm glass (no wind figure to show).</summary>
        public static bool TryWindKt(HelmLaunch p, out float kt)
        {
            switch (p.Sea)
            {
                case SeaStatePick.Breeze15: kt = 15; return true;
                case SeaStatePick.Strong25: kt = 25; return true;
                case SeaStatePick.Custom: kt = Mathf.Round(p.CustomWindKt); return true;
                default: kt = 0; return false;
            }
        }

        public static string WindName(HelmLaunch p) => TryWindKt(p, out var kt) ? ((int)kt).ToString() + " kt" : "Calm";

        public static string BoatName(IHelmBackend b, HelmLaunch p) => b.Boats != null && p.Boat >= 0 && p.Boat < b.Boats.Count ? b.Boats[p.Boat].Name : "-";
        public static string VenueName(IHelmBackend b, HelmLaunch p) => b.Venues != null && p.Venue >= 0 && p.Venue < b.Venues.Count ? b.Venues[p.Venue].Name : "-";

        public static string Summary(IHelmBackend b, HelmLaunch p) =>
            BoatName(b, p) + "  ·  " + VenueName(b, p) + "  ·  " + TimeName(p.Time) + "  ·  " + WindName(p);
    }

    public sealed class HelmMenu : MonoBehaviour, IHelmNavigator
    {
        static readonly string[] TabNames = { "Sail", "Boats", "Venues", "Conditions", "Settings" };

        IHelmBackend _backend; Func<HelmPage, IHelmScreen> _factory; HelmTheme _theme;
        HelmPage _page; readonly Stack<HelmPage> _history = new Stack<HelmPage>();
        readonly IHelmScreen[] _screens = new IHelmScreen[5];
        readonly Dictionary<IHelmScreen, CanvasGroup> _groups = new Dictionary<IHelmScreen, CanvasGroup>();

        Canvas _canvas; CanvasGroup _rootGroup; RectTransform _content;
        readonly HelmButton[] _tabs = new HelmButton[5]; readonly float[] _tabX = new float[5], _tabW = new float[5];
        RectTransform _underline; float _ulX, _ulW, _ulTX, _ulTW; bool _ulMoving;
        TextMeshProUGUI _status, _summary;
        CanvasGroup _launchGroup;

        bool _launching, _closing, _rebuild;
        HelmLaunch _lastPick; bool _havePick; float _pollT;

        public HelmPage Page => _page;

        // ------------------------------------------------------------------ creation
        public static HelmMenu Create(IHelmBackend backend, Func<HelmPage, IHelmScreen> screens, HelmPage start = HelmPage.Home)
        {
            var env = Environment.GetEnvironmentVariable("FOILLAB_UI_SCREEN");
            if (!string.IsNullOrEmpty(env)) start = ParsePage(env, start);
            var go = new GameObject("HelmMenu");
            var m = go.AddComponent<HelmMenu>();
            m.Init(backend, screens, start);
            return m;
        }

        static HelmPage ParsePage(string s, HelmPage fallback)
        {
            switch (s.Trim().ToLowerInvariant())
            {
                case "home": case "sail": return HelmPage.Home;
                case "boats": case "boat": return HelmPage.Boats;
                case "venues": case "venue": case "maps": return HelmPage.Venues;
                case "conditions": case "weather": return HelmPage.Conditions;
                case "settings": return HelmPage.Settings;
            }
            return fallback;
        }

        void Init(IHelmBackend backend, Func<HelmPage, IHelmScreen> screens, HelmPage start)
        {
            _backend = backend; _factory = screens; _page = start;
            UIInput.EnsureEventSystem();
            HelmTheme.Changed += OnThemeChanged;
            BuildAll();
            ShowPage(start, start, true);
        }

        void OnDestroy() { HelmTheme.Changed -= OnThemeChanged; }
        void OnThemeChanged(HelmTheme t) { _rebuild = true; }

        // ------------------------------------------------------------------ build
        void BuildAll()
        {
            _theme = HelmTheme.Current;
            var t = _theme;
            _canvas = HelmKit.Canvas("HelmMenu Canvas", 20);
            _canvas.transform.SetParent(transform, false);
            var root = (RectTransform)_canvas.transform;
            _rootGroup = UIKit.Group(root);

            HelmKit.Scrim(root, t);
            _content = HelmKit.Rect(root, "Content"); UIKit.Stretch(_content);

            var chrome = (RectTransform)HelmKit.NestedCanvas(root, "Chrome").transform;
            BuildChrome(chrome, t);
            var dyn = (RectTransform)HelmKit.NestedCanvas(root, "Dynamic").transform;
            BuildDynamic(dyn, t);

            var fade = HelmKit.NestedCanvas(root, "Launch Fade");
            var fadeRt = (RectTransform)fade.transform;
            var fadeImg = UIKit.Img(fadeRt, "Fill", null, t.Id == HelmThemeId.ChartRoom ? HelmTheme.A(t.Panel, 1f) : Color.black, false, true);
            UIKit.Stretch(fadeImg.rectTransform);
            _launchGroup = fadeRt.gameObject.AddComponent<CanvasGroup>();
            _launchGroup.alpha = 0; _launchGroup.blocksRaycasts = false; _launchGroup.interactable = false;
            fadeRt.gameObject.SetActive(false);
        }

        void BuildChrome(RectTransform c, HelmTheme t)
        {
            // bars
            Color bar = t.Id == HelmThemeId.Glass ? HelmTheme.A(t.Panel, t.Panel.a * 0.55f) : t.Panel;
            var top = HelmKit.Fill(c, "Top Bar", bar); SiteKit.At(top.rectTransform, 0, 0, 1920, 96);
            var bot = HelmKit.Fill(c, "Bottom Bar", bar); SiteKit.At(bot.rectTransform, 0, 1008, 1920, 72);
            var r1 = HelmKit.Fill(c, "Rule Top", t.Line); SiteKit.At(r1.rectTransform, 0, 96, 1920, 1);
            var r2 = HelmKit.Fill(c, "Rule Bottom", t.Line); SiteKit.At(r2.rectTransform, 0, 1008, 1920, 1);

            // wordmark + motif
            float mx = 64;
            switch (t.Id)
            {
                case HelmThemeId.Broadcast:
                {
                    var m = HelmKit.Fill(c, "Motif", t.Accent); SiteKit.At(m.rectTransform, mx, 33, 8, 30);
                    break;
                }
                case HelmThemeId.ChartRoom:
                {
                    var m = HelmKit.Fill(c, "Motif", t.Accent); SiteKit.At(m.rectTransform, mx + 2, 42, 12, 12);
                    m.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                    break;
                }
                default:
                {
                    var m = UIKit.Img(c, "Motif", UIKit.Circle(), t.Accent, false); SiteKit.At(m.rectTransform, mx, 42, 12, 12);
                    var ring = UIKit.Img(c, "Motif Ring", UIKit.Ring(10), HelmTheme.A(t.Accent, 0.45f), false); SiteKit.At(ring.rectTransform, mx - 5, 37, 22, 22);
                    break;
                }
            }
            var word = HelmKit.Text(c, "FOIL LAB", HelmTextRole.Display, t, null, TextAlignmentOptions.MidlineLeft, "Wordmark");
            word.fontSize = t.Id == HelmThemeId.Broadcast ? 28 : 24; word.characterSpacing = t.Id == HelmThemeId.Broadcast ? 6 : 10;
            SiteKit.At(word.rectTransform, mx + 28, 28, 320, 40);

            // tabs, centred
            float total = 0; const float gap = 4;
            for (int i = 0; i < 5; i++)
            {
                int k = i; var page = (HelmPage)i;
                var b = HelmKit.Button(c, "Tab " + TabNames[i], TabNames[i], HelmKit.ButtonKind.Ghost, t, () => Go(page), 15);
                float w = Mathf.Max(96, b.Label.GetPreferredValues(b.Label.text, 1000, 44).x + 40);
                _tabs[i] = b; _tabW[i] = w; total += w + (i < 4 ? gap : 0);
            }
            float x = (1920 - total) * 0.5f;
            for (int i = 0; i < 5; i++)
            {
                SiteKit.At((RectTransform)_tabs[i].transform, x, 26, _tabW[i], 44);
                _tabX[i] = x + 20; _tabW[i] -= 40; x += _tabW[i] + 40 + gap;
            }

            // key hints, right aligned
            string[,] hints = { { "Esc", "Back" }, { "Q / E", "Tabs" }, { "Enter", "Select" }, { "F8", "Theme" } };
            int n = hints.GetLength(0);
            var chips = new RectTransform[n]; var caps = new TextMeshProUGUI[n]; var labs = new TextMeshProUGUI[n];
            var cw = new float[n]; var lw = new float[n]; float sum = 0;
            for (int i = 0; i < n; i++)
            {
                var chip = HelmKit.Panel(c, "Key " + hints[i, 0], t, true, false);
                chips[i] = chip.rectTransform;
                caps[i] = HelmKit.Text(chip.transform, hints[i, 0], HelmTextRole.Caption, t, t.Text, TextAlignmentOptions.Center, "Key");
                caps[i].fontStyle = FontStyles.Bold;
                labs[i] = HelmKit.Text(c, hints[i, 1], HelmTextRole.Caption, t, t.TextDim, TextAlignmentOptions.MidlineLeft, "Hint");
                cw[i] = Mathf.Max(28, caps[i].GetPreferredValues(caps[i].text, 1000, 24).x + 18);
                lw[i] = labs[i].GetPreferredValues(labs[i].text, 1000, 24).x + 4;
                sum += cw[i] + 8 + lw[i] + (i < n - 1 ? 28 : 0);
            }
            float hx = 1920 - 64 - sum;
            for (int i = 0; i < n; i++)
            {
                SiteKit.At(chips[i], hx, 1032, cw[i], 24); UIKit.Stretch(caps[i].rectTransform);
                SiteKit.At(labs[i].rectTransform, hx + cw[i] + 8, 1032, lw[i], 24);
                hx += cw[i] + 8 + lw[i] + 28;
            }
            var loadout = HelmKit.Text(c, "Loadout", HelmTextRole.Caption, t, t.TextFaint, TextAlignmentOptions.MidlineLeft, "Loadout Label");
            SiteKit.At(loadout.rectTransform, 64, 1032, 100, 24);
        }

        void BuildDynamic(RectTransform d, HelmTheme t)
        {
            var ul = HelmKit.Fill(d, "Tab Underline", t.Accent);
            _underline = ul.rectTransform; SiteKit.At(_underline, 0, 68, 10, 2);
            _status = HelmKit.Text(d, "", HelmTextRole.Caption, t, t.TextDim, TextAlignmentOptions.MidlineRight, "Status");
            SiteKit.At(_status.rectTransform, 1856 - 520, 36, 520, 24);
            _summary = HelmKit.Text(d, "", HelmTextRole.Body, t, t.Text, TextAlignmentOptions.MidlineLeft, "Summary");
            _summary.fontSize = 16; SiteKit.At(_summary.rectTransform, 160, 1030, 900, 28);
            _havePick = false; RefreshSummary(true);
        }

        // ------------------------------------------------------------------ screens
        CanvasGroup Ensure(HelmPage p, out IHelmScreen s)
        {
            s = _screens[(int)p];
            if (s == null) { s = _factory != null ? _factory(p) : null; _screens[(int)p] = s; }
            if (s == null) return null;
            if (_groups.TryGetValue(s, out var g)) return g;
            var nc = HelmKit.NestedCanvas(_content, string.IsNullOrEmpty(s.Title) ? p.ToString() : s.Title);
            g = nc.gameObject.AddComponent<CanvasGroup>();
            s.Build((RectTransform)nc.transform, _backend, _theme, this);
            nc.gameObject.SetActive(false); g.alpha = 0;
            _groups[s] = g;
            return g;
        }

        static HelmCameraShot ShotFor(HelmPage p)
        {
            switch (p)
            {
                case HelmPage.Boats: return HelmCameraShot.BoatHero;
                case HelmPage.Venues: case HelmPage.Conditions: return HelmCameraShot.Venue;
                default: return HelmCameraShot.Home;
            }
        }

        void ShowPage(HelmPage from, HelmPage to, bool first)
        {
            var gTo = Ensure(to, out var sTo);
            IHelmScreen sFrom = null; CanvasGroup gFrom = null;
            if (!first) { sFrom = _screens[(int)from]; if (sFrom != null) _groups.TryGetValue(sFrom, out gFrom); }
            float slide = _theme.SlidePx; int dir = to >= from ? 1 : -1;
            if (sFrom != null) sFrom.OnHide();
            if (sFrom != null && sFrom != sTo && gFrom != null) UIAnimator.Dismiss(gFrom, new Vector2(-dir * slide, 0), _theme.Fast);
            if (sTo != null)
            {
                var pa = sTo as IHelmPageAware; if (pa != null) pa.OnPage(to);
                sTo.OnShow();
                if (sFrom != sTo && gTo != null) UIAnimator.Present(gTo, new Vector2(dir * slide, 0), _theme.Med, first ? 0.06f : 0.04f);
            }
            _backend.SetCameraShot(ShotFor(to));
            for (int i = 0; i < 5; i++) _tabs[i].Selected = i == (int)to;
            _ulTX = _tabX[(int)to]; _ulTW = _tabW[(int)to];
            if (first) { _ulX = _ulTX; _ulW = _ulTW; ApplyUnderline(); } else _ulMoving = true;
            RefreshSummary(true);
        }

        // ------------------------------------------------------------------ navigation
        public void Go(HelmPage page)
        {
            if (_launching || _closing || page == _page) return;
            if (_history.Count > 32) _history.Clear();
            _history.Push(_page);
            var from = _page; _page = page; ShowPage(from, page, false);
        }

        public void Back()
        {
            if (_launching || _closing) return;
            HelmPage to;
            if (_history.Count > 0) to = _history.Pop();
            else if (_page != HelmPage.Home) to = HelmPage.Home;
            else return;
            if (to == _page) return;
            var from = _page; _page = to; ShowPage(from, to, false);
        }

        public void Launch()
        {
            if (_launching || _closing) return;
            _launching = true;
            var g = _launchGroup;
            g.gameObject.SetActive(true); g.alpha = 0; g.blocksRaycasts = true; g.interactable = true;
            UIAnimator.Value(this, UIAnimator.ChUser, 0f, 1f, _theme.Slow, a => g.alpha = a, UIAnimator.EaseInOut, () =>
            {
                _backend.Launch(_backend.Pick);
                if (this != null) Close();
            });
        }

        public void Close()
        {
            if (_closing) return;
            _closing = true;
            UIAnimator.Fade(_rootGroup, 0f, _theme.Med, 0f, () => { if (this != null) Destroy(gameObject); });
        }

        // ------------------------------------------------------------------ summary
        void RefreshSummary(bool force)
        {
            if (_backend == null) return;   // a script reload in Play drops the backend reference
            var p = _backend.Pick;
            bool same = _havePick && p.Boat == _lastPick.Boat && p.Venue == _lastPick.Venue && p.Time == _lastPick.Time
                && p.Sea == _lastPick.Sea && p.CustomWindKt == _lastPick.CustomWindKt;
            if (same && !force) return;
            _lastPick = p; _havePick = true;
            if (_summary == null) return;
            _summary.text = HelmMenuText.Summary(_backend, p);
            _status.text = (HelmMenuText.BoatName(_backend, p) + "  ·  " + HelmMenuText.VenueName(_backend, p)).ToUpperInvariant();
        }

        // ------------------------------------------------------------------ per-frame
        void Update()
        {
            if (_rebuild) { _rebuild = false; DoRebuild(); }
            if (_closing || _canvas == null || _backend == null || _theme == null) return;

            if (_ulMoving)
            {
                float k = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 14f);
                _ulX = Mathf.Lerp(_ulX, _ulTX, k); _ulW = Mathf.Lerp(_ulW, _ulTW, k);
                if (Mathf.Abs(_ulX - _ulTX) < 0.25f && Mathf.Abs(_ulW - _ulTW) < 0.25f) { _ulX = _ulTX; _ulW = _ulTW; _ulMoving = false; }
                ApplyUnderline();
            }
            if (_launching) return;

            bool back, prev, next, theme;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var pad = Gamepad.current;
            back = (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            prev = (kb != null && kb.qKey.wasPressedThisFrame) || (pad != null && pad.leftShoulder.wasPressedThisFrame);
            next = (kb != null && kb.eKey.wasPressedThisFrame) || (pad != null && pad.rightShoulder.wasPressedThisFrame);
            theme = kb != null && kb.f8Key.wasPressedThisFrame;
#else
            back = Input.GetKeyDown(KeyCode.Escape); prev = Input.GetKeyDown(KeyCode.Q); next = Input.GetKeyDown(KeyCode.E); theme = Input.GetKeyDown(KeyCode.F8);
#endif
            if (back) Back();
            else if (prev) Go((HelmPage)(((int)_page + 4) % 5));
            else if (next) Go((HelmPage)(((int)_page + 1) % 5));
            if (theme) HelmTheme.Set((HelmThemeId)(((int)HelmTheme.Current.Id + 1) % 3));

            _pollT -= Time.unscaledDeltaTime;
            if (_pollT <= 0f) { _pollT = 0.25f; RefreshSummary(false); }
        }

        void ApplyUnderline()
        {
            var pos = new Vector2(_ulX, -68); var size = new Vector2(_ulW, 2);
            if (_underline.anchoredPosition != pos) _underline.anchoredPosition = pos;
            if (_underline.sizeDelta != size) _underline.sizeDelta = size;
        }

        void DoRebuild()
        {
            var cur = _screens[(int)_page]; if (cur != null) cur.OnHide();
            if (_canvas != null) Destroy(_canvas.gameObject);
            _groups.Clear(); Array.Clear(_screens, 0, _screens.Length);
            UIAnimator.Cancel(this, UIAnimator.ChUser);
            _launching = false; _ulMoving = false; _havePick = false;
            BuildAll();
            ShowPage(_page, _page, true);
        }
    }
}
