// RaceUi.cs - the Race vs AI screens in the game's own uGUI style (SiteKit colours), replacing AiRaceController's IMGUI:
//   setup   - a card with one segmented row per choice (format, difficulty, laps, pre-start), START RACE / CANCEL.
//             Mouse, or keyboard / pad: Up / Down pick the row, Left / Right the option, Enter / A start, Esc / B cancel.
//   HUD     - top centre: place, clock and lap on line one; next target, distance and gap on line two; an arrow turned to the
//             next mark relative to the bow; a flashing warning line (OCS, over early); the big countdown numbers; EXIT RACE.
//   results - finishing order, REMATCH / FREE SAIL.
// Knows nothing of the race itself: AiRaceController (FoilLab.Runtime) drives it through the methods below.
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SailingSim.UI
{
    public sealed class RaceUi : MonoBehaviour
    {
        static RaceUi _modalOwner; static int _closedFrame = -1;
        /// <summary>The setup card is up, or closed this frame: the pause menu leaves that Esc to it.</summary>
        public static bool Modal => (_modalOwner != null && _modalOwner._setup != null) || Time.frameCount == _closedFrame;
        bool SetupUp => _modalOwner == this && _setup != null;

        static readonly Color Card = new Color(10 / 255f, 14 / 255f, 20 / 255f, 0.92f), Glass = new Color(10 / 255f, 14 / 255f, 20 / 255f, 0.66f),
                              Seg = new Color(1f, 1f, 1f, 0.06f), Bad = UIKit.Hex("#FF6B5B");

        Canvas _canvas;
        // setup
        RectTransform _setup; string[][] _opts; int[] _sel; Image[][] _segs; TextMeshProUGUI[][] _segLabels; Image[] _rowMarks; int _row;
        Action<int[]> _onStart; Action _onCancel;
        // hud
        RectTransform _hud, _arrow; TextMeshProUGUI _l1, _l2, _warn, _big; float _bigUntil, _flashUntil; Action _onExit;
        // results
        RectTransform _results; TextMeshProUGUI[] _rows = new TextMeshProUGUI[0]; Action _onRematch, _onFreeSail;

        public static RaceUi Create(Transform parent)
        {
            var go = new GameObject("RaceUi"); if (parent != null) go.transform.SetParent(parent, false);
            var ui = go.AddComponent<RaceUi>(); ui.Build(); return ui;
        }

        void Build()
        {
            UIInput.EnsureEventSystem();
            _canvas = UIKit.MakeCanvas("Race Canvas", 110);
            _canvas.transform.SetParent(transform, false);
            BuildHud(); BuildResults();
            _hud.gameObject.SetActive(false); _results.gameObject.SetActive(false);
        }

        void OnDestroy() { if (_modalOwner == this) _modalOwner = null; if (_canvas != null) Destroy(_canvas.gameObject); }

        // ================================================================== setup
        public void ShowSetup(string title, string[] rowNames, string[][] options, int[] selected, Action<int[]> onStart, Action onCancel)
        {
            if (_setup != null) Destroy(_setup.gameObject);
            _opts = options; _sel = (int[])selected.Clone(); _onStart = onStart; _onCancel = onCancel; _row = 0;
            float w = 640, rowH = 78, h = 150 + rowNames.Length * rowH + 96;

            var scrim = UIKit.Img(_canvas.transform, "Setup", null, new Color(0.01f, 0.02f, 0.04f, 0.55f), false, true);
            _setup = scrim.rectTransform; UIKit.Stretch(_setup);
            var card = SiteKit.Box(_setup, "Card", 18, Card, SiteKit.Line, true).rectTransform;
            UIKit.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
            var eye = SiteKit.Caps(card, "Windward-leeward  ·  your class vs AI", 12, SiteKit.Accent, 0.14f, true); SiteKit.At(eye.rectTransform, 40, 30, w - 80, 18);
            var t = SiteKit.Text(card, title, 32, SiteKit.Ink, true); SiteKit.At(t.rectTransform, 40, 50, w - 80, 42);

            _segs = new Image[rowNames.Length][]; _segLabels = new TextMeshProUGUI[rowNames.Length][]; _rowMarks = new Image[rowNames.Length];
            for (int r = 0; r < rowNames.Length; r++)
            {
                float y = 116 + r * rowH;
                var mark = UIKit.Img(card, "Mark", null, SiteKit.Accent); SiteKit.At(mark.rectTransform, 24, y + 2, 3, 62); _rowMarks[r] = mark;
                var lbl = SiteKit.Caps(card, rowNames[r], 11, SiteKit.Muted, 0.12f, true); SiteKit.At(lbl.rectTransform, 40, y, 300, 18);
                int n = options[r].Length; float sw = (w - 80 - (n - 1) * 8) / n;
                _segs[r] = new Image[n]; _segLabels[r] = new TextMeshProUGUI[n];
                for (int i = 0; i < n; i++)
                {
                    int rr = r, ii = i;
                    var b = SiteKit.Box(card, "Seg", 8, Seg, SiteKit.Line, true); SiteKit.At(b.rectTransform, 40 + i * (sw + 8), y + 24, sw, 40);
                    var bl = SiteKit.Text(b.transform, options[r][i], 15, SiteKit.Ink, true, TextAlignmentOptions.Center); UIKit.Stretch(bl.rectTransform);
                    SiteKit.Clickable(b.gameObject, () => { _row = rr; _sel[rr] = ii; Paint(); });
                    _segs[r][i] = b; _segLabels[r][i] = bl;
                }
            }
            float by = h - 76;
            var start = UIKit.Button(card, "Start", "START RACE", BtnStyle.Primary, new Vector2(w - 80 - 168, 52), () => _onStart?.Invoke(_sel), 18);
            Corner((RectTransform)start.transform, 40, by, w - 80 - 168, 52);
            var cancel = UIKit.Button(card, "Cancel", "CANCEL", BtnStyle.Ghost, new Vector2(156, 52), () => _onCancel?.Invoke(), 16);
            Corner((RectTransform)cancel.transform, w - 40 - 156, by, 156, 52);
            var hint = SiteKit.Text(card, "↑ ↓ choose  ·  ← → change  ·  Enter start  ·  Esc cancel", 12, SiteKit.Muted, false, TextAlignmentOptions.Center);
            SiteKit.At(hint.rectTransform, 40, h - 22, w - 80, 16);
            _modalOwner = this;
            Paint();
        }

        public void HideSetup()
        {
            if (_setup != null) { Destroy(_setup.gameObject); _closedFrame = Time.frameCount; }
            _setup = null; if (_modalOwner == this) _modalOwner = null;
        }

        static void Corner(RectTransform rt, float x, float y, float w, float h) => SiteKit.At(rt, x, y, w, h);

        void Paint()
        {
            for (int r = 0; r < _segs.Length; r++)
            {
                _rowMarks[r].enabled = r == _row;
                for (int i = 0; i < _segs[r].Length; i++)
                {
                    bool on = _sel[r] == i;
                    _segs[r][i].color = on ? SiteKit.Accent : Seg;
                    SiteKit.SetBorder(_segs[r][i], on ? SiteKit.Accent : SiteKit.Line);
                    _segLabels[r][i].color = on ? SiteKit.OnAccent : SiteKit.Ink;
                }
            }
        }

        // ================================================================== HUD
        void BuildHud()
        {
            var box = SiteKit.Box(_canvas.transform, "RaceHud", 12, Glass, SiteKit.Line);
            _hud = box.rectTransform;
            UIKit.Place(_hud, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -16), new Vector2(620, 74));
            _arrow = UIKit.Rect("ArrowPivot", _hud);
            UIKit.Place(_arrow, new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(38, -37), new Vector2(48, 48));   // centred, so it turns in place
            var tri = UIKit.Img(_arrow, "Arrow", UIKit.Triangle(), SiteKit.Accent);
            UIKit.Place(tri.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(22, 30));
            _l1 = SiteKit.Text(_hud, "", 20, SiteKit.Ink, true); SiteKit.At(_l1.rectTransform, 74, 10, 420, 28);
            _l2 = SiteKit.Text(_hud, "", 14, SiteKit.Ink2); SiteKit.At(_l2.rectTransform, 74, 40, 420, 22);
            var exit = UIKit.Button(_hud, "Exit", "EXIT RACE", BtnStyle.Ghost, new Vector2(108, 36), () => _onExit?.Invoke(), 13);
            SiteKit.At((RectTransform)exit.transform, 620 - 108 - 14, 19, 108, 36);

            _warn = SiteKit.Text(_canvas.transform, "", 17, Bad, true, TextAlignmentOptions.Center, 0, "Warn");
            UIKit.Place(_warn.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -98), new Vector2(700, 26));
            _big = SiteKit.Text(_canvas.transform, "", 92, SiteKit.Ink, true, TextAlignmentOptions.Center, 0, "Big");
            UIKit.Place(_big.rectTransform, new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600, 120));
        }

        public void ShowHud(Action onExit) { _onExit = onExit; _hud.gameObject.SetActive(true); }
        public void HideHud() { _hud.gameObject.SetActive(false); _warn.text = ""; _big.text = ""; }

        /// <summary>bearingDeg: the next target relative to the bow, + to starboard; NaN hides the arrow.</summary>
        public void SetHud(string line1, string line2, float bearingDeg, string warning)
        {
            _l1.text = line1; _l2.text = line2;
            bool arrow = !float.IsNaN(bearingDeg);
            _arrow.gameObject.SetActive(arrow);
            if (arrow) _arrow.localEulerAngles = new Vector3(0, 0, -bearingDeg);
            if (_warn.text != warning) { _warn.text = warning; _flashUntil = Time.unscaledTime + 3f; }
        }

        public void ShowBig(string text, float seconds) { _big.text = text; _bigUntil = Time.unscaledTime + seconds; }

        // ================================================================== results
        void BuildResults()
        {
            var scrim = UIKit.Img(_canvas.transform, "Results", null, new Color(0.01f, 0.02f, 0.04f, 0.35f), false, true);
            _results = scrim.rectTransform; UIKit.Stretch(_results);
        }

        /// <summary>footer: one muted line under the table (the player's record at these settings), or null.</summary>
        public void ShowResults(string headline, string[] rows, Action onRematch, Action onFreeSail, string footer = null)
        {
            _onRematch = onRematch; _onFreeSail = onFreeSail;
            for (int i = _results.childCount - 1; i >= 0; i--) Destroy(_results.GetChild(i).gameObject);
            float fh = string.IsNullOrEmpty(footer) ? 0 : 34;
            float w = 560, h = 150 + rows.Length * 40 + fh + 86;
            var card = SiteKit.Box(_results, "Card", 18, Card, SiteKit.Line, true).rectTransform;
            UIKit.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
            var eye = SiteKit.Caps(card, "Results", 12, SiteKit.Accent, 0.14f, true); SiteKit.At(eye.rectTransform, 40, 30, w - 80, 18);
            var t = SiteKit.Text(card, headline, 32, SiteKit.Ink, true); SiteKit.At(t.rectTransform, 40, 50, w - 80, 42);
            _rows = new TextMeshProUGUI[rows.Length];
            for (int i = 0; i < rows.Length; i++)
            {
                float y = 116 + i * 40;
                bool you = rows[i].Contains("You");
                if (you) { var hl = SiteKit.Box(card, "You", 8, SiteKit.AccentSoft, UIKit.Clear); SiteKit.At(hl.rectTransform, 28, y, w - 56, 36); }
                _rows[i] = SiteKit.Text(card, rows[i], 17, you ? SiteKit.Ink : SiteKit.Ink2, you); SiteKit.At(_rows[i].rectTransform, 40, y, w - 80, 36);
            }
            if (fh > 0) { var f = SiteKit.Text(card, footer, 15, SiteKit.Muted); SiteKit.At(f.rectTransform, 40, 120 + rows.Length * 40, w - 80, 28); }
            float by = h - 76, bw = (w - 80 - 12) / 2;
            var re = UIKit.Button(card, "Rematch", "REMATCH", BtnStyle.Primary, new Vector2(bw, 52), () => _onRematch?.Invoke(), 18);
            SiteKit.At((RectTransform)re.transform, 40, by, bw, 52);
            var fs = UIKit.Button(card, "FreeSail", "FREE SAIL", BtnStyle.Secondary, new Vector2(bw, 52), () => _onFreeSail?.Invoke(), 16);
            SiteKit.At((RectTransform)fs.transform, 40 + bw + 12, by, bw, 52);
            _results.gameObject.SetActive(true);
        }

        public void HideResults() { if (_results != null) _results.gameObject.SetActive(false); }

        // ================================================================== per frame
        void Update()
        {
            _canvas.enabled = !UiVisibility.Hidden || SetupUp;
            if (_big.text.Length > 0 && Time.unscaledTime > _bigUntil) _big.text = "";
            if (_warn.text.Length > 0) _warn.enabled = Time.unscaledTime < _flashUntil || ((int)(Time.unscaledTime * 3) & 1) == 0;
            if (SetupUp) SetupKeys();
        }

        void SetupKeys()
        {
            bool up = false, down = false, left = UIInput.WasPressed(UIKey.Left), right = UIInput.WasPressed(UIKey.Right),
                 ok = UIInput.WasPressed(UIKey.Enter), back = UIInput.WasPressed(UIKey.Escape);
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) { up = kb.upArrowKey.wasPressedThisFrame; down = kb.downArrowKey.wasPressedThisFrame; }
            var pad = Gamepad.current;
            if (pad != null)
            {
                up |= pad.dpad.up.wasPressedThisFrame; down |= pad.dpad.down.wasPressedThisFrame;
                left |= pad.dpad.left.wasPressedThisFrame; right |= pad.dpad.right.wasPressedThisFrame;
                ok |= pad.buttonSouth.wasPressedThisFrame; back |= pad.buttonEast.wasPressedThisFrame;
            }
#endif
            if (back) { _onCancel?.Invoke(); return; }
            if (ok) { _onStart?.Invoke(_sel); return; }
            int n = _segs.Length;
            if (up) _row = (_row + n - 1) % n;
            if (down) _row = (_row + 1) % n;
            int m = _segs[_row].Length;
            if (left) _sel[_row] = (_sel[_row] + m - 1) % m;
            if (right) _sel[_row] = (_sel[_row] + 1) % m;
            if (up || down || left || right) Paint();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _modalOwner = null; _closedFrame = -1; }
    }
}
