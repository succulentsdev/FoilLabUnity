// SiteHudDock.cs - the bottom of the in-game HUD, restyled on HelmTheme tokens: the Menu button and the camera group
// (Follow / Foil / Helm / Orbit with the C keycap; the camera group is part of the ` "dev" set) bottom-left, and the
// telemetry plate: a big tabular SPEED hero cell, then RIDE (with the in water / skimming / flying chip), PITCH / ROLL,
// LIFT / WEIGHT (with its bar), HELM / WIND and the 10 s ride sparkline.
// Performance: the plate and its captions are static chrome on the root canvas; the numbers live on a nested canvas and the
// sparkline on another, so a changing value never re-batches the chrome. Every number goes through HelmNumber (TMP SetText with
// numeric args, quantised dirty check), state words are cached string constants, colours are written only on change.
using System.Collections.Generic;
using SailingSim.UI.Helm;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public sealed partial class SiteHud
    {
        static readonly (string id, string label)[] Cams = { ("follow", "Follow"), ("bow", "Foil"), ("fpv", "Helm"), ("orbit", "Orbit") };
        const float CompassW = 248f;   // WindCompass.Size
        const float TeleH = 96f, LiftBarW = 118f, LiftBarMax = 150f, TillBarW = 200f, TillBarN = 120f;

        sealed class CamBtn { public string Id; public Image Box, Border; public RectTransform IconOff, IconOn; public TMP_Text Label; public bool Hover; public int State = -1; }
        readonly List<CamBtn> _camBtns = new List<CamBtn>();
        RectTransform _menuBtn, _cams, _tele, _hint;
        float _menuW, _hideW, _camsW, _teleW;

        // live numbers
        HelmNumber _nSpeed, _nRide, _nPitch, _nRoll, _nLift, _nRake, _nRud, _nWind, _nShift;
        TMP_Text _tSpeedTxt, _tChip, _tVent, _tAuto, _tPuff, _tShift;
        Image _tTillTrack, _tTillFill, _tTillTick; int _tillPx = int.MinValue; float _tillCx; bool _tillOn;   // tiller load bar (centre = no load, + one side to the other)
        Image _tChipBox, _tLiftFill; RectTransform _liftFillRt;
        SparkGraphic _spark; Canvas _sparkCanvas;
        SiteTelemetry _tel; float _sparkClock = -1f;
        int _chipState = -1, _liftPx = -1, _puffState = -2; int _liftCol = -1; bool _ventOn, _autoOn, _shiftOn; float _lastShift = float.NaN;
        float _lw = -1; bool _lpn, _ldev; int _dockKey = -1;

        void BuildDock()
        {
            var th = _th;
            // Menu: the gear in accent + "Menu" (opens the pause menu; Esc does the same)
            var mb = HelmKit.Panel(_root, "Menu", th, true, true);
            _menuBtn = mb.rectTransform;
            var ml = HelmKit.Text(mb.transform, th.CapsLabels ? "MENU" : "Menu", HelmTextRole.Label, th, th.Text);
            ml.fontSize = 13; ml.fontStyle = FontStyles.Bold;
            float lw = TextW(ml, ml.text);
            _menuW = 36 + lw + 16;
            SiteKit.At(ml.rectTransform, 36, 0, lw + 4, 40);
            CentreAt(SiteIcons.Gear(mb.transform, 16, th.Accent), 21, 20);
            UIKit.Place(_menuBtn, Vector2.zero, Vector2.zero, new Vector2(Edge, Edge), new Vector2(_menuW, 40));
            var mh = mb.gameObject.AddComponent<SiteKit.Hover>(); mh.UseColours = true; mh.Box = mb; mh.Normal = th.Panel; mh.Hot = th.PanelHi;
            SiteKit.Clickable(mb.gameObject, () => { if (_host != null) _host.OpenMenu(); });

            // Hide UI: clears every overlay for clean recording; H shows it again
            var hb = HelmKit.Panel(_root, "HideUi", th, true, true);
            var hl = HelmKit.Text(hb.transform, th.CapsLabels ? "HIDE UI (H)" : "Hide UI (H)", HelmTextRole.Label, th, th.Text);
            hl.fontSize = 13; hl.fontStyle = FontStyles.Bold;
            float hw = TextW(hl, hl.text);
            _hideW = hw + 24;
            SiteKit.At(hl.rectTransform, 12, 0, hw + 4, 40);
            UIKit.Place(hb.rectTransform, Vector2.zero, Vector2.zero, new Vector2(Edge + _menuW + 12, Edge), new Vector2(_hideW, 40));
            var hh = hb.gameObject.AddComponent<SiteKit.Hover>(); hh.UseColours = true; hh.Box = hb; hh.Normal = th.Panel; hh.Hot = th.PanelHi;
            SiteKit.Clickable(hb.gameObject, HideAll);

            // "`  Controls": a quiet reminder above the menu button
            var hint = HelmKit.Text(_root, th.CapsLabels ? "`  CONTROLS" : "`  Controls", HelmTextRole.Caption, th, HelmTheme.A(th.Text, 0.42f), TextAlignmentOptions.MidlineLeft, "Hint");
            hint.fontSize = 11; _hint = hint.rectTransform;
            UIKit.Place(_hint, Vector2.zero, Vector2.zero, new Vector2(Edge + 4, Edge + 40 + 6), new Vector2(180, 16));

            // camera group: 34 px buttons, 16 px icon + label, then the C keycap
            var cg = HelmKit.Panel(_root, "Cameras", th, false, true);
            _cams = cg.rectTransform;
            float x = 4;
            foreach (var (id, label) in Cams)
            {
                var b = Btn(cg.transform, "Cam " + label, Mathf.Max(2, th.RadiusSmall), UIKit.Clear, UIKit.Clear, out var border);
                var t = HelmKit.Text(b.transform, label, HelmTextRole.Body, th, th.TextDim); t.fontSize = 13;
                float w = 32 + TextW(t, label) + 12;
                SiteKit.At(b.rectTransform, x, 4, w, 34);
                SiteKit.At(t.rectTransform, 32, 0, w - 32, 34);
                var off = SiteIcons.Camera(b.transform, id, 16, th.TextDim); CentreAt(off, 19, 17);
                var on = SiteIcons.Camera(b.transform, id, 16, th.Accent); CentreAt(on, 19, 17); on.gameObject.SetActive(false);
                var cb = new CamBtn { Id = id, Box = b, Border = border, IconOff = off, IconOn = on, Label = t };
                b.gameObject.AddComponent<HoverFlag>().Set = h => cb.Hover = h;
                string cid = id;
                SiteKit.Clickable(b.gameObject, () => { if (_host != null) _host.SetCamera(cid); });
                _camBtns.Add(cb);
                x += w + 2;
            }
            x += 4;
            var key = SiteKit.Box(cg.transform, "Key C", 5, HelmTheme.A(th.Text, 0.05f), th.Line);
            SiteKit.At(key.rectTransform, x, 10, 22, 22);
            var kt = HelmKit.Text(key.transform, "C", HelmTextRole.Caption, th, th.TextDim, TextAlignmentOptions.Center); kt.fontSize = 11; UIKit.Stretch(kt.rectTransform);
            x += 22 + 8;
            _camsW = x;
            UIKit.Place(_cams, Vector2.zero, Vector2.zero, new Vector2(Edge + _menuW + 12 + _hideW + 12, Edge), new Vector2(_camsW, 42));

            BuildTele();
        }

        // ------------------------------------------------------------------ the telemetry plate
        void BuildTele()
        {
            var th = _th;
            var plate = HelmKit.Panel(_root, "Telemetry", th, false, false, true);
            _tele = plate.rectTransform;
            var live = HelmKit.NestedCanvas(_tele, "Live").transform as RectTransform;           // numbers
            var sparkCv = HelmKit.NestedCanvas(_tele, "Spark");                                  // the sparkline mesh
            _sparkCanvas = sparkCv;

            float cx = th.AccentEdge ? 4 : 0;
            string dim = Hex(th.TextDim);

            // a cell: caption (Label role) on the plate, hairline before it; returns its x
            float Cell(string caption, float w)
            {
                if (cx > (th.AccentEdge ? 4 : 0)) { var sep = HelmKit.Fill(_tele, "Sep", th.Line); SiteKit.At(sep.rectTransform, cx, 14, 1, TeleH - 28); }
                var k = HelmKit.Text(_tele, caption, HelmTextRole.Label, th); k.fontSize = 11; k.characterSpacing = th.LabelTracking * 0.5f;
                SiteKit.At(k.rectTransform, cx + 16, 10, w - 24, 16);
                float at = cx; cx += w; return at;
            }
            // a tabular number: right-aligned in a fixed box, so the digits never move; the unit is a separate static label
            HelmNumber Num(float x, float y, float w, float size, int dec, string suffix, out TMP_Text txt, Color? col = null)
            {
                var t = HelmKit.Text(live, "0", HelmTextRole.Number, th, col ?? th.Text, TextAlignmentOptions.MidlineRight, "Num");
                t.fontSize = size; t.richText = true;
                SiteKit.At(t.rectTransform, x, y, w, size * 1.3f); txt = t;
                return new HelmNumber(t, th, dec, suffix);
            }
            TMP_Text Unit(Transform parent, float x, float y, string s, float size = 12)
            {
                var u = HelmKit.Text(parent, s, HelmTextRole.Label, th); u.fontSize = size;
                SiteKit.At(u.rectTransform, x, y, 40, size + 6); return u;
            }
            TMP_Text Tag(float x, float y, float w, string s, Color c, float size = 10.5f)
            {
                var u = HelmKit.Text(live, s, HelmTextRole.Label, th, c); u.fontSize = size; u.fontStyle = FontStyles.Bold;
                SiteKit.At(u.rectTransform, x, y, w, size + 6); return u;
            }

            // SPEED: the hero
            float c0 = Cell("Speed", 250);
            _nSpeed = Num(c0 + 12, 20, 180, 68, 1, null, out _tSpeedTxt);
            if (th.Id == HelmThemeId.Broadcast)
            {
                // broadcast hero number: italic like the title type, unit in the signal colour, a short accent tab over the cell
                _tSpeedTxt.fontStyle = FontStyles.Bold | FontStyles.Italic;
                var u = Unit(_tele, c0 + 196, 56, "KTS", 14); u.color = th.Accent;
                var tab = HelmKit.Fill(_tele, "Tab", th.Accent); SiteKit.At(tab.rectTransform, c0 + 16, 0, 40, 3);
            }
            else Unit(_tele, c0 + 198, 56, "kt", 15);

            // RIDE (cm) + state chip
            float c1 = Cell("Ride", 150);
            _nRide = Num(c1 + 10, 32, 82, 30, 0, null, out _);
            Unit(_tele, c1 + 96, 48, "cm");
            _tChipBox = HelmKit.Panel(live, "Chip", th, true, false);
            SiteKit.At(_tChipBox.rectTransform, c1 + 16, 72, 84, 17);
            _tChip = HelmKit.Text(_tChipBox.transform, "In water", HelmTextRole.Caption, th, th.TextDim, TextAlignmentOptions.Center, "Chip"); _tChip.fontSize = 10; _tChip.fontStyle = FontStyles.Bold; UIKit.Stretch(_tChip.rectTransform);

            // PITCH / ROLL
            float c2 = Cell("Pitch / Roll", 214);
            _nPitch = Num(c2 + 8, 36, 92, 26, 1, "°", out _);
            var sl = HelmKit.Text(_tele, "/", HelmTextRole.Number, th, th.TextFaint, TextAlignmentOptions.Center); sl.fontSize = 24; SiteKit.At(sl.rectTransform, c2 + 100, 36, 14, 34);
            _nRoll = Num(c2 + 114, 36, 92, 26, 1, "°", out _);

            // LIFT / WEIGHT + bar + rake
            float c3 = Cell("Lift / weight", 158);
            _nLift = Num(c3 + 10, 30, 74, 30, 0, "<size=60%>%</size>", out _);
            _tVent = Tag(c3 + 92, 42, 50, "VENT", th.Danger); _tVent.gameObject.SetActive(false);
            var track = HelmKit.Fill(_tele, "Bar", HelmTheme.A(th.Text, 0.14f)); SiteKit.At(track.rectTransform, c3 + 16, 70, LiftBarW, 4);
            _tLiftFill = HelmKit.Fill(live, "Fill", th.Accent); _liftFillRt = _tLiftFill.rectTransform; SiteKit.At(_liftFillRt, c3 + 16, 70, 0, 4);
            var tick = HelmKit.Fill(_tele, "100%", th.Text); SiteKit.At(tick.rectTransform, c3 + 16 + LiftBarW * 100f / LiftBarMax, 66, 1, 12);
            var rk = HelmKit.Text(_tele, "RAKE", HelmTextRole.Caption, th); rk.fontSize = 10; SiteKit.At(rk.rectTransform, c3 + 16, 77, 36, 14);
            _nRake = Num(c3 + 44, 76, 56, 11, 1, "°", out var rkTxt, th.TextDim); rkTxt.fontStyle = FontStyles.Normal;
            _tAuto = Tag(c3 + 106, 76, 40, "AUTO", th.Accent, 9.5f); _tAuto.gameObject.SetActive(false);

            // HELM / WIND
            float c4 = Cell("Helm / Wind", 232);
            _nRud = Num(c4 + 8, 36, 92, 26, 0, "°", out _);
            var sl2 = HelmKit.Text(_tele, "/", HelmTextRole.Number, th, th.TextFaint, TextAlignmentOptions.Center); sl2.fontSize = 24; SiteKit.At(sl2.rectTransform, c4 + 100, 36, 14, 34);
            _nWind = Num(c4 + 114, 36, 112, 26, 1, "<size=55%><color=" + dim + "> kt</color></size>", out _);
            _tPuff = Tag(c4 + 16, 74, 44, "PUFF", th.Good); _tPuff.gameObject.SetActive(false);
            _tShift = HelmKit.Text(live, "", HelmTextRole.Label, th); _tShift.fontSize = 10.5f; _tShift.richText = true;
            SiteKit.At(_tShift.rectTransform, c4 + 62, 74, 120, 16); _tShift.gameObject.SetActive(false);
            // tiller load: a centre-zero bar under the helm number, full scale TillBarN (the helmsman's push is the opposite of the water's)
            _tillCx = c4 + 16 + TillBarW / 2;
            _tTillTrack = HelmKit.Fill(_tele, "TillTrack", HelmTheme.A(th.Text, 0.14f)); SiteKit.At(_tTillTrack.rectTransform, c4 + 16, 90, TillBarW, 3);
            _tTillFill = HelmKit.Fill(live, "TillFill", th.Accent); SiteKit.At(_tTillFill.rectTransform, c4 + 16 + TillBarW / 2, 90, 0, 3);
            _tTillTick = HelmKit.Fill(_tele, "TillTick", th.Text); SiteKit.At(_tTillTick.rectTransform, c4 + 16 + TillBarW / 2, 87, 1, 9);
            _tTillTrack.gameObject.SetActive(false); _tTillFill.gameObject.SetActive(false); _tTillTick.gameObject.SetActive(false);

            // 10 s ride sparkline, on its own canvas
            float c5 = Cell("Ride · 10 s", 124);
            var sp = UIKit.Rect("Spark", sparkCv.transform); SiteKit.At(sp, c5 + 16, 32, 96, 52);
            _spark = sp.gameObject.AddComponent<SparkGraphic>(); _spark.raycastTarget = false;
            _spark.LineCol = th.Accent; _spark.DotCol = th.Text; _spark.CalmCol = HelmTheme.A(th.TextDim, 0.45f);
            _teleW = cx;
            UIKit.Place(_tele, Vector2.zero, Vector2.zero, new Vector2(Edge, Edge), new Vector2(_teleW, TeleH));
            _dockKey = -1;
        }

        void UpdateDock(bool slow)
        {
            // camera buttons (only while the dev group shows): state changes write colours; at rest nothing is touched
            if (_dev)
            {
                string cam = _host.Camera;
                foreach (var b in _camBtns)
                {
                    int st = b.Id == cam ? 2 : b.Hover ? 1 : 0;
                    if (st == b.State) continue;
                    b.State = st; bool on = st == 2;
                    SetCol(b.Box, on ? _th.AccentSoft : st == 1 ? HelmTheme.A(_th.Text, 0.07f) : UIKit.Clear);
                    SetCol(b.Border, on ? _th.LineHi : UIKit.Clear);
                    SetCol(b.Label, on || st == 1 ? _th.Text : _th.TextDim);
                    if (b.IconOn.gameObject.activeSelf != on) { b.IconOn.gameObject.SetActive(on); b.IconOff.gameObject.SetActive(!on); }
                }
            }
            if (slow) RefreshTelemetry();
            LayoutDock();
        }

        void LayoutDock()
        {
            float W = _root.rect.width; bool pn = _dev && _panelOpen;
            if (W == _lw && pn == _lpn && _dev == _ldev && _dockKey == 0) return;
            _lw = W; _lpn = pn; _ldev = _dev; _dockKey = 0;
            float left = Edge + _menuW + 12 + _hideW + 12 + (_dev ? _camsW + 12 : 0);
            float right = W - Edge - (pn ? PanelW + Edge : CompassW + 12);   // the wind compass owns the bottom-right corner
            bool fits = right - left >= _teleW;
            Vector2 pos = fits ? new Vector2(Mathf.Clamp(Mathf.Floor((W - _teleW) / 2), left, right - _teleW), Edge)
                               : new Vector2(Edge, Edge + 42 + 10);   // no room: the plate sits above the dock
            UIKit.Place(_tele, Vector2.zero, Vector2.zero, pos, new Vector2(_teleW, TeleH));
            _hint.gameObject.SetActive(!_dev && fits);
        }

        void RefreshTelemetry()
        {
            if (!_host.ReadTelemetry(ref _tel)) return;
            var t = _tel;
            _nSpeed.Set(Mathf.Max(0, t.SpeedKt));
            _nRide.Set(Mathf.Floor(t.RideCm + 0.5f));   // JS Math.round
            _nPitch.Set(t.PitchDeg);
            _nRoll.Set(t.RollDeg);
            float lp = Mathf.Max(0, t.LiftPct);
            _nLift.Set(Mathf.Floor(lp + 0.5f));
            if (t.Vent != _ventOn) { _ventOn = t.Vent; _tVent.gameObject.SetActive(_ventOn); }
            int px = Mathf.RoundToInt(Mathf.Clamp01(lp / LiftBarMax) * LiftBarW);
            if (px != _liftPx) { _liftPx = px; _liftFillRt.sizeDelta = new Vector2(px, 4); }
            int lc = t.Vent ? 2 : lp > 100 ? 1 : 0;
            if (lc != _liftCol) { _liftCol = lc; _tLiftFill.color = lc == 2 ? _th.Danger : lc == 1 ? _th.Good : _th.Accent; }
            _nRake.Set(t.RakeDeg);
            bool auto = t.AutoRake; if (auto != _autoOn) { _autoOn = auto; _tAuto.gameObject.SetActive(auto); }
            _nRud.Set(t.RudderDeg);
            if (t.HasTiller != _tillOn) { _tillOn = t.HasTiller; _tTillTrack.gameObject.SetActive(_tillOn); _tTillFill.gameObject.SetActive(_tillOn); _tTillTick.gameObject.SetActive(_tillOn); _tillPx = int.MinValue; }
            if (_tillOn)
            {
                int tp = Mathf.RoundToInt(Mathf.Clamp(t.TillerN / TillBarN, -1, 1) * TillBarW / 2);
                if (tp != _tillPx)
                {
                    _tillPx = tp;
                    var rt = _tTillFill.rectTransform; SiteKit.At(rt, _tillCx + Mathf.Min(0, tp), 90, Mathf.Abs(tp), 3);
                    float f = Mathf.Clamp01(Mathf.Abs(t.TillerN) / TillBarN); _tTillFill.color = f > 0.65f ? _th.Danger : f > 0.35f ? _th.Good : _th.Accent;
                }
            }
            _nWind.Set(t.WindKt);

            // ride state (out.flight: < 0.05 in water, up to 0.99 skimming, above that flying): colours change on a state change only
            int cs = t.Flight < 0.05f ? 0 : t.Flight > 0.99f ? 2 : 1;
            if (cs != _chipState)
            {
                _chipState = cs;
                Color c = cs == 2 ? _th.Good : cs == 1 ? _th.Warn : _th.TextDim;
                _tChip.SetText(_th.CapsLabels ? (cs == 2 ? "FLYING" : cs == 1 ? "SKIMMING" : "IN WATER") : (cs == 2 ? "Flying" : cs == 1 ? "Skimming" : "In water"));
                _tChip.color = c; _tChipBox.color = HelmTheme.A(c, 0.16f);
                _tSpeedTxt.color = cs == 2 ? _th.Accent : _th.Text;
            }
            int ps = t.Puff > 0.35f ? 1 : t.Puff < -0.25f ? -1 : 0;
            if (ps != _puffState)
            {
                _puffState = ps; _tPuff.gameObject.SetActive(ps != 0);
                if (ps != 0) { _tPuff.SetText(ps > 0 ? "PUFF" : "LULL"); _tPuff.color = ps > 0 ? _th.Good : _th.Warn; }
            }
            bool sh = Mathf.Abs(t.ShiftDeg) >= 1;
            if (sh != _shiftOn) { _shiftOn = sh; _tShift.gameObject.SetActive(sh); _lastShift = float.NaN; }
            if (sh)
            {
                float q = Mathf.Round(t.ShiftDeg);
                if (q != _lastShift) { _lastShift = q; _tShift.SetText("SHIFT {0}°", q); }
            }

            // sparkline: sample at the 10 Hz tick, redraw its own canvas only when it will be seen
            if (Time.time == _sparkClock) return;   // sim time stopped (pause): nothing new to draw
            _sparkClock = Time.time;
            _spark.Samples.Add(new Vector2(_sparkClock, t.RideCm));
            float cut = _sparkClock - _spark.Window;
            int drop = 0; while (drop < _spark.Samples.Count && _spark.Samples[drop].x < cut) drop++;
            if (drop > 0) _spark.Samples.RemoveRange(0, drop);
            _spark.Now = _sparkClock; _spark.SetVerticesDirty();
        }
    }
}
