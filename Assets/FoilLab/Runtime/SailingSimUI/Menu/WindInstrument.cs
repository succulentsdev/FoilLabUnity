// WindInstrument.cs - the wind dial a first-time sailor needs: bottom-right, bow always up. An arrow on the rim shows where the TRUE wind
// comes from, a red wedge marks the no-go zone (you cannot sail inside it), and the lines under it name the point of sail and the wind.
// Above the dial a single cue line warns in irons / pinching / capsized and, below Full assists, says whether to ease or trim the main.
//
// Data: the host fills a WindReading each frame from the sim (SailingSimUIHost.ReadWind); this file knows nothing of the game.
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public struct WindReading
    {
        /// <summary>True wind FROM, relative to the bow, + to starboard, degrees.</summary>
        public float TwaDeg;
        public float WindKt, BoatKt;
        /// <summary>Main sheet change to the best angle of attack, degrees: + ease, - trim in.</summary>
        public float MainEaseDeg;
        public bool Capsized;
        /// <summary>The player trims the main (manual helm, below Full assists): only then the ease / trim cue shows.</summary>
        public bool TrimByHand;
    }

    public sealed class WindInstrument : MonoBehaviour
    {
        static readonly Vector2 Half = new Vector2(0.5f, 0.5f);
        const float Size = 168f, Edge = 16f, NoGoHalf = 40f;   // no-go half angle off the true wind, deg (beach cats point ~45 true)
        static readonly Color NoGo = new Color(1f, 0.42f, 0.36f, 0.34f), Arrow = SiteKit.Accent, Dim = SiteKit.A(SiteKit.Ink, 0.55f),
                              Warn = UIKit.Hex("#FF6B5B"), Ok = SiteKit.Ok;

        Func<WindReading?> _read;
        Canvas _canvas; CanvasGroup _group;
        RectTransform _wedge, _arrowPivot;
        TextMeshProUGUI _point, _wind, _cue;
        float _twa = float.NaN, _ironsFor;
        int _shownTwa = int.MinValue, _shownKt = int.MinValue, _shownCue = -1;

        public static WindInstrument Create(Transform parent, Func<WindReading?> read)
        {
            var go = new GameObject("WindInstrument"); go.transform.SetParent(parent, false);
            var w = go.AddComponent<WindInstrument>(); w._read = read; w.Build();
            return w;
        }

        void Build()
        {
            _canvas = UIKit.MakeCanvas("Wind Canvas", 40);
            _canvas.transform.SetParent(transform, false);
            Destroy(_canvas.GetComponent<GraphicRaycaster>());   // display only, never eats a click
            _group = _canvas.gameObject.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false;

            var root = UIKit.Rect("Dial", _canvas.transform);
            UIKit.Place(root, Vector2.right, Half, new Vector2(-Edge - Size / 2, Edge + 46 + Size / 2), new Vector2(Size, Size));

            var face = UIKit.Img(root, "Face", UIKit.Circle(), SiteKit.Panel); UIKit.Stretch(face.rectTransform);
            face.color = new Color(10 / 255f, 14 / 255f, 20 / 255f, 0.62f);

            // no-go wedge: a radial fill from the top, clockwise, rotated each frame to straddle the wind
            var wedge = UIKit.Img(root, "NoGo", UIKit.Circle(), NoGo);
            wedge.type = Image.Type.Filled; wedge.fillMethod = Image.FillMethod.Radial360; wedge.fillOrigin = (int)Image.Origin360.Top;
            wedge.fillClockwise = true; wedge.fillAmount = 2f * NoGoHalf / 360f;
            _wedge = wedge.rectTransform; UIKit.Stretch(_wedge); _wedge.sizeDelta = new Vector2(-10, -10);

            var ring = UIKit.Img(root, "Ring", UIKit.Ring(5), SiteKit.A(SiteKit.Ink, 0.35f)); UIKit.Stretch(ring.rectTransform);

            // the boat: a slim triangle, bow up
            var boat = UIKit.Img(root, "Boat", UIKit.Triangle(), SiteKit.Ink);
            UIKit.Place(boat.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18, 40));

            // wind arrow: on the rim, pointing at the boat
            _arrowPivot = UIKit.Rect("ArrowPivot", root);
            UIKit.Place(_arrowPivot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var arrow = UIKit.Img(_arrowPivot, "Arrow", UIKit.Triangle(), Arrow);
            UIKit.Place(arrow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, Size / 2 - 22), new Vector2(26, 30));
            arrow.rectTransform.localEulerAngles = new Vector3(0, 0, 180);
            var wl = SiteKit.Text(_arrowPivot, "WIND", 10, Arrow, true, TextAlignmentOptions.Center);
            UIKit.Place(wl.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, Size / 2 + 8), new Vector2(60, 14));

            // labels under the dial, cue line above it
            _point = SiteKit.Text(_canvas.transform, "", 15, SiteKit.Ink, true, TextAlignmentOptions.Center, 0, "Point");
            UIKit.Place(_point.rectTransform, Vector2.right, Half, new Vector2(-Edge - Size / 2, Edge + 30), new Vector2(Size + 80, 20));
            _wind = SiteKit.Text(_canvas.transform, "", 12, Dim, false, TextAlignmentOptions.Center, 0, "Wind");
            UIKit.Place(_wind.rectTransform, Vector2.right, Half, new Vector2(-Edge - Size / 2, Edge + 10), new Vector2(Size + 80, 18));
            _cue = SiteKit.Text(_canvas.transform, "", 15, Warn, true, TextAlignmentOptions.MidlineRight, 0, "Cue");
            UIKit.Place(_cue.rectTransform, Vector2.right, Half, new Vector2(-Edge - 210, Edge + 46 + Size + 18), new Vector2(420, 24));
        }

        void OnDestroy() { if (_canvas != null) Destroy(_canvas.gameObject); }

        void LateUpdate()
        {
            var r = _read != null ? _read() : null;
            bool show = r.HasValue && !UiVisibility.Hidden && Time.timeScale > 0f;
            _group.alpha = show ? 1f : 0f;
            if (!show) return;
            var o = r.Value;

            // eased so the arrow does not jitter in waves
            float raw = o.TwaDeg;
            _twa = float.IsNaN(_twa) ? raw : Mathf.LerpAngle(_twa, raw, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 6f));
            _wedge.localEulerAngles = new Vector3(0, 0, -(_twa - NoGoHalf));   // fill starts at the top and runs clockwise
            _arrowPivot.localEulerAngles = new Vector3(0, 0, -_twa);

            float abs = Mathf.Abs(Mathf.DeltaAngle(0f, _twa)), kt = o.BoatKt;
            int twaI = Mathf.RoundToInt(abs), ktI = Mathf.RoundToInt(o.WindKt);
            if (twaI != _shownTwa)
            {
                _shownTwa = twaI;
                _point.text = PointOfSail(abs) + "  ·  " + twaI + "°";
                _point.color = abs < NoGoHalf ? Warn : SiteKit.Ink;
            }
            if (ktI != _shownKt) { _shownKt = ktI; _wind.text = "True wind " + ktI + " kt"; }

            // cue: the one thing to do now
            _ironsFor = abs < NoGoHalf && kt < 1.5f ? _ironsFor + Time.deltaTime : 0f;
            bool trimByHand = o.TrimByHand;
            int cue = o.Capsized ? 1 : _ironsFor > 1.5f ? 2 : abs < NoGoHalf ? 3
                    : trimByHand && o.MainEaseDeg > 6 ? 4 : trimByHand && o.MainEaseDeg < -6 ? 5 : trimByHand ? 6 : 0;
            if (cue != _shownCue)
            {
                _shownCue = cue;
                switch (cue)
                {
                    case 1: _cue.text = "CAPSIZED  ·  the crew rights her in a moment"; _cue.color = Warn; break;
                    case 2: _cue.text = "IN IRONS  ·  steer hard one way and hold it until the sails fill"; _cue.color = Warn; break;
                    case 3: _cue.text = "TOO CLOSE TO THE WIND  ·  bear away out of the red"; _cue.color = Warn; break;
                    case 4: _cue.text = "EASE THE MAIN  ·  the sail is over-trimmed"; _cue.color = SiteKit.Accent; break;
                    case 5: _cue.text = "TRIM THE MAIN IN  ·  the sail is luffing"; _cue.color = SiteKit.Accent; break;
                    case 6: _cue.text = "Main trimmed"; _cue.color = Ok; break;
                    default: _cue.text = ""; break;
                }
            }
        }

        static string PointOfSail(float twa) =>
            twa < NoGoHalf ? "No-go zone" : twa < 60f ? "Close-hauled" : twa < 80f ? "Close reach" : twa < 110f ? "Beam reach" : twa < 150f ? "Broad reach" : "Running";
    }
}
