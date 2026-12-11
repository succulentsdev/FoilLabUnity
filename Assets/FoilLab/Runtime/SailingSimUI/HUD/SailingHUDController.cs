// SailingHUDController.cs - the in-game instrument cluster. Reads everything from an ISailingHUDData (assign any
// MonoBehaviour that implements it, or call SetDataSource), so it knows nothing about your physics.
//
//   [ AWA dial ]  [   SPEED  12.4  + state chip   ]  [ HEEL / SHEET / RIDE ]      bottom centre
//   [ controls hint ] bottom-left (F1)                                 [ || pause ] top-right
//
// H fades the whole HUD for cinematic sailing. The HUD never blocks the mouse (only the pause button does).
using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SailingSim.UI
{
    [Serializable] public struct ControlHint { public string key; public string action; }

    [DisallowMultipleComponent]
    public sealed class SailingHUDController : MonoBehaviour
    {
        [Header("Data")]
        [Tooltip("Any MonoBehaviour implementing ISailingHUDData (e.g. FoilLabHudAdapter).")]
        [SerializeField] MonoBehaviour dataSource;
        [Tooltip("When no source is assigned, show animated demo values so you can tune the look.")]
        [SerializeField] bool useDemoDataIfMissing = true;

        [Header("Scales")]
        [SerializeField] float speedBarMaxKnots = 40f;
        [SerializeField] float rideBarMaxMeters = 1.0f;

        [Header("Look")]
        [SerializeField] TMP_FontAsset font;
        [SerializeField] int canvasSortingOrder = 5;
        [SerializeField] float fadeSeconds = 0.35f;

        [Header("Controls hint (edit to match your bindings)")]
        [SerializeField] ControlHint[] hints =
        {
            new ControlHint { key = "A / D",  action = "Steer" },
            new ControlHint { key = "Shift / Ctrl", action = "Power / trim sails" },
            new ControlHint { key = "Tab",    action = "Walk the deck" },
            new ControlHint { key = "H",      action = "Hide HUD" },
            new ControlHint { key = "F1",     action = "Hide hints" },
            new ControlHint { key = "ESC",    action = "Pause" },
        };

        public event Action PauseClicked;
        public UnityEvent onPauseClicked = new UnityEvent();
        public bool Visible { get; private set; } = true;

        ISailingHUDData _src, _demo;
        Canvas _canvas; RectTransform _root; CanvasGroup _rootGroup, _hintGroup;

        // speed
        TMP_Text _speedText, _peakText, _stateText; Image _stateFill; RectTransform _speedFill, _peakTick;
        float _speedSm, _peak; FoilState _lastState = (FoilState)(-1);
        // awa
        RectTransform _windPivot; TMP_Text _awaVal, _awaSide, _awsText; Image _stbdArc, _portArc; float _awaSm, _awaVel;
        // heel / sheet / ride
        RectTransform _heelRot; TMP_Text _heelText; UIKit.StatBar _sheet, _ride; float _heelSm;

        /// <summary>Zero-setup entry: creates the HUD (inactive while fields are set so Awake sees them).</summary>
        public static SailingHUDController Create(Transform parent, ISailingHUDData source, ControlHint[] controlHints)
        {
            var go = new GameObject("SailingHUD"); go.SetActive(false);
            if (parent != null) go.transform.SetParent(parent, false);
            var h = go.AddComponent<SailingHUDController>();
            h._src = source; if (controlHints != null) h.hints = controlHints;
            go.SetActive(true);
            return h;
        }

        // ------------------------------------------------------------------ lifecycle
        void Awake()
        {
            UIKit.Font = font;
            SailingSettings.Init();
            UIInput.EnsureEventSystem();
            Build();
            SailingSettings.Changed += OnSettingsChanged;
            ApplyHintsVisibility(true);
        }

        void OnDestroy() { SailingSettings.Changed -= OnSettingsChanged; }

        public void SetDataSource(ISailingHUDData source) { _src = source; }
        public void Toggle() => SetVisible(!Visible);
        public void SetVisible(bool on)
        {
            Visible = on;
            UIAnimator.Fade(_rootGroup, on ? 1f : 0f, fadeSeconds);
        }

        ISailingHUDData Source
        {
            get
            {
                if (_src != null) return _src;
                if (dataSource is ISailingHUDData d) return _src = d;
                if (useDemoDataIfMissing) return _demo ?? (_demo = new DemoSailingHUDData());
                return null;
            }
        }

        void Update()
        {
            if (UIInput.WasPressed(UIKey.H)) Toggle();
            if (UIInput.WasPressed(UIKey.F1)) SailingSettings.ShowControlHints = !SailingSettings.ShowControlHints;
            if (!_root.gameObject.activeInHierarchy) return;
            var src = Source; if (src == null) return;
            Refresh(src.Snapshot, Time.unscaledDeltaTime);
        }

        void OnSettingsChanged() { ApplyHintsVisibility(false); }

        void ApplyHintsVisibility(bool instant)
        {
            bool on = SailingSettings.ShowControlHints;
            if (instant) { _hintGroup.alpha = on ? 0.62f : 0f; _hintGroup.gameObject.SetActive(on); }
            else UIAnimator.Fade(_hintGroup, on ? 0.62f : 0f, 0.3f);
        }

        // ------------------------------------------------------------------ refresh
        void Refresh(SailingHUDData d, float dt)
        {
            float k = 1f - Mathf.Exp(-14f * dt);

            // speed
            _speedSm = Mathf.Lerp(_speedSm, Mathf.Max(0f, d.speedKnots), k);
            int tenths = Mathf.FloorToInt(_speedSm * 10f + 0.5f);
            _speedText.SetText("{0:0}<size=56%>.{1:0}</size>", tenths / 10, tenths % 10);
            _peak = Mathf.Max(_peak, d.speedKnots);
            _peakText.SetText("PEAK {0:1}", _peak);
            float bar = Mathf.Clamp01(_speedSm / Mathf.Max(1f, speedBarMaxKnots));
            _speedFill.anchorMax = new Vector2(bar, 1);
            _peakTick.anchorMin = _peakTick.anchorMax = new Vector2(Mathf.Clamp01(_peak / Mathf.Max(1f, speedBarMaxKnots)), 0.5f);
            if (d.foilState != _lastState) SetState(d.foilState);

            // apparent wind
            _awaSm = Mathf.SmoothDampAngle(_awaSm, d.apparentWindAngleDeg, ref _awaVel, 0.07f, Mathf.Infinity, dt);
            _windPivot.localRotation = Quaternion.Euler(0, 0, -_awaSm);
            bool stbd = d.apparentWindAngleDeg >= 0f;
            _awaVal.SetText("{0:0}°", Mathf.Abs(d.apparentWindAngleDeg));
            _awaSide.text = stbd ? "STBD" : "PORT"; _awaSide.color = stbd ? UIKit.Good : UIKit.Danger;
            _awsText.SetText("AWS {0:1} KT", d.apparentWindKnots);

            // heel
            _heelSm = Mathf.Lerp(_heelSm, d.heelDeg, k);
            _heelRot.localRotation = Quaternion.Euler(0, 0, -_heelSm);
            _heelText.SetText("{0:0}°", Mathf.Abs(d.heelDeg));
            _heelText.color = Mathf.Abs(d.heelDeg) > 28f ? UIKit.Warn : UIKit.Text;

            // sheet + ride
            float sh = Mathf.Clamp01(d.sheetTension01);
            _sheet.fill.anchorMax = new Vector2(sh, 1); _sheet.value.SetText("{0:0}%", sh * 100f);
            _ride.root.gameObject.SetActive(d.hasFoils);
            if (d.hasFoils)
            {
                _ride.fill.anchorMax = new Vector2(Mathf.Clamp01(d.rideHeightM / Mathf.Max(0.05f, rideBarMaxMeters)), 1);
                _ride.value.SetText("{0:2} M", d.rideHeightM);
            }
        }

        void SetState(FoilState s)
        {
            _lastState = s;
            string txt; Color c;
            switch (s)
            {
                case FoilState.Foiling: txt = "FOILING"; c = UIKit.Accent; break;
                case FoilState.Skimming: txt = "SKIMMING"; c = UIKit.Warn; break;
                default: txt = "DISPLACEMENT"; c = UIKit.TextDim; break;
            }
            _stateText.text = txt; _stateText.color = c;
            Color target = new Color(c.r, c.g, c.b, s == FoilState.Displacement ? 0.10f : 0.20f);
            Color from = _stateFill.color;
            UIAnimator.Run(_stateFill, UIAnimator.ChColor, 0.25f, t => _stateFill.color = Color.Lerp(from, target, t));
            _stateFill.transform.parent.localScale = Vector3.one * 0.92f;
            UIAnimator.ScaleTo(_stateFill.transform.parent, 1f, 0.35f, UIAnimator.Overshoot);
        }

        // ------------------------------------------------------------------ build
        void Build()
        {
            _canvas = UIKit.MakeCanvas("SailingHUDCanvas", canvasSortingOrder);
            _canvas.transform.SetParent(transform, false);
            _root = UIKit.Rect("Root", _canvas.transform); UIKit.Stretch(_root);
            _rootGroup = UIKit.Group(_root); _rootGroup.blocksRaycasts = true;

            var cluster = UIKit.Rect("Cluster", _root);
            UIKit.Place(cluster, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 36), new Vector2(1180, 270));
            BuildAwaPanel(cluster);
            BuildSpeedPanel(cluster);
            BuildRightPanel(cluster);
            BuildHints();
            BuildPauseButton();
        }

        void BuildAwaPanel(Transform cluster)
        {
            var p = UIKit.Panel(cluster, "AwaPanel", 30, UIKit.Glass, true, false);
            UIKit.Place(p, new Vector2(0, 0), new Vector2(0, 0), Vector2.zero, new Vector2(300, 270));

            const float D = 212f, R = D / 2f;
            var dial = UIKit.Rect("Dial", p);
            UIKit.Place(dial, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(D, D));
            var disc = UIKit.Img(dial, "Disc", UIKit.Circle(), new Color(0.02f, 0.05f, 0.10f, 0.55f)); UIKit.Stretch(disc.rectTransform);
            var rim = UIKit.Img(dial, "Rim", UIKit.Ring(3), UIKit.Border); UIKit.Stretch(rim.rectTransform);

            _stbdArc = Arc(dial, "StbdArc", UIKit.Good, true); _portArc = Arc(dial, "PortArc", UIKit.Danger, false);

            for (int i = 0; i < 36; i++)
            {
                bool major = i % 3 == 0, bow = i == 0;
                float len = bow ? 16 : major ? 12 : 7, th = bow ? 3f : major ? 2.5f : 1.5f, a = i * 10f * Mathf.Deg2Rad;
                var t = UIKit.Img(dial, "Tick", null, bow ? UIKit.Accent : new Color(1, 1, 1, major ? 0.55f : 0.28f));
                float rr = R - 22f - len * 0.5f;
                UIKit.Place(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(Mathf.Sin(a) * rr, Mathf.Cos(a) * rr), new Vector2(th, len));
                t.rectTransform.localRotation = Quaternion.Euler(0, 0, -i * 10f);
            }

            _windPivot = UIKit.Rect("WindPivot", dial);
            UIKit.Place(_windPivot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2, 2));
            var tail = UIKit.Img(_windPivot, "Tail", UIKit.RoundRect(1), new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.55f), true);
            UIKit.Place(tail.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, R - 66), new Vector2(3, 38));
            var head = UIKit.Img(_windPivot, "Head", UIKit.Triangle(), UIKit.Accent);
            UIKit.Place(head.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, R - 40), new Vector2(26, 28));
            head.rectTransform.localRotation = Quaternion.Euler(0, 0, 180f);   // apex points at the centre: wind flows in

            _awaVal = UIKit.Label(dial, "0°", 46, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.Center, 0f, "AwaValue");
            UIKit.Place(_awaVal.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 8), new Vector2(120, 56));
            _awaSide = UIKit.Label(dial, "STBD", 14, UIKit.Good, FontStyles.Bold, TextAlignmentOptions.Center, 3f, "AwaSide");
            UIKit.Place(_awaSide.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -26), new Vector2(120, 20));
            var cap = UIKit.Eyebrow(dial, "AWA", UIKit.TextFaint, 12, TextAlignmentOptions.Center);
            UIKit.Place(cap.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -44), new Vector2(80, 16));

            _awsText = UIKit.Label(p, "", 16, UIKit.TextDim, FontStyles.Bold, TextAlignmentOptions.Center, 2.5f, "Aws");
            UIKit.Place(_awsText.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(280, 24));
        }

        static Image Arc(Transform parent, string name, Color c, bool clockwise)
        {
            var img = UIKit.Img(parent, name, UIKit.Ring(9), new Color(c.r, c.g, c.b, 0.55f));
            UIKit.Stretch(img.rectTransform);
            img.type = Image.Type.Filled; img.fillMethod = Image.FillMethod.Radial360;
            img.fillOrigin = (int)Image.Origin360.Top; img.fillClockwise = clockwise; img.fillAmount = 0.30f;
            return img;
        }

        void BuildSpeedPanel(Transform cluster)
        {
            var p = UIKit.Panel(cluster, "SpeedPanel", 30, UIKit.Glass, true, false);
            UIKit.Place(p, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 0), new Vector2(440, 232));

            var eb = UIKit.Eyebrow(p, "Speed  ·  knots", UIKit.TextDim, 15, TextAlignmentOptions.Center);
            UIKit.Place(eb.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(400, 20));

            _speedText = UIKit.Label(p, "0.0", 140, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.Center, -2f, "Speed");
            UIKit.Place(_speedText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 22), new Vector2(420, 150));

            _peakText = UIKit.Label(p, "", 13, UIKit.TextFaint, FontStyles.Bold, TextAlignmentOptions.Right, 2.5f, "Peak");
            UIKit.Place(_peakText.rectTransform, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-40, 76), new Vector2(160, 16));

            var track = UIKit.Img(p, "BarTrack", UIKit.RoundRect(3), new Color(1, 1, 1, 0.09f), true);
            UIKit.Place(track.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 62), new Vector2(360, 6));
            var fill = UIKit.Img(track.transform, "Fill", UIKit.RoundRect(3), UIKit.Accent, true);
            _speedFill = fill.rectTransform; _speedFill.anchorMin = Vector2.zero; _speedFill.anchorMax = new Vector2(0, 1); _speedFill.offsetMin = _speedFill.offsetMax = Vector2.zero;
            var peak = UIKit.Img(track.transform, "PeakTick", null, new Color(1, 1, 1, 0.85f));
            _peakTick = peak.rectTransform; _peakTick.anchorMin = _peakTick.anchorMax = new Vector2(0, 0.5f); _peakTick.pivot = new Vector2(0.5f, 0.5f);
            _peakTick.sizeDelta = new Vector2(2, 14); _peakTick.anchoredPosition = Vector2.zero;

            var chip = UIKit.Rect("StateChip", p);
            UIKit.Place(chip, new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(0, 28), new Vector2(190, 30));
            _stateFill = UIKit.Img(chip, "Fill", UIKit.RoundRect(15), UIKit.Clear, true); UIKit.Stretch(_stateFill.rectTransform);
            _stateText = UIKit.Label(chip, "", 14, UIKit.TextDim, FontStyles.Bold, TextAlignmentOptions.Center, 3f, "State"); UIKit.Stretch(_stateText.rectTransform);
        }

        void BuildRightPanel(Transform cluster)
        {
            var p = UIKit.Panel(cluster, "TrimPanel", 30, UIKit.Glass, true, false);
            UIKit.Place(p, new Vector2(1, 0), new Vector2(1, 0), Vector2.zero, new Vector2(340, 270));

            // heel icon: boat seen from astern, rotated by the heel angle around the hull
            var area = UIKit.Rect("HeelArea", p);
            UIKit.Place(area, new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -22), new Vector2(150, 112));
            var water = UIKit.Img(area, "Waterline", UIKit.RoundRect(1), new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.45f), true);
            UIKit.Place(water.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -14), new Vector2(150, 2));
            _heelRot = UIKit.Rect("HeelRot", area);
            UIKit.Place(_heelRot, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -10), new Vector2(2, 2));
            var hull = UIKit.Img(_heelRot, "Hull", UIKit.RoundRect(7), UIKit.Text, true);
            UIKit.Place(hull.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(78, 14));
            var mast = UIKit.Img(_heelRot, "Mast", UIKit.RoundRect(1), new Color(1, 1, 1, 0.8f), true);
            UIKit.Place(mast.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 40), new Vector2(3, 66));
            var sail = UIKit.Img(_heelRot, "Sail", UIKit.Triangle(), new Color(UIKit.Accent.r, UIKit.Accent.g, UIKit.Accent.b, 0.75f));
            UIKit.Place(sail.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(14, 38), new Vector2(26, 58));

            var eb = UIKit.Eyebrow(p, "Heel", UIKit.TextDim, 15);
            UIKit.Place(eb.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(200, -30), new Vector2(110, 20));
            _heelText = UIKit.Label(p, "0°", 48, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.TopLeft, 0f, "HeelValue");
            UIKit.Place(_heelText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(198, -52), new Vector2(120, 58));

            _sheet = UIKit.MakeStatBar(p, "Sheet", this);
            UIKit.Place(_sheet.root, new Vector2(0, 0), new Vector2(0, 0), new Vector2(28, 92), new Vector2(284, 44));
            _ride = UIKit.MakeStatBar(p, "Ride height", this, UIKit.Good);
            UIKit.Place(_ride.root, new Vector2(0, 0), new Vector2(0, 0), new Vector2(28, 28), new Vector2(284, 44));
        }

        void BuildHints()
        {
            int n = hints != null ? hints.Length : 0;
            float h = 26 + n * 26;
            var p = UIKit.Panel(_root, "Hints", 18, new Color(UIKit.Glass.r, UIKit.Glass.g, UIKit.Glass.b, 0.55f), false, false);
            UIKit.Place(p, new Vector2(0, 0), new Vector2(0, 0), new Vector2(40, 40), new Vector2(270, h));
            _hintGroup = UIKit.Group(p);
            for (int i = 0; i < n; i++)
            {
                float y = -13 - i * 26;
                var k = UIKit.Label(p, hints[i].key, 14, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, 1.5f, "Key");
                UIKit.Place(k.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, y), new Vector2(90, 24));
                var a = UIKit.Label(p, hints[i].action, 14, UIKit.TextDim, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, 0.5f, "Action");
                UIKit.Place(a.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(112, y), new Vector2(150, 24));
            }
        }

        void BuildPauseButton()
        {
            var fx = UIKit.Button(_root, "PauseButton", "", BtnStyle.Secondary, new Vector2(56, 56), () => { PauseClicked?.Invoke(); onPauseClicked.Invoke(); }, 18, 28);
            UIKit.Place((RectTransform)fx.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-40, -40), new Vector2(56, 56));
            for (int i = -1; i <= 1; i += 2)
            {
                var bar = UIKit.Img(fx.transform, "Bar", UIKit.RoundRect(2), UIKit.Text, true);
                UIKit.Place(bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(i * 6.5f, 0), new Vector2(5, 20));
            }
        }
    }
}
