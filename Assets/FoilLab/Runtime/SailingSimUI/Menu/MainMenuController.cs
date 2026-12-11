// MainMenuController.cs - builds and runs the whole main menu: top tabs (BOAT / VENUE & CONDITIONS / SETTINGS),
// boat carousel + floating spec card, venue cards + conditions panel, settings, and the SAIL button. The canvas is
// constructed in code from the BoatProfileSO / VenueProfileSO arrays, so a new asset in the array = a new card.
// It talks to the 3D stage through BoatShowroomController and hands the choice to the game via SailingSession.
using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SailingSim.UI
{
    [Serializable] public sealed class LaunchEvent : UnityEvent<BoatProfileSO, VenueProfileSO> { }

    [DisallowMultipleComponent]
    public sealed class MainMenuController : MonoBehaviour
    {
        [Header("Data (drag assets in - the UI builds itself)")]
        [SerializeField] BoatProfileSO[] boats = new BoatProfileSO[0];
        [SerializeField] VenueProfileSO[] venues = new VenueProfileSO[0];

        [Header("Scene")]
        [SerializeField] BoatShowroomController showroom;

        [Header("Look")]
        [SerializeField] string gameTitle = "FOIL LAB";
        [Tooltip("Optional brand font (TMP Font Asset). Empty = TMP default.")]
        [SerializeField] TMP_FontAsset font;
        [SerializeField] int canvasSortingOrder = 10;

        [Header("Launch")]
        [Tooltip("Used when the selected venue has no sceneName. Must be in Build Settings.")]
        [SerializeField] string fallbackGameScene = "";
        [SerializeField] float launchFadeSeconds = 0.6f;
        public LaunchEvent onLaunch = new LaunchEvent();
        /// <summary>When set, replaces the scene load: called after the fade-out with the final choice (conditions are in SailingSession).</summary>
        public Action<BoatProfileSO, VenueProfileSO> LaunchHandler;
        IShowroom _show; UIButtonFx _sailFx;
        IFleetStage _fleet; FleetCarouselUI _fleetUi;   // the 3D boat row (null: the card carousel)
        IWorldMapStage _map; WorldMapUI _mapUi;          // the world chart for real places (null: the lake cards)

        enum Tab { Boat = 0, Venue = 1, Settings = 2 }
        struct PanelRef { public CanvasGroup g; public Vector2 offset; }

        // ---- state
        Tab _tab = Tab.Boat;
        int _boatIndex, _venueIndex;
        SailingConditions _cond = SailingConditions.Default;
        bool _launching;

        // ---- ui
        Canvas _canvas; RectTransform _root;
        readonly List<PanelRef>[] _tabPanels = { new List<PanelRef>(), new List<PanelRef>(), new List<PanelRef>() };
        readonly string[] _tabNames = { "BOAT", "VENUE & CONDITIONS", "SETTINGS" };
        readonly float[] _tabW = { 150, 340, 200 };
        UIButtonFx[] _tabBtns; RectTransform _tabIndicator;
        Image _fadeOverlay; CanvasGroup _topBarGroup, _launchGroup, _hintGroup;
        TMP_Text _summary;

        // spec card
        CanvasGroup _specContent; TMP_Text _specEyebrow, _specName, _specTagline, _specDesc; RectTransform _specChips;
        UIKit.StatBar[] _bars = new UIKit.StatBar[4];
        Carousel _boatCar, _venueCar, _lakeCar, _mapCar; int[] _lakeIdx, _mapIdx; bool _mapsCat; UIButtonFx _catLakes, _catMaps;

        // venue panel
        CanvasGroup _venueContent; TMP_Text _venueName, _venueLoc; RectTransform _venueChips;
        UIKit.SliderRow _sWind, _sDir, _sWave, _sTime;
        UIButtonFx[] _presetBtns;
        static readonly (string name, float kt, float wave)[] Presets = { ("CALM", 5f, 0.10f), ("BREEZE", 13f, 0.50f), ("HEAVY", 25f, 1.60f) };
        static readonly string[] Compass = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Zero-setup entry: builds a fully working menu from data in code (used by the FoilLab bootstrap).</summary>
        public static MainMenuController Create(BoatProfileSO[] boats, VenueProfileSO[] venues, IShowroom show, string title, Action<BoatProfileSO, VenueProfileSO> launch, IFleetStage fleet = null, IWorldMapStage map = null)
        {
            var go = new GameObject("MainMenu"); go.SetActive(false);
            var m = go.AddComponent<MainMenuController>();
            m.boats = boats; m.venues = venues; m._show = show; m.gameTitle = title; m.LaunchHandler = launch; m._fleet = fleet; m._map = map;
            go.SetActive(true);
            return m;
        }

        // ------------------------------------------------------------------ lifecycle
        void Awake()
        {
            UIKit.Font = font;
            SailingSettings.Init();
            UIInput.EnsureEventSystem();
            if (_show == null) _show = showroom != null ? showroom : FindFirstObjectByType<BoatShowroomController>();
            BuildUI();
        }

        void Start()
        {
            try { Init(); } catch (Exception e) { Debug.LogException(e); }
            PlayIntro();
        }

        void Init()
        {
            if (SailingSession.Boat != null) _boatIndex = Mathf.Max(0, Array.IndexOf(boats, SailingSession.Boat));
            if (SailingSession.Venue != null) _venueIndex = Mathf.Max(0, Array.IndexOf(venues, SailingSession.Venue));
            _cond = SailingSession.Venue != null ? SailingSession.Conditions : (venues.Length > 0 && venues[0] != null ? venues[_venueIndex].DefaultConditions : SailingConditions.Default);

            SelectVenue(_venueIndex, 0, true, keepConditions: SailingSession.Venue != null);
            SelectBoat(_boatIndex, 1, true);
            if (_show != null && !_show.SupportsTimeOfDay) _sTime.root.gameObject.SetActive(false);
            SetTab(Tab.Boat, true);
        }

        void Update()
        {
            if (_launching) return;
            if (_tab == Tab.Boat) { if (UIInput.WasPressed(UIKey.Left)) StepBoat(-1); else if (UIInput.WasPressed(UIKey.Right)) StepBoat(1); }
            else if (_tab == Tab.Venue) { if (UIInput.WasPressed(UIKey.Left)) StepVenue(-1); else if (UIInput.WasPressed(UIKey.Right)) StepVenue(1); }
        }

        // ------------------------------------------------------------------ build
        void BuildUI()
        {
            _canvas = UIKit.MakeCanvas("MainMenuCanvas", canvasSortingOrder);
            _canvas.transform.SetParent(transform, false);
            _root = UIKit.Rect("Root", _canvas.transform); UIKit.Stretch(_root);

            // readability scrims over the 3D scene
            var top = UIKit.Img(_root, "Scrim_Top", UIKit.Fade(true), new Color(UIKit.Navy.r, UIKit.Navy.g, UIKit.Navy.b, 0.85f));
            UIKit.Place(top.rectTransform, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, Vector2.zero);
            top.rectTransform.anchorMin = new Vector2(0, 1); top.rectTransform.anchorMax = new Vector2(1, 1); top.rectTransform.sizeDelta = new Vector2(0, 260);
            var bot = UIKit.Img(_root, "Scrim_Bottom", UIKit.Fade(false), new Color(UIKit.Navy.r, UIKit.Navy.g, UIKit.Navy.b, 0.92f));
            bot.rectTransform.anchorMin = new Vector2(0, 0); bot.rectTransform.anchorMax = new Vector2(1, 0); bot.rectTransform.pivot = new Vector2(0.5f, 0);
            bot.rectTransform.anchoredPosition = Vector2.zero; bot.rectTransform.sizeDelta = new Vector2(0, 460);

            BuildTopBar();
            BuildBoatPage();
            BuildVenuePage();
            BuildSettingsPage();
            BuildLaunch();
            BuildHint();

            _fadeOverlay = UIKit.Img(_root, "FadeOverlay", null, UIKit.Navy, false, true);
            UIKit.Stretch(_fadeOverlay.rectTransform);
        }

        void BuildTopBar()
        {
            var bar = UIKit.Rect("TopBar", _root);
            bar.anchorMin = new Vector2(0, 1); bar.anchorMax = new Vector2(1, 1); bar.pivot = new Vector2(0.5f, 1); bar.anchoredPosition = Vector2.zero; bar.sizeDelta = new Vector2(0, 110);
            _topBarGroup = UIKit.Group(bar);

            var dot = UIKit.Img(bar, "BrandDot", UIKit.Circle(), UIKit.Accent);
            UIKit.Place(dot.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(72, -52), new Vector2(14, 14));
            var brand = UIKit.Label(bar, gameTitle.ToUpperInvariant(), 30, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, 9f, "Brand");
            UIKit.Place(brand.rectTransform, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(98, -52), new Vector2(420, 44));

            float total = _tabW[0] + _tabW[1] + _tabW[2] + 2 * 6;
            var tabs = UIKit.Rect("Tabs", bar);
            UIKit.Place(tabs, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(total, 56));
            _tabBtns = new UIButtonFx[3];
            float x = 0;
            for (int i = 0; i < 3; i++)
            {
                int ti = i;
                var fx = UIKit.Button(tabs, "Tab_" + i, _tabNames[i], BtnStyle.Ghost, new Vector2(_tabW[i], 52), () => SetTab((Tab)ti), 17, 12);
                fx.textActive = UIKit.Accent;
                UIKit.Place((RectTransform)fx.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(x, 0), new Vector2(_tabW[i], 52));
                x += _tabW[i] + 6; _tabBtns[i] = fx;
            }
            _tabIndicator = UIKit.Img(tabs, "Indicator", UIKit.RoundRect(2), UIKit.Accent, true).rectTransform;
            UIKit.Place(_tabIndicator, new Vector2(0, 0), new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(100, 3));
        }

        // ---- boat tab
        void BuildBoatPage()
        {
            // spec card
            var card = UIKit.Panel(_root, "SpecCard", 26, UIKit.Glass);
            UIKit.Place(card, new Vector2(0, 1), new Vector2(0, 1), new Vector2(72, -140), new Vector2(500, 624));
            var g = UIKit.Group(card); _tabPanels[(int)Tab.Boat].Add(new PanelRef { g = g, offset = new Vector2(-70, 0) });

            var content = UIKit.Rect("Content", card); UIKit.Stretch(content);
            _specContent = UIKit.Group(content);
            UIKit.VStack(content, 12, 36, 32, 36, 32);

            _specEyebrow = UIKit.Eyebrow(content, "Selected boat", UIKit.Accent); UIKit.Size(_specEyebrow.rectTransform, -1, 24);
            _specName = UIKit.Label(content, "", 54, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, 0f, "Name");
            _specName.enableAutoSizing = true; _specName.fontSizeMin = 30; _specName.fontSizeMax = 54; UIKit.Size(_specName.rectTransform, -1, 66);
            _specTagline = UIKit.Label(content, "", 22, UIKit.TextDim, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, 0.5f, "Tagline"); UIKit.Size(_specTagline.rectTransform, -1, 30);
            UIKit.Divider(content);
            string[] labels = { "Top speed", "Agility", "Stability", "Difficulty" };
            for (int i = 0; i < 4; i++) _bars[i] = UIKit.MakeStatBar(content, labels[i], this, i == 3 ? UIKit.Warn : (Color?)null);
            UIKit.Divider(content);
            _specChips = UIKit.Rect("Chips", content); UIKit.HStack(_specChips, 8); UIKit.Size(_specChips, -1, 30);
            _specDesc = UIKit.Label(content, "", 18, UIKit.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, 0.2f, "Description");
            _specDesc.enableWordWrapping = true; _specDesc.overflowMode = TextOverflowModes.Ellipsis; UIKit.Size(_specDesc.rectTransform, -1, 96);

            // carousel: the 3D row when the host has one, else the cards
            if (_fleet != null && boats.Length > 0)
            {
                _fleetUi = FleetCarouselUI.Build(_root, _fleet, boats, i => PickBoat(i), StepBoat);
                _tabPanels[(int)Tab.Boat].Add(new PanelRef { g = _fleetUi.Group, offset = new Vector2(0, -80) });
                return;
            }
            int n = Mathf.Max(1, boats.Length);
            _boatCar = BuildCarousel("BoatCarousel", n, 208, 164, 16, 5, i => PickBoat(i), StepBoat, (fx, i) => DecorateBoatCard(fx, i));
            _tabPanels[(int)Tab.Boat].Add(new PanelRef { g = _boatCar.group, offset = new Vector2(0, -80) });
        }

        void DecorateBoatCard(UIButtonFx fx, int i)
        {
            var b = i < boats.Length ? boats[i] : null; if (b == null) return;
            var th = UIKit.Thumbnail(fx.transform, b.thumbnail, b.DisplayName, b.HasAccent ? b.accentOverride : UIKit.Accent, 14);
            UIKit.Place(th, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(192, 92));
            var nm = UIKit.Label(fx.transform, b.DisplayName.ToUpperInvariant(), 16, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.Center, 1.5f, "Name");
            nm.enableAutoSizing = true; nm.fontSizeMin = 11; nm.fontSizeMax = 16;
            UIKit.Place(nm.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 34), new Vector2(188, 22));
            var cl = UIKit.Label(fx.transform, b.className, 13, UIKit.TextDim, FontStyles.Normal, TextAlignmentOptions.Center, 0.5f, "Class");
            cl.enableAutoSizing = true; cl.fontSizeMin = 10; cl.fontSizeMax = 13;
            UIKit.Place(cl.rectTransform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(188, 18));
        }

        // ---- venue tab
        void BuildVenuePage()
        {
            var lk = new List<int>(); var mp = new List<int>();
            for (int k = 0; k < venues.Length; k++) if (venues[k] != null) (venues[k].isFantasy ? mp : lk).Add(k);
            if (lk.Count == 0) { lk.AddRange(mp); mp.Clear(); }
            _lakeIdx = lk.ToArray(); _mapIdx = mp.ToArray();
            var browse = UIKit.Rect("VenueBrowse", _root); UIKit.Stretch(browse);
            var bg = UIKit.Group(browse); _tabPanels[(int)Tab.Venue].Add(new PanelRef { g = bg, offset = new Vector2(0, -80) });
            var lidx = _lakeIdx; _lakeCar = BuildCarousel("LakeCarousel", Mathf.Max(1, lidx.Length), 300, 164, 16, 4, i => PickVenue(lidx[Mathf.Min(i, lidx.Length - 1)]), d => StepVenue(d), (fx, i) => DecorateVenueCard(fx, lidx.Length > 0 ? lidx[i] : 0), browse);
            _venueCar = _lakeCar;
            if (_mapIdx.Length > 0)
            {
                var midx = _mapIdx; _mapCar = BuildCarousel("MapCarousel", midx.Length, 300, 164, 16, 4, i => PickVenue(midx[i]), d => StepVenue(d), (fx, i) => DecorateVenueCard(fx, midx[i]), browse);
                _mapCar.group.gameObject.SetActive(false);
                _catLakes = UIKit.Button(browse, "Cat_Lakes", "LAKES & HARBORS", BtnStyle.Secondary, new Vector2(250, 44), () => SetCategory(false), 14, 22);
                UIKit.Place((RectTransform)_catLakes.transform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(72, 262), new Vector2(250, 44));
                _catMaps = UIKit.Button(browse, "Cat_Maps", "FANTASY MAPS", BtnStyle.Secondary, new Vector2(250, 44), () => SetCategory(true), 14, 22);
                UIKit.Place((RectTransform)_catMaps.transform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(334, 262), new Vector2(250, 44));
                _catLakes.Active = true;
            }
            if (_map != null && _lakeIdx.Length > 0 && !venues[_lakeIdx[0]].isFantasy)
            {   // the world chart replaces the lake cards; the category buttons move above it
                _lakeCar.group.gameObject.SetActive(false);
                float top = _catLakes != null ? 200 : 140;
                var mr = UIKit.Rect("WorldMap", browse); mr.anchorMin = new Vector2(0, 0); mr.anchorMax = new Vector2(1, 1); mr.pivot = new Vector2(0, 0);
                mr.offsetMin = new Vector2(72, 52); mr.offsetMax = new Vector2(-72 - 540 - 28, -top);
                _mapUi = WorldMapUI.Build(mr, _map, venues, i => PickVenue(i)); _mapUi.Gate = bg;
                if (_catLakes != null)
                {
                    UIKit.Place((RectTransform)_catLakes.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(72, -140), new Vector2(250, 44));
                    UIKit.Place((RectTransform)_catMaps.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(334, -140), new Vector2(250, 44));
                }
            }

            var panel = UIKit.Panel(_root, "ConditionsPanel", 26, UIKit.Glass);
            UIKit.Place(panel, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-72, -140), new Vector2(540, 700));
            var g = UIKit.Group(panel); _tabPanels[(int)Tab.Venue].Add(new PanelRef { g = g, offset = new Vector2(70, 0) });
            var content = UIKit.Rect("Content", panel); UIKit.Stretch(content);
            _venueContent = UIKit.Group(content);
            UIKit.VStack(content, 12, 36, 30, 36, 28);

            var eb = UIKit.Eyebrow(content, "Selected venue", UIKit.Accent); UIKit.Size(eb.rectTransform, -1, 24);
            _venueName = UIKit.Label(content, "", 40, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, 0f, "Name");
            _venueName.enableAutoSizing = true; _venueName.fontSizeMin = 24; _venueName.fontSizeMax = 40; UIKit.Size(_venueName.rectTransform, -1, 50);
            _venueLoc = UIKit.Label(content, "", 19, UIKit.TextDim, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, 0.5f, "Location"); UIKit.Size(_venueLoc.rectTransform, -1, 26);
            _venueChips = UIKit.Rect("Tags", content); UIKit.HStack(_venueChips, 8); UIKit.Size(_venueChips, -1, 30);
            UIKit.Divider(content);
            var eb2 = UIKit.Eyebrow(content, "Conditions", UIKit.Accent); UIKit.Size(eb2.rectTransform, -1, 24);

            var pr = UIKit.Rect("Presets", content); UIKit.HStack(pr, 12); UIKit.Size(pr, -1, 46);
            _presetBtns = new UIButtonFx[Presets.Length];
            for (int i = 0; i < Presets.Length; i++)
            {
                int pi = i;
                _presetBtns[i] = UIKit.Button(pr, "Preset_" + Presets[i].name, Presets[i].name, BtnStyle.Secondary, new Vector2(138, 44), () => ApplyPreset(pi), 15);
            }
            _sWind = UIKit.MakeSlider(content, "Wind speed", 0, 40, _cond.windKnots, v => Mathf.RoundToInt(v).ToString(Inv) + " kt", v => { _cond.windKnots = v; ConditionsChanged(); }, true);
            _sDir = UIKit.MakeSlider(content, "Wind direction", 0, 360, _cond.windDirectionDeg, DirText, v => { _cond.windDirectionDeg = v; ConditionsChanged(); }, true);
            _sWave = UIKit.MakeSlider(content, "Wave height", 0, 3, _cond.waveHeightM, v => v.ToString("0.0", Inv) + " m", v => { _cond.waveHeightM = v; ConditionsChanged(); });
            _sTime = UIKit.MakeSlider(content, "Time of day", 0, 24, _cond.timeOfDay, TimeText, v => { _cond.timeOfDay = v; ConditionsChanged(); });
        }

        void DecorateVenueCard(UIButtonFx fx, int i)
        {
            var v = i < venues.Length ? venues[i] : null; if (v == null) return;
            var th = UIKit.Thumbnail(fx.transform, v.thumbnail, v.DisplayName, v.waterColor, 14);
            UIKit.Place(th, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -8), new Vector2(284, 78));
            var nm = UIKit.Label(fx.transform, v.DisplayName.ToUpperInvariant(), 16, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, 1.5f, "Name");
            nm.enableAutoSizing = true; nm.fontSizeMin = 11; nm.fontSizeMax = 16;
            UIKit.Place(nm.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(14, 42), new Vector2(272, 22));
            var tags = new List<string>(); v.CollectTags(tags);
            var row = UIKit.Rect("Tags", fx.transform); UIKit.HStack(row, 6);
            UIKit.Place(row, new Vector2(0, 0), new Vector2(0, 0), new Vector2(14, 12), new Vector2(272, 24));
            for (int k = 0; k < Mathf.Min(2, tags.Count); k++)
                UIKit.Chip(row, tags[k], k == 0 ? DifficultyColor(v.difficulty) : UIKit.TextDim, new Color(1, 1, 1, 0.06f), 24, 11);
        }

        static Color DifficultyColor(VenueDifficulty d) => d == VenueDifficulty.Easy ? UIKit.Good : d == VenueDifficulty.Medium ? UIKit.Accent : UIKit.Warn;

        // ---- settings tab
        void BuildSettingsPage()
        {
            float h = SettingsPanelView.PreferredHeight + 150;
            var panel = UIKit.Panel(_root, "SettingsPanel", 26, UIKit.Glass);
            UIKit.Place(panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(660, h));
            var g = UIKit.Group(panel); _tabPanels[(int)Tab.Settings].Add(new PanelRef { g = g, offset = new Vector2(0, -50) });
            var title = UIKit.Label(panel, "SETTINGS", 30, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.TopLeft, 6f);
            UIKit.Place(title.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(40, -34), new Vector2(400, 40));
            var host = UIKit.Rect("Form", panel);
            UIKit.Stretch(host, 40, 96, 40, 30);
            SettingsPanelView.Build(host);
        }

        // ---- launch + hint
        void BuildLaunch()
        {
            var holder = UIKit.Rect("Launch", _root);
            UIKit.Place(holder, new Vector2(1, 0), new Vector2(1, 0), new Vector2(-72, 52), new Vector2(380, 150));
            _launchGroup = UIKit.Group(holder);
            var fx = _sailFx = UIKit.Button(holder, "SailButton", "SAIL", BtnStyle.Primary, new Vector2(380, 88), Launch, 30, 44);
            UIKit.Place((RectTransform)fx.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(380, 88));
            UIKit.Stretch(fx.label.rectTransform, 0, 0, 60, 0); fx.label.characterSpacing = 8f;
            UIKit.AddChevronToButton(fx, 30, new Vector2(78, 0), UIKit.AccentDark);
            _summary = UIKit.Label(holder, "", 15, UIKit.TextDim, FontStyles.Bold, TextAlignmentOptions.BottomRight, 2f, "Summary");
            UIKit.Place(_summary.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, -6), new Vector2(520, 26));
        }

        void BuildHint()
        {
            var hint = UIKit.Label(_root, "DRAG TO ROTATE   ·   SCROLL TO ZOOM   ·   ← → TO BROWSE", 13, UIKit.TextFaint, FontStyles.Bold, TextAlignmentOptions.BottomLeft, 3.5f, "Hint");
            UIKit.Place(hint.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(76, 236), new Vector2(900, 24));
            _hintGroup = UIKit.Group(hint.rectTransform);
        }

        // ------------------------------------------------------------------ carousel
        sealed class Carousel
        {
            public CanvasGroup group; public RectTransform content; public List<UIButtonFx> cards = new List<UIButtonFx>();
            public int index = -1; public float cardW, gap, viewW, total;

            public void Select(int i, bool instant, UnityEngine.Object owner)
            {
                index = i;
                for (int k = 0; k < cards.Count; k++)
                {
                    var fx = cards[k]; fx.Active = k == i;
                    var rt = (RectTransform)fx.transform; float y = k == i ? 8f : 0f, x = rt.anchoredPosition.x;
                    if (instant) rt.anchoredPosition = new Vector2(x, y);
                    else UIAnimator.Value(rt, UIAnimator.ChSlide, rt.anchoredPosition.y, y, 0.3f, v => rt.anchoredPosition = new Vector2(x, v), UIAnimator.Overshoot);
                }
                float cx = i * (cardW + gap) + cardW * 0.5f;
                float target = total <= viewW ? 0f : -Mathf.Clamp(cx - viewW * 0.5f, 0f, total - viewW);
                if (instant) content.anchoredPosition = new Vector2(target, 0);
                else UIAnimator.Value(content, UIAnimator.ChUser + 5, content.anchoredPosition.x, target, 0.5f, v => content.anchoredPosition = new Vector2(v, 0), UIAnimator.EaseOut);
            }
        }

        Carousel BuildCarousel(string name, int count, float cardW, float cardH, float gap, int maxVisible, Action<int> pick, Action<int> step, Action<UIButtonFx, int> decorate, Transform parent = null)
        {
            var c = new Carousel { cardW = cardW, gap = gap };
            int vis = Mathf.Min(count, maxVisible);
            c.viewW = vis * cardW + (vis - 1) * gap; c.total = count * cardW + (count - 1) * gap;
            float rowH = cardH + 24, pad = 76;

            var root = UIKit.Rect(name, parent != null ? parent : _root);
            UIKit.Place(root, new Vector2(0, 0), new Vector2(0, 0), new Vector2(72, 52), new Vector2(c.viewW + 2 * pad, rowH));
            c.group = UIKit.Group(root);

            var left = UIKit.ChevronButton(root, "Prev", -1, 52, () => step(-1));
            UIKit.Place((RectTransform)left.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(52, 52));
            var right = UIKit.ChevronButton(root, "Next", 1, 52, () => step(1));
            UIKit.Place((RectTransform)right.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(0, 0), new Vector2(52, 52));
            left.gameObject.SetActive(count > 1); right.gameObject.SetActive(count > 1);

            var view = UIKit.Rect("Viewport", root);
            UIKit.Place(view, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(pad, 0), new Vector2(c.viewW, rowH));
            view.gameObject.AddComponent<RectMask2D>();
            c.content = UIKit.Rect("Content", view);
            UIKit.Place(c.content, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(c.total, rowH));

            for (int i = 0; i < count; i++)
            {
                int idx = i;
                var fx = UIKit.Button(c.content, "Card_" + i, "", BtnStyle.Secondary, new Vector2(cardW, cardH), () => pick(idx), 16, 20);
                UIKit.Place((RectTransform)fx.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(i * (cardW + gap), 0), new Vector2(cardW, cardH));
                decorate(fx, i);
                c.cards.Add(fx);
            }
            return c;
        }

        // ------------------------------------------------------------------ selection
        void StepBoat(int d) { if (boats.Length > 1) SelectBoat(_boatIndex + d, d); }
        int[] CatIdx => _mapsCat ? _mapIdx : _lakeIdx;
        void StepVenue(int d)
        {
            var idx = CatIdx; if (idx == null || idx.Length < 2) return;
            int l = Array.IndexOf(idx, _venueIndex); if (l < 0) l = 0;
            SelectVenue(idx[((l + d) % idx.Length + idx.Length) % idx.Length], d);
        }
        void SetCategory(bool maps)
        {
            if (maps == _mapsCat) return;
            var idx = maps ? _mapIdx : _lakeIdx; if (idx == null || idx.Length == 0) return;
            SelectVenue(idx[0], maps ? 1 : -1);
        }
        void ShowCategory(bool maps)
        {
            _mapsCat = maps;
            if (_lakeCar != null) _lakeCar.group.gameObject.SetActive(!maps && _mapUi == null);
            if (_mapUi != null) _mapUi.gameObject.SetActive(!maps);
            if (_mapCar != null) _mapCar.group.gameObject.SetActive(maps);
            _venueCar = maps && _mapCar != null ? _mapCar : _lakeCar;
            if (_catLakes != null) { _catLakes.Active = !maps; _catMaps.Active = maps; }
        }
        void PickBoat(int i) { if (i != _boatIndex) SelectBoat(i, i > _boatIndex ? 1 : -1); }
        void PickVenue(int i) { if (i != _venueIndex) SelectVenue(i, i > _venueIndex ? 1 : -1); }

        void SelectBoat(int i, int dir, bool instant = false)
        {
            if (boats.Length == 0) { _specName.text = "NO BOATS"; _specDesc.text = "Assign BoatProfileSO assets to MainMenuController."; return; }
            _boatIndex = ((i % boats.Length) + boats.Length) % boats.Length;
            var b = boats[_boatIndex]; if (b == null) return;
            SailingSession.Boat = b;
            _boatCar?.Select(_boatIndex, instant, this);
            _fleetUi?.Select(_boatIndex, instant);
            _show?.ShowBoat(b, dir, instant);
            if (instant) ApplySpec(b, true);
            else UIAnimator.Value(_specContent, UIAnimator.ChValue, _specContent.alpha, 0f, 0.12f, a => _specContent.alpha = a, UIAnimator.EaseIn, () =>
            {
                ApplySpec(boats[_boatIndex], false);
                UIAnimator.Value(_specContent, UIAnimator.ChValue, 0f, 1f, 0.35f, a => _specContent.alpha = a, UIAnimator.EaseOut);
            });
            RefreshSummary();
        }

        void ApplySpec(BoatProfileSO b, bool instant)
        {
            _specName.text = b.DisplayName.ToUpperInvariant();
            _specTagline.text = b.className;
            _specDesc.text = b.description;
            _bars[0].Set(b.topSpeed / 10f, Mathf.RoundToInt(b.topSpeedKnots).ToString(Inv) + " KT", instant);
            _bars[1].Set(b.agility / 10f, b.agility.ToString("0.0", Inv), instant);
            _bars[2].Set(b.stability / 10f, b.stability.ToString("0.0", Inv), instant);
            _bars[3].Set(b.difficulty / 10f, DifficultyWord(b.difficulty), instant);
            var chips = new List<string> { b.lengthMeters.ToString("0.0", Inv) + " M", b.crew + " CREW" };
            chips.Add(b.hasFoils ? "FOILING" : "DISPLACEMENT");
            FillChips(_specChips, chips, b.hasFoils ? UIKit.Accent : UIKit.TextDim);
        }

        static string DifficultyWord(float d) => d < 2.5f ? "BEGINNER" : d < 5f ? "INTERMEDIATE" : d < 7.5f ? "ADVANCED" : "EXPERT";

        void SelectVenue(int i, int dir, bool instant = false, bool keepConditions = false)
        {
            if (venues.Length == 0) { _venueName.text = "NO VENUES"; _venueLoc.text = "Assign VenueProfileSO assets."; ConditionsChanged(); return; }
            _venueIndex = ((i % venues.Length) + venues.Length) % venues.Length;
            var v = venues[_venueIndex]; if (v == null) return;
            SailingSession.Venue = v; SetSailEnabled(v.available);
            ShowCategory(v.isFantasy && _mapCar != null);
            { var ci = CatIdx; _venueCar.Select(Mathf.Max(0, Array.IndexOf(ci, _venueIndex)), instant, this); }
            _mapUi?.Select(_venueIndex, instant);
            _show?.ApplyVenue(v);
            if (instant) ApplyVenueText(v);
            else UIAnimator.Value(_venueContent, UIAnimator.ChValue, _venueContent.alpha, 0f, 0.1f, a => _venueContent.alpha = a, UIAnimator.EaseIn, () =>
            {
                ApplyVenueText(venues[_venueIndex]);
                UIAnimator.Value(_venueContent, UIAnimator.ChValue, 0f, 1f, 0.3f, a => _venueContent.alpha = a, UIAnimator.EaseOut);
            });
            if (!keepConditions) TweenConditions(v.DefaultConditions, instant);
            else TweenConditions(_cond, instant);
            RefreshSummary();
        }

        void SetSailEnabled(bool on)
        {
            if (_sailFx == null) return;
            _sailFx.GetComponent<Button>().interactable = on;
            _sailFx.label.text = on ? "SAIL" : "COMING SOON";
            _sailFx.fillNormal = on ? UIKit.Accent : UIKit.GlassHi; _sailFx.fillHover = on ? UIKit.AccentHi : UIKit.GlassHi;
            _sailFx.textNormal = _sailFx.textHover = on ? UIKit.AccentDark : UIKit.TextFaint;
            _sailFx.Apply();
        }

        void ApplyVenueText(VenueProfileSO v)
        {
            _venueName.text = v.DisplayName.ToUpperInvariant();
            _venueLoc.text = v.location;
            var tags = new List<string>(); v.CollectTags(tags);
            FillChips(_venueChips, tags.GetRange(0, Mathf.Min(3, tags.Count)), UIKit.Text);
        }

        void FillChips(RectTransform row, List<string> tags, Color color)
        {
            for (int k = row.childCount - 1; k >= 0; k--) { var c = row.GetChild(k).gameObject; c.SetActive(false); Destroy(c); }
            foreach (var t in tags) UIKit.Chip(row, t, color, new Color(1, 1, 1, 0.07f), 28, 13);
        }

        void RefreshSummary()
        {
            string b = boats.Length > 0 && boats[_boatIndex] != null ? boats[_boatIndex].DisplayName : "-";
            string v = venues.Length > 0 && venues[_venueIndex] != null ? venues[_venueIndex].DisplayName : "-";
            if (_summary != null) _summary.text = (b + "  ·  " + v).ToUpperInvariant();
        }

        // ------------------------------------------------------------------ conditions
        void ApplyPreset(int i) { var p = Presets[i]; var c = _cond; c.windKnots = p.kt; c.waveHeightM = p.wave; TweenConditions(c, false); }

        /// <summary>Animate the sliders to a target (each frame goes through the normal onChange path, so the showroom follows).</summary>
        void TweenConditions(SailingConditions to, bool instant)
        {
            void Go(UIKit.SliderRow s, float target)
            {
                if (instant) { s.slider.value = target; return; }
                UIAnimator.Value(s.slider, UIAnimator.ChUser + 6, s.slider.value, target, 0.45f, v => s.slider.value = v, UIAnimator.EaseOut);
            }
            Go(_sWind, to.windKnots); Go(_sDir, to.windDirectionDeg); Go(_sWave, to.waveHeightM); Go(_sTime, to.timeOfDay);
            _cond = to; ConditionsChanged();
        }

        void ConditionsChanged()
        {
            SailingSession.Conditions = _cond;
            _show?.ApplyConditions(_cond);
            if (_presetBtns != null)
                for (int i = 0; i < Presets.Length; i++)
                    _presetBtns[i].Active = Mathf.Abs(_cond.windKnots - Presets[i].kt) < 0.75f && Mathf.Abs(_cond.waveHeightM - Presets[i].wave) < 0.08f;
        }

        static string DirText(float v) => Mathf.RoundToInt(v).ToString(Inv) + "° " + Compass[Mathf.RoundToInt(v / 45f) % 8];
        static string TimeText(float h) { int hh = Mathf.FloorToInt(h) % 24, mm = Mathf.FloorToInt((h - Mathf.Floor(h)) * 60f); return hh.ToString("00") + ":" + mm.ToString("00"); }

        // ------------------------------------------------------------------ tabs
        void SetTab(Tab t, bool instant = false)
        {
            _tab = t;
            for (int i = 0; i < 3; i++) _tabBtns[i].Active = i == (int)t;
            float x = 0; for (int i = 0; i < (int)t; i++) x += _tabW[i] + 6;
            float w = _tabW[(int)t] - 44f, px = x + 22f;
            var ind = _tabIndicator;
            if (instant) { ind.anchoredPosition = new Vector2(px, -5); ind.sizeDelta = new Vector2(w, 3); }
            else
            {
                float x0 = ind.anchoredPosition.x, w0 = ind.sizeDelta.x;
                UIAnimator.Value(ind, UIAnimator.ChSlide, 0f, 1f, 0.4f, k =>
                {
                    ind.anchoredPosition = new Vector2(Mathf.LerpUnclamped(x0, px, k), -5);
                    ind.sizeDelta = new Vector2(Mathf.LerpUnclamped(w0, w, k), 3);
                }, UIAnimator.EaseOut);
            }
            for (int p = 0; p < 3; p++)
            {
                bool on = p == (int)t; var list = _tabPanels[p];
                for (int k = 0; k < list.Count; k++)
                {
                    var pr = list[k];
                    if (instant) UIAnimator.SetVisible(pr.g, on);
                    else if (on) UIAnimator.Present(pr.g, pr.offset, 0.5f, 0.12f + k * 0.07f);
                    else UIAnimator.Dismiss(pr.g, pr.offset * -0.4f, 0.22f);
                }
            }
            _show?.SetFraming(t == Tab.Boat ? -0.55f : t == Tab.Venue ? 0.55f : 0f);
        }

        // ------------------------------------------------------------------ intro / launch
        void PlayIntro()
        {
            UIAnimator.SetVisible(_topBarGroup, false); UIAnimator.SetVisible(_launchGroup, false); UIAnimator.SetVisible(_hintGroup, false);
            for (int p = 0; p < 3; p++) foreach (var pr in _tabPanels[p]) UIAnimator.SetVisible(pr.g, false);
            _fadeOverlay.color = UIKit.Navy; _fadeOverlay.raycastTarget = true;
            UIAnimator.Value(_fadeOverlay, UIAnimator.ChFade, 1f, 0f, 1.0f, a => { var c = _fadeOverlay.color; c.a = a; _fadeOverlay.color = c; }, UIAnimator.EaseInOut,
                () => _fadeOverlay.raycastTarget = false);
            UIAnimator.Present(_topBarGroup, new Vector2(0, 40), 0.7f, 0.25f);
            UIAnimator.Present(_launchGroup, new Vector2(60, 0), 0.7f, 0.65f);
            UIAnimator.Present(_hintGroup, new Vector2(0, -10), 0.7f, 1.0f);
            var list = _tabPanels[(int)_tab];
            for (int k = 0; k < list.Count; k++) UIAnimator.Present(list[k].g, list[k].offset, 0.7f, 0.4f + k * 0.12f);
        }

        void Launch()
        {
            if (_launching) return;
            var boat = boats.Length > 0 ? boats[_boatIndex] : null;
            var venue = venues.Length > 0 ? venues[_venueIndex] : null;
            SailingSession.Boat = boat; SailingSession.Venue = venue; SailingSession.Conditions = _cond;
            if (venue != null && !venue.available) return;
            if (LaunchHandler != null)
            {
                _launching = true; onLaunch.Invoke(boat, venue); _fadeOverlay.raycastTarget = true;
                UIAnimator.Value(_fadeOverlay, UIAnimator.ChFade, 0f, 1f, launchFadeSeconds, a => { var c = _fadeOverlay.color; c.a = a; _fadeOverlay.color = c; }, UIAnimator.EaseInOut, () => LaunchHandler(boat, venue));
                return;
            }
            string scene = venue != null && !string.IsNullOrEmpty(venue.sceneName) ? venue.sceneName : fallbackGameScene;
            if (string.IsNullOrEmpty(scene) || !Application.CanStreamedLevelBeLoaded(scene))
            {
                Debug.LogWarning("[MainMenu] SAIL pressed but scene '" + scene + "' is not in Build Settings (or not set). Selection stored in SailingSession; onLaunch still fired.");
                onLaunch.Invoke(boat, venue);
                return;
            }
            _launching = true;
            onLaunch.Invoke(boat, venue);
            _fadeOverlay.raycastTarget = true;
            UIAnimator.Value(_fadeOverlay, UIAnimator.ChFade, 0f, 1f, launchFadeSeconds, a => { var c = _fadeOverlay.color; c.a = a; _fadeOverlay.color = c; },
                UIAnimator.EaseInOut, () => SceneManager.LoadSceneAsync(scene));
        }
    }
}
