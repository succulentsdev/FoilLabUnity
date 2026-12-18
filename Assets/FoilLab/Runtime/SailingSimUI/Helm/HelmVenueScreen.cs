// HelmVenueScreen.cs - Map / Venue selector with the pre-launch Conditions panel (serves HelmPage.Venues and HelmPage.Conditions).
// LEFT: scrollable 2-column grid of venue cards (chart thumbnail, name, location, water-type badge). RIGHT: conditions panel
// (time of day, wind / sea state + custom wind slider, spawn route, readouts, summary, SET SAIL).
// Everything is built once in Build. While shown, one ticker polls keys / wheel and eases scroll, focus and pulse; every
// Graphic write is dirty-checked and nothing allocates per frame (strings are built on selection change only).
using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SailingSim.UI.Helm
{
    public sealed class HelmVenueScreen : IHelmScreen, IHelmPageAware
    {
        public string Title => "Venues & Conditions";

        // grid metrics (top-left px on the 1920x1080 canvas)
        const float CardW = 428, CardH = 250, GapX = 24, GapY = 24, Pad = 8;
        const float ViewX = 56, ViewY = 152, ViewW = 896, ViewH = 868;
        // conditions panel
        const float PanX = 1056, PanY = 104, PanW = 800, PanH = 912, InX = 40, InW = 720;
        const float SpawnYHidden = 386, SpawnYShown = 474;

        static readonly string[] TimeNames = { "Sunrise", "Midday", "Sunset" };
        static readonly string[] TimeClock = { "06:20", "13:00", "19:40" };
        static readonly string[] SeaNames = { "Calm Glass", "15 kt", "25 kt", "Custom" };

        IHelmBackend _be; HelmTheme _t; IHelmNavigator _nav; RectTransform _root;
        int _n, _sel = -1;
        int[] _order; VenueCard[] _cards; int[] _posOf;
        Texture2D[] _thumbnails;
        RectTransform _viewport, _content, _thumb; Image _track;
        float _scrollY, _targetY, _maxY, _appliedY = float.NaN, _contentH;

        // conditions
        Image _panel, _panelBorder; Color _lastBorder;
        TextMeshProUGUI _title, _loc, _summary, _timeText;
        HelmPills _timePills, _seaPills; HelmWindSlider _slider; CanvasGroup _sliderGroup;
        RectTransform _spawnRoot; SpawnHolder[] _spawn;
        HelmNumber _windNum, _waveNum;
        float _slideT, _slideTarget = -1; float _lastSpawnY = float.NaN;
        int _focus; float _focusT; float _pulse = 1; HelmPage _page = HelmPage.Venues;
        Ticker _ticker;

        sealed class SpawnHolder { public RectTransform Root; public HelmPills Pills; }

        // ------------------------------------------------------------------ build
        public void Build(RectTransform root, IHelmBackend backend, HelmTheme theme, IHelmNavigator nav)
        {
            _root = root; _be = backend; _t = theme; _nav = nav;
            var venues = _be.Venues; _n = venues != null ? venues.Count : 0;
            BuildOrder(); BuildGrid(); BuildPanel();
            var go = new GameObject("VenueTicker", typeof(RectTransform)); go.transform.SetParent(root, false);
            _ticker = go.AddComponent<Ticker>();
            _ticker.Release = ReleaseThumbnails;
        }

        void BuildOrder()
        {
            // featured+available, other available, then coming soon (stable within each band)
            var list = new List<int>();
            for (int band = 0; band < 3; band++)
                for (int i = 0; i < _n; i++)
                {
                    var v = _be.Venues[i];
                    int b = !v.Available ? 2 : (v.Featured ? 0 : 1);
                    if (b == band) list.Add(i);
                }
            _order = list.ToArray(); _posOf = new int[_n];
            for (int p = 0; p < _order.Length; p++) _posOf[_order[p]] = p;
            _cards = new VenueCard[_n];
            _thumbnails = new Texture2D[_n];
        }

        void BuildGrid()
        {
            var t = _t;
            int avail = 0; for (int i = 0; i < _n; i++) if (_be.Venues[i].Available) avail++;
            var eye = HelmKit.Text(_root, "Venues & Maps", HelmTextRole.Label, t, t.Accent, TextAlignmentOptions.MidlineLeft, "Eyebrow");
            SiteKit.At(eye.rectTransform, 64, 104, 500, 22);
            var cnt = HelmKit.Text(_root, _n + " venues  ·  " + avail + " available", HelmTextRole.Caption, t, t.TextDim, TextAlignmentOptions.MidlineRight, "Count");
            SiteKit.At(cnt.rectTransform, 560, 104, 392, 22);

            _viewport = HelmKit.Rect(_root, "Viewport"); SiteKit.At(_viewport, ViewX, ViewY, ViewW, ViewH);
            _viewport.gameObject.AddComponent<RectMask2D>();
            _content = HelmKit.Rect(_viewport, "Content");
            int rows = (_n + 1) / 2; _contentH = Mathf.Max(ViewH, rows * (CardH + GapY) - GapY + Pad * 2);
            SiteKit.At(_content, 0, 0, ViewW, _contentH);
            _maxY = Mathf.Max(0, _contentH - ViewH);

            for (int p = 0; p < _order.Length; p++)
            {
                int v = _order[p];
                _cards[v] = BuildCard(_be.Venues[v], v, p);
            }

            // scrollbar
            _track = HelmKit.Fill(_root, "ScrollTrack", HelmTheme.A(t.Text, 0.08f));
            SiteKit.At(_track.rectTransform, 968, ViewY + 4, 3, ViewH - 8);
            var th = HelmKit.Fill(_track.transform, "Thumb", HelmTheme.A(t.Text, 0.35f)); _thumb = th.rectTransform; SiteKit.At(_thumb, 0, 0, 3, 40);
            _track.gameObject.SetActive(_maxY > 0);
        }

        VenueCard BuildCard(HelmVenue v, int idx, int pos)
        {
            var t = _t; int col = pos % 2, row = pos / 2;
            float x = Pad + col * (CardW + GapX), y = Pad + row * (CardH + GapY);
            var panel = HelmKit.Panel(_content, "Card " + v.Name, t, false, v.Available);
            SiteKit.At(panel.rectTransform, x, y, CardW, CardH);
            var card = panel.gameObject.AddComponent<VenueCard>();
            var cg = panel.gameObject.AddComponent<CanvasGroup>(); cg.alpha = v.Available ? 1f : 0.46f;

            // thumbnail
            int r = Mathf.Max(t.RadiusSmall, 1);
            var fallback = Color.Lerp(HelmTheme.A(t.PanelHi, 1f), t.Accent, 0.14f);
            var thumb = SiteKit.Cover(panel.transform, "Thumb", null, r, fallback);
            SiteKit.At(thumb, 8, 8, CardW - 16, 148);
            card.Thumbnail = thumb.Find("Img").GetComponent<RawImage>();
            if (string.IsNullOrEmpty(v.ChartFile)) BuildPlaceholder(thumb, v);

            if (v.Available && v.Featured)
            {
                var fb = HelmKit.Badge(panel.transform, "Featured", t, t.Accent, true);
                SiteKit.At(fb, 20, 20, fb.sizeDelta.x, 24);
            }

            var name = HelmKit.Text(panel.transform, v.Name, HelmTextRole.Heading, t, null, TextAlignmentOptions.MidlineLeft, "Name");
            name.overflowMode = TextOverflowModes.Ellipsis; SiteKit.At(name.rectTransform, 16, 164, CardW - 32, 32);

            float locW = CardW - 32;
            if (v.Available && !string.IsNullOrEmpty(v.WaterType))
            {
                var wb = HelmKit.Badge(panel.transform, v.WaterType, t, t.Accent2);
                float bw = wb.sizeDelta.x; SiteKit.At(wb, CardW - 16 - bw, 204, bw, 24); locW = CardW - 32 - bw - 12;
            }
            var loc = HelmKit.Text(panel.transform, v.Location ?? "", HelmTextRole.Caption, t, t.TextDim, TextAlignmentOptions.MidlineLeft, "Location");
            loc.overflowMode = TextOverflowModes.Ellipsis; SiteKit.At(loc.rectTransform, 16, 204, locW, 24);
            if (!v.Available)
            {
                var cs = HelmKit.Text(panel.transform, "Coming soon", HelmTextRole.Caption, t, t.TextFaint, TextAlignmentOptions.MidlineRight, "ComingSoon");
                cs.fontStyle = FontStyles.Bold; SiteKit.At(cs.rectTransform, CardW - 216, 204, 200, 24);
            }

            // accent strip across the top, visible when selected
            var strip = HelmKit.Fill(panel.transform, "Strip", HelmTheme.A(t.Accent, 0f));
            SiteKit.At(strip.rectTransform, 14, 0, CardW - 28, 3);

            var border = panel.transform.Find("Border").GetComponent<Image>();
            int k = idx;
            card.Init(t, panel, border, strip, cg, v.Available, new Vector2(x, y), () => OnCardClick(k));
            return card;
        }

        void BuildPlaceholder(RectTransform thumb, HelmVenue v)
        {
            var t = _t;
            var bg = HelmTheme.A(t.PanelHi, 1f); var tint = HelmTheme.A(t.Accent, 1f);
            var tex = SiteKit.Gradient("helm-venue-ph-" + (int)t.Id, 64, 36, (u, w) =>
                Color.Lerp(bg, tint, Mathf.Clamp01(0.08f + 0.30f * (1f - w) * (0.4f + 0.6f * u))));
            var raw = SiteKit.Fill(thumb, "Placeholder", tex); raw.raycastTarget = false;
            var line = HelmTheme.A(t.Text, 0.07f);
            for (int i = 1; i < 4; i++) { var h = HelmKit.Fill(thumb, "GridH", line); SiteKit.At(h.rectTransform, 0, 148f * i / 4f, CardW - 16, 1); }
            for (int i = 1; i < 6; i++) { var h = HelmKit.Fill(thumb, "GridV", line); SiteKit.At(h.rectTransform, (CardW - 16) * i / 6f, 0, 1, 148); }
            var ini = HelmKit.Text(thumb, Initials(v.Name), HelmTextRole.Display, t, HelmTheme.A(t.Text, 0.55f), TextAlignmentOptions.Center, "Initials");
            ini.fontSize = t.DisplaySize * 0.8f; UIKit.Stretch(ini.rectTransform);
        }

        static string Initials(string s)
        {
            if (string.IsNullOrEmpty(s)) return "?";
            var sb = new System.Text.StringBuilder(3);
            foreach (var w in s.Split(' '))
            {
                if (w.Length == 0 || w == "of" || w == "de" || w == "the") continue;
                if (char.IsLetter(w[0])) sb.Append(char.ToUpperInvariant(w[0]));
                if (sb.Length >= 3) break;
            }
            return sb.Length > 0 ? sb.ToString() : s.Substring(0, 1).ToUpperInvariant();
        }

        void BuildPanel()
        {
            var t = _t;
            _panel = HelmKit.Panel(_root, "Conditions", t, false, true, true);
            SiteKit.At(_panel.rectTransform, PanX, PanY, PanW, PanH);
            _panelBorder = _panel.transform.Find("Border").GetComponent<Image>(); _lastBorder = _panelBorder.color;
            var P = _panel.rectTransform;

            var eye = HelmKit.Text(P, "Pre-launch", HelmTextRole.Label, t, t.Accent, TextAlignmentOptions.MidlineLeft, "Eyebrow");
            SiteKit.At(eye.rectTransform, InX, 36, InW, 22);
            _title = HelmKit.Text(P, "", HelmTextRole.Title, t, null, TextAlignmentOptions.MidlineLeft, "VenueName");
            _title.overflowMode = TextOverflowModes.Ellipsis; SiteKit.At(_title.rectTransform, InX, 60, InW, 60);
            _loc = HelmKit.Text(P, "", HelmTextRole.Body, t, t.TextDim, TextAlignmentOptions.MidlineLeft, "VenueLoc");
            _loc.overflowMode = TextOverflowModes.Ellipsis; SiteKit.At(_loc.rectTransform, InX, 124, InW, 28);
            HelmKit.Rule(P, t, 168, InX, InX);

            Section(P, "Time of day", 196);
            _timePills = HelmKit.Pills(P, t, TimeNames, 1, i => { var p = _be.Pick; p.Time = (TimeOfDayPick)i; Commit(p); }, 44, 8, 15);
            SiteKit.At((RectTransform)_timePills.transform, InX, 222, _timePills.Width, 44);

            Section(P, "Wind / sea state", 296);
            _seaPills = HelmKit.Pills(P, t, SeaNames, 1, i => { var p = _be.Pick; p.Sea = (SeaStatePick)i; Commit(p); }, 44, 8, 15);
            SiteKit.At((RectTransform)_seaPills.transform, InX, 322, _seaPills.Width, 44);

            // custom wind slider (revealed for Custom)
            var sr = HelmKit.Rect(P, "WindSlider"); SiteKit.At(sr, InX, 386, InW, 64);
            _sliderGroup = sr.gameObject.AddComponent<CanvasGroup>();
            _slider = sr.gameObject.AddComponent<HelmWindSlider>(); _slider.Build(t, InW);
            _slider.Changed = kt => { var p = _be.Pick; p.CustomWindKt = kt; Commit(p); };

            _spawnRoot = HelmKit.Rect(P, "SpawnRoot"); SiteKit.At(_spawnRoot, InX, SpawnYHidden, InW, 90);
            _spawn = new SpawnHolder[_n];

            // readouts
            HelmKit.Rule(P, t, 580, InX, InX);
            _windNum = ReadoutNum(P, "Wind", InX, " kt", 0);
            _waveNum = ReadoutNum(P, "Wave", InX + 240, " m", 2);
            Readout(P, "Time", InX + 480, out _timeText);
            HelmKit.Rule(P, t, 712, InX, InX);

            _summary = HelmKit.Text(P, "", HelmTextRole.Body, t, t.TextDim, TextAlignmentOptions.MidlineLeft, "Summary");
            _summary.fontSize = 17; _summary.overflowMode = TextOverflowModes.Ellipsis; SiteKit.At(_summary.rectTransform, InX, 764, InW, 28);
            var go = HelmKit.Button(P, "SetSail", "Set sail", HelmKit.ButtonKind.Primary, t, () => _nav.Launch(), 24);
            SiteKit.At((RectTransform)go.transform, InX, 808, InW, 64);
        }

        void Section(RectTransform parent, string label, float y)
        {
            var l = HelmKit.Text(parent, label, HelmTextRole.Label, _t, null, TextAlignmentOptions.MidlineLeft, "Section");
            SiteKit.At(l.rectTransform, InX, y, InW, 20);
        }

        TextMeshProUGUI ReadoutLabelAndValue(RectTransform P, string label, float x)
        {
            var l = HelmKit.Text(P, label, HelmTextRole.Label, _t, null, TextAlignmentOptions.MidlineLeft, "ReadLabel");
            SiteKit.At(l.rectTransform, x, 604, 220, 20);
            var v = HelmKit.Text(P, "", HelmTextRole.Number, _t, _t.Text, TextAlignmentOptions.MidlineLeft, "ReadValue");
            v.fontSize = 44; SiteKit.At(v.rectTransform, x, 628, 230, 60);
            return v;
        }
        HelmNumber ReadoutNum(RectTransform P, string label, float x, string suffix, int dec)
            => new HelmNumber(ReadoutLabelAndValue(P, label, x), _t, dec, suffix);
        void Readout(RectTransform P, string label, float x, out TextMeshProUGUI value) { value = ReadoutLabelAndValue(P, label, x); }

        // ------------------------------------------------------------------ spawn pills (built lazily per venue, cached)
        SpawnHolder EnsureSpawn(int v)
        {
            if (_spawn[v] != null) return _spawn[v];
            var ven = _be.Venues[v]; var sp = ven.Spawns; var h = new SpawnHolder();
            h.Root = HelmKit.Rect(_spawnRoot, "Spawn " + ven.Name); SiteKit.At(h.Root, 0, 0, InW, 90);
            if (sp != null && sp.Length > 1)
            {
                var l = HelmKit.Text(h.Root, "Starting route / spawn", HelmTextRole.Label, _t, null, TextAlignmentOptions.MidlineLeft, "Section");
                SiteKit.At(l.rectTransform, 0, 0, InW, 20);
                int vi = v;
                var pills = HelmKit.Pills(h.Root, _t, sp, 0, i => { var p = _be.Pick; p.Spawn = i; Commit(p); }, 44, 8, 15);
                var prt = (RectTransform)pills.transform; SiteKit.At(prt, 0, 26, pills.Width, 44);
                if (pills.Width > InW) { float s = InW / pills.Width; prt.localScale = new Vector3(s, s, 1); }
                h.Pills = pills;
            }
            else if (sp != null && sp.Length == 1)
            {
                var c = HelmKit.Text(h.Root, "Start  ·  " + sp[0], HelmTextRole.Body, _t, _t.TextDim, TextAlignmentOptions.MidlineLeft, "StartCaption");
                SiteKit.At(c.rectTransform, 0, 0, InW, 24);
            }
            return _spawn[v] = h;
        }

        // ------------------------------------------------------------------ state
        void OnCardClick(int v) { if (v < 0 || v >= _n || !_be.Venues[v].Available) return; _focus = 0; SelectVenue(v, true); }

        void Commit(HelmLaunch p) { _be.Pick = p; _be.PreviewConditions(p); Refresh(); }

        void SelectVenue(int v, bool commit)
        {
            if (v < 0 || v >= _n || !_be.Venues[v].Available) return;
            bool changed = v != _sel; _sel = v;
            if (commit)
            {
                var p = _be.Pick;
                if (p.Venue != v) { p.Venue = v; p.Spawn = 0; }
                _be.Pick = p; _be.PreviewConditions(p);
            }
            for (int i = 0; i < _n; i++) if (_cards[i] != null) _cards[i].SetSelected(i == v);
            if (changed || _title.text.Length == 0)
            {
                var ven = _be.Venues[v];
                _title.SetText(ven.Name ?? "");
                _loc.SetText(string.IsNullOrEmpty(ven.WaterType) ? (ven.Location ?? "") : (ven.Location + "  ·  " + ven.WaterType));
                for (int i = 0; i < _spawn.Length; i++) if (_spawn[i] != null) _spawn[i].Root.gameObject.SetActive(false);
                EnsureSpawn(v).Root.gameObject.SetActive(true);
                EnsureVisible(_posOf[v]);
            }
            Refresh();
        }

        void Refresh()
        {
            if (_sel < 0) return;
            var p = _be.Pick; var ven = _be.Venues[_sel];
            // spawn pill sync
            var sh = _spawn[_sel]; if (sh != null && sh.Pills != null && sh.Pills.Index != p.Spawn) sh.Pills.Select(p.Spawn, false);
            float kt, wave; Wind(p, ven, out kt, out wave);
            _windNum.Set(kt); _waveNum.Set(wave);
            int ti = Mathf.Clamp((int)p.Time, 0, 2);
            if (_timeText.text != TimeClock[ti]) _timeText.SetText(TimeClock[ti]);
            string boat = p.Boat >= 0 && p.Boat < _be.Boats.Count ? _be.Boats[p.Boat].Name : "";
            string sea = p.Sea == SeaStatePick.CalmGlass ? "Calm Glass" : (Mathf.RoundToInt(kt) + " kt");
            _summary.SetText(boat + "  ·  " + ven.Name + "  ·  " + TimeNames[ti] + "  ·  " + sea);
            float want = p.Sea == SeaStatePick.Custom ? 1f : 0f;
            _slideTarget = want;
        }

        static void Wind(HelmLaunch p, HelmVenue v, out float kt, out float wave)
        {
            float d = Mathf.Max(v.DefaultWaveM, 0.05f);
            switch (p.Sea)
            {
                case SeaStatePick.CalmGlass: kt = 4; wave = 0.05f; break;
                case SeaStatePick.Breeze15: kt = 15; wave = d; break;
                case SeaStatePick.Strong25: kt = 25; wave = Mathf.Max(d * 1.8f, 0.9f); break;
                default:
                    kt = Mathf.Clamp(p.CustomWindKt <= 0 ? 15 : p.CustomWindKt, 4, 35);
                    wave = Mathf.Max(0.05f, d * Mathf.Pow(kt / 15f, 1.2f)); break;
            }
        }

        // ------------------------------------------------------------------ screen lifecycle
        public void OnPage(HelmPage page) { _page = page; }

        public void OnShow()
        {
            _ticker.Fn = Tick;
            if (_n == 0) return;
            var p = _be.Pick;
            int v = p.Venue;
            if (v < 0 || v >= _n || !_be.Venues[v].Available)
            {
                v = _order.Length > 0 ? _order[0] : 0; p.Venue = v; p.Spawn = 0; _be.Pick = p;
            }
            _timePills.Select((int)p.Time, false); _seaPills.Select((int)p.Sea, false);
            _slider.SetValue(p.CustomWindKt <= 0 ? 15 : p.CustomWindKt, false);
            _sel = -1; _slideTarget = -1; _slideT = p.Sea == SeaStatePick.Custom ? 1f : 0f; ApplySlide(true);
            SelectVenue(v, false);
            _scrollY = _targetY; ApplyScroll(true);
            _focus = _page == HelmPage.Conditions ? 1 : 0; _focusT = _focus;
            _pulse = _page == HelmPage.Conditions ? 0f : 1f;
            _be.PreviewConditions(_be.Pick);
            _be.SetCameraShot(HelmCameraShot.Venue);
        }

        public void OnHide() { if (_ticker != null) _ticker.Fn = null; }

        void LoadNextVisibleThumbnail()
        {
            for (int pos = 0; pos < _order.Length; pos++)
            {
                float top = Pad + (pos / 2) * (CardH + GapY);
                if (top + CardH <= _scrollY) continue;
                if (top >= _scrollY + ViewH) break;
                int index = _order[pos];
                var card = _cards[index];
                var venue = _be.Venues[index];
                if (card.ThumbnailAttempted || string.IsNullOrEmpty(venue.ChartFile)) continue;
                card.ThumbnailAttempted = true;
                card.Thumbnail.texture = _thumbnails[index] = LoadThumbnail(venue.ChartFile);
                card.Thumbnail.enabled = card.Thumbnail.texture != null;
                if (!card.Thumbnail.enabled)
                    BuildPlaceholder((RectTransform)card.Thumbnail.transform.parent, venue);
                break;
            }
        }

        static Texture2D LoadThumbnail(string file)
        {
            byte[] png;
            try
            {
                png = File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath, "menu", file));
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                name = file,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            if (texture.LoadImage(png, markNonReadable: true)) return texture;
            UnityEngine.Object.Destroy(texture);
            return null;
        }

        void ReleaseThumbnails()
        {
            for (int i = 0; i < _thumbnails.Length; i++)
            {
                var texture = _thumbnails[i];
                if (texture == null) continue;
                _thumbnails[i] = null;
                var card = _cards[i];
                if (card != null && card.Thumbnail != null)
                {
                    card.Thumbnail.texture = null;
                    card.Thumbnail.enabled = false;
                    card.ThumbnailAttempted = false;
                }
                UnityEngine.Object.Destroy(texture);
            }
        }

        // ------------------------------------------------------------------ per-frame (no allocations)
        void Tick()
        {
            float dt = Time.unscaledDeltaTime;
            // keyboard
            if (KeyPressed(2)) _focus = 1 - _focus;
            if (_focus == 0)
            {
                if (UIInput.WasPressed(UIKey.Left)) Move(-1, 0);
                else if (UIInput.WasPressed(UIKey.Right)) Move(1, 0);
                else if (KeyPressed(0)) Move(0, -1);
                else if (KeyPressed(1)) Move(0, 1);
            }
            else if (_slideTarget > 0.5f)
            {
                if (UIInput.WasPressed(UIKey.Left)) _slider.Nudge(-1);
                else if (UIInput.WasPressed(UIKey.Right)) _slider.Nudge(1);
            }
            // wheel
            float s = UIInput.Scroll;
            if (s != 0 && _maxY > 0 && PointerOver(_viewport))
            {
                float notches = Mathf.Abs(s) >= 5f ? s / 120f : s;
                _targetY = Mathf.Clamp(_targetY - notches * 120f, 0, _maxY);
            }
            if (_scrollY != _targetY)
            {
                _scrollY = Mathf.Lerp(_scrollY, _targetY, 1f - Mathf.Exp(-dt * 14f));
                if (Mathf.Abs(_scrollY - _targetY) < 0.4f) _scrollY = _targetY;
                ApplyScroll(false);
            }
            LoadNextVisibleThumbnail();
            // reveal slider
            if (_slideTarget >= 0 && _slideT != _slideTarget)
            {
                _slideT = Mathf.MoveTowards(_slideT, _slideTarget, dt / Mathf.Max(0.05f, _t.Fast * 1.4f));
                ApplySlide(false);
            }
            // focus + pulse -> panel border
            float ft = _focus; if (_focusT != ft) _focusT = Mathf.MoveTowards(_focusT, ft, dt * 6f);
            if (_pulse < 1f) _pulse = Mathf.Min(1f, _pulse + dt / 1.2f);
            float a = _pulse < 0.22f ? _pulse / 0.22f : 1f - (_pulse - 0.22f) / 0.78f;
            a = a * a * (3f - 2f * a);
            var bc = Color.Lerp(Color.Lerp(_t.Line, _t.LineHi, _focusT * 0.7f), _t.LineHi, Mathf.Clamp01(a));
            if (_pulse >= 1f) bc = Color.Lerp(_t.Line, _t.LineHi, _focusT * 0.7f);
            if (bc != _lastBorder) { _lastBorder = bc; _panelBorder.color = bc; }
        }

        void Move(int dx, int dy)
        {
            if (_sel < 0 || _order.Length == 0) return;
            int pos = _posOf[_sel], step = dx != 0 ? dx : dy * 2;
            for (int q = pos + step; q >= 0 && q < _order.Length; q += step)
            {
                if (_be.Venues[_order[q]].Available) { SelectVenue(_order[q], true); return; }
            }
        }

        void EnsureVisible(int pos)
        {
            float top = Pad + (pos / 2) * (CardH + GapY) - Pad, bottom = top + CardH + Pad * 2;
            if (top < _targetY) _targetY = top;
            else if (bottom > _targetY + ViewH) _targetY = bottom - ViewH;
            _targetY = Mathf.Clamp(_targetY, 0, _maxY);
        }

        void ApplyScroll(bool force)
        {
            if (!force && _scrollY == _appliedY) return;
            _appliedY = _scrollY; _content.anchoredPosition = new Vector2(0, _scrollY);
            if (_maxY > 0)
            {
                float th = Mathf.Max(40f, (ViewH - 8) * ViewH / _contentH), room = ViewH - 8 - th;
                SiteKit.At(_thumb, 0, room * Mathf.Clamp01(_scrollY / _maxY), 3, th);
            }
        }

        void ApplySlide(bool force)
        {
            float e = _slideT * _slideT * (3f - 2f * _slideT);
            float y = Mathf.Lerp(SpawnYHidden, SpawnYShown, e);
            if (force || y != _lastSpawnY) { _lastSpawnY = y; _spawnRoot.anchoredPosition = new Vector2(InX, -y); }
            if (_sliderGroup.alpha != e) _sliderGroup.alpha = e;
            bool on = e > 0.01f;
            if (_sliderGroup.blocksRaycasts != on) { _sliderGroup.blocksRaycasts = on; _sliderGroup.interactable = on; }
        }

        // ------------------------------------------------------------------ input helpers
        static bool KeyPressed(int k)
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; if (kb == null) return false;
            switch (k) { case 0: return kb.upArrowKey.wasPressedThisFrame; case 1: return kb.downArrowKey.wasPressedThisFrame; default: return kb.tabKey.wasPressedThisFrame; }
#else
            switch (k) { case 0: return Input.GetKeyDown(KeyCode.UpArrow); case 1: return Input.GetKeyDown(KeyCode.DownArrow); default: return Input.GetKeyDown(KeyCode.Tab); }
#endif
        }

        static bool PointerOver(RectTransform r)
        {
            Vector2 sp;
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current == null) return false;
            sp = Mouse.current.position.ReadValue();
#else
            sp = Input.mousePosition;
#endif
            return RectTransformUtility.RectangleContainsScreenPoint(r, sp, null);
        }

        // ====================================================================== components
        sealed class Ticker : MonoBehaviour
        {
            public Action Fn, Release;
            void Update() => Fn?.Invoke();
            void OnDisable() => Release?.Invoke();
        }

        sealed class VenueCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
        {
            public RawImage Thumbnail;
            public bool ThumbnailAttempted;
            HelmTheme _t; Image _fill, _border, _strip; CanvasGroup _cg; RectTransform _rt;
            bool _avail, _hover, _sel; float _h, _s; Vector2 _base; Action _click;
            Color _cf, _cb, _cs; float _cScale = -1, _cY = float.NaN;

            public void Init(HelmTheme t, Image fill, Image border, Image strip, CanvasGroup cg, bool avail, Vector2 basePx, Action click)
            { _t = t; _fill = fill; _border = border; _strip = strip; _cg = cg; _avail = avail; _base = basePx; _click = click; _rt = (RectTransform)transform; Apply(); enabled = false; }

            public void SetSelected(bool s) { if (_sel == s) return; _sel = s; enabled = true; }
            public void OnPointerEnter(PointerEventData e) { if (!_avail) return; _hover = true; enabled = true; }
            public void OnPointerExit(PointerEventData e) { _hover = false; enabled = true; }
            public void OnPointerClick(PointerEventData e) { if (_avail && _click != null) _click(); }

            void Update()
            {
                float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 16f);
                float th = _hover ? 1f : 0f, ts = _sel ? 1f : 0f;
                _h = Mathf.Lerp(_h, th, k); _s = Mathf.Lerp(_s, ts, k);
                bool done = Mathf.Abs(_h - th) < 1e-3f && Mathf.Abs(_s - ts) < 1e-3f;
                if (done) { _h = th; _s = ts; }
                Apply();
                if (done) enabled = false;
            }

            void Apply()
            {
                var fill = Color.Lerp(_t.Panel, _t.PanelHi, Mathf.Max(_h * 0.8f, _s * 0.55f));
                var border = Color.Lerp(_t.Line, _t.LineHi, Mathf.Max(_s, _h * 0.45f));
                var strip = HelmTheme.A(_t.Accent, _s);
                if (fill != _cf) { _cf = fill; _fill.color = fill; }
                if (border != _cb) { _cb = border; _border.color = border; }
                if (strip != _cs) { _cs = strip; _strip.color = strip; }
                float sc = 1f + 0.012f * _s + 0.006f * _h;
                if (sc != _cScale) { _cScale = sc; _rt.localScale = new Vector3(sc, sc, 1); }
                float y = -_base.y + 4f * _s;
                if (y != _cY) { _cY = y; _rt.anchoredPosition = new Vector2(_base.x, y); }
            }
        }
    }

    /// <summary>Minimal themed slider for custom wind speed (4..35 kt): track, fill, handle; drag with the pointer, nudge with keys.</summary>
    public sealed class HelmWindSlider : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public const float Min = 4f, Max = 35f;
        public Action<float> Changed;
        RectTransform _hit, _fill, _handle; float _w, _kt = float.NaN; HelmNumber _num;

        public void Build(HelmTheme t, float width)
        {
            _w = width;
            var l = HelmKit.Text(transform, "Custom wind speed", HelmTextRole.Label, t, null, TextAlignmentOptions.MidlineLeft, "Label");
            SiteKit.At(l.rectTransform, 0, 0, width * 0.6f, 24);
            var v = HelmKit.Text(transform, "", HelmTextRole.Number, t, t.Accent, TextAlignmentOptions.MidlineRight, "Value");
            SiteKit.At(v.rectTransform, width * 0.5f, 0, width * 0.5f, 24); _num = new HelmNumber(v, t, 0, " kt");

            var hit = UIKit.Img(transform, "Hit", null, Color.clear, false, true); _hit = hit.rectTransform; SiteKit.At(_hit, 0, 30, width, 32);
            var track = HelmKit.Fill(_hit, "Track", HelmTheme.A(t.Text, 0.14f)); var tr = track.rectTransform;
            tr.anchorMin = new Vector2(0, 0.5f); tr.anchorMax = new Vector2(1, 0.5f); tr.pivot = new Vector2(0.5f, 0.5f); tr.sizeDelta = new Vector2(0, 4); tr.anchoredPosition = Vector2.zero;
            var fill = HelmKit.Fill(_hit, "Fill", t.Accent); _fill = fill.rectTransform;
            _fill.anchorMin = _fill.anchorMax = new Vector2(0, 0.5f); _fill.pivot = new Vector2(0, 0.5f); _fill.sizeDelta = new Vector2(0, 4); _fill.anchoredPosition = Vector2.zero;
            var hd = UIKit.Img(_hit, "Handle", t.Corner == HelmCorner.Square ? null : UIKit.Circle(), t.Accent, false);
            _handle = hd.rectTransform; _handle.anchorMin = _handle.anchorMax = new Vector2(0, 0.5f); _handle.pivot = new Vector2(0.5f, 0.5f);
            _handle.sizeDelta = t.Corner == HelmCorner.Square ? new Vector2(12, 24) : new Vector2(22, 22);
            var ring = UIKit.Img(_handle, "Ring", t.Corner == HelmCorner.Square ? null : UIKit.Ring(2), HelmTheme.A(t.AccentInk, 0.0f), false); UIKit.Stretch(ring.rectTransform);
            SetValue(15, false);
        }

        public void SetValue(float kt, bool notify)
        {
            kt = Mathf.Clamp(Mathf.Round(kt), Min, Max);
            if (kt != _kt)
            {
                _kt = kt; float u = (kt - Min) / (Max - Min);
                _fill.sizeDelta = new Vector2(_w * u, 4); _handle.anchoredPosition = new Vector2(_w * u, 0);
                _num.Set(kt);
                if (notify && Changed != null) Changed(kt);
            }
        }

        public void Nudge(int d) { SetValue(_kt + d, true); }
        public void OnPointerDown(PointerEventData e) { FromPointer(e); }
        public void OnDrag(PointerEventData e) { FromPointer(e); }

        void FromPointer(PointerEventData e)
        {
            Vector2 lp;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_hit, e.position, e.pressEventCamera, out lp)) return;
            var r = _hit.rect; float u = Mathf.InverseLerp(r.xMin, r.xMax, lp.x);
            SetValue(Mathf.Lerp(Min, Max, u), true);
        }
    }
}
