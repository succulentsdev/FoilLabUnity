// SimRunner.cs — owns the simulation for a scene: steps FoilSim and the shared WaveModel on Unity's fixed loop at 120 Hz,
// keeps the last two poses for render interpolation, and mirrors headline telemetry into the Inspector.
//
// Timing: FixedUpdate runs at Time.fixedDeltaTime = 1/120 s, and each call advances the sim by exactly 1/120 s (a double,
// not the float fixedDeltaTime), so a run is deterministic and matches the web build's fixed step. Time.maximumDeltaTime
// is set to 0.1 s, the same catch-up cap as physics.js advance() (min(dt, 0.1)).
using System;
using FoilLab.Sim;
using Unity.Profiling;
using UnityEngine;

namespace FoilLab
{
    [DefaultExecutionOrder(-100)]
    public sealed class SimRunner : MonoBehaviour
    {
        [SerializeField] FoilLabSimSettings settings;
        [Tooltip("Apply edits to the settings' controls while playing (Inspector tuning)")]
        [SerializeField] bool liveControls = true;
        [SerializeField] bool paused;
        [Tooltip("Experimental fixed-step vertical pressure response on realism hulls. Leave off for baseline sailing.")]
        [SerializeField] bool experimentalHullPressure;
        [Tooltip("Optional live-tuning asset (multipliers on the class baseline). Edit it in Play Mode; changes persist. " +
                 "Empty: the class's own Resources/BoatTuning/{id} asset is used.")]
        [SerializeField] BoatTuningPreset tuning;
        BoatTuningPreset _tuning;
        int _tuningRev = -1;
        /// <summary>The tuning in effect: the assigned asset, else the active class's Resources/BoatTuning/{id}, else none.</summary>
        public BoatTuningPreset Tuning => _tuning;

        [Header("Telemetry (read only)")]
        [SerializeField] float speedKt;
        [SerializeField] float rideM, heelDeg, pitchDeg, leewayDeg, twaTrueDeg, rudderDeg, windKt, flight, liftPct;
        [SerializeField] bool capsized;

        public FoilSim Sim { get; private set; }
        public WaveModel Waves { get; private set; }
        public TakeoffDemo Demo { get; private set; }
        public FoilLabSimSettings Settings => settings;
        public bool Paused { get => paused; set => paused = value; }

        /// <summary>Raised after the sim is (re)built: a new boat class means new geometry for the views.</summary>
        public event Action Rebuilt;
        /// <summary>Raised after every fixed step.</summary>
        public event Action<SimOutput> Stepped;

        static readonly ProfilerMarker MkStep = new ProfilerMarker("FoilLab.SimStep"), MkWaves = new ProfilerMarker("FoilLab.WaveUpdate");
        const double H = 1.0 / FoilSim.Hz;
        Vector3 _prevPos, _currPos;
        Quaternion _prevRot = Quaternion.identity, _currRot = Quaternion.identity;
        SimControls _appliedControls;

        void Awake()
        {
            Time.fixedDeltaTime = 1f / FoilSim.Hz;
            Time.maximumDeltaTime = 0.025f;   // caps catch-up at 3 steps/frame (sim runs slow-mo when overloaded instead of spiralling to ~15 fps); mirrors ProjectSettings/TimeManager.asset
            if (settings == null) settings = ScriptableObject.CreateInstance<FoilLabSimSettings>();
            Build();
        }

        void OnDestroy() => Waves?.SetSpectral(false);

        /// <summary>Create the sim (and sea) for a boat class; null keeps the settings' class.</summary>
        public void Build(string boatClass = null) => Build(boatClass, null, null, null);

        /// <summary>Build the sim and sea for a class, starting at (px, pz) when given (else the venue's start; the origin in Test Mode).</summary>
        public void Build(string boatClass, double? px, double? pz, int? tackSide)
        {
            var s = settings;
            Waves?.SetSpectral(false);   // stops the old sea's background thread
            if (s.waves)
            {
                Waves = new WaveModel(s.spectrum);
                if (s.spectralOcean) Waves.SetSpectral(true);
                Waves.SetMode(s.waveMode);
                Waves.SetAmpScale(s.waveAmplitude);
            }
            else Waves = null;
            Sim = new FoilSim(boatClass ?? s.boatClass, s.controls, Waves) { EaseCant = true, SmoothBoom = true };
            _tuning = tuning != null ? tuning : Resources.Load<BoatTuningPreset>("BoatTuning/" + Sim.Boat.Id);
            s.controls.SmallCatRealistic = s.smallCatRealisticMode || (_tuning != null && _tuning.smallCatRealisticMode);
            var start = FoilLabLaunch.TestMode ? null : GeoFrame.StartFor(FoilLabLaunch.Lake);
            // San Diego Bay starts at 15 kt true wind, whatever a stale settings asset or an earlier session left in controls
            if (!px.HasValue && !FoilLabLaunch.TestMode && FoilLabLaunch.Lake == "sandiego") s.controls.Tws = 15;
            var startPatch = ControlPatch.From(s.controls);
            // San Diego: the helm holds the settings' TWA, and the heading target follows it every step (FoilSim: PsiTarget = PsiForTwa(Twa)), so anything but 90 turns the boat away from the beam reach at the start
            if (!px.HasValue && !FoilLabLaunch.TestMode && FoilLabLaunch.Lake == "sandiego") startPatch.Twa = 90;
            Sim.Reset(new ResetOptions
            {
                Controls = startPatch, U0 = px.HasValue ? 2.0 : s.startSpeed, Model = s.physicsModel,
                // Garda: the frame (bearing 100) puts the sim wind from 190, the Ora up the lake. Start on the tack whose beam reach heads west
                // (compass 280, TackSide -1; TackSide 1 would head east, 100): the spawn sits in the northern fjord 1.1 km off the sheer Rocchetta / Ponale
                // wall (compass ~300 from the spawn), so the boat starts facing it, Riva ahead to starboard, Torbole astern.
                Px = px ?? start?.x, Pz = pz ?? start?.y, TackSide = tackSide ?? (!px.HasValue && !FoilLabLaunch.TestMode && FoilLabLaunch.Lake == "garda" ? -1 : !px.HasValue && !FoilLabLaunch.TestMode && FoilLabLaunch.Lake == "sandiego" ? 1 : (int?)null),   // San Diego: wind veered to the north (WeatherDriver), starboard-tack beam reach heads west along the skyline
            });
            // San Diego: WeatherDriver veers the wind -97.5 deg (from 195) and the heading follows it (psi = -veer, compass = bearing - psi = 105, ESE along the
            // downtown waterfront), but the veer only arrives on the first fixed step, so the boat would start on the unveered heading (202.5, at Coronado) and
            // turn slowly. Start on the final heading.
            if (!px.HasValue && !FoilLabLaunch.TestMode && FoilLabLaunch.Lake == "sandiego")   // any physics model: Legacy has no veer, so the boat just sails 160 on a broad reach instead of facing Coronado
            { Sim.St.Psi = 97.5 * Math.PI / 180.0; Sim.St.PsiTarget = Sim.St.Psi; }
            _appliedControls = s.controls.Clone();
            if (_tuning != null) { _tuning.ApplyTo(Sim.Boat, Waves); _tuningRev = _tuning.Revision; Sim.SyncSmallCatConfig(); }
            Demo = null;
            if (s.takeoffDemo) { Demo = new TakeoffDemo(Sim); Demo.Start(); }
            SimToUnity.BoatPose(Sim.Out, out _currPos, out _currRot);
            _prevPos = _currPos; _prevRot = _currRot;
            Rebuilt?.Invoke();
        }

        /// <summary>Switch boat class (physics.setBoatClass + reset) keeping the current controls.</summary>
        public void SetBoatClass(string id)
        {
            settings.boatClass = id;
            Build(id);
        }

        /// <summary>The pause menu's live swap: the new class is built where the old boat is (same spot, same tack, controls kept; the
        /// speed and every dynamic state start fresh), without reloading the scene. Views rebuild through <see cref="Rebuilt"/>.</summary>
        public void SwapBoatClass(string id)
        {
            if (Sim == null || string.IsNullOrEmpty(id) || Sim.Boat.Id == id) return;
            var o = Sim.Out;
            double px = o.Px, pz = o.Pz; int tack = o.CrewSide >= 0 ? 1 : -1;
            if (double.IsNaN(px + pz) || double.IsInfinity(px + pz)) { px = 0; pz = 0; }
            settings.boatClass = id;
            Build(id, px, pz, tack);
        }

        /// <summary>PlayerMarina: become class `id` lying at rest at (px, pz) on heading psi (web frame, radians), e.g. on boarding
        /// a boat moored in a slip. Like <see cref="SwapBoatClass"/> it rebuilds the sim and sea and raises <see cref="Rebuilt"/>; it
        /// also works for the class already sailed. Same-step pose: nothing is drawn sliding in from the class's default start.</summary>
        public void BuildAt(string id, double px, double pz, double psi, double u0 = 0, int? tackSide = null)
        {
            if (string.IsNullOrEmpty(id) || double.IsNaN(px + pz + psi)) return;
            settings.boatClass = id;
            Build(id, px, pz, tackSide);
            var st = Sim.St;
            st.Psi = st.PsiTarget = psi; st.U = u0; st.W = 0; st.R = 0;
            Sim.Step(0);
            SimToUnity.BoatPose(Sim.Out, out _currPos, out _currRot);
            _prevPos = _currPos; _prevRot = _currRot;
        }

        /// <summary>runtime.js windBegin: set TWS / TWA for one step and return the undo. Null on the lakes.</summary>
        public Func<FoilSim, float, Action> WindBegin;

        /// <summary>Main-thread time spent in SimRunner.FixedUpdate (every runner: player and AI) and the number of
        /// steps, summed since the FPS counter last read them. Read and cleared by FpsCounter once a frame.</summary>
        public static long SimTicks, SimSteps, WaveTicks, CoreTicks, HookTicks;   // per-frame sim cost breakdown for the FPS overlay

        void FixedUpdate()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            FixedStep();
            SimTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            SimSteps++;
        }

        void FixedStep()
        {
            if (Sim == null || paused) return;
            Sim.ExperimentalHullPressure = experimentalHullPressure;
            bool wantSmallCat = settings.smallCatRealisticMode || (_tuning != null && _tuning.smallCatRealisticMode);
            if (settings.controls.SmallCatRealistic != wantSmallCat)
                settings.controls.SmallCatRealistic = wantSmallCat;
            if (liveControls && !settings.controls.SameAs(_appliedControls))
            {
                var patch = ControlPatch.From(settings.controls);
                if (Sim.Ctl.Helm == HelmMode.Rudder) patch.Twa = null;   // on the tiller the sim writes the TWA it is sailing
                Sim.SetControls(patch);
                _appliedControls = settings.controls.Clone();
            }
            if (Sim.Model != settings.physicsModel) Sim.Model = settings.physicsModel;   // live switch; Realism's added mass ramps in over ~0.05 s
            if (_tuning != null && _tuning.Revision != _tuningRev) { _tuning.ApplyTo(Sim.Boat, Waves); _tuningRev = _tuning.Revision; Sim.SyncSmallCatConfig(); }
            long a0 = System.Diagnostics.Stopwatch.GetTimestamp();
            using (MkWaves.Auto()) Waves?.Update(H, Sim.Ctl.Tws * SimMath.KT, -Math.PI / 2);
            long a1 = System.Diagnostics.Stopwatch.GetTimestamp(); WaveTicks += a1 - a0;
            var restore = WindBegin?.Invoke(Sim, (float)H);   // a fantasy map bends the wind for this step (FantasyMapView.WindBegin); undone after
            SimOutput o;
            using (MkStep.Auto()) o = Sim.Step(H);
            restore?.Invoke();
            long a2 = System.Diagnostics.Stopwatch.GetTimestamp(); CoreTicks += a2 - a1;
            if (!IsFinite(o))
            {
                Debug.LogError($"FoilLab: non-finite sim state at t={o.T}; resetting the boat.");
                ResetBoat();
                return;
            }
            Demo?.Tick(o, H);
            _prevPos = _currPos; _prevRot = _currRot;
            SimToUnity.BoatPose(o, out _currPos, out _currRot);
            Mirror(o);
            Stepped?.Invoke(o);
            HookTicks += System.Diagnostics.Stopwatch.GetTimestamp() - a2;
        }

        static bool IsFinite(SimOutput o)
        {
            double s = o.Px + o.Pz + o.U + o.W + o.Pitch + o.Roll + o.Heading + o.Ride + o.SpeedKt + o.Aws + o.Awa;
            return !double.IsNaN(s) && !double.IsInfinity(s);   // any NaN/Inf term poisons the sum
        }

        /// <summary>The sim time GetInterpolatedPose draws the boat at (between the last two fixed steps). The water is drawn at
        /// this same instant (WaterUniformDriver.SeaTime), so the drawn hull and the drawn waves never sit a step apart.</summary>
        public double RenderTime
        {
            get
            {
                if (Sim == null) return 0;
                double T = Sim.Out.T;
                if (paused) return T;
                double a = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
                return T - (1 - a) * H;
            }
        }

        /// <summary>Boat pose between the last two fixed steps, for smooth rendering at any frame rate.</summary>
        public void GetInterpolatedPose(out Vector3 position, out Quaternion rotation)
        {
            float a = paused ? 1f : Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            position = Vector3.LerpUnclamped(_prevPos, _currPos, a);
            rotation = Quaternion.SlerpUnclamped(_prevRot, _currRot, a);
        }

        void Mirror(SimOutput o)
        {
            speedKt = (float)o.SpeedKt; rideM = (float)o.Ride;
            heelDeg = (float)(-o.Roll * o.CrewSide * SimMath.R2D); pitchDeg = (float)(o.Pitch * SimMath.R2D);
            leewayDeg = (float)o.LeewayDeg; twaTrueDeg = (float)o.TwaTrue; rudderDeg = (float)o.RudderDeg;
            windKt = (float)o.WindKt; flight = (float)o.Flight; liftPct = (float)o.LiftPct; capsized = o.Capsized;
        }

        /// <summary>ui.js "Takeoff demo → Play": demo.js on the current boat (its controls mirrored into the settings, as
        /// the web mirrors them into the UI). Its camera / stage / toast callbacks are for the caller to hook.</summary>
        public TakeoffDemo PlayDemo()
        {
            if (Sim == null) return null;
            Demo = new TakeoffDemo(Sim);
            Demo.OnControls = c => c.ApplyTo(settings.controls);
            Demo.Start();
            _appliedControls = settings.controls.Clone();
            return Demo;
        }
        public void StopDemo() { Demo?.Stop(); }

        [ContextMenu("Reset boat")]
        public void ResetBoat() => Build(Sim != null ? Sim.Boat.Id : null);

        /// <summary>Reset the boat mid-run (righting after a capsize, a course restart, a new start pose) without rewinding the sim
        /// clock. The sea and any AI boats run on this clock: FoilSim.Reset sets it back to 0, and the spectral ocean then has no
        /// worker grids for the earlier times, so every wave grid was synthesized on the main thread inside SimStep until the clock
        /// caught up with where it had been (the slow spell after a capsize in San Diego). Same pattern as RaceSetup.PlacePlayer.</summary>
        public void ResetInPlace(ResetOptions o) => ResetKeepClock(Sim, o);

        /// <summary>LookDevSailingRig: advance exactly n fixed steps now, even while paused, so a frozen capture lands on a repeatable sim / sea time.</summary>
        public void StepManual(int n)
        {
            bool was = paused; paused = false;
            for (int i = 0; i < n; i++) FixedStep();
            paused = was;
        }

        /// <summary>FoilSim.Reset, keeping St.T.</summary>
        public static void ResetKeepClock(FoilSim sim, ResetOptions o)
        {
            if (sim == null) return;
            double t = sim.St.T;
            sim.Reset(o);
            sim.St.T = t;
        }
    }
}
