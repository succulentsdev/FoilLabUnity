// ManualHelm.cs — app.js's Manual helm (manualStep, syncSimHelm, manualTrim) with its three assist levels:
//   Full  — the crew trims (Shift / Ctrl = power up / down), moves the weight, sets the rake, dumps the main in a gust
//   Sport — you trim (Shift / Ctrl = sheets in / out); the crew still moves the weight, sets the rake and dumps the main
//   Sim   — Shift / Ctrl sheets, R/V crew out / in, Z/X rake down / up; the crew dumps the main only as a last resort
// A/D (or ←/→) steer on every boat: on the tiller (dynamic yaw: travel shrinks with speed; let go, it eases back to the [ / ] helm trim, or on
// a boat with a rudder hinge model (SimOutput.RudderTrailDeg, the small cats) it trails: it drifts to the angle where the blades sit in their
// flow, at a rate set by the tiller load (light load slow, heavy fast), so she rounds up when you let go; [ / ] then sets an offset from that
// trail angle (a lightly held tiller), and steering against a heavy load is a little slower; with the hull flown (no blade wet) it stays put), or the target TWA in classic mode. ↑/↓ also work for power. Small cats: A/D steer and the mouse wheel trims (notch up = sheets out,
// sheets in) while you sit on the rail, trapeze or hold the tiller; Ctrl is the crew's there, never a sheet key. Off the rail, walking
// the trampoline (CatamaranCrewController.PlayerWalking), the keys are off and the helmsman holds the TWA. While you walk the deck (DeckWalkController) InputBlocked holds the
// keys off: the tiller eases back to the helm trim and the trimmers and the crew carry on. Writes the SimRunner settings' controls, as the web's ui.setControls → sim.setControls; the
// runner applies them (with the TWA left to the sim while on the tiller). Off = the built-in helmsman holds the TWA.
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FoilLab
{
    [DefaultExecutionOrder(-200)]   // before SimRunner applies the controls
    public sealed class ManualHelm : MonoBehaviour
    {
        /// <summary>True while the player is hauling the sheets in by hand (Sport/Sim). Read by the audio telemetry.</summary>
        public static bool PlayerSheetingIn;
        /// <summary>Set while you're walking the deck: the helm keys don't sail her (A/D, Shift/Ctrl are yours to walk with).</summary>
        public static bool InputBlocked;
        /// <summary>The mouse is the tiller: RMB held (any view), or the locked rail / wire view with no button (CameraRig.RailMouseSteer).</summary>
        public static bool MouseSteering { get; private set; }
        /// <summary>Space held: the mainsheet is out of its cam cleat and running free.</summary>
        public static bool MainDumping { get; private set; }
        const double MOUSE_TILLER_DEG_PER_PX = 0.08, MOUSE_TWA_DEG_PER_PX = 0.12;   // ~375 px from centre to full lock
        // the mouse has no centre detent: a soft notch at 0 deg catches the tiller as it passes neutral and holds it until the mouse pushes
        // NOTCH_BREAK deg past it; middle click centres the tiller outright
        const double NOTCH_CATCH = 0.6, NOTCH_BREAK = 2.0, DUMP_RATE = 250;   // deg, deg, sheet %/s running out
        bool _inNotch; double _notchAcc;
        /// <summary>HelmSequenceCapture: a scripted steer in -1..1 (+1 port) and power 0..1 in place of the keys; NaN = off.</summary>
        public static float ScriptedSteer = float.NaN, ScriptedPower = float.NaN;
        public enum Assist { Full, Sport, Sim }
        [SerializeField] SimRunner runner;
        [SerializeField] bool manual = true;
        [SerializeField] Assist assist = Assist.Full;
        [SerializeField] bool classicYaw;                        // app.js ?yaw=classic: A/D move the target TWA
        [Range(0, 1)] [SerializeField] float power = 0.8f;
        [SerializeField] bool autoRake = true;

        const double TWA_MIN = 40, TWA_MAX = 175, STEER_RATE = 32, POWER_RATE = 0.55, SHEET_RATE = 35, RAKE_RATE = 1.5, WHEEL_SHEET = 8, WHEEL_POWER = 0.08, WHEEL_POWER_MAX = 1.6;
        const double TILLER_MAX = 30, TILLER_RATE = 50, TILLER_RETURN = 12, TRIM_RATE = 3;
        const double TRAIL_RATE_MIN = 1.5, TRAIL_RATE_MAX = 12, TRAIL_LOAD_N = 80, STEER_LOAD_N = 120;   // trailing tiller: deg/s at light / heavy load (N at the extension); steering against the load slows by 1/(1+F/STEER_LOAD_N)
        static readonly double[][] MANUAL_TRIM = { new[] { 40.0, 92, 92 }, new[] { 60.0, 86, 86 }, new[] { 75.0, 84, 84 }, new[] { 90.0, 80, 80 }, new[] { 105.0, 74, 74 },
            new[] { 120.0, 64, 62 }, new[] { 140.0, 50, 46 }, new[] { 160.0, 38, 34 }, new[] { 180.0, 28, 24 } };

        bool _astern;   // going backwards (hysteresis), for the Full / Sport reversed-tiller assist
        bool _autoTrim = true, _autoCrew = true; double _crewAt = -1e9, _tiller, _trim, _twa = double.NaN;
        SimOutput _o;

        public bool Manual { get => manual; set => manual = value; }
        public Assist Level { get => assist; set => SetAssist(value); }
        public float Power => power;
        /// <summary>The trimmers set the sheets (from Power and the wind angle). Off: the sheets stay where you put them.</summary>
        public bool AutoTrim { get => _autoTrim; set => _autoTrim = value; }

        void OnEnable() { if (runner != null) runner.Stepped += OnStep; SetAssist(assist); }
        void OnDisable() { if (runner != null) runner.Stepped -= OnStep; }
        void OnStep(SimOutput o) => _o = o;

        public void SetAssist(Assist a)
        {
            assist = a;
            _autoTrim = a == Assist.Full; _autoCrew = a != Assist.Sim; autoRake = a != Assist.Sim;
        }

        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        static bool Down(Keyboard kb, Key k) => kb != null && kb[k].isPressed;
        static double TillerLimit(double kt) => System.Math.Max(8, TILLER_MAX / (1 + System.Math.Max(kt, 0) / 10));

        /// <summary>app.js manualTrim: main / jib sheet % for a true wind angle.</summary>
        public static void ManualTrim(double twa, out double main, out double jib)
        {
            var T = MANUAL_TRIM; double a = System.Math.Min(System.Math.Max(twa, T[0][0]), 180);
            for (int i = 1; i < T.Length; i++)
                if (a <= T[i][0]) { var p = T[i - 1]; var q = T[i]; double t = (a - p[0]) / (q[0] - p[0]); main = p[1] + (q[1] - p[1]) * t; jib = p[2] + (q[2] - p[2]) * t; return; }
            main = T[T.Length - 1][1]; jib = T[T.Length - 1][2];
        }

        void Update()
        {
            if (runner == null || runner.Sim == null || runner.Settings == null) return;
            var c = runner.Settings.controls;   // the shared control state (the web's UI sliders)
            var sim = runner.Sim; var st = sim.St;
            double dt = Time.deltaTime;
            double kt = _o != null ? _o.SpeedKt : 0;

            // syncSimHelm: the player's tiller only in Manual with dynamic yaw; else the built-in helmsman holds the TWA
            bool demo = runner.Demo != null && runner.Demo.Playing;   // app.js demoActive: the demo has the helm
            bool walking = CatamaranCrewController.PlayerWalking;   // small cat, off the rail: nobody holds the tiller, the helmsman holds the TWA
            var want = manual && !classicYaw && !demo && !walking ? HelmMode.Rudder : HelmMode.Twa;
            if (c.Helm != want)
            {
                if (want == HelmMode.Rudder) { _tiller = _o != null ? _o.RudderDeg : 0; c.Rudder = _tiller; }
                else if (_o != null && !double.IsNaN(_o.TwaTrue)) c.Twa = Clamp(_o.TwaTrue, TWA_MIN, TWA_MAX);   // she picks up the heading she has now
                c.Helm = want;
            }
            // the main-dumping crew: off only for a Sim sailor in Manual
            c.AutoEase = manual && !demo && assist == Assist.Sim ? AutoEase.Late : AutoEase.On;
            PlayerSheetingIn = false;
            MouseSteering = false; MainDumping = false;
            if (!manual || demo) return;
            c.AutoRake = autoRake;

            bool blocked = InputBlocked || walking;   // walking the trampoline: no steering or trimming
            var kb = blocked ? null : Keyboard.current;
            var pad = blocked ? null : Gamepad.current;
            Vector2 ls = pad != null ? pad.leftStick.ReadValue() : Vector2.zero;
            // small cats: Ctrl is the crew's (crouch on the wire, step off the rail), so it never eases the sheets; the mouse wheel trims instead
            bool crewKeys = CatamaranCrewController.SmallCatActiveNow;

            int side = st.TackSide < 0 ? -1 : 1;
            bool left = Down(kb, Key.LeftArrow) || Down(kb, Key.A) || ls.x < -0.4f;
            bool right = Down(kb, Key.RightArrow) || Down(kb, Key.D) || ls.x > 0.4f;
            // the mouse on the tiller: RMB + mouse in 3rd person and the unlocked 1st person; in the locked rail / wire view the bare mouse
            // steers (LMB + mouse pans the head there instead). Direct (default): mouse right = bow right; Realistic tiller: the tiller follows the mouse
            var mouse = blocked ? null : Mouse.current;
            bool rmbSteer = mouse != null && mouse.rightButton.isPressed && Application.isFocused && Time.timeScale > 0.01f
                && (MouseSteering || !mouse.rightButton.wasPressedThisFrame || CameraRig.PointerOverUI == null || !CameraRig.PointerOverUI());
            MouseSteering = rmbSteer || (mouse != null && CameraRig.RailMouseSteer);
            double mouseDx = MouseSteering ? mouse.delta.ReadValue().x * (FoilLabSettings.RealisticTiller ? -1 : 1) : 0;
            bool centre = mouse != null && mouse.middleButton.wasPressedThisFrame;
            float steer = (left ? 1 : 0) - (right ? 1 : 0);   // +1 port
            if (!float.IsNaN(ScriptedSteer)) steer = ScriptedSteer;
            if (c.Helm == HelmMode.Rudder)
            {
                // Going astern the rudder works the other way: holding one key backs her off the wind, then the same tiller rounds
                // her straight back up once she gathers way, and she never gets out of irons. Full / Sport keep the keys meaning
                // "bow this way" whichever way she moves; Sim leaves the real tiller to the player.
                if (st.U < -0.15) _astern = true; else if (st.U > 0.15) _astern = false;
                if (_astern && assist != Assist.Sim) steer = -steer;
                double lim = TillerLimit(kt);
                int tr = ((Down(kb, Key.LeftBracket) || (pad != null && pad.leftShoulder.isPressed)) ? 1 : 0)
                       - ((Down(kb, Key.RightBracket) || (pad != null && pad.rightShoulder.isPressed)) ? 1 : 0);
                if (tr != 0) _trim = Clamp(_trim + tr * TRIM_RATE * dt, -lim / 2, lim / 2);
                bool hingeBoat = _o != null && _o.HasTillerModel;   // a boat with a hinge model
                bool hinge = hingeBoat && !double.IsNaN(_o.RudderTrailDeg);   // ... and a blade in the water
                double load = _o != null ? System.Math.Abs(_o.TillerForceN) : 0;
                if (!MouseSteering) _inNotch = false;   // the notch is the mouse's; the keys and the trailing blades ignore it
                if (centre) { _tiller = 0; _inNotch = MouseSteering; _notchAcc = 0; }   // middle click: tiller to the centreline
                else if (MouseSteering)
                {   // held: the tiller sits where the mouse puts it (no trailing); flipped astern like the keys
                    double m = -mouseDx * MOUSE_TILLER_DEG_PER_PX * (_astern && assist != Assist.Sim ? -1 : 1);
                    double slow = hinge && m * _o.TillerForceN < 0 ? 1 + load / STEER_LOAD_N : 1;   // pushing against the water's push
                    m /= slow;
                    if (_inNotch)
                    {   // in the centre notch: the mouse has to push NOTCH_BREAK deg to pull the tiller out of it
                        _notchAcc += m;
                        if (System.Math.Abs(_notchAcc) > NOTCH_BREAK) { _inNotch = false; _tiller = _notchAcc - System.Math.Sign(_notchAcc) * NOTCH_BREAK; }
                        else _tiller = 0;
                    }
                    else
                    {
                        double nt = _tiller + m;
                        bool towardZero = System.Math.Abs(nt) < System.Math.Abs(_tiller);
                        if (towardZero && (System.Math.Abs(nt) < NOTCH_CATCH || System.Math.Sign(nt) != System.Math.Sign(_tiller))) { _tiller = 0; _inNotch = true; _notchAcc = 0; }
                        else _tiller = nt;
                    }
                }
                else if (steer != 0)
                {
                    double slow = hinge && steer * _o.TillerForceN < 0 ? 1 + load / STEER_LOAD_N : 1;   // pushing against the water's push
                    _tiller += steer * TILLER_RATE / (1 + kt / 15) / slow * dt;
                    _inNotch = false;
                }
                else if (hinge)
                {   // released / lightly held: drifts to the blades' zero-moment angle (plus the [ / ] offset), faster the heavier the load
                    double rate = TRAIL_RATE_MIN + (TRAIL_RATE_MAX - TRAIL_RATE_MIN) * Clamp(load / TRAIL_LOAD_N, 0, 1);
                    _tiller += Clamp(_o.RudderTrailDeg + _trim - _tiller, -rate * dt, rate * dt);
                }
                else if (!hingeBoat) _tiller += Clamp(_trim - _tiller, -TILLER_RETURN * dt, TILLER_RETURN * dt);
                _tiller = Clamp(_tiller, -lim, lim);
                c.Rudder = _tiller;
                _twa = _o != null ? _o.TwaTrue : c.Twa;
            }
            else
            {
                if (double.IsNaN(_twa) || (steer == 0 && !MouseSteering)) _twa = c.Twa;
                if (steer != 0) { _twa = Clamp(_twa + steer * side * STEER_RATE * dt, TWA_MIN, TWA_MAX); c.Twa = _twa; }
                else if (MouseSteering && mouseDx != 0) { _twa = Clamp(_twa - mouseDx * side * MOUSE_TWA_DEG_PER_PX, TWA_MIN, TWA_MAX); c.Twa = _twa; }
            }

            bool up = Down(kb, Key.LeftShift) || Down(kb, Key.RightShift) || Down(kb, Key.UpArrow) || ls.y > 0.4f;
            bool down = (!crewKeys && (Down(kb, Key.LeftCtrl) || Down(kb, Key.RightCtrl))) || Down(kb, Key.DownArrow) || ls.y < -0.4f;
            int pw = (up ? 1 : 0) - (down ? 1 : 0);
            if (!float.IsNaN(ScriptedPower)) { power = ScriptedPower; _autoTrim = true; pw = 0; }
            // small cats: the mouse wheel trims (notch up = sheets out, down = in); it is the sheet control while you steer from the rail, trapeze or tiller
            float wheel = !blocked && CatamaranCrewController.WheelSheets &&!(CameraRig.PointerOverUI != null && CameraRig.PointerOverUI())
                ? FoilLabInput.Scroll : 0f;
            if (wheel != 0f)
            {
                if (assist == Assist.Full) { power = (float)Clamp(power - wheel * WHEEL_POWER, 0, WHEEL_POWER_MAX); _autoTrim = true; }
                else { _autoTrim = false; c.MainSheet = Clamp(c.MainSheet - wheel * WHEEL_SHEET, 0, 100); c.JibSheet = Clamp(c.JibSheet - wheel * WHEEL_SHEET, 0, 100); }
            }
            PlayerSheetingIn = (pw > 0 || wheel < 0) && assist != Assist.Full;   // audio: the player is hauling the sheets in (not the auto-trimmers)
            if (pw != 0 && assist == Assist.Full) { power = (float)Clamp(power + pw * POWER_RATE * dt, 0, 1); _autoTrim = true; }
            else if (pw != 0)
            {   // Sport / Sim: Shift / Ctrl (or ↑/↓) pull the sheets in / ease them, main and jib together
                _autoTrim = false;
                double d = pw * SHEET_RATE * dt;
                c.MainSheet = Clamp(c.MainSheet + d, 0, 100); c.JibSheet = Clamp(c.JibSheet + d, 0, 100);
            }
            bool catManual = CatamaranCrewController.ManualOverrideActive;
            if (!_autoCrew && !catManual && !crewKeys && !InputBlocked)
            {   // Sim: R / V step the crew out / in, one step per 0.35 s held (not on the small cats: R crosses the trampoline there)
                int cw = (FoilLabInput.Held(FoilLabInput.K.R) ? 1 : 0) - (FoilLabInput.Held(FoilLabInput.K.V) ? 1 : 0);
                if (cw != 0 && st.T - _crewAt > 0.35)
                {
                    int i = (int)c.CrewMode, ni = (int)Clamp(i + cw, 0, 2);
                    if (ni != i) { c.CrewMode = (CrewMode)ni; _crewAt = st.T; }
                }
            }
            if (!autoRake && !InputBlocked)
            {   // Z / X: rake down / up (the Rake slider's range)
                int rk = (FoilLabInput.Held(FoilLabInput.K.X) ? 1 : 0) - (FoilLabInput.Held(FoilLabInput.K.Z) ? 1 : 0);
                if (rk != 0) c.Rake = Clamp(c.Rake + rk * RAKE_RATE * dt, -2, 6);
            }
            if (_autoTrim)
            {   // the trimmers trim to the wind she actually has
                double twNow = _o != null && !double.IsNaN(_o.TwaTrue) ? _o.TwaTrue : _twa;
                ManualTrim(twNow, out double om, out double oj); double p = power;
                if (twNow < 35) om = 20 + (om - 20) * System.Math.Max(0, (twNow - 20) / 15);   // near the wind: let the main go
                double tm = Clamp(6 + (om - 6) * p, 0, 100), tj = Clamp(6 + (oj - 6) * p, 0, 100), r = 60 * dt;
                c.MainSheet += Clamp(tm - c.MainSheet, -r, r);
                c.JibSheet += Clamp(tj - c.JibSheet, -r, r);
            }
            // Space held: panic dump. The main pops out of the cam cleat and runs free (jib untouched) until Space is let go; then
            // the trimmers (Full) haul it back to trim, or (Sport / Sim) it stays out for you to sheet back in
            MainDumping = Down(kb, Key.Space);
            if (MainDumping) { c.MainSheet = Clamp(c.MainSheet - DUMP_RATE * dt, 0, 100); PlayerSheetingIn = false; }
            if (_autoCrew && !catManual && st.T - _crewAt > 0.6)
            {   // auto weight: out as she heels to leeward, in as she heels to windward (heel + roll-rate lead)
                int lee = -side; double heel = (st.Ph * lee + 0.35 * st.P * lee) * 57.2958;
                int i = (int)c.CrewMode, ni = heel > 9 ? System.Math.Min(i + 1, 2) : heel < -1.5 ? System.Math.Max(i - 1, 0) : i;
                if (ni != i) { c.CrewMode = (CrewMode)ni; _crewAt = st.T; }
            }
        }
    }
}
