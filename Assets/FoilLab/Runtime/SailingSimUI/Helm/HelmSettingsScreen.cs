// HelmSettingsScreen.cs - settings page: vertical section list (GRAPHICS / AUDIO / CONTROLS / INTERFACE) on the left, a themed panel with
// the section's rows on the right (leaving the right-hand side clear for the boat). Includes a minimal themed slider, switch and the
// three theme preview tiles. Keyboard: Up/Down sections, Left/Right adjust the section's main control, Enter/Space toggles.
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SailingSim.UI.Helm
{
    public sealed class HelmSettingsScreen : IHelmScreen
    {
        public string Title => "Settings";

        static readonly string[] Sections = { "Graphics", "Audio", "Controls", "Interface" };
        const float PanelX = 400, PanelY = 150, PanelW = 760, PanelH = 800, InnerW = 680;

        IHelmBackend _b; HelmTheme _t; IHelmNavigator _nav;
        HelmListRow[] _rows; CanvasGroup[] _groups; TextMeshProUGUI _hdr; int _sec = -1;
        HelmPills _tiers; HelmSlider _volume; HelmSwitch _invert;

        public void Build(RectTransform root, IHelmBackend backend, HelmTheme theme, IHelmNavigator nav)
        {
            _b = backend; _t = theme; _nav = nav; var t = theme;

            var title = HelmKit.Text(root, "Settings", HelmTextRole.Title, t);
            if (t.Id == HelmThemeId.Broadcast) title.text = "SETTINGS";
            SiteKit.At(title.rectTransform, 64, 150, 340, 60);

            _rows = new HelmListRow[Sections.Length];
            Action<int> click = Select;
            for (int i = 0; i < Sections.Length; i++)
                _rows[i] = HelmListRow.Make(root, t, "Section " + Sections[i], 44, 244 + i * 56, 320, 56, Sections[i], 26, false, null, i, null, click);

            var panel = HelmKit.Panel(root, "Panel", t, false, true, true);
            var prt = panel.rectTransform; SiteKit.At(prt, PanelX, PanelY, PanelW, PanelH);
            _hdr = HelmKit.Text(prt, "", HelmTextRole.Heading, t, t.Text);
            SiteKit.At(_hdr.rectTransform, 40, 28, 500, 40);
            HelmKit.Rule(prt, t, 84, 40, 40);

            _groups = new CanvasGroup[Sections.Length];
            for (int i = 0; i < Sections.Length; i++)
            {
                var c = HelmKit.Rect(prt, "Section " + Sections[i]); SiteKit.At(c, 0, 100, PanelW, PanelH - 100);
                _groups[i] = c.gameObject.AddComponent<CanvasGroup>();
                switch (i)
                {
                    case 0: BuildGraphics(c); break;
                    case 1: BuildAudio(c); break;
                    case 2: BuildControls(c); break;
                    default: BuildInterface(c); break;
                }
                _groups[i].alpha = 0; c.gameObject.SetActive(false);
            }
            root.gameObject.AddComponent<Driver>().Owner = this;
            Select(0);
        }

        // ------------------------------------------------------------------ sections
        static void Head(RectTransform c, HelmTheme t, string title, string desc, float y)
        {
            var h = HelmKit.Text(c, title, HelmTextRole.Heading, t); h.fontSize = 20; SiteKit.At(h.rectTransform, 40, y, 520, 28);
            var d = HelmKit.Text(c, desc, HelmTextRole.Body, t, t.TextDim); d.fontSize = 15; SiteKit.At(d.rectTransform, 40, y + 30, InnerW, 24);
        }

        void BuildGraphics(RectTransform c)
        {
            Head(c, _t, "Quality preset", "Trades image quality for frame rate.", 0);
            var opts = new string[_b.GraphicsTiers != null ? _b.GraphicsTiers.Count : 0];
            for (int i = 0; i < opts.Length; i++) opts[i] = _b.GraphicsTiers[i];
            if (opts.Length == 0) return;
            _tiers = HelmKit.Pills(c, _t, opts, Mathf.Clamp(_b.GraphicsTier, 0, opts.Length - 1), i => _b.GraphicsTier = i, 44, 8, 15);
            SiteKit.At((RectTransform)_tiers.transform, 40, 76, _tiers.Width, 44);
        }

        void BuildAudio(RectTransform c)
        {
            Head(c, _t, "Master volume", "Overall output level for wind, water and rigging.", 0);
            var val = HelmKit.Text(c, "", HelmTextRole.Number, _t, _t.Text, TextAlignmentOptions.MidlineRight);
            SiteKit.At(val.rectTransform, 40 + InnerW - 140, 0, 140, 28);
            _volume = HelmSlider.Create(c, _t, 40, 84, InnerW, Mathf.Clamp01(_b.MasterVolume), v => _b.MasterVolume = v, val);
        }

        void BuildControls(RectTransform c)
        {
            // no invert-steer switch: the sim has no steer-invert hook yet, and a control that does nothing is worse than none
            Head(c, _t, "Controls", "Keyboard, mouse and gamepad bindings while sailing.", 0);
            HelmKit.Rule(c, _t, 88, 40, 40);

            var cap = HelmKit.Text(c, "Key bindings", HelmTextRole.Caption, _t, _t.Accent); SiteKit.At(cap.rectTransform, 40, 108, 400, 24);
            string[,] keys =
            {
                { "Pause menu  ·  hide HUD", "Esc  ·  H" },
                { "HUD controls panel", "`  (backquote)" },
                { "Steer", "A / D  or  Left / Right" },
                { "Sheets in / power up", "Shift  or  Up" },
                { "Sheets out / power down", "Ctrl  or  Down" },
                { "Helm trim", "[  and  ]" },
                { "Crew out / in (Sim assist)", "R  and  V" },
                { "Rake down / up (Sim assist)", "Z  and  X" },
                { "Sheets on small cats", "Mouse wheel" },
                { "Gamepad", "Left stick  ·  LB / RB trim" },
            };
            for (int i = 0; i < keys.GetLength(0); i++)
            {
                float y = 140 + i * 42;
                var a = HelmKit.Text(c, keys[i, 0], HelmTextRole.Body, _t, _t.TextDim); a.fontSize = 16; SiteKit.At(a.rectTransform, 40, y, 320, 40);
                var k = HelmKit.Text(c, keys[i, 1], HelmTextRole.Number, _t, _t.Text, TextAlignmentOptions.MidlineRight); k.fontSize = 15; SiteKit.At(k.rectTransform, 360, y, InnerW - 320, 40);
                HelmKit.Rule(c, _t, y + 41, 40, 40);
            }
        }

        void BuildInterface(RectTransform c)
        {
            Head(c, _t, "Theme", "Choose a visual style. F8 cycles through them anywhere in the menu.", 0);
            var ids = new[] { HelmThemeId.Glass, HelmThemeId.Broadcast, HelmThemeId.ChartRoom };
            for (int i = 0; i < ids.Length; i++) HelmThemeTile.Create(c, _t, ids[i], 40 + i * 236, 84);
        }

        // ------------------------------------------------------------------ selection
        internal void Select(int i)
        {
            i = Mathf.Clamp(i, 0, Sections.Length - 1);
            if (i == _sec) return;
            if (_sec >= 0) { _rows[_sec].Focus = false; UIAnimator.SetVisible(_groups[_sec], false); }
            _sec = i; _rows[i].Focus = true;
            _hdr.text = _t.Id == HelmThemeId.Broadcast ? Sections[i].ToUpperInvariant() : Sections[i];
            _groups[i].gameObject.SetActive(true); _groups[i].alpha = 0;
            UIAnimator.Fade(_groups[i], 1f, _t.Fast);
        }

        internal void Step(int dir)
        {
            switch (_sec)
            {
                case 0: if (_tiers != null) _tiers.Select(_tiers.Index + dir, true); break;
                case 1: if (_volume != null) _volume.Nudge(dir * 0.05f); break;
                case 3: HelmTheme.Set((HelmThemeId)(((int)HelmTheme.Current.Id + dir + 3) % 3)); break;
            }
        }

        internal void Toggle() { if (_sec == 2 && _invert != null) _invert.Toggle(); }

        public void OnShow()
        {
            if (_volume != null) _volume.SetValue(Mathf.Clamp01(_b.MasterVolume), false);
            if (_invert != null) _invert.Set(_b.InvertSteer, false);
            if (_tiers != null && _b.GraphicsTiers != null && _b.GraphicsTiers.Count > 0) _tiers.Select(Mathf.Clamp(_b.GraphicsTier, 0, _b.GraphicsTiers.Count - 1), false);
        }

        public void OnHide() { }

        sealed class Driver : MonoBehaviour
        {
            public HelmSettingsScreen Owner; CanvasGroup _cg;
            void Awake() { _cg = GetComponent<CanvasGroup>(); }
            void Update()
            {
                if (_cg != null && !_cg.interactable) return;
                HelmInput.Poll();
                if (HelmInput.Up) Owner.Select(Owner._sec - 1);
                else if (HelmInput.Down) Owner.Select(Owner._sec + 1);
                else if (HelmInput.Left) Owner.Step(-1);
                else if (HelmInput.Right) Owner.Step(1);
                else if (HelmInput.Toggle) Owner.Toggle();
            }
        }
    }

    // ====================================================================== slider
    /// <summary>Track + fill + handle. Drag / click, arrow keys via Nudge. Value text via HelmNumber (percent). No per-frame work.</summary>
    internal sealed class HelmSlider : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IPointerEnterHandler, IPointerExitHandler
    {
        RectTransform _track, _fill, _handle; float _w, _v = -1; Action<float> _on; HelmNumber _num; bool _hover, _drag;

        public static HelmSlider Create(RectTransform parent, HelmTheme t, float x, float y, float w, float v01, Action<float> on, TextMeshProUGUI valueText)
        {
            var hit = UIKit.Img(parent, "Slider", null, Color.clear, false, true);
            SiteKit.At(hit.rectTransform, x, y, w, 32);
            var s = hit.gameObject.AddComponent<HelmSlider>();
            s._w = w; s._on = on;
            bool round = t.Corner == HelmCorner.Round;
            Sprite bar = round ? UIKit.RoundRect(2) : null;
            var track = UIKit.Img(hit.transform, "Track", bar, HelmTheme.A(t.Text, t.Id == HelmThemeId.ChartRoom ? 0.14f : 0.12f), true);
            s._track = track.rectTransform; SiteKit.At(s._track, 0, 14, w, 4);
            var fill = UIKit.Img(track.transform, "Fill", bar, t.Accent, true);
            s._fill = fill.rectTransform; s._fill.anchorMin = new Vector2(0, 0); s._fill.anchorMax = new Vector2(0, 1); s._fill.pivot = new Vector2(0, 0.5f);
            s._fill.anchoredPosition = Vector2.zero; s._fill.sizeDelta = Vector2.zero;
            bool slab = t.Id == HelmThemeId.Broadcast;
            var h = UIKit.Img(hit.transform, "Handle", slab ? null : UIKit.Circle(), t.Text, false);
            s._handle = h.rectTransform; s._handle.anchorMin = s._handle.anchorMax = new Vector2(0, 0.5f); s._handle.pivot = new Vector2(0.5f, 0.5f);
            s._handle.sizeDelta = slab ? new Vector2(10, 24) : new Vector2(20, 20);
            s._num = valueText != null ? new HelmNumber(valueText, t, 0, "%") : null;
            s.SetValue(v01, false);
            return s;
        }

        public void SetValue(float v01, bool notify)
        {
            v01 = Mathf.Round(Mathf.Clamp01(v01) * 100f) / 100f;
            if (Mathf.Approximately(v01, _v)) return;
            _v = v01;
            _fill.sizeDelta = new Vector2(_w * v01, 0);
            _handle.anchoredPosition = new Vector2(_w * v01, 0);
            if (_num != null) _num.Set(v01 * 100f);
            if (notify && _on != null) _on(v01);
        }

        public void Nudge(float d) { SetValue(_v + d, true); }

        void FromPointer(PointerEventData e)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_track, e.position, e.pressEventCamera, out var local))
                SetValue(local.x / _w, true);
        }

        void SetScale()
        {
            float s = _drag ? 1.25f : _hover ? 1.12f : 1f;
            var v = new Vector3(s, s, 1); if (_handle.localScale != v) _handle.localScale = v;
        }

        public void OnPointerDown(PointerEventData e) { _drag = true; SetScale(); FromPointer(e); }
        public void OnPointerUp(PointerEventData e) { _drag = false; SetScale(); }
        public void OnDrag(PointerEventData e) { FromPointer(e); }
        public void OnPointerEnter(PointerEventData e) { _hover = true; SetScale(); }
        public void OnPointerExit(PointerEventData e) { _hover = false; SetScale(); }
    }

    // ====================================================================== switch
    internal sealed class HelmSwitch : MonoBehaviour, IPointerClickHandler
    {
        const float W = 56, H = 30, K = 22;
        HelmTheme _t; Image _track, _knob; bool _on; float _k; Action<bool> _cb;

        public static HelmSwitch Create(RectTransform parent, HelmTheme t, float x, float y, bool on, Action<bool> cb)
        {
            int r = t.Radius <= 0 ? 0 : (t.Radius > 8 ? 15 : t.Radius);
            var img = UIKit.Img(parent, "Switch", r > 0 ? UIKit.RoundRect(r) : null, Color.clear, true, true);
            SiteKit.At(img.rectTransform, x, y, W, H);
            var s = img.gameObject.AddComponent<HelmSwitch>();
            s._t = t; s._track = img; s._cb = cb; s._on = on; s._k = on ? 1 : 0;
            Sprite ks = r >= 10 ? UIKit.Circle() : (r > 0 ? UIKit.RoundRect(2) : null);
            var knob = UIKit.Img(img.transform, "Knob", ks, t.Text, ks != null && r < 10);
            s._knob = knob; SiteKit.At(knob.rectTransform, 4, 4, K, K);
            s.Apply(); s.enabled = false;
            return s;
        }

        public void Set(bool on, bool notify) { if (_on == on) return; _on = on; enabled = true; if (notify && _cb != null) _cb(on); }
        public void Toggle() { Set(!_on, true); }
        public void OnPointerClick(PointerEventData e) { Toggle(); }

        void Update()
        {
            float target = _on ? 1f : 0f;
            _k = Mathf.Lerp(_k, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 22f));
            if (Mathf.Abs(_k - target) < 0.004f) { _k = target; Apply(); enabled = false; return; }
            Apply();
        }

        void Apply()
        {
            var tc = Color.Lerp(HelmTheme.A(_t.TextFaint, 0.45f), _t.Accent, _k);
            if (_track.color != tc) _track.color = tc;
            var kc = Color.Lerp(_t.Text, _t.AccentInk, _k);
            if (_knob.color != kc) _knob.color = kc;
            var p = new Vector2(4 + _k * (W - K - 8), -4);
            if (_knob.rectTransform.anchoredPosition != p) _knob.rectTransform.anchoredPosition = p;
        }
    }

    // ====================================================================== theme tile
    /// <summary>A large preview tile drawn in its own theme's tokens; the active one is outlined. Click applies the theme.</summary>
    internal sealed class HelmThemeTile : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        HelmThemeId _id; HelmTheme _t; Image _panel; bool _sel, _hover; float _h;

        public static void Create(RectTransform parent, HelmTheme t, HelmThemeId id, float x, float y)
        {
            var th = HelmTheme.Create(id);
            bool sel = id == t.Id;
            var tile = HelmKit.Panel(parent, "Tile " + th.Name, t, false, true);
            SiteKit.At(tile.rectTransform, x, y, 208, 330);
            var comp = tile.gameObject.AddComponent<HelmThemeTile>();
            comp._id = id; comp._t = t; comp._panel = tile; comp._sel = sel;

            BuildPreview(tile.rectTransform, th);

            var name = HelmKit.Text(tile.transform, th.Name, HelmTextRole.Heading, t); name.fontSize = 19; SiteKit.At(name.rectTransform, 16, 214, 176, 28);
            var tag = HelmKit.Para(tile.transform, th.Tagline, t, 14); SiteKit.At(tag.rectTransform, 16, 246, 176, 44);
            if (sel)
            {
                var bd = HelmKit.Badge(tile.transform, "Active", t, t.Accent);
                SiteKit.At(bd, 16, 294, bd.sizeDelta.x, 24);
                var bar = HelmKit.Fill(tile.transform, "Selected Bar", t.Accent); SiteKit.At(bar.rectTransform, 0, 328, 208, 2);
            }
            comp.Apply(); comp.enabled = false;
        }

        static void BuildPreview(RectTransform tile, HelmTheme th)
        {
            Color sky, water;
            switch (th.Id)
            {
                case HelmThemeId.Broadcast: sky = HelmTheme.Hex("#1B1F25"); water = HelmTheme.Hex("#0B0D10"); break;
                case HelmThemeId.ChartRoom: sky = HelmTheme.Hex("#A9C1CE"); water = HelmTheme.Hex("#6F94A8"); break;
                default: sky = HelmTheme.Hex("#1A3350"); water = HelmTheme.Hex("#0A1B2E"); break;
            }
            var back = HelmKit.Fill(tile, "Preview", sky); SiteKit.At(back.rectTransform, 8, 8, 192, 192);
            var sea = HelmKit.Fill(back.transform, "Sea", water); SiteKit.At(sea.rectTransform, 0, 104, 192, 88);
            var mini = HelmKit.Panel(back.transform, "Mini", th, true, false, true);
            SiteKit.At(mini.rectTransform, 18, 18, 156, 156);
            var aa = HelmKit.Text(mini.transform, "Aa", HelmTextRole.Title, th, th.Text); aa.fontSize = 34; SiteKit.At(aa.rectTransform, 16, 6, 110, 48);
            var sub = HelmKit.Fill(mini.transform, "Sub", th.TextDim); SiteKit.At(sub.rectTransform, 16, 62, 100, 4);
            for (int i = 0; i < 2; i++)
            {
                var tr = HelmKit.Fill(mini.transform, "Track", HelmTheme.A(th.Text, 0.14f)); SiteKit.At(tr.rectTransform, 16, 82 + i * 14, 124, 4);
                var fl = HelmKit.Fill(mini.transform, "Fill", th.Accent); SiteKit.At(fl.rectTransform, 16, 82 + i * 14, i == 0 ? 84 : 52, 4);
            }
            var btn = HelmKit.Fill(mini.transform, "Button", th.Accent); SiteKit.At(btn.rectTransform, 16, 120, 124, 22);
            var ink = HelmKit.Fill(btn.transform, "Ink", th.AccentInk); SiteKit.At(ink.rectTransform, 40, 9, 44, 4);
        }

        public void OnPointerEnter(PointerEventData e) { _hover = true; enabled = true; }
        public void OnPointerExit(PointerEventData e) { _hover = false; enabled = true; }
        public void OnPointerClick(PointerEventData e) { if (_id != HelmTheme.Current.Id) HelmTheme.Set(_id); }

        void Update()
        {
            float target = _hover ? 1f : 0f;
            _h = Mathf.Lerp(_h, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 18f));
            if (Mathf.Abs(_h - target) < 0.004f) { _h = target; Apply(); enabled = false; return; }
            Apply();
        }

        void Apply()
        {
            if (_sel) HelmKit.SetPanelColors(_panel, _t.PanelHi, _t.Accent);
            else HelmKit.SetPanelColors(_panel, Color.Lerp(_t.Panel, _t.PanelHi, _h), Color.Lerp(_t.Line, _t.LineHi, _h));
            float s = 1f + 0.015f * _h;
            var v = new Vector3(s, s, 1); if (transform.localScale != v) transform.localScale = v;
        }
    }
}
