// HelmHomeScreen.cs - the main menu page over the live 3D orbit: big title, tagline, a vertical menu (SET SAIL is the one
// accent slab) and a compact "Current setup" card bottom-right. The right ~55 % of the screen is left clear for the boat.
// Also holds two small internals shared with the settings page: HelmListRow (eased focus row) and HelmInput (menu keys).
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SailingSim.UI.Helm
{
    /// <summary>Menu navigation keys (keyboard + gamepad), polled by screen drivers.</summary>
    internal static class HelmInput
    {
        public static bool Up, Down, Left, Right, Confirm, Toggle;

        /// <summary>Call once per frame from a driver before reading the flags.</summary>
        public static void Poll()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var pad = Gamepad.current;
            Up = (kb != null && kb.upArrowKey.wasPressedThisFrame) || (pad != null && pad.dpad.up.wasPressedThisFrame);
            Down = (kb != null && kb.downArrowKey.wasPressedThisFrame) || (pad != null && pad.dpad.down.wasPressedThisFrame);
            Left = (kb != null && kb.leftArrowKey.wasPressedThisFrame) || (pad != null && pad.dpad.left.wasPressedThisFrame);
            Right = (kb != null && kb.rightArrowKey.wasPressedThisFrame) || (pad != null && pad.dpad.right.wasPressedThisFrame);
            Confirm = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            Toggle = Confirm || (kb != null && kb.spaceKey.wasPressedThisFrame);
#else
            Up = Input.GetKeyDown(KeyCode.UpArrow); Down = Input.GetKeyDown(KeyCode.DownArrow);
            Left = Input.GetKeyDown(KeyCode.LeftArrow); Right = Input.GetKeyDown(KeyCode.RightArrow);
            Confirm = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            Toggle = Confirm || Input.GetKeyDown(KeyCode.Space);
#endif
        }
    }

    /// <summary>A menu row with an eased focus/hover state. Primary = accent slab; otherwise a text row with a left marker bar.</summary>
    internal sealed class HelmListRow : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public int Index; public Action<int> OnHover, OnClick;
        public TextMeshProUGUI Label, Sub;
        HelmTheme _t; Image _bg, _marker; RectTransform _labelRt; float _ly;
        bool _primary, _focus, _hover; float _v; const float BaseX = 20f;

        public bool Focus { get => _focus; set { if (_focus != value) { _focus = value; enabled = true; } } }

        public static HelmListRow Make(RectTransform parent, HelmTheme t, string name, float x, float y, float w, float h, string text, float size,
                                       bool primary, string sub, int index, Action<int> hover, Action<int> click)
        {
            var round = t.RadiusSmall > 0 ? UIKit.RoundRect(t.RadiusSmall) : null;
            var bg = UIKit.Img(parent, name, round, Color.clear, true, true);
            SiteKit.At(bg.rectTransform, x, y, w, h);
            var row = bg.gameObject.AddComponent<HelmListRow>();
            row._t = t; row._bg = bg; row._primary = primary; row.Index = index; row.OnHover = hover; row.OnClick = click;
            if (t.Id == HelmThemeId.Broadcast) text = text.ToUpperInvariant();
            if (!primary)
            {
                var m = HelmKit.Fill(bg.transform, "Marker", Color.clear);
                var mr = m.rectTransform; mr.anchorMin = mr.anchorMax = new Vector2(0, 0.5f); mr.pivot = new Vector2(0, 0.5f);
                mr.sizeDelta = new Vector2(3, h * 0.55f); mr.anchoredPosition = Vector2.zero;
                row._marker = m;
            }
            var label = HelmKit.Text(bg.transform, text, HelmTextRole.Title, t, null, TextAlignmentOptions.MidlineLeft, "Label");
            label.fontSize = size;
            if (primary)
            {
                SiteKit.At(label.rectTransform, BaseX, 12, w - 90, 50);
                var s = HelmKit.Text(bg.transform, sub ?? "", HelmTextRole.Body, t, HelmTheme.A(t.AccentInk, 0.75f), TextAlignmentOptions.MidlineLeft, "Sub");
                s.fontSize = 16; SiteKit.At(s.rectTransform, BaseX, 62, w - 90, 24);
                row.Sub = s;
                label.color = t.AccentInk;
                var ch = UIKit.Chevron(bg.transform, 1, 28, t.AccentInk, 3f);
                ch.anchorMin = ch.anchorMax = new Vector2(1, 0.5f); ch.pivot = new Vector2(0.5f, 0.5f); ch.anchoredPosition = new Vector2(-36, 0);
            }
            else SiteKit.At(label.rectTransform, BaseX, 0, w - 40, h);
            row.Label = label; row._labelRt = label.rectTransform; row._ly = row._labelRt.anchoredPosition.y;
            row._v = 0; row.Apply(); row.enabled = false;
            return row;
        }

        public void OnPointerEnter(PointerEventData e) { _hover = true; enabled = true; OnHover?.Invoke(Index); }
        public void OnPointerExit(PointerEventData e) { _hover = false; enabled = true; }
        public void OnPointerClick(PointerEventData e) { OnClick?.Invoke(Index); }

        void Update()
        {
            float target = _focus ? 1f : _hover ? 0.5f : 0f;
            _v = Mathf.Lerp(_v, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 20f));
            if (Mathf.Abs(_v - target) < 0.004f) { _v = target; Apply(); enabled = false; return; }
            Apply();
        }

        void Apply()
        {
            if (_t == null || _bg == null) { enabled = false; return; }   // a script reload in Play drops the non-serialized refs
            float v = Mathf.Max(_v, 0f); Color c;
            if (_primary)
            {
                c = Color.Lerp(_t.Accent, Color.Lerp(_t.Accent, Color.white, 0.22f), v);
                if (_bg.color != c) _bg.color = c;
            }
            else
            {
                c = HelmTheme.A(_t.AccentSoft, _t.AccentSoft.a * v);
                if (_bg.color != c) _bg.color = c;
                c = HelmTheme.A(_t.Accent, v);
                if (_marker.color != c) _marker.color = c;
                var sc = new Vector3(1, v, 1);
                if (_marker.rectTransform.localScale != sc) _marker.rectTransform.localScale = sc;
                c = Color.Lerp(_t.TextDim, _t.Text, v);
                if (Label.color != c) Label.color = c;
            }
            var p = new Vector2(BaseX + (_primary ? 3f : 8f) * v, _ly);
            if (_labelRt.anchoredPosition != p) _labelRt.anchoredPosition = p;
        }
    }

    public sealed class HelmHomeScreen : IHelmScreen
    {
        public string Title => "Home";

        IHelmBackend _b; HelmTheme _t; IHelmNavigator _nav;
        HelmListRow[] _rows; int _focus;
        TextMeshProUGUI _cBoat, _cVenue, _cTime, _cWind;

        static readonly string[] Items = { "Set sail", "Race vs AI", "Boats", "Venues & maps", "Weather & conditions", "Settings", "Quit" };

        public void Build(RectTransform root, IHelmBackend backend, HelmTheme theme, IHelmNavigator nav)
        {
            _b = backend; _t = theme; _nav = nav;
            var t = theme;

            // eyebrow, title, tagline (64 px margin)
            var rule = HelmKit.Fill(root, "Eyebrow Rule", t.Accent); SiteKit.At(rule.rectTransform, 64, 181, 28, 2);
            var eye = HelmKit.Text(root, "Foil Lab  ·  Sailing simulator", HelmTextRole.Caption, t, t.Accent);
            SiteKit.At(eye.rectTransform, 104, 170, 520, 24);
            string title, tag;
            switch (t.Id)
            {
                case HelmThemeId.Broadcast: title = "RACE DAY."; tag = "Live telemetry. Real foils. Your line."; break;
                case HelmThemeId.ChartRoom: title = "Plot a course."; tag = "Boats, waters and weather, charted for the day."; break;
                default: title = "Fly the water."; tag = "Pick a boat, a venue and the weather. Then go."; break;
            }
            var ti = HelmKit.Text(root, title, HelmTextRole.Display, t);
            SiteKit.At(ti.rectTransform, 64, 204, 900, 100);
            var tg = HelmKit.Para(root, tag, t, 19);
            SiteKit.At(tg.rectTransform, 64, 312, 540, 60);

            // menu list
            _rows = new HelmListRow[Items.Length];
            Action<int> hover = SetFocus, click = Activate;
            float[] ys = { 392, 512, 568, 624, 680, 736, 820 };
            for (int i = 0; i < Items.Length; i++)
            {
                bool primary = i == 0;
                _rows[i] = HelmListRow.Make(root, t, "Item " + Items[i], 44, ys[i], 560, primary ? 96 : 56, Items[i], primary ? 40 : 30, primary, null, i, hover, click);
            }
            var sep = HelmKit.Fill(root, "Quit Rule", t.Line); SiteKit.At(sep.rectTransform, 64, 804, 520, 1);
            _rows[0].Focus = true;

            // setup card
            var card = HelmKit.Panel(root, "Setup Card", t, false, false, true);
            SiteKit.At(card.rectTransform, 1496, 768, 360, 212);
            var hdr = HelmKit.Text(card.transform, "Current setup", HelmTextRole.Caption, t, t.Accent);
            SiteKit.At(hdr.rectTransform, 24, 16, 300, 24);
            HelmKit.Rule(card.rectTransform, t, 48, 24, 24);
            _cBoat = CardRow(card.rectTransform, t, "Boat", 0);
            _cVenue = CardRow(card.rectTransform, t, "Venue", 1);
            _cTime = CardRow(card.rectTransform, t, "Time", 2);
            _cWind = CardRow(card.rectTransform, t, "Wind", 3);

            root.gameObject.AddComponent<Driver>().Owner = this;
        }

        static TextMeshProUGUI CardRow(RectTransform card, HelmTheme t, string label, int i)
        {
            float y = 60 + i * 34;
            var l = HelmKit.Text(card, label, HelmTextRole.Caption, t, t.TextFaint);
            SiteKit.At(l.rectTransform, 24, y, 90, 30);
            var v = HelmKit.Text(card, "", HelmTextRole.Body, t, t.Text, TextAlignmentOptions.MidlineRight);
            v.fontSize = 17; v.fontStyle = FontStyles.Bold; SiteKit.At(v.rectTransform, 110, y, 226, 30);
            return v;
        }

        public void OnShow()
        {
            var p = _b.Pick;
            _rows[0].Sub.text = HelmMenuText.BoatName(_b, p) + "  ·  " + HelmMenuText.VenueName(_b, p);
            _cBoat.text = HelmMenuText.BoatName(_b, p);
            _cVenue.text = HelmMenuText.VenueName(_b, p);
            _cTime.text = HelmMenuText.TimeName(p.Time);
            if (HelmMenuText.TryWindKt(p, out var kt)) new HelmNumber(_cWind, _t, 0, " kt").Set(kt);
            else _cWind.text = "Calm";
            SetFocus(0);
        }

        public void OnHide() { }

        internal void SetFocus(int i)
        {
            i = ((i % _rows.Length) + _rows.Length) % _rows.Length;
            if (i == _focus && _rows[i].Focus) return;
            _rows[_focus].Focus = false; _focus = i; _rows[i].Focus = true;
        }

        internal void Move(int d) { SetFocus(_focus + d); }

        internal void Activate(int i)
        {
            switch (i)
            {
                case 0: SailingSession.RaceOnLaunch = false; _nav.Launch(); break;
                case 1: SailingSession.RaceOnLaunch = true; _nav.Launch(); break;   // same boat and venue; the race setup opens on the water
                case 2: _nav.Go(HelmPage.Boats); break;
                case 3: _nav.Go(HelmPage.Venues); break;
                case 4: _nav.Go(HelmPage.Conditions); break;
                case 5: _nav.Go(HelmPage.Settings); break;
                default: _b.Quit(); break;
            }
        }

        internal void ActivateFocused() { Activate(_focus); }

        /// <summary>Keyboard / gamepad driver; lives on the screen root so it only runs while the page is active.</summary>
        sealed class Driver : MonoBehaviour
        {
            public HelmHomeScreen Owner; CanvasGroup _cg;
            void Awake() { _cg = GetComponent<CanvasGroup>(); }
            void Update()
            {
                if (_cg != null && !_cg.interactable) return;
                HelmInput.Poll();
                if (HelmInput.Up) Owner.Move(-1);
                else if (HelmInput.Down) Owner.Move(1);
                else if (HelmInput.Confirm) Owner.ActivateFocused();
            }
        }
    }
}
