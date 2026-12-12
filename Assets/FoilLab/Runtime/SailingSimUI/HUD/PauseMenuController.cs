// PauseMenuController.cs - Esc / the HUD pause button opens a dimmed overlay with a centred vertical menu:
// RESUME, RESTART, CHANGE BOAT / VENUE, SETTINGS (slides in the shared settings form), QUIT (two-step confirm).
// Freezes the game with Time.timeScale = 0 (UIAnimator runs on unscaled time, so the UI keeps animating).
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
            if (RestartOverride != null) { RestartOverride(); return; }
            if (onRestart.GetPersistentEventCount() > 0) { onRestart.Invoke(); UIAnimator.Fade(_overlay, 0f, 0.2f); }
            else SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void RaceVsAi() { Close(); RaceVsAiOverride?.Invoke(); }

        void ChangeBoatVenue()
        {
            RestoreTime(); IsOpen = false;
            if (ChangeBoatVenueOverride != null) { ChangeBoatVenueOverride(); return; }
            if (onChangeBoatVenue.GetPersistentEventCount() > 0) { onChangeBoatVenue.Invoke(); UIAnimator.Fade(_overlay, 0f, 0.2f); return; }
            if (Application.CanStreamedLevelBeLoaded(menuSceneName)) SceneManager.LoadScene(menuSceneName);
            else Debug.LogWarning("[Pause] Scene '" + menuSceneName + "' is not in Build Settings.");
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

        UIButtonFx Btn(Transform parent, string text, BtnStyle style, UnityAction a)
        {
            var fx = UIKit.Button(parent, "Btn_" + text, text, style, new Vector2(480, 68), a, 20);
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
