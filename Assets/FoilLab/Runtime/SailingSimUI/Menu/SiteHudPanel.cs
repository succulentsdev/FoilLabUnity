// SiteHudPanel.cs - the right-hand control panel of foil-lab's in-game UI (ui.js .fl-panel): 340 px of glass from
// top to bottom, the boat's name over "Foil Lab." with a collapse chevron, the "touch any control to take over"
// banner while the autopilot or the demo drives, and scrolling sections of segmented buttons (.fl-seg), range
// sliders (.fl-range) with their end labels, selects and status lines. Collapsed it is the "Controls" pill with a
// one-line summary. The host fills it: Section starts a section, then Seg / Range / Pick / Note / DemoRow add rows.
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public sealed partial class SiteHud
    {
        const float PadX = 14f, InnerW = PanelW - 2 * PadX, HeadH = 66f, BannerH = 52f;
        const string DrivenAuto = "Autopilot on the shoreline loop — touch any control to take over";
        const string DrivenDemo = "Demo driving — touch any control to take over";

        RectTransform _panel, _pill, _drivenBox, _viewport, _content, _section;
        TMP_Text _eyebrow, _pillSum, _bannerText; Image _bannerDot;
        float _pillSumX; string _eyebrowFor, _pillFor;
        bool _panelOpen = true;
        readonly List<Action> _fast = new List<Action>(), _slow = new List<Action>();

        public bool PanelOpen => _panelOpen;

        void BuildPanel()
        {
            var p = SiteKit.Box(_cvPanel, "Panel", 16, Glass, SiteKit.Line, true);
            _panel = p.rectTransform;
            _panel.anchorMin = new Vector2(1, 0); _panel.anchorMax = new Vector2(1, 1); _panel.pivot = new Vector2(1, 0.5f);
            _panel.offsetMin = new Vector2(-Edge - PanelW, Edge); _panel.offsetMax = new Vector2(-Edge, -Edge);

            // head: eyebrow (the boat), "Foil Lab." with the accent full stop, the collapse button
            _eyebrow = SiteKit.Caps(_panel, "Foil Lab", 10.5f, SiteKit.Muted, 0.12f); SiteKit.At(_eyebrow.rectTransform, 18, 16, 250, 14);
            var title = SiteKit.Text(_panel, "Foil Lab<color=#E67E22>.</color>", 21, SiteKit.Ink, true); title.richText = true;
            SiteKit.At(title.rectTransform, 18, 30, 250, 28);
            var col = Btn(_panel, "Collapse", 9, UIKit.Clear, SiteKit.Line, out _);
            SiteKit.At(col.rectTransform, PanelW - 14 - 30, 18, 30, 30);
            SiteKit.Arrow(col.transform, 1, 10, SiteKit.Muted);
            var ch = col.gameObject.AddComponent<SiteKit.Hover>(); ch.UseColours = true; ch.Box = col; ch.Normal = UIKit.Clear; ch.Hot = SiteKit.A(SiteKit.Ink, 0.06f);
            SiteKit.Clickable(col.gameObject, () => SetPanelOpen(false));

            // .fl-driven: the dashed accent banner with its pulsing dot (drawn solid here)
            _drivenBox = UIKit.Rect("Driven", _panel); SiteKit.At(_drivenBox, PadX, HeadH, InnerW, BannerH);
            var bb = SiteKit.Box(_drivenBox, "Box", 10, SiteKit.A(SiteKit.Accent, 0.08f), SiteKit.AccentLine); UIKit.Stretch(bb.rectTransform);
            _bannerDot = UIKit.Img(_drivenBox, "Dot", UIKit.Circle(), SiteKit.Accent); _bannerDot.rectTransform.sizeDelta = new Vector2(8, 8);
            CentreAt(_bannerDot.rectTransform, 16, BannerH / 2);
            _bannerText = SiteKit.Text(_drivenBox, DrivenAuto, 12.5f, SiteKit.Ink2); _bannerText.textWrappingMode = TextWrappingModes.Normal;
            SiteKit.At(_bannerText.rectTransform, 30, 0, InnerW - 40, BannerH);
            _drivenBox.gameObject.SetActive(false);

            // the scrolling body
            _viewport = UIKit.Rect("View", _panel); UIKit.Stretch(_viewport, 0, HeadH, 0, 6);
            _viewport.gameObject.AddComponent<RectMask2D>();
            var vimg = _viewport.gameObject.AddComponent<Image>(); vimg.color = UIKit.Clear;   // the wheel / drag target
            _content = UIKit.Rect("Content", _viewport);
            _content.anchorMin = new Vector2(0, 1); _content.anchorMax = new Vector2(1, 1); _content.pivot = new Vector2(0.5f, 1); _content.sizeDelta = Vector2.zero;
            UIKit.VStack(_content, 0, (int)PadX, 0, (int)PadX, 14);
            _content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var sr = _viewport.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false; sr.content = _content; sr.viewport = _viewport; sr.scrollSensitivity = 30; sr.movementType = ScrollRect.MovementType.Clamped;

            // collapsed: the Controls pill, top right
            var pl = Btn(_cvPanel, "Controls", 20, Glass, SiteKit.Line, out _);
            _pill = pl.rectTransform;
            CentreAt(SiteIcons.Sliders(pl.transform, 16, SiteKit.Accent), 22, 20);
            var ct = SiteKit.Text(pl.transform, "Controls", 13.5f, SiteKit.Ink, true);
            float cw = TextW(ct, "Controls"); SiteKit.At(ct.rectTransform, 38, 0, cw + 4, 40);
            _pillSum = SiteKit.Text(pl.transform, "", 12, SiteKit.Muted); _pillSumX = 38 + cw + 8;
            var ph = pl.gameObject.AddComponent<SiteKit.Hover>(); ph.UseColours = true; ph.Box = pl; ph.Normal = Glass; ph.Hot = GlassHot;
            SiteKit.Clickable(pl.gameObject, () => SetPanelOpen(true));
            PlacePill("");
            _pill.gameObject.SetActive(false);
        }

        public void SetPanelOpen(bool open)
        {
            _panelOpen = open;
            _panel.gameObject.SetActive(open);
            _pill.gameObject.SetActive(!open);
            _pillFor = null; _dockKey = -1; _panelSlowAt = 0;
        }

        void PlacePill(string summary)
        {
            _pillSum.text = summary;
            float w = summary.Length > 0 ? TextW(_pillSum, summary) : 0;
            SiteKit.At(_pillSum.rectTransform, _pillSumX, 0, w + 4, 40);
            UIKit.Place(_pill, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-Edge, -Edge), new Vector2(_pillSumX + w + (w > 0 ? 16 : 6), 40));
        }

        void UpdatePanel(bool slow)
        {
            if (_panelOpen) for (int i = 0; i < _fast.Count; i++) _fast[i]();   // hover / pressed states: dirty-checked colour writes
            if (!slow) return;
            if (_panelOpen) for (int i = 0; i < _slow.Count; i++) _slow[i]();

            string boat = _host.BoatName ?? "";
            if (boat != _eyebrowFor) { _eyebrowFor = boat; _eyebrow.text = boat.ToUpperInvariant(); }
            string driven = _host.Driven;
            bool show = driven != null;
            if (_drivenBox.gameObject.activeSelf != show)
            {
                _drivenBox.gameObject.SetActive(show);
                UIKit.Stretch(_viewport, 0, show ? HeadH + BannerH + 8 : HeadH, 0, 6);
            }
            if (show) { string bt = driven == "demo" ? DrivenDemo : DrivenAuto; if (_bannerText.text != bt) _bannerText.text = bt; }
            // the collapsed pill's summary is only read while the pill is what you see
            if (!_panelOpen) { string s = _host.Summary ?? ""; if (!ReferenceEquals(s, _pillFor) && s != _pillFor) { _pillFor = s; PlacePill(s); } }
        }

        // ------------------------------------------------------------------ the host's builders
        RectTransform Row(float h, string name = "Row")
        {
            var rt = UIKit.Rect(name, _section != null ? _section : _content);
            UIKit.Size(rt, -1, h);
            return rt;
        }

        /// <summary>Starts a section (.fl-sec): a hairline and a mono caps heading. The rows added next go into it.</summary>
        public RectTransform Section(string title)
        {
            var s = UIKit.Rect(title, _content);
            UIKit.VStack(s, 8, 0, 0, 0, 14);
            _section = s;
            var head = Row(26, "Head");
            var line = UIKit.Img(head, "Line", null, SiteKit.Line); SiteKit.At(line.rectTransform, 0, 0, InnerW, 1);
            var t = SiteKit.Caps(head, title, 10.5f, SiteKit.Muted, 0.12f); SiteKit.At(t.rectTransform, 0, 11, InnerW, 14);
            return s;
        }

        /// <summary>A segmented control (.fl-seg): a dark well with equal buttons; current() gives the pressed one (or -1).</summary>
        public RectTransform Seg(string[] labels, Func<int> current, Action<int> pick)
        {
            var row = Row(34, "Seg");
            var well = SiteKit.Box(row, "Well", 11, new Color(0, 0, 0, 0.22f), SiteKit.Line); SiteKit.At(well.rectTransform, 0, 0, InnerW, 34);
            int n = labels.Length; float bw = (InnerW - 6 - 2 * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                var b = Btn(well.transform, labels[i], 8, UIKit.Clear, UIKit.Clear, out var border);
                SiteKit.At(b.rectTransform, 3 + i * (bw + 2), 3, bw, 28);
                var t = SiteKit.Text(b.transform, labels[i], 13, SiteKit.Muted, false, TextAlignmentOptions.Center);
                t.overflowMode = TextOverflowModes.Ellipsis; UIKit.Stretch(t.rectTransform, 3, 0, 3, 0);
                bool hover = false;
                b.gameObject.AddComponent<HoverFlag>().Set = h => hover = h;
                int k = i;
                SiteKit.Clickable(b.gameObject, () => pick(k));
                int last = -1;
                _fast.Add(() =>
                {
                    bool on = current() == k;
                    int st = on ? 2 : hover ? 1 : 0;
                    if (st == last) return;
                    last = st;
                    b.color = on ? SiteKit.AccentSoft : hover ? SiteKit.A(SiteKit.Ink, 0.05f) : UIKit.Clear;
                    border.color = on ? SiteKit.AccentLine : UIKit.Clear;
                    t.color = on || hover ? SiteKit.Ink : SiteKit.Muted;
                });
            }
            return row;
        }

        /// <summary>A range row: label and value, the slider, the two end labels. The slider follows get() unless dragged.</summary>
        public RectTransform Range(string label, float min, float max, float step, float? zero, Func<float> get, Action<float> set, Func<float, string> fmt, string endLo, string endHi)
        {
            var row = Row(60, label);
            var l = SiteKit.Text(row, label, 13, SiteKit.Ink2); SiteKit.At(l.rectTransform, 0, 0, InnerW * 0.55f, 18);
            var v = SiteKit.Text(row, "", 13, SiteKit.Ink, false, TextAlignmentOptions.MidlineRight); SiteKit.At(v.rectTransform, InnerW * 0.35f, 0, InnerW * 0.65f, 18);
            var s = SiteSlider.Build(row, InnerW, min, max, step, zero); SiteKit.At((RectTransform)s.transform, 0, 20, InnerW, 24);
            var lo = SiteKit.Text(row, endLo, 10.5f, SiteKit.Muted); SiteKit.At(lo.rectTransform, 0, 45, InnerW / 2, 13);
            var hi = SiteKit.Text(row, endHi, 10.5f, SiteKit.Muted, false, TextAlignmentOptions.MidlineRight); SiteKit.At(hi.rectTransform, InnerW / 2, 45, InnerW / 2, 13);
            s.Set(get()); v.text = fmt(s.Value);
            float shown = s.Value;
            s.Changed = x => { set(x); shown = x; v.text = fmt(x); };
            // the value label is formatted (a string) only when the slider value actually moved
            _slow.Add(() => { if (!s.Dragging) { float g = get(); if (g != s.Value) s.Set(g); } if (s.Value != shown) { shown = s.Value; v.text = fmt(shown); } });
            return row;
        }

        /// <summary>A select row (.fl-select): label, then the box; the list opens over the whole HUD.</summary>
        public RectTransform Pick(string label, string[] options, Func<int> current, Action<int> pick)
        {
            var row = Row(26, label);
            var l = SiteKit.Text(row, label, 13, SiteKit.Ink2); SiteKit.At(l.rectTransform, 0, 0, 110, 26);
            var s = SiteSelect.Build(row, InnerW - 120, options, Mathf.Max(0, current()), _cvOverlay);
            SiteKit.At((RectTransform)s.transform, 120, 0, InnerW - 120, 26);
            s.Picked = pick;
            _slow.Add(() => { int c = current(); if (c >= 0 && c != s.Index) s.Select(c); });
            return row;
        }

        /// <summary>A muted status line that wraps (the helm line, the demo status). Hidden while empty.</summary>
        public RectTransform Note(Func<string> text)
        {
            var row = Row(0, "Note");
            var le = row.GetComponent<LayoutElement>();
            var t = SiteKit.Text(row, "", 12, SiteKit.Muted, false, TextAlignmentOptions.TopLeft); t.textWrappingMode = TextWrappingModes.Normal; t.richText = true;
            SiteKit.At(t.rectTransform, 0, 0, InnerW, 0);
            string last = null;
            _slow.Add(() =>
            {
                string s = text() ?? "";
                if (s == last) return;
                last = s; t.text = s;
                float h = s.Length == 0 ? 0 : Mathf.Ceil(t.GetPreferredValues(s, InnerW, 0).y);
                t.rectTransform.sizeDelta = new Vector2(InnerW, h);
                le.minHeight = le.preferredHeight = h;
                row.gameObject.SetActive(h > 0);
            });
            row.gameObject.SetActive(false);
            return row;
        }

        /// <summary>The takeoff demo row (demo.js): Play (primary) and Reset, then one pip per stage.</summary>
        public RectTransform DemoRow(Action play, Action reset, Func<bool> playing, Func<int> stage, int stages)
        {
            var row = Row(34, "Demo");
            float bw = (InnerW - 8) / 2;
            var pb = Btn(row, "Play", 10, SiteKit.Accent, UIKit.Clear, out _); SiteKit.At(pb.rectTransform, 0, 0, bw, 34);
            var pt = SiteKit.Text(pb.transform, "Play", 13, SiteKit.OnAccent, true); float pw = TextW(pt, "Play");
            float px = (bw - (14 + 6 + pw)) / 2;
            CentreAt(SiteIcons.Play(pb.transform, 14, SiteKit.OnAccent), px + 7, 17);
            SiteKit.At(pt.rectTransform, px + 20, 0, pw + 4, 34);
            SiteKit.Clickable(pb.gameObject, play);

            var rb = Btn(row, "Reset", 10, new Color(1, 1, 1, 0.06f), SiteKit.Line, out _); SiteKit.At(rb.rectTransform, bw + 8, 0, bw, 34);
            var rt = SiteKit.Text(rb.transform, "Reset", 13, SiteKit.Ink); float rw = TextW(rt, "Reset");
            float rx = (bw - (14 + 6 + rw)) / 2;
            CentreAt(SiteIcons.Reset(rb.transform, 14, SiteKit.Ink), rx + 7, 17);
            SiteKit.At(rt.rectTransform, rx + 20, 0, rw + 4, 34);
            var rh = rb.gameObject.AddComponent<SiteKit.Hover>(); rh.UseColours = true; rh.Box = rb; rh.Normal = rb.color; rh.Hot = SiteKit.A(SiteKit.Ink, 0.1f);
            SiteKit.Clickable(rb.gameObject, reset);
            _fast.Add(() => SetCol(pb, playing() ? SiteKit.A(SiteKit.Accent, 0.6f) : SiteKit.Accent));

            var pips = Row(6, "Pips");
            float w = (InnerW - 6 * (stages - 1)) / stages;
            for (int i = 0; i < stages; i++)
            {
                var pip = UIKit.Img(pips, "Pip", UIKit.RoundRect(2), Track, true); SiteKit.At(pip.rectTransform, i * (w + 6), 1, w, 4);
                int k = i;
                _fast.Add(() =>
                {
                    int s = stage();
                    SetCol(pip, k < s ? SiteKit.Accent : k == s && playing() ? SiteKit.A(SiteKit.Accent, 0.75f) : Track);   // steady: a pulse would dirty the canvas every frame
                });
            }
            return row;
        }

        /// <summary>Show a row or a section only while show() is true (e.g. the crew mass row on the small cats).</summary>
        public void When(Component c, Func<bool> show)
        {
            var go = c.gameObject;
            bool s0 = show(); go.SetActive(s0);
            _slow.Add(() => { bool s = show(); if (go.activeSelf != s) go.SetActive(s); });
        }
    }
}
