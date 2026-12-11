// FoilLabHud.cs — a minimal heads-up readout and the web build's helm keys, until the UI Toolkit panels (ui.js / menu.js)
// are ported: speed, true wind angle, ride height, heel, lift, flight, the helm state line app.js shows in Manual
// (manualStatus), and the camera preset. Keys: M Manual / autopilot (built-in helmsman), 1 / 2 / 3 Full / Sport / Sim
// assists, C next camera (CameraRig), H hide. Drawn as a UI Toolkit label refreshed at 10 Hz (no per-frame IMGUI strings).
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.UIElements;

namespace FoilLab
{
    public sealed class FoilLabHud : MonoBehaviour
    {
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
            if (kb != null && kb.hKey.wasPressedThisFrame) { FoilLabSettings.ShowHud = !FoilLabSettings.ShowHud; PlayerPrefs.Save(); }
            visible = FoilLabSettings.ShowHud;
        }

        void RefreshLabel()
        {
            if (_doc == null)
            {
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
            bool show = visible && _o != null && runner != null && runner.Settings != null;
            _label.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show || Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            var o = _o; var c = runner.Settings.controls;
            double heel = -o.Roll * o.CrewSide * SimMath.R2D;
            bool smallCat = SmallCatBuoyancy.IsSmallCat(o.BoatClass);
            string helmLine;
            if (helm != null && helm.Manual)
            {
                string lvl = helm.Level == ManualHelm.Assist.Full ? "Full" : helm.Level == ManualHelm.Assist.Sim ? "Sim" : "Sport";
                bool crewKeys = CatamaranCrewController.ManualOverrideActive;   // small cat, crew in hand: WASD / Ctrl are the crew's
                string pw = crewKeys
                    ? (helm.Level == ManualHelm.Assist.Full ? $"Power {Mathf.RoundToInt(helm.Power * 100)} % · Shift/↓ power" : $"Main {Mathf.RoundToInt((float)c.MainSheet)} % · Shift/↓ sheets")
                    : (helm.Level == ManualHelm.Assist.Full ? $"Power {Mathf.RoundToInt(helm.Power * 100)} % · Shift/Ctrl power" : $"Main {Mathf.RoundToInt((float)c.MainSheet)} % · Shift/Ctrl sheets");
                string steer = crewKeys
                    ? (c.Helm == HelmMode.Rudder ? $"tiller {Mathf.RoundToInt((float)o.RudderDeg)}° · ←/→ steer · [/] trim" : "←/→ steer")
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
                    ? $"\nCrew: Trapeze · Rail {o.CrewForeAftNorm:+0.0;-0.0;0.0} · Wire {o.TrapezeExtension * 100:0} %{(o.SmallCatRealisticActive ? " · Realistic" : "")}   A/D rail walk · W/S wire · E unhook · Ctrl in · Space cross"
                    : $"\nCrew: {(CatamaranCrewStance)o.CrewStance}{(o.CrewCrouch > 0.2 ? " (Crouch)" : "")} · F/A {o.CrewForeAftNorm:+0.0;-0.0;0.0} · Lat {o.CrewLateralNorm:+0.0;-0.0;0.0}{(o.SmallCatRealisticActive ? " · Realistic" : "")}   WASD move · {(o.CanHookTrapeze ? "E trapeze · " : "")}Ctrl crouch · Space cross")
                : "";
            _label.text = $"<b>{o.SpeedKt:0.0} kt</b>   TWA {o.TwaTrue:0}°   ride {o.Ride:0.00} m   heel {heel:0}°   lift {o.LiftPct:0} %   flight {o.Flight * 100:0} %\n"
                + $"{helmLine}\nCamera: {(rig != null ? CameraRig.Label(rig.Current) : "-")} (C)   Assists 1 / 2 / 3   P autopilot   H hide   Esc menu{catLine}";
        }
    }
}
