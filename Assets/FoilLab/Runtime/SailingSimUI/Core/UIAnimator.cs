// UIAnimator.cs - dependency-free tweening for uGUI: coroutines + AnimationCurves, unscaled time (so it keeps
// working while the game is paused). Every tween is keyed by (owner, channel): starting a new one on the same
// channel replaces the old one, so rapid hover/clicks never fight each other.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public static class UIAnimator
    {
        // ---- curves ----------------------------------------------------------------------------------------
        public static readonly AnimationCurve EaseOut = new AnimationCurve(new Keyframe(0, 0, 0, 2f), new Keyframe(1, 1, 0, 0));
        public static readonly AnimationCurve EaseInOut = AnimationCurve.EaseInOut(0, 0, 1, 1);
        public static readonly AnimationCurve EaseIn = new AnimationCurve(new Keyframe(0, 0, 0, 0), new Keyframe(1, 1, 2f, 0));
        /// <summary>Overshoots ~6% then settles - for pop-ins and selection bounces.</summary>
        public static readonly AnimationCurve Overshoot = new AnimationCurve(new Keyframe(0, 0, 0, 0), new Keyframe(0.62f, 1.06f, 0, 0), new Keyframe(1, 1, 0, 0));
        public static readonly AnimationCurve Linear = AnimationCurve.Linear(0, 0, 1, 1);

        // ---- channels (one running tween per owner+channel) ------------------------------------------------
        public const int ChFade = 1, ChSlide = 2, ChScale = 3, ChColor = 4, ChHover = 5, ChPress = 6, ChValue = 7, ChUser = 100;

        sealed class Host : MonoBehaviour { }
        static Host _host;
        static readonly Dictionary<(int, int), Coroutine> _running = new Dictionary<(int, int), Coroutine>();
        static readonly Dictionary<int, Vector2> _rest = new Dictionary<int, Vector2>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _host = null; _running.Clear(); _rest.Clear(); }

        static Host H
        {
            get
            {
                if (_host == null)
                {
                    var go = new GameObject("[UIAnimator]") { hideFlags = HideFlags.HideAndDontSave };
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _host = go.AddComponent<Host>();
                }
                return _host;
            }
        }

        // ---- core ------------------------------------------------------------------------------------------
        /// <summary>Run step(0..1 curved) over duration. Replaces any tween on the same owner+channel.</summary>
        public static void Run(UnityEngine.Object owner, int channel, float duration, Action<float> step,
                               AnimationCurve curve = null, Action done = null, float delay = 0f)
        {
            var key = (owner != null ? owner.GetInstanceID() : 0, channel);
            if (_running.TryGetValue(key, out var old) && old != null) H.StopCoroutine(old);
            _running[key] = H.StartCoroutine(Routine(owner, duration, step, curve ?? EaseOut, done, delay));
        }

        public static void Cancel(UnityEngine.Object owner, int channel)
        {
            var key = (owner != null ? owner.GetInstanceID() : 0, channel);
            if (_running.TryGetValue(key, out var c) && c != null && _host != null) _host.StopCoroutine(c);
            _running.Remove(key);
        }

        static IEnumerator Routine(UnityEngine.Object owner, float duration, Action<float> step, AnimationCurve curve, Action done, float delay)
        {
            bool tracked = owner != null;
            if (delay > 0f)
            {
                float until = Time.unscaledTime + delay;
                while (Time.unscaledTime < until) { if (tracked && owner == null) yield break; yield return null; }
            }
            float t = 0f;
            while (t < 1f)
            {
                if (tracked && owner == null) yield break;
                t += Time.unscaledDeltaTime / Mathf.Max(0.0001f, duration);
                step(curve.Evaluate(Mathf.Clamp01(t)));
                yield return null;
            }
            if (tracked && owner == null) yield break;
            done?.Invoke();
        }

        /// <summary>Tween a float from a to b (unclamped, so Overshoot curves work).</summary>
        public static void Value(UnityEngine.Object owner, int channel, float from, float to, float duration, Action<float> apply,
                                 AnimationCurve curve = null, Action done = null, float delay = 0f)
        {
            Run(owner, channel, duration, k => apply(Mathf.LerpUnclamped(from, to, k)), curve, done, delay);
        }

        // ---- CanvasGroup / RectTransform helpers -----------------------------------------------------------
        public static void Fade(CanvasGroup g, float to, float duration = 0.25f, float delay = 0f, Action done = null, AnimationCurve curve = null)
        {
            if (g == null) return;
            if (to > 0.01f) g.gameObject.SetActive(true);
            g.blocksRaycasts = to > 0.5f; g.interactable = to > 0.5f;   // never clickable while fading out
            float from = g.alpha;
            Value(g, ChFade, from, to, duration, a => g.alpha = a, curve ?? EaseInOut, () =>
            {
                if (to <= 0.01f) g.gameObject.SetActive(false);
                done?.Invoke();
            }, delay);
        }

        public static void Slide(RectTransform rt, Vector2 from, Vector2 to, float duration = 0.4f, float delay = 0f, AnimationCurve curve = null, Action done = null)
        {
            if (rt == null) return;
            Run(rt, ChSlide, duration, k => rt.anchoredPosition = Vector2.LerpUnclamped(from, to, k), curve ?? EaseOut, done, delay);
        }

        public static void ScaleTo(Transform t, float to, float duration = 0.15f, AnimationCurve curve = null, float delay = 0f)
        {
            if (t == null) return;
            float from = t.localScale.x;
            Value(t, ChScale, from, to, duration, s => t.localScale = new Vector3(s, s, 1f), curve ?? EaseOut, null, delay);
        }

        public static void ColorTo(Graphic g, Color to, float duration = 0.15f)
        {
            if (g == null) return;
            Color from = g.color;
            Run(g, ChColor, duration, k => g.color = Color.LerpUnclamped(from, to, k), EaseOut);
        }

        // ---- panel presentation: fade + slide in/out from a rest position ----------------------------------
        /// <summary>Show a panel: fade in while sliding from (rest + slideOffset) to its rest position.</summary>
        public static void Present(CanvasGroup g, Vector2 slideOffset, float duration = 0.45f, float delay = 0f)
        {
            if (g == null) return;
            var rt = (RectTransform)g.transform;
            int id = rt.GetInstanceID();
            if (!_rest.ContainsKey(id)) _rest[id] = rt.anchoredPosition;
            Vector2 rest = _rest[id];
            if (!g.gameObject.activeSelf) { g.alpha = 0f; rt.anchoredPosition = rest + slideOffset; }
            else if (g.alpha < 0.01f) rt.anchoredPosition = rest + slideOffset;
            g.gameObject.SetActive(true);
            Fade(g, 1f, duration * 0.8f, delay);
            Slide(rt, rt.anchoredPosition, rest, duration, delay, EaseOut);
        }

        /// <summary>Hide a panel: fade out while drifting by slideOffset, then deactivate and snap back to rest.</summary>
        public static void Dismiss(CanvasGroup g, Vector2 slideOffset, float duration = 0.25f, float delay = 0f)
        {
            if (g == null || !g.gameObject.activeSelf) return;
            var rt = (RectTransform)g.transform;
            int id = rt.GetInstanceID();
            if (!_rest.ContainsKey(id)) _rest[id] = rt.anchoredPosition;
            Vector2 rest = _rest[id];
            Fade(g, 0f, duration, delay, () => rt.anchoredPosition = rest);
            Slide(rt, rt.anchoredPosition, rest + slideOffset, duration, delay, EaseIn);
        }

        /// <summary>Instant show/hide with no animation (used for initial state).</summary>
        public static void SetVisible(CanvasGroup g, bool on)
        {
            if (g == null) return;
            Cancel(g, ChFade);
            g.alpha = on ? 1f : 0f; g.blocksRaycasts = on; g.interactable = on; g.gameObject.SetActive(on);
        }
    }
}
