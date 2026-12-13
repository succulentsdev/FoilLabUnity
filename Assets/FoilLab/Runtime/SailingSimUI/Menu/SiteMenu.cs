// SiteMenu.cs - foil-lab's start menu (menu.js / menu.css) in uGUI: the title screen (eyebrow, "Foil Lab." and the two
// game cards, the last-sailed one orange), then a two-step setup with a header bar (back, "<Game> · Step N of 2",
// heading, step pills), a scrolling column at most 1000 px wide, and the sail bar (summary + "Pick a boat" / "Sail").
// Step 1, Where: the world map (Lake Sim) or the fantasy map tiles grouped Voyage / Fantasy / Mystical. Step 2: the 3D
// boat row with its caption and class strip, Graphics (Ultra / Firewatch / Lite, "Best here" on this machine's tier)
// and Look (Default / Stylized). Esc goes back, Enter goes on. The host does the hand-off (Launch).
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public sealed class SiteMenu : MonoBehaviour
    {
        public struct Picks { public string Game, Gfx, Look; public int Boat, Lake, Map; public bool Sailed; }

        static readonly (string id, string name, string sub, string img)[] Games =
        {
            ("lake", "Lake Sim", "Coeur d'Alene, more lakes, three harbours and the open ocean, in the Firewatch look.", "lake-cda.jpg"),
            ("fantasy", "Fantasy Voyages", "Ten impossible seas, and one river through them all.", "fantasy-cover.jpg"),
        };
        static readonly Dictionary<string, string> MapSub = new Dictionary<string, string>
        {
            ["bioluminescent-trench"] = "Glowing basalt walls at night", ["sunken-megacity"] = "Drowned avenues at golden hour",
            ["cloud-sea"] = "A sea of cloud, floating islands", ["volcanic-caldera"] = "Black water over fire",
            ["antarctic-labyrinth"] = "A maze of icebergs at dusk", ["flooded-canopy"] = "Under roots and fronds",
            ["prismatic-salt-flats"] = "An obsidian mirror, a nebula", ["astral-coral-reverie"] = "Clear swells over a glowing reef",
            ["clockwork-lotus"] = "Lotus, torii, a golden astrolabe", ["chromatic-mirage"] = "An opal slot canyon",
            ["dreaming-river"] = "All ten worlds on one endless river",
        };
        static readonly (string id, string name)[] Cats = { ("voyage", "Voyage"), ("fantasy", "Fantasy"), ("psychedelic", "Mystical") };
        static readonly (string id, string name, string sub)[] Gfx =
        {
            ("ultra", "Ultra", "Desktop / laptop: richest fantasy maps"), ("high", "Firewatch", "Full look: reflections, bloom, sharp shadows"), ("mobile", "Lite", "Same style, runs smoother on phones"),
        };
        static readonly (string id, string name, string sub)[] Looks = { ("default", "Default", "The standard look"), ("stylized", "Stylized", "Fantasy maps: painted fog, matte light, art filter") };
        const float Col = 1000f;

        BoatProfileSO[] _boats; FleetEntry[] _fleet; VenueProfileSO[] _venues; IFleetStage _fleetStage; IWorldMapStage _mapStage;
        Action<Picks> _launch, _launchTest; Picks _p; string _device;
        Image _testBtn; TMP_Text _testLabel;
        Canvas _canvas; RectTransform _root, _title, _setup, _scroll, _content;
        RectTransform _whereLake, _whereFantasy, _boatStep; float _hLake, _hFantasy, _hBoat;
        TMP_Text _eyebrow, _heading, _sumB, _sumS, _nextLabel; Image _back, _next; CanvasGroup _nextGroup;
        Image[] _pills; TMP_Text[] _pillNum, _pillText;
        WorldMapUI _map; FleetUI _fleetUi;
        readonly List<(Image box, int venue)> _tiles = new List<(Image, int)>();
        readonly List<(Image box, string id)> _gfxOpts = new List<(Image, string)>(), _lookOpts = new List<(Image, string)>();
        string _screen = "title", _step = "where"; bool _rigging;

        public static SiteMenu Create(BoatProfileSO[] boats, FleetEntry[] fleet, VenueProfileSO[] venues, IFleetStage fleetStage, IWorldMapStage mapStage, Picks start, string device, Action<Picks> launch, Action<Picks> launchTest = null)
        {
            var go = new GameObject("SiteMenu"); go.SetActive(false);
            var m = go.AddComponent<SiteMenu>();
            m._boats = boats; m._fleet = fleet; m._venues = venues; m._fleetStage = fleetStage; m._mapStage = mapStage; m._p = start; m._device = device; m._launch = launch; m._launchTest = launchTest;
            go.SetActive(true);
            return m;
        }

        void Awake()
        {
            UIInput.EnsureEventSystem();
            _canvas = UIKit.MakeCanvas("SiteMenuCanvas", 40); _canvas.transform.SetParent(transform, false);
            _root = UIKit.Rect("Root", _canvas.transform); UIKit.Stretch(_root);
            var bg = SiteKit.Fill(_root, "Background", SiteKit.ScreenBackground); bg.raycastTarget = true;
        }

        void Start()
        {
            BuildTitle();
            BuildSetup();
            Show("title");
        }

        // ------------------------------------------------------------------ title
        void BuildTitle()
        {
            _title = UIKit.Rect("Title", _root); UIKit.Stretch(_title);
            float cardsH = Mathf.Min(0.62f * 1080f, 520f), total = 14 + 6 + 54 + 22 + cardsH + 22 + 14;
            var block = UIKit.Rect("Block", _title); block.anchorMin = block.anchorMax = block.pivot = new Vector2(0.5f, 0.5f); block.sizeDelta = new Vector2(1120, total);
            var eb = SiteKit.Caps(block, "Hydrofoil sailing", 11, SiteKit.Muted, 0.12f); eb.alignment = TextAlignmentOptions.Center; SiteKit.At(eb.rectTransform, 0, 0, 1120, 14);
            var logo = SiteKit.Text(block, "Foil Lab<color=#E67E22>.</color>", 54, SiteKit.Ink, true, TextAlignmentOptions.Center); logo.richText = true; logo.characterSpacing = -3.5f;
            SiteKit.At(logo.rectTransform, 0, 20, 1120, 54);
            float cw = (1120 - 20) / 2f, y = 20 + 54 + 22;
            for (int i = 0; i < Games.Length; i++) BuildGameCard(block, i, i * (cw + 20), y, cw, cardsH);
            var foot = SiteKit.Text(block, "Keyboard to steer on desktop. Drag to look around.", 11, SiteKit.Muted, false, TextAlignmentOptions.Center);
            SiteKit.At(foot.rectTransform, 0, y + cardsH + 22, 1120, 14);
        }

        void BuildGameCard(RectTransform parent, int gi, float x, float y, float w, float h)
        {
            var g = Games[gi]; bool last = g.id == _p.Game;
            var card = UIKit.Rect("Game_" + g.id, parent); SiteKit.At(card, x, y, w, h);
            var shadow = UIKit.Img(card, "Shadow", UIKit.RoundRect(28), new Color(0, 0, 0, 0.35f), true); UIKit.Stretch(shadow.rectTransform, -10, -4, -10, -18);
            var box = SiteKit.Box(card, "Box", 22, UIKit.Hex("#101a27"), SiteKit.Line2, true); UIKit.Stretch(box.rectTransform);
            box.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var imgHolder = UIKit.Rect("ImgHolder", box.transform); UIKit.Stretch(imgHolder);
            var img = SiteKit.Cover(imgHolder, "Img", g.img, 0, UIKit.Hex("#101a27")); UIKit.Stretch(img);
            img.GetComponent<Image>().sprite = null;
            var shade = SiteKit.Fill(box.transform, "Shade", SiteKit.Gradient("fm-game-shade", 4, 128, (u, v) =>
                new Color(3 / 255f, 6 / 255f, 13 / 255f, SiteKit.Stops(v, (0.35f, new Color(0, 0, 0, 0)), (0.62f, new Color(0, 0, 0, 0.55f)), (1f, new Color(0, 0, 0, 0.92f))).a)));
            // text block, bottom: name, sub, "Play ›" pill
            var name = SiteKit.Text(box.transform, g.name, 34, SiteKit.Ink, true, TextAlignmentOptions.BottomLeft); name.characterSpacing = -2.5f;
            var sub = SiteKit.Text(box.transform, g.sub, 15, SiteKit.Ink2, false, TextAlignmentOptions.TopLeft); sub.textWrappingMode = TextWrappingModes.Normal; sub.lineSpacing = 8;
            float subW = Mathf.Min(w - 48, 400), subH = sub.GetPreferredValues(g.sub, subW, 200).y;
            var pill = SiteKit.Box(box.transform, "Go", 18, last ? SiteKit.Accent : SiteKit.A(SiteKit.Ink, 0.12f), last ? SiteKit.Accent : SiteKit.Line2);
            var pt = SiteKit.Text(pill.transform, (last && _p.Sailed ? "Last sailed" : "Play") + "  ›", 13, last ? SiteKit.OnAccent : SiteKit.Ink, true, TextAlignmentOptions.Center); pt.characterSpacing = 2f;
            float pw = pt.GetPreferredValues().x + 30;
            float by = h - 22;   // bottom padding
            SiteKit.At(pill.rectTransform, 24, by - 36, pw, 36); UIKit.Stretch(pt.rectTransform);
            SiteKit.At(sub.rectTransform, 24, by - 36 - 8 - 6 - subH, subW, subH);
            SiteKit.At(name.rectTransform, 24, by - 36 - 8 - 6 - subH - 6 - 38, w - 48, 38);
            int k = gi; SiteKit.Clickable(box.gameObject, () => PickGame(Games[k].id));
            var hv = box.gameObject.AddComponent<SiteKit.Hover>(); hv.Zoom = imgHolder; hv.ZoomTo = 1.05f; hv.UseColours = true;
            hv.BorderImg = box.transform.Find("Border").GetComponent<Image>(); hv.Box = null; hv.BorderNormal = SiteKit.Line2; hv.BorderHot = SiteKit.AccentLine;
            var lift = card.gameObject.AddComponent<LiftOnHover>(); lift.Source = hv;
        }

        /// <summary>Moves a card up 3 px while its box is hovered (the box itself stays the hover target).</summary>
        sealed class LiftOnHover : MonoBehaviour
        {
            public SiteKit.Hover Source; Vector2 _base; bool _init; float _t;
            void Update()
            {
                var rt = (RectTransform)transform; if (!_init) { _base = rt.anchoredPosition; _init = true; }
                float target = Source != null && Source.Zoom != null ? Mathf.InverseLerp(1f, Source.ZoomTo, Source.Zoom.localScale.x) : 0;
                _t = target; rt.anchoredPosition = _base + new Vector2(0, 3 * _t);
            }
        }

        void PickGame(string id)
        {
            _p.Game = id;
            _step = "where";
            Show("setup");
        }

        // ------------------------------------------------------------------ setup
        void BuildSetup()
        {
            _setup = UIKit.Rect("Setup", _root); UIKit.Stretch(_setup);

            // header bar
            var bar = UIKit.Rect("Bar", _setup); bar.anchorMin = new Vector2(0, 1); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(0.5f, 1); bar.sizeDelta = new Vector2(0, 70); bar.anchoredPosition = Vector2.zero;
            _back = SiteKit.Box(bar, "Back", 14, SiteKit.A(SiteKit.Ink, 0.08f), SiteKit.Line, true); SiteKit.At(_back.rectTransform, 16, 14, 44, 44);
            SiteKit.Arrow(_back.transform, -1, 14, SiteKit.Ink).anchoredPosition = Vector2.zero;
            SiteKit.Clickable(_back.gameObject, Back);
            var bh = _back.gameObject.AddComponent<SiteKit.Hover>(); bh.UseColours = true; bh.Box = _back; bh.Normal = SiteKit.A(SiteKit.Ink, 0.08f); bh.Hot = SiteKit.A(SiteKit.Ink, 0.14f);
            _eyebrow = SiteKit.Caps(bar, "", 11, SiteKit.Muted, 0.12f); SiteKit.At(_eyebrow.rectTransform, 72, 16, 600, 14);
            _heading = SiteKit.Text(bar, "", 22, SiteKit.Ink, true); _heading.characterSpacing = -2f; SiteKit.At(_heading.rectTransform, 72, 32, 600, 26);
            var steps = UIKit.Rect("Steps", bar); steps.anchorMin = steps.anchorMax = steps.pivot = new Vector2(1, 1); steps.anchoredPosition = new Vector2(-20, -20); steps.sizeDelta = new Vector2(176, 32);
            _pills = new Image[2]; _pillNum = new TMP_Text[2]; _pillText = new TMP_Text[2];
            string[] names = { "Where", "Boat" }; float px = 0;
            for (int i = 0; i < 2; i++)
            {
                var pill = SiteKit.Box(steps, "Step" + (i + 1), 16, UIKit.Clear, SiteKit.Line);
                var t = SiteKit.Text(pill.transform, names[i], 12.5f, SiteKit.Muted, true);
                float w = 6 + 20 + 7 + t.GetPreferredValues().x + 12;
                SiteKit.At(pill.rectTransform, px, 0, w, 32); SiteKit.At(t.rectTransform, 33, 0, w - 33, 32);
                var n = UIKit.Img(pill.transform, "Num", UIKit.Circle(), SiteKit.A(SiteKit.Ink, 0.1f)); SiteKit.At(n.rectTransform, 6, 6, 20, 20);
                var nt = SiteKit.Text(n.transform, (i + 1).ToString(), 11, SiteKit.Muted, true, TextAlignmentOptions.Center); UIKit.Stretch(nt.rectTransform);
                _pills[i] = pill; _pillNum[i] = nt; _pillText[i] = t; px += w + 6;
            }
            steps.sizeDelta = new Vector2(px - 6, 32);

            // the scrolling column
            _scroll = UIKit.Rect("Scroll", _setup); UIKit.Stretch(_scroll, 0, 80, 0, 70);
            _scroll.gameObject.AddComponent<RectMask2D>();
            var hit = _scroll.gameObject.AddComponent<Image>(); hit.color = UIKit.Clear;
            _content = UIKit.Rect("Content", _scroll); _content.anchorMin = new Vector2(0.5f, 1); _content.anchorMax = new Vector2(0.5f, 1); _content.pivot = new Vector2(0.5f, 1); _content.sizeDelta = new Vector2(Col, 100);
            var sr = _scroll.gameObject.AddComponent<ScrollRect>(); sr.horizontal = false; sr.vertical = true; sr.content = _content; sr.viewport = _scroll; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 40; sr.inertia = true;

            _whereLake = Column("WhereLake"); _hLake = BuildWhereLake(_whereLake);
            _whereFantasy = Column("WhereFantasy"); _hFantasy = BuildWhereFantasy(_whereFantasy);
            _boatStep = Column("Boat"); _hBoat = BuildBoat(_boatStep);

            // the sail bar
            var sb = UIKit.Img(_setup, "SailBar", null, new Color(6 / 255f, 10 / 255f, 18 / 255f, 0.86f), false, true);
            var sbr = sb.rectTransform; sbr.anchorMin = Vector2.zero; sbr.anchorMax = new Vector2(1, 0); sbr.pivot = new Vector2(0.5f, 0); sbr.sizeDelta = new Vector2(0, 80); sbr.anchoredPosition = Vector2.zero;
            var line = UIKit.Img(sbr, "Line", null, SiteKit.Line); line.rectTransform.anchorMin = new Vector2(0, 1); line.rectTransform.anchorMax = new Vector2(1, 1); line.rectTransform.pivot = new Vector2(0.5f, 1); line.rectTransform.sizeDelta = new Vector2(0, 1); line.rectTransform.anchoredPosition = Vector2.zero;
            var inner = UIKit.Rect("Inner", sbr); inner.anchorMin = new Vector2(0.5f, 0); inner.anchorMax = new Vector2(0.5f, 1); inner.pivot = new Vector2(0.5f, 0.5f); inner.sizeDelta = new Vector2(Col, 0); inner.anchoredPosition = Vector2.zero;
            _sumB = SiteKit.Text(inner, "", 15, SiteKit.Ink, true); UIKit.Place(_sumB.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(0, 1), new Vector2(Col - 470, 20));
            _sumS = SiteKit.Text(inner, "", 13, SiteKit.Muted); UIKit.Place(_sumS.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 1), new Vector2(0, -1), new Vector2(Col - 470, 18));
            _sumB.overflowMode = _sumS.overflowMode = TextOverflowModes.Ellipsis;
            var glow = UIKit.Img(inner, "SailGlow", UIKit.RoundRect(24), SiteKit.A(SiteKit.Accent, 0.22f), true);
            _next = SiteKit.Box(inner, "Sail", 15, SiteKit.Accent, UIKit.Clear, true);
            _nextLabel = SiteKit.Text(_next.transform, "", 17, SiteKit.OnAccent, true, TextAlignmentOptions.Center); UIKit.Stretch(_nextLabel.rectTransform);
            UIKit.Place(_next.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(170, 52));
            UIKit.Place(glow.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(8, -8), new Vector2(186, 64));
            _nextGroup = _next.gameObject.AddComponent<CanvasGroup>();
            SiteKit.Clickable(_next.gameObject, Next);
            if (_launchTest != null)
            {   // Test / Look-Dev: the boat on a bare patch of live water, no venue to load (to the left of Sail)
                _testBtn = SiteKit.Box(inner, "TestMode", 15, SiteKit.A(SiteKit.Ink, 0.08f), SiteKit.Line, true);
                _testLabel = SiteKit.Text(_testBtn.transform, "Test / Look-Dev", 15, SiteKit.Ink, true, TextAlignmentOptions.Center); UIKit.Stretch(_testLabel.rectTransform);
                UIKit.Place(_testBtn.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-190, 0), new Vector2(180, 52));
                SiteKit.Clickable(_testBtn.gameObject, TestNext);
                var th = _testBtn.gameObject.AddComponent<SiteKit.Hover>(); th.UseColours = true; th.Box = _testBtn; th.Normal = SiteKit.A(SiteKit.Ink, 0.08f); th.Hot = SiteKit.A(SiteKit.Ink, 0.16f);
            }
            var nh = _next.gameObject.AddComponent<SiteKit.Hover>(); nh.UseColours = true; nh.Box = _next; nh.Normal = SiteKit.Accent; nh.Hot = Color.Lerp(SiteKit.Accent, Color.white, 0.07f);
        }

        RectTransform Column(string name)
        {
            var c = UIKit.Rect(name, _content); c.anchorMin = c.anchorMax = c.pivot = new Vector2(0, 1); c.anchoredPosition = Vector2.zero; c.sizeDelta = new Vector2(Col, 100);
            return c;
        }

        /// <summary>.fm-sec: 14 px above, the heading (13 px caps), 12 px, then the body; returns the body's top.</summary>
        static float Section(RectTransform col, string title, float y, string note = null)
        {
            var h = SiteKit.Caps(col, title, 13, SiteKit.Ink2, 0.08f, true); SiteKit.At(h.rectTransform, 0, y + 14, Col, 16);
            if (note != null) { var n = SiteKit.Text(col, note, 10, SiteKit.Muted); SiteKit.At(n.rectTransform, h.GetPreferredValues().x + 10, y + 16, 300, 14); }
            return y + 14 + 16 + 12;
        }

        float BuildWhereLake(RectTransform col)
        {
            float y = Section(col, "Lake", 0);
            var holder = UIKit.Rect("Map", col); SiteKit.At(holder, 0, y, Col, 10);
            if (_mapStage == null) return y + 10;
            _map = WorldMapUI.Build(holder, Col, _mapStage, _venues, PickLake);
            holder.sizeDelta = new Vector2(Col, _map.Height);
            return y + _map.Height + 10 + 24;
        }

        float BuildWhereFantasy(RectTransform col)
        {
            float y = Section(col, "Map", 0);
            const float gap = 12; int cols = Mathf.Max(1, Mathf.FloorToInt((Col + gap) / (176 + gap))); float tw = (Col - gap * (cols - 1)) / cols;
            float imgH = (tw - 16) * 9f / 16f, th = 8 + imgH + 7 + 18 + 2 + 16 + 12;
            foreach (var (cat, catName) in Cats)
            {
                var maps = new List<int>();
                for (int i = 0; i < _venues.Length; i++) if (_venues[i].isFantasy && Category(_venues[i]) == cat) maps.Add(i);
                if (maps.Count == 0) continue;
                var sh = SiteKit.Caps(col, catName, 11, SiteKit.Muted, 0.1f); SiteKit.At(sh.rectTransform, 0, y + 4, Col, 14); y += 4 + 14 + 10;
                for (int k = 0; k < maps.Count; k++)
                {
                    int vi = maps[k]; var v = _venues[vi];
                    var tile = SiteKit.Box(col, "Tile_" + v.id, 16, SiteKit.A(SiteKit.Ink, 0.05f), SiteKit.Line, true);
                    SiteKit.At(tile.rectTransform, (k % cols) * (tw + gap), y + (k / cols) * (th + gap), tw, th);
                    var img = SiteKit.Cover(tile.transform, "Img", v.id == "dreaming-river" ? "fantasy-cover.jpg" : "map-" + v.id + ".jpg", 10, UIKit.Hex("#13202f"));
                    SiteKit.At(img, 8, 8, tw - 16, imgH);
                    var n = SiteKit.Text(tile.transform, v.DisplayName, 14, SiteKit.Ink, true); SiteKit.At(n.rectTransform, 12, 8 + imgH + 7, tw - 24, 18); n.overflowMode = TextOverflowModes.Ellipsis;
                    var s = SiteKit.Text(tile.transform, MapSub.TryGetValue(v.id, out var ms) ? ms : "", 12, SiteKit.Muted); SiteKit.At(s.rectTransform, 12, 8 + imgH + 7 + 20, tw - 24, 16); s.overflowMode = TextOverflowModes.Ellipsis;
                    if (!v.available) { var cg = tile.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0.55f; }
                    SiteKit.Clickable(tile.gameObject, () => PickMap(vi));
                    AddRadioHover(tile, () => _p.Map == vi);
                    _tiles.Add((tile, vi));
                }
                y += Mathf.CeilToInt(maps.Count / (float)cols) * (th + gap) - gap + 18;
            }
            return y + 24;
        }

        static string Category(VenueProfileSO v) => v.id == "dreaming-river" ? "voyage" : v.extraTags.Contains("Psychedelic") ? "psychedelic" : "fantasy";

        float BuildBoat(RectTransform col)
        {
            float y = Section(col, "Boat", 0);
            var holder = UIKit.Rect("Fleet", col); SiteKit.At(holder, 0, y, Col, 10);
            if (_fleetStage != null)
            {
                float stageH = Mathf.Clamp(0.46f * 1080f, 280f, 500f);
                _fleetUi = FleetUI.Build(holder, Col, stageH, _fleetStage, _fleet, PickBoat);
                holder.sizeDelta = new Vector2(Col, _fleetUi.Height);
                y += _fleetUi.Height + 10;
            }
            y = Section(col, "Graphics", y);
            y = Options(col, y, 3, Gfx, _gfxOpts, id => { _p.Gfx = id; Refresh(); }, id => id == _device) + 10;
            y = Section(col, "Look", y);
            y = Options(col, y, 2, Looks, _lookOpts, id => { _p.Look = id; Refresh(); }, null) + 10;
            return y + 24;
        }

        float Options(RectTransform col, float y, int n, (string id, string name, string sub)[] opts, List<(Image, string)> into, Action<string> pick, Func<string, bool> best)
        {
            const float gap = 12; float w = (Col - gap * (n - 1)) / n, h = 14 + 20 + 4 + 36 + 14;
            for (int i = 0; i < opts.Length; i++)
            {
                var o = opts[i];
                var box = SiteKit.Box(col, "Opt_" + o.id, 16, SiteKit.A(SiteKit.Ink, 0.05f), SiteKit.Line, true);
                SiteKit.At(box.rectTransform, i * (w + gap), y, w, h);
                var name = SiteKit.Text(box.transform, o.name, 15, SiteKit.Ink, true); SiteKit.At(name.rectTransform, 16, 14, w - 60, 20);
                if (best != null && best(o.id))
                {
                    var chip = SiteKit.Box(box.transform, "Best", 9, SiteKit.A(SiteKit.Ok, 0.18f), UIKit.Clear);
                    var ct = SiteKit.Text(chip.transform, "Best here", 10, SiteKit.Ok, false, TextAlignmentOptions.Center);
                    float cw = ct.GetPreferredValues().x + 14; SiteKit.At(chip.rectTransform, 16 + name.GetPreferredValues().x + 8, 15, cw, 18); UIKit.Stretch(ct.rectTransform);
                }
                var sub = SiteKit.Text(box.transform, o.sub, 13, SiteKit.Muted, false, TextAlignmentOptions.TopLeft); sub.textWrappingMode = TextWrappingModes.Normal;
                SiteKit.At(sub.rectTransform, 16, 14 + 20 + 4, w - 60, 36);
                string id = o.id; SiteKit.Clickable(box.gameObject, () => pick(id));
                var list = into; AddRadioHover(box, () => (list == _gfxOpts ? _p.Gfx : _p.Look) == id);
                into.Add((box, o.id));
            }
            return y + h;
        }

        /// <summary>Radio card hover: rgba(237,232,220,.08) + line-2 border, unless it is the picked one.</summary>
        static void AddRadioHover(Image box, Func<bool> picked)
        {
            var h = box.gameObject.AddComponent<RadioHover>(); h.Box = box; h.Picked = picked;
        }
        sealed class RadioHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
        {
            public Image Box; public Func<bool> Picked; bool _in;
            public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) { _in = true; Apply(); }
            public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) { _in = false; Apply(); }
            public void Apply()
            {
                bool on = Picked();
                Box.color = on ? SiteKit.AccentSoft : _in ? SiteKit.A(SiteKit.Ink, 0.08f) : SiteKit.A(SiteKit.Ink, 0.05f);
                SiteKit.SetBorder(Box, on ? SiteKit.Accent : _in ? SiteKit.Line2 : SiteKit.Line);
                var tick = Box.transform.Find("Tick");
                if (on && tick == null) SiteKit.Tick(Box.transform);
                else if (!on && tick != null) Destroy(tick.gameObject);
            }
        }

        // ------------------------------------------------------------------ picks
        void PickLake(int venue) { _p.Lake = venue; _map?.Select(venue, false); Refresh(); }
        void PickMap(int venue) { _p.Map = venue; Refresh(); }
        void PickBoat(int i) { _p.Boat = i; _fleetUi?.Select(i, false); Refresh(); }

        VenueProfileSO Where => _p.Game == "fantasy" ? (_p.Map >= 0 ? _venues[_p.Map] : null) : (_p.Lake >= 0 ? _venues[_p.Lake] : null);

        void Show(string screen)
        {
            _screen = screen;
            _title.gameObject.SetActive(screen == "title");
            _setup.gameObject.SetActive(screen == "setup");
            if (screen != "setup") return;
            bool fan = _p.Game == "fantasy", where = _step == "where";
            _whereLake.gameObject.SetActive(where && !fan);
            _whereFantasy.gameObject.SetActive(where && fan);
            _boatStep.gameObject.SetActive(!where);
            float h = where ? (fan ? _hFantasy : _hLake) : _hBoat;
            _content.sizeDelta = new Vector2(Col, h); _content.anchoredPosition = Vector2.zero;
            foreach (var c in new[] { _whereLake, _whereFantasy, _boatStep }) c.sizeDelta = new Vector2(Col, h);
            if (where && !fan) _map?.Select(_p.Lake, true);
            if (!where) _fleetUi?.Select(_p.Boat, true);
            Refresh();
        }

        void Refresh()
        {
            if (_setup == null) return;
            bool fan = _p.Game == "fantasy", where = _step == "where";
            string game = fan ? "Fantasy Voyages" : "Lake Sim";
            _eyebrow.text = (game + " · Step " + (where ? 1 : 2) + " of 2").ToUpperInvariant();
            _heading.text = where ? (fan ? "Pick a map" : "Where to sail") : "Pick your boat";
            for (int i = 0; i < 2; i++)
            {
                bool on = (i == 0) == where, done = i == 0 && !where;
                SiteKit.SetBorder(_pills[i], on ? SiteKit.AccentLine : SiteKit.Line);
                _pillText[i].color = on ? SiteKit.Ink : SiteKit.Muted;
                var num = _pillNum[i].transform.parent.GetComponent<Image>();
                num.color = on ? SiteKit.Accent : done ? SiteKit.A(SiteKit.Accent, 0.25f) : SiteKit.A(SiteKit.Ink, 0.1f);
                _pillNum[i].text = done ? "✓" : (i + 1).ToString();
                _pillNum[i].color = on ? SiteKit.OnAccent : done ? SiteKit.Accent : SiteKit.Muted;
            }
            var v = Where;
            string whereName = v != null ? v.DisplayName : "";
            var gfxName = Array.Find(Gfx, g => g.id == _p.Gfx).name ?? "Firewatch";
            if (where) { _sumB.text = whereName; _sumS.text = v != null && !v.available ? "Not in this build yet" : "Next: pick your boat"; }
            else { _sumB.text = _boats[Mathf.Clamp(_p.Boat, 0, _boats.Length - 1)].DisplayName; _sumS.text = whereName + " · " + gfxName; }
            _nextLabel.text = _rigging ? "Rigging…" : where ? "Pick a boat  ›" : "⛵  Sail";
            float w = _nextLabel.GetPreferredValues().x + 50;
            if (_testBtn != null) _testBtn.rectTransform.anchoredPosition = new Vector2(-(w + 16), 0);
            _next.rectTransform.sizeDelta = new Vector2(w, 52); _next.transform.parent.Find("SailGlow").GetComponent<RectTransform>().sizeDelta = new Vector2(w + 16, 64);
            bool ok = v != null && v.available && !_rigging;
            _nextGroup.alpha = ok ? 1f : 0.55f; _nextGroup.interactable = ok;
            foreach (var (box, _) in _tiles) box.GetComponent<RadioHover>().Apply();
            foreach (var (box, _) in _gfxOpts) box.GetComponent<RadioHover>().Apply();
            foreach (var (box, _) in _lookOpts) box.GetComponent<RadioHover>().Apply();
        }

        void Back()
        {
            if (_rigging) return;
            if (_screen == "setup" && _step == "boat") { _step = "where"; Show("setup"); }
            else if (_screen == "setup") Show("title");
        }

        void Next()
        {
            if (_rigging || _screen != "setup") return;
            var v = Where; if (v == null || !v.available) return;
            if (_step == "where") { _step = "boat"; Show("setup"); return; }
            _rigging = true; Refresh();
            _launch(_p);
        }

        /// <summary>Test / Look-Dev: sail the picked boat on a bare water patch (works from either step; the venue is not needed).</summary>
        void TestNext()
        {
            if (_rigging || _screen != "setup" || _launchTest == null) return;
            _rigging = true; Refresh();
            _launchTest(_p);
        }

        void Update()
        {
            if (UIInput.WasPressed(UIKey.Escape)) Back();
            else if (UIInput.WasPressed(UIKey.Enter)) Next();
            else if (_screen == "setup" && _step == "boat" && _fleetUi != null)
            {
                if (UIInput.WasPressed(UIKey.Left) && _p.Boat > 0) PickBoat(_p.Boat - 1);
                else if (UIInput.WasPressed(UIKey.Right) && _p.Boat < _boats.Length - 1) PickBoat(_p.Boat + 1);
            }
        }
    }
}
