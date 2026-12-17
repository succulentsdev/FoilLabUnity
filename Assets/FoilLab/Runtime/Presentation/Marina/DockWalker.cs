// DockWalker.cs — first person on the guest pier: a CharacterController (WASD, Shift to hurry, Space to hop, mouse look, gravity)
// walking on the dock's box colliders, and the camera while you're ashore. Runs after the camera rig and the deck walker (order 70,
// before EnvironmentView's 100) and blends in from whatever view you had. Step off the edge and you're hauled back to the last
// dry plank. Nothing here allocates per frame.
using UnityEngine;
using UnityEngine.InputSystem;

namespace FoilLab
{
    [DefaultExecutionOrder(75)]   // after DeckWetnessController (70)
    public sealed class DockWalker : MonoBehaviour
    {
        public const float EyeHeight = 1.62f;
        const float WalkSpeed = 1.6f, RunSpeed = 3.4f, Gravity = 9.81f, JumpSpeed = 3.2f, Fov = 72f, Near = 0.05f, BlendSeconds = 0.5f;

        public bool Active { get; private set; }
        /// <summary>Set by PlayerMarina each frame: false while a menu is open or the game is paused.</summary>
        public bool InputLive = true;
        /// <summary>Raised when the walker fell in and was put back on the dock.</summary>
        public System.Action Recovered;

        CharacterController _cc; Camera _cam;
        float _yaw, _pitch, _vy, _blend = 1, _safeTimer;
        Vector3 _fromPos, _lastSafe; Quaternion _fromRot; float _fromFov, _savedFov, _savedNear = -1;
        bool _cursorFree;

        public Vector3 EyePosition => transform.position + Vector3.up * EyeHeight;
        public Vector3 LookDirection => Quaternion.Euler(_pitch, _yaw, 0) * Vector3.forward;

        void Awake()
        {
            _cc = gameObject.AddComponent<CharacterController>();
            _cc.height = 1.8f; _cc.radius = 0.28f; _cc.center = new Vector3(0, 0.9f, 0);
            _cc.stepOffset = 0.3f; _cc.slopeLimit = 50f; _cc.skinWidth = 0.03f; _cc.minMoveDistance = 0;
            _cc.enabled = false;
        }

        /// <summary>Step ashore at feet (on the deck) facing yaw (Unity degrees), blending from the camera's current view.</summary>
        public void Begin(Camera cam, Vector3 feet, float yaw)
        {
            _cam = cam; if (_cam == null) return;
            Teleport(feet);
            _yaw = yaw; _pitch = 8f; _vy = 0; _lastSafe = feet; _safeTimer = 0;
            _fromPos = _cam.transform.position; _fromRot = _cam.transform.rotation; _fromFov = _savedFov = _cam.fieldOfView;
            if (_savedNear < 0) _savedNear = _cam.nearClipPlane;
            _blend = 0; _cursorFree = false;
            Active = true;
        }

        public void End()
        {
            if (!Active) return;
            Active = false; _cc.enabled = false;
            if (_cam != null) { _cam.fieldOfView = _savedFov; if (_savedNear >= 0) _cam.nearClipPlane = _savedNear; }
            _savedNear = -1;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

        void Teleport(Vector3 feet)
        {
            _cc.enabled = false; transform.position = feet; _cc.enabled = true;
        }

        void Update()
        {
            if (!Active) return;
            var kb = Keyboard.current;
            if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb[Key.M].wasPressedThisFrame)) _cursorFree = true;
            var mouse = Mouse.current;
            if (_cursorFree && InputLive && mouse != null && mouse.leftButton.wasPressedThisFrame) _cursorFree = false;
            bool locked = InputLive && !_cursorFree && Application.isFocused;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !locked;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            Vector2 move = Vector2.zero; bool run = false, jump = false;
            if (InputLive)
            {
                if (locked) { var md = FoilLabInput.MouseDelta * 2f; _yaw += md.x; _pitch = Mathf.Clamp(_pitch - md.y, -80f, 80f); }
                if (kb != null)
                {
                    move.y = (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0);
                    move.x = (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0);
                    run = kb.leftShiftKey.isPressed; jump = kb.spaceKey.wasPressedThisFrame;
                }
                var pad = Gamepad.current;
                if (pad != null)
                {
                    var ls = pad.leftStick.ReadValue(); if (ls.sqrMagnitude > 0.04f) move = ls;
                    var rs = pad.rightStick.ReadValue(); _yaw += rs.x * 140f * dt; _pitch = Mathf.Clamp(_pitch - rs.y * 100f * dt, -80f, 80f);
                    jump |= pad.buttonSouth.wasPressedThisFrame;
                }
            }
            if (move.sqrMagnitude > 1) move.Normalize();
            var yawRot = Quaternion.Euler(0, _yaw, 0);
            var vel = yawRot * new Vector3(move.x, 0, move.y) * (run ? RunSpeed : WalkSpeed);
            if (_cc.isGrounded) { _vy = jump ? JumpSpeed : -1f; }
            else _vy -= Gravity * dt;
            vel.y = _vy;
            _cc.Move(vel * dt);

            // keep a dry spot to come back to; fell in: back on the planks
            var p = transform.position;
            if (_cc.isGrounded && p.y > MarinaSite.DeckY - 0.2f) { _safeTimer += dt; if (_safeTimer > 0.25f) { _lastSafe = p; _safeTimer = 0; } }
            if (p.y < -0.6f) { Teleport(_lastSafe + Vector3.up * 0.05f); _vy = 0; Recovered?.Invoke(); }
        }

        void LateUpdate()
        {
            if (!Active || _cam == null) return;
            float dt = Time.unscaledDeltaTime;
            var eye = EyePosition; var rot = Quaternion.Euler(_pitch, _yaw, 0); float fov = Fov;
            if (_blend < 1)
            {
                _blend = Mathf.Min(1, _blend + dt / BlendSeconds);
                float a = _blend * _blend * (3 - 2 * _blend);
                eye = Vector3.Lerp(_fromPos, eye, a); rot = Quaternion.Slerp(_fromRot, rot, a); fov = Mathf.Lerp(_fromFov, Fov, a);
            }
            _cam.transform.SetPositionAndRotation(eye, rot);
            _cam.fieldOfView = fov; _cam.nearClipPlane = Near;
        }

        void OnDisable() => End();
    }
}
