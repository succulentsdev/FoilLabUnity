// HowToSailCard.cs - the "How to sail" card for someone who has never sailed: four short steps (read the wind dial, stay out of the red,
// steer and sheet, get out of irons / capsize) and the handful of keys that matter. It shows once, the first time a player is on the
// water (PlayerPrefs), and again from the pause menu. The game is paused while it is up; Enter, Space, Esc, gamepad A / B or the button
// close it. The pause menu checks IsOpen so the closing Esc does not open the pause menu on the same frame.
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SailingSim.UI
{
    public sealed class HowToSailCard : MonoBehaviour
    {
        const string SeenPref = "foillab.howto.seen";
        const float W = 860f, H = 640f;
        static HowToSailCard _open;
        static int _closedFrame = -1;

        /// <summary>True while the card is up, and on the frame it closed (that frame's Esc belongs to the card).</summary>
        public static bool IsOpen => _open != null || Time.frameCount == _closedFrame;

        /// <summary>The first time a player is on the water only.</summary>
        public static void ShowFirstTime(Transform parent)
        {
            if (PlayerPrefs.GetInt(SeenPref, 0) != 0) return;
            Show(parent);
        }

        public static void Show(Transform parent)
        {
            if (_open != null) return;
            var go = new GameObject("HowToSail"); go.transform.SetParent(parent, false);
            _open = go.AddComponent<HowToSailCard>();
            _open.Build();
        }

        static readonly (string head, string body)[] Steps =
        {
            ("Read the wind", "The dial bottom-right shows where the wind comes from (orange arrow). Your boat is the white shape, bow up."),
            ("Stay out of the red", "You cannot sail straight into the wind. Inside the red wedge the sails flap and the boat stops. Fastest is across the wind (beam reach)."),
            ("Steer, then sheet", "Steer with A / D. On Full assists the crew trims the sails for you; Shift adds power, Ctrl eases off. Press 2 or 3 to trim yourself."),
            ("If you stop or tip over", "Stuck head to wind (\"in irons\")? Steer hard one way and hold it until the sails fill. If you capsize the crew rights the boat in a few seconds. Backspace resets you in open water."),
        };

        static readonly (string action, string keys)[] Keys =
        {
            ("Steer", "A / D  ·  left stick"),
            ("Power up / ease off", "Shift / Ctrl  ·  triggers"),
            ("Small cats: sheets", "Shift / Ctrl + mouse wheel"),
            ("Autopilot on / off", "P  ·  pad X"),
            ("Assists: Full / Sport / Sim", "1 / 2 / 3"),
            ("Camera  ·  hide HUD", "C  ·  H"),
            ("Pause  ·  restart  ·  race vs AI", "Esc"),
            ("Stuck or aground: reset", "Backspace  ·  pad View"),
        };

        Canvas _canvas; float _prevScale = 1f;

        void Build()
        {
            _prevScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            UIInput.EnsureEventSystem();

            _canvas = UIKit.MakeCanvas("HowToSail Canvas", 120);
            _canvas.transform.SetParent(transform, false);
            var scrim = UIKit.Img(_canvas.transform, "Scrim", null, new Color(0.01f, 0.02f, 0.04f, 0.6f), false, true);
            UIKit.Stretch(scrim.rectTransform);

            var card = UIKit.Panel(_canvas.transform, "Card", 18, SiteKit.Panel);
            UIKit.Place(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(W, H));

            var eye = SiteKit.Caps(card, "First time on the water", 12, SiteKit.Accent, 0.14f, true);
            SiteKit.At(eye.rectTransform, 40, 32, 500, 18);
            var title = SiteKit.Text(card, "How to sail", 34, SiteKit.Ink, true);
            SiteKit.At(title.rectTransform, 40, 52, 600, 44);

            // four steps, two columns
            for (int i = 0; i < Steps.Length; i++)
            {
                float x = 40 + (i % 2) * 400, y = 116 + (i / 2) * 140;
                var n = SiteKit.Text(card, (i + 1).ToString(), 22, SiteKit.Accent, true);
                SiteKit.At(n.rectTransform, x, y, 24, 28);
                var h = SiteKit.Text(card, Steps[i].head, 18, SiteKit.Ink, true);
                SiteKit.At(h.rectTransform, x + 30, y, 340, 28);
                var b = SiteKit.Text(card, Steps[i].body, 14, SiteKit.Ink2, false, TextAlignmentOptions.TopLeft);
                b.enableWordWrapping = true;
                SiteKit.At(b.rectTransform, x + 30, y + 32, 340, 96);
            }

            // keys
            var rule = UIKit.Img(card, "Rule", null, SiteKit.Line); SiteKit.At(rule.rectTransform, 40, 404, W - 80, 1);
            for (int i = 0; i < Keys.Length; i++)
            {
                float x = 40 + (i % 2) * 400, y = 418 + (i / 2) * 34;
                var a = SiteKit.Text(card, Keys[i].action, 14, SiteKit.Muted);
                SiteKit.At(a.rectTransform, x, y, 190, 30);
                var k = SiteKit.Text(card, Keys[i].keys, 14, SiteKit.Ink, true, TextAlignmentOptions.MidlineRight);
                SiteKit.At(k.rectTransform, x + 190, y, 180, 30);
            }

            var btn = UIKit.Button(card, "Go", "LET'S SAIL", BtnStyle.Primary, new Vector2(240, 52), Close, 18);
            var rt = (RectTransform)btn.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f); rt.pivot = new Vector2(0.5f, 0f); rt.anchoredPosition = new Vector2(0, 28);
            var hint = SiteKit.Text(card, "Enter or Esc  ·  pause menu has this card again", 12, SiteKit.Muted, false, TextAlignmentOptions.Center);
            var hr = hint.rectTransform; hr.anchorMin = hr.anchorMax = new Vector2(0.5f, 0f); hr.pivot = new Vector2(0.5f, 0f);
            hr.anchoredPosition = new Vector2(0, 8); hr.sizeDelta = new Vector2(500, 18);
        }

        void Update()
        {
            bool close = UIInput.WasPressed(UIKey.Enter) || UIInput.WasPressed(UIKey.Escape);
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; if (kb != null && kb.spaceKey.wasPressedThisFrame) close = true;
            var pad = Gamepad.current; if (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame)) close = true;
#endif
            if (close) Close();
        }

        void Close()
        {
            if (_open != this) return;
            PlayerPrefs.SetInt(SeenPref, 1); PlayerPrefs.Save();
            _open = null; _closedFrame = Time.frameCount;
            Time.timeScale = _prevScale;
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (_open == this) { _open = null; Time.timeScale = _prevScale; }
            if (_canvas != null) Destroy(_canvas.gameObject);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _open = null; _closedFrame = -1; }
    }
}
