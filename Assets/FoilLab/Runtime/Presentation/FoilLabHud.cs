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
                    ? (helm.Level == ManualHelm.Assist.Full ? $"Power {Mathf.RoundToInt(helm.Power * 100)} % · wheel power" : $"Main {Mathf.RoundToInt((float)c.MainSheet)} % · wheel sheets")
                    : (helm.Level == ManualHelm.Assist.Full ? $"Power {Mathf.RoundToInt(helm.Power * 100)} % · Shift/Ctrl power" : $"Main {Mathf.RoundToInt((float)c.MainSheet)} % · Shift/Ctrl sheets");
                string steer = crewKeys
                    ? (CatamaranCrewController.PlayerWalking ? "WASD walk · Ctrl crouch · F tiller · walk into the rail to sit"
                        : c.Helm == HelmMode.Rudder ? $"tiller {Mathf.RoundToInt((float)o.RudderDeg)}° · Q/E steer · [/] trim · Tab 1st person" : "Q/E steer")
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
                    ? $"\nCrew: Trapeze · Rail {o.CrewForeAftNorm:+0.0;-0.0;0.0} · Wire {o.TrapezeExtension * 100:0} %{(o.SmallCatRealisticActive ? " · Realistic" : "")}   A/D slide rail · Q/E steer · F unhook · Ctrl in · Space cross"
                    : $"\nCrew: {(CatamaranCrewStance)o.CrewStance}{(o.CrewCrouch > 0.2 ? " (Crouch)" : "")} · F/A {o.CrewForeAftNorm:+0.0;-0.0;0.0} · Lat {o.CrewLateralNorm:+0.0;-0.0;0.0}{(o.SmallCatRealisticActive ? " · Realistic" : "")}   WASD move · {(o.CanHookTrapeze ? "F trapeze · " : "")}Ctrl crouch · Space cross")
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
