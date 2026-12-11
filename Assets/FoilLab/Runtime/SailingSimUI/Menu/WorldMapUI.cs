// WorldMapUI.cs - foil-lab's world map (worldMap.js / worldMap.css) over an IWorldMapStage: the tilted chart in a 2:1
// box with darker edges, a "N places to sail" chip, a north mark, standing ring pins (the picked one orange with a
// pulsing ring) that merge into numbered bubbles closer than 30 px (a bubble zooms to fit its places, pushing the view
// on a stack; "World" pops it), labels right of a pin, else left, else hidden (the picked one always shows); under it a
// row of place chips that fly to each place, and the card: the place's turning terrain model, kind, name, subtitle,
// size and peak, position. Drag pans, the wheel zooms. Lays itself out from the top of its root at the given width.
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
        const float Merge = 30f, MinW = 2.4f, ModelW = 180, ModelH = 116;
        static readonly Vector3 World = new Vector3(500, 470, 1000);
        static readonly Color LabelBg = new Color(8 / 255f, 18 / 255f, 32 / 255f, 0.8f), Halo = new Color(8 / 255f, 18 / 255f, 32 / 255f, 0.85f);
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly Dictionary<string, string> Kind = new Dictionary<string, string>
        { { "cda", "Lake" }, { "tahoe", "Lake" }, { "garda", "Lake" }, { "sfbay", "Bay" }, { "goldengate", "Bay" }, { "sydney", "Harbour" }, { "hoodriver", "River gorge" }, { "ocean", "Open ocean" }, { "r2ak", "Race route" } };

        sealed class Place { public int Venue; public VenueProfileSO V; public Vector2 M; public RectTransform Pin, Ping; public Image Ring, Core, Glow, Stem; public TMP_Text Label; public Image LabelBox; public Image Chip; public TMP_Text ChipText; }
        sealed class Group { public List<Place> Members = new List<Place>(); public RectTransform Bubble; public Image Fill, Glow; public TMP_Text Label; public Image LabelBox; }

        /// <summary>The section's group: the map renders only while it shows.</summary>
        public CanvasGroup Gate;
        public float Height { get; private set; }
        IWorldMapStage _stage; Action<int> _pick;
        RawImage _chart, _modelImg; RectTransform _view, _pins, _bubbles, _card, _cardText, _chipsContent, _facts; ScrollRect _chips;
        TMP_Text _kind, _cardName, _cardSub, _cardGeo; GameObject _out, _count;
        readonly List<Place> _places = new List<Place>();
        List<Group> _groups = new List<Group>();
        readonly List<Vector3> _stack = new List<Vector3>();
        Vector3 _vNow = World, _vFrom = World, _vTo = World; float _vT = 1f, _vDur = 0.6f;
        int _sel = -1; Canvas _canvas; Vector2 _px; bool _sized;

        public static WorldMapUI Build(RectTransform root, float width, IWorldMapStage stage, VenueProfileSO[] venues, Action<int> pick)
        {
            var ui = root.gameObject.AddComponent<WorldMapUI>();
            ui._stage = stage; ui._pick = pick;
            ui.Make(root, width, venues);
            return ui;
        }

        static float X(float lon) => (lon + 180f) / 360f * 1000f;
        static float Y(float lat) { float p = lat * Mathf.Deg2Rad; return 1000f / (2 * Mathf.PI) * (Mathf.PI - Mathf.Log(Mathf.Tan(Mathf.PI / 4 + p / 2))); }

        void Make(RectTransform root, float W, VenueProfileSO[] venues)
        {
            float hs = Mathf.Min(W / 2f, 460f);
            // .wm-stage: rounded, hairline border, chart inside
            var box = SiteKit.Box(root, "Stage", 18, UIKit.Hex("#081220"), SiteKit.Line2);
            SiteKit.At(box.rectTransform, 0, 0, W, hs);
            box.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            SiteKit.Fill(box.transform, "Bg", SiteKit.Gradient("wm-bg", 128, 64, (u, v) => SiteKit.Stops(SiteKit.Radial(u, v, 0.9f, 0.7f, 0.5f, 1f, 1f), (0f, UIKit.Hex("#13253d")), (0.55f, UIKit.Hex("#081220")), (1f, UIKit.Hex("#040a14")))));
            _view = UIKit.Rect("Chart", box.transform); UIKit.Stretch(_view);
            _chart = _view.gameObject.AddComponent<RawImage>(); _chart.raycastTarget = true;
            SiteKit.Fill(_view, "Shade", SiteKit.Gradient("wm-shade", 128, 64, (u, v) =>
            {
                float a1 = Mathf.Lerp(0.75f, 0f, Mathf.Clamp01(v / 0.26f));
                float r = SiteKit.Radial(u, v, 1.2f, 0.9f, 0.5f, 0.6f, 1f), a2 = Mathf.Lerp(0f, 0.55f, Mathf.Clamp01((r - 0.55f) / 0.45f));
                return new Color(4 / 255f, 10 / 255f, 20 / 255f, 1 - (1 - a1) * (1 - a2));
            }));
            _pins = UIKit.Rect("Pins", _view); UIKit.Stretch(_pins);
            _bubbles = UIKit.Rect("Bubbles", _view); UIKit.Stretch(_bubbles);

            for (int i = 0; i < venues.Length; i++)
            {
                var v = venues[i];
                if (v == null || v.isFantasy || !v.hasGeo) continue;
                var p = new Place { Venue = i, V = v, M = new Vector2(X(v.longitude), Y(v.latitude)) };
                int vi = i;
                MakePin(p, () => _pick(vi));
                (p.Label, p.LabelBox) = MakeLabel(p.Pin, v.DisplayName);
                _places.Add(p);
            }

            // .wm-count, .wm-north, .wm-out
            var count = SiteKit.Box(box.transform, "Count", 15, new Color(8 / 255f, 18 / 255f, 32 / 255f, 0.7f), SiteKit.Line2);
            var ct = SiteKit.Caps(count.transform, _places.Count + " places to sail", 10.5f, SiteKit.Ink2, 0.1f);
            SiteKit.At(count.rectTransform, 12, 12, ct.GetPreferredValues().x + 22, 30); UIKit.Stretch(ct.rectTransform, 11, 0, 11, 0);
            _count = count.gameObject;
            var north = UIKit.Rect("North", box.transform); north.anchorMin = north.anchorMax = north.pivot = new Vector2(1, 1); north.anchoredPosition = new Vector2(-12, -10); north.sizeDelta = new Vector2(16, 26);
            var tri = UIKit.Img(north, "Arrow", UIKit.Triangle(), SiteKit.Accent); UIKit.Place(tri.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(10, 11));
            var nt = SiteKit.Text(north, "N", 10, SiteKit.Muted, false, TextAlignmentOptions.Center); UIKit.Place(nt.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(16, 13));
            var outB = SiteKit.Box(box.transform, "World", 17, new Color(8 / 255f, 18 / 255f, 32 / 255f, 0.78f), SiteKit.Line2, true);
            SiteKit.At(outB.rectTransform, 10, 10, 96, 34);
            var ot = SiteKit.Text(outB.transform, "‹  World", 12.5f, SiteKit.Ink, true, TextAlignmentOptions.Center); UIKit.Stretch(ot.rectTransform);
            SiteKit.Clickable(outB.gameObject, () => ZoomTo(_stack.Count > 0 ? _stack[_stack.Count - 1] : World, false));
            _out = outB.gameObject; _out.SetActive(false);

            // .wm-list: the place chips
            float y = hs + 10;
            var list = UIKit.Rect("Chips", root); SiteKit.At(list, 0, y, W, 36);
            list.gameObject.AddComponent<RectMask2D>();
            var hit = list.gameObject.AddComponent<Image>(); hit.color = UIKit.Clear;
            _chipsContent = UIKit.Rect("Content", list); _chipsContent.anchorMin = _chipsContent.anchorMax = _chipsContent.pivot = new Vector2(0, 1);
            _chips = list.gameObject.AddComponent<ScrollRect>(); _chips.horizontal = true; _chips.vertical = false; _chips.content = _chipsContent; _chips.movementType = ScrollRect.MovementType.Clamped; _chips.scrollSensitivity = 30;
            float cx = 1;
            foreach (var p in _places)
            {
                var chip = SiteKit.Box(_chipsContent, "Chip_" + p.V.id, 17, SiteKit.A(SiteKit.Ink, 0.04f), SiteKit.Line, true);
                var t = SiteKit.Text(chip.transform, p.V.DisplayName, 13, SiteKit.Ink2, true, TextAlignmentOptions.Center);
                float w = t.GetPreferredValues().x + 26;
                SiteKit.At(chip.rectTransform, cx, 1, w, 34); UIKit.Stretch(t.rectTransform);
                var pp = p; SiteKit.Clickable(chip.gameObject, () => GoTo(pp));
                p.Chip = chip; p.ChipText = t; cx += w + 6;
            }
            _chipsContent.sizeDelta = new Vector2(cx, 36);
            y += 36 + 8;

            // .wm-card
            float tw = W - ModelW - 44;
            _card = SiteKit.Box(root, "Card", 16, SiteKit.A(SiteKit.Ink, 0.04f), SiteKit.Line).rectTransform;
            SiteKit.At(_card, 0, y, W, ModelH + 20);
            var thumb = UIKit.Img(_card, "Model", UIKit.RoundRect(10), UIKit.Hex("#0b1a2c"), true);
            SiteKit.At(thumb.rectTransform, 10, 10, ModelW, ModelH); thumb.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var mv = UIKit.Rect("Img", thumb.transform); UIKit.Stretch(mv);
            _modelImg = mv.gameObject.AddComponent<RawImage>(); _modelImg.raycastTarget = false;
            _cardText = UIKit.Rect("Text", _card); SiteKit.At(_cardText, 10 + ModelW + 14, 10, tw, ModelH);
            _kind = SiteKit.Caps(_cardText, "", 10, SiteKit.Accent, 0.12f); SiteKit.At(_kind.rectTransform, 0, 14, tw, 14);
            _cardName = SiteKit.Text(_cardText, "", 19, SiteKit.Ink, true); SiteKit.At(_cardName.rectTransform, 0, 30, tw, 24);
            _cardSub = SiteKit.Text(_cardText, "", 13, SiteKit.Ink2); SiteKit.At(_cardSub.rectTransform, 0, 56, tw, 18);
            _cardSub.overflowMode = TextOverflowModes.Ellipsis;
            _facts = UIKit.Rect("Facts", _cardText); SiteKit.At(_facts, 0, 79, tw, 22);
            _cardGeo = SiteKit.Text(_facts, "", 10.5f, SiteKit.Muted, false, TextAlignmentOptions.MidlineLeft, 4f, "Geo");

            Height = y + ModelH + 20;
        }

        void MakePin(Place p, Action click)
        {
            var rt = UIKit.Rect("Pin_" + p.V.id, _pins); rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(44, 44);
            SiteKit.Clickable(rt.gameObject, click);
            var shadow = UIKit.Img(rt, "Shadow", UIKit.Circle(), new Color(0, 0, 0, 0.55f)); UIKit.Place(shadow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, 4));
            p.Stem = UIKit.Img(rt, "Stem", UIKit.Fade(true), SiteKit.A(SiteKit.Ink, 0.8f)); UIKit.Place(p.Stem.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0), Vector2.zero, new Vector2(2, 16));
            p.Glow = UIKit.Img(rt, "Glow", UIKit.Circle(), SiteKit.A(SiteKit.Accent, 0.28f)); UIKit.Place(p.Glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 16), new Vector2(30, 30));
            var ping = UIKit.Img(rt, "Ping", UIKit.Ring(8), SiteKit.A(SiteKit.Accent, 0.7f)); UIKit.Place(ping.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 16), new Vector2(34, 34)); p.Ping = ping.rectTransform;
            var halo = UIKit.Img(rt, "Halo", UIKit.Circle(), Halo); UIKit.Place(halo.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 16), new Vector2(16, 16));
            p.Ring = UIKit.Img(halo.rectTransform, "Ring", UIKit.Circle(), SiteKit.Ink); UIKit.Place(p.Ring.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12, 12));
            p.Core = UIKit.Img(p.Ring.rectTransform, "Core", UIKit.Circle(), SiteKit.Deep); UIKit.Place(p.Core.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(7, 7));
            p.Pin = rt;
        }

        RectTransform MakeBubble(Group g, int n)
        {
            var rt = UIKit.Rect("Bubble", _bubbles); rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(44, 44);
            var members = g.Members; SiteKit.Clickable(rt.gameObject, () => ZoomTo(Fit(members), true));
            var shadow = UIKit.Img(rt, "Shadow", UIKit.Circle(), new Color(0, 0, 0, 0.55f)); UIKit.Place(shadow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, 4));
            var stem = UIKit.Img(rt, "Stem", UIKit.Fade(true), SiteKit.A(SiteKit.Ink, 0.8f)); UIKit.Place(stem.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0), Vector2.zero, new Vector2(2, 20));
            float w = n >= 10 ? 32 : 26;
            g.Glow = UIKit.Img(rt, "Glow", UIKit.RoundRect(13), SiteKit.A(SiteKit.Accent, 0.28f), true); UIKit.Place(g.Glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(w + 14, 40));
            var halo = UIKit.Img(rt, "Halo", UIKit.RoundRect(16), Halo, true); UIKit.Place(halo.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(w + 6, 32));
            g.Fill = UIKit.Img(rt, "Fill", UIKit.RoundRect(13), SiteKit.Ink, true); UIKit.Place(g.Fill.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(w, 26));
            var t = SiteKit.Text(g.Fill.transform, n.ToString(Inv), 13, SiteKit.Deep, true, TextAlignmentOptions.Center); UIKit.Stretch(t.rectTransform);
            (g.Label, g.LabelBox) = MakeLabel(rt, n + " places");
            return rt;
        }

        (TMP_Text, Image) MakeLabel(RectTransform marker, string text)
        {
            var bg = SiteKit.Box(marker, "Label", 8, LabelBg, SiteKit.Line);
            var t = SiteKit.Text(bg.transform, text, 12, SiteKit.Ink, true, TextAlignmentOptions.Center);
            float w = t.GetPreferredValues(text).x + 18;
            UIKit.Stretch(t.rectTransform);
            bg.rectTransform.anchorMin = bg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); bg.rectTransform.sizeDelta = new Vector2(w, 22);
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
        }

        void GoTo(Place p)
        {
            var px = Px(p);
            bool inView = p.Pin.gameObject.activeSelf && px.x > 20 && px.x < _px.x - 20 && px.y > 20 && px.y < _px.y - 20;
            if (!inView && _stack.Count > 0) { _stack.Clear(); ZoomTo(World, null); }
            _pick(p.Venue);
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
                var g = new Group { Members = m };
                foreach (var p in m) p.Pin.gameObject.SetActive(m.Count == 1);
                if (m.Count > 1) g.Bubble = MakeBubble(g, m.Count);
                _groups.Add(g);
            }
            _out.SetActive(_stack.Count > 0);
            _count.SetActive(_stack.Count == 0);
            Restyle();
        }

        /// <summary>The menu picked a venue: pins, chips and the card (zooms to it when it is inside a bubble).</summary>
        public void Select(int venue, bool instant)
        {
            _sel = venue;
            Place sp = _places.Find(q => q.Venue == venue);
            if (sp == null) { Restyle(); return; }
            _kind.text = (Kind.TryGetValue(sp.V.id, out var k) ? k : "Water").ToUpperInvariant();
            _cardName.text = sp.V.DisplayName;
            _cardSub.text = string.IsNullOrEmpty(sp.V.mapSub) ? sp.V.location : sp.V.mapSub;
            // facts: "N km across", "N m peak" (over 60 m), then the position
            for (int i = _facts.childCount - 1; i >= 0; i--) { var c = _facts.GetChild(i); if (c != _cardGeo.transform) Destroy(c.gameObject); }
            float x = 0, km = _stage.ModelSpanKm(sp.V.id), peak = _stage.ModelPeakM(sp.V.id);
            void Fact(string s)
            {
                var f = SiteKit.Box(_facts, "Fact", 10, SiteKit.A(SiteKit.Ink, 0.07f), SiteKit.A(SiteKit.Ink, 0.1f));
                var t = SiteKit.Text(f.transform, s, 11.5f, SiteKit.Ink2, false, TextAlignmentOptions.Center);
                float w = t.GetPreferredValues().x + 16; SiteKit.At(f.rectTransform, x, 1, w, 20); UIKit.Stretch(t.rectTransform); x += w + 6;
            }
            if (km > 0) Fact(Mathf.RoundToInt(km) + " km across");
            if (km > 0 && peak > 60) Fact(Mathf.RoundToInt(peak).ToString("#,0", Inv) + " m peak");
            _cardGeo.text = Deg(sp.V.latitude, "N", "S") + " · " + Deg(sp.V.longitude, "E", "W") + (sp.V.available ? "" : " · not in this build");
            SiteKit.At(_cardGeo.rectTransform, x + (x > 0 ? 2 : 0), 0, 400, 22);
            _modelImg.enabled = _stage.ShowModel(sp.V.id);
            if (_sized) { var g = _groups.Find(q => q.Members.Contains(sp)); if (g != null && g.Bubble != null) ZoomTo(Fit(g.Members), true); }
            // keep the picked chip in view
            if (sp.Chip != null && _chips != null)
            {
                float view = ((RectTransform)_chips.transform).rect.width, full = _chipsContent.sizeDelta.x;
                if (full > view) { var r = sp.Chip.rectTransform; float c = r.anchoredPosition.x + r.sizeDelta.x / 2; _chips.horizontalNormalizedPosition = Mathf.Clamp01((c - view / 2) / (full - view)); }
            }
            Restyle();
        }

        static string Deg(float v, string pos, string neg) => Mathf.Abs(v).ToString("0.00", Inv) + "° " + (v >= 0 ? pos : neg);

        void Restyle()
        {
            var sel = _places.Find(q => q.Venue == _sel);
            foreach (var p in _places)
            {
                bool on = p == sel;
                p.Ring.color = on ? SiteKit.Accent : SiteKit.A(SiteKit.Ink, p.V.available ? 1f : 0.5f);
                p.Ring.rectTransform.sizeDelta = Vector2.one * (on ? 16 : 12);
                ((RectTransform)p.Ring.transform.parent).sizeDelta = Vector2.one * (on ? 22 : 16);
                p.Core.enabled = !on; p.Glow.enabled = on; p.Ping.gameObject.SetActive(on);
                p.Stem.color = on ? SiteKit.A(SiteKit.Accent, 0.9f) : SiteKit.A(SiteKit.Ink, 0.8f);
                p.Label.color = on ? SiteKit.Accent : SiteKit.Ink;
                SiteKit.SetBorder(p.LabelBox, on ? SiteKit.A(SiteKit.Accent, 0.45f) : SiteKit.Line);
                if (p.Chip != null)
                {
                    p.Chip.color = on ? SiteKit.A(SiteKit.Accent, 0.14f) : SiteKit.A(SiteKit.Ink, 0.04f);
                    SiteKit.SetBorder(p.Chip, on ? SiteKit.Accent : SiteKit.Line); p.ChipText.color = on ? SiteKit.Ink : SiteKit.Ink2;
                }
            }
            if (sel != null) sel.Pin.SetAsLastSibling();
            foreach (var g in _groups)
            {
                if (g.Bubble == null) continue;
                bool on = sel != null && g.Members.Contains(sel);
                g.Fill.color = on ? SiteKit.Accent : SiteKit.Ink; g.Glow.enabled = on;
            }
        }

        // ------------------------------------------------------------------ frame
        void OnDisable() { if (_stage != null) _stage.Visible = false; }

        void LateUpdate()
        {
            bool shown = (Gate == null || Gate.alpha > 0.01f) && gameObject.activeInHierarchy;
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
            _stage.SetModelViewport(Mathf.RoundToInt(ModelW * sf), Mathf.RoundToInt(ModelH * sf));
            if (_chart.texture != _stage.ChartTexture) _chart.texture = _stage.ChartTexture;
            _chart.color = _chart.texture != null ? Color.white : UIKit.Clear;
            var mt = _stage.ModelTexture; if (_modelImg.texture != mt) _modelImg.texture = mt;

            if (_vT < 1f)
            {
                _vT = Mathf.Min(1f, _vT + Time.unscaledDeltaTime / _vDur);
                float e = _vT < 0.5f ? 4 * _vT * _vT * _vT : 1 - Mathf.Pow(-2 * _vT + 2, 3) / 2;   // ease in-out cubic
                _vNow = new Vector3(Mathf.Lerp(_vFrom.x, _vTo.x, e), Mathf.Lerp(_vFrom.y, _vTo.y, e), Mathf.Exp(Mathf.Lerp(Mathf.Log(_vFrom.z), Mathf.Log(_vTo.z), e)));
            }
            _stage.SetView(_vNow);
            // the picked pin's ring: wm-ping, scale .5 -> 1.6 fading out every 1.8 s
            float ph = (Time.unscaledTime % 1.8f) / 1.8f, eo = 1 - (1 - ph) * (1 - ph);
            foreach (var p in _places) if (p.Ping.gameObject.activeSelf) { p.Ping.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.6f, eo); p.Ping.GetComponent<Image>().color = SiteKit.A(SiteKit.Accent, 0.7f * (1 - eo)); }
            Draw(sf);
        }

        void Draw(float sf)
        {
            float W = _view.rect.width;
            Vector2 Ui(Vector2 p) => new Vector2(p.x / sf, -p.y / sf);   // chart px (top-left) -> local, top-left anchored
            foreach (var g in _groups)
            {
                var c = Vector2.zero; foreach (var p in g.Members) c += Px(p); c /= g.Members.Count;
                if (g.Bubble != null) g.Bubble.anchoredPosition = Ui(c);
                else g.Members[0].Pin.anchoredPosition = Ui(Px(g.Members[0]));
            }
            // labels: right of the marker, else left, else hidden (the picked one first, and always shown)
            var placed = new List<Rect>();
            var items = new List<(RectTransform m, RectTransform l, bool picked, float lift)>();
            Place sel = _places.Find(q => q.Venue == _sel);
            foreach (var g in _groups)
            {
                bool picked = sel != null && g.Members.Contains(sel);
                if (g.Bubble != null) items.Add((g.Bubble, g.LabelBox.rectTransform, picked, 20)); else items.Add((g.Members[0].Pin, g.Members[0].LabelBox.rectTransform, picked, 16));
            }
            items.Sort((a, b) => b.picked.CompareTo(a.picked));
            foreach (var (m, l, picked, lift) in items)
            {
                var pos = m.anchoredPosition; float w = l.sizeDelta.x + 6, h = 22, y = pos.y + lift;
                var right = new Rect(pos.x + 18, y - h / 2, w, h); var left = new Rect(pos.x - 18 - w, y - h / 2, w, h);
                bool Ok(Rect b) => b.xMin >= 2 && b.xMax <= W - 2 && !placed.Exists(q => q.Overlaps(b)) && !items.Exists(o => o.m != m && new Rect(b.xMin - 8, b.yMin - 8, b.width + 16, b.height + 16).Contains(o.m.anchoredPosition));
                int k = Ok(right) ? 0 : Ok(left) ? 1 : -1;
                var box = k == 1 ? left : right;
                l.anchoredPosition = new Vector2(k == 1 ? -18 - w / 2 + 3 : 18 + w / 2 - 3, lift);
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
        public void OnEndDrag(PointerEventData e) => Regroup(_vNow);
        public void OnScroll(PointerEventData e)
        {
            if (Mathf.Abs(e.scrollDelta.y) < 0.01f) return;
            var v = _vTo; v.z = Mathf.Clamp(v.z * (e.scrollDelta.y > 0 ? 0.7f : 1.43f), MinW, World.z);
            if (Mathf.Approximately(v.z, World.z)) v = World;
            ZoomTo(v, null);
        }
    }
}
