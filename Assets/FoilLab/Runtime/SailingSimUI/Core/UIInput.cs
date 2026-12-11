// UIInput.cs - the handful of inputs the UI polls, behind one tiny wrapper so the rest of the code does not care
// whether the project uses the Input System package or the legacy Input Manager.
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace SailingSim.UI
{
    public enum UIKey { Escape, H, F1, F2, Left, Right, Enter }

    public static class UIInput
    {
#if ENABLE_INPUT_SYSTEM
        public static bool WasPressed(UIKey k)
        {
            var kb = Keyboard.current; if (kb == null) return false;
            switch (k)
            {
                case UIKey.Escape: return kb.escapeKey.wasPressedThisFrame;
                case UIKey.H: return kb.hKey.wasPressedThisFrame;
                case UIKey.F1: return kb.f1Key.wasPressedThisFrame;
                case UIKey.F2: return kb.f2Key.wasPressedThisFrame;
                case UIKey.Left: return kb.leftArrowKey.wasPressedThisFrame;
                case UIKey.Right: return kb.rightArrowKey.wasPressedThisFrame;
                case UIKey.Enter: return kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
            }
            return false;
        }
        public static bool PointerPressedThisFrame => Pointer.current != null && Pointer.current.press.wasPressedThisFrame;
        public static bool PointerHeld => Pointer.current != null && Pointer.current.press.isPressed;
        public static Vector2 PointerDelta => Pointer.current != null ? Pointer.current.delta.ReadValue() : Vector2.zero;
        public static float Scroll => Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
#else
        public static bool WasPressed(UIKey k)
        {
            switch (k)
            {
                case UIKey.Escape: return Input.GetKeyDown(KeyCode.Escape);
                case UIKey.H: return Input.GetKeyDown(KeyCode.H);
                case UIKey.F1: return Input.GetKeyDown(KeyCode.F1);
                case UIKey.F2: return Input.GetKeyDown(KeyCode.F2);
                case UIKey.Left: return Input.GetKeyDown(KeyCode.LeftArrow);
                case UIKey.Right: return Input.GetKeyDown(KeyCode.RightArrow);
                case UIKey.Enter: return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            }
            return false;
        }
        static Vector3 _last;
        public static bool PointerPressedThisFrame => Input.GetMouseButtonDown(0);
        public static bool PointerHeld => Input.GetMouseButton(0);
        public static Vector2 PointerDelta { get { var d = Input.mousePosition - _last; _last = Input.mousePosition; return Input.GetMouseButton(0) ? (Vector2)d : Vector2.zero; } }
        public static float Scroll => Input.mouseScrollDelta.y;
#endif

        public static bool PointerOverUI => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        /// <summary>Make sure the scene has an EventSystem with the right input module for the active input backend.</summary>
        public static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            go.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
        }
    }
}
