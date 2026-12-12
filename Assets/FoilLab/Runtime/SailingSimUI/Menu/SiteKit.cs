// SiteKit.cs - foil-lab's web menu look (style.css tokens, menu.css / worldMap.css pieces) for the uGUI menus built in
// code: the colours, rounded boxes with a hairline border, cover-fit photos from StreamingAssets/menu, the CSS
// gradients as small generated textures, the selected tick, and a hover lift. Sizes are the site's CSS pixels on the
// 1920 × 1080 reference canvas.
using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public static class SiteKit
    {
        // style.css :root
        public static readonly Color Night = UIKit.Hex("#03060d"), Ink = UIKit.Hex("#EDE8DC"), Muted = UIKit.Hex("#8A929B"), Accent = UIKit.Hex("#E67E22"), Ok = UIKit.Hex("#7FB069");
        public static readonly Color Ink2 = A(Ink, 0.78f), Line = A(Ink, 0.12f), Line2 = A(Ink, 0.22f), AccentSoft = A(Accent, 0.16f), AccentLine = A(Accent, 0.6f);
        public static readonly Color OnAccent = UIKit.Hex("#1a0f05"), Deep = UIKit.Hex("#0b1525"), Panel = new Color(10 / 255f, 14 / 255f, 20 / 255f, 0.92f);
        public static Color A(Color c, float a) { c.a = a; return c; }

        // ------------------------------------------------------------------ text
        /// <summary>A label. mono: the site's Geist Mono role (eyebrows, small caps), drawn spaced and upper-case where the CSS is.</summary>
        public static TextMeshProUGUI Text(Transform parent, string text, float size, Color color, bool bold = false, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, float tracking = 0f, string name = "Text")
        {
            var t = UIKit.Label(parent, text, size, color, bold ? FontStyles.Bold : FontStyles.Normal, align, tracking, name);
            t.raycastTarget = false;
            return t;
        }
        public static TextMeshProUGUI Caps(Transform parent, string text, float size, Color color, float trackingEm = 0.1f, bool bold = false)
            => Text(parent, text.ToUpperInvariant(), size, color, bold, TextAlignmentOptions.MidlineLeft, trackingEm * 100f, "Caps");

        // ------------------------------------------------------------------ boxes
        /// <summary>A rounded box: fill plus a 1 px border (none when border.a is 0). Raycasts when it is a button.</summary>
        public static Image Box(Transform parent, string name, int radius, Color fill, Color border, bool raycast = false)
        {
            var img = UIKit.Img(parent, name, UIKit.RoundRect(radius), fill, true, raycast);
            if (border.a > 0) { var b = UIKit.Img(img.transform, "Border", RoundRectHair(radius), border, true); UIKit.Stretch(b.rectTransform); b.raycastTarget = false; }
            return img;
        }
        public static void SetBorder(Image box, Color c) { var b = box.transform.Find("Border"); if (b != null) b.GetComponent<Image>().color = c; }

        static readonly Dictionary<int, Sprite> _hair = new Dictionary<int, Sprite>();
        /// <summary>A 1 px rounded outline (UIKit's is 1.5 px).</summary>
        public static Sprite RoundRectHair(int r)
        {
            if (_hair.TryGetValue(r, out var s) && s != null) return s;
            int size = 2 * r + 2; float half = size / 2f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - half) - (half - r), qy = Mathf.Abs(y + 0.5f - half) - (half - r);
                    float d = Mathf.Sqrt(Mathf.Max(qx, 0) * Mathf.Max(qx, 0) + Mathf.Max(qy, 0) * Mathf.Max(qy, 0)) + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
                    float a = Mathf.Clamp01(0.5f - d) - Mathf.Clamp01(0.5f - (d + 1f));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255));
                }
            tex.SetPixels32(px); tex.Apply(false, true);
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
            s.hideFlags = HideFlags.HideAndDontSave;
            return _hair[r] = s;
        }

        /// <summary>Place a rect by its top-left corner inside a top-left anchored parent (CSS-like).</summary>
        public static RectTransform At(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y); rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        // ------------------------------------------------------------------ photos (StreamingAssets/menu)
        static readonly Dictionary<string, Texture2D> _photos = new Dictionary<string, Texture2D>();
        /// <summary>A StreamingAssets/menu picture. <paramref name="done"/> runs at once if it is loaded (always, off the web) and
        /// when the download finishes on WebGL; null if it is missing.</summary>
        public static void Photo(string file, Action<Texture2D> done)
        {
            if (string.IsNullOrEmpty(file)) { done(null); return; }
            if (_photos.TryGetValue(file, out var t) && t != null) { done(t); return; }
            MenuFiles.Fetch(file, bytes =>
            {
                if (_photos.TryGetValue(file, out var c) && c != null) { done(c); return; }
                if (bytes == null) { done(null); return; }
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = file, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                if (!tex.LoadImage(bytes)) { UnityEngine.Object.Destroy(tex); done(null); return; }
                _photos[file] = tex;
                done(tex);
            });
        }

        /// <summary>background-size: cover inside a rounded mask. Returns the mask rect; the image is its child "Img".</summary>
        public static RectTransform Cover(Transform parent, string name, string file, int radius, Color fallback)
        {
            var mask = UIKit.Img(parent, name, UIKit.RoundRect(radius), fallback, true);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var ri = UIKit.Rect("Img", mask.transform); UIKit.Stretch(ri);
            var raw = ri.gameObject.AddComponent<RawImage>(); raw.raycastTarget = false;
            raw.enabled = false;
            Photo(file, t => { if (raw != null) { raw.texture = t; raw.enabled = t != null; } });
            ri.gameObject.AddComponent<CoverFit>();
            return mask.rectTransform;
        }

        /// <summary>Keeps a RawImage's uvRect cropped to its rect's aspect (CSS background-size: cover, centred).</summary>
        public sealed class CoverFit : MonoBehaviour
        {
            RawImage _r; Vector2 _last; Texture _tex;
            void LateUpdate()
            {
                if (_r == null) _r = GetComponent<RawImage>();
                var s = ((RectTransform)transform).rect.size;
                if (_r.texture == null || (s == _last && _tex == _r.texture) || s.x <= 0 || s.y <= 0) return;
                _last = s; _tex = _r.texture;
                float ta = (float)_r.texture.width / _r.texture.height, ra = s.x / s.y;
                _r.uvRect = ra > ta ? new Rect(0, (1 - ta / ra) / 2, 1, ta / ra) : new Rect((1 - ra / ta) / 2, 0, ra / ta, 1);
            }
        }

        // ------------------------------------------------------------------ gradients (CSS backgrounds as textures)
        static readonly Dictionary<string, Texture2D> _grads = new Dictionary<string, Texture2D>();
        /// <summary>A generated texture, cached by key: f(u, v) with v = 0 at the TOP (CSS order).</summary>
        public static Texture2D Gradient(string key, int w, int h, Func<float, float, Color> f)
        {
            if (_grads.TryGetValue(key, out var t) && t != null) return t;
            t = new Texture2D(w, h, TextureFormat.RGBA32, false, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave, name = key };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = f((x + 0.5f) / w, 1f - (y + 0.5f) / h);
            t.SetPixels(px); t.Apply(false, true);
            return _grads[key] = t;
        }
        /// <summary>Colour stops (position, colour) sampled at p, sRGB lerp as browsers do.</summary>
        public static Color Stops(float p, params (float at, Color c)[] s)
        {
            if (p <= s[0].at) return s[0].c;
            for (int i = 1; i < s.Length; i++) if (p <= s[i].at) return Color.Lerp(s[i - 1].c, s[i].c, (p - s[i - 1].at) / Mathf.Max(1e-5f, s[i].at - s[i - 1].at));
            return s[s.Length - 1].c;
        }
        /// <summary>CSS radial-gradient(rx% ry% at cx% cy%, ...): the normalised elliptical distance at (u, v).</summary>
        public static float Radial(float u, float v, float rx, float ry, float cx, float cy, float aspect)
        {
            float dx = (u - cx) / rx, dy = (v - cy) / ry;   // radii are percentages of the box's own sides
            return Mathf.Sqrt(dx * dx + dy * dy);
        }
        public static RawImage Fill(Transform parent, string name, Texture tex)
        {
            var rt = UIKit.Rect(name, parent); UIKit.Stretch(rt);
            var r = rt.gameObject.AddComponent<RawImage>(); r.texture = tex; r.raycastTarget = false;
            return r;
        }

        /// <summary>.fm-screen's background: radial-gradient(120% 70% at 50% 115%, #1b2c3f, #0b1525 45%, #03060d).</summary>
        public static Texture2D ScreenBackground => Gradient("fm-screen", 192, 108, (u, v) =>
            Stops(Radial(u, v, 1.2f, 0.7f, 0.5f, 1.15f, 1f), (0f, UIKit.Hex("#1b2c3f")), (0.45f, UIKit.Hex("#0b1525")), (1f, UIKit.Hex("#03060d"))));

        // ------------------------------------------------------------------ the selected tick ([role=radio][aria-checked=true]::after)
        public static RectTransform Tick(Transform parent, float size = 22, float inset = 8)
        {
            var c = UIKit.Img(parent, "Tick", UIKit.Circle(), Accent);
            var rt = c.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1); rt.anchoredPosition = new Vector2(-inset, -inset); rt.sizeDelta = new Vector2(size, size);
            float k = size / 22f;
            Bar(rt, new Vector2(-3.2f, -0.6f) * k, 6.4f * k, 2.4f * k, -45f);
            Bar(rt, new Vector2(2.2f, 1.2f) * k, 10.4f * k, 2.4f * k, 50f);
            return rt;
        }
        static void Bar(RectTransform parent, Vector2 pos, float len, float th, float deg)
        {
            var b = UIKit.Img(parent, "Bar", UIKit.RoundRect(2), OnAccent, true);
            var rt = b.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = new Vector2(len, th); rt.localRotation = Quaternion.Euler(0, 0, deg);
        }

        /// <summary>A chevron icon (the site's back / forward arrow).</summary>
        public static RectTransform Arrow(Transform parent, int dir, float size, Color color) => UIKit.Chevron(parent, dir, size, color, 1.8f);

        /// <summary>A clickable rect: transparent graphic + Button, no colour transition.</summary>
        public static Button Clickable(GameObject go, Action onClick)
        {
            var g = go.GetComponent<Graphic>(); if (g == null) { var i = go.AddComponent<Image>(); i.color = UIKit.Clear; g = i; }
            g.raycastTarget = true;
            var b = go.AddComponent<Button>(); b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => onClick());
            return b;
        }

        /// <summary>Hover: lift a few px and/or scale a child (the title cards), plus an optional hover colour on a box.</summary>
        public sealed class Hover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            public float Lift; public RectTransform Zoom; public float ZoomTo = 1.05f; public Image Box; public Color Normal, Hot; public Image BorderImg; public Color BorderNormal, BorderHot;
            public bool UseColours;
            bool _in; float _t; Vector2 _base; bool _init;
            public void OnPointerEnter(PointerEventData e) => _in = true;
            public void OnPointerExit(PointerEventData e) => _in = false;
            public void Refresh(Color normal, Color hot, Color bn, Color bh) { Normal = normal; Hot = hot; BorderNormal = bn; BorderHot = bh; Apply(); }
            void Update()
            {
                float k = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 14f), t0 = _t;
                _t = Mathf.Lerp(_t, _in ? 1 : 0, k);
                if (Mathf.Abs(_t - t0) < 1e-4f && _init) return;
                Apply();
            }
            void Apply()
            {
                var rt = (RectTransform)transform;
                if (!_init) { _base = rt.anchoredPosition; _init = true; }
                if (Lift != 0) rt.anchoredPosition = _base + new Vector2(0, Lift * _t);
                if (Zoom != null) Zoom.localScale = Vector3.one * Mathf.Lerp(1, ZoomTo, _t);
                if (UseColours && Box != null) Box.color = Color.Lerp(Normal, Hot, _t);
                if (UseColours && BorderImg != null) BorderImg.color = Color.Lerp(BorderNormal, BorderHot, _t);
            }
        }
    }
}
