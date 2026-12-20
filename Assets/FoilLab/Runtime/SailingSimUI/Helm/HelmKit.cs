// HelmKit.cs - themed widgets for the Helm UI, built once in code from HelmTheme tokens. Nothing here allocates per frame:
// hover/press easing runs only while a value is still moving, and HelmNumber writes text through TMP_Text.SetText with
// numeric args, behind a quantised dirty check, wrapped in <mspace> so digits are tabular and never jitter.
// Layout convention: SiteKit.At (top-left anchored, CSS-like px on the 1920x1080 reference canvas) or UIKit anchors.
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SailingSim.UI.Helm
{
    public static class HelmKit
    {
        // ------------------------------------------------------------------ canvas
        /// <summary>A Screen Space Overlay canvas at 1920x1080 reference. Use one canvas per update rate: static chrome on one,
        /// live numbers on a child canvas (NestedCanvas) so a changing value never rebuilds the static batch.</summary>
        public static Canvas Canvas(string name, int sortingOrder) => UIKit.MakeCanvas(name, sortingOrder);

        /// <summary>A nested canvas: its graphics rebuild separately from the parent's.</summary>
        public static Canvas NestedCanvas(Transform parent, string name)
        {
            var rt = UIKit.Rect(name, parent); UIKit.Stretch(rt);
            var c = rt.gameObject.AddComponent<Canvas>();
            rt.gameObject.AddComponent<GraphicRaycaster>();
            return c;
        }

        public static RectTransform Rect(Transform parent, string name) => UIKit.Rect(name, parent);
        public static RectTransform At(RectTransform rt, float x, float y, float w, float h) => SiteKit.At(rt, x, y, w, h);

        // ------------------------------------------------------------------ surfaces
        static Sprite CornerSprite(HelmTheme t, bool small) { int r = small ? t.RadiusSmall : t.Radius; return r <= 0 ? null : UIKit.RoundRect(r); }
        static Sprite HairSprite(HelmTheme t, bool small) { int r = small ? t.RadiusSmall : t.Radius; return SiteKit.RoundRectHair(Mathf.Max(r, 1)); }

        /// <summary>A themed panel: translucent fill + 1 px hairline (+ accent edge on Broadcast when accentEdge).</summary>
        public static Image Panel(Transform parent, string name, HelmTheme t, bool small = false, bool raycast = true, bool accentEdge = false)
        {
            var img = UIKit.Img(parent, name, CornerSprite(t, small), t.Panel, true, raycast);
            if (t.Id == HelmThemeId.Broadcast)
            {
                // broadcast slab: a faint top-down sheen and a 1 px top highlight, so the black reads as a lit surface, not a hole
                var sheen = SiteKit.Fill(img.transform, "Sheen", SiteKit.Gradient("helm-bc-sheen", 4, 64, (u, v) => new Color(1, 1, 1, 0.07f * Mathf.Clamp01(1f - v / 0.55f) * Mathf.Clamp01(1f - v / 0.55f))));
                sheen.raycastTarget = false;
                var hi = UIKit.Img(img.transform, "TopHi", null, new Color(1, 1, 1, 0.11f));
                var hr = hi.rectTransform; hr.anchorMin = new Vector2(0, 1); hr.anchorMax = new Vector2(1, 1); hr.pivot = new Vector2(0.5f, 1);
                hr.sizeDelta = new Vector2(0, 1); hr.anchoredPosition = Vector2.zero;
            }
            var b = UIKit.Img(img.transform, "Border", HairSprite(t, small), t.Line, true); UIKit.Stretch(b.rectTransform);
            if (accentEdge && t.AccentEdge)
            {
                var e = UIKit.Img(img.transform, "Edge", null, t.Accent);
                var rt = e.rectTransform; rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 0.5f);
                rt.sizeDelta = new Vector2(3, 0); rt.anchoredPosition = Vector2.zero;
            }
            return img;
        }

        public static void SetPanelColors(Image panel, Color fill, Color border)
        {
            if (panel.color != fill) panel.color = fill;
            var b = panel.transform.Find("Border");
            if (b != null) { var bi = b.GetComponent<Image>(); if (bi.color != border) bi.color = border; }
        }

        /// <summary>Solid rect (rules, ticks, bars).</summary>
        public static Image Fill(Transform parent, string name, Color c, bool raycast = false) => UIKit.Img(parent, name, null, c, false, raycast);

        /// <summary>A 1 px horizontal rule across the parent at y (top-left space), inset l/r.</summary>
        public static Image Rule(RectTransform parent, HelmTheme t, float y, float l = 0, float r = 0)
        {
            var img = Fill(parent, "Rule", t.Line);
            var rt = img.rectTransform; rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(l, -y - 1); rt.offsetMax = new Vector2(-r, -y);
            return img;
        }

        /// <summary>Full-screen scrim gradient (dark at the edges where text sits) behind a menu.</summary>
        public static RawImage Scrim(Transform parent, HelmTheme t)
        {
            var key = "helm-scrim-" + (int)t.Id;
            var c = t.Scrim;
            var tex = SiteKit.Gradient(key, 64, 36, (u, v) =>
            {
                float edge = Mathf.Clamp01(1f - u * 1.6f) * 0.75f + Mathf.Clamp01(0.35f - v) * 1.6f + Mathf.Clamp01(v - 0.82f) * 2.2f;
                return new Color(c.r, c.g, c.b, Mathf.Clamp01(c.a * (0.35f + edge)));
            });
            var raw = SiteKit.Fill(parent, "Scrim", tex); raw.raycastTarget = false;
            return raw;
        }

        // ------------------------------------------------------------------ text
        public static TextMeshProUGUI Text(Transform parent, string text, HelmTextRole role, HelmTheme t, Color? color = null,
                                           TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, string name = "Text")
        {
            bool caps = t.CapsLabels && (role == HelmTextRole.Label || role == HelmTextRole.Caption);
            var style = FontStyles.Normal; float track = 0;
            TMP_FontAsset font = t.SansFont;
            switch (role)
            {
                case HelmTextRole.Display: case HelmTextRole.Title: font = t.DisplayFont; style = t.DisplayStyle; track = t.Id == HelmThemeId.Broadcast ? 1f : 0f; break;
                case HelmTextRole.Heading: style = t.Id == HelmThemeId.ChartRoom ? FontStyles.Normal : FontStyles.Bold; if (t.Id == HelmThemeId.ChartRoom) font = t.DisplayFont; break;
                case HelmTextRole.Label: style = FontStyles.Bold; track = t.LabelTracking; break;
                case HelmTextRole.Caption: track = t.LabelTracking * 0.6f; break;
                case HelmTextRole.Number: case HelmTextRole.NumberLarge: font = t.MonoFont; style = FontStyles.Bold; break;
            }
            if (t.Id == HelmThemeId.Broadcast && (role == HelmTextRole.Heading)) caps = true;
            var col = color ?? (role == HelmTextRole.Label || role == HelmTextRole.Caption ? t.TextDim : t.Text);
            var lbl = UIKit.Label(parent, caps ? text.ToUpperInvariant() : text, t.SizeOf(role), col, style, align, track, name);
            if (font != null) lbl.font = font;
            return lbl;
        }

        /// <summary>Text that wraps inside its rect (body copy).</summary>
        public static TextMeshProUGUI Para(Transform parent, string text, HelmTheme t, float size = -1, Color? color = null)
        {
            var p = Text(parent, text, HelmTextRole.Body, t, color ?? t.TextDim, TextAlignmentOptions.TopLeft, "Para");
            if (size > 0) p.fontSize = size;
            p.textWrappingMode = TextWrappingModes.Normal; p.lineSpacing = 6;
            return p;
        }

        // ------------------------------------------------------------------ buttons
        public enum ButtonKind { Primary, Secondary, Ghost }

        /// <summary>A themed button. Primary = accent fill (the one CTA per screen), Secondary = panel + hairline, Ghost = text only.</summary>
        public static HelmButton Button(Transform parent, string name, string label, ButtonKind kind, HelmTheme t, Action onClick, float fontSize = 18)
        {
            var img = UIKit.Img(parent, name, CornerSprite(t, true), Color.clear, true, true);
            var border = UIKit.Img(img.transform, "Border", HairSprite(t, true), Color.clear, true); UIKit.Stretch(border.rectTransform);
            var txt = Text(img.transform, t.CapsLabels ? label.ToUpperInvariant() : label, HelmTextRole.Heading, t, null, TextAlignmentOptions.Center, "Label");
            txt.fontSize = fontSize; txt.fontStyle = FontStyles.Bold; txt.characterSpacing = t.LabelTracking * 0.8f;
            UIKit.Stretch(txt.rectTransform, 12, 0, 12, 0);
            var btn = img.gameObject.AddComponent<Button>(); btn.transition = Selectable.Transition.None; btn.targetGraphic = img;
            var hb = img.gameObject.AddComponent<HelmButton>();
            hb.Init(t, kind, img, border, txt);
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return hb;
        }

        // ------------------------------------------------------------------ pills (single choice)
        /// <summary>A row of quick-select pills. Returns the group; onChange gets the new index.</summary>
        public static HelmPills Pills(RectTransform parent, HelmTheme t, IList<string> options, int index, Action<int> onChange, float height = 40, float gap = 8, float fontSize = 14)
        {
            var row = UIKit.Rect("Pills", parent);
            var g = row.gameObject.AddComponent<HelmPills>();
            g.Build(t, options, index, onChange, height, gap, fontSize);
            return g;
        }

        // ------------------------------------------------------------------ stat bar
        /// <summary>Label left, value right, thin track below with an accent fill. SetValue animates.</summary>
        public static HelmStatBar StatBar(RectTransform parent, HelmTheme t, string label, float width)
        {
            var rt = UIKit.Rect("Stat " + label, parent); rt.sizeDelta = new Vector2(width, 38);
            var sb = rt.gameObject.AddComponent<HelmStatBar>();
            sb.Build(t, label, width);
            return sb;
        }

        // ------------------------------------------------------------------ badge
        public static RectTransform Badge(Transform parent, string text, HelmTheme t, Color color, bool solid = false)
        {
            var img = UIKit.Img(parent, "Badge", CornerSprite(t, true), solid ? color : HelmTheme.A(color, 0.16f), true);
            if (!solid) { var b = UIKit.Img(img.transform, "Border", HairSprite(t, true), HelmTheme.A(color, 0.55f), true); UIKit.Stretch(b.rectTransform); }
            var l = Text(img.transform, text, HelmTextRole.Caption, t, solid ? t.AccentInk : color, TextAlignmentOptions.Center);
            l.fontStyle = FontStyles.Bold; UIKit.Stretch(l.rectTransform, 8, 0, 8, 0);
            float w = l.GetPreferredValues(l.text, 1000, 24).x + 20;
            img.rectTransform.sizeDelta = new Vector2(w, 24);
            return img.rectTransform;
        }
    }

    // ====================================================================== components

    /// <summary>Hover / press / selected states for HelmKit buttons. Eases only while changing (no idle per-frame writes).</summary>
    public sealed class HelmButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        HelmTheme _t; HelmKit.ButtonKind _kind; Image _fill, _border; public TextMeshProUGUI Label { get; private set; }
        bool _hover, _down, _selected; float _h, _p; bool _dirty = true;
        public bool Selected { get => _selected; set { if (_selected != value) { _selected = value; _dirty = true; enabled = true; } } }

        public void Init(HelmTheme t, HelmKit.ButtonKind kind, Image fill, Image border, TextMeshProUGUI label)
        { _t = t; _kind = kind; _fill = fill; _border = border; Label = label; Apply(); }

        public void OnPointerEnter(PointerEventData e) { _hover = true; enabled = true; }
        public void OnPointerExit(PointerEventData e) { _hover = false; _down = false; enabled = true; }
        public void OnPointerDown(PointerEventData e) { _down = true; enabled = true; }
        public void OnPointerUp(PointerEventData e) { _down = false; enabled = true; }
        public void OnSelect(BaseEventData e) { _hover = true; enabled = true; }      // gamepad / keyboard focus
        public void OnDeselect(BaseEventData e) { _hover = false; enabled = true; }

        void Update()
        {
            float k = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 18f);
            float h0 = _h, p0 = _p;
            _h = Mathf.Lerp(_h, _hover ? 1 : 0, k); _p = Mathf.Lerp(_p, _down ? 1 : 0, k);
            if (!_dirty && Mathf.Abs(_h - h0) < 1e-3f && Mathf.Abs(_p - p0) < 1e-3f) { _h = _hover ? 1 : 0; _p = _down ? 1 : 0; Apply(); enabled = false; return; }
            _dirty = false; Apply();
        }

        void Apply()
        {
            if (_t == null) return;
            Color fill, border, text;
            switch (_kind)
            {
                case HelmKit.ButtonKind.Primary:
                    fill = Color.Lerp(_t.Accent, Color.Lerp(_t.Accent, Color.white, 0.25f), _h); border = Color.clear; text = _t.AccentInk; break;
                case HelmKit.ButtonKind.Secondary:
                    fill = _selected ? _t.AccentSoft : Color.Lerp(_t.Panel, _t.PanelHi, _h);
                    border = _selected ? _t.LineHi : Color.Lerp(_t.Line, _t.LineHi, _h * 0.6f); text = _selected ? _t.Accent : _t.Text; break;
                default:
                    fill = HelmTheme.A(_t.AccentSoft, _t.AccentSoft.a * _h); border = Color.clear;
                    text = _selected ? _t.Accent : Color.Lerp(_t.TextDim, _t.Text, _h); break;
            }
            if (_fill.color != fill) _fill.color = fill;
            if (_border.color != border) _border.color = border;
            if (Label.color != text) Label.color = text;
            float s = 1f + 0.02f * _h - 0.03f * _p;
            var ls = new Vector3(s, s, 1);
            if (transform.localScale != ls) transform.localScale = ls;
        }
    }

    /// <summary>Single-choice pill row (time of day, sea state, graphics tier...).</summary>
    public sealed class HelmPills : MonoBehaviour
    {
        readonly List<HelmButton> _items = new List<HelmButton>();
        Action<int> _onChange; public int Index { get; private set; }
        public float Width { get; private set; }

        public void Build(HelmTheme t, IList<string> options, int index, Action<int> onChange, float height, float gap, float fontSize)
        {
            _onChange = onChange; Index = index;
            var rt = (RectTransform)transform; rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
            float x = 0;
            for (int i = 0; i < options.Count; i++)
            {
                int k = i;
                var b = HelmKit.Button(transform, "Pill " + options[i], options[i], HelmKit.ButtonKind.Secondary, t, () => Select(k, true), fontSize);
                float w = Mathf.Max(64, b.Label.GetPreferredValues(b.Label.text, 1000, height).x + 32);
                SiteKit.At((RectTransform)b.transform, x, 0, w, height);
                x += w + gap; _items.Add(b);
            }
            Width = Mathf.Max(0, x - gap); rt.sizeDelta = new Vector2(Width, height);
            Select(index, false);
        }

        public void Select(int i, bool notify)
        {
            Index = Mathf.Clamp(i, 0, _items.Count - 1);
            for (int j = 0; j < _items.Count; j++) _items[j].Selected = j == Index;
            if (notify) _onChange?.Invoke(Index);
        }
    }

    /// <summary>Spec bar: LABEL ............ value, with a 4 px track. SetValue eases the fill (no per-frame work at rest).</summary>
    public sealed class HelmStatBar : MonoBehaviour
    {
        RectTransform _fill; Image _fillImg; TextMeshProUGUI _value; float _target, _shown; float _w; HelmNumber _num;

        public void Build(HelmTheme t, string label, float width)
        {
            _w = width;
            var l = HelmKit.Text(transform, label, HelmTextRole.Label, t); SiteKit.At(l.rectTransform, 0, 0, width * 0.7f, 20);
            _value = HelmKit.Text(transform, "", HelmTextRole.Number, t, t.Text, TextAlignmentOptions.MidlineRight); SiteKit.At(_value.rectTransform, width * 0.5f, 0, width * 0.5f, 20);
            _value.fontSize = t.LabelSize + 3;
            _num = new HelmNumber(_value, t, 0);
            var track = HelmKit.Fill(transform, "Track", HelmTheme.A(t.Text, t.Id == HelmThemeId.ChartRoom ? 0.12f : 0.10f)); SiteKit.At(track.rectTransform, 0, 28, width, 4);
            _fillImg = HelmKit.Fill(track.transform, "Fill", t.Accent); _fill = _fillImg.rectTransform;
            _fill.anchorMin = new Vector2(0, 0); _fill.anchorMax = new Vector2(0, 1); _fill.pivot = new Vector2(0, 0.5f); _fill.sizeDelta = new Vector2(0, 0); _fill.anchoredPosition = Vector2.zero;
            if (t.Id == HelmThemeId.Broadcast) for (int i = 1; i < 10; i++) { var tick = HelmKit.Fill(track.transform, "Tick", new Color(0, 0, 0, 0.8f)); SiteKit.At(tick.rectTransform, width * i / 10f, 0, 2, 4); }
            enabled = false;
        }

        /// <summary>v01 drives the bar, display is the number printed (e.g. 42 kt -> 42, or 0-10 score).</summary>
        public void SetValue(float v01, float display, int decimals = 0, string suffix = null, Color? color = null)
        {
            _target = Mathf.Clamp01(v01); _num.Decimals = decimals; _num.Suffix = suffix; _num.Set(display);
            if (color.HasValue && _fillImg.color != color.Value) _fillImg.color = color.Value;
            enabled = true;
        }

        void Update()
        {
            _shown = Mathf.Lerp(_shown, _target, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 10f));
            if (Mathf.Abs(_shown - _target) < 0.002f) { _shown = _target; enabled = false; }
            _fill.sizeDelta = new Vector2(_w * _shown, 0);
        }
    }

    /// <summary>Zero-GC numeric readout: SetText with a cached format string, tabular via mspace, quantised dirty check.
    /// Formats are built only when Decimals/Suffix change (setup time), never per frame.</summary>
    public sealed class HelmNumber
    {
        readonly TMP_Text _text; readonly float _em; int _dec = -1; string _suffix; string _fmt; long _last = long.MinValue;
        static readonly float[] Pow = { 1, 10, 100, 1000 };

        public HelmNumber(TMP_Text text, HelmTheme t, int decimals, string suffix = null) { _text = text; _em = t.MonoEm; _suffix = suffix; Decimals = decimals; }

        public int Decimals { get => _dec; set { value = Mathf.Clamp(value, 0, 3); if (value != _dec) { _dec = value; _fmt = null; _last = long.MinValue; } } }
        public string Suffix { get => _suffix; set { if (value != _suffix) { _suffix = value; _fmt = null; _last = long.MinValue; } } }

        /// <summary>Writes only when the value changes at the shown precision.</summary>
        public void Set(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) v = 0;
            long q = (long)Mathf.Round(v * Pow[_dec]);
            if (q == _last) return;
            _last = q;
            if (_fmt == null)
                _fmt = "<mspace=" + _em.ToString(System.Globalization.CultureInfo.InvariantCulture) + "em>{0:" + _dec + "}</mspace>" + (_suffix ?? "");
            _text.SetText(_fmt, q / Pow[_dec]);
        }
    }
}
