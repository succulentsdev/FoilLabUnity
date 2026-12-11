// FleetUI.cs - the setup screen's boat section (boatCarousel.js / menu.css .fm-fleet-*): the 3D row (IFleetStage) in a
// rounded stage, then the caption under it (‹ arrow, "Group · i of N", name, "sub · LOA m long", arrow ›; arrows off at
// the ends) and the class strip: four groups by length, each with a dot per boat (the current one orange and larger).
// Drag the row (with a fling), tap a boat, or wheel over it to step. Lays itself out at the given width.
using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public sealed class FleetUI : MonoBehaviour, IPointerDownHandler, IDragHandler, IEndDragHandler, IPointerClickHandler, IScrollHandler
    {
        static readonly (string name, float max)[] Groups = { ("Dinghies and beach cats", 5.6f), ("Sportboats and small foilers", 12f), ("Grand prix racers", 25f), ("Maxis", float.MaxValue) };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public CanvasGroup Gate;
        public float Height { get; private set; }
        IFleetStage _stage; FleetEntry[] _b; Action<int> _pick;
        RectTransform _view; RawImage _img; Canvas _canvas;
        TMP_Text _grp, _name, _sub; Image _prev, _next; Image[] _segs; TMP_Text[] _segText; Image[] _dots; int[] _g;
        int _index = -1; float _pos, _vel, _lastDragT; bool _dragging, _dragged;

        public static FleetUI Build(RectTransform root, float width, float stageH, IFleetStage stage, FleetEntry[] boats, Action<int> pick)
        {
            var ui = root.gameObject.AddComponent<FleetUI>();
            ui._stage = stage; ui._b = boats; ui._pick = pick;
            ui.Make(width, stageH);
            return ui;
        }

        void Make(float W, float hs)
        {
            var box = SiteKit.Box(transform, "Stage", 20, SiteKit.A(SiteKit.Night, 0f), SiteKit.Line, true);
            SiteKit.At(box.rectTransform, 0, 0, W, hs);
            box.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            box.color = UIKit.Hex("#050a14");
            _view = UIKit.Rect("Row", box.transform); UIKit.Stretch(_view);
            _img = _view.gameObject.AddComponent<RawImage>(); _img.raycastTarget = true;
            // the stage's own glow: radial-gradient(90% 80% at 50% 70%, rgba(40,70,105,.32), transparent 70%), drawn over the row additively-ish
            var glow = SiteKit.Fill(box.transform, "Glow", SiteKit.Gradient("fleet-glow-bg", 96, 48, (u, v) =>
            { float r = SiteKit.Radial(u, v, 0.9f, 0.8f, 0.5f, 0.7f, 1f); return new Color(40 / 255f, 70 / 255f, 105 / 255f, Mathf.Lerp(0.32f, 0f, Mathf.Clamp01(r / 0.7f)) * 0.6f); }));

            // caption: 44 | text | 44
            float y = hs + 10;
            var cap = UIKit.Rect("Caption", transform); SiteKit.At(cap, 0, y, W, 70);
            _prev = ArrowButton(cap, -1, 0); _next = ArrowButton(cap, 1, W - 44);
            _grp = SiteKit.Caps(cap, "", 11, SiteKit.Accent, 0.08f); _grp.alignment = TextAlignmentOptions.Center; SiteKit.At(_grp.rectTransform, 54, 2, W - 108, 16);
            _name = SiteKit.Text(cap, "", 26, SiteKit.Ink, true, TextAlignmentOptions.Center); SiteKit.At(_name.rectTransform, 54, 20, W - 108, 30); _name.characterSpacing = -2f;
            _sub = SiteKit.Text(cap, "", 13, SiteKit.Ink2, false, TextAlignmentOptions.Center); SiteKit.At(_sub.rectTransform, 54, 51, W - 108, 18);
            y += 70 + 12;

            // the strip: four segments, a dot button per boat
            _g = new int[_b.Length];
            for (int i = 0; i < _b.Length; i++) { int k = 0; while (k < Groups.Length - 1 && _b[i].Loa > Groups[k].max) k++; _g[i] = k; }
            float sw = (W - 8 * 3) / 4f, sh = 0;
            _segs = new Image[4]; _segText = new TMP_Text[4]; _dots = new Image[_b.Length];
            int perRow = Mathf.Max(1, Mathf.FloorToInt((sw - 20) / 24));
            for (int s = 0; s < 4; s++) { int n = 0; foreach (var g in _g) if (g == s) n++; sh = Mathf.Max(sh, 8 + 15 + 4 + Mathf.CeilToInt(Mathf.Max(1, n) / (float)perRow) * 28 + 8); }
            for (int s = 0; s < 4; s++)
            {
                var seg = SiteKit.Box(transform, "Seg" + s, 12, UIKit.Clear, SiteKit.Line);
                SiteKit.At(seg.rectTransform, s * (sw + 8), y, sw, sh);
                _segs[s] = seg;
                _segText[s] = SiteKit.Text(seg.transform, Groups[s].name, 12, SiteKit.Muted); SiteKit.At(_segText[s].rectTransform, 10, 8, sw - 20, 15);
                int c = 0;
                for (int i = 0; i < _b.Length; i++)
                {
                    if (_g[i] != s) continue;
                    var hit = UIKit.Rect("Dot_" + _b[i].Id, seg.transform); SiteKit.At(hit, 10 + (c % perRow) * 24, 8 + 15 + 4 + (c / perRow) * 28, 24, 28);
                    int bi = i; SiteKit.Clickable(hit.gameObject, () => _pick(bi));
                    var d = UIKit.Img(hit, "Dot", UIKit.Circle(), SiteKit.A(SiteKit.Ink, 0.28f)); UIKit.Place(d.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(8, 8));
                    _dots[i] = d; c++;
                }
            }
            Height = y + sh;
        }

        Image ArrowButton(RectTransform parent, int dir, float x)
        {
            var b = SiteKit.Box(parent, dir < 0 ? "Prev" : "Next", 14, SiteKit.A(SiteKit.Ink, 0.08f), SiteKit.Line, true);
            SiteKit.At(b.rectTransform, x, 13, 44, 44);
            var a = SiteKit.Arrow(b.transform, dir, 14, SiteKit.Ink); a.anchoredPosition = Vector2.zero;
            SiteKit.Clickable(b.gameObject, () => { int k = Mathf.Clamp(_index + dir, 0, _b.Length - 1); if (k != _index) _pick(k); });
            var h = b.gameObject.AddComponent<SiteKit.Hover>(); h.UseColours = true; h.Box = b; h.Normal = SiteKit.A(SiteKit.Ink, 0.08f); h.Hot = SiteKit.A(SiteKit.Ink, 0.14f);
            return b;
        }

        /// <summary>The menu picked a boat: caption, arrows, strip, and the row eases to it.</summary>
        public void Select(int i, bool instant)
        {
            if (_b.Length == 0) return;
            i = Mathf.Clamp(i, 0, _b.Length - 1);
            _index = i; _pos = i; _vel = 0; _dragged = false;
            _stage.LookAt(i, instant);
            var b = _b[i];
            _grp.text = (Groups[_g[i]].name + " · " + (i + 1) + " of " + _b.Length).ToUpperInvariant();
            _name.text = b.Name;
            _sub.text = (string.IsNullOrEmpty(b.Sub) ? "" : b.Sub + " · ") + b.Loa.ToString(b.Loa < 10 ? "0.00" : "0.0", Inv) + " m long";
            SetArrow(_prev, i > 0); SetArrow(_next, i < _b.Length - 1);
            for (int s = 0; s < 4; s++)
            {
                bool on = s == _g[i];
                _segs[s].color = on ? SiteKit.A(SiteKit.Ink, 0.04f) : UIKit.Clear; SiteKit.SetBorder(_segs[s], on ? SiteKit.Line2 : SiteKit.Line);
                _segText[s].color = on ? SiteKit.Ink : SiteKit.Muted;
            }
            for (int k = 0; k < _dots.Length; k++) { bool on = k == i; _dots[k].color = on ? SiteKit.Accent : SiteKit.A(SiteKit.Ink, 0.28f); _dots[k].rectTransform.localScale = Vector3.one * (on ? 1.45f : 1f); }
        }

        static void SetArrow(Image b, bool on)
        {
            var g = b.GetComponent<CanvasGroup>(); if (g == null) g = b.gameObject.AddComponent<CanvasGroup>();   // ?? skips Unity's fake-null
            g.alpha = on ? 1f : 0.3f; g.interactable = on; g.blocksRaycasts = on;
        }

        void OnDisable() { if (_stage != null) _stage.Visible = false; }

        void LateUpdate()
        {
            bool shown = (Gate == null || Gate.alpha > 0.01f) && gameObject.activeInHierarchy;
            _stage.Visible = shown;
            if (!shown) return;
            if (_canvas == null) _canvas = GetComponentInParent<Canvas>();
            float sf = _canvas != null ? _canvas.scaleFactor : 1f;
            var r = _view.rect;
            _stage.SetViewport(Mathf.RoundToInt(r.width * sf), Mathf.RoundToInt(r.height * sf));
            if (_img.texture != _stage.Texture) _img.texture = _stage.Texture;
            _img.color = _img.texture != null ? Color.white : UIKit.Clear;

            // a fling coasts, then settles on the nearest boat
            if (!_dragging && _dragged)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                _pos = Mathf.Clamp(_pos + _vel * dt, 0, _b.Length - 1);
                _vel *= Mathf.Exp(-dt * 4f);
                _stage.LookAt(_pos, true);
                if (Mathf.Abs(_vel) < 0.6f) { _dragged = false; int k = Mathf.Clamp(Mathf.RoundToInt(_pos), 0, _b.Length - 1); if (k != _index) _pick(k); else _stage.LookAt(k, false); }
            }
        }

        public void OnPointerDown(PointerEventData e) { _dragging = false; _vel = 0; }
        public void OnDrag(PointerEventData e)
        {
            if (!_dragging) { _dragging = true; _dragged = true; _pos = _index; }
            float ppb = Mathf.Max(80f, _view.rect.width * 0.4f);   // a drag of ~40% of the stage moves one boat
            float d = -e.delta.x / ppb, dt = Mathf.Max(Time.unscaledDeltaTime, 0.001f);
            _pos = Mathf.Clamp(_pos + d, -0.3f, _b.Length - 0.7f);
            _vel = Mathf.Lerp(_vel, d / dt, 0.5f); _lastDragT = Time.unscaledTime;
            _stage.LookAt(_pos, true);
        }
        public void OnEndDrag(PointerEventData e) { _dragging = false; if (Time.unscaledTime - _lastDragT > 0.08f) _vel = 0; }
        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging || _dragged) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_view, e.position, e.pressEventCamera, out var lp)) return;
            var r = _view.rect; if (!r.Contains(lp)) return;
            int k = _stage.Pick(new Vector2((lp.x - r.xMin) / r.width, (lp.y - r.yMin) / r.height));
            if (k >= 0 && k != _index) _pick(k);
        }
        public void OnScroll(PointerEventData e)
        {
            if (Mathf.Abs(e.scrollDelta.x) < 0.01f) { ExecuteEvents.ExecuteHierarchy(transform.parent.gameObject, e, ExecuteEvents.scrollHandler); return; }   // vertical wheel scrolls the page
            int k = Mathf.Clamp(_index + (e.scrollDelta.x > 0 ? 1 : -1), 0, _b.Length - 1); if (k != _index) _pick(k);
        }
    }
}
