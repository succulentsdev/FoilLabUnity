// UIKit.cs - the design system in code: palette, procedurally generated rounded / ring / gradient sprites (so the
// UI needs zero art assets) and builders for every widget the menus and HUD use. See Docs/SailingSimUI.md for the
// visual spec. Change a colour here and the whole UI follows.
#pragma warning disable CS0618 // TMP enableWordWrapping
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public enum BtnStyle { Primary, Secondary, Ghost }

    public static class UIKit
    {
        // ------------------------------------------------------------------ palette
        public static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }
        public static Color A(Color c, float a) { c.a = a; return c; }

        public static readonly Color Navy = Hex("#070D18");
        public static readonly Color Glass = A(Hex("#0C1626"), 0.74f);
        public static readonly Color GlassHi = A(Hex("#172A44"), 0.88f);
        public static readonly Color GlassSolid = A(Hex("#0C1626"), 0.96f);
        public static readonly Color Border = new Color(1, 1, 1, 0.14f);
        public static readonly Color BorderHi = new Color(1, 1, 1, 0.30f);
        public static readonly Color Text = Hex("#F2F6FA");
        public static readonly Color TextDim = Hex("#8FA3BC");
        public static readonly Color TextFaint = Hex("#566B85");
        public static readonly Color Accent = Hex("#22D3EE");
        public static readonly Color AccentHi = Hex("#7BE8F8");
        public static readonly Color AccentDark = Hex("#042A33");
        public static readonly Color AccentSoft = A(Hex("#22D3EE"), 0.16f);
        public static readonly Color Warn = Hex("#FF8A3D");
        public static readonly Color Good = Hex("#3DDC97");
        public static readonly Color Danger = Hex("#FF5C6C");
        public static readonly Color Clear = new Color(0, 0, 0, 0);

        /// <summary>Optional brand font. Null = TMP default (Liberation Sans). Set from the controllers' Font field.</summary>
        public static TMP_FontAsset Font;

        static TMP_FontAsset _runtimeFont;
        /// <summary>The font every label uses: the assigned brand font, else TMP's default, else a font built at runtime from
        /// the OS (Segoe UI / Arial) - so the UI works even when "TMP Essential Resources" were never imported.</summary>
        public static TMP_FontAsset ResolvedFont
        {
            get
            {
                if (Font != null) return Font;
                if (_runtimeFont != null) return _runtimeFont;
                string[] families = { "Segoe UI", "Inter", "Helvetica Neue", "Arial", "Roboto", "DejaVu Sans" };
                foreach (var f in families)
                {
                    try { _runtimeFont = TMP_FontAsset.CreateFontAsset(f, "Regular"); } catch { _runtimeFont = null; }
                    if (_runtimeFont != null) break;
                }
                if (_runtimeFont == null)
                {
                    var legacy = Resources.GetBuiltinResource<UnityEngine.Font>("LegacyRuntime.ttf");
                    if (legacy != null) _runtimeFont = TMP_FontAsset.CreateFontAsset(legacy);
                }
                if (_runtimeFont != null) { _runtimeFont.name = "SailingSim Runtime Font"; _runtimeFont.hideFlags = HideFlags.HideAndDontSave; }
                return _runtimeFont;
            }
        }

        // ------------------------------------------------------------------ procedural sprites
        static readonly Dictionary<int, Sprite> _sprites = new Dictionary<int, Sprite>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _sprites.Clear(); Font = null; _runtimeFont = null; }

        static Sprite Make(int key, int w, int h, Func<int, int, float> alphaAt, Vector4 border, bool bilinear = true)
        {
            if (_sprites.TryGetValue(key, out var cached) && cached != null) return cached;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = bilinear ? FilterMode.Bilinear : FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(alphaAt(x, y)) * 255f));
            tex.SetPixels32(px); tex.Apply(false, true);
            var s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            s.hideFlags = HideFlags.HideAndDontSave;
            return _sprites[key] = s;
        }

        static float RoundBoxD(float px, float py, float half, float r)
        {
            float qx = Mathf.Abs(px - half) - (half - r), qy = Mathf.Abs(py - half) - (half - r);
            float ox = Mathf.Max(qx, 0), oy = Mathf.Max(qy, 0);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0) - r;
        }

        /// <summary>9-sliced anti-aliased rounded rectangle (fill).</summary>
        public static Sprite RoundRect(int r)
        {
            int size = 2 * r + 2; float half = size / 2f;
            return Make(1000 + r, size, size, (x, y) => 0.5f - RoundBoxD(x + 0.5f, y + 0.5f, half, r), new Vector4(r, r, r, r));
        }

        /// <summary>9-sliced rounded rectangle outline, ~1.5px.</summary>
        public static Sprite RoundRectBorder(int r)
        {
            int size = 2 * r + 2; float half = size / 2f; const float w = 1.5f;
            return Make(2000 + r, size, size, (x, y) =>
            {
                float d = RoundBoxD(x + 0.5f, y + 0.5f, half, r);
                return Mathf.Clamp01(0.5f - d) - Mathf.Clamp01(0.5f - (d + w));
            }, new Vector4(r, r, r, r));
        }

        public static Sprite Circle()
        {
            const int S = 256; const float R = S / 2f - 1f;
            return Make(1, S, S, (x, y) => 0.5f - (Mathf.Sqrt((x + 0.5f - S / 2f) * (x + 0.5f - S / 2f) + (y + 0.5f - S / 2f) * (y + 0.5f - S / 2f)) - R), Vector4.zero);
        }

        /// <summary>Ring sprite; use with Image.Type.Filled / Radial360 for arcs. thickness in 256px texels.</summary>
        public static Sprite Ring(int thickness = 6)
        {
            const int S = 256; const float R = S / 2f - 1f;
            return Make(3000 + thickness, S, S, (x, y) =>
            {
                float dx = x + 0.5f - S / 2f, dy = y + 0.5f - S / 2f, d = Mathf.Sqrt(dx * dx + dy * dy);
                return Mathf.Clamp01(0.5f - (d - R)) * Mathf.Clamp01(0.5f + (d - (R - thickness)));
            }, Vector4.zero);
        }

        /// <summary>Upward-pointing triangle (apex at top centre).</summary>
        public static Sprite Triangle()
        {
            const int S = 64;
            return Make(2, S, S, (x, y) =>
            {
                int hit = 0;
                for (int sy = 0; sy < 4; sy++)
                    for (int sx = 0; sx < 4; sx++)
                    {
                        float u = (x + (sx + 0.5f) / 4f) / S, v = (y + (sy + 0.5f) / 4f) / S;   // v=1 apex
                        if (Mathf.Abs(u - 0.5f) <= (1f - v) * 0.5f) hit++;
                    }
                return hit / 16f;
            }, Vector4.zero);
        }

        /// <summary>Vertical alpha gradient. opaqueAtTop: alpha 1 at the top edge fading to 0 at the bottom.</summary>
        public static Sprite Fade(bool opaqueAtTop)
        {
            const int H = 128;
            return Make(opaqueAtTop ? 3 : 4, 4, H, (x, y) =>
            {
                float t = y / (float)(H - 1); t = opaqueAtTop ? t : 1f - t;
                return t * t * (3f - 2f * t);     // smoothstep
            }, Vector4.zero);
        }

        // ------------------------------------------------------------------ rect helpers
        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = parent.gameObject.layer };
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            return rt;
        }

        public static RectTransform Stretch(RectTransform rt, float l = 0, float t = 0, float r = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        /// <summary>Anchor to a single point (anchor == pivot-aligned corner) with explicit size.</summary>
        public static RectTransform Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform StretchX(RectTransform rt, float y, float height, float padL = 0, float padR = 0, float pivotY = 0.5f)
        {
            rt.anchorMin = new Vector2(0, 0.5f); rt.anchorMax = new Vector2(1, 0.5f); rt.pivot = new Vector2(0.5f, pivotY);
            rt.offsetMin = new Vector2(padL, 0); rt.offsetMax = new Vector2(-padR, 0);
            rt.anchoredPosition = new Vector2((padL - padR) * 0.5f, y); rt.sizeDelta = new Vector2(-(padL + padR), height);
            return rt;
        }

        public static LayoutElement Size(RectTransform rt, float w = -1, float h = -1)
        {
            var le = rt.GetComponent<LayoutElement>(); if (le == null) le = rt.gameObject.AddComponent<LayoutElement>();
            if (w >= 0) { le.minWidth = w; le.preferredWidth = w; }
            if (h >= 0) { le.minHeight = h; le.preferredHeight = h; }
            return le;
        }

        public static VerticalLayoutGroup VStack(RectTransform rt, float spacing, int padL = 0, int padT = 0, int padR = 0, int padB = 0, TextAnchor align = TextAnchor.UpperLeft)
        {
            var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing; v.padding = new RectOffset(padL, padR, padT, padB); v.childAlignment = align;
            v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            return v;
        }

        public static HorizontalLayoutGroup HStack(RectTransform rt, float spacing, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing; h.childAlignment = align;
            h.childControlWidth = false; h.childControlHeight = false; h.childForceExpandWidth = false; h.childForceExpandHeight = false;
            return h;
        }

        // ------------------------------------------------------------------ graphics
        public static Image Img(Transform parent, string name, Sprite sprite, Color color, bool sliced = false, bool raycast = false)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite; img.color = color; img.raycastTarget = raycast;
            if (sliced && sprite != null) img.type = Image.Type.Sliced;
            return img;
        }

        /// <summary>Glass panel: translucent rounded fill plus a 1px border. Returns the panel rect.</summary>
        public static RectTransform Panel(Transform parent, string name, int radius = 22, Color? fill = null, bool border = true, bool raycast = true)
        {
            var img = Img(parent, name, RoundRect(radius), fill ?? Glass, true, raycast);
            if (border)
            {
                var b = Img(img.transform, "Border", RoundRectBorder(radius), Border, true);
                Stretch(b.rectTransform);
            }
            return img.rectTransform;
        }

        public static TextMeshProUGUI Label(Transform parent, string text, float size, Color color, FontStyles style = FontStyles.Normal,
                                            TextAlignmentOptions align = TextAlignmentOptions.Left, float spacing = 0f, string name = "Label")
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            var rf = ResolvedFont; if (rf != null) t.font = rf;
            t.text = text; t.fontSize = size; t.color = color; t.fontStyle = style; t.alignment = align; t.characterSpacing = spacing;
            t.raycastTarget = false; t.enableWordWrapping = false; t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        /// <summary>Small caps eyebrow label, e.g. "SPEED".</summary>
        public static TextMeshProUGUI Eyebrow(Transform parent, string text, Color? color = null, float size = 15, TextAlignmentOptions align = TextAlignmentOptions.Left)
            => Label(parent, text.ToUpperInvariant(), size, color ?? TextDim, FontStyles.Bold, align, 3.5f, "Eyebrow");

        public static RectTransform Divider(Transform parent, float height = 1)
        {
            var img = Img(parent, "Divider", null, new Color(1, 1, 1, 0.10f));
            Size(img.rectTransform, -1, height);
            return img.rectTransform;
        }

        /// <summary>Chevron drawn from two bars, so no font glyph is needed. dir: 1 = ">", -1 = "<", 0 = up, 2 = down.</summary>
        public static RectTransform Chevron(Transform parent, int dir, float size, Color color, float thickness = 4f)
        {
            var root = Rect("Chevron", parent); root.sizeDelta = new Vector2(size, size);
            float len = size * 0.62f, d = len * 0.3535f;           // arm half-extent on each axis at 45 degrees
            for (int i = 0; i < 2; i++)
            {
                var bar = Img(root, "Arm", RoundRect(2), color, true);
                bar.rectTransform.sizeDelta = new Vector2(len, thickness);
                bar.rectTransform.anchoredPosition = new Vector2(-d + d * 0.9f, i == 0 ? d : -d);   // tip near +x, centred in the box
                bar.rectTransform.localRotation = Quaternion.Euler(0, 0, i == 0 ? -45f : 45f);
            }
            root.localRotation = Quaternion.Euler(0, 0, dir > 0 ? 0f : dir < 0 ? 180f : dir == 0 ? 90f : -90f);
            return root;
        }

        // ------------------------------------------------------------------ canvas
        public static Canvas MakeCanvas(string name, int sortingOrder)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(UICanvasScaleFit));
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = sortingOrder;
            var s = go.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920, 1080);
            s.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            s.matchWidthOrHeight = 1f;
            return c;
        }

        public static CanvasGroup Group(RectTransform rt) { var g = rt.GetComponent<CanvasGroup>(); return g != null ? g : rt.gameObject.AddComponent<CanvasGroup>(); }

        // ------------------------------------------------------------------ buttons
        public static UIButtonFx Button(Transform parent, string name, string text, BtnStyle style, Vector2 size, UnityAction onClick,
                                        float fontSize = 20, int radius = -1)
        {
            if (radius < 0) radius = Mathf.RoundToInt(Mathf.Min(size.x, size.y) * 0.5f);
            var fill = Img(parent, name, RoundRect(radius), Clear, true, true);
            fill.rectTransform.sizeDelta = size;
            Size(fill.rectTransform, size.x, size.y);
            var b = fill.gameObject.AddComponent<Button>(); b.transition = Selectable.Transition.None; b.targetGraphic = fill;
            if (onClick != null) b.onClick.AddListener(onClick);
            var border = Img(fill.transform, "Border", RoundRectBorder(radius), Clear, true); Stretch(border.rectTransform);
            var label = Label(fill.transform, text, fontSize, Text, FontStyles.Bold, TextAlignmentOptions.Center, 2.5f);
            Stretch(label.rectTransform);

            var fx = fill.gameObject.AddComponent<UIButtonFx>();
            fx.fill = fill; fx.border = border; fx.label = label;
            switch (style)
            {
                case BtnStyle.Primary:
                    fx.fillNormal = Accent; fx.fillHover = AccentHi; fx.fillActive = Accent;
                    fx.borderNormal = fx.borderHover = fx.borderActive = Clear;
                    fx.textNormal = fx.textHover = fx.textActive = AccentDark; break;
                case BtnStyle.Secondary:
                    fx.fillNormal = Glass; fx.fillHover = GlassHi; fx.fillActive = AccentSoft;
                    fx.borderNormal = Border; fx.borderHover = BorderHi; fx.borderActive = Accent;
                    fx.textNormal = Text; fx.textHover = Text; fx.textActive = Accent; break;
                default:
                    fx.fillNormal = Clear; fx.fillHover = new Color(1, 1, 1, 0.07f); fx.fillActive = Clear;
                    fx.borderNormal = fx.borderHover = fx.borderActive = Clear;
                    fx.textNormal = TextDim; fx.textHover = Text; fx.textActive = Text; break;
            }
            fx.Apply();
            return fx;
        }

        /// <summary>Round glass button with a chevron (dir -1/+1) for carousels.</summary>
        public static UIButtonFx ChevronButton(Transform parent, string name, int dir, float size, UnityAction onClick)
        {
            var fx = Button(parent, name, "", BtnStyle.Secondary, new Vector2(size, size), onClick, 20, (int)(size / 2));
            var ch = Chevron(fx.transform, dir, size * 0.36f, Text, 3.5f);
            ch.anchoredPosition = new Vector2(dir * -1.5f, 0);
            return fx;
        }

        /// <summary>Arrow glyph for the SAIL button (right chevron in the button's text colour).</summary>
        public static void AddChevronToButton(UIButtonFx fx, float size, Vector2 pos, Color color)
        {
            var ch = Chevron(fx.transform, 1, size, color, 4f); ch.anchoredPosition = pos;
        }

        // ------------------------------------------------------------------ cover-cropped thumbnail
        /// <summary>Rounded thumbnail that crops (not stretches) the sprite; shows a tinted initials tile when sprite is null.</summary>
        public static RectTransform Thumbnail(Transform parent, Sprite sprite, string fallbackText, Color tint, int radius = 14)
        {
            var mask = Img(parent, "Thumb", RoundRect(radius), Color.white, true);
            var m = mask.gameObject.AddComponent<Mask>(); m.showMaskGraphic = false;
            if (sprite != null)
            {
                var pic = Img(mask.transform, "Pic", sprite, Color.white);
                Stretch(pic.rectTransform);
                var fit = pic.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = sprite.rect.width / Mathf.Max(1f, sprite.rect.height);
            }
            else
            {
                var bg = Img(mask.transform, "Placeholder", null, Color.Lerp(GlassHi, tint, 0.28f)); Stretch(bg.rectTransform);
                var g = Img(mask.transform, "Sheen", Fade(true), new Color(1, 1, 1, 0.07f)); Stretch(g.rectTransform);
                var init = Label(mask.transform, Initials(fallbackText), 44, new Color(1, 1, 1, 0.38f), FontStyles.Bold, TextAlignmentOptions.Center, 4f);
                Stretch(init.rectTransform);
            }
            return mask.rectTransform;
        }

        static string Initials(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "?";
            var parts = s.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
            string r = parts.Length == 1 ? parts[0].Substring(0, Mathf.Min(2, parts[0].Length)) : parts[0].Substring(0, 1) + parts[1].Substring(0, 1);
            return r.ToUpperInvariant();
        }

        // ------------------------------------------------------------------ chips
        public static RectTransform Chip(Transform parent, string text, Color textColor, Color? fill = null, float height = 28, float fontSize = 13)
        {
            var label = Label(parent, text, fontSize, textColor, FontStyles.Bold, TextAlignmentOptions.Center, 2f, "ChipText");
            label.ForceMeshUpdate();
            float w = label.preferredWidth + 24f;
            var rt = Panel(parent, "Chip", (int)(height / 2), fill ?? new Color(1, 1, 1, 0.07f), true, false);
            rt.sizeDelta = new Vector2(w, height); Size(rt, w, height);
            label.transform.SetParent(rt, false); Stretch(label.rectTransform);
            return rt;
        }

        // ------------------------------------------------------------------ stat bar
        public sealed class StatBar
        {
            public RectTransform root; public TMP_Text value; public RectTransform fill; float _v;
            readonly UnityEngine.Object _owner;
            public StatBar(UnityEngine.Object owner) { _owner = owner; }

            public void Set(float v01, string display, bool instant = false)
            {
                v01 = Mathf.Clamp01(v01); value.text = display;
                if (instant) { _v = v01; fill.anchorMax = new Vector2(v01, 1); return; }
                UIAnimator.Value(fill, UIAnimator.ChValue, _v, v01, 0.6f, x => { _v = x; fill.anchorMax = new Vector2(Mathf.Clamp01(x), 1); }, UIAnimator.EaseOut);
            }
        }

        public static StatBar MakeStatBar(Transform parent, string label, UnityEngine.Object owner, Color? fillColor = null)
        {
            var sb = new StatBar(owner);
            var row = Rect("Stat_" + label, parent); sb.root = row; Size(row, -1, 44);
            var l = Label(row, label.ToUpperInvariant(), 14, TextDim, FontStyles.Bold, TextAlignmentOptions.TopLeft, 3f);
            Place(l.rectTransform, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(240, 20));
            sb.value = Label(row, "", 17, Text, FontStyles.Bold, TextAlignmentOptions.TopRight, 0.5f, "Value");
            Place(sb.value.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, 2), new Vector2(200, 22));
            var track = Img(row, "Track", RoundRect(4), new Color(1, 1, 1, 0.09f), true);
            track.rectTransform.anchorMin = new Vector2(0, 0); track.rectTransform.anchorMax = new Vector2(1, 0);
            track.rectTransform.pivot = new Vector2(0.5f, 0f); track.rectTransform.anchoredPosition = new Vector2(0, 2); track.rectTransform.sizeDelta = new Vector2(0, 8);
            var f = Img(track.transform, "Fill", RoundRect(4), fillColor ?? Accent, true);
            sb.fill = f.rectTransform; sb.fill.anchorMin = Vector2.zero; sb.fill.anchorMax = new Vector2(0, 1); sb.fill.offsetMin = sb.fill.offsetMax = Vector2.zero;
            return sb;
        }

        // ------------------------------------------------------------------ slider row
        public sealed class SliderRow
        {
            public RectTransform root; public Slider slider; public TMP_Text valueText; public Func<float, string> fmt;
            public void Set(float v) { slider.SetValueWithoutNotify(v); valueText.text = fmt(v); }
        }

        public static SliderRow MakeSlider(Transform parent, string label, float min, float max, float value, Func<float, string> fmt,
                                           Action<float> onChange, bool whole = false)
        {
            var row = new SliderRow { fmt = fmt };
            var root = Rect("Slider_" + label, parent); row.root = root; Size(root, -1, 62);
            var l = Label(root, label.ToUpperInvariant(), 14, TextDim, FontStyles.Bold, TextAlignmentOptions.TopLeft, 3f);
            Place(l.rectTransform, new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(260, 20));
            row.valueText = Label(root, "", 18, Text, FontStyles.Bold, TextAlignmentOptions.TopRight, 0.5f, "Value");
            Place(row.valueText.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, 2), new Vector2(220, 24));

            var sRt = Rect("Slider", root);
            sRt.anchorMin = new Vector2(0, 0); sRt.anchorMax = new Vector2(1, 0); sRt.pivot = new Vector2(0.5f, 0);
            sRt.anchoredPosition = new Vector2(0, 2); sRt.sizeDelta = new Vector2(0, 30);
            var hit = sRt.gameObject.AddComponent<Image>(); hit.color = Clear;   // makes the whole row grabbable

            var bg = Img(sRt, "Track", RoundRect(3), new Color(1, 1, 1, 0.11f), true);
            bg.rectTransform.anchorMin = new Vector2(0, 0.5f); bg.rectTransform.anchorMax = new Vector2(1, 0.5f);
            bg.rectTransform.offsetMin = new Vector2(0, -3); bg.rectTransform.offsetMax = new Vector2(0, 3);

            var fillArea = Rect("Fill Area", sRt); Stretch(fillArea, 0, 0, 0, 0);
            fillArea.anchorMin = new Vector2(0, 0.5f); fillArea.anchorMax = new Vector2(1, 0.5f); fillArea.offsetMin = new Vector2(0, -3); fillArea.offsetMax = new Vector2(0, 3);
            var fill = Img(fillArea, "Fill", RoundRect(3), Accent, true);
            fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = new Vector2(0, 1); fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;

            var handleArea = Rect("Handle Slide Area", sRt); Stretch(handleArea, 11, 0, 11, 0);
            var handle = Img(handleArea, "Handle", Circle(), Text);
            handle.rectTransform.sizeDelta = new Vector2(22, 22);
            var ring = Img(handle.transform, "Ring", Ring(24), Accent); Stretch(ring.rectTransform);

            var s = sRt.gameObject.AddComponent<Slider>();
            s.fillRect = fill.rectTransform; s.handleRect = handle.rectTransform; s.targetGraphic = handle;
            s.direction = Slider.Direction.LeftToRight; s.minValue = min; s.maxValue = max; s.wholeNumbers = whole;
            s.transition = Selectable.Transition.None;
            s.SetValueWithoutNotify(value); row.valueText.text = fmt(value);
            s.onValueChanged.AddListener(v => { row.valueText.text = fmt(v); onChange?.Invoke(v); });
            row.slider = s;
            return row;
        }

        // ------------------------------------------------------------------ toggle & stepper rows
        public sealed class ToggleRow { public RectTransform root; public Action<bool> set; public void Set(bool on) => set(on); }

        public static ToggleRow MakeToggle(Transform parent, string label, bool value, Action<bool> onChange)
        {
            var tr = new ToggleRow();
            var root = Rect("Toggle_" + label, parent); tr.root = root; Size(root, -1, 46);
            var l = Label(root, label.ToUpperInvariant(), 14, TextDim, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, 3f);
            Stretch(l.rectTransform, 0, 0, 80, 0);
            var pill = Img(root, "Pill", RoundRect(15), Clear, true, true);
            Place(pill.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(56, 30));
            var pb = Img(pill.transform, "Border", RoundRectBorder(15), Border, true); Stretch(pb.rectTransform);
            var knob = Img(pill.transform, "Knob", Circle(), Text);
            knob.rectTransform.anchorMin = knob.rectTransform.anchorMax = new Vector2(0, 0.5f); knob.rectTransform.sizeDelta = new Vector2(22, 22);
            bool on = value;
            void Visual(float k)
            {
                knob.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(15f, 41f, k), 0);
                pill.color = Color.Lerp(new Color(1, 1, 1, 0.10f), Accent, Mathf.Clamp01(k));
                knob.color = Color.Lerp(Text, AccentDark, Mathf.Clamp01(k) * 0.9f);
            }
            Visual(on ? 1 : 0);
            var btn = pill.gameObject.AddComponent<Button>(); btn.transition = Selectable.Transition.None; btn.targetGraphic = pill;
            float cur = on ? 1 : 0;
            btn.onClick.AddListener(() =>
            {
                on = !on; float from = cur;
                UIAnimator.Value(pill, UIAnimator.ChValue, from, on ? 1 : 0, 0.2f, k => { cur = k; Visual(k); }, UIAnimator.Overshoot);
                onChange?.Invoke(on);
            });
            tr.set = v => { on = v; cur = v ? 1 : 0; Visual(cur); };
            return tr;
        }

        public sealed class StepperRow { public RectTransform root; public Action<int> set; public void Set(int i) => set(i); }

        public static StepperRow MakeStepper(Transform parent, string label, IList<string> options, int index, Action<int> onChange)
        {
            var sr = new StepperRow();
            var root = Rect("Stepper_" + label, parent); sr.root = root; Size(root, -1, 54);
            var l = Label(root, label.ToUpperInvariant(), 14, TextDim, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, 3f);
            Stretch(l.rectTransform, 0, 0, 260, 0);
            int cur = Mathf.Clamp(index, 0, Mathf.Max(0, options.Count - 1));
            var val = Label(root, "", 18, Text, FontStyles.Bold, TextAlignmentOptions.Center, 1f, "Value");
            Place(val.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-48, 0), new Vector2(150, 30));
            void Show() { val.text = options.Count > 0 ? options[cur].ToUpperInvariant() : "-"; }
            Show();
            var left = ChevronButton(root, "Prev", -1, 40, () => { if (options.Count == 0) return; cur = (cur - 1 + options.Count) % options.Count; Show(); onChange?.Invoke(cur); });
            Place((RectTransform)left.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-206, 0), new Vector2(40, 40));
            var right = ChevronButton(root, "Next", 1, 40, () => { if (options.Count == 0) return; cur = (cur + 1) % options.Count; Show(); onChange?.Invoke(cur); });
            Place((RectTransform)right.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(40, 40));
            sr.set = i => { cur = Mathf.Clamp(i, 0, Mathf.Max(0, options.Count - 1)); Show(); };
            return sr;
        }
    }
}
