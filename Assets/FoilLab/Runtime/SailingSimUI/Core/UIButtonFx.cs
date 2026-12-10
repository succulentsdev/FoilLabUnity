// UIButtonFx.cs - hover / press / selected feedback for any uGUI button. Pairs with a UnityEngine.UI.Button
// (for onClick). Scale and colour are tweened through UIAnimator on unscaled time.
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SailingSim.UI
{
    [DisallowMultipleComponent]
    public sealed class UIButtonFx : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        public Graphic fill, border;
        public TMP_Text label;
        public Color fillNormal, fillHover, fillActive;
        public Color borderNormal, borderHover, borderActive;
        public Color textNormal, textHover, textActive;
        public float hoverScale = 1.035f, pressScale = 0.965f;

        float _hover, _press;
        bool _active, _over;

        public bool Active { get => _active; set { _active = value; Apply(); } }

        public void OnPointerEnter(PointerEventData e) { _over = true; Go(ref _hover, UIAnimator.ChHover, 1f, 0.14f); }
        public void OnPointerExit(PointerEventData e) { _over = false; Go(ref _hover, UIAnimator.ChHover, 0f, 0.2f); Go(ref _press, UIAnimator.ChPress, 0f, 0.12f); }
        public void OnPointerDown(PointerEventData e) { Go(ref _press, UIAnimator.ChPress, 1f, 0.06f); }
        public void OnPointerUp(PointerEventData e) { Go(ref _press, UIAnimator.ChPress, 0f, 0.18f, UIAnimator.Overshoot); }

        void Go(ref float field, int channel, float to, float dur, AnimationCurve curve = null)
        {
            var btn = GetComponent<Button>();
            if (btn != null && !btn.IsInteractable()) to = 0f;
            float from = field;
            bool isHover = channel == UIAnimator.ChHover;
            UIAnimator.Value(this, channel, from, to, dur, v => { if (isHover) _hover = v; else _press = v; Apply(); }, curve);
        }

        void OnEnable() { _hover = _press = 0f; Apply(); }
        void OnDisable() { UIAnimator.Cancel(this, UIAnimator.ChHover); UIAnimator.Cancel(this, UIAnimator.ChPress); _hover = _press = 0f; transform.localScale = Vector3.one; }

        public void Apply()
        {
            float h = Mathf.Clamp01(_hover);
            Color f = _active ? fillActive : fillNormal, fh = _active ? Color.Lerp(fillActive, fillHover, 0.35f) : fillHover;
            Color b = _active ? borderActive : borderNormal, bh = _active ? borderActive : borderHover;
            Color t = _active ? textActive : textNormal, th = _active ? textActive : textHover;
            if (fill != null) fill.color = Color.Lerp(f, fh, h);
            if (border != null) border.color = Color.Lerp(b, bh, h);
            if (label != null) label.color = Color.Lerp(t, th, h);
            float s = 1f + (hoverScale - 1f) * h + (pressScale - hoverScale) * Mathf.Clamp01(_press) * (_over ? 1f : 0.5f);
            transform.localScale = new Vector3(s, s, 1f);
        }
    }
}
