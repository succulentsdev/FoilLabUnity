// WorldMapUI.cs - the venue tab's world map (foil-lab worldMap.js) over an IWorldMapStage: standing pins for every real
// place, merged into numbered bubbles when closer than 30 px (a bubble click zooms to fit its places, pushing the view
// on a stack; "World" pops it), labels right of a pin, else left, else hidden (the picked one always shows), and the
// card: the picked place's turning terrain model, name, subtitle and position. Drag pans, the wheel zooms.
using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public sealed class WorldMapUI : MonoBehaviour, IDragHandler, IBeginDragHandler, IEndDragHandler, IScrollHandler
    {
        const float Merge = 30f, MinW = 2.4f;
        static readonly Vector3 World = new Vector3(500, 470, 1000);
        static readonly Color PinInk = UIKit.Hex("#EDE8DC"), PinAccent = UIKit.Hex("#E67E22"), PinRing = new Color(0.031f, 0.071f, 0.125f, 0.85f);
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        sealed class Place { public int Venue; public VenueProfileSO V; public Vector2 M; public RectTransform Pin; public Image Dot, Glow; public TMP_Text Label; public RectTransform LabelRt; }
        sealed class Group { public List<Place> Members = new List<Place>(); public RectTransform Bubble; public TMP_Text Count; public Image Fill, Glow; public TMP_Text Label; public RectTransform LabelRt; }

        public CanvasGroup CanvasGroup { get; private set; }
        /// <summary>The tab's group: the map renders only while it shows.</summary>
        public CanvasGroup Gate;
        IWorldMapStage _stage; Action<int> _pick;
        RawImage _chart, _modelImg; RectTransform _view, _pins, _bubbles, _card;
        TMP_Text _cardName, _cardSub, _cardGeo; UIButtonFx _out;
        readonly List<Place> _places = new List<Place>();
        List<Group> _groups = new List<Group>();
        readonly List<Vector3> _stack = new List<Vector3>();
        Vector3 _vNow = World, _vFrom = World, _vTo = World; float _vT = 1f, _vDur = 0.6f;
        int _sel = -1; Canvas _canvas; Vector2 _px; bool _sized;

        public static WorldMapUI Build(RectTransform root, IWorldMapStage stage, VenueProfileSO[] venues, Action<int> pick)
        {
            var ui = root.gameObject.AddComponent<WorldMapUI>();
            ui._stage = stage; ui._pick = pick; ui.CanvasGroup = UIKit.Group(root);
            ui.Make(root, venues);
            return ui;
        }

        static float X(float lon) => (lon + 180f) / 360f * 1000f;
        static float Y(float lat) { float p = lat * Mathf.Deg2Rad; return 1000f / (2 * Mathf.PI) * (Mathf.PI - Mathf.Log(Mathf.Tan(Mathf.PI / 4 + p / 2))); }

        void Make(RectTransform root, VenueProfileSO[] venues)
        {
            var panel = UIKit.Panel(root, "MapPanel", 22, UIKit.GlassSolid); UIKit.Stretch(panel);
            _view = UIKit.Rect("Chart", panel); UIKit.Stretch(_view, 3, 3, 3, 3);
            _view.gameObject.AddComponent<RectMask2D>();
            _chart = _view.gameObject.AddComponent<RawImage>(); _chart.raycastTarget = true;
            _pins = UIKit.Rect("Pins", _view); UIKit.Stretch(_pins);
            _bubbles = UIKit.Rect("Bubbles", _view); UIKit.Stretch(_bubbles);

            for (int i = 0; i < venues.Length; i++)
            {
                var v = venues[i];
                if (v == null || v.isFantasy || !v.hasGeo) continue;
                var p = new Place { Venue = i, V = v, M = new Vector2(X(v.longitude), Y(v.latitude)) };
                int vi = i;
                p.Pin = MakeMarker(_pins, "Pin_" + v.id, () => _pick(vi), 14, out p.Dot, out p.Glow, out _, null);
                (p.Label, p.LabelRt) = MakeLabel(p.Pin, v.DisplayName);
                if (!v.available) p.Dot.color = new Color(PinInk.r, PinInk.g, PinInk.b, 0.45f);
                _places.Add(p);
            }

            var outFx = UIKit.Button(panel, "World", "‹  WORLD", BtnStyle.Secondary, new Vector2(120, 38), () => ZoomTo(_stack.Count > 0 ? _stack[_stack.Count - 1] : World, false), 14, 19);
            UIKit.Place((RectTransform)outFx.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(14, -14), new Vector2(120, 38));
            _out = outFx; _out.gameObject.SetActive(false);

            // the card, bottom left over the chart
            _card = UIKit.Panel(panel, "Card", 16, UIKit.A(UIKit.Hex("#081220"), 0.86f));
            UIKit.Place(_card, new Vector2(0, 0), new Vector2(0, 0), new Vector2(14, 14), new Vector2(560, 152));
            var mv = UIKit.Rect("Model", _card); UIKit.Place(mv, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(10, 0), new Vector2(198, 132));
            _modelImg = mv.gameObject.AddComponent<RawImage>(); _modelImg.raycastTarget = false;
            var txt = UIKit.Rect("Text", _card); UIKit.Place(txt, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(222, 0), new Vector2(326, 132));
            UIKit.VStack(txt, 4, 0, 10, 0, 0, TextAnchor.MiddleLeft);
            _cardName = UIKit.Label(txt, "", 26, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, 0.3f, "Name"); UIKit.Size(_cardName.rectTransform, -1, 34);
            _cardName.enableAutoSizing = true; _cardName.fontSizeMin = 16; _cardName.fontSizeMax = 26;
            _cardSub = UIKit.Label(txt, "", 16, UIKit.TextDim, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, 0.2f, "Sub"); UIKit.Size(_cardSub.rectTransform, -1, 42);
            _cardSub.enableWordWrapping = true;
            _cardGeo = UIKit.Label(txt, "", 13, UIKit.TextFaint, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, 0.6f, "Geo"); UIKit.Size(_cardGeo.rectTransform, -1, 20);
            foreach (var t in new[] { _cardName, _cardSub, _cardGeo }) t.raycastTarget = false;
        }

        RectTransform MakeMarker(Transform parent, string name, UnityEngine.Events.UnityAction click, float dot, out Image fill, out Image glow, out TMP_Text count, string text)
        {
            var rt = UIKit.Rect(name, parent); rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(44, 44);
            var hit = rt.gameObject.AddComponent<Image>(); hit.color = UIKit.Clear; hit.raycastTarget = true;
            var btn = rt.gameObject.AddComponent<Button>(); btn.transition = Selectable.Transition.None; btn.onClick.AddListener(click);
            // standing pin: a short stem from the ground shadow up to the head (the site's 3D pins)
            var shadow = UIKit.Img(rt, "Shadow", UIKit.Circle(), new Color(0, 0, 0, 0.55f)); UIKit.Place(shadow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, 4));
            var stem = UIKit.Img(rt, "Stem", null, new Color(PinInk.r, PinInk.g, PinInk.b, 0.7f)); UIKit.Place(stem.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0), Vector2.zero, new Vector2(2, 16));
            float lift = text == null ? 16 : 20, w = text == null ? dot : 26;
            glow = UIKit.Img(rt, "Glow", UIKit.Circle(), new Color(PinAccent.r, PinAccent.g, PinAccent.b, 0.28f)); UIKit.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, lift), new Vector2(w + 14, (text == null ? dot : 26) + 14));
            var ring = UIKit.Img(rt, "Ring", text == null ? UIKit.Circle() : UIKit.RoundRect(13), PinRing, text != null); UIKit.Place(ring.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, lift), new Vector2(w + 6, (text == null ? dot : 26) + 6));
            fill = UIKit.Img(rt, "Fill", text == null ? UIKit.Circle() : UIKit.RoundRect(13), PinInk, text != null); UIKit.Place(fill.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, lift), new Vector2(w, text == null ? dot : 26));
            count = null;
            if (text != null) { count = UIKit.Label(fill.transform, text, 13, UIKit.Hex("#0B1525"), FontStyles.Bold, TextAlignmentOptions.Center, 0f, "Count"); UIKit.Stretch(count.rectTransform); count.raycastTarget = false; }
            foreach (var g in rt.GetComponentsInChildren<Graphic>()) if (g != hit) g.raycastTarget = false;
            return rt;
        }

        (TMP_Text, RectTransform) MakeLabel(RectTransform marker, string text)
        {
            var bg = UIKit.Panel(marker, "Label", 7, new Color(0.031f, 0.071f, 0.125f, 0.72f), false, false);
            var t = UIKit.Label(bg, text, 13, PinInk, FontStyles.Bold, TextAlignmentOptions.Center, 0.1f, "Text"); t.raycastTarget = false;
            t.enableWordWrapping = false;
            float w = t.GetPreferredValues(text).x + 16;
            UIKit.Stretch(t.rectTransform);
            bg.anchorMin = bg.anchorMax = new Vector2(0.5f, 0.5f); bg.sizeDelta = new Vector2(w, 22);
            return (t, bg);
        }

        // ------------------------------------------------------------------ views
        Vector3 Fit(List<Place> ms)
        {
            float xa = float.MaxValue, xb = float.MinValue, ya = float.MaxValue, yb = float.MinValue;
            foreach (var p in ms) { xa = Mathf.Min(xa, p.M.x); xb = Mathf.Max(xb, p.M.x); ya = Mathf.Min(ya, p.M.y); yb = Mathf.Max(yb, p.M.y); }
            float bh = yb - ya, aspect = _px.y > 0 ? _px.x / _px.y : 2f;
            return new Vector3((xa + xb) / 2, (ya + yb) / 2 + bh * 0.1f, Mathf.Max(MinW, (xb - xa) * 1.7f, bh * 2.1f * aspect));
        }

        void ZoomTo(Vector3 v, bool? push)
        {
            if (push == true) _stack.Add(_vTo); else if (push == false && _stack.Count > 0) _stack.RemoveAt(_stack.Count - 1);
            _vFrom = _vNow; _vTo = v; _vT = 0;
            float span = Mathf.Abs(Mathf.Log(_vTo.z / Mathf.Max(_vFrom.z, 1e-3f)));
            _vDur = Mathf.Clamp(0.45f + span * 0.12f, 0.45f, 1.1f);
            Regroup(_vTo);
            _out.gameObject.SetActive(_stack.Count > 0 || _vTo.z < World.z * 0.95f);
        }

        Vector2 Px(Place p) => _stage.ToPixel(p.M);

        // greedy merge by screen distance at a view, repeated until nothing moves (worldMap.js cluster)
        void Regroup(Vector3 v)
        {
            _stage.SetView(v);
            var gs = new List<(List<Place> m, Vector2 px)>();
            foreach (var p in _places) gs.Add((new List<Place> { p }, Px(p)));
            for (bool again = true; again;)
            {
                again = false;
                for (int i = 0; i < gs.Count && !again; i++)
                    for (int j = i + 1; j < gs.Count && !again; j++)
                        if (Vector2.Distance(gs[i].px, gs[j].px) < Merge)
                        {
                            var m = new List<Place>(gs[i].m); m.AddRange(gs[j].m);
                            var c = Vector2.zero; foreach (var p in m) c += Px(p); c /= m.Count;
                            gs[i] = (m, c); gs.RemoveAt(j); again = true;
                        }
            }
            _stage.SetView(_vNow);
            foreach (var g in _groups) if (g.Bubble != null) Destroy(g.Bubble.gameObject);
            _groups = new List<Group>();
            foreach (var (m, _) in gs)
            {
                var g = new Group(); g.Members = m;
                foreach (var p in m) p.Pin.gameObject.SetActive(m.Count == 1);
                if (m.Count > 1)
                {
                    var members = m;
                    g.Bubble = MakeMarker(_bubbles, "Bubble", () => ZoomTo(Fit(members), true), 26, out g.Fill, out g.Glow, out g.Count, m.Count.ToString(Inv));
                    (g.Label, g.LabelRt) = MakeLabel(g.Bubble, m.Count + " places");
                }
                _groups.Add(g);
            }
            Restyle();
        }

        /// <summary>The menu picked a venue: pin colours and the card (zooms to it when it is inside a bubble).</summary>
        public void Select(int venue, bool instant)
        {
            _sel = venue;
            Place sp = _places.Find(q => q.Venue == venue);
            if (sp == null) { _card.gameObject.SetActive(false); Restyle(); return; }
            _card.gameObject.SetActive(true);
            _cardName.text = sp.V.DisplayName;
            _cardSub.text = string.IsNullOrEmpty(sp.V.mapSub) ? sp.V.location : sp.V.mapSub;
            float km = _stage.ModelSpanKm(sp.V.id);
            _cardGeo.text = Deg(sp.V.latitude, "N", "S") + "  ·  " + Deg(sp.V.longitude, "E", "W") + (km > 0 ? "  ·  " + km.ToString("0.#", Inv) + " km shown" : "") + (sp.V.available ? "" : "  ·  not in this build");
            bool model = _stage.ShowModel(sp.V.id);
            _modelImg.gameObject.SetActive(model);
            UIKit.Place((RectTransform)_cardName.transform.parent, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(model ? 222 : 18, 0), new Vector2(model ? 326 : 530, 132));
            if (_sized) { var g = _groups.Find(q => q.Members.Contains(sp)); if (g != null && g.Bubble != null) ZoomTo(Fit(g.Members), true); }
            Restyle();
        }

        static string Deg(float v, string pos, string neg) => Mathf.Abs(v).ToString("0.00", Inv) + "° " + (v >= 0 ? pos : neg);

        void Restyle()
        {
            foreach (var p in _places)
            {
                bool on = p.Venue == _sel;
                p.Dot.color = on ? PinAccent : new Color(PinInk.r, PinInk.g, PinInk.b, p.V.available ? 1f : 0.45f);
                p.Glow.enabled = on; p.Dot.rectTransform.sizeDelta = Vector2.one * (on ? 16 : 12);
                p.Label.color = on ? PinAccent : PinInk;
                p.Pin.SetAsLastSibling();
            }
            var sel = _places.Find(q => q.Venue == _sel); if (sel != null) sel.Pin.SetAsLastSibling();
            foreach (var g in _groups)
            {
                if (g.Bubble == null) continue;
                bool on = sel != null && g.Members.Contains(sel);
                g.Fill.color = on ? PinAccent : PinInk; g.Glow.enabled = on;
            }
        }

        // ------------------------------------------------------------------ frame
        void LateUpdate()
        {
            bool shown = (Gate != null ? Gate.alpha : CanvasGroup.alpha) > 0.01f && gameObject.activeInHierarchy;
            _stage.Visible = shown;
            if (!shown) return;
            if (_canvas == null) _canvas = GetComponentInParent<Canvas>();
            float sf = _canvas != null ? _canvas.scaleFactor : 1f;
            var r = _view.rect; var px = new Vector2(Mathf.Round(r.width * sf), Mathf.Round(r.height * sf));
            if (px != _px)
            {
                _px = px; _stage.SetViewport((int)px.x, (int)px.y);
                if (!_sized) { _sized = true; _vNow = _vFrom = _vTo = World; Regroup(_vTo); Select(_sel, true); }
                else Regroup(_vTo);
            }
            _stage.SetModelViewport(Mathf.RoundToInt(198 * sf), Mathf.RoundToInt(132 * sf));
            if (_chart.texture != _stage.ChartTexture) _chart.texture = _stage.ChartTexture;
            var mt = _stage.ModelTexture; if (_modelImg.texture != mt) _modelImg.texture = mt;

            if (_vT < 1f)
            {
                _vT = Mathf.Min(1f, _vT + Time.unscaledDeltaTime / _vDur);
                float e = _vT < 0.5f ? 4 * _vT * _vT * _vT : 1 - Mathf.Pow(-2 * _vT + 2, 3) / 2;   // ease in-out cubic
                _vNow = new Vector3(Mathf.Lerp(_vFrom.x, _vTo.x, e), Mathf.Lerp(_vFrom.y, _vTo.y, e), Mathf.Exp(Mathf.Lerp(Mathf.Log(_vFrom.z), Mathf.Log(_vTo.z), e)));
            }
            _stage.SetView(_vNow);
            Draw(sf);
        }

        void Draw(float sf)
        {
            var rect = _view.rect; float W = rect.width;
            Vector2 Ui(Vector2 p) => new Vector2(p.x / sf, -p.y / sf);   // chart px (top-left) -> local, top-left anchored
            foreach (var g in _groups)
            {
                var c = Vector2.zero; foreach (var p in g.Members) c += Px(p); c /= g.Members.Count;
                if (g.Bubble != null) g.Bubble.anchoredPosition = Ui(c);
                else g.Members[0].Pin.anchoredPosition = Ui(Px(g.Members[0]));
            }
            // labels: right of the marker, else left, else hidden (the picked one first, and always shown)
            var placed = new List<Rect>();
            var items = new List<(RectTransform m, RectTransform l, bool picked)>();
            Place sel = _places.Find(q => q.Venue == _sel);
            foreach (var g in _groups)
            {
                bool picked = sel != null && g.Members.Contains(sel);
                if (g.Bubble != null) items.Add((g.Bubble, g.LabelRt, picked)); else items.Add((g.Members[0].Pin, g.Members[0].LabelRt, picked));
            }
            items.Sort((a, b) => b.picked.CompareTo(a.picked));
            foreach (var (m, l, picked) in items)
            {
                var pos = m.anchoredPosition; float w = l.sizeDelta.x + 6, h = 18, y = pos.y + 16;
                var right = new Rect(pos.x + 18, y - h / 2, w, h); var left = new Rect(pos.x - 18 - w, y - h / 2, w, h);
                bool Ok(Rect b) => b.xMin >= 2 && b.xMax <= W - 2 && !placed.Exists(q => q.Overlaps(b)) && !items.Exists(o => o.m != m && new Rect(b.xMin - 8, b.yMin - 8, b.width + 16, b.height + 16).Contains(o.m.anchoredPosition));
                int k = Ok(right) ? 0 : Ok(left) ? 1 : -1;
                var box = k == 1 ? left : right;
                l.anchoredPosition = new Vector2(k == 1 ? -18 - w / 2 + 3 : 18 + w / 2 - 3, 16);
                l.gameObject.SetActive(k >= 0 || picked);
                placed.Add(box);
            }
        }

        // ------------------------------------------------------------------ input
        public void OnBeginDrag(PointerEventData e) { }
        public void OnDrag(PointerEventData e)
        {
            if (_px.x <= 0) return;
            float upp = _vNow.z / _px.x;   // Mercator units per screen pixel at the view centre
            _vNow = new Vector3(_vNow.x - e.delta.x * upp, Mathf.Clamp(_vNow.y + e.delta.y * upp * 1.4f, 100, 900), _vNow.z);
            _vFrom = _vTo = _vNow; _vT = 1f;
        }
        public void OnEndDrag(PointerEventData e) { Regroup(_vNow); _out.gameObject.SetActive(_stack.Count > 0 || _vNow.z < World.z * 0.95f); }
        public void OnScroll(PointerEventData e)
        {
            if (Mathf.Abs(e.scrollDelta.y) < 0.01f) return;
            var v = _vTo; v.z = Mathf.Clamp(v.z * (e.scrollDelta.y > 0 ? 0.7f : 1.43f), MinW, World.z);
            if (Mathf.Approximately(v.z, World.z)) v = World;
            ZoomTo(v, null);
        }
    }
}
