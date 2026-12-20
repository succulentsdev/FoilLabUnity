// WindCompass.cs - the HUD wind compass, bottom-right, bow always up. Art is baked in Blender (ArtSource/blend/hud-compass/build_compass.py)
// as five pixel-aligned layers per style, stacked here:
//   base     bezel, relative-angle numbers, bow lubber, face and boat          static
//   zones    point-of-sail ring around the APPARENT wind: red no-go, yellow     rotates with the apparent wind angle
//            close-hauled, green reaching, yellow dead downwind, blended
//   needle   apparent-wind arrow                                               rotates with the apparent wind angle
//   marker   small true-wind chevron                                           rotates with the true wind angle
//   overlay  glass dome and the bezel's shadow into the ring channel           static
// The colour under the bow lubber is where the boat is sailing now. Because the ring follows the apparent wind, it swings forward as the
// boat speeds up, so the player keeps the bow in the green by following it. A Broadcast slab under the dial names the point of sail and
// gives AWA, true and apparent wind speed; a cue line above it says the one thing to do now.
// Styles (Resources/HUD/Compass/<style>/): broadcast (default), brass, titanium, night, ceramic (build_compass.py); halo, blades, pearls,
// lens (build_forms.py: bezel-less and new forms, same five layers, some without an overlay); and tape, a horizontal compass at top
// centre: a baked drum skin that slides under a baked carbon window (DrumTapeGraphic). Click the compass to cycle; the pick persists
// ("foillab.hud.compass"); FOILLAB_COMPASS=<style> overrides it.
using System;
using SailingSim.UI.Helm;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public struct WindReading
    {
        /// <summary>True wind FROM, relative to the bow, + to starboard, degrees.</summary>
        public float TwaDeg;
        /// <summary>Apparent wind FROM (what the boat and sails feel), relative to the bow, + to starboard, degrees.</summary>
        public float AwaDeg;
        public float WindKt, AppKt, BoatKt;
        /// <summary>Main sheet change to the best angle of attack, degrees: + ease, - trim in.</summary>
        public float MainEaseDeg;
        public bool Capsized;
        /// <summary>The player trims the main (manual helm, below Full assists): only then the ease / trim cue shows.</summary>
        public bool TrimByHand;
    }

    public sealed class WindCompass : MonoBehaviour, IPointerClickHandler
    {
        public static readonly string[] Styles = { "broadcast", "brass", "titanium", "night", "ceramic", "halo", "blades", "pearls", "lens", "tape" };
        const string TapeStyle = "tape";
        const string PrefKey = "foillab.hud.compass";
        static readonly Vector2 Half = new Vector2(0.5f, 0.5f);
        const float Size = 248f, Edge = 16f, SlabH = 58f, Gap = 6f;
        // tape: housing.png covers 6.0 x 2.26 Blender units at 100 px a unit; its window is 5.24 x 1.38 (build_forms.py)
        const float TapeW = 600f, TapeH = 226f, WinW = 524f, WinH = 138f, TapeTop = 92f, TapeSlabW = 340f;

        // apparent-wind zone edges, degrees off the bow (match the ring's colour stops in build_compass.py: 0.115..0.84 x 180)
        public const float NoGo = 24f, CloseHauled = 40f, ReachFrom = 52f, ReachTo = 135f, Running = 150f;

        Func<WindReading?> _read;
        HelmTheme _t;
        Canvas _canvas; CanvasGroup _group;
        RectTransform _dial, _zones, _needle, _marker, _slab, _tape, _twDiamond;
        RawImage _housing; DrumTapeGraphic _drum;
        RawImage[] _layers = new RawImage[5];
        Image _slabEdge;
        TextMeshProUGUI _awa, _point, _speeds, _cue;
        float _awaS = float.NaN, _twaS = float.NaN, _ironsFor, _alpha;
        int _shownAwa = int.MinValue, _shownZone = -1, _shownTws = int.MinValue, _shownAws = int.MinValue, _shownCue = -1, _style = -1;

        public static WindCompass Create(Transform parent, Func<WindReading?> read)
        {
            var go = new GameObject("WindCompass"); go.transform.SetParent(parent, false);
            var w = go.AddComponent<WindCompass>(); w._read = read; w.Build();
            return w;
        }

        static int StoredStyle()
        {
            var env = Environment.GetEnvironmentVariable("FOILLAB_COMPASS");
            if (!string.IsNullOrEmpty(env)) { int i = Array.IndexOf(Styles, env.Trim().ToLowerInvariant()); if (i >= 0) return i; }
            return Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, 0), 0, Styles.Length - 1);
        }

        void Build()
        {
            _t = HelmTheme.Current;
            _canvas = UIKit.MakeCanvas("Compass Canvas", 40);
            _canvas.transform.SetParent(transform, false);
            _group = _canvas.gameObject.AddComponent<CanvasGroup>(); _group.interactable = false; _group.alpha = 0f;

            // readout slab under the dial: accent edge, AWA number, point of sail, wind speeds
            var slab = HelmKit.Panel(_canvas.transform, "Slab", _t, false, false, true); _slab = slab.rectTransform;
            _slabEdge = slab.transform.Find("Edge") != null ? slab.transform.Find("Edge").GetComponent<Image>() : null;
            var cap = HelmKit.Text(slab.transform, "AWA", HelmTextRole.Caption, _t, _t.TextDim); cap.fontSize = 10;
            HelmKit.At(cap.rectTransform, 14, 8, 60, 14);
            _awa = HelmKit.Text(slab.transform, "0°", HelmTextRole.Number, _t, _t.Text, TextAlignmentOptions.MidlineLeft, "Awa");
            _awa.fontSize = 28; HelmKit.At(_awa.rectTransform, 12, 20, 84, 32);
            _point = HelmKit.Text(slab.transform, "", HelmTextRole.Label, _t, _t.Text, TextAlignmentOptions.MidlineRight, "Point");
            _point.fontSize = 14; HelmKit.At(_point.rectTransform, 92, 9, Size - 92 - 12, 20);
            _speeds = HelmKit.Text(slab.transform, "", HelmTextRole.Caption, _t, _t.TextDim, TextAlignmentOptions.MidlineRight, "Speeds");
            _speeds.fontSize = 11; _speeds.richText = true; HelmKit.At(_speeds.rectTransform, 92, 32, Size - 92 - 12, 18);

            // the dial: five stacked layers; only the dial takes a click (cycles the style)
            _dial = UIKit.Rect("Dial", _canvas.transform);
            UIKit.Place(_dial, Vector2.right, Half, new Vector2(-Edge - Size / 2, Edge + SlabH + Gap + Size / 2), new Vector2(Size, Size));
            string[] names = { "Base", "Zones", "Needle", "Marker", "Overlay" };
            for (int i = 0; i < 5; i++)
            {
                var rt = UIKit.Rect(names[i], _dial); UIKit.Stretch(rt);
                var raw = rt.gameObject.AddComponent<RawImage>(); raw.raycastTarget = i == 0; _layers[i] = raw;
            }
            _zones = _layers[1].rectTransform; _needle = _layers[2].rectTransform; _marker = _layers[3].rectTransform;
            _layers[0].gameObject.AddComponent<ClickRelay>().Target = this;

            // the tape: drum (curved skin) in the window, a true-wind diamond on it, then the housing (frame, glass, lubber) over both
            _tape = UIKit.Rect("Tape", _canvas.transform);
            UIKit.Place(_tape, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -TapeTop), new Vector2(TapeW, TapeH));
            var drumRt = UIKit.Rect("Drum", _tape);
            UIKit.Place(drumRt, Half, Half, Vector2.zero, new Vector2(WinW, WinH));
            _drum = drumRt.gameObject.AddComponent<DrumTapeGraphic>(); _drum.raycastTarget = false;
            var dia = new GameObject("TrueWind", typeof(RectTransform), typeof(Image));
            _twDiamond = (RectTransform)dia.transform; _twDiamond.SetParent(drumRt, false);
            _twDiamond.sizeDelta = new Vector2(11, 11); _twDiamond.localEulerAngles = new Vector3(0, 0, 45);
            var dimg = dia.GetComponent<Image>(); dimg.color = Color.white; dimg.raycastTarget = false;
            var ol = dia.AddComponent<Outline>(); ol.effectColor = new Color(0, 0, 0, 0.85f); ol.effectDistance = new Vector2(1.5f, -1.5f);
            var hrt = UIKit.Rect("Housing", _tape); UIKit.Stretch(hrt);
            _housing = hrt.gameObject.AddComponent<RawImage>();
            _housing.gameObject.AddComponent<ClickRelay>().Target = this;

            // cue line above the dial, right-aligned
            _cue = HelmKit.Text(_canvas.transform, "", HelmTextRole.Label, _t, _t.Warn, TextAlignmentOptions.MidlineRight, "Cue");
            _cue.fontSize = 14;

            ApplyStyle(StoredStyle());
        }

        void ApplyStyle(int i)
        {
            if (i == _style) return;
            _style = i;
            bool tape = Styles[i] == TapeStyle;
            _dial.gameObject.SetActive(!tape); _tape.gameObject.SetActive(tape);
            if (tape)
            {
                _housing.texture = Resources.Load<Texture2D>("HUD/Compass/tape/housing");
                _drum.Skin = Resources.Load<Texture2D>("HUD/Compass/tape/band");
                float under = TapeTop + TapeH - 16f;   // the housing PNG has 20 px of drop-shadow margin under the frame
                UIKit.Place(_slab, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -under), new Vector2(TapeSlabW, SlabH));
                _cue.alignment = TextAlignmentOptions.Center;
                UIKit.Place(_cue.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -(under + SlabH + 6)), new Vector2(560, 24));
            }
            else
            {
                string[] names = { "base", "zones", "needle", "marker", "overlay" };
                for (int k = 0; k < 5; k++)
                {
                    var tex = Resources.Load<Texture2D>("HUD/Compass/" + Styles[i] + "/" + names[k]);
                    _layers[k].texture = tex; _layers[k].enabled = tex != null;
                }
                UIKit.Place(_slab, Vector2.right, Vector2.right, new Vector2(-Edge, Edge), new Vector2(Size, SlabH));
                _cue.alignment = TextAlignmentOptions.MidlineRight;
                UIKit.Place(_cue.rectTransform, Vector2.right, Vector2.right, new Vector2(-Edge, Edge + SlabH + Gap + Size + 8), new Vector2(560, 24));
            }
        }

        public void OnPointerClick(PointerEventData e)
        {
            int next = (_style + 1) % Styles.Length;
            PlayerPrefs.SetInt(PrefKey, next); PlayerPrefs.Save();
            ApplyStyle(next);
        }

        sealed class ClickRelay : MonoBehaviour, IPointerClickHandler
        {
            public WindCompass Target;
            public void OnPointerClick(PointerEventData e) { if (Target != null) Target.OnPointerClick(e); }
        }

        void OnDestroy() { if (_canvas != null) Destroy(_canvas.gameObject); }

        void LateUpdate()
        {
            var r = _read != null ? _read() : null;
            bool show = r.HasValue && !UiVisibility.Hidden && Time.timeScale > 0f;
            _alpha = Mathf.MoveTowards(_alpha, show ? 1f : 0f, Time.unscaledDeltaTime / 0.25f);
            if (_group.alpha != _alpha) _group.alpha = _alpha;
            _group.blocksRaycasts = show;
            if (!show) return;
            var o = r.Value;

            // eased so the dial does not jitter in waves; the apparent wind a little quicker (it is what the sails feel now)
            float dt = Time.unscaledDeltaTime;
            _awaS = float.IsNaN(_awaS) ? o.AwaDeg : Mathf.LerpAngle(_awaS, o.AwaDeg, 1f - Mathf.Exp(-dt * 8f));
            _twaS = float.IsNaN(_twaS) ? o.TwaDeg : Mathf.LerpAngle(_twaS, o.TwaDeg, 1f - Mathf.Exp(-dt * 5f));
            var za = new Vector3(0, 0, -_awaS);   // + starboard = clockwise
            _zones.localEulerAngles = za; _needle.localEulerAngles = za;
            _marker.localEulerAngles = new Vector3(0, 0, -_twaS);
            if (_tape.gameObject.activeSelf)
            {
                // the tape under the lubber is the bow: its coordinate is minus the apparent wind angle (wind from starboard shows right)
                _drum.CentreDeg = -_awaS;
                float x = _drum.XOf(Mathf.DeltaAngle(0f, _twaS));
                bool on = !float.IsNaN(x);
                if (_twDiamond.gameObject.activeSelf != on) _twDiamond.gameObject.SetActive(on);
                if (on) _twDiamond.anchoredPosition = new Vector2(x, -WinH * 0.5f + 9f);
            }

            float abs = Mathf.Abs(Mathf.DeltaAngle(0f, _awaS));
            int awaI = Mathf.RoundToInt(abs);
            if (awaI != _shownAwa)
            {
                _shownAwa = awaI;
                _awa.SetText("{0}°", awaI);
            }
            int zone = Zone(abs);
            if (zone != _shownZone)
            {
                _shownZone = zone;
                var c = ZoneColor(zone);
                _point.SetText(ZoneName(zone)); _point.color = c;
                if (_slabEdge != null) _slabEdge.color = c;
            }
            int tws = Mathf.RoundToInt(o.WindKt), aws = Mathf.RoundToInt(o.AppKt);
            if (tws != _shownTws || aws != _shownAws)
            {
                _shownTws = tws; _shownAws = aws;
                _speeds.SetText("TWS <color=#FFFFFF>{0}</color> KT   AWS <color=#FFFFFF>{1}</color> KT", tws, aws);
            }

            // cue: the one thing to do now
            _ironsFor = abs < CloseHauled && o.BoatKt < 1.5f ? _ironsFor + Time.deltaTime : 0f;
            bool hand = o.TrimByHand;
            int cue = o.Capsized ? 1 : _ironsFor > 1.5f ? 2 : abs < NoGo ? 3
                    : hand && o.MainEaseDeg > 6 ? 4 : hand && o.MainEaseDeg < -6 ? 5 : hand ? 6 : 0;
            if (cue != _shownCue)
            {
                _shownCue = cue;
                switch (cue)
                {
                    case 1: _cue.SetText("CAPSIZED  ·  THE CREW RIGHTS HER IN A MOMENT"); _cue.color = _t.Danger; break;
                    case 2: _cue.SetText("IN IRONS  ·  STEER HARD ONE WAY AND HOLD IT"); _cue.color = _t.Danger; break;
                    case 3: _cue.SetText("TOO CLOSE TO THE WIND  ·  BEAR AWAY OUT OF THE RED"); _cue.color = _t.Danger; break;
                    case 4: _cue.SetText("EASE THE MAIN  ·  OVER-TRIMMED"); _cue.color = _t.Accent; break;
                    case 5: _cue.SetText("TRIM THE MAIN IN  ·  LUFFING"); _cue.color = _t.Accent; break;
                    case 6: _cue.SetText("MAIN TRIMMED"); _cue.color = _t.Good; break;
                    default: _cue.SetText(""); break;
                }
            }
        }

        /// <summary>0 no-go, 1 close-hauled, 2 close reach, 3 beam reach, 4 broad reach, 5 running (apparent wind, off the bow).</summary>
        public static int Zone(float awaAbs) =>
            awaAbs < NoGo ? 0 : awaAbs < CloseHauled ? 1 : awaAbs < 75f ? 2 : awaAbs < 110f ? 3 : awaAbs < Running ? 4 : 5;

        static string ZoneName(int z)
        {
            switch (z)
            {
                case 0: return "NO-GO";
                case 1: return "CLOSE-HAULED";
                case 2: return "CLOSE REACH";
                case 3: return "BEAM REACH";
                case 4: return "BROAD REACH";
                default: return "RUNNING";
            }
        }

        // the ring's colours (ZONES_VIVID), so the word and the slab edge match the colour under the bow
        static Color ZoneColor(int z)
        {
            switch (z)
            {
                case 0: return HelmTheme.Hex("#FF2E2E");
                case 1: return HelmTheme.Hex("#FFD21A");
                case 5: return HelmTheme.Hex("#FFB01A");
                default: return HelmTheme.Hex("#2EF07A");
            }
        }
    }
}
