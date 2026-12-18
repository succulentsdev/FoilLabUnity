// FoilLabOptionsScreen.cs — the Settings and Controls overlays the title screen and the in-game menu open: full-screen
// modal cards built in code with FoilLabPanel's look. Settings writes FoilLabSettings; Controls lists keyboard and pad.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FoilLab
{
    internal static class FoilLabOptionsScreen
    {
        static VisualElement Modal(string kicker, string title, Action close, out VisualElement body)
        {
            var scrim = new VisualElement();
            var s = scrim.style; s.position = Position.Absolute; s.left = 0; s.right = 0; s.top = 0; s.bottom = 0;
            s.backgroundColor = new Color(0, 0, 0, 0.6f); s.alignItems = Align.Center; s.justifyContent = Justify.Center;
            var card = new VisualElement(); scrim.Add(card);
            var c = card.style; c.width = 620; c.maxWidth = new Length(94, LengthUnit.Percent); c.maxHeight = new Length(90, LengthUnit.Percent);
            c.backgroundColor = new Color(0.04f, 0.07f, 0.11f, 0.97f); c.SetRadius(18); c.SetPadding(18, 22); c.SetBorder(1);
            c.borderTopColor = c.borderBottomColor = c.borderLeftColor = c.borderRightColor = new Color(1, 1, 1, 0.12f);
            var bar = FoilLabPanel.Row(); bar.style.justifyContent = Justify.SpaceBetween; bar.style.alignItems = Align.Center; card.Add(bar);
            var heads = new VisualElement(); bar.Add(heads);
            heads.Add(FoilLabPanel.Text(kicker, 11, FoilLabPanel.Dim));
            heads.Add(FoilLabPanel.Text(title, 24, FoilLabPanel.Ink));
            var x = FoilLabPanel.Btn("✕", close); x.tooltip = "Close (Esc)"; bar.Add(x);
            var scroll = new ScrollView(); scroll.style.flexGrow = 1; scroll.style.flexShrink = 1; scroll.style.marginTop = 10; card.Add(scroll);
            body = scroll;
            var done = FoilLabPanel.Btn("Done", close);
            var d = done.style; d.alignSelf = Align.FlexEnd; d.marginTop = 12; d.backgroundColor = FoilLabPanel.Accent; d.color = new Color(0.02f, 0.06f, 0.1f); d.SetPadding(8, 24); d.SetRadius(18); d.fontSize = 15;
            card.Add(done);
            scrim.schedule.Execute(() => done.Focus());
            return scrim;
        }

        static VisualElement Line(VisualElement parent, string label)
        {
            var row = FoilLabPanel.Row(); parent.Add(row);
            var r = row.style; r.alignItems = Align.Center; r.justifyContent = Justify.SpaceBetween; r.minHeight = 40; r.borderBottomWidth = 1; r.borderBottomColor = new Color(1, 1, 1, 0.06f);
            var l = FoilLabPanel.Text(label, 15, FoilLabPanel.Ink); l.style.flexShrink = 0; l.style.marginRight = 16; row.Add(l);
            return row;
        }

        /// <summary>A ‹ value › stepper: pad- and keyboard-friendly where a dropdown is not.</summary>
        static void Cycle(VisualElement parent, string label, IList<string> options, Func<int> get, Action<int> set)
        {
            var row = Line(parent, label);
            var box = FoilLabPanel.Row(); box.style.alignItems = Align.Center; row.Add(box);
            var val = FoilLabPanel.Text("", 15, FoilLabPanel.Accent); val.style.minWidth = 170; val.style.unityTextAlign = TextAnchor.MiddleCenter;
            void Show() => val.text = options[Mathf.Clamp(get(), 0, options.Count - 1)];
            void Step(int d) { int i = (get() + d + options.Count) % options.Count; set(i); Show(); }
            box.Add(FoilLabPanel.Btn("‹", () => Step(-1))); box.Add(val); box.Add(FoilLabPanel.Btn("›", () => Step(1)));
            Show();
        }

        static void SliderLine(VisualElement parent, string label, float min, float max, Func<float> get, Action<float> set, Func<float, string> fmt)
        {
            var row = Line(parent, label);
            var box = FoilLabPanel.Row(); box.style.alignItems = Align.Center; box.style.flexGrow = 1; box.style.maxWidth = 300; row.Add(box);
            var sl = new Slider(min, max) { value = get() }; sl.style.flexGrow = 1; box.Add(sl);
            var val = FoilLabPanel.Text(fmt(get()), 14, FoilLabPanel.Accent); val.style.minWidth = 52; val.style.unityTextAlign = TextAnchor.MiddleRight; box.Add(val);
            sl.RegisterValueChangedCallback(e => { set(e.newValue); val.text = fmt(e.newValue); });
        }

        static void Toggle(VisualElement parent, string label, Func<bool> get, Action<bool> set) =>
            Cycle(parent, label, new[] { "Off", "On" }, () => get() ? 1 : 0, i => set(i == 1));

        public static VisualElement Settings(Action close)
        {
            var m = Modal("OPTIONS", "Settings", () => { FoilLabSettings.Save(); close(); }, out var body);
            var disp = FoilLabPanel.Section(body, "Display");
            Cycle(disp, "Window mode", new[] { "Borderless fullscreen", "Exclusive fullscreen", "Windowed" }, () => (int)FoilLabSettings.Mode,
                i => { FoilLabSettings.Mode = (FoilLabSettings.Display)i; FoilLabSettings.Save(); });
            var res = FoilLabSettings.Resolutions();
            var names = new List<string> { "Native" }; foreach (var r in res) names.Add($"{r.x} × {r.y}");
            Cycle(disp, "Resolution", names, () => { int w = FoilLabSettings.Width, h = FoilLabSettings.Height; for (int i = 0; i < res.Count; i++) if (res[i].x == w && res[i].y == h) return i + 1; return 0; },
                i => { if (i == 0) { FoilLabSettings.Width = 0; FoilLabSettings.Height = 0; } else { FoilLabSettings.Width = res[i - 1].x; FoilLabSettings.Height = res[i - 1].y; } FoilLabSettings.Save(); });
            Toggle(disp, "VSync", () => FoilLabSettings.VSync, v => { FoilLabSettings.VSync = v; FoilLabSettings.Save(); });
            var caps = new List<string>(); foreach (var f in FoilLabSettings.FrameCaps) caps.Add(f == 0 ? "Unlimited" : f + " fps");
            Cycle(disp, "Frame cap (VSync off)", caps, () => Mathf.Max(0, Array.IndexOf(FoilLabSettings.FrameCaps, FoilLabSettings.FrameCap)),
                i => { FoilLabSettings.FrameCap = FoilLabSettings.FrameCaps[i]; FoilLabSettings.Save(); });
            var note = FoilLabPanel.Text("Visual quality (Firewatch / Lite) and fine-tuning live in the in-game Menu.", 12, FoilLabPanel.Dim);
            note.style.whiteSpace = WhiteSpace.Normal; note.style.marginTop = 6; disp.Add(note);

            var audio = FoilLabPanel.Section(body, "Audio");
            SliderLine(audio, "Master volume", 0, 1, () => FoilLabSettings.Volume, v => { FoilLabSettings.Volume = v; AudioListener.volume = v; }, v => Mathf.RoundToInt(v * 100) + " %");
            Toggle(audio, "Mute when in background", () => FoilLabSettings.MuteUnfocused, v => FoilLabSettings.MuteUnfocused = v);

            var cam = FoilLabPanel.Section(body, "Camera & HUD");
            SliderLine(cam, "Chase camera field of view", 25f, 55f, () => FoilLabSettings.ChaseFov, v => FoilLabSettings.ChaseFov = v, v => v.ToString("0") + "° (" + (12f / Mathf.Tan(v * 0.5f * Mathf.Deg2Rad)).ToString("0") + " mm)");
            SliderLine(cam, "Helm (first person) field of view", 35f, 75f, () => FoilLabSettings.HelmFov, v => FoilLabSettings.HelmFov = v, v => v.ToString("0") + "° (" + (12f / Mathf.Tan(v * 0.5f * Mathf.Deg2Rad)).ToString("0") + " mm)");
            SliderLine(cam, "Look sensitivity", 0.2f, 3f, () => FoilLabSettings.LookSensitivity, v => FoilLabSettings.LookSensitivity = v, v => v.ToString("0.0") + "×");
            Toggle(cam, "Invert look Y", () => FoilLabSettings.InvertY, v => FoilLabSettings.InvertY = v);
            Toggle(cam, "Wave-slam camera shake", () => FoilLabSettings.CameraShake, v => FoilLabSettings.CameraShake = v);
            Toggle(cam, "Realistic tiller (push / pull mouse steering)", () => FoilLabSettings.RealisticTiller, v => FoilLabSettings.RealisticTiller = v);
            Toggle(cam, "Gamepad rumble", () => FoilLabSettings.PadRumble, v => FoilLabSettings.PadRumble = v);
            Toggle(cam, "Show HUD readout", () => FoilLabSettings.ShowHud, v => FoilLabSettings.ShowHud = v);
            return m;
        }

        static readonly (string action, string keys, string pad)[] Keys =
        {
            ("Steer", "A / D  (or ← / →)", "Left stick ← →"),
            ("Power (Full) · sheets in / out (Sport, Sim)", "Shift / Ctrl  (or ↑ / ↓)", "Left stick ↑ ↓"),
            ("Helm trim", "[ / ]", "LB / RB"),
            ("Walk the deck (bigger boats) · use · leave helm", "Tab · E · E", "— · B / Circle"),
            ("On deck: walk · sprint · crouch · jump", "W A S D · Shift · Ctrl · Space", "Left stick · — · — · A / Cross"),
            ("Crew out / in (Sim)", "R / V", "D-pad ↑ ↓"),
            ("Small-cat helm with the crew in hand (steer · power)", "A / D or ← / → · Shift, ↑ / ↓", "Left stick"),
            ("Mouse tiller: RMB + mouse (rail view: mouse alone, LMB + mouse looks) · centre", "RMB + mouse · Middle click", "—"),
            ("Dump the mainsheet (hold)", "Space", "—"),
            ("Small-cat trampoline · trapeze rail walk", "W A S D · on rail Q/E slide left / right, W up, S down", "—"),
            ("Small-cat hook / unhook · tiller · jib · wire crouch", "F · F · F · Ctrl crouch · R cross", "—"),
            ("Foil rake down / up (Sim)", "Z / X", "D-pad ← →"),
            ("Autopilot on / off", "P", "X / Square"),
            ("Gybe now (autopilot course)", "G", "A / Cross"),
            ("Next camera", "C", "Y / Triangle"),
            ("Look around · zoom", "Mouse (Helm) · Drag / wheel (Free)", "Right stick"),
            ("Assist level Full / Sport / Sim", "1 / 2 / 3", "—"),
            ("Hide HUD", "H", "—"),
            ("Menu · pause", "M or Esc", "Start"),
            ("Close / back", "Esc", "Select / View"),
        };

        public static VisualElement Controls(Action close)
        {
            var m = Modal("HOW TO SAIL", "Controls", close, out var body);
            var intro = FoilLabPanel.Text("You start on the helm. Press P to hand the boat to the autopilot and P again to take it back. " +
                "Bear away to build speed, sheet in, and the foils lift the hulls clear of the water. Too much heel or a hard turn and you will capsize; after a few seconds the crew rights the boat.", 13, FoilLabPanel.Dim);
            intro.style.whiteSpace = WhiteSpace.Normal; intro.style.marginBottom = 8; body.Add(intro);
            var head = FoilLabPanel.Row(); body.Add(head);
            foreach (var (t, w) in new[] { ("ACTION", 300), ("KEYBOARD", 150), ("GAMEPAD", 140) }) { var l = FoilLabPanel.Text(t, 11, FoilLabPanel.Dim); l.style.width = w; head.Add(l); }
            foreach (var k in Keys)
            {
                var row = FoilLabPanel.Row(); row.style.minHeight = 30; row.style.alignItems = Align.Center; row.style.borderBottomWidth = 1; row.style.borderBottomColor = new Color(1, 1, 1, 0.06f); body.Add(row);
                var a = FoilLabPanel.Text(k.action, 14, FoilLabPanel.Ink); a.style.width = 300; a.style.whiteSpace = WhiteSpace.Normal; row.Add(a);
                var kb = FoilLabPanel.Text(k.keys, 14, FoilLabPanel.Accent); kb.style.width = 150; row.Add(kb);
                var pd = FoilLabPanel.Text(k.pad, 14, FoilLabPanel.Ink); pd.style.width = 140; row.Add(pd);
            }
            return m;
        }
    }
}
