// ManualHelm.cs — app.js's Manual helm (manualStep, syncSimHelm, manualTrim) with its three assist levels:
//   Full  — the crew trims (Shift / Ctrl = power up / down), moves the weight, sets the rake, dumps the main in a gust
//   Sport — you trim (Shift / Ctrl = sheets in / out); the crew still moves the weight, sets the rake and dumps the main
//   Sim   — Shift / Ctrl sheets, R/V crew out / in, Z/X rake down / up; the crew dumps the main only as a last resort
// A/D (or ←/→) steer on every boat: on the tiller (dynamic yaw: travel shrinks with speed; let go, it eases back to the [ / ] helm trim, or on
// a boat with a rudder hinge model (SimOutput.RudderTrailDeg, the small cats) it trails: it drifts to the angle where the blades sit in their
// flow, at a rate set by the tiller load (light load slow, heavy fast), so she rounds up when you let go; [ / ] then sets an offset from that
// trail angle (a lightly held tiller), and steering against a heavy load is a little slower; with the hull flown (no blade wet) it stays put), or the target TWA in classic mode.
// Gamepad: the left stick is the tiller's position (analog, expo), the triggers sheet in / out (analog), the shoulders are [ / ]; rumble on slams
// and a faint buzz from the tiller load (FoilLabSettings.PadRumble). Small cats: you keep the tiller where you leave it; in Full assist the
// helmsman takes the course back after 1.5 s without steering, once she has stopped turning. RMB + mouse steers in every view (LMB + mouse looks).
// The main: the wheel trims it on the small cats wherever the crew is (auto-sheet, the default: the trimmer holds the wind angle's trim and the
// wheel trims over / under it; off: the raw sheet). Ctrl is the crew's there, never a sheet key. While you walk the deck (DeckWalkController) InputBlocked holds the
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
        /// <summary>The mouse is the tiller: RMB held, in every view (LMB + mouse looks around).</summary>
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

        const double TWA_MIN = 40, TWA_MAX = 175, STEER_RATE = 32, POWER_RATE = 0.55, SHEET_RATE = 35, RAKE_RATE = 1.5, WHEEL_SHEET = 8, CAT_TRIM_RATE = 150, SHEET_DEG_PER_PCT = 0.76;
        const double MAIN_BIAS_MAX = 50, AUTO_SHEET_RATE = 30;   // auto-sheet: how far the wheel can trim over / under the trimmer's main (%); the trimmers' haul rate (%/s)
        const double TILLER_MAX = 30, TILLER_RETURN = 12, TRIM_RATE = 3;
        // keys: a full lock takes KEY_LOCK_TIME at any speed (the travel limit already shrinks with speed; the boat's yaw inertia is the lag
        // you should feel, not the tiller's); the first KEY_EASE_T of a press runs from KEY_EASE_MIN of that rate so a tap is a small nudge
        const double KEY_LOCK_TIME = 0.3, KEY_EASE_T = 0.1, KEY_EASE_MIN = 0.4;
        // pad: the left stick is the tiller's position (deadzone, then an expo curve for fine control near the centre); the stick's own
        // spring brings the tiller back to the [ / ] trim. Triggers sheet in (right) / out (left), analog
        const double PAD_DEAD = 0.12, PAD_EXPO = 1.6, PAD_LOCK_TIME = 0.2, TRIG_DEAD = 0.05, PAD_SHEET_RATE = 60, PAD_POWER_RATE = 0.9;
        // small cats, Full assist: the helmsman takes the course back only after this long with no steering and once she has stopped turning
        const double HOLD_TWA_AFTER = 1.5, HOLD_TWA_YAW_DEG = 3;
        const double TRAIL_RATE_MIN = 1.5, TRAIL_RATE_MAX = 12, TRAIL_LOAD_N = 80, STEER_LOAD_N = 120;   // trailing tiller: deg/s at light / heavy load (N at the extension); steering against the load slows by 1/(1+F/STEER_LOAD_N)
        // Full-assist trimmer table: main / jib sheet % for a true wind angle, the sim's best-speed sheeting for the Hobie 16 (steady runs, 7 / 12 / 18 kt TWS,
        // 40-180 deg: the optimum barely moves with wind speed). This is what the trimmers send at the default power (POWER_BEST); the power slider scales it either way.
        static readonly double[][] MANUAL_TRIM = { new[] { 40.0, 100, 100 }, new[] { 50.0, 100, 100 }, new[] { 60.0, 98, 95 }, new[] { 75.0, 90, 90 }, new[] { 90.0, 85, 88 }, new[] { 105.0, 70, 72 },
            new[] { 120.0, 55, 60 }, new[] { 140.0, 35, 30 }, new[] { 160.0, 38, 36 }, new[] { 180.0, 30, 20 } };
        const double POWER_BEST = 0.8;   // the power slider's default: the table as is

        double _steerHoldT;   // small cats: seconds left before the helmsman takes the course back after the last steering input
        double _keyT;   // how long the current steering key has been held (the tap ease-in)
        bool _padOwns;   // the stick moved the tiller and it hasn't reached the trim since the stick was let go
        double _rumbleEvT = double.NegativeInfinity, _kick; float _rLo, _rHi;   // pad rumble: event cursor, slam trauma, last motor speeds
        bool _astern;   // going backwards (hysteresis), for the Full / Sport reversed-tiller assist
        double _optM = 70, _optJ = 70;   // small cats, auto trim: the main / jib sheet % that puts each sail on its best angle of attack now (from the telltale ease angle, smoothed)
        double _mainBias;   // auto-sheet: the player's trim over (+) / under (-) the trimmer's main, in sheet %
        bool _autoTrim = true, _autoCrew = true; double _crewAt = -1e9, _tiller, _trim, _twa = double.NaN;
        SimOutput _o;

        public bool Manual { get => manual; set => manual = value; }
        public Assist Level { get => assist; set => SetAssist(value); }
        public float Power => power;
        /// <summary>The trimmers set the sheets (from Power and the wind angle). Off: the sheets stay where you put them.</summary>
        public bool AutoTrim { get => _autoTrim; set => _autoTrim = value; }

        void OnEnable() { if (runner != null) runner.Stepped += OnStep; SetAssist(assist); }
        void OnDisable() { if (runner != null) runner.Stepped -= OnStep; StopRumble(); }
        void OnApplicationFocus(bool focus) { if (!focus) StopRumble(); }
        void OnStep(SimOutput o) { if (o != null && o.T < _stepT) _crewAt = -1e9; if (o != null) _stepT = o.T; _o = o; }   // a rebuilt sim restarts the clock: drop the crew-switch stamp
        double _stepT;

        public void SetAssist(Assist a)
        {
            assist = a;
            _autoTrim = a == Assist.Full; _autoCrew = a != Assist.Sim; autoRake = a != Assist.Sim;
        }

        static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;
        static bool Down(Keyboard kb, Key k) => kb != null && kb[k].isPressed;
        static double TillerLimit(double kt) => System.Math.Max(8, TILLER_MAX / (1 + System.Math.Max(kt, 0) / 10));

        /// <summary>Pad rumble: slams and hard splashes kick the low motor (the camera shake's events); the load on the tiller is a faint
        /// buzz on the high motor (tiller force on boats with a hinge model, else rudder angle against speed).</summary>
        void UpdateRumble(double dt)
        {
            var g = Gamepad.current;
            if (g == null) return;
            var ev = runner.Sim.Events;
            if (ev != null)
            {
                if (ev.Count > 0 && ev[ev.Count - 1].T < _rumbleEvT) _rumbleEvT = double.NegativeInfinity;   // a reset rewound sim time
                double newest = _rumbleEvT;
                for (int i = 0; i < ev.Count; i++)
                {
                    var e = ev[i];
                    if (e.T <= _rumbleEvT) continue;
                    if (e.T > newest) newest = e.T;
                    if (e.Kind == SimEventKind.Slam) _kick += 0.35 + 0.2 * System.Math.Min(e.Magnitude, 3);
                    else if (e.Kind == SimEventKind.Splash && e.Magnitude > 1) _kick += 0.08 * System.Math.Min(e.Magnitude, 4);
                }
                _rumbleEvT = newest;
            }
            _kick = System.Math.Min(_kick, 1.2) * System.Math.Exp(-8 * dt);
            bool on = FoilLabSettings.PadRumble && manual && !InputBlocked && Application.isFocused && Time.timeScale > 0.01f
                && (runner.Demo == null || !runner.Demo.Playing);
            float lo = 0, hi = 0;
            if (on && _o != null)
            {
                double helm = _o.HasTillerModel ? System.Math.Abs(_o.TillerForceN) / 150
                    : System.Math.Abs(_o.RudderDeg) / TillerLimit(_o.SpeedKt) * System.Math.Min(System.Math.Max(_o.SpeedKt, 0) / 15, 1);
                lo = (float)Clamp(_kick, 0, 1);
                hi = (float)Clamp(0.15 * Clamp(helm, 0, 1) + 0.35 * _kick, 0, 1);
            }
            if (System.Math.Abs(lo - _rLo) > 0.01f || System.Math.Abs(hi - _rHi) > 0.01f || (lo == 0 && hi == 0 && (_rLo != 0 || _rHi != 0)))
            {
                g.SetMotorSpeeds(lo, hi); _rLo = lo; _rHi = hi;
            }
        }

        void StopRumble()
        {
            if (_rLo == 0 && _rHi == 0) return;
            Gamepad.current?.SetMotorSpeeds(0, 0); _rLo = _rHi = 0; _kick = 0;
        }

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
            if (runner == null || runner.Sim == null || runner.Settings == null) { StopRumble(); return; }
            UpdateRumble(Time.deltaTime);
            var c = runner.Settings.controls;   // the shared control state (the web's UI sliders)
            var sim = runner.Sim; var st = sim.St;
            double dt = Time.deltaTime;
            double kt = _o != null ? _o.SpeedKt : 0;

            // syncSimHelm: the player's tiller only in Manual with dynamic yaw; else the built-in helmsman holds the TWA
            bool demo = runner.Demo != null && runner.Demo.Playing;   // app.js demoActive: the demo has the helm
            var want = manual && !classicYaw && !demo ? HelmMode.Rudder : HelmMode.Twa;
            if (manual && !classicYaw && !demo && CatamaranCrewController.SmallCatActiveNow)
            {   // small cats: with the tiller in hand and no steering input the helmsman holds the course (the weather helm is damped right down);
                // only with the tiller let go (walking the trampoline) does it trail free and the boat round up as the blades dictate
                bool steerNow = false;
                if (!InputBlocked)
                {
                    var k0 = Keyboard.current; var p0 = Gamepad.current; var m0 = Mouse.current;
                    bool nat0 = FoilLabSettings.NativeWasd && CatamaranCrewController.SmallCatActiveNow;
                    steerNow = (k0 != null && (Down(k0, nat0 ? Key.Q : Key.A) || Down(k0, nat0 ? Key.E : Key.D) || Down(k0, Key.LeftArrow) || Down(k0, Key.RightArrow)))
                        || (p0 != null && System.Math.Abs(p0.leftStick.ReadValue().x) > PAD_DEAD)
                        || (MouseSteering && m0 != null && System.Math.Abs(m0.delta.ReadValue().x) > 0.01f)
                        || !float.IsNaN(ScriptedSteer);
                }
                // Sport / Sim: you hold the tiller and it stays where you leave it (she rounds up if you let her). Full: the helmsman takes
                // the course back after HOLD_TWA_AFTER, and only once she has stopped turning, so it never grabs her mid-turn and brakes it
                _steerHoldT = steerNow ? HOLD_TWA_AFTER : System.Math.Max(0, _steerHoldT - dt);
                bool settled = c.Helm == HelmMode.Twa || _o == null || System.Math.Abs(_o.YawRate) * 57.2958 < HOLD_TWA_YAW_DEG;
                bool autopilot = assist == Assist.Full && !steerNow && _steerHoldT <= 0 && settled;
                want = !autopilot ? HelmMode.Rudder : HelmMode.Twa;
            }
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

            bool blocked = InputBlocked;   // walking the deck: no steering or trimming
            var kb = blocked ? null : Keyboard.current;
            var pad = blocked ? null : Gamepad.current;
            Vector2 ls = pad != null ? pad.leftStick.ReadValue() : Vector2.zero;
            // small cats: Ctrl is the crew's (crouch on the wire, step off the rail), so it never eases the sheets; the mouse wheel trims instead
            bool crewKeys = CatamaranCrewController.SmallCatActiveNow;

            int side = st.TackSide < 0 ? -1 : 1;
            bool nativeKeys = FoilLabSettings.NativeWasd && crewKeys;   // native WASD: the keys move the crew, Q / E steer
            bool left = Down(kb, Key.LeftArrow) || Down(kb, nativeKeys ? Key.Q : Key.A);
            bool right = Down(kb, Key.RightArrow) || Down(kb, nativeKeys ? Key.E : Key.D);
            double padAbs = System.Math.Abs(ls.x);   // the stick, analog: +1 port at full left
            double padSteer = padAbs > PAD_DEAD ? -System.Math.Sign(ls.x) * System.Math.Pow((padAbs - PAD_DEAD) / (1 - PAD_DEAD), PAD_EXPO) : 0;
            // the mouse on the tiller: RMB + mouse, in every view (LMB + mouse looks around). Direct (default): mouse right = bow right; Realistic tiller: the tiller follows the mouse
            var mouse = blocked ? null : Mouse.current;
            bool rmbSteer = mouse != null && mouse.rightButton.isPressed && Application.isFocused && Time.timeScale > 0.01f
                && (MouseSteering || !mouse.rightButton.wasPressedThisFrame || CameraRig.PointerOverUI == null || !CameraRig.PointerOverUI());
            MouseSteering = rmbSteer;
            double mouseDx = MouseSteering ? mouse.delta.ReadValue().x * (FoilLabSettings.RealisticTiller ? -1 : 1) : 0;
            bool centre = mouse != null && mouse.middleButton.wasPressedThisFrame;
            float steer = (left ? 1 : 0) - (right ? 1 : 0);   // +1 port
            if (!float.IsNaN(ScriptedSteer)) { steer = ScriptedSteer; padSteer = 0; }
            if (steer != 0) padSteer = 0;   // the keys win over the stick
            if (blocked) _padOwns = false;   // hands off the tiller: the stick no longer holds it
            if (c.Helm == HelmMode.Rudder)
            {
                // Going astern the rudder works the other way: holding one key backs her off the wind, then the same tiller rounds
                // her straight back up once she gathers way, and she never gets out of irons. Full / Sport keep the keys meaning
                // "bow this way" whichever way she moves; Sim leaves the real tiller to the player.
                if (st.U < -0.15) _astern = true; else if (st.U > 0.15) _astern = false;
                if (_astern && assist != Assist.Sim) { steer = -steer; padSteer = -padSteer; }
                if (steer == 0) _keyT = 0; else _keyT += dt;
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
                    double ease = KEY_EASE_MIN + (1 - KEY_EASE_MIN) * Clamp(_keyT / KEY_EASE_T, 0, 1);
                    _tiller += steer * lim / KEY_LOCK_TIME * ease / slow * dt;
                    _inNotch = false; _padOwns = false;
                }
                else if (padSteer != 0 || _padOwns)
                {   // the stick is the tiller: it goes where the stick points (from the trim), and back to the trim when the stick springs home
                    double target = Clamp(_trim + padSteer * lim, -lim, lim), dv = target - _tiller;
                    double slow = hinge && dv * _o.TillerForceN < 0 ? 1 + load / STEER_LOAD_N : 1;
                    double rate = lim / PAD_LOCK_TIME / slow;
                    _tiller += Clamp(dv, -rate * dt, rate * dt);
                    _padOwns = padSteer != 0 || System.Math.Abs(target - _tiller) > 0.05;
                    _inNotch = false;
                }
                else if (hingeBoat && !InputBlocked)
                {   // small cats with the tiller in hand: it stays where you left it; [ / ] nudge it
                    if (tr != 0) _tiller += tr * TRIM_RATE * dt;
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
                if (double.IsNaN(_twa) || (steer == 0 && padSteer == 0 && !MouseSteering)) _twa = c.Twa;
                double twaSteer = steer != 0 ? steer : padSteer;
                if (twaSteer != 0) { _twa = Clamp(_twa + twaSteer * side * STEER_RATE * dt, TWA_MIN, TWA_MAX); c.Twa = _twa; }
                else if (MouseSteering && mouseDx != 0) { _twa = Clamp(_twa - mouseDx * side * MOUSE_TWA_DEG_PER_PX, TWA_MIN, TWA_MAX); c.Twa = _twa; }
            }

            bool up = (!crewKeys && (Down(kb, Key.LeftShift) || Down(kb, Key.RightShift))) || Down(kb, Key.UpArrow);   // small cats: Shift is the crew's (out)
            bool down = (!crewKeys && (Down(kb, Key.LeftCtrl) || Down(kb, Key.RightCtrl))) || Down(kb, Key.DownArrow);
            int pw = (up ? 1 : 0) - (down ? 1 : 0);
            // pad triggers, analog: right = sheets in (power up), left = sheets out; the keys win while held
            double trig = pad != null ? pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue() : 0;
            if (System.Math.Abs(trig) < TRIG_DEAD || pw != 0) trig = 0;
            if (!float.IsNaN(ScriptedPower)) { power = ScriptedPower; _autoTrim = true; pw = 0; }
            // small cats: the mouse wheel trims (notch up = sheets out, down = in); it is the sheet control while you steer from the rail, trapeze or tiller
            // wheel with no modifier zooms the camera in every view (CameraRig); Shift + wheel trims the main, Ctrl + wheel the jib (Realistic cat controls)
            float rawWheel = !blocked && CatamaranCrewController.WheelSheets && !(CameraRig.PointerOverUI != null && CameraRig.PointerOverUI())
                ? FoilLabInput.Scroll : 0f;
            bool shiftW = FoilLabInput.ShiftHeld, ctrlW = FoilLabInput.CtrlHeld;
            float wheel = shiftW ? rawWheel : 0f;
            float jibWheel = ctrlW && !shiftW && FoilLabSettings.RealisticControls ? rawWheel : 0f;
            // the main is yours: the wheel always trims it (notch up = ease, down = sheet in). With auto-sheet on (Options, default) the
            // trimmer keeps it at the wind angle's trim and the wheel trims over / under that (_mainBias); off, the wheel is the raw sheet.
            // Shift / Ctrl / triggers: power (Full) or both sheets (Sport / Sim); with auto-sheet the main's share goes to the bias too
            // Small cats. Auto trim ON (X toggles it): Shift + wheel is the throttle, the trimmers hold both sails at the wind angle's trim scaled by it
            // (wheel down = sheets in / more power, up = out). OFF: the wheel IS the sheet, one notch = WHEEL_SHEET % (up = out, down = in): Shift + wheel the main, and with
            // Realistic cat controls Ctrl + wheel the jib (Arcade: Shift + wheel hauls both).
            bool catAuto = crewKeys && FoilLabSettings.AutoSheet;
            if (crewKeys && !blocked && autoRake && kb != null && kb[Key.X].wasPressedThisFrame) { FoilLabSettings.AutoSheet = !FoilLabSettings.AutoSheet; catAuto = !catAuto; }
            if (crewKeys) { _autoTrim = catAuto; if (catAuto) _mainBias = 0; }
            double mainIn = 0, jibIn = 0;
            if (catAuto) { if (wheel != 0) power = (float)Clamp(power - wheel * WHEEL_SHEET / System.Math.Max(_optM - 6, 25), 0, 1); }   // a notch moves the main WHEEL_SHEET %, as in manual
            else if (crewKeys)
            {
                mainIn = -wheel * WHEEL_SHEET;
                jibIn = -jibWheel * WHEEL_SHEET + (FoilLabSettings.RealisticControls ? 0 : -wheel * WHEEL_SHEET);
            }   // the player's sheet change this frame (+ = in)
            if (!float.IsNaN(ScriptedPower)) trig = 0;
            if (trig != 0 && assist == Assist.Full) { power = (float)Clamp(power + trig * PAD_POWER_RATE * dt, 0, 1); _autoTrim = true; }
            else if (trig != 0) { mainIn += trig * PAD_SHEET_RATE * dt; jibIn += trig * PAD_SHEET_RATE * dt; }
            if (pw != 0 && assist == Assist.Full) { power = (float)Clamp(power + pw * POWER_RATE * dt, 0, 1); _autoTrim = true; }
            else if (pw != 0) { mainIn += pw * SHEET_RATE * dt; jibIn += pw * SHEET_RATE * dt; }
            bool autoMain = FoilLabSettings.AutoSheet || !float.IsNaN(ScriptedPower);
            if (mainIn != 0)
            {
                if (autoMain) _mainBias = Clamp(_mainBias + mainIn, -MAIN_BIAS_MAX, MAIN_BIAS_MAX);
                c.MainSheet = Clamp(c.MainSheet + mainIn, 0, 100);   // felt at once; the trimmer then holds it at trim + bias
            }
            if (jibIn != 0) { _autoTrim = false; c.JibSheet = Clamp(c.JibSheet + jibIn, 0, 100); }
            PlayerSheetingIn = mainIn > 0 || jibIn > 0;   // audio: the player is hauling a sheet in (not the trimmers)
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
            if (_autoTrim || autoMain)
            {   // the trimmers trim to the wind she actually has: the jib (assist), the main (auto-sheet, plus your bias)
                double twNow = _o != null && !double.IsNaN(_o.TwaTrue) ? _o.TwaTrue : _twa;
                // tacking: while the tiller brings the bow up through the wind (inside 55 deg) the sails stay in - main 80, jib 90 (the sim's sweep
                // across 8-20 kt: this loses least speed through the wind, 14-15 kt on the new tack from 6; easing either one lets her fall back
                // astern at up to 4 kt). The jib is the one that matters. Once the bow is across the tack flips, this lets go and the trimmers
                // carry on from there, so she powers up.
                bool tackingUp = c.Helm == HelmMode.Rudder && twNow < 55 && System.Math.Abs(_tiller) > 2
                    && System.Math.Sign(_tiller) * (st.U < -0.15 ? -1 : 1) == -st.TackSide;
                ManualTrim(twNow, out double om, out double oj); double p = power;
                if (twNow < 35) om = 20 + (om - 20) * System.Math.Max(0, (twNow - 20) / 15);   // near the wind: let the main go
                bool catLoop = crewKeys && catAuto && _o != null && runner.Sim.Boat.Rig.Trim != SailTrim.Awa;
                if (catLoop)
                {   // the table above is keyed on the TRUE wind angle; a cat's best sheet moves as she speeds up and the apparent wind pulls forward and
                    // grows. The telltales already see that (per-band apparent wind): ease angle + = ease. Sheet angle = 4 + 0.76 deg per % in the sim,
                    // so the best sheet is the current one less ease / 0.76. Smoothed, and the table is the fallback while the flow isn't valid.
                    double k = 1 - System.Math.Exp(-dt / 0.35);
                    bool mv = _o.MainFlow[0].Valid || _o.MainFlow[1].Valid || _o.MainFlow[2].Valid, jv = _o.JibFlow[0].Valid || _o.JibFlow[1].Valid || _o.JibFlow[2].Valid;
                    double mt = mv ? Clamp(c.MainSheet - _o.MainEaseDeg / SHEET_DEG_PER_PCT, 6, 100) : om;
                    double jt = jv ? Clamp(c.JibSheet - _o.JibEaseDeg / SHEET_DEG_PER_PCT, 6, 100) : oj;
                    _optM += (mt - _optM) * k; _optJ += (jt - _optJ) * k;
                    // the table is the sim's best-speed sheeting; left alone the loop eases 8-11% short of it on the reaches (it chases the best
                    // angle of attack, not the best thrust), so it may only sit 3 % under the table and 15 % over it
                    om = Clamp(_optM, om - 3, om + 15); oj = Clamp(_optJ, oj - 3, oj + 15);
                }
                double tm = Clamp(6 + (om - 6) * p / POWER_BEST + (autoMain ? _mainBias : 0), 0, 100), tj = Clamp(6 + (oj - 6) * p / POWER_BEST, 0, 100), r = (catLoop ? CAT_TRIM_RATE : AUTO_SHEET_RATE) * dt;
                if (tackingUp) { tm = System.Math.Max(tm, 80); tj = System.Math.Max(tj, 90); r *= 2; }
                if (autoMain) c.MainSheet += Clamp(tm - c.MainSheet, -r, r);
                if (_autoTrim) c.JibSheet += Clamp(tj - c.JibSheet, -r, r);
            }
            // Space held: panic dump. The main pops out of the cam cleat and runs free (jib untouched) until Space is let go; then
            // the trimmers (Full) haul it back to trim, or (Sport / Sim) it stays out for you to sheet back in
            MainDumping = Down(kb, Key.Space);
            if (MainDumping) { c.MainSheet = Clamp(c.MainSheet - DUMP_RATE * dt, 0, 100); PlayerSheetingIn = false; }
            if (_autoCrew && !catManual && !crewKeys && st.T - _crewAt > 0.6)   // small cats: CatamaranCrewController's continuous auto-crew has the weight
            {   // auto weight: out as she heels to leeward, in as she heels to windward (heel + roll-rate lead)
                int lee = -side; double heel = (st.Ph * lee + 0.35 * st.P * lee) * 57.2958;
                int i = (int)c.CrewMode, ni = heel > 9 ? System.Math.Min(i + 1, 2) : heel < -1.5 ? System.Math.Max(i - 1, 0) : i;
                if (ni != i) { c.CrewMode = (CrewMode)ni; _crewAt = st.T; }
            }
        }
    }
}
