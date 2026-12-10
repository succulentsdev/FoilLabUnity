// UICanvasScaleFit.cs - keeps a 1920x1080 reference canvas sane on every aspect ratio: on 16:9 and wider the
// UI scales with screen HEIGHT (so ultrawide just reveals more width, anchored edges stay put); on narrower
// screens (16:10, 4:3) it scales with WIDTH so nothing is cut off.
using UnityEngine;
using UnityEngine.UI;

namespace SailingSim.UI
{
    [RequireComponent(typeof(CanvasScaler))]
    public sealed class UICanvasScaleFit : MonoBehaviour
    {
        CanvasScaler _scaler; int _w, _h;

        void OnEnable() { _scaler = GetComponent<CanvasScaler>(); Refit(); }
        void Update() { if (Screen.width != _w || Screen.height != _h) Refit(); }

        void Refit()
        {
            _w = Screen.width; _h = Screen.height;
            if (_scaler == null || _h <= 0) return;
            _scaler.matchWidthOrHeight = (float)_w / _h >= 16f / 9f - 0.01f ? 1f : 0f;
        }
    }
}
