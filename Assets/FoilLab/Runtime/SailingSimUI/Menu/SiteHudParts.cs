// SiteHudParts.cs - small uGUI pieces for SiteHud (foil-lab's in-game UI, ui.js / style.css): the range slider with its
// bipolar orange fill and ring thumb, the 10 s ride sparkline, a <select>-like dropdown, and line icons drawn from bars
// and rings in place of the site's SVG icons.
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SailingSim.UI
{
    /// <summary>.fl-range: 24 px tall, 4 px track, the fill runs from the zero point (or the left end) to the value, 16 px thumb.</summary>
    public sealed class SiteSlider : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public float Min, Max = 1, Step, Value; public float? Zero;
        public Action<float> Changed;
        public bool Dragging { get; private set; }
        RectTransform _rt; Image _fill, _thumb, _halo; bool _hover;

        public static SiteSlider Build(Transform parent, float width, float min, float max, float step, float? zero)
        {
            var rt = UIKit.Rect("Range", parent); SiteKit.At(rt, 0, 0, width, 24);
            var hit = rt.gameObject.AddComponent<Image>(); hit.color = UIKit.Clear; hit.raycastTarget = true;
            var s = rt.gameObject.AddComponent<SiteSlider>();
            s._rt = rt; s.Min = min; s.Max = max; s.Step = step; s.Zero = zero;
            var track = UIKit.Img(rt, "Track", UIKit.RoundRect(2), SiteHud.Track, true); SiteKit.At(track.rectTransform, 0, 10, width, 4);
            s._fill = UIKit.Img(rt, "Fill", UIKit.RoundRect(2), SiteKit.Accent, true); SiteKit.At(s._fill.rectTransform, 0, 10, 0, 4);
            s._halo = UIKit.Img(rt, "Halo", UIKit.Circle(), SiteKit.A(SiteKit.Accent, 0.16f)); s._halo.rectTransform.anchorMin = s._halo.rectTransform.anchorMax = new Vector2(0, 0.5f); s._halo.rectTransform.sizeDelta = new Vector2(26, 26);
            s._thumb = UIKit.Img(rt, "Thumb", UIKit.Circle(), SiteKit.Accent); s._thumb.rectTransform.anchorMin = s._thumb.rectTransform.anchorMax = new Vector2(0, 0.5f); s._thumb.rectTransform.sizeDelta = new Vector2(16, 16);
            var core = UIKit.Img(s._thumb.rectTransform, "Core", UIKit.Circle(), UIKit.Hex("#0B0D0F")); UIKit.Place(core.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(11, 11));
            rt.gameObject.AddComponent<HoverFlag>().Set = h => s._hover = h;
            return s;
        }

        float Pos(float v) => Mathf.Clamp01((v - Min) / Mathf.Max(1e-6f, Max - Min));

        public void Set(float v)
        {
            Value = Mathf.Clamp(v, Min, Max);
            float w = _rt.rect.width > 0 ? _rt.rect.width : _rt.sizeDelta.x;
            float p = Pos(Value), z = Zero.HasValue ? Pos(Zero.Value) : 0f, a = Mathf.Min(p, z), b = Mathf.Max(p, z);
            SiteKit.At(_fill.rectTransform, a * w, 10, (b - a) * w, 4);
            float x = 8 + p * (w - 16);
            _thumb.rectTransform.anchoredPosition = new Vector2(x, 0); _halo.rectTransform.anchoredPosition = new Vector2(x, 0);
            _halo.enabled = _hover || Dragging;
        }

        void FromPointer(PointerEventData e)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_rt, e.position, e.pressEventCamera, out var lp)) return;
            var r = _rt.rect; float t = Mathf.Clamp01((lp.x - r.xMin - 8) / Mathf.Max(1, r.width - 16));
            float v = Min + t * (Max - Min); if (Step > 0) v = Mathf.Round((v - Min) / Step) * Step + Min;
            v = Mathf.Clamp(v, Min, Max);
            if (Mathf.Abs(v - Value) > 1e-6f) { Set(v); Changed?.Invoke(v); } else Set(v);
        }
        public void OnPointerDown(PointerEventData e) { Dragging = true; FromPointer(e); }
        public void OnDrag(PointerEventData e) => FromPointer(e);
        public void OnPointerUp(PointerEventData e) { Dragging = false; Set(Value); }
    }

    public sealed class HoverFlag : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Action<bool> Set;
        public void OnPointerEnter(PointerEventData e) => Set?.Invoke(true);
        public void OnPointerExit(PointerEventData e) => Set?.Invoke(false);
    }

    /// <summary>The ride sparkline: the last 10 s of ride height (cm), an orange 1.5 px line over a dashed calm-water line.</summary>
    public sealed class SparkGraphic : MaskableGraphic
    {
        public readonly List<Vector2> Samples = new List<Vector2>();   // (time s, ride cm)
        public float Now, Window = 10f;
        public Color LineCol = SiteKit.Accent, DotCol = SiteKit.Ink, CalmCol = new Color(120 / 255f, 170 / 255f, 220 / 255f, 0.45f);

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect; float W = r.width, H = r.height;
            if (Samples.Count < 2 || W <= 0) return;
            float cutoff = Now - Window, lo = float.PositiveInfinity, hi = float.NegativeInfinity;
            foreach (var s in Samples) { lo = Mathf.Min(lo, s.y); hi = Mathf.Max(hi, s.y); }
            if (hi - lo < 20) { float m = (hi + lo) / 2; lo = m - 10; hi = m + 10; }
            float pad = (hi - lo) * 0.12f; lo -= pad; hi += pad;
            Vector2 P(float t, float v) => new Vector2(r.xMin + (t - cutoff) / Window * W, r.yMin + 2 + (v - lo) / (hi - lo) * (H - 4));
            if (lo < 0 && hi > 0) for (float x = 0; x < W; x += 6) Seg(vh, new Vector2(r.xMin + x, P(0, 0).y), new Vector2(r.xMin + Mathf.Min(W, x + 3), P(0, 0).y), 1f, CalmCol);
            for (int i = 1; i < Samples.Count; i++) Seg(vh, P(Samples[i - 1].x, Samples[i - 1].y), P(Samples[i].x, Samples[i].y), 1.5f, LineCol);
            var end = P(Samples[Samples.Count - 1].x, Samples[Samples.Count - 1].y);   // the ink dot at "now"
            Seg(vh, end - new Vector2(0.8f, 0), end + new Vector2(0.8f, 0), 4f, DotCol);
        }

        static void Seg(VertexHelper vh, Vector2 a, Vector2 b, float w, Color c)
        {
            var d = b - a; if (d.sqrMagnitude < 1e-6f) return;
            var n = new Vector2(-d.y, d.x).normalized * (w / 2); int i = vh.currentVertCount;
            a -= d.normalized * (w / 2 * 0.6f); b += d.normalized * (w / 2 * 0.6f);
            vh.AddVert(a - n, c, Vector2.zero); vh.AddVert(a + n, c, Vector2.zero); vh.AddVert(b + n, c, Vector2.zero); vh.AddVert(b - n, c, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }
    }

    /// <summary>.fl-select: a small box with the current option; a click opens the option list over the panel.</summary>
    public sealed class SiteSelect : MonoBehaviour
    {
        public Action<int> Picked;
        public int Index { get; private set; }
        string[] _opts; TMP_Text _label; RectTransform _overlay, _list; RectTransform _box;

        public static SiteSelect Build(Transform parent, float width, string[] options, int index, RectTransform overlay)
        {
            var box = SiteKit.Box(parent, "Select", 6, new Color(1, 1, 1, 0.06f), new Color(1, 1, 1, 0.16f), true);
            SiteKit.At(box.rectTransform, 0, 0, width, 26);
            var s = box.gameObject.AddComponent<SiteSelect>();
            s._opts = options; s._overlay = overlay; s._box = box.rectTransform;
            s._label = SiteKit.Text(box.transform, "", 12, SiteKit.Ink); SiteKit.At(s._label.rectTransform, 7, 0, width - 26, 26); s._label.overflowMode = TextOverflowModes.Ellipsis;
            var ch = SiteKit.Arrow(box.transform, 2, 7, SiteKit.Muted); ch.anchorMin = ch.anchorMax = new Vector2(1, 0.5f); ch.anchoredPosition = new Vector2(-11, 0);
            SiteKit.Clickable(box.gameObject, s.Open);
            s.Select(index);
            return s;
        }

        public void Select(int i) { Index = Mathf.Clamp(i, 0, _opts.Length - 1); _label.text = _opts.Length > 0 ? _opts[Index] : ""; }

        void Open()
        {
            Close();
            var blocker = UIKit.Rect("SelectBlocker", _overlay); UIKit.Stretch(blocker);
            SiteKit.Clickable(blocker.gameObject, Close);
            // the list, under the box (above it when there is no room)
            var corners = new Vector3[4]; _box.GetWorldCorners(corners);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_overlay, RectTransformUtility.WorldToScreenPoint(null, corners[0]), null, out var bl);
            float w = _box.rect.width, h = Mathf.Min(_opts.Length * 26 + 8, 320);
            var list = SiteKit.Box(blocker, "List", 8, SiteHud.Solid, SiteKit.Line2, true);
            var lr = list.rectTransform; lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f); lr.pivot = new Vector2(0, 1);
            var orect = _overlay.rect; float y = bl.y - 4; if (y - h < orect.yMin + 8) y = bl.y + _box.rect.height + 4 + h;
            lr.anchoredPosition = new Vector2(bl.x, y); lr.sizeDelta = new Vector2(w, h);
            var view = UIKit.Rect("View", lr); UIKit.Stretch(view, 4, 4, 4, 4); view.gameObject.AddComponent<RectMask2D>();
            var vimg = view.gameObject.AddComponent<Image>(); vimg.color = UIKit.Clear;
            var content = UIKit.Rect("Content", view); content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1); content.sizeDelta = new Vector2(0, _opts.Length * 26);
            var sr = view.gameObject.AddComponent<ScrollRect>(); sr.horizontal = false; sr.content = content; sr.viewport = view; sr.scrollSensitivity = 26; sr.movementType = ScrollRect.MovementType.Clamped;
            for (int i = 0; i < _opts.Length; i++)
            {
                var row = SiteKit.Box(content, "Opt", 5, i == Index ? SiteKit.AccentSoft : UIKit.Clear, UIKit.Clear, true);
                var rr = row.rectTransform; rr.anchorMin = new Vector2(0, 1); rr.anchorMax = new Vector2(1, 1); rr.pivot = new Vector2(0.5f, 1); rr.anchoredPosition = new Vector2(0, -i * 26); rr.sizeDelta = new Vector2(0, 26);
                var t = SiteKit.Text(row.transform, _opts[i], 12, i == Index ? SiteKit.Ink : SiteKit.Ink2); UIKit.Stretch(t.rectTransform, 8, 0, 6, 0); t.overflowMode = TextOverflowModes.Ellipsis;
                var hv = row.gameObject.AddComponent<SiteKit.Hover>(); hv.UseColours = true; hv.Box = row; hv.Normal = row.color; hv.Hot = i == Index ? SiteKit.AccentSoft : SiteKit.A(SiteKit.Ink, 0.08f);
                int k = i; SiteKit.Clickable(row.gameObject, () => { Close(); if (k != Index) { Select(k); Picked?.Invoke(k); } });
            }
            if (Index * 26 > h - 30) sr.verticalNormalizedPosition = 1 - Mathf.Clamp01((Index * 26f) / Mathf.Max(1, _opts.Length * 26 - (h - 8)));
            _list = blocker;
        }

        void Close() { if (_list != null) Destroy(_list.gameObject); _list = null; }
        void OnDisable() => Close();
    }

    /// <summary>Line icons in a box of the site's SVG units (stroke 1.6, round caps), built from bars and rings.</summary>
    public static class SiteIcons
    {
        public static RectTransform Box(Transform parent, float size, float units = 20, float unitsH = -1)
        {
            if (unitsH < 0) unitsH = units;
            var rt = UIKit.Rect("Icon", parent); rt.sizeDelta = new Vector2(size, size * unitsH / units); rt.localScale = Vector3.one;
            var sc = rt.gameObject.AddComponent<IconScale>(); sc.K = size / units; sc.CX = units / 2; sc.CY = unitsH / 2;
            return rt;
        }
        sealed class IconScale : MonoBehaviour { public float K, CX, CY; }
        static float K(RectTransform icon) => icon.GetComponent<IconScale>().K;
        static Vector2 P(RectTransform icon, float x, float y, float units) { var s = icon.GetComponent<IconScale>(); return new Vector2((x - s.CX) * s.K, (s.CY - y) * s.K); }

        /// <summary>A stroke from (x0,y0) to (x1,y1) in SVG units (y down).</summary>
        public static Image Line(RectTransform icon, float x0, float y0, float x1, float y1, Color c, float stroke = 1.6f, float units = 20)
        {
            Vector2 a = P(icon, x0, y0, units), b = P(icon, x1, y1, units); float k = K(icon), w = Mathf.Max(1f, stroke * k);
            var img = UIKit.Img(icon, "L", UIKit.RoundRect(2), c, true);
            var rt = img.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = (a + b) / 2; rt.sizeDelta = new Vector2((b - a).magnitude + w, w);
            rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg);
            return img;
        }
        public static void Poly(RectTransform icon, Color c, float stroke, float units, params float[] xy)
        { for (int i = 2; i + 1 < xy.Length; i += 2) Line(icon, xy[i - 2], xy[i - 1], xy[i], xy[i + 1], c, stroke, units); }
        /// <summary>A circle outline (rx = ry) or an ellipse (scaled ring) at (cx, cy).</summary>
        public static Image Ring(RectTransform icon, float cx, float cy, float rx, float ry, Color c, float stroke = 1.6f, float units = 20)
        {
            float k = K(icon);
            int th = Mathf.Clamp(Mathf.RoundToInt(256f * stroke / (2 * Mathf.Min(rx, ry) + stroke)), 4, 60);
            var img = UIKit.Img(icon, "R", UIKit.Ring(th), c);
            var rt = img.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = P(icon, cx, cy, units); rt.sizeDelta = new Vector2((2 * rx + stroke) * k, (2 * ry + stroke) * k);
            return img;
        }
        public static Image Dot(RectTransform icon, float cx, float cy, float r, Color c, float units = 20)
        {
            float k = K(icon); var img = UIKit.Img(icon, "D", UIKit.Circle(), c);
            var rt = img.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = P(icon, cx, cy, units); rt.sizeDelta = new Vector2(2 * r * k, 2 * r * k);
            return img;
        }
        public static void Tint(RectTransform icon, Color c) { foreach (var g in icon.GetComponentsInChildren<Graphic>()) g.color = new Color(c.r, c.g, c.b, g.color.a > 0 ? c.a : 0); }

        // ui.js CAMERAS icons, and the dock's GFX / Menu icons
        public static RectTransform Camera(Transform parent, string id, float size, Color c)
        {
            var i = Box(parent, size);
            switch (id)
            {
                case "follow": Poly(i, c, 1.6f, 20, 4, 12.5f, 10, 6.5f, 16, 12.5f); Poly(i, c, 1.6f, 20, 4, 17, 10, 11, 16, 17); break;
                case "bow": Ring(i, 8.5f, 8.5f, 5, 5, c); Line(i, 12.3f, 12.3f, 17, 17, c); break;
                case "fpv": Ring(i, 10, 6, 2.6f, 2.6f, c); Poly(i, c, 1.6f, 20, 4.5f, 17.5f, 7, 14.6f, 10, 13.3f, 13, 14.6f, 15.5f, 17.5f); break;
                default: Ring(i, 10, 10, 8, 4.2f, c); Dot(i, 10, 10, 1.8f, c); Poly(i, c, 1.6f, 20, 15.5f, 4.6f, 17.8f, 6.5f, 15f, 7.4f); break;
            }
            return i;
        }
        public static RectTransform Gfx(Transform parent, float size, Color c)
        {
            var i = Box(parent, size); Ring(i, 10, 10, 2.5f, 2.5f, c);
            Line(i, 10, 2.5f, 10, 4.5f, c); Line(i, 10, 15.5f, 10, 17.5f, c); Line(i, 2.5f, 10, 4.5f, 10, c); Line(i, 15.5f, 10, 17.5f, 10, c);
            Line(i, 4.7f, 4.7f, 6.1f, 6.1f, c); Line(i, 13.9f, 13.9f, 15.3f, 15.3f, c); Line(i, 15.3f, 4.7f, 13.9f, 6.1f, c); Line(i, 6.1f, 13.9f, 4.7f, 15.3f, c);
            return i;
        }
        public static RectTransform Gear(Transform parent, float size, Color c)
        {
            var i = Box(parent, size); Ring(i, 10, 10, 2.6f, 2.6f, c); Ring(i, 10, 10, 5.6f, 5.6f, c);
            for (int k = 0; k < 8; k++) { float a = k * Mathf.PI / 4; Line(i, 10 + Mathf.Cos(a) * 6.4f, 10 + Mathf.Sin(a) * 6.4f, 10 + Mathf.Cos(a) * 8.2f, 10 + Mathf.Sin(a) * 8.2f, c, 2.2f); }
            return i;
        }
        public static RectTransform Sliders(Transform parent, float size, Color c)
        {
            var i = Box(parent, size);
            Line(i, 3, 6, 10.5f, 6, c); Line(i, 15.5f, 6, 17, 6, c); Line(i, 3, 14, 4.5f, 14, c); Line(i, 9.5f, 14, 17, 14, c);
            Ring(i, 13, 6, 2.3f, 2.3f, c); Ring(i, 7, 14, 2.3f, 2.3f, c);
            return i;
        }
        public static RectTransform Play(Transform parent, float size, Color c)
        {
            var i = Box(parent, size); var t = UIKit.Img(i, "T", UIKit.Triangle(), c); var rt = t.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(11 * size / 20, 9 * size / 20); rt.localRotation = Quaternion.Euler(0, 0, -90); rt.anchoredPosition = new Vector2(size * 0.04f, 0);
            return i;
        }
        public static RectTransform Reset(Transform parent, float size, Color c)
        {
            var i = Box(parent, size);
            for (int k = 0; k < 10; k++) { float a0 = Mathf.Lerp(-0.25f, 4.2f, k / 10f), a1 = Mathf.Lerp(-0.25f, 4.2f, (k + 1) / 10f); Line(i, 10 + Mathf.Cos(a0) * 5.5f, 10 - Mathf.Sin(a0) * 5.5f, 10 + Mathf.Cos(a1) * 5.5f, 10 - Mathf.Sin(a1) * 5.5f, c); }
            Poly(i, c, 1.6f, 20, 5.5f, 2.8f, 5.5f, 6.4f, 9.1f, 6.4f);
            return i;
        }

        // ui.js foilIcon: the starboard hull from astern, the foil, the flying waterline dashed (48 × 40 units)
        public static RectTransform Foil(Transform parent, string id, float w, Color foil)
        {
            var i = Box(parent, w, 48, 40);
            for (float x = 2; x < 46; x += 5) Line(i, x, 23, Mathf.Min(46, x + 2.5f), 23, SiteKit.A(SiteHud.Wet, 0.55f), 1, 48);
            var hull = SiteKit.Box(i, "Hull", 3, SiteKit.A(SiteKit.Ink, 0.16f), SiteKit.A(SiteKit.Ink, 0.45f));
            var hr = hull.rectTransform; float k = w / 48f; hr.anchorMin = hr.anchorMax = hr.pivot = new Vector2(0.5f, 0.5f);
            hr.anchoredPosition = new Vector2((39 - 24) * k, (20 - 9) * k); hr.sizeDelta = new Vector2(14 * k, 8 * k);
            switch (id)
            {
                case "J": Poly(i, foil, 2.6f, 48, 34, 9, 34, 28, 33.6f, 31.2f, 31.8f, 33, 28.4f, 33.2f, 8, 21); break;
                case "Z": Poly(i, foil, 2.6f, 48, 34, 9, 34, 18, 23, 29, 10, 29); break;
                case "T": Line(i, 34, 9, 34, 31, foil, 2.6f, 48); Line(i, 23, 31, 45, 31, foil, 2.6f, 48); break;
                default: Line(i, 34, 9, 34, 14, foil, 2.6f, 48); break;
            }
            return i;
        }
    }
}
