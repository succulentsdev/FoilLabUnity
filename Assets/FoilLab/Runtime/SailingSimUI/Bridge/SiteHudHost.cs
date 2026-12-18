// SiteHudHost.cs - wires SiteHud (foil-lab's in-game dock, panel, foil switcher, demo card and toasts) to the sim:
// the telemetry feed (as FoilLabTelemetry), the camera buttons (CameraRig), the Menu button (the pause menu) and every
// panel row, with the same hookups FoilLabPanel uses (runner.Settings.controls, ManualHelm, EnvironmentView,
// FirewatchView, the takeoff demo, the course autopilot's phase toasts). As in app.js, touching a helm control
// (point of sail, sheets, crew) takes the boat off the autopilot and stops the demo.
using System;
using System.Collections.Generic;
using FoilLab;
using FoilLab.Sim;
using UnityEngine;

namespace SailingSim.UI.Bridge
{
    public sealed class SiteHudHost : MonoBehaviour, ISiteHudHost
    {
        // app.js WATER_LOOKS (FoilLabPanel): sea size, palette water colours (near, far; -1 = the sky look's), flatness (NaN = keep)
        static readonly (string id, string label, double amp, int near, int far, double flat)[] WaterLooks =
        {
            ("lake", "Lake (default)", 1, -1, -1, double.NaN), ("glass", "Glassy", 0.2, -1, -1, 0.45), ("mirror", "Mirror calm", 0.04, -1, -1, 0.25),
            ("alpine", "Alpine clear", 0.7, 0x2fa8b0, 0x1a5f8c, double.NaN), ("lagoon", "Tropical lagoon", 0.6, 0x22d0c4, 0x0e86b8, double.NaN),
            ("emerald", "Emerald", 1, 0x1f9a6a, 0x0e5a4a, double.NaN), ("glacial", "Glacial milk", 0.8, 0x8ac8c4, 0x5a9aa8, 0.7),
            ("tannin", "Tannin / bog", 0.8, 0x6a4a2a, 0x2a1e14, double.NaN), ("ocean", "Deep ocean", 2.2, 0x1a4a8a, 0x0a2050, double.NaN),
            ("rough", "Rough & grey", 3.0, 0x4a5a60, 0x26343a, 0.45),
        };
        // app.js WINDS
        static readonly (string id, string label, double gust, double shift)[] Winds = { ("steady", "Steady", 0, 0), ("gusty", "Gusty", 0.25, 0), ("shifty", "Shifty", 0.25, 10) };
        static readonly FoilType[] FoilOrder = { FoilType.J, FoilType.Z, FoilType.T, FoilType.N };

        SimRunner _runner; ManualHelm _helm; CourseView _course; EnvironmentView _env; CameraRig _rig; FirewatchView _fw;
        PauseMenuController _pause; SiteHud _hud;
        int _water, _sky = -1, _demoStage = -1; string _lastPhase; bool _demoDone;

        SimControls C => _runner != null && _runner.Settings != null ? _runner.Settings.controls : null;

        /// <summary>Builds the HUD under parent and fills its panel.</summary>
        public SiteHud Begin(SimRunner runner, PauseMenuController pause, Transform parent)
        {
            _runner = runner; _pause = pause;
            _helm = FindFirstObjectByType<ManualHelm>();
            _course = FindFirstObjectByType<CourseView>();
            _env = FindFirstObjectByType<EnvironmentView>();
            _rig = FindFirstObjectByType<CameraRig>();
            _fw = FindFirstObjectByType<FirewatchView>();
            CameraRig.PointerOverUI = () => UIInput.PointerOverUI;   // drags and wheel zoom start only on the open view
            _hud = SiteHud.Create(parent, this);
            BuildPanel();
            return _hud;
        }

        void OnDestroy() { if (_runner != null && _runner.Demo != null && _runner.Demo.Playing) _runner.StopDemo(); }

        // ------------------------------------------------------------------ ISiteHudHost
        public bool ReadTelemetry(ref SiteTelemetry t)
        {
            var sim = _runner != null ? _runner.Sim : null;
            var o = sim != null ? sim.Out : null;
            if (o == null) return false;
            int lee = o.CrewSide > 0 ? 0 : 1;
            t.SpeedKt = (float)(o.U / SimMath.KT);
            t.RideCm = (float)(o.Ride * 100);
            t.PitchDeg = (float)(o.Pitch * SimMath.R2D);
            t.RollDeg = (float)(-o.Roll * o.CrewSide * SimMath.R2D);
            t.LiftPct = (float)o.LiftPct;
            t.Vent = o.Ventilating != null && o.Ventilating.Length > lee && o.Ventilating[lee];
            t.RakeDeg = (float)o.Rake;
            t.AutoRake = o.AutoRake && Math.Abs(o.Rake - sim.Ctl.Rake) > 0.05;
            t.RudderDeg = (float)o.RudderDeg;
            t.HasTiller = o.HasTillerModel; t.TillerN = (float)o.TillerForceN;
            t.WindKt = (float)o.WindKt;
            t.Puff = (float)o.Puff;
            t.ShiftDeg = (float)o.WindShiftDeg;
            t.Flight = (float)o.Flight;
            return true;
        }

        public string BoatName => _runner != null && _runner.Sim != null ? _runner.Sim.Boat.Name : "Foil Lab";

        public string Camera
        {
            get
            {
                if (_rig == null || _rig.InIntro) return null;
                switch (_rig.Current)
                {
                    case CameraRig.Preset.Follow: return "follow";
                    case CameraRig.Preset.Bow: return "bow";
                    case CameraRig.Preset.Fpv: return "fpv";
                    case CameraRig.Preset.Orbit: return "orbit";
                    default: return null;
                }
            }
        }

        public void SetCamera(string id)
        {
            if (_rig == null) return;
            _rig.Choose(id == "bow" ? CameraRig.Preset.Bow : id == "fpv" ? CameraRig.Preset.Fpv : id == "orbit" ? CameraRig.Preset.Orbit : CameraRig.Preset.Follow);
        }

        public void OpenMenu() { if (_pause != null) _pause.Open(); }

        bool Hobie => _runner != null && _runner.Sim != null && _runner.Sim.Boat.Id == "hobie";
        public bool HasFoilChoice => Hobie;
        public int Foil => C != null ? Array.IndexOf(FoilOrder, C.Foil) : -1;
        public void SetFoil(int i)
        {
            if (C == null || i < 0 || i >= FoilOrder.Length || C.Foil == FoilOrder[i]) return;
            C.Foil = FoilOrder[i];
        }
        public string FoilName(int i) => i >= 0 && i < FoilOrder.Length ? Foils.Get(FoilOrder[i]).Name : "";
        public string FoilBlurb(int i) => i >= 0 && i < FoilOrder.Length ? Foils.Get(FoilOrder[i]).Blurb : "";

        bool DemoPlaying => _runner != null && _runner.Demo != null && _runner.Demo.Playing;
        public string Driven => DemoPlaying ? "demo" : _helm != null && !_helm.Manual ? "auto" : null;

        // Summary / banner text: rebuilt only when the numbers behind them change (they are polled at 10 Hz and must not allocate at rest)
        int _sumKey = int.MinValue; string _sumStr = "";
        public string Summary
        {
            get
            {
                var c = C; if (c == null) return "";
                string d = Driven;
                int key = Mathf.RoundToInt((float)c.Tws * 10) * 100003 + Mathf.RoundToInt((float)c.Twa) * 17 + (Hobie ? 1 + (int)c.Foil * 2 : 0) * 5 + (d == "auto" ? 1 : d == "demo" ? 2 : 0);
                if (key == _sumKey) return _sumStr;
                _sumKey = key;
                string s = c.Tws.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " kt · "
                    + (Hobie ? Foils.Get(c.Foil).Name : Mathf.RoundToInt((float)c.Twa) + "°");
                return _sumStr = d == "auto" ? s + " · auto" : d == "demo" ? s + " · demo" : s;
            }
        }

        // the top banner: venue (or the boat) over "phase · 15 kt · 240°"
        int _banKey = int.MinValue; string _banTitle = "", _banDetail = "";
        public bool ReadBanner(ref string title, ref string detail)
        {
            var c = C; if (c == null) return false;
            var ca = _course != null ? _course.Course : null;
            string phase = ca != null && ca.Enabled ? ca.Phase : null;
            var v = SailingSession.Venue;
            string name = v != null && !string.IsNullOrEmpty(v.displayName) ? v.displayName : BoatName;
            int key = Mathf.RoundToInt((float)c.Tws * 2) * 1009 + Mathf.RoundToInt((float)c.Twa) * 7 + (phase == null ? 0 : phase.Length * 31 + phase[0]) * 3;
            if (key != _banKey || !ReferenceEquals(name, _banName))
            {
                _banKey = key; _banName = name; _banTitle = name;
                string wind = c.Tws.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " KT · " + Mathf.RoundToInt((float)c.Twa) + "°";
                _banDetail = phase != null ? PhaseLabel(phase) + " · " + wind : wind;
            }
            title = _banTitle; detail = _banDetail;
            return true;
        }
        string _banName;
        static string PhaseLabel(string p) => p == "gybe" ? "Gybing" : p == "reach-east" ? "Reaching east" : p == "reach-west" ? "Reaching west" : p == "capsized" ? "Capsized" : char.ToUpperInvariant(p[0]) + p.Substring(1);

        // ------------------------------------------------------------------ the panel (ui.js sections, as in game)
        void BuildPanel()
        {
            var h = _hud;

            var foilSec = h.Section("Foil design");
            h.Seg(new[] { "J", "Z", "T", "N" }, () => Foil, SetFoil);
            h.When(foilSec, () => Hobie);

            h.Section("Takeoff demo");
            h.DemoRow(PlayDemo, ResetDemo, () => DemoPlaying, () => _demoDone ? TakeoffDemo.StageKeys.Length : DemoPlaying ? _demoStage : -1, TakeoffDemo.StageKeys.Length);
            h.Note(() => _demoNote);

            h.Section("Wind & heading");
            h.Range("True wind", 4, 30, 0.5f, null, () => C != null ? (float)C.Tws : 14, v => { if (C != null) C.Tws = Snap(v, 0.5); }, v => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " kt", "4 kt", "30 kt");
            h.Range("Point of sail", 40, 180, 1, null, () => C != null ? (float)C.Twa : 100, v => { if (C != null) C.Twa = Math.Round(v); TakeHelm(); }, v => Mathf.RoundToInt(v) + "° · " + PointOfSail(v), "40° upwind", "180° run");

            h.Section("Conditions");
            h.Seg(new[] { "Night", "Day" }, () => _env == null ? -1 : _env.Day ? 1 : 0, i => { if (_env != null) _env.Day = i == 1; });
            h.Seg(new[] { "Calm", "Chop" }, () => _runner == null ? -1 : _runner.Settings.waveMode == WaveMode.Chop ? 1 : 0, i => SetSea(i == 1 ? WaveMode.Chop : WaveMode.Calm));
            h.Seg(new[] { "Firewatch", "Classic" }, () => _fw == null || _fw.P == null ? -1 : _fw.P.FwWater ? 0 : 1, i =>
            {
                if (_fw == null) return;
                _fw.SetWaterMode(i == 0);
                _hud.Toast(i == 0 ? "Firewatch water: palette body colours, sky horizon at grazing angles." : "Classic water: the green see-through body, lit by the firewatch sun.");
            });
            h.Seg(new[] { "Auto loop", "Manual" }, () => _helm == null ? -1 : _helm.Manual ? 1 : 0, i => { if (_helm != null) _helm.Manual = i == 1; });
            h.Note(HelmLine);
            h.Seg(new[] { "Full", "Sport", "Sim" }, () => _helm == null ? -1 : (int)_helm.Level, i => SetAssist((ManualHelm.Assist)i));
            h.Seg(Array.ConvertAll(Winds, w => w.label), WindIndex, SetWind);

            h.Section("Scene");
            var skyNames = Array.ConvertAll(PaletteData.SkyPresets, k => char.ToUpperInvariant(k[0]) + k.Substring(1));
            h.Pick("Sky", skyNames, () => _sky, SetSky);
            h.Pick("Water", Array.ConvertAll(WaterLooks, w => w.label), () => _water, SetWater);

            h.Section("Trim");
            h.Range("Mainsheet", 0, 100, 1, null, () => C != null ? (float)C.MainSheet : 70, v => { if (C != null) C.MainSheet = Math.Round(v); TakeHelm(); }, v => Mathf.RoundToInt(v) + " %", "Eased", "Sheeted in");
            h.Range("Jib sheet", 0, 100, 1, null, () => C != null ? (float)C.JibSheet : 65, v => { if (C != null) C.JibSheet = Math.Round(v); TakeHelm(); }, v => Mathf.RoundToInt(v) + " %", "Eased", "Sheeted in");

            h.Section("Crew");
            h.Range("Fore / aft", -1, 1, 0.05f, 0f, () => C != null ? (float)C.CrewX : 0, SetCrewX,
                v => Mathf.Abs(v) < 0.025f ? "Centred" : (v > 0 ? "Fwd " : "Aft ") + Mathf.RoundToInt(Mathf.Abs(v) * 100) + " %", "Aft", "Fwd");
            var modes = (CrewMode[])Enum.GetValues(typeof(CrewMode));
            h.Seg(Array.ConvertAll(modes, m => m.ToString()), () => C != null ? Array.IndexOf(modes, C.CrewMode) : -1, i => SetCrewMode(modes[i]));
            var mass = h.Range("Crew mass", 50, 190, 5, null, () => C != null && C.CrewMassOverride.HasValue ? (float)C.CrewMassOverride.Value : _runner != null && _runner.Sim != null ? (float)_runner.Sim.Boat.Mass.Crew : 140f,
                v => { if (C != null) C.CrewMassOverride = Snap(v, 5); }, v => Mathf.RoundToInt(v) + " kg", "50 kg", "190 kg");
            h.When(mass, SmallCat);
            // a two-up boat sailed solo (Hobie 16): the unseen skipper's weight. Auto fades it in from 4 to 14 kt of wind
            var twoUps = (TwoUp[])Enum.GetValues(typeof(TwoUp));
            var twoUp = h.Seg(new[] { "Solo weight", "Two-up: auto", "Two-up weight" }, () => C != null ? Array.IndexOf(twoUps, C.TwoUp) : -1, i => { if (C != null) C.TwoUp = twoUps[i]; });
            h.When(twoUp, () => _runner != null && _runner.Sim != null && _runner.Sim.Boat.Mass.GhostMax > 0);
            var real = h.Seg(new[] { "Standard cat", "Realistic cat" }, () => _runner == null ? -1 : _runner.Settings.smallCatRealisticMode ? 1 : 0, i => SetRealistic(i == 1));
            h.When(real, () => SmallCat() && !SmallCatBuoyancy.AlwaysRealistic(_runner.Sim.Boat.Id));

            h.Section("Foil rake");
            h.Range("Foil rake", -2, 6, 0.25f, 0f, () => C != null ? (float)C.Rake : 2, v =>
            {
                if (C == null) return;
                C.Rake = Snap(v, 0.25);
                if (C.AutoRake) { C.AutoRake = false; _hud.Toast("Auto rake off: you set the rake. Turn Auto rake back on under Foil rake."); }
            }, v => (v >= 0 ? "+" : "−") + Mathf.Abs(v).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "°", "−2°", "+6°");
            h.Seg(new[] { "Auto rake", "Fixed rake" }, () => C == null ? -1 : C.AutoRake ? 0 : 1, i => { if (C != null) C.AutoRake = i == 0; });
        }

        static double Snap(float v, double step) => Math.Round(v / step) * step;
        // ui.js pointOfSail
        static string PointOfSail(float twa) => twa < 52 ? "Close-hauled" : twa < 75 ? "Close reach" : twa < 110 ? "Beam reach" : twa < 155 ? "Broad reach" : "Run";
        bool SmallCat() => _runner != null && _runner.Sim != null && SmallCatBuoyancy.IsSmallCat(_runner.Sim.Boat.Id);

        // app.js: only the helm (heading, sheets, crew) takes the boat off the autopilot; it also ends the demo
        void TakeHelm()
        {
            if (DemoPlaying) { _runner.StopDemo(); _demoNote = ""; _hud.HideStage(); }
            if (_helm != null && !_helm.Manual) { _helm.Manual = true; _hud.Toast("You have the helm (Manual)."); }
        }

        void SetAssist(ManualHelm.Assist a)
        {
            if (_helm == null) return;
            _helm.Level = a;
            _hud.Toast(a == ManualHelm.Assist.Full ? "Full assists: the crew trims, hikes, sets the rake and dumps the main in a gust. Shift/Ctrl = power."
                : a == ManualHelm.Assist.Sport ? "Sport: you trim the sheets (Shift/Ctrl). The crew still hikes, sets the rake and dumps the main in a gust."
                : "Sim: Shift/Ctrl sheets, R/V crew out / in, Z/X rake. The crew only dumps the main as a last resort.");
        }

        int WindIndex()
        {
            if (C == null) return -1;
            for (int i = 0; i < Winds.Length; i++) if (C.Gust == Winds[i].gust && C.Shift == Winds[i].shift) return i;
            return -1;
        }

        void SetWind(int i)
        {
            if (C == null) return;
            var w = Winds[i]; C.Gust = w.gust; C.Shift = w.shift;
            _hud.Toast(w.id == "steady" ? "Steady wind." : w.id == "gusty" ? "Gusty: puffs about a quarter over the mean wind roll down the lake." : "Shifty: puffs plus slow shifts of up to about 10°.");
        }

        // app.js onSea: waves.setMode and the spectrum's message
        void SetSea(WaveMode m)
        {
            if (_runner == null) return;
            _runner.Settings.waveMode = m;
            _runner.Waves?.SetMode(m);
            bool chop = m == WaveMode.Chop;
            var sp = _runner.Settings.spectrum;
            _hud.Toast(sp == WaveSpectrum.Jonswap ? (chop ? "Chop on: the wind sea builds about a third steeper over a few seconds." : "Calm: the 10 kt NW lake chop, sized by the wind.")
                : sp == WaveSpectrum.Gerstner4 ? (chop ? "Chop on: short wind chop on top of the swell. It builds over a few seconds." : "Swell only: four lake swells, sized by the wind.")
                : chop ? "Chop on: the short, steep wind waves that 10 to 15 kt raises on the lake. It builds over a few seconds." : "Calm water: just the breeze ripple.");
        }

        // palette.js SKY_PRESETS: at night it switches to day first (app.js onScene)
        void SetSky(int i)
        {
            if (_fw == null || i < 0) return;
            _sky = i;
            if (_env != null && !_env.Day) _env.Day = true;
            _fw.SetSky(PaletteData.SkyPresets[i]);
        }

        // app.js WATER_LOOKS: palette.js setWaterLook plus the sea size
        void SetWater(int i)
        {
            if (i < 0) return;
            _water = i;
            var W = WaterLooks[i];
            if (_fw != null && _fw.P != null)
            {
                var c = new Dictionary<string, int>(); if (W.near >= 0) { c["waterNear"] = W.near; c["waterFar"] = W.far; }
                var n = new Dictionary<string, double>(); if (!double.IsNaN(W.flat)) n["waterFlat"] = W.flat;
                _fw.P.SetWaterLook(c, n); _fw.Changed();
            }
            if (_runner == null) return;
            _runner.Settings.waveAmplitude = (float)W.amp;
            _runner.Waves?.SetAmpScale(W.amp);
        }

        void SetCrewX(float v)
        {
            if (C == null) return;
            C.CrewX = Snap(v, 0.05);
            var cc = CatamaranCrewController.ActiveInstance;
            if (cc != null && cc.ManualCrewActive) cc.Model.SetNormalizedPosition(C.CrewX, cc.Model.LateralNorm, cc.Model.TrapezeExtension);
            TakeHelm();
        }

        void SetCrewMode(CrewMode m)
        {
            if (C == null) return;
            C.CrewMode = m;
            var cc = CatamaranCrewController.ActiveInstance;
            if (cc != null && cc.ManualCrewActive) cc.Model.SetStance((CatamaranCrewStance)(int)m);
            TakeHelm();
        }

        void SetRealistic(bool on)
        {
            if (_runner == null) return;
            _runner.Settings.smallCatRealisticMode = on;
            if (C != null) { C.SmallCatRealistic = on; if (!on) C.CrewMassOverride = null; }
            if (on) _hud.Toast("Realistic small-cat displacement, dry+crew weight ratio, and stern squat enabled (H14/H16/N17).");
        }

        // ------------------------------------------------------------------ takeoff demo (demo.js)
        string _demoNote = "";

        void PlayDemo()
        {
            if (_runner == null) return;
            if (_helm != null) _helm.Manual = true;
            if (_course != null && _course.Course != null && _course.Course.Enabled) _course.Course.Stop();
            var d = _runner.PlayDemo(); if (d == null) return;
            _demoDone = false; _demoStage = 0; _demoNote = "";
            d.OnStage = st => { _demoStage = st.Index; _demoNote = st.Title + ": " + st.Text; _hud.ShowStage(st.Index, st.Count, st.Title, st.Text); };
            d.OnToast = msg => _hud.Toast(msg);
            d.OnCamera = (p, dur) =>
            {
                if (_rig == null) return;
                _rig.Choose(p == "bow" || p == "foil" ? CameraRig.Preset.Bow : p == "orbit" || p == "free" ? CameraRig.Preset.Orbit
                    : p == "fpv" || p == "helm" ? CameraRig.Preset.Fpv : p == "lowwater" || p == "lowWater" ? CameraRig.Preset.LowWater : CameraRig.Preset.Follow);
            };
            d.OnDone = () => { _demoDone = true; _demoNote = "Done. Play again, or take the helm."; _hud.HideStage(4f); };
        }

        public void ResetDemo()
        {
            if (_runner == null) return;
            _runner.StopDemo(); _runner.ResetBoat();
            _demoDone = false; _demoStage = -1; _demoNote = "";
            _hud.HideStage();
        }

        // ------------------------------------------------------------------ helm status line (FoilLabHud / app.js manualStatus)
        // the line only changes when one of the numbers in it does: key them, rebuild the string on a change
        string _helmLine = ""; long _helmKey = long.MinValue; string _helmPhase, _helmGybe, _helmKeeper;
        string HelmLine()
        {
            var o = _runner != null && _runner.Sim != null ? _runner.Sim.Out : null;
            var c = C; var helm = _helm;
            if (o == null || c == null) return "";
            var ca0 = _course != null ? _course.Course : null;
            long key = (helm != null && helm.Manual ? 1 : 0) | ((long)(helm != null ? (int)helm.Level : 0) << 1)
                | ((long)Mathf.RoundToInt(helm != null ? helm.Power * 100 : 0) << 4) | ((long)Mathf.RoundToInt((float)c.MainSheet) << 11)
                | ((long)(Mathf.RoundToInt((float)o.RudderDeg) + 128) << 18) | ((long)Mathf.RoundToInt((float)c.Twa) << 27)
                | ((long)(CatamaranCrewController.SmallCatActiveNow ? 1 : 0) << 36) | ((long)(CatamaranCrewController.PlayerWalking ? 1 : 0) << 37)
                | ((long)(int)c.Helm << 38) | ((long)(ca0 != null && ca0.Enabled ? 1 : 0) << 41) | ((long)(SmallCatBuoyancy.IsSmallCat(o.BoatClass) ? 1 : 0) << 42);
            string ph = ca0 != null ? ca0.Phase : null, gy = ca0 != null ? ca0.GybeStage : null, kp = ca0 != null ? ca0.KeeperMode : null;
            if (key == _helmKey && ph == _helmPhase && gy == _helmGybe && kp == _helmKeeper) return _helmLine;
            _helmKey = key; _helmPhase = ph; _helmGybe = gy; _helmKeeper = kp;
            return _helmLine = BuildHelmLine(o, c, helm);
        }

        string BuildHelmLine(SimOutput o, SimControls c, ManualHelm helm)
        {
            bool smallCat = SmallCatBuoyancy.IsSmallCat(o.BoatClass);
            string helmLine;
            if (helm != null && helm.Manual)
            {
                string lvl = helm.Level == ManualHelm.Assist.Full ? "Full" : helm.Level == ManualHelm.Assist.Sim ? "Sim" : "Sport";
                bool crewKeys = CatamaranCrewController.SmallCatActiveNow;   // small cat: the wheel trims, Ctrl is the crew's
                string pw = crewKeys
                    ? (helm.Level == ManualHelm.Assist.Full ? $"Power {Mathf.RoundToInt(helm.Power * 100)} % \u00b7 wheel power" : $"Main {Mathf.RoundToInt((float)c.MainSheet)} % \u00b7 wheel sheets")
                    : (helm.Level == ManualHelm.Assist.Full ? $"Power {Mathf.RoundToInt(helm.Power * 100)} % \u00b7 Shift/Ctrl power" : $"Main {Mathf.RoundToInt((float)c.MainSheet)} % \u00b7 Shift/Ctrl sheets");
                string steer = crewKeys
                    ? (CatamaranCrewController.PlayerWalking ? "WASD walk \u00b7 Ctrl crouch \u00b7 F tiller \u00b7 walk into the rail to sit"
                        : c.Helm == HelmMode.Rudder ? $"tiller {Mathf.RoundToInt((float)o.RudderDeg)}\u00b0 \u00b7 A/D steer \u00b7 [/] trim \u00b7 Tab 1st person" : "A/D steer")
                    : (c.Helm == HelmMode.Rudder ? $"tiller {Mathf.RoundToInt((float)o.RudderDeg)}\u00b0 \u00b7 A/D steer \u00b7 [/] trim" : "A/D steer");
                string extra = smallCat
                    ? (helm.Level == ManualHelm.Assist.Sim ? " \u00b7 Z/X rake" : "")
                    : (helm.Level == ManualHelm.Assist.Sim ? " \u00b7 R/V crew \u00b7 Z/X rake" : " \u00b7 auto-weight");
                helmLine = $"Manual {lvl} \u00b7 {pw}{extra} \u00b7 {steer}";
            }
            else
            {
                var ca = _course != null ? _course.Course : null;
                helmLine = ca != null && ca.Enabled ? $"Autopilot \u00b7 {ca.Phase}{(ca.GybeStage != null ? " (" + ca.GybeStage + ")" : "")} \u00b7 TWA {Mathf.RoundToInt((float)c.Twa)}\u00b0 \u00b7 P to take the helm \u00b7 G gybe"
                    : $"Autopilot \u00b7 holding TWA {Mathf.RoundToInt((float)c.Twa)}\u00b0 \u00b7 P to take the helm";
            }
            if (helm != null && helm.Manual && _course != null && _course.Course != null && _course.Course.KeeperMode != null) helmLine += $" \u00b7 shore keeper: {_course.Course.KeeperMode}";
            return helmLine;
        }

        // the course autopilot's phase changes, as FoilLabPanel toasts them
        void Update()
        {
            var ca = _course != null ? _course.Course : null;
            if (ca == null || _hud == null || ca.Phase == _lastPhase) return;
            if (_lastPhase != null && ca.Enabled)
            {
                string msg = ca.Phase == "gybe" ? "Gybing: bearing away through dead downwind." : ca.Phase == "reach-east" ? "Reaching east toward the Resort."
                    : ca.Phase == "reach-west" ? "Reaching west toward NIC." : ca.Phase == "capsized" ? "Capsized: righting the boat." : "";
                _hud.Toast(msg);
            }
            _lastPhase = ca.Phase;
        }
    }
}
