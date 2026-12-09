// FoilLabInput.cs — keyboard and mouse for the rig and the helm, through the Input System package when the project uses it
// (FOILLAB_INPUT_SYSTEM: the asmdef's version define for com.unity.inputsystem, plus ENABLE_INPUT_SYSTEM), else the legacy
// Input Manager. Keys are the web build's (app.js): W/A/S/D, Q/E, R/V, Z/X, G; M and Esc for the menu (menu.js).
using UnityEngine;
#if FOILLAB_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace FoilLab
{
    public static class FoilLabInput
    {
        public enum K { W, A, S, D, Q, E, R, V, Z, X, G, C, M, Esc }

#if FOILLAB_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        static Key Map(K k) => k switch { K.W => Key.W, K.A => Key.A, K.S => Key.S, K.D => Key.D, K.Q => Key.Q, K.E => Key.E, K.R => Key.R, K.V => Key.V, K.Z => Key.Z, K.X => Key.X, K.G => Key.G, K.C => Key.C, K.Esc => Key.Escape, _ => Key.M };
        // Abstract actions: each K is bound to a keyboard key and, when a gamepad is connected, to a pad control, side by side.
        // Pad: left stick = steer (A/D) and power (W/S); shoulders = Q/E; d-pad up/down = R/V, left/right = Z/X; north = C; start = M; select = Esc.
        const float Dead = 0.4f;
        static bool PadHeld(K k)
        {
            var g = Gamepad.current; if (g == null) return false;
            var ls = g.leftStick.ReadValue();
            switch (k)
            {
                case K.A: return ls.x < -Dead; case K.D: return ls.x > Dead;
                case K.W: return ls.y > Dead; case K.S: return ls.y < -Dead;
                case K.Q: return g.leftShoulder.isPressed; case K.E: return g.rightShoulder.isPressed;
                case K.R: return g.dpad.up.isPressed; case K.V: return g.dpad.down.isPressed;
                case K.Z: return g.dpad.left.isPressed; case K.X: return g.dpad.right.isPressed;
                case K.G: return g.buttonSouth.isPressed; case K.C: return g.buttonNorth.isPressed;
                case K.M: return g.startButton.isPressed; case K.Esc: return g.selectButton.isPressed;
            }
            return false;
        }
        static bool PadPressed(K k)
        {
            var g = Gamepad.current; if (g == null) return false;
            switch (k)
            {
                case K.G: return g.buttonSouth.wasPressedThisFrame; case K.C: return g.buttonNorth.wasPressedThisFrame;
                case K.M: return g.startButton.wasPressedThisFrame; case K.Esc: return g.selectButton.wasPressedThisFrame;
            }
            return false;
        }
        public static bool Held(K k) => (Keyboard.current != null && Keyboard.current[Map(k)].isPressed) || PadHeld(k);
        public static bool Pressed(K k) => (Keyboard.current != null && Keyboard.current[Map(k)].wasPressedThisFrame) || PadPressed(k);
        public static bool Dragging => (Mouse.current != null && Mouse.current.leftButton.isPressed) || (Gamepad.current != null && Gamepad.current.rightStick.ReadValue().sqrMagnitude > 0.09f);
        public static Vector2 MouseDelta => Mouse.current != null ? Mouse.current.delta.ReadValue() * 0.1f : (Gamepad.current != null ? Gamepad.current.rightStick.ReadValue() * 2f : Vector2.zero);   // ≈ legacy axis units
        public static float Scroll => Mouse.current != null ? Mouse.current.scroll.ReadValue().y / 120f : 0f;
#else
        static KeyCode Map(K k) => k switch { K.W => KeyCode.W, K.A => KeyCode.A, K.S => KeyCode.S, K.D => KeyCode.D, K.Q => KeyCode.Q, K.E => KeyCode.E, K.R => KeyCode.R, K.V => KeyCode.V, K.Z => KeyCode.Z, K.X => KeyCode.X, K.G => KeyCode.G, K.C => KeyCode.C, K.Esc => KeyCode.Escape, _ => KeyCode.M };
        public static bool Held(K k) => Input.GetKey(Map(k));
        public static bool Pressed(K k) => Input.GetKeyDown(Map(k));
        public static bool Dragging => Input.GetMouseButton(0);
        public static Vector2 MouseDelta => new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y"));
        public static float Scroll => Input.mouseScrollDelta.y;
#endif
    }
}
