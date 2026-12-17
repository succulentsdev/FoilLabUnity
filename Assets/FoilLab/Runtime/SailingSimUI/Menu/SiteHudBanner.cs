// SiteHudBanner.cs - the minimal top-centre route banner: venue / stage over the wind and phase line. It fades in when the
// host's text changes (and at start), holds ~6 s, fades out. Idle (hidden) it does nothing: Tick returns at the first line.
// Text is assigned only inside Show, i.e. when the host's strings changed.
using SailingSim.UI.Helm;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public sealed class SiteHudBanner
    {
        const float FadeIn = 0.35f, Hold = 6f, FadeOut = 0.6f, Slide = 10f, Top = 16f;
        readonly RectTransform _rt; readonly CanvasGroup _group; readonly TMP_Text _title, _detail; readonly HelmTheme _th;
        float _t0 = -1; bool _on;

        public SiteHudBanner(RectTransform canvasRoot, HelmTheme th)
        {
            _th = th;
            var plate = HelmKit.Panel(canvasRoot, "Banner", th, false, false, true);
            _rt = plate.rectTransform; _group = UIKit.Group(_rt); _group.alpha = 0; _group.blocksRaycasts = false; _group.interactable = false;
            _title = HelmKit.Text(_rt, "", HelmTextRole.Heading, th, th.Text, TextAlignmentOptions.Center, "Title"); _title.fontSize = 22;
            _detail = HelmKit.Text(_rt, "", HelmTextRole.Label, th, th.TextDim, TextAlignmentOptions.Center, "Detail"); _detail.fontSize = 12.5f;
            _rt.gameObject.SetActive(false);
        }

        /// <summary>Set the lines and (re)start the fade-in.</summary>
        public void Show(string title, string detail, float now)
        {
            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(detail)) return;
            string t = _th.CapsLabels && title != null ? title.ToUpperInvariant() : title ?? "", d = detail ?? "";
            _title.text = t; _detail.text = d;
            float w = Mathf.Max(260, Mathf.Max(Mathf.Ceil(_title.GetPreferredValues(t).x), Mathf.Ceil(_detail.GetPreferredValues(d).x)) + 56);
            bool two = d.Length > 0;
            float h = two ? 62 : 44;
            UIKit.Place(_rt, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -Top), new Vector2(w, h));
            SiteKit.At(_title.rectTransform, 0, two ? 8 : 0, w, two ? 28 : 44);
            SiteKit.At(_detail.rectTransform, 0, 36, w, two ? 18 : 0);
            _detail.gameObject.SetActive(two);
            // restart the fade from the current alpha so a change mid-hold does not pop
            _t0 = now - _group.alpha * FadeIn; _on = true;
            _rt.gameObject.SetActive(true);
        }

        public void Tick(float now)
        {
            if (!_on) return;
            float e = now - _t0, a;
            if (e < FadeIn) a = e / FadeIn;
            else if (e < FadeIn + Hold) a = 1;
            else if (e < FadeIn + Hold + FadeOut) a = 1 - (e - FadeIn - Hold) / FadeOut;
            else { _on = false; _group.alpha = 0; _rt.gameObject.SetActive(false); return; }
            if (a == _group.alpha) return;
            _group.alpha = a;
            float y = -Top + (1 - a) * Slide;   // drops into place while appearing, lifts away while leaving
            var p = _rt.anchoredPosition;
            if (p.y != y) _rt.anchoredPosition = new Vector2(p.x, y);
        }
    }
}
