// PauseMenuController.cs - Esc / the HUD pause button opens a dimmed overlay with a centred vertical menu:
// RESUME, RESTART, CHANGE BOAT / VENUE, SETTINGS (slides in the shared settings form), QUIT (two-step confirm).
// Freezes the game with Time.timeScale = 0 (UIAnimator runs on unscaled time, so the UI keeps animating).
//
// Boat carousel (UseCarousel): the same 3D boat row as the start menu (FleetUI over an IFleetStage) above the buttons, in Normal and in
// Test / Look-Dev mode alike. Picking a boat calls BoatPicked at once (the host swaps the live boat, no scene reload); the buttons become
// RESUME, RACE VS AI (Normal), HOW TO SAIL, SWITCH TO TEST / NORMAL MODE, SETTINGS, MAIN MENU, RESTART (Normal) and QUIT.
//
// Backdrop: a dark scrim + vignette. A true gaussian blur needs a render feature (URP Full Screen Pass) - assign
// that material to "Backdrop Blur Material" if you add one and it is drawn with the scrim.
using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SailingSim.UI
{
    [DisallowMultipleComponent]
    public sealed class PauseMenuController : MonoBehaviour
    {
        [Header("Scenes")]
        [Tooltip("Scene loaded by CHANGE BOAT / VENUE. Must be in Build Settings.")]
        [SerializeField] string menuSceneName = "MainMenu";

        [Header("Look")]
        [SerializeField] TMP_FontAsset font;
        [SerializeField] int canvasSortingOrder = 100;
        [SerializeField, Range(0f, 1f)] float dim = 0.62f;
        [Tooltip("Optional full-screen blur material (UI material sampling the scene colour). Empty = plain dim.")]
        [SerializeField] Material backdropBlurMaterial;
        [SerializeField] bool pauseAudio = true;

        [Header("Hooks (all optional - defaults shown in comments)")]
        public UnityEvent onResume = new UnityEvent();
        [Tooltip("Default (when nobody listens): reload the active scene.")]
        public UnityEvent onRestart = new UnityEvent();
        [Tooltip("Default (when nobody listens): load menuSceneName.")]
        public UnityEvent onChangeBoatVenue = new UnityEvent();

        /// <summary>Code hooks (take priority over the UnityEvents / scene defaults).</summary>
        public Action RestartOverride, ChangeBoatVenueOverride;
        /// <summary>"RACE VS AI" opens the host's race setup; the button is hidden while this is null.</summary>
        public Action RaceVsAiOverride;
        UIButtonFx _raceBtn;
        public bool IsOpen { get; private set; }

        /// <summary>Normal <-> Test / Look-Dev: the host reloads into the other mode (a scene reload; the boat swap itself never reloads).</summary>
        public Action ModeSwitchOverride;
        /// <summary>The boat row's source, set with <see cref="UseCarousel"/>.</summary>
        IFleetStage _fleetStage; FleetEntry[] _fleet; Func<int> _currentBoat; Action<int> _boatPicked; bool _testMode;
        FleetUI _fleetUi;
        int _previewBoat = -1;   // the boat the carousel is looking at; it is only swapped in when SWITCH BOAT is pressed
        UIButtonFx _switchBtn; TMP_Text _switchLabel;

        /// <summary>Put the boat carousel in the overlay (rebuilds the main page). currentBoat: the index in <paramref name="fleet"/> of the boat
        /// being sailed; boatPicked: called with the picked index, the host swaps the boat live.</summary>
        public void UseCarousel(IFleetStage stage, FleetEntry[] fleet, Func<int> currentBoat, Action<int> boatPicked, bool testMode)
        {
            _fleetStage = stage; _fleet = fleet; _currentBoat = currentBoat; _boatPicked = boatPicked; _testMode = testMode;
            if (_card == null) return;
            if (_mainGroup != null) Destroy(_mainGroup.gameObject);
            _fleetUi = null;
            BuildMain(_card);
            UIAnimator.SetVisible(_mainGroup, IsOpen && !_inSettings);
        }

        bool Carousel => _fleetStage != null && _fleet != null && _fleet.Length > 0;

        Canvas _canvas; CanvasGroup _overlay, _mainGroup, _settingsGroup;
        RectTransform _card; UIButtonFx _quitBtn; TMP_Text _quitLabel;
        float _prevScale = 1f; bool _inSettings; float _quitArmedUntil;
        SailingHUDController _hud;

        void Awake()
        {
            UIKit.Font = font;
            SailingSettings.Init();
            UIInput.EnsureEventSystem();
            Build();
            UIAnimator.SetVisible(_overlay, false);
        }

        void OnEnable()
        {
            _hud = FindFirstObjectByType<SailingHUDController>();
            if (_hud != null) _hud.PauseClicked += Open;
        }

        void OnDisable()
        {
            if (_hud != null) _hud.PauseClicked -= Open;
            if (IsOpen) RestoreTime();
        }

        void Update()
        {
            if (HowToSailCard.IsOpen || RaceUi.Modal) return;   // their Esc closes them, not this menu
            if (UIInput.WasPressed(UIKey.Escape))
            {
                if (!IsOpen) Open();
                else if (_inSettings) ShowSettings(false);
                else Close();
            }
            if (_quitArmedUntil > 0f && Time.unscaledTime > _quitArmedUntil) DisarmQuit();
        }

        // ------------------------------------------------------------------ public
        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true; _inSettings = false;
            _prevScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            if (_fleetUi != null && _currentBoat != null) { _previewBoat = _currentBoat(); _fleetUi.Select(_previewBoat, true); RefreshSwitch(); }
            if (pauseAudio) AudioListener.pause = true;
            UIAnimator.SetVisible(_mainGroup, true); UIAnimator.SetVisible(_settingsGroup, false);
            UIAnimator.Fade(_overlay, 1f, 0.28f);
            _card.localScale = Vector3.one * 0.94f;
            UIAnimator.ScaleTo(_card, 1f, 0.45f, UIAnimator.Overshoot);
            DisarmQuit();
            if (_raceBtn != null) _raceBtn.gameObject.SetActive(RaceVsAiOverride != null);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            RestoreTime();
            UIAnimator.Fade(_overlay, 0f, 0.2f);
            onResume.Invoke();
        }

        void RestoreTime() { Time.timeScale = _prevScale; if (pauseAudio) AudioListener.pause = false; }

        // ------------------------------------------------------------------ actions
        void Restart()
        {
            RestoreTime(); IsOpen = false;
            if (RestartOverride != null) { RestartOverride(); UIAnimator.Fade(_overlay, 0f, 0.2f); return; }   // in place: the overlay has to go
            if (onRestart.GetPersistentEventCount() > 0) { onRestart.Invoke(); UIAnimator.Fade(_overlay, 0f, 0.2f); }
            else SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void RaceVsAi() { Close(); RaceVsAiOverride?.Invoke(); }
        void HowToSail() { Close(); HowToSailCard.Show(transform); }

        void ChangeBoatVenue()
        {
            RestoreTime(); IsOpen = false;
            if (ChangeBoatVenueOverride != null) { ChangeBoatVenueOverride(); return; }
            if (onChangeBoatVenue.GetPersistentEventCount() > 0) { onChangeBoatVenue.Invoke(); UIAnimator.Fade(_overlay, 0f, 0.2f); return; }
            if (Application.CanStreamedLevelBeLoaded(menuSceneName)) SceneManager.LoadScene(menuSceneName);
            else Debug.LogWarning("[Pause] Scene '" + menuSceneName + "' is not in Build Settings.");
        }

        void ModeSwitch()
        {
            RestoreTime(); IsOpen = false;
            if (ModeSwitchOverride != null) ModeSwitchOverride();
        }

        void BoatPicked(int i)
        {
            if (_fleet == null || i < 0 || i >= _fleet.Length) return;
            // browsing only moves the carousel: the live boat (sim swap, model build, glb load) changes on SWITCH BOAT
            _previewBoat = i;
            _fleetUi?.Select(i, false);
            RefreshSwitch();
        }

        void SwitchBoat()
        {
            if (_previewBoat < 0 || _currentBoat == null || _previewBoat == _currentBoat()) return;
            _boatPicked?.Invoke(_previewBoat);
            RefreshSwitch();
        }

        void RefreshSwitch()
        {
            if (_switchBtn == null || _fleet == null) return;
            bool same = _previewBoat < 0 || _currentBoat == null || _previewBoat == _currentBoat();
            _switchBtn.gameObject.SetActive(!same);
            if (!same && _previewBoat < _fleet.Length) _switchLabel.text = "SWITCH TO " + _fleet[_previewBoat].Name.ToUpperInvariant();
        }

        void QuitPressed()
        {
            if (_quitArmedUntil <= 0f)
            {
                _quitArmedUntil = Time.unscaledTime + 3f;
                _quitLabel.text = "CONFIRM QUIT?"; _quitBtn.textNormal = _quitBtn.textHover = UIKit.Danger; _quitBtn.borderNormal = UIKit.Danger; _quitBtn.Apply();
                return;
            }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void DisarmQuit()
        {
            _quitArmedUntil = 0f;
            if (_quitLabel == null) return;
            _quitLabel.text = "QUIT TO DESKTOP"; _quitBtn.textNormal = UIKit.TextDim; _quitBtn.textHover = UIKit.Text; _quitBtn.borderNormal = UIKit.Clear; _quitBtn.Apply();
        }

        void ShowSettings(bool on)
        {
            _inSettings = on;
            if (on) { UIAnimator.Dismiss(_mainGroup, new Vector2(-50, 0), 0.2f); UIAnimator.Present(_settingsGroup, new Vector2(50, 0), 0.4f, 0.08f); }
            else { UIAnimator.Dismiss(_settingsGroup, new Vector2(50, 0), 0.2f); UIAnimator.Present(_mainGroup, new Vector2(-50, 0), 0.4f, 0.08f); }
        }

        // ------------------------------------------------------------------ build
        void Build()
        {
            _canvas = UIKit.MakeCanvas("PauseCanvas", canvasSortingOrder);
            _canvas.transform.SetParent(transform, false);
            var root = UIKit.Rect("Root", _canvas.transform); UIKit.Stretch(root);
            _overlay = UIKit.Group(root);

            if (backdropBlurMaterial != null)
            {
                var blur = UIKit.Img(root, "Blur", null, Color.white, false, false); blur.material = backdropBlurMaterial; UIKit.Stretch(blur.rectTransform);
            }
            var scrim = UIKit.Img(root, "Scrim", null, new Color(UIKit.Navy.r, UIKit.Navy.g, UIKit.Navy.b, dim), false, true); UIKit.Stretch(scrim.rectTransform);
            var vig = UIKit.Img(root, "Vignette", UIKit.Fade(false), new Color(0, 0, 0, 0.45f)); UIKit.Stretch(vig.rectTransform);

            _card = UIKit.Panel(root, "Card", 32, UIKit.GlassSolid);
            UIKit.Place(_card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600, 700));

            BuildMain(_card);
            BuildSettings(_card);
        }

        void BuildMain(Transform card)
        {
            if (Carousel) { BuildMainWithCarousel(card); return; }
            _card.sizeDelta = new Vector2(600, 700);
            var main = UIKit.Rect("Main", card); UIKit.Stretch(main); _mainGroup = UIKit.Group(main);
            var title = UIKit.Label(main, "PAUSED", 34, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.Center, 10f, "Title");
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -44), new Vector2(500, 48));
            var sub = UIKit.Eyebrow(main, "Take a breath", UIKit.TextFaint, 13, TextAlignmentOptions.Center);
            UIKit.Place(sub.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -92), new Vector2(500, 20));

            var list = UIKit.Rect("Buttons", main);
            UIKit.Place(list, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(480, 520));
            UIKit.VStack(list, 14, 0, 0, 0, 0, TextAnchor.LowerCenter);
            Btn(list, "RESUME", BtnStyle.Primary, Close);
            Btn(list, "RESTART", BtnStyle.Secondary, Restart);
            _raceBtn = Btn(list, "RACE VS AI", BtnStyle.Secondary, RaceVsAi);
            Btn(list, "CHANGE BOAT / VENUE", BtnStyle.Secondary, ChangeBoatVenue);
            Btn(list, "SETTINGS", BtnStyle.Secondary, () => ShowSettings(true));
            _quitBtn = Btn(list, "QUIT TO DESKTOP", BtnStyle.Ghost, QuitPressed); _quitLabel = _quitBtn.label;
        }

        // the carousel layout: title, the boat row (the menu's own FleetUI), then the buttons two to a row
        void BuildMainWithCarousel(Transform card)
        {
            const float W = 760f, Pad = 40f, StageH = 230f;
            var main = UIKit.Rect("Main", card); UIKit.Stretch(main); _mainGroup = UIKit.Group(main);
            var title = UIKit.Label(main, "PAUSED", 34, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.Center, 10f, "Title");
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -40), new Vector2(500, 48));
            var sub = UIKit.Eyebrow(main, _testMode ? "Test / Look-Dev  ·  pick a boat to swap it live" : "Pick a boat to swap it live, right where you are",
                UIKit.TextFaint, 13, TextAlignmentOptions.Center);
            UIKit.Place(sub.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -84), new Vector2(660, 20));

            var holder = UIKit.Rect("Fleet", main); SiteKit.At(holder, Pad, 112, W - 2 * Pad, 10);
            _fleetUi = FleetUI.Build(holder, W - 2 * Pad, StageH, _fleetStage, _fleet, BoatPicked);
            _fleetUi.Gate = _overlay;
            holder.sizeDelta = new Vector2(W - 2 * Pad, _fleetUi.Height);
            float h = 112 + _fleetUi.Height + 16;

            // the commit button: shown only while the carousel is on a boat other than the one being sailed
            var sw = UIKit.Rect("SwitchRow", main); SiteKit.At(sw, Pad, h, W - 2 * Pad, 60);
            _switchBtn = Btn(sw, "SWITCH BOAT", BtnStyle.Primary, SwitchBoat); _switchLabel = _switchBtn.label;
            ((RectTransform)_switchBtn.transform).sizeDelta = new Vector2(W - 2 * Pad, 60);
            h += 60 + 12;
            RefreshSwitch();

            // Race vs AI in Normal mode and the Test / Look-Dev switch, in every build
            bool race = !_testMode && RaceVsAiOverride != null, modeSwitch = true;   // Test / Look-Dev stays in every build (dev tool)
            int count = 4 + (race ? 1 : 0) + (modeSwitch ? 1 : 0) + (_testMode ? 0 : 2), rows = (count + 1) / 2;
            float listH = rows * 60 + (rows - 1) * 12;
            var list = UIKit.Rect("Buttons", main); SiteKit.At(list, Pad, h, W - 2 * Pad, listH);
            var grid = list.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2((W - 2 * Pad - 14) / 2f, 60); grid.spacing = new Vector2(14, 12);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 2;
            Btn(list, "RESUME", BtnStyle.Primary, Close);
            if (race) _raceBtn = Btn(list, "RACE VS AI", BtnStyle.Secondary, RaceVsAi);
            if (!_testMode) Btn(list, "HOW TO SAIL", BtnStyle.Secondary, HowToSail);
            if (modeSwitch) Btn(list, _testMode ? "SWITCH TO NORMAL MODE" : "SWITCH TO TEST MODE", BtnStyle.Secondary, ModeSwitch);
            Btn(list, "SETTINGS", BtnStyle.Secondary, () => ShowSettings(true));
            Btn(list, "MAIN MENU", BtnStyle.Secondary, ChangeBoatVenue);
            if (!_testMode) Btn(list, "RESTART", BtnStyle.Ghost, Restart);
            _quitBtn = Btn(list, "QUIT TO DESKTOP", BtnStyle.Ghost, QuitPressed); _quitLabel = _quitBtn.label;
            _card.sizeDelta = new Vector2(W, h + listH + 40);
        }

        UIButtonFx Btn(Transform parent, string text, BtnStyle style, UnityAction a)
        {
            var fx = UIKit.Button(parent, "Btn_" + text, text, style, new Vector2(480, Carousel ? 60 : 68), a, Carousel ? 17 : 20);
            return fx;
        }

        void BuildSettings(Transform card)
        {
            var s = UIKit.Rect("Settings", card); UIKit.Stretch(s); _settingsGroup = UIKit.Group(s);
            var title = UIKit.Label(s, "SETTINGS", 30, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.TopLeft, 6f, "Title");
            UIKit.Place(title.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(44, -36), new Vector2(300, 40));
            var back = UIKit.Button(s, "Back", "BACK", BtnStyle.Ghost, new Vector2(110, 44), () => ShowSettings(false), 15);
            UIKit.Place((RectTransform)back.transform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-36, -34), new Vector2(110, 44));
            var host = UIKit.Rect("Form", s); UIKit.Stretch(host, 44, 100, 44, 28);
            SettingsPanelView.Build(host);
        }
    }
}
