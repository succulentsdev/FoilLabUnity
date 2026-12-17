// FoilLabInput.cs — keyboard and mouse for the rig and the helm, through the Input System package. Keys started as the web build's (app.js); the helm is now A/D steer, Shift/Ctrl power, [ ] trim (ManualHelm), and Tab / E walk the deck (DeckWalkController). R/V, Z/X, G; M and Esc for the menu (menu.js).
using UnityEngine;
using UnityEngine.InputSystem;

namespace FoilLab
{
    public static class FoilLabInput
    {
        public enum K { W, A, S, D, Q, E, R, V, Z, X, G, C, M, Esc, P }

        static Key Map(K k) => k switch { K.W => Key.W, K.A => Key.A, K.S => Key.S, K.D => Key.D, K.Q => Key.Q, K.E => Key.E, K.R => Key.R, K.V => Key.V, K.Z => Key.Z, K.X => Key.X, K.G => Key.G, K.C => Key.C, K.Esc => Key.Escape, K.P => Key.P, _ => Key.M };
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
                case K.G: return g.buttonSouth.wasPressedThisFrame; case K.C: return g.buttonNorth.wasPressedThisFrame; case K.P: return g.buttonWest.wasPressedThisFrame;
                case K.M: return g.startButton.wasPressedThisFrame; case K.Esc: return g.selectButton.wasPressedThisFrame;
            }
            return false;
        }
        public static bool Held(K k) => (Keyboard.current != null && Keyboard.current[Map(k)].isPressed) || PadHeld(k);
        public static bool Pressed(K k) => (Keyboard.current != null && Keyboard.current[Map(k)].wasPressedThisFrame) || PadPressed(k);
        public static bool Dragging => (Mouse.current != null && Mouse.current.leftButton.isPressed) || (Gamepad.current != null && Gamepad.current.rightStick.ReadValue().sqrMagnitude > 0.09f);
        public static Vector2 MouseDelta
        {
            get
            {
                var pad = Gamepad.current != null ? Gamepad.current.rightStick.ReadValue() : Vector2.zero;
                var d = pad.sqrMagnitude > 0.09f ? pad * 2f : Mouse.current != null ? Mouse.current.delta.ReadValue() * 0.1f : Vector2.zero;   // ≈ legacy axis units
                d *= FoilLabSettings.LookSensitivity;
                if (FoilLabSettings.InvertY) d.y = -d.y;
                return d;
            }
        }
        /// <summary>Wheel notches this frame (up = +). The project's Input System setting is UniformAcrossAllPlatforms, which reports one notch as
        /// about 1; raw Windows deltas are 120 a notch. Dividing both by 120 made a notch ~0.008, so wheel zoom and the small cats' wheel sheets did almost nothing.</summary>
        const float WheelGain = 1f;   // scales the small (uniform-scroll) wheel values: 1 = one notch is about 1
        public static float Scroll
        {
            get
            {
                if (Mouse.current == null) return 0f;
                float y = Mouse.current.scroll.ReadValue().y;
                return Mathf.Abs(y) >= 20f ? y / 120f : y * WheelGain;
            }
        }
    }
}
