// FleetCarouselUI.cs - the menu's side of the 3D boat carousel (foil-lab boatCarousel.js): the stage's texture in a
// panel along the bottom, the caption ("Group · i of N", name, "class · LOA m long"), ‹ › buttons and the strip of
// size groups. Drag scrolls the row with inertia and settles on the nearest boat; a tap picks the boat under it; the
// wheel steps. The stage (IFleetStage) renders; this only turns input into a look-at index and a pick.
using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SailingSim.UI
{
    public sealed class FleetCarouselUI : MonoBehaviour, IPointerDownHandler, IDragHandler, IEndDragHandler, IPointerClickHandler, IScrollHandler
    {
        // boatCarousel.js GROUPS: by length overall
        static readonly (string name, float maxLoa)[] Groups =
        {
            ("Dinghies and beach cats", 5.6f), ("Sportboats and small foilers", 12f), ("Grand prix racers", 25f), ("Maxis", float.PositiveInfinity),
        };
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public CanvasGroup Group { get; private set; }
        IFleetStage _stage; BoatProfileSO[] _boats; Action<int> _pick; Action<int> _step;
        RawImage _img; RectTransform _view; TMP_Text _eyebrow, _name, _sub;
        UIButtonFx[] _groupBtns; int[] _groupOf; int _index;
        bool _dragging, _dragged; float _pos, _vel, _lastDragT;
        Canvas _canvas;

        public static FleetCarouselUI Build(RectTransform parent, IFleetStage stage, BoatProfileSO[] boats, Action<int> pick, Action<int> step)
        {
            var root = UIKit.Rect("FleetCarousel", parent);
            root.anchorMin = new Vector2(0, 0); root.anchorMax = new Vector2(1, 0); root.pivot = new Vector2(0.5f, 0);
            root.offsetMin = new Vector2(72, 40); root.offsetMax = new Vector2(-72, 40 + 300);
            var ui = root.gameObject.AddComponent<FleetCarouselUI>();
            ui._stage = stage; ui._boats = boats; ui._pick = pick; ui._step = step;
            ui.Group = UIKit.Group(root);
            ui.Make(root);
            return ui;
        }

        void Make(RectTransform root)
        {
            var panel = UIKit.Panel(root, "Panel", 22, UIKit.GlassSolid); UIKit.Stretch(panel);
            _view = UIKit.Rect("Stage", panel); UIKit.Stretch(_view, 3, 3, 3, 3);
            _view.gameObject.AddComponent<RectMask2D>();
            _img = _view.gameObject.AddComponent<RawImage>(); _img.color = Color.white; _img.raycastTarget = true;

            // caption, top left (the site's)
            var cap = UIKit.Rect("Caption", panel);
            UIKit.Place(cap, new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -18), new Vector2(720, 110));
            UIKit.VStack(cap, 2);
            _eyebrow = UIKit.Eyebrow(cap, "", UIKit.Accent, 14); UIKit.Size(_eyebrow.rectTransform, -1, 20); _eyebrow.raycastTarget = false;
            _name = UIKit.Label(cap, "", 40, UIKit.Text, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, 0.5f, "Name"); UIKit.Size(_name.rectTransform, -1, 48); _name.raycastTarget = false;
            _sub = UIKit.Label(cap, "", 18, UIKit.TextDim, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, 0.3f, "Sub"); UIKit.Size(_sub.rectTransform, -1, 24); _sub.raycastTarget = false;

            var left = UIKit.ChevronButton(panel, "Prev", -1, 52, () => _step(-1));
            UIKit.Place((RectTransform)left.transform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, -10), new Vector2(52, 52));
            var right = UIKit.ChevronButton(panel, "Next", 1, 52, () => _step(1));
            UIKit.Place((RectTransform)right.transform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-14, -10), new Vector2(52, 52));

            // the size groups along the bottom: the current one lit, a click jumps to its first boat
            _groupOf = new int[_boats.Length];
            for (int i = 0; i < _boats.Length; i++) _groupOf[i] = GroupOf(_boats[i]);
            var strip = UIKit.Rect("Groups", panel);
            UIKit.Place(strip, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(1100, 34));
            UIKit.HStack(strip, 10, TextAnchor.MiddleCenter);
            _groupBtns = new UIButtonFx[Groups.Length];
            for (int g = 0; g < Groups.Length; g++)
            {
                int first = Array.IndexOf(_groupOf, g), gi = g;
                var fx = UIKit.Button(strip, "Group_" + g, Groups[g].name.ToUpperInvariant(), BtnStyle.Ghost, new Vector2(250, 34), () => { if (first >= 0) _pick(first); }, 13, 17);
                UIKit.Size((RectTransform)fx.transform, 250, 34);
                fx.gameObject.SetActive(first >= 0);
                _groupBtns[g] = fx;
            }
        }

        static int GroupOf(BoatProfileSO b)
        {
            float loa = b != null ? b.lengthMeters : 0;
            for (int g = 0; g < Groups.Length; g++) if (loa <= Groups[g].maxLoa) return g;
            return Groups.Length - 1;
        }

        /// <summary>The menu picked a boat: caption, group strip, and the camera eases there.</summary>
        public void Select(int i, bool instant)
        {
            _index = i; _pos = i; _vel = 0;
            _stage.LookAt(i, instant);
            var b = _boats[i]; int g = _groupOf[i];
            int inGroup = 0, ofGroup = 0; for (int k = 0; k < _boats.Length; k++) if (_groupOf[k] == g) { ofGroup++; if (k <= i) inGroup++; }
            _eyebrow.text = $"{Groups[g].name.ToUpperInvariant()}  ·  {i + 1} OF {_boats.Length}";
            _name.text = b.DisplayName.ToUpperInvariant();
            _sub.text = $"{b.className}  ·  {b.lengthMeters.ToString("0.#", Inv)} m long";
            for (int k = 0; k < _groupBtns.Length; k++) _groupBtns[k].Active = k == g;
        }

        void LateUpdate()
        {
            bool shown = Group.alpha > 0.01f && gameObject.activeInHierarchy;
            _stage.Visible = shown;
            if (!shown) return;
            if (_canvas == null) _canvas = GetComponentInParent<Canvas>();
            float sf = _canvas != null ? _canvas.scaleFactor : 1f;
            var r = _view.rect;
            _stage.SetViewport(Mathf.RoundToInt(r.width * sf), Mathf.RoundToInt(r.height * sf));
            if (_img.texture != _stage.Texture) _img.texture = _stage.Texture;

            // inertia after a fling, then settle on the nearest boat
            if (!_dragging && _dragged)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                _pos = Mathf.Clamp(_pos + _vel * dt, 0, _boats.Length - 1);
                _vel *= Mathf.Exp(-dt * 4f);
                _stage.LookAt(_pos, true);
                if (Mathf.Abs(_vel) < 0.6f) { _dragged = false; int k = Mathf.Clamp(Mathf.RoundToInt(_pos), 0, _boats.Length - 1); if (k != _index) _pick(k); else _stage.LookAt(k, false); }
            }
        }

        public void OnPointerDown(PointerEventData e) { _dragging = false; _vel = 0; }

        public void OnDrag(PointerEventData e)
        {
            if (!_dragging) { _dragging = true; _dragged = true; _pos = _index; }
            float ppb = Mathf.Max(40f, _stage.PixelsPerBoat);
            float d = -e.delta.x / ppb, dt = Mathf.Max(Time.unscaledDeltaTime, 0.001f);
            _pos = Mathf.Clamp(_pos + d, -0.3f, _boats.Length - 0.7f);
            _vel = Mathf.Lerp(_vel, d / dt, 0.5f); _lastDragT = Time.unscaledTime;
            _stage.LookAt(_pos, true);
        }

        public void OnEndDrag(PointerEventData e) { _dragging = false; if (Time.unscaledTime - _lastDragT > 0.08f) _vel = 0; }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging || _dragged) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_view, e.position, e.pressEventCamera, out var lp)) return;
            var r = _view.rect; var uv = new Vector2((lp.x - r.xMin) / r.width, (lp.y - r.yMin) / r.height);
            int k = _stage.Pick(uv);
            if (k >= 0 && k != _index) _pick(k);
        }

        public void OnScroll(PointerEventData e) { if (Mathf.Abs(e.scrollDelta.y) > 0.01f) _step(e.scrollDelta.y > 0 ? -1 : 1); }
    }
}
