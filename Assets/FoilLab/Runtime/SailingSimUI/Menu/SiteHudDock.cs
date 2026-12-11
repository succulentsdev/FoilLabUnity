// SiteHudDock.cs - the bottom-left dock of foil-lab's in-game UI (ui.js .fl-dock): the Menu button (menu.js fm-gear),
// the camera group (Follow / Foil / Helm / Orbit with the C keycap) and the telemetry strip (Speed, Ride with the
// in water / skimming / flying chip, Pitch / Roll, Lift / weight with its bar, Helm / Wind, the 10 s ride sparkline).
// The strip sits centred in the room left between the camera group and the panel, and drops above the dock when
// there is no room (style.css @media max-width 1100px).
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public sealed partial class SiteHud
    {
        static readonly (string id, string label)[] Cams = { ("follow", "Follow"), ("bow", "Foil"), ("fpv", "Helm"), ("orbit", "Orbit") };
        static readonly CultureInfo CI = CultureInfo.InvariantCulture;
        const float TeleH = 70f, LiftBarW = 96f, LiftBarMax = 150f;

        sealed class CamBtn { public string Id; public Image Box, Border; public RectTransform IconOff, IconOn; public TMP_Text Label; public bool Hover; }
        readonly List<CamBtn> _camBtns = new List<CamBtn>();
        RectTransform _menuBtn, _cams, _tele;
        float _menuW, _camsW, _teleW;

        TMP_Text _tSpeed, _tRide, _tChip, _tPR, _tLift, _tRake, _tHW, _tWindSub;
        Image _tChipBox, _tLiftFill; SparkGraphic _spark;
        SiteTelemetry _tel; float _sparkAt;

        void BuildDock()
        {
            // Menu: the gear in accent + "Menu" (opens the pause menu; Esc does the same)
            var mb = Btn(_root, "Menu", 12, Glass, SiteKit.Line, out _);
            _menuBtn = mb.rectTransform;
            var ml = SiteKit.Text(mb.transform, "Menu", 13.5f, SiteKit.Ink, true);
            float lw = TextW(ml, "Menu");
            _menuW = 36 + lw + 14;
            SiteKit.At(ml.rectTransform, 36, 0, lw + 4, 40);
            CentreAt(SiteIcons.Gear(mb.transform, 16, SiteKit.Accent), 21, 20);
            UIKit.Place(_menuBtn, Vector2.zero, Vector2.zero, new Vector2(Edge, Edge), new Vector2(_menuW, 40));
            var mh = mb.gameObject.AddComponent<SiteKit.Hover>(); mh.UseColours = true; mh.Box = mb; mh.Normal = Glass; mh.Hot = GlassHot;
            SiteKit.Clickable(mb.gameObject, () => { if (_host != null) _host.OpenMenu(); });

            // camera group (.fl-cams): 34 px buttons, 16 px icon + 12.5 px label, then the C keycap
            var cg = SiteKit.Box(_root, "Cameras", 14, Glass, SiteKit.Line, true);
            _cams = cg.rectTransform;
            float x = 4;
            foreach (var (id, label) in Cams)
            {
                var b = Btn(cg.transform, "Cam " + label, 10, UIKit.Clear, UIKit.Clear, out var border);
                var t = SiteKit.Text(b.transform, label, 12.5f, SiteKit.Ink2);
                float w = 32 + TextW(t, label) + 12;
                SiteKit.At(b.rectTransform, x, 4, w, 34);
                SiteKit.At(t.rectTransform, 32, 0, w - 32, 34);
                var off = SiteIcons.Camera(b.transform, id, 16, SiteKit.Ink2); CentreAt(off, 19, 17);
                var on = SiteIcons.Camera(b.transform, id, 16, SiteKit.Accent); CentreAt(on, 19, 17); on.gameObject.SetActive(false);
                var cb = new CamBtn { Id = id, Box = b, Border = border, IconOff = off, IconOn = on, Label = t };
                b.gameObject.AddComponent<HoverFlag>().Set = h => cb.Hover = h;
                string cid = id;
                SiteKit.Clickable(b.gameObject, () => { if (_host != null) _host.SetCamera(cid); });
                _camBtns.Add(cb);
                x += w + 2;
            }
            x += 4;
            var key = SiteKit.Box(cg.transform, "Key C", 5, new Color(1, 1, 1, 0.04f), SiteKit.Line2);
            SiteKit.At(key.rectTransform, x, 10, 22, 22);
            var under = UIKit.Img(key.transform, "Under", null, SiteKit.Line2); SiteKit.At(under.rectTransform, 3, 20, 16, 1);   // the 2 px bottom edge
            var kt = SiteKit.Text(key.transform, "C", 11, SiteKit.Muted, false, TextAlignmentOptions.Center); UIKit.Stretch(kt.rectTransform, 0, 0, 0, 1);
            x += 22 + 8;
            _camsW = x;
            UIKit.Place(_cams, Vector2.zero, Vector2.zero, new Vector2(Edge + _menuW + 12, Edge), new Vector2(_camsW, 42));

            // telemetry strip (.fl-telemetry): cells with a mono caps key, an 18 px value with a small muted unit
            var tb = SiteKit.Box(_root, "Telemetry", 14, Glass, SiteKit.Line, true);
            _tele = tb.rectTransform;
            float cx = 0;
            RectTransform Cell(string name, float w)
            {
                var c = UIKit.Rect(name, tb.transform); SiteKit.At(c, cx, 0, w, TeleH);
                if (cx > 0) { var sep = UIKit.Img(tb.transform, "Sep", null, SiteKit.Line); SiteKit.At(sep.rectTransform, cx, 12, 1, TeleH - 24); }
                var k = SiteKit.Caps(c, name, 10, SiteKit.Muted, 0.1f); SiteKit.At(k.rectTransform, 14, 8, w - 24, 14);
                cx += w;
                return c;
            }
            TMP_Text Val(RectTransform c, float w) { var t = SiteKit.Text(c, "0", 18, SiteKit.Ink); t.richText = true; SiteKit.At(t.rectTransform, 14, 22, w - 18, 26); return t; }
            TMP_Text Sub(RectTransform c, float w, float y) { var t = SiteKit.Text(c, "", 10.5f, SiteKit.Muted); SiteKit.At(t.rectTransform, 14, y, w - 18, 14); return t; }

            var cell = Cell("Speed", 92); _tSpeed = Val(cell, 92);
            cell = Cell("Ride", 136); _tRide = Val(cell, 136);
            _tChipBox = SiteKit.Box(cell, "Chip", 7, SiteKit.A(Wet, 0.16f), UIKit.Clear);
            SiteKit.At(_tChipBox.rectTransform, 136 - 14 - 64, 7, 64, 16);
            _tChip = SiteKit.Text(_tChipBox.transform, "in water", 9.5f, Wet, false, TextAlignmentOptions.Center); UIKit.Stretch(_tChip.rectTransform);
            cell = Cell("Pitch / Roll", 132); _tPR = Val(cell, 132);
            cell = Cell("Lift / weight", 134); _tLift = Val(cell, 134);
            var track = UIKit.Img(cell, "Bar", UIKit.RoundRect(1), Track, true); SiteKit.At(track.rectTransform, 14, 48, LiftBarW, 3);
            _tLiftFill = UIKit.Img(cell, "Fill", UIKit.RoundRect(1), SiteKit.Accent, true); SiteKit.At(_tLiftFill.rectTransform, 14, 48, 0, 3);
            var tick = UIKit.Img(cell, "100%", null, SiteKit.Ink); SiteKit.At(tick.rectTransform, 14 + LiftBarW * 100f / LiftBarMax, 45, 1, 9);
            _tRake = Sub(cell, 134, 53);
            cell = Cell("Helm / Wind", 132); _tHW = Val(cell, 132); _tWindSub = Sub(cell, 132, 49);
            cell = Cell("Ride · 10 s", 124);
            var sp = UIKit.Rect("Spark", cell); SiteKit.At(sp, 14, 28, 96, 30);
            _spark = sp.gameObject.AddComponent<SparkGraphic>(); _spark.raycastTarget = false;
            _teleW = cx;
            LayoutDock();
        }

        void UpdateDock(bool slow)
        {
            // camera buttons: pressed = accent-soft fill, inset accent line, accent icon
            string cam = _host.Camera;
            foreach (var b in _camBtns)
            {
                bool on = b.Id == cam;
                b.Box.color = on ? SiteKit.AccentSoft : b.Hover ? SiteKit.A(SiteKit.Ink, 0.06f) : UIKit.Clear;
                b.Border.color = on ? SiteKit.AccentLine : UIKit.Clear;
                b.Label.color = on || b.Hover ? SiteKit.Ink : SiteKit.Ink2;
                if (b.IconOn.gameObject.activeSelf != on) { b.IconOn.gameObject.SetActive(on); b.IconOff.gameObject.SetActive(!on); }
            }
            if (slow) RefreshTelemetry();
            if (Time.time >= _sparkAt) { _sparkAt = Time.time + 0.066f; _spark.Now = Time.time; _spark.SetVerticesDirty(); }   // ~15 Hz redraw
            LayoutDock();
        }

        void LayoutDock()
        {
            float W = _root.rect.width;
            float left = Edge + _menuW + 12 + _camsW + 12;
            float right = W - Edge - (_panelOpen ? PanelW + Edge : 0);
            var pos = right - left >= _teleW
                ? new Vector2(left + Mathf.Floor((right - left - _teleW) / 2), Edge)
                : new Vector2(Edge, Edge + 42 + 10);   // no room: the strip sits above the dock
            if (_tele.anchoredPosition != pos || _tele.sizeDelta.x != _teleW)
                UIKit.Place(_tele, Vector2.zero, Vector2.zero, pos, new Vector2(_teleW, TeleH));
        }

        static string Big(string v, string unit, bool space = true) => $"{v}<size=11><color=#8A929B>{(space ? " " : "")}{unit}</color></size>";

        void RefreshTelemetry()
        {
            if (!_host.ReadTelemetry(ref _tel)) return;
            var t = _tel;
            _tSpeed.text = Big(Mathf.Max(0, t.SpeedKt).ToString("0.0", CI), "kt");
            int r = Mathf.FloorToInt(t.RideCm + 0.5f);   // JS Math.round
            _tRide.text = Big(r < 0 ? "−" + (-r).ToString(CI) : r.ToString(CI), "cm");
            // out.flight: < 0.05 in water, up to 0.99 skimming, above that flying
            string chip = t.Flight < 0.05f ? "in water" : t.Flight > 0.99f ? "flying" : "skimming";
            Color cc = chip == "flying" ? SiteKit.Accent : chip == "skimming" ? Warn : Wet;
            if (_tChip.text != chip) { _tChip.text = chip; _tChip.color = cc; _tChipBox.color = SiteKit.A(cc, 0.16f); }
            _tPR.text = Big(Signed(t.PitchDeg, 1), "°", false) + "<color=#8A929B> / </color>" + Big(Signed(t.RollDeg, 1), "°", false);
            float lp = Mathf.Max(0, t.LiftPct);
            _tLift.text = Big(Mathf.FloorToInt(lp + 0.5f).ToString(CI), "%", false) + (t.Vent ? " <size=10><color=#FF6B5B>VENT</color></size>" : "");
            _tLiftFill.rectTransform.sizeDelta = new Vector2(Mathf.Clamp01(lp / LiftBarMax) * LiftBarW, 3);
            _tLiftFill.color = t.Vent ? Bad : lp > 100 ? SiteKit.Ok : SiteKit.Accent;
            _tRake.text = "rake " + Minus(t.RakeDeg.ToString("0.0", CI)) + "°" + (t.AutoRake ? " · auto" : "");
            _tHW.text = Big(Signed(t.RudderDeg, 0), "°", false) + "<color=#8A929B> / </color>" + Big(t.WindKt.ToString("0.0", CI), "kt");
            string pf = t.Puff > 0.35f ? "puff" : t.Puff < -0.25f ? "lull" : "";
            string sh = Mathf.Abs(t.ShiftDeg) >= 1 ? "shift " + Signed(t.ShiftDeg, 0) + "°" : "";
            _tWindSub.text = pf.Length > 0 && sh.Length > 0 ? pf + " · " + sh : pf + sh;

            _spark.Samples.Add(new Vector2(Time.time, t.RideCm));
            float cut = Time.time - _spark.Window;
            int drop = 0; while (drop < _spark.Samples.Count && _spark.Samples[drop].x < cut) drop++;
            if (drop > 0) _spark.Samples.RemoveRange(0, drop);
        }
    }
}
