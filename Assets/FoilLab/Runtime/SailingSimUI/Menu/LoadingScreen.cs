// LoadingScreen.cs - full-screen cover for a scene load: venue and boat name, a sailing tip, a moving bar.
// Show() puts the cover up, waits until it has been drawn (the scene loads are synchronous, so the cover is the last frame the old scene
// shows), then runs the load. The cover lives on across the load and stays up while the new scene builds its world, until frames come
// steadily again (8 in a row under 100 ms) or 25 s pass, then fades. Without it the menu froze for seconds and the first frames
// of the venue showed the city popping in.
using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public sealed class LoadingScreen : MonoBehaviour
    {
        static readonly string[] Tips =
        {
            "Sails can't push you straight into the wind. Head about 45° off it and zig-zag upwind.",
            "Ease the sail until its front edge just starts to flutter, then pull it back in a touch.",
            "Fast and flat beats pointing high. If you are slow, bear away a little and build speed.",
            "Capsized? Hold on. The crew rights the boat after a few seconds.",
            "Stuck on the shore or in irons? Backspace puts you back in open water.",
            "Watch the wind dial: the white wedge is where you can't sail.",
            "Hike out in a gust: crew weight to windward keeps the boat flat and fast.",
            "Race vs AI is in the pause menu. Cross the line just after the gun, not before.",
        };

        public static bool Active => _inst != null;
        static LoadingScreen _inst;

        Canvas _canvas; CanvasGroup _group; RectTransform _bar; TextMeshProUGUI _tip;
        bool _loaded; int _steady; float _since, _tipAt; int _tipIdx;

        /// <summary>Cover the screen, then run <paramref name="load"/> once the cover has been drawn.</summary>
        public static void Show(string title, string subtitle, Action load)
        {
            if (_inst != null) Destroy(_inst.gameObject);
            var go = new GameObject("LoadingScreen");
            DontDestroyOnLoad(go);
            _inst = go.AddComponent<LoadingScreen>();
            _inst.Build(title, subtitle);
            _inst.StartCoroutine(_inst.Run(load));
        }

        void Build(string title, string subtitle)
        {
            _canvas = UIKit.MakeCanvas("LoadingCanvas", 900);
            _canvas.transform.SetParent(transform, false);
            var root = UIKit.Rect("Root", _canvas.transform); UIKit.Stretch(root);
            _group = UIKit.Group(root); _group.blocksRaycasts = true;
            UIKit.Stretch(UIKit.Img(root, "Bg", null, SiteKit.Night, false, true).rectTransform);

            var eye = SiteKit.Caps(root, "Loading", 13, SiteKit.Accent, 0.18f, true);
            UIKit.Place(eye.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(120, 330), new Vector2(800, 24));
            var t = SiteKit.Text(root, title, 64, SiteKit.Ink, true);
            UIKit.Place(t.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(120, 240), new Vector2(1500, 84));
            var s = SiteKit.Text(root, subtitle ?? "", 24, SiteKit.Muted);
            UIKit.Place(s.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(120, 200), new Vector2(1500, 34));

            var track = UIKit.Img(root, "Track", null, SiteKit.Line);
            UIKit.Place(track.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(120, 170), new Vector2(520, 3));
            _bar = UIKit.Img(track.rectTransform, "Bar", null, SiteKit.Accent).rectTransform;
            _bar.anchorMin = new Vector2(0, 0); _bar.anchorMax = new Vector2(0, 1); _bar.pivot = new Vector2(0, 0.5f); _bar.sizeDelta = new Vector2(130, 0);

            _tipIdx = UnityEngine.Random.Range(0, Tips.Length);
            _tip = SiteKit.Text(root, "Tip  ·  " + Tips[_tipIdx], 20, SiteKit.Ink2);
            UIKit.Place(_tip.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(120, 100), new Vector2(1600, 30));
        }

        IEnumerator Run(Action load)
        {
            yield return null; yield return new WaitForEndOfFrame();   // the cover is on screen before the blocking load
            _tipAt = Time.unscaledTime + 6f;
            SceneManager.sceneLoaded += OnLoaded;
            try { load?.Invoke(); }
            catch (Exception e) { Debug.LogException(e); Close(); }
        }

        void OnLoaded(Scene s, LoadSceneMode m) { if (m == LoadSceneMode.Single) { _loaded = true; _steady = 0; _since = Time.unscaledTime; } }

        void Update()
        {
            float now = Time.unscaledTime;
            float p = Mathf.Repeat(now * 0.6f, 1f);   // a 130 px bar sliding across the 520 px track
            _bar.anchoredPosition = new Vector2(Mathf.Lerp(-130f, 520f, p), 0);
            if (_tip != null && now > _tipAt && _tipAt > 0) { _tipIdx = (_tipIdx + 1) % Tips.Length; _tip.text = "Tip  ·  " + Tips[_tipIdx]; _tipAt = now + 6f; }

            if (!_loaded) return;
            _steady = Time.unscaledDeltaTime < 0.1f ? _steady + 1 : 0;
            if (_steady >= 8 || now - _since > 25f) Close();
        }

        void Close()
        {
            if (_closing) return; _closing = true;
            SceneManager.sceneLoaded -= OnLoaded;
            StartCoroutine(FadeOut());
        }
        bool _closing;

        IEnumerator FadeOut()
        {
            _group.blocksRaycasts = false;
            for (float t = 0; t < 0.45f; t += Time.unscaledDeltaTime) { _group.alpha = 1f - t / 0.45f; yield return null; }
            Destroy(gameObject);
        }

        void OnDestroy() { SceneManager.sceneLoaded -= OnLoaded; if (_inst == this) _inst = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => _inst = null;
    }
}
