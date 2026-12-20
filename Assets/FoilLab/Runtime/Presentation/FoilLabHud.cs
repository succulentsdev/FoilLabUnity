// FoilLabHud.cs — a minimal heads-up readout and the web build's helm keys, until the UI Toolkit panels (ui.js / menu.js)
// are ported: speed, true wind angle, ride height, heel, lift, flight, the helm state line app.js shows in Manual
// (manualStatus), and the camera preset. Keys: M Manual / autopilot (built-in helmsman), 1 / 2 / 3 Full / Sport / Sim
// assists, C next camera (CameraRig), H hide. Drawn as a UI Toolkit label refreshed at 10 Hz (no per-frame IMGUI strings).
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace FoilLab
{
    /// <summary>H cycles these: Minimal (default, corner telemetry only), Cinematic (nothing on screen) and Full (the tuning readout too).</summary>
    public enum SailingHudMode { Minimal = 0, Cinematic = 1, Full = 2 }

    public sealed class FoilLabHud : MonoBehaviour
    {
        public static SailingHudMode Mode
        {
            get => (SailingHudMode)Mathf.Clamp(PlayerPrefs.GetInt("foillab.hudMode", 0), 0, 2);
            set { PlayerPrefs.SetInt("foillab.hudMode", (int)value); FoilLabSettings.ShowHud = value != SailingHudMode.Cinematic; }
        }
        /// <summary>World-space prompts (the [E] wire / jib prompts) only show in Full mode: the sightline stays clear otherwise.</summary>
        public static bool PromptsAllowed => Mode == SailingHudMode.Full;

        VisualElement _mini; Label _miniSpeed, _miniAws, _miniFoil; VisualElement _awaDial; float _awaDeg;
        const float MiniRefreshSeconds = 0.1f;

        [SerializeField] SimRunner runner;
        [SerializeField] ManualHelm helm;
        [SerializeField] CameraRig rig;
        [SerializeField] CourseView course;
        [SerializeField] bool visible = true;
        [Tooltip("Panel settings for the readout; empty = borrow the first UIDocument's in the scene")]
        [SerializeField] PanelSettings panelSettings;
        SimOutput _o;
        UIDocument _doc;
        Label _label;
        float _nextRefresh;
        const float RefreshSeconds = 0.1f;   // 10 Hz: the readout is text, and every refresh formats a few strings

        void OnEnable() { if (runner != null) runner.Stepped += OnStep; }
        void OnDisable() { if (runner != null) runner.Stepped -= OnStep; }
        void OnStep(SimOutput o) => _o = o;

        void Update()
        {
            RefreshLabel();
            if (helm != null && (FoilLabInput.Pressed(FoilLabInput.K.P) || (!FoilLabMenu.Present && FoilLabInput.Pressed(FoilLabInput.K.M)))) helm.Manual = !helm.Manual;   // P (pad X) autopilot; with the menu, M opens it (menu.js)
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && helm != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) helm.Level = ManualHelm.Assist.Full;
                if (kb.digit2Key.wasPressedThisFrame) helm.Level = ManualHelm.Assist.Sport;
                if (kb.digit3Key.wasPressedThisFrame) helm.Level = ManualHelm.Assist.Sim;
            }
            if (kb != null && kb.hKey.wasPressedThisFrame) { Mode = (SailingHudMode)(((int)Mode + 1) % 3); PlayerPrefs.Save(); }
            visible = Mode == SailingHudMode.Full;
        }

        void RefreshLabel()
        {
            if (_doc == null)
            {
                // belt and braces for the new uGUI HUD: while nothing here would show, do no UI Toolkit work at all (and never scan the scene every frame)
                if (Mode == SailingHudMode.Cinematic || Time.unscaledTime < _nextFind) return;
                _nextFind = Time.unscaledTime + 1f;
                var other = panelSettings != null ? null : FindFirstObjectByType<UIDocument>();
                var ps = panelSettings != null ? panelSettings : other != null ? other.panelSettings : null;
                if (ps == null) return;
                _doc = gameObject.AddComponent<UIDocument>(); _doc.panelSettings = ps;
            }
            var root = _doc.rootVisualElement;
            if (root == null) return;
            if (_label == null)
            {
                _label = new Label { enableRichText = true, pickingMode = PickingMode.Ignore };
                var st = _label.style; st.position = Position.Absolute; st.left = 16; st.top = 60;   // below the menu button st.fontSize = 16; st.color = Color.white;
            }
            if (_label.panel == null) root.Add(_label);   // re-attach after the document rebuilt its tree
            RefreshMini(root);
            RefreshGuide(root);
            bool show = visible && _o != null && runner != null && runner.Settings != null;
            if (show != _labelShown) { _labelShown = show; _label.style.display = show ? DisplayStyle.Flex : DisplayStyle.None; }
            if (!show || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            var o = _o; var c = runner.Settings.controls;
            double heel = -o.Roll * o.CrewSide * SimMath.R2D;
            bool smallCat = SmallCatBuoyancy.IsSmallCat(o.BoatClass);
            string helmLine;
            if (helm != null && helm.Manual)
            {
                string lvl = helm.Level == ManualHelm.Assist.Full ? "Full" : helm.Level == ManualHelm.Assist.Sim ? "Sim" : "Sport";
                bool crewKeys = CatamaranCrewController.SmallCatActiveNow;   // small cat: the wheel trims, Ctrl is the crew's
                string pw = crewKeys
                    ? (FoilLabSettings.AutoSheet ? $"Auto trim · throttle {Mathf.RoundToInt(helm.Power * 100)} % · Shift+wheel throttle · X manual"
                        : $"Manual trim · main {Mathf.RoundToInt((float)c.MainSheet)} % jib {Mathf.RoundToInt((float)c.JibSheet)} % · Shift+wheel main{(FoilLabSettings.RealisticControls ? " · Ctrl+wheel jib" : "")} · X auto")
                    : (helm.Level == ManualHelm.Assist.Full ? $"Power {Mathf.RoundToInt(helm.Power * 100)} % · Shift/Ctrl power" : $"Main {Mathf.RoundToInt((float)c.MainSheet)} % · Shift/Ctrl sheets");
                string steer = crewKeys
                    ? $"tiller {Mathf.RoundToInt((float)o.RudderDeg)}° · {(FoilLabSettings.NativeWasd ? "Q/E steer" : "A/D steer")}" + (FoilLabSettings.RealisticControls ? $" · {(FoilLabSettings.NativeWasd ? "WASD" : "WSQE")} move · Shift out · Ctrl in" : "") + " · Tab 1st person"
                    : (c.Helm == HelmMode.Rudder ? $"tiller {Mathf.RoundToInt((float)o.RudderDeg)}° · A/D steer · [/] trim" : "A/D steer");
                string extra = smallCat
                    ? (helm.Level == ManualHelm.Assist.Sim ? " · Z/X rake" : "")
                    : (helm.Level == ManualHelm.Assist.Sim ? " · R/V crew · Z/X rake" : " · auto-weight");
                helmLine = $"Manual {lvl} · {pw}{extra} · {steer}";
            }
            else
            {
                var ca = course != null ? course.Course : null;
                helmLine = ca != null && ca.Enabled ? $"Autopilot · {ca.Phase}{(ca.GybeStage != null ? " (" + ca.GybeStage + ")" : "")} · TWA {Mathf.RoundToInt((float)c.Twa)}° · P to take the helm · G gybe"
                    : $"Autopilot · holding TWA {Mathf.RoundToInt((float)c.Twa)}° · P to take the helm";
            }
            if (helm != null && helm.Manual && course != null && course.Course != null && course.Course.KeeperMode != null) helmLine += $" · shore keeper: {course.Course.KeeperMode}";
            string catLine = smallCat
                ? (o.TrapezeHooked
                    ? $"\nCrew: Trapeze · Rail {o.CrewForeAftNorm:+0.0;-0.0;0.0} · Wire {o.TrapezeExtension * 100:0} %{(o.SmallCatRealisticActive ? " · Realistic" : "")}   Ctrl crouch · Space dump main"
                    : $"\nCrew: {(CatamaranCrewStance)o.CrewStance}{(o.CrewCrouch > 0.2 ? " (Crouch)" : "")} · F/A {o.CrewForeAftNorm:+0.0;-0.0;0.0} · Lat {o.CrewLateralNorm:+0.0;-0.0;0.0}{(o.SmallCatRealisticActive ? " · Realistic" : "")}   {(o.CanHookTrapeze ? "F trapeze · " : "")}Ctrl crouch · R cross · Space dump main")
                : "";
            _label.text = $"<b>{o.SpeedKt:0.0} kt</b>   TWA {o.TwaTrue:0}°   ride {o.Ride:0.00} m   heel {heel:0}°   lift {o.LiftPct:0} %   flight {o.Flight * 100:0} %\n"
                + $"{helmLine}\nCamera: {(rig != null ? CameraRig.Label(rig.Current) : "-")} (C)   Assists 1 / 2 / 3   P autopilot   H hide   Esc menu{catLine}";
        }

        // ---- compact corner telemetry (Minimal and Full modes): speed, apparent wind angle dial + speed, foil state only when airborne ----
        float _nextMini, _nextFind; bool _labelShown = true, _miniShown = true, _foilShown = true;

        void RefreshMini(VisualElement root)
        {
            if (_mini == null)
            {
                _mini = new VisualElement { pickingMode = PickingMode.Ignore };
                var st = _mini.style; st.position = Position.Absolute; st.left = 22; st.bottom = 18; st.flexDirection = FlexDirection.Row; st.alignItems = Align.Center;
                st.paddingLeft = 12; st.paddingRight = 14; st.paddingTop = 6; st.paddingBottom = 6;
                st.backgroundColor = new Color(0f, 0f, 0f, 0.34f);
                st.borderTopLeftRadius = st.borderTopRightRadius = st.borderBottomLeftRadius = st.borderBottomRightRadius = 10;
                _awaDial = new VisualElement { pickingMode = PickingMode.Ignore };
                _awaDial.style.width = 54; _awaDial.style.height = 54; _awaDial.style.marginRight = 12;
                _awaDial.generateVisualContent += DrawDial;
                var col = new VisualElement { pickingMode = PickingMode.Ignore };
                _miniSpeed = Mini(26, FontStyle.Bold); _miniAws = Mini(14, FontStyle.Normal); _miniFoil = Mini(12, FontStyle.Normal);
                col.Add(_miniSpeed); col.Add(_miniAws); col.Add(_miniFoil);
                _mini.Add(_awaDial); _mini.Add(col);
            }
            if (_mini.panel == null) root.Add(_mini);
            bool show = Mode != SailingHudMode.Cinematic && _o != null;
            if (show != _miniShown) { _miniShown = show; _mini.style.display = show ? DisplayStyle.Flex : DisplayStyle.None; }
            if (!show || Time.unscaledTime < _nextMini) return;
            _nextMini = Time.unscaledTime + MiniRefreshSeconds;
            var o = _o;
            _miniSpeed.text = $"{o.SpeedKt:0.0} kt";
            _miniAws.text = $"AWS {o.Aws / SimMath.KT:0.0} kt   AWA {Mathf.Abs(Mathf.DeltaAngle(0f, (float)(o.Awa * SimMath.R2D))):0}°";
            bool foiling = o.Ride > 0.05;
            if (foiling != _foilShown) { _foilShown = foiling; _miniFoil.style.display = foiling ? DisplayStyle.Flex : DisplayStyle.None; }
            if (foiling) _miniFoil.text = $"foiling · ride {o.Ride:0.00} m";
            float awa = Mathf.DeltaAngle(0f, (float)(o.Awa * SimMath.R2D));
            if (Mathf.Abs(awa - _awaDeg) > 0.4f) { _awaDeg = awa; _awaDial.MarkDirtyRepaint(); }
        }


        // ---- heading / sheet guide (small cats under manual helm): where to steer and which way to sheet, from the class's target TWA (AiPolar) and the
        // telltales' ease angle; plus the throttle (auto trim) or the sheet fill (manual trim) ----
        VisualElement _guide, _gSteer, _gMain, _gJib, _gThr;
        Label _lSteer, _lMain, _lJib, _lThr, _lLean; VisualElement _gLean; float _gLeanNow, _gLeanNeed; bool _leanRow = true;
        float _gErr, _gMainE, _gJibE, _gThrFill; Color _gThrCol; bool _guideShown = true, _jibRow = true; float _nextGuide;
        const float GuideW = 190f, GuideBarH = 12f;
        readonly SteerTarget _steer = new SteerTarget(); float _lastGuideT;

        /// <summary>The true wind angle to steer for, which moves with boat speed. A cat holds a roughly constant APPARENT wind angle for her best
        /// VMG, so as she speeds up the true angle that gives it opens (bears away). Start: the class's AiPolar prior TWA at a guessed speed ratio gives the
        /// apparent angle to hold (AwaStar). Then, with the course steady and the player within 6 deg of the target, AwaStar follows the measured angle
        /// (slowly, within +-35 % of the start). Each tick: the true angle (from 4 deg below to 25 above the prior; the speed ratio never drops under the guess, so a slow boat is not told to pinch) whose apparent angle at the CURRENT speed
        /// and true wind speed is nearest AwaStar, eased in over 1.5 s.</summary>
        sealed class SteerTarget
        {
            string _id; bool _up = true, _have; double _awaStar, _awa0, _tgt, _v, _twaPrev, _vPrev;
            const double D2R = System.Math.PI / 180;

            static double Awa(double twaDeg, double vr) { double t = twaDeg * D2R; return System.Math.Atan2(System.Math.Sin(t), System.Math.Cos(t) + vr) / D2R; }

            public double Update(SimOutput o, double dt)
            {
                double twa = System.Math.Abs(o.TwaTrue), tws = o.Tws / SimMath.KT, v = System.Math.Max(o.SpeedKt, 0);
                bool up = _have ? (_up ? twa < 100 : twa < 90) : twa < 95;
                AiPolar.Prior(o.BoatClass, tws, out double pu, out double pd);
                double prior = up ? pu : pd;
                if (!_have || o.BoatClass != _id || up != _up)
                {
                    _have = true; _id = o.BoatClass; _up = up;
                    _awa0 = _awaStar = Awa(prior, up ? 1.0 : 1.3);   // the speed / wind speed ratio the prior was set at, guessed
                    _tgt = prior; _v = v; _twaPrev = twa; _vPrev = v;
                }
                if (dt <= 1e-3) return _tgt;
                bool steady = System.Math.Abs(twa - _twaPrev) / dt < 4 && System.Math.Abs(v - _vPrev) / dt < 0.6 && v > 2 && tws > 3;
                _twaPrev = twa; _vPrev = v;
                _v += (v - _v) * (1 - System.Math.Exp(-dt / 1.0));
                if (steady && System.Math.Abs(twa - _tgt) < 6)
                {
                    double meas = System.Math.Abs(o.Awa) / D2R;
                    _awaStar += (meas - _awaStar) * (1 - System.Math.Exp(-dt / 10));
                    _awaStar = System.Math.Min(System.Math.Max(_awaStar, _awa0 * 0.65), _awa0 * 1.35);
                }
                double vr = System.Math.Max(tws > 1 ? _v / tws : 0, up ? 1.0 : 1.3), best = prior, bestErr = double.MaxValue;
                for (double t = prior - 4; t <= prior + 25; t += 0.5)
                {
                    if (t < 20 || t > 178) continue;
                    double e = System.Math.Abs(Awa(t, vr) - _awaStar);
                    if (e < bestErr) { bestErr = e; best = t; }
                }
                _tgt += (best - _tgt) * (1 - System.Math.Exp(-dt / 1.5));
                return _tgt;
            }
        }

        static Color GuideColor(float v, float good, float ok) { v = Mathf.Abs(v); return v <= good ? new Color(0.35f, 0.9f, 0.5f) : v <= ok ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.45f, 0.35f); }
        static void GuideRect(Painter2D p, float x, float y, float w, float h)
        { p.BeginPath(); p.MoveTo(new Vector2(x, y)); p.LineTo(new Vector2(x + w, y)); p.LineTo(new Vector2(x + w, y + h)); p.LineTo(new Vector2(x, y + h)); p.ClosePath(); }
        /// <summary>Lean bar: fill = how far out the crew is (left = hiked on the rail, right = out on the trapeze), and a white marker where the lean needs to be to counter the heel.</summary>
        static void DrawLean(MeshGenerationContext mgc, float now, float need)
        {
            var p = mgc.painter2D; float h = GuideBarH, w = GuideW;
            p.fillColor = new Color(1f, 1f, 1f, 0.16f); GuideRect(p, 0, 1, w, h - 2); p.Fill();
            Color col = GuideColor((now - need) * 4f, 0.4f, 1f);   // within 10 % green, 25 % amber, else red
            p.fillColor = col; GuideRect(p, 0, 1, w * Mathf.Clamp01(now), h - 2); p.Fill();
            float nx = Mathf.Clamp(w * Mathf.Clamp01(need), 1.5f, w - 1.5f);
            p.strokeColor = Color.white; p.lineWidth = 3f; p.BeginPath(); p.MoveTo(new Vector2(nx, -1)); p.LineTo(new Vector2(nx, h + 1)); p.Stroke();
        }

        static void DrawCentered(MeshGenerationContext mgc, float v, float range, Color col)
        {
            var p = mgc.painter2D; float h = GuideBarH;
            p.fillColor = new Color(1f, 1f, 1f, 0.16f); GuideRect(p, 0, 3, GuideW, h - 6); p.Fill();
            p.strokeColor = new Color(1f, 1f, 1f, 0.85f); p.lineWidth = 2f; p.BeginPath(); p.MoveTo(new Vector2(GuideW * 0.5f, 0)); p.LineTo(new Vector2(GuideW * 0.5f, h)); p.Stroke();
            float x = GuideW * 0.5f + Mathf.Clamp(v / range, -1f, 1f) * (GuideW * 0.5f - 6f);
            p.fillColor = col; p.BeginPath(); p.Arc(new Vector2(x, h * 0.5f), 5.5f, 0f, 360f); p.Fill();
        }

        VisualElement GuideBar(System.Action<MeshGenerationContext> draw)
        {
            var v = new VisualElement { pickingMode = PickingMode.Ignore };
            v.style.width = GuideW; v.style.height = GuideBarH; v.style.marginBottom = 4;
            v.generateVisualContent += draw;
            return v;
        }
        static Label GuideLabel() { var l = Mini(12, FontStyle.Normal); l.style.marginBottom = 1; return l; }

        void RefreshGuide(VisualElement root)
        {
            if (_guide == null)
            {
                _guide = new VisualElement { pickingMode = PickingMode.Ignore };
                var st = _guide.style; st.position = Position.Absolute; st.left = 22; st.bottom = 92;
                st.paddingLeft = 10; st.paddingRight = 10; st.paddingTop = 6; st.paddingBottom = 4;
                st.backgroundColor = new Color(0f, 0f, 0f, 0.34f);
                st.borderTopLeftRadius = st.borderTopRightRadius = st.borderBottomLeftRadius = st.borderBottomRightRadius = 10;
                _lSteer = GuideLabel(); _lMain = GuideLabel(); _lJib = GuideLabel(); _lThr = GuideLabel(); _lLean = GuideLabel();
                _gLean = GuideBar(mgc => DrawLean(mgc, _gLeanNow, _gLeanNeed));
                _gSteer = GuideBar(mgc => DrawCentered(mgc, _gErr, 15f, GuideColor(_gErr, 2f, 6f)));
                _gMain = GuideBar(mgc => DrawCentered(mgc, _gMainE, 12f, GuideColor(_gMainE, 2f, 6f)));
                _gJib = GuideBar(mgc => DrawCentered(mgc, _gJibE, 12f, GuideColor(_gJibE, 2f, 6f)));
                _gThr = GuideBar(mgc =>
                {
                    var p = mgc.painter2D;
                    p.fillColor = new Color(1f, 1f, 1f, 0.16f); GuideRect(p, 0, 1, GuideW, GuideBarH - 2); p.Fill();
                    p.fillColor = _gThrCol; GuideRect(p, 0, 1, GuideW * Mathf.Clamp01(_gThrFill), GuideBarH - 2); p.Fill();
                });
                _guide.Add(_lSteer); _guide.Add(_gSteer); _guide.Add(_lMain); _guide.Add(_gMain); _guide.Add(_lJib); _guide.Add(_gJib); _guide.Add(_lThr); _guide.Add(_gThr); _guide.Add(_lLean); _guide.Add(_gLean);
            }
            if (_guide.panel == null) root.Add(_guide);
            var o = _o;
            bool show = Mode != SailingHudMode.Cinematic && o != null && runner != null && runner.Settings != null && helm != null && helm.Manual
                && SmallCatBuoyancy.IsSmallCat(o.BoatClass);
            if (show != _guideShown) { _guideShown = show; _guide.style.display = show ? DisplayStyle.Flex : DisplayStyle.None; }
            if (!show || Time.unscaledTime < _nextGuide) return;
            _nextGuide = Time.unscaledTime + 0.05f;
            var c = runner.Settings.controls;
            bool auto = FoilLabSettings.AutoSheet;

            double twa = System.Math.Abs(o.TwaTrue);
            float gdt = Mathf.Min(Time.unscaledTime - _lastGuideT, 0.5f); _lastGuideT = Time.unscaledTime;
            double target = _steer.Update(o, gdt);
            _gErr = (float)(twa - target);   // + = too far off the wind (head up), - = pinching (bear away)
            _lSteer.text = System.Math.Abs(_gErr) < 2f ? $"Steering: on target ({twa:0}°)"
                : _gErr > 0 ? $"Steering: head up {_gErr:0}° (aim {target:0}°)" : $"Steering: bear away {-_gErr:0}° (aim {target:0}°)";

            _gMainE = (float)o.MainEaseDeg;
            _lMain.text = System.Math.Abs(_gMainE) < 2f ? "Main: on trim"
                : auto ? (_gMainE > 0 ? $"Main: less throttle ({_gMainE:0}° over)" : $"Main: more throttle ({-_gMainE:0}° under)")
                       : (_gMainE > 0 ? $"Main: ease {_gMainE:0}°" : $"Main: sheet in {-_gMainE:0}°");
            bool jibRow = FoilLabSettings.RealisticControls && !auto && (o.JibFlow[0].Valid || o.JibFlow[1].Valid || o.JibFlow[2].Valid);
            if (jibRow != _jibRow) { _jibRow = jibRow; var d = jibRow ? DisplayStyle.Flex : DisplayStyle.None; _lJib.style.display = d; _gJib.style.display = d; }
            if (jibRow)
            {
                _gJibE = (float)o.JibEaseDeg;
                _lJib.text = System.Math.Abs(_gJibE) < 2f ? "Jib: on trim" : _gJibE > 0 ? $"Jib: ease {_gJibE:0}°" : $"Jib: sheet in {-_gJibE:0}°";
            }

            if (auto) { _gThrFill = helm.Power; _gThrCol = new Color(0.45f, 0.85f, 1f); _lThr.text = $"Throttle {Mathf.RoundToInt(helm.Power * 100)} %  (Shift+wheel · X = manual)"; }
            else { _gThrFill = (float)c.MainSheet / 100f; _gThrCol = new Color(0.8f, 0.8f, 0.85f); _lThr.text = $"Main sheet {Mathf.RoundToInt((float)c.MainSheet)} %  (Shift+wheel · X = auto)"; }
            bool leanRow = CatamaranCrewController.LeanValid;
            if (leanRow != _leanRow) { _leanRow = leanRow; var d = leanRow ? DisplayStyle.Flex : DisplayStyle.None; _lLean.style.display = d; _gLean.style.display = d; }
            if (leanRow)
            {
                _gLeanNow = CatamaranCrewController.LeanNow; _gLeanNeed = CatamaranCrewController.LeanNeed;
                float dl = _gLeanNeed - _gLeanNow;
                string keys = FoilLabSettings.RealisticControls ? "Shift / Ctrl" : "S / W";
                _lLean.text = (Mathf.Abs(dl) < 0.1f ? "Lean: right" : dl > 0 ? "Lean: trapeze out more" : "Lean: come in")
                    + $"  {Mathf.RoundToInt(_gLeanNow * 100)} % · need {Mathf.RoundToInt(_gLeanNeed * 100)} %  ({keys})";
            }
            _guide.MarkDirtyRepaint(); _gLean.MarkDirtyRepaint(); _gSteer.MarkDirtyRepaint(); _gMain.MarkDirtyRepaint(); _gJib.MarkDirtyRepaint(); _gThr.MarkDirtyRepaint();
        }

        static Label Mini(int size, FontStyle fs)
        {
            var l = new Label { pickingMode = PickingMode.Ignore };
            l.style.fontSize = size; l.style.unityFontStyleAndWeight = fs; l.style.color = new Color(1f, 1f, 1f, 0.95f);
            l.style.marginTop = 0; l.style.marginBottom = 0; l.style.paddingTop = 0; l.style.paddingBottom = 0;
            return l;
        }

        // Compass-style dial, bow up: a ring, a tick at the bow and a needle toward where the apparent wind comes from.
        void DrawDial(MeshGenerationContext mgc)
        {
            var p = mgc.painter2D; Vector2 c = new Vector2(27, 27); const float R = 23f;
            p.lineWidth = 2f; p.strokeColor = new Color(1f, 1f, 1f, 0.55f);
            p.BeginPath(); p.Arc(c, R, 0f, 360f); p.Stroke();
            p.strokeColor = new Color(1f, 1f, 1f, 0.9f); p.lineWidth = 2.5f;
            p.BeginPath(); p.MoveTo(c + new Vector2(0, -R - 2)); p.LineTo(c + new Vector2(0, -R + 5)); p.Stroke();   // bow
            float a = _awaDeg * Mathf.Deg2Rad;   // + = wind from starboard
            var dir = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
            p.strokeColor = new Color(0.45f, 0.85f, 1f, 1f); p.lineWidth = 3f;
            p.BeginPath(); p.MoveTo(c + dir * R); p.LineTo(c + dir * 6f); p.Stroke();
            p.fillColor = new Color(0.45f, 0.85f, 1f, 1f); p.BeginPath(); p.Arc(c + dir * R, 3.2f, 0f, 360f); p.Fill();
        }
    }
}
