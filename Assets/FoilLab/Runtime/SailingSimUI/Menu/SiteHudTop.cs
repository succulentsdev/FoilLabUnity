// SiteHudTop.cs - the rest of foil-lab's in-game UI: the foil switcher at the top centre (ui.js .fl-switcher: the
// four foils with their icon, name and one-line sub, then the selected foil's blurb; Hobie only), the takeoff
// demo's stage card on the left (.fl-hud: "1 / 4" chip, title, text) and the toast line above the dock (.fl-toast:
// 3.6 s, red edge for ventilation / breach / capsize messages).
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public sealed partial class SiteHud
    {
        static readonly string[] FoilIds = { "J", "Z", "T", "N" };
        static readonly string[] FoilSub = { "Hook, rises inboard", "Canted knee", "Fully submerged", "Stock, no foils" };   // ui.js FOIL_SUB
        static readonly Regex BadToast = new Regex("ventilat|breach|capsiz", RegexOptions.IgnoreCase);
        const float ToastSeconds = 3.6f, CardW = 340f, SwitchTop = 88f;

        sealed class FoilBtn { public Image Box, Border; public RectTransform IconOff, IconOn; public bool Hover; public int State = -1; }
        RectTransform _switcher; TMP_Text _blurb; readonly FoilBtn[] _foilBtns = new FoilBtn[4]; int _blurbFor = -1;
        RectTransform _card; CanvasGroup _cardGroup; TMP_Text _cardChip, _cardTitle, _cardText; Image _cardChipBox, _cardBar; float _cardHideAt = -1; bool _cardOn;
        RectTransform _toast; CanvasGroup _toastGroup; TMP_Text _toastText; Image _toastBar; float _toastUntil;

        void BuildTop()
        {
            // the foil switcher: 150 px+ buttons, a 46 x 38 icon, the name (15) over its sub (mono 10.5)
            var sw = SiteKit.Box(_cvTop, "Foils", 18, Glass, SiteKit.Line, true);
            _switcher = sw.rectTransform;
            float x = 4;
            for (int i = 0; i < 4; i++)
            {
                var b = Btn(sw.transform, "Foil " + FoilIds[i], 14, UIKit.Clear, UIKit.Clear, out var border);
                string nm = _host != null ? _host.FoilName(i) : null;
                var name = SiteKit.Text(b.transform, string.IsNullOrEmpty(nm) ? FoilIds[i] + " foil" : nm, 15, SiteKit.Ink, true);
                var sub = SiteKit.Text(b.transform, FoilSub[i], 10.5f, SiteKit.Muted);
                float tw = Mathf.Max(TextW(name, name.text), TextW(sub, sub.text));
                float w = Mathf.Max(150, 10 + 46 + 10 + tw + 14);
                SiteKit.At(b.rectTransform, x, 4, w, 54);
                SiteKit.At(name.rectTransform, 66, 9, tw + 4, 20);
                SiteKit.At(sub.rectTransform, 66, 30, tw + 4, 14);
                var off = SiteIcons.Foil(b.transform, FoilIds[i], 46, SiteKit.Muted); CentreAt(off, 10 + 23, 27);
                var on = SiteIcons.Foil(b.transform, FoilIds[i], 46, SiteKit.Accent); CentreAt(on, 10 + 23, 27); on.gameObject.SetActive(false);
                var fb = new FoilBtn { Box = b, Border = border, IconOff = off, IconOn = on };
                b.gameObject.AddComponent<HoverFlag>().Set = h => fb.Hover = h;
                int k = i;
                SiteKit.Clickable(b.gameObject, () => { if (_host != null) _host.SetFoil(k); });
                _foilBtns[i] = fb;
                x += w + 2;
            }
            UIKit.Place(_switcher, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -SwitchTop), new Vector2(x + 2, 62));   // below the route banner
            _blurb = SiteKit.Text(_cvTop, "", 13, SiteKit.Ink2, false, TextAlignmentOptions.Top); _blurb.textWrappingMode = TextWrappingModes.Normal;
            UIKit.Place(_blurb.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -SwitchTop - 62 - 8), new Vector2(520, 40));
        }

        void BuildToast()
        {
            // the demo's stage card
            var card = SiteKit.Box(_cvNotes, "Stage", 12, Glass, SiteKit.Line);
            _card = card.rectTransform; _cardGroup = UIKit.Group(_card); _cardGroup.blocksRaycasts = false; _cardGroup.alpha = 0;
            _cardBar = UIKit.Img(_card, "Edge", UIKit.RoundRect(2), SiteKit.Accent, true);
            _cardChipBox = SiteKit.Box(_card, "Chip", 9, SiteKit.AccentSoft, SiteKit.AccentLine);
            _cardChip = SiteKit.Text(_cardChipBox.transform, "1 / 4", 11, SiteKit.Accent, false, TextAlignmentOptions.Center); UIKit.Stretch(_cardChip.rectTransform);
            _cardTitle = SiteKit.Text(_card, "", 20, SiteKit.Ink, true);
            _cardText = SiteKit.Text(_card, "", 14, SiteKit.Ink2, false, TextAlignmentOptions.TopLeft); _cardText.textWrappingMode = TextWrappingModes.Normal;
            _card.gameObject.SetActive(false);

            var tb = SiteKit.Box(_cvNotes, "Toast", 10, Solid, SiteKit.Line);
            _toast = tb.rectTransform; _toastGroup = UIKit.Group(_toast); _toastGroup.blocksRaycasts = false; _toastGroup.alpha = 0;
            _toastBar = UIKit.Img(_toast, "Edge", UIKit.RoundRect(2), SiteKit.Accent, true);
            _toastText = SiteKit.Text(_toast, "", 12.5f, SiteKit.Ink, false, TextAlignmentOptions.MidlineLeft); _toastText.textWrappingMode = TextWrappingModes.Normal;
            _toast.gameObject.SetActive(false);
        }

        void UpdateTop(bool slow)
        {
            bool foils = _host.HasFoilChoice;
            if (_switcher.gameObject.activeSelf != foils) { _switcher.gameObject.SetActive(foils); _blurb.gameObject.SetActive(foils); }
            if (foils)
            {
                int f = _host.Foil;
                for (int i = 0; i < 4; i++)
                {
                    var b = _foilBtns[i]; bool on = i == f;
                    int st = on ? 2 : b.Hover ? 1 : 0;
                    if (st == b.State) continue;
                    b.State = st;
                    SetCol(b.Box, on ? SiteKit.AccentSoft : st == 1 ? SiteKit.A(SiteKit.Ink, 0.05f) : UIKit.Clear);
                    SetCol(b.Border, on ? SiteKit.AccentLine : UIKit.Clear);
                    if (b.IconOn.gameObject.activeSelf != on) { b.IconOn.gameObject.SetActive(on); b.IconOff.gameObject.SetActive(!on); }
                }
                if (f != _blurbFor)
                {
                    _blurbFor = f;
                    string s = f >= 0 ? _host.FoilBlurb(f) ?? "" : "";
                    _blurb.text = s;
                    float h = s.Length > 0 ? Mathf.Ceil(_blurb.GetPreferredValues(s, 520, 0).y) : 0;
                    _blurb.rectTransform.sizeDelta = new Vector2(520, h);
                }
            }
        }

        // the stage card fades in and out; a delayed hide lets the last stage read
        void UpdateCard()
        {
            if (_cardHideAt > 0 && Time.unscaledTime >= _cardHideAt) { _cardHideAt = -1; _cardOn = false; }
            if (_card.gameObject.activeSelf || _cardOn)
            {
                if (!_card.gameObject.activeSelf) _card.gameObject.SetActive(true);
                float ca = Mathf.MoveTowards(_cardGroup.alpha, _cardOn ? 1 : 0, Time.unscaledDeltaTime / 0.25f);
                if (ca != _cardGroup.alpha) _cardGroup.alpha = ca;
                if (!_cardOn && _cardGroup.alpha <= 0) _card.gameObject.SetActive(false);
            }
        }

        /// <summary>The demo's stage card (demo.js onStage): "i / n", the title and the text.</summary>
        public void ShowStage(int index, int count, string title, string text)
        {
            _cardChip.text = (index + 1) + " / " + count;
            float cw = TextW(_cardChip, _cardChip.text) + 16;
            SiteKit.At(_cardChipBox.rectTransform, 19, 16, cw, 20);
            _cardTitle.text = title ?? "";
            SiteKit.At(_cardTitle.rectTransform, 19, 42, CardW - 38, 26);
            _cardText.text = text ?? "";
            float th = string.IsNullOrEmpty(text) ? 0 : Mathf.Ceil(_cardText.GetPreferredValues(text, CardW - 38, 0).y);
            SiteKit.At(_cardText.rectTransform, 19, 74, CardW - 38, th);
            float h = 74 + th + 18;
            UIKit.Place(_card, new Vector2(0, 1), new Vector2(0, 1), new Vector2(Edge, -128), new Vector2(CardW, h));
            SiteKit.At(_cardBar.rectTransform, 0, 0, 3, h);
            _cardOn = true; _cardHideAt = -1;
        }

        /// <summary>Hide the stage card, now or after a few seconds.</summary>
        public void HideStage(float delay = 0f)
        {
            if (delay > 0) _cardHideAt = Time.unscaledTime + delay;
            else { _cardOn = false; _cardHideAt = -1; }
        }

        /// <summary>ui.js toast: one line above the dock for 3.6 s, with a red edge for ventilation, breach and capsize news.</summary>
        public void Toast(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            _toastText.text = msg;
            float w = Mathf.Min(560, TextW(_toastText, msg)), h = Mathf.Max(18, Mathf.Ceil(_toastText.GetPreferredValues(msg, w, 0).y));
            SiteKit.At(_toastText.rectTransform, 17, 10, w + 2, h);
            UIKit.Place(_toast, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 132), new Vector2(w + 34, h + 20));
            SiteKit.At(_toastBar.rectTransform, 0, 0, 3, h + 20);
            _toastBar.color = BadToast.IsMatch(msg) ? Bad : SiteKit.Accent;
            _toast.gameObject.SetActive(true);
            _toastUntil = Time.unscaledTime + ToastSeconds;
        }

        void UpdateToast()
        {
            if (!_toast.gameObject.activeSelf) return;
            bool on = Time.unscaledTime < _toastUntil;
            float ta = Mathf.MoveTowards(_toastGroup.alpha, on ? 1 : 0, Time.unscaledDeltaTime / 0.2f);
            if (ta != _toastGroup.alpha) _toastGroup.alpha = ta;
            if (!on && _toastGroup.alpha <= 0) _toast.gameObject.SetActive(false);
        }
    }
}
