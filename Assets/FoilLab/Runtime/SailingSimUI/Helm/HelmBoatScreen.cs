// HelmBoatScreen.cs - Boat Selector. Left: grouped, smooth-scrolling boat list. Right: spec card (badges, four stat bars,
// spec row, livery swatches, CTAs). The centre ~40% is left clear for the backend's live hero camera.
// Built once; selection changes only touch cached components (strings built on change, never per frame).
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SailingSim.UI.Helm
{
    public sealed class HelmBoatScreen : IHelmScreen
    {
        public string Title => "Boats";

        // ---- layout (1920x1080 reference, top-left space)
        const float ListX = 64, ListY = 104, ListW = 400, ListH = 916;
        const float VpX = 8, VpY = 64, VpW = 384, VpH = 840;
        const float RowH = 52, GroupH = 40, GroupGap = 8;
        const float CardX = 1440, CardY = 104, CardW = 416, CardH = 916, Pad = 28, Inner = CardW - Pad * 2;

        IHelmBackend _be; HelmTheme _t; IHelmNavigator _nav;
        Pump _pump;
        readonly List<BoatRow> _rows = new List<BoatRow>();       // by boat index (null if boat not listed)
        readonly List<int> _order = new List<int>();               // visual order -> boat index
        readonly List<float> _rowTop = new List<float>();          // by boat index
        int _sel = -1;

        // scroll
        RectTransform _content, _vp; Image _thumb; float _contentH, _scroll, _scrollTarget;
        // card
        CanvasGroup _cardGroup; float _fade = 1;
        TextMeshProUGUI _eyebrow, _name, _tag, _handling, _blurb, _liveryName, _liveryLabel;
        RectTransform[] _diffBadges = new RectTransform[4]; RectTransform _foilBadge;
        HelmStatBar _sSpeed, _sStab, _sLift, _sResp;
        HelmNumber _nLen, _nCrew, _nTop;
        RectTransform _liverySection; Swatch[] _swatches;
        float[] _diffW = new float[4];

        public void Build(RectTransform root, IHelmBackend backend, HelmTheme theme, IHelmNavigator nav)
        {
            _be = backend; _t = theme; _nav = nav;
            var boats = backend.Boats;
            BuildList(root, boats);
            BuildCard(root, boats);
            _pump = root.gameObject.AddComponent<Pump>(); _pump.Owner = this; _pump.enabled = false;
        }

        // ================================================================== list
        static readonly BoatGroup[] GroupOrder = { BoatGroup.BeachCats, BoatGroup.Multihulls, BoatGroup.FoilingCup, BoatGroup.SkiffsMonohulls, BoatGroup.Offshore };

        static string GroupName(BoatGroup g)
        {
            switch (g)
            {
                case BoatGroup.Flagship: return "Flagship";
                case BoatGroup.BeachCats: return "Beach Cats";
                case BoatGroup.Multihulls: return "Multihulls";
                case BoatGroup.FoilingCup: return "Foiling / Cup";
                case BoatGroup.SkiffsMonohulls: return "Skiffs & Monohulls";
                default: return "Offshore";
            }
        }

        string Caps(string s) => _t.CapsLabels ? s.ToUpperInvariant() : s;

        void BuildList(RectTransform root, IReadOnlyList<HelmBoat> boats)
        {
            var t = _t;
            var panel = HelmKit.Panel(root, "BoatListPanel", t, false, true, true);
            var prt = HelmKit.At(panel.rectTransform, ListX, ListY, ListW, ListH);

            var head = HelmKit.Text(prt, "Boats", HelmTextRole.Label, t, t.Accent); head.fontSize = 14; HelmKit.At(head.rectTransform, 24, 22, 200, 22);
            var cnt = HelmKit.Text(prt, "", HelmTextRole.Number, t, t.TextDim, TextAlignmentOptions.MidlineRight); cnt.fontSize = 16;
            HelmKit.At(cnt.rectTransform, ListW - 24 - 120, 22, 120, 22);
            new HelmNumber(cnt, t, 0).Set(boats.Count);
            HelmKit.Rule(prt, t, 56, 24, 24);

            // viewport: RectMask2D clips; our own damped scroller (mouse wheel + keyboard follow) moves the content
            _vp = HelmKit.Rect(prt, "Viewport"); HelmKit.At(_vp, VpX, VpY, VpW, VpH);
            var hit = _vp.gameObject.AddComponent<Image>(); hit.color = Color.clear; hit.raycastTarget = true;
            _vp.gameObject.AddComponent<RectMask2D>();
            var sc = _vp.gameObject.AddComponent<Scroller>(); sc.Owner = this;
            _content = HelmKit.Rect(_vp, "Content");

            // order: Featured (flag + Flagship group), then groups
            var featured = new List<int>(); var byGroup = new List<int>[6];
            for (int g = 0; g < 6; g++) byGroup[g] = new List<int>();
            for (int i = 0; i < boats.Count; i++)
            {
                if (boats[i].Featured || boats[i].Group == BoatGroup.Flagship) featured.Add(i);
                else byGroup[(int)boats[i].Group].Add(i);
            }
            for (int i = 0; i < boats.Count; i++) { _rows.Add(null); _rowTop.Add(0); }

            float y = 0;
            if (featured.Count > 0) y = AddGroup("Featured", featured, boats, y);
            foreach (var g in GroupOrder) if (byGroup[(int)g].Count > 0) y = AddGroup(GroupName(g), byGroup[(int)g], boats, y);
            _contentH = y;
            HelmKit.At(_content, 0, 0, VpW, Mathf.Max(y, VpH));

            // thin scroll thumb on the right edge of the viewport
            _thumb = HelmKit.Fill(_vp, "Thumb", HelmTheme.A(t.Text, 0.22f));
            HelmKit.At(_thumb.rectTransform, VpW - 3, 0, 2, 40); _thumb.gameObject.SetActive(_contentH > VpH + 1);
        }

        float AddGroup(string title, List<int> idx, IReadOnlyList<HelmBoat> boats, float y)
        {
            var cap = HelmKit.Text(_content, title, HelmTextRole.Caption, _t, _t.TextDim);
            cap.fontStyle = FontStyles.Bold; HelmKit.At(cap.rectTransform, 16, y + 12, 300, 18);
            HelmKit.Rule(_content, _t, y + GroupH - 4, 16, 16);
            y += GroupH;
            foreach (int i in idx)
            {
                var row = BoatRow.Create(_content, _t, boats[i], i, this);
                HelmKit.At(row.Rect, 0, y, VpW, RowH);
                _rows[i] = row; _rowTop[i] = y; _order.Add(i);
                y += RowH;
            }
            return y + GroupGap;
        }

        // ================================================================== card
        void BuildCard(RectTransform root, IReadOnlyList<HelmBoat> boats)
        {
            var t = _t;
            var card = HelmKit.Panel(root, "BoatCard", t, false, true, true);
            var crt = HelmKit.At(card.rectTransform, CardX, CardY, CardW, CardH);

            var body = HelmKit.Rect(crt, "Body"); HelmKit.At(body, 0, 0, CardW, CardH);
            _cardGroup = body.gameObject.AddComponent<CanvasGroup>(); _cardGroup.blocksRaycasts = false;

            _eyebrow = HelmKit.Text(body, "", HelmTextRole.Label, t, t.Accent); _eyebrow.fontSize = 14; HelmKit.At(_eyebrow.rectTransform, Pad, 30, Inner, 20);

            _name = HelmKit.Text(body, "", HelmTextRole.Title, t, t.Text);
            _name.enableAutoSizing = true; _name.fontSizeMin = 22; _name.fontSizeMax = t.TitleSize; _name.overflowMode = TextOverflowModes.Ellipsis;
            HelmKit.At(_name.rectTransform, Pad, 52, Inner, 58);

            _tag = HelmKit.Text(body, "", HelmTextRole.Body, t, t.TextDim); _tag.fontSize = 17; HelmKit.At(_tag.rectTransform, Pad, 114, Inner, 24);

            // badges (pre-built; toggled)
            string[] dn = { "Beginner", "Intermediate", "Advanced", "Expert" };
            Color[] dc = { t.Good, t.Id == HelmThemeId.Broadcast ? t.Accent : t.Accent2, t.Warn, t.Danger };
            for (int i = 0; i < 4; i++)
            {
                var b = HelmKit.Badge(body, dn[i], t, dc[i], false); _diffW[i] = b.sizeDelta.x;
                HelmKit.At(b, Pad, 150, _diffW[i], 24); b.gameObject.SetActive(false); _diffBadges[i] = b;
            }
            _foilBadge = HelmKit.Badge(body, "Foiling", t, t.Accent, true);
            HelmKit.At(_foilBadge, Pad, 150, _foilBadge.sizeDelta.x, 24); _foilBadge.gameObject.SetActive(false);

            _handling = HelmKit.Text(body, "", HelmTextRole.Body, t, t.Text); _handling.fontSize = 16; _handling.overflowMode = TextOverflowModes.Ellipsis;
            HelmKit.At(_handling.rectTransform, Pad, 190, Inner, 24);
            _blurb = HelmKit.Para(body, "", t, 15); HelmKit.At(_blurb.rectTransform, Pad, 220, Inner, 72);
            _blurb.overflowMode = TextOverflowModes.Ellipsis;

            HelmKit.Rule(body, t, 308, Pad, Pad);

            _sSpeed = HelmKit.StatBar(body, t, "Top speed", Inner); HelmKit.At((RectTransform)_sSpeed.transform, Pad, 330, Inner, 38);
            _sStab = HelmKit.StatBar(body, t, "Stability", Inner); HelmKit.At((RectTransform)_sStab.transform, Pad, 386, Inner, 38);
            _sLift = HelmKit.StatBar(body, t, "Foiling lift", Inner); HelmKit.At((RectTransform)_sLift.transform, Pad, 442, Inner, 38);
            _sResp = HelmKit.StatBar(body, t, "Responsiveness", Inner); HelmKit.At((RectTransform)_sResp.transform, Pad, 498, Inner, 38);

            HelmKit.Rule(body, t, 556, Pad, Pad);

            float cw = Inner / 3f;
            string[] sl = { "Length", "Crew", "Top speed" };
            string[] ss = { " m", "", " kt" };
            HelmNumber[] nums = new HelmNumber[3];
            for (int i = 0; i < 3; i++)
            {
                var l = HelmKit.Text(body, sl[i], HelmTextRole.Caption, t, t.TextDim); HelmKit.At(l.rectTransform, Pad + cw * i, 576, cw, 16);
                var n = HelmKit.Text(body, "", HelmTextRole.Number, t, t.Text); HelmKit.At(n.rectTransform, Pad + cw * i, 596, cw, 32);
                nums[i] = new HelmNumber(n, t, i == 0 ? 1 : 0, ss[i]);
            }
            _nLen = nums[0]; _nCrew = nums[1]; _nTop = nums[2];

            // livery
            int maxLiv = 0; foreach (var b in boats) if (b.Liveries != null && b.Liveries.Length > maxLiv) maxLiv = b.Liveries.Length;
            _liverySection = HelmKit.Rect(body, "Livery"); HelmKit.At(_liverySection, Pad, 656, Inner, 60);
            _liveryLabel = HelmKit.Text(_liverySection, "Livery", HelmTextRole.Caption, t, t.TextDim); HelmKit.At(_liveryLabel.rectTransform, 0, 0, 120, 16);
            _liveryName = HelmKit.Text(_liverySection, "", HelmTextRole.Caption, t, t.Text, TextAlignmentOptions.MidlineRight); HelmKit.At(_liveryName.rectTransform, Inner - 240, 0, 240, 16);
            _swatches = new Swatch[maxLiv];
            for (int i = 0; i < maxLiv; i++)
            {
                int k = i;
                _swatches[i] = Swatch.Create(_liverySection, t, () => PickLivery(k));
                HelmKit.At(_swatches[i].Rect, i * 40 + 4, 26, 28, 28);
            }
            _liverySection.gameObject.SetActive(false);

            // CTAs (outside the crossfading body)
            var primary = HelmKit.Button(crt, "ChooseVenue", "Choose venue", HelmKit.ButtonKind.Primary, t, () => _nav.Go(HelmPage.Venues), 18);
            HelmKit.At((RectTransform)primary.transform, Pad, CardH - Pad - 44 - 8 - 52, Inner, 52);
            var ghost = HelmKit.Button(crt, "SetSail", "Set sail", HelmKit.ButtonKind.Ghost, t, () => _nav.Launch(), 16);
            HelmKit.At((RectTransform)ghost.transform, Pad, CardH - Pad - 44, Inner, 44);
        }

        // ================================================================== selection
        public void Select(int i, bool userChange)
        {
            var boats = _be.Boats;
            if (boats.Count == 0) return;
            i = Mathf.Clamp(i, 0, boats.Count - 1);
            if (i == _sel && !userChange) { return; }
            bool changed = i != _sel;
            if (_sel >= 0 && _sel < _rows.Count && _rows[_sel] != null) _rows[_sel].SetSelected(false);
            _sel = i;
            if (_rows[i] != null) _rows[i].SetSelected(true);
            if (changed)
            {
                var p = _be.Pick; p.Boat = i; p.Livery = 0; _be.Pick = p;
                _be.PreviewBoat(i);
                ShowCard(boats[i]);
                _fade = 0; _cardGroup.alpha = 0; if (_pump != null) _pump.enabled = true;
            }
            EnsureVisible(i);
        }

        void PickLivery(int i)
        {
            var b = _be.Boats[_sel]; if (b.Liveries == null || i >= b.Liveries.Length) return;
            var p = _be.Pick; p.Livery = i; _be.Pick = p; _be.PreviewLivery(i);
            ApplyLivery(b, i);
        }

        void ApplyLivery(HelmBoat b, int sel)
        {
            for (int i = 0; i < _swatches.Length; i++) _swatches[i].SetSelected(i == sel);
            _liveryName.text = Caps(sel < b.Liveries.Length ? b.Liveries[sel] : "");
        }

        void ShowCard(HelmBoat b)
        {
            var t = _t;
            _eyebrow.text = Caps(GroupName(b.Group));
            _name.text = t.Id == HelmThemeId.Broadcast ? b.Name.ToUpperInvariant() : b.Name;
            _tag.text = b.ClassTag ?? "";
            int d = b.Difficulty01 < 0.35f ? 0 : b.Difficulty01 < 0.6f ? 1 : b.Difficulty01 < 0.85f ? 2 : 3;
            for (int i = 0; i < 4; i++) _diffBadges[i].gameObject.SetActive(i == d);
            _foilBadge.gameObject.SetActive(b.Foils);
            if (b.Foils) HelmKit.At(_foilBadge, Pad + _diffW[d] + 8, 150, _foilBadge.sizeDelta.x, 24);
            _handling.text = b.Handling ?? ""; _blurb.text = b.Blurb ?? "";

            _sSpeed.SetValue(b.Speed01, b.TopSpeedKt, 0, " kt", t.Accent);
            _sStab.SetValue(b.Stability01, b.Stability01 * 10f, 1, null, t.Accent);
            if (b.Foils) _sLift.SetValue(b.Lift01, b.Lift01 * 10f, 1, null, t.Accent);
            else _sLift.SetValue(0f, 0f, 1, null, t.TextFaint);
            _sResp.SetValue(b.Response01, b.Response01 * 10f, 1, null, t.Accent);

            _nLen.Set(b.LengthM); _nCrew.Set(b.Crew); _nTop.Set(b.TopSpeedKt);

            int nl = b.Liveries == null ? 0 : b.Liveries.Length;
            _liverySection.gameObject.SetActive(nl > 0);
            for (int i = 0; i < _swatches.Length; i++)
            {
                bool on = i < nl; _swatches[i].Rect.gameObject.SetActive(on);
                if (on) _swatches[i].SetColor(b.LiveryColors != null && i < b.LiveryColors.Length ? b.LiveryColors[i] : t.Accent);
            }
            if (nl > 0) ApplyLivery(b, Mathf.Clamp(_be.Pick.Livery, 0, nl - 1));
        }

        void Move(int dir)
        {
            if (_order.Count == 0) return;
            int pos = _order.IndexOf(_sel); if (pos < 0) pos = 0;
            pos = Mathf.Clamp(pos + dir, 0, _order.Count - 1);
            Select(_order[pos], true);
        }

        // ================================================================== scrolling
        void EnsureVisible(int boatIndex)
        {
            if (boatIndex < 0 || boatIndex >= _rowTop.Count) return;
            float top = _rowTop[boatIndex], bot = top + RowH;
            // include the group header when the row is first in its group (keeps context in view)
            float want = _scrollTarget;
            if (top - GroupH < want) want = Mathf.Max(0, top - GroupH);
            else if (bot > want + VpH) want = bot - VpH + 8;
            SetScrollTarget(want);
        }

        void SetScrollTarget(float v)
        {
            _scrollTarget = Mathf.Clamp(v, 0, Mathf.Max(0, _contentH - VpH));
            if (_pump != null) _pump.enabled = true;
        }

        internal void OnWheel(float dirY) => SetScrollTarget(_scrollTarget - Mathf.Sign(dirY) * 104f);

        void ApplyScroll()
        {
            _content.anchoredPosition = new Vector2(0, _scroll);
            if (_thumb.gameObject.activeSelf)
            {
                float max = Mathf.Max(1, _contentH - VpH), th = Mathf.Clamp(VpH * VpH / _contentH, 40, VpH);
                _thumb.rectTransform.sizeDelta = new Vector2(2, th);
                _thumb.rectTransform.anchoredPosition = new Vector2(VpW - 3, -(VpH - th) * Mathf.Clamp01(_scroll / max));
            }
        }

        // ================================================================== per-frame (alloc free; keys polled only while shown)
        float _holdT; int _holdDir;

        internal void Tick()
        {
            float dt = Time.unscaledDeltaTime;
            // scroll smoothing
            if (_scroll != _scrollTarget)
            {
                _scroll = Mathf.Lerp(_scroll, _scrollTarget, 1 - Mathf.Exp(-dt * 16f));
                if (Mathf.Abs(_scroll - _scrollTarget) < 0.3f) _scroll = _scrollTarget;
                ApplyScroll();
            }
            // card crossfade
            if (_fade < 1)
            {
                _fade = Mathf.Min(1, _fade + dt / Mathf.Max(0.01f, _t.Fast));
                _cardGroup.alpha = _fade;
            }
            PollKeys(dt);
        }

        internal bool Idle => _scroll == _scrollTarget && _fade >= 1;

        void PollKeys(float dt)
        {
            int dir = 0; bool enter = false, pressed = false;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                bool up = kb.upArrowKey.isPressed || kb.wKey.isPressed, down = kb.downArrowKey.isPressed || kb.sKey.isPressed;
                pressed = kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame;
                dir = up == down ? 0 : up ? -1 : 1;
                enter = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
            }
#else
            bool up2 = Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W), down2 = Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S);
            pressed = Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S);
            dir = up2 == down2 ? 0 : up2 ? -1 : 1;
            enter = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
#endif
            if (dir == 0) { _holdDir = 0; }
            else if (pressed || dir != _holdDir)
            {
                _holdDir = dir; _holdT = 0.34f; Move(dir);
            }
            else
            {
                _holdT -= dt;
                if (_holdT <= 0) { _holdT += 0.07f; Move(dir); }
            }
            if (enter && _nav != null) _nav.Go(HelmPage.Venues);
        }

        // ================================================================== show / hide
        public void OnShow()
        {
            if (_be.Boats.Count == 0) return;
            _holdDir = 0;
            int want = Mathf.Clamp(_be.Pick.Boat, 0, _be.Boats.Count - 1);
            if (want != _sel) Select(want, false);
            else { _be.PreviewBoat(want); EnsureVisible(want); }
            // snap the list to the selection on entry
            _scroll = _scrollTarget; ApplyScroll();
            if (_sel >= 0 && _be.Boats[_sel].Liveries != null && _be.Boats[_sel].Liveries.Length > 0) ApplyLivery(_be.Boats[_sel], Mathf.Clamp(_be.Pick.Livery, 0, _be.Boats[_sel].Liveries.Length - 1));
            _be.SetCameraShot(HelmCameraShot.BoatHero);
            _pump.enabled = true;
        }

        public void OnHide() { if (_pump != null) _pump.enabled = false; }

        // ================================================================== components
        sealed class Pump : MonoBehaviour
        {
            public HelmBoatScreen Owner;
            void Update() { Owner.Tick(); }
        }

        sealed class Scroller : MonoBehaviour, IScrollHandler
        {
            public HelmBoatScreen Owner;
            public void OnScroll(PointerEventData e) { if (Mathf.Abs(e.scrollDelta.y) > 0.001f) Owner.OnWheel(e.scrollDelta.y); }
        }

        sealed class BoatRow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
        {
            public RectTransform Rect; HelmTheme _t; HelmBoatScreen _o; int _i;
            Image _bg, _bar; TextMeshProUGUI _name, _tag, _speed; Image _foil;
            bool _sel, _hover;

            public static BoatRow Create(RectTransform parent, HelmTheme t, HelmBoat b, int index, HelmBoatScreen owner)
            {
                var bg = UIKit.Img(parent, "Row " + b.Name, null, Color.clear, false, true);
                var r = bg.gameObject.AddComponent<BoatRow>();
                r.Rect = bg.rectTransform; r._t = t; r._o = owner; r._i = index; r._bg = bg;

                r._bar = HelmKit.Fill(bg.transform, "Bar", t.Accent); var bt = r._bar.rectTransform;
                bt.anchorMin = new Vector2(0, 0); bt.anchorMax = new Vector2(0, 1); bt.pivot = new Vector2(0, 0.5f); bt.sizeDelta = new Vector2(3, -12); bt.anchoredPosition = Vector2.zero;
                r._bar.gameObject.SetActive(false);

                r._name = HelmKit.Text(bg.transform, b.Name, HelmTextRole.Heading, t, t.Text);
                r._name.fontSize = 19; r._name.overflowMode = TextOverflowModes.Ellipsis; HelmKit.At(r._name.rectTransform, 16, 6, 252, 26);
                r._tag = HelmKit.Text(bg.transform, b.ClassTag ?? "", HelmTextRole.Caption, t, t.TextDim, TextAlignmentOptions.MidlineLeft);
                r._tag.overflowMode = TextOverflowModes.Ellipsis; HelmKit.At(r._tag.rectTransform, 16, 31, 252, 16);
                r._speed = HelmKit.Text(bg.transform, "", HelmTextRole.Number, t, t.TextDim, TextAlignmentOptions.MidlineRight);
                r._speed.fontSize = 16; HelmKit.At(r._speed.rectTransform, 262, 14, 84, 24);
                new HelmNumber(r._speed, t, 0, " kt").Set(b.TopSpeedKt);
                if (b.Foils)
                {
                    r._foil = UIKit.Img(bg.transform, "Foil", UIKit.Triangle(), t.Accent);
                    HelmKit.At(r._foil.rectTransform, 358, 21, 10, 10);
                }
                r.Paint();
                return r;
            }

            public void SetSelected(bool s) { if (_sel == s) return; _sel = s; Paint(); }
            public void OnPointerEnter(PointerEventData e) { _hover = true; Paint(); }
            public void OnPointerExit(PointerEventData e) { _hover = false; Paint(); }
            public void OnPointerClick(PointerEventData e) { _o.Select(_i, true); }

            void Paint()
            {
                var t = _t;
                Color fill = _sel ? t.AccentSoft : _hover ? HelmTheme.A(t.PanelHi, t.Id == HelmThemeId.ChartRoom ? 0.9f : 0.55f) : Color.clear;
                if (_bg.color != fill) _bg.color = fill;
                bool bar = _sel && t.AccentEdge; if (_bar.gameObject.activeSelf != bar) _bar.gameObject.SetActive(bar);
                Color nc = _sel && !t.AccentEdge ? t.Accent : t.Text; if (_name.color != nc) _name.color = nc;
                Color sc = _sel ? t.Text : t.TextDim; if (_speed.color != sc) _speed.color = sc;
            }
        }

        sealed class Swatch : MonoBehaviour
        {
            public RectTransform Rect; Image _dot, _ring;

            public static Swatch Create(RectTransform parent, HelmTheme t, System.Action onClick)
            {
                var dot = UIKit.Img(parent, "Swatch", UIKit.Circle(), Color.white, false, true);
                var s = dot.gameObject.AddComponent<Swatch>(); s.Rect = dot.rectTransform; s._dot = dot;
                var edge = UIKit.Img(dot.transform, "Edge", UIKit.Ring(10), HelmTheme.A(t.Text, 0.35f)); UIKit.Stretch(edge.rectTransform);
                s._ring = UIKit.Img(dot.transform, "Sel", UIKit.Ring(14), t.Accent);
                HelmKit.At(s._ring.rectTransform, -5, -5, 38, 38); s._ring.gameObject.SetActive(false);
                var b = dot.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.targetGraphic = dot;
                b.onClick.AddListener(() => onClick());
                return s;
            }

            public void SetColor(Color c) { if (_dot.color != c) _dot.color = c; }
            public void SetSelected(bool on) { if (_ring.gameObject.activeSelf != on) _ring.gameObject.SetActive(on); }
        }
    }
}
