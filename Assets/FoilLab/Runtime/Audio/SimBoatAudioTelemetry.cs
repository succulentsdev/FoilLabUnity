// SimBoatAudioTelemetry.cs — adapter: feeds BoatAudioData from this project's SimRunner / SimOutput.
// Add next to SimRunner and drag onto SailingAudioController > Telemetry Source.
// For another boat controller, copy this file and fill BoatAudioData from your own fields.
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab.SailingAudio
{
    public sealed class SimBoatAudioTelemetry : MonoBehaviour, IBoatAudioTelemetry
    {
        [SerializeField] SimRunner runner;
        [Tooltip("Flip if wind panning/whistle sides sound mirrored. Should not be needed: the angle comes from the sim's air-flow vector.")]
        [SerializeField] bool invertAwa;
        [Tooltip("Rudder degrees that map to ±1.")]
        [SerializeField] float rudderFullDeg = 12f;
        [Tooltip("Main-sail angle change (deg/s) that maps to ±1 trim rate. Positive angle change = easing.")]
        [SerializeField] float trimFullDegPerSec = 25f;
        [SerializeField] float waveHeightAtFullWind = 1.5f;

        [Header("No sim data for these yet: set by hand (or from code) to test the shoreline and rain layers")]
        [Range(0f, 1f)] public float shoreProximity, rain;
        [Tooltip("Frog / shoreline layer level on The Flooded Canopy (also while the Dreaming River voyage is in that reach).")]
        [Range(0f, 1f)] public float canopyFrogs = 1f;

        BoatCameraProfile _camProfile; BoatParams _camBoat;

        // Rates and events are taken in the sim's own fixed step (SimRunner.Stepped), not per rendered frame: a frame can
        // hold zero or several steps, and differencing there turns into jitter that the impact detector hears as slams.
        const float H = (float)(1.0 / FoilSim.Hz);
        float _prevRide, _vy, _prevMain, _trim, _touchSpeed; bool _have;
        double _lastT;
        bool _flying, _capsized, _touchdown, _takeoff, _capsizeStart;
        float _wetPort, _wetStbd;

        void Awake() { if (runner == null) runner = FindFirstObjectByType<SimRunner>(); }
        void OnEnable() { if (runner != null) runner.Stepped += OnStep; }
        void OnDisable() { if (runner != null) runner.Stepped -= OnStep; }

        void OnStep(SimOutput o)
        {
            float ride = (float)o.Ride, main = (float)o.MainAngle * Mathf.Rad2Deg;
            float lift = Mathf.Clamp01((float)(o.LiftPct / 100.0));
            if (!_have || o.T < _lastT)   // first step, or the boat was reset / rebuilt: no rate across the jump
            {
                _prevRide = ride; _prevMain = main; _prevLift = lift; _vy = _trim = _liftRate = 0f;
                _flying = o.Flight > 0.5; _capsized = o.Capsized; _touchdown = _takeoff = _capsizeStart = false; _have = true;
            }
            _lastT = o.T;
            _vy = Mathf.Lerp(_vy, (ride - _prevRide) / H, 0.3f);           // ~25 ms: light smoothing, the impact detector needs the sharp edge
            float trimRate = (main - _prevMain) / H / trimFullDegPerSec;   // closing the sail = hauling in
            _trim = Mathf.Lerp(_trim, Mathf.Clamp(-trimRate, -1f, 1f), 0.16f);
            _liftRate = Mathf.Lerp(_liftRate, (lift - _prevLift) / H, 0.1f);
            _prevRide = ride; _prevMain = main; _prevLift = lift;

            bool fly = _flying ? o.Flight > 0.3 : o.Flight > 0.7;          // hysteresis: skimming does not chatter
            if (fly != _flying)
            {
                _flying = fly;
                if (fly) _takeoff = true;
                else { _touchdown = true; _touchSpeed = Mathf.Max(-_vy, (float)o.BowVerticalEntrySpeed); }
            }
            if (o.Capsized && !_capsized) _capsizeStart = true;
            _capsized = o.Capsized;
        }

        static bool OnCanopy(SimOutput o)
        {
            string map = FoilLabLaunch.Map;
            if (map == "dreaming-river") map = FantasyVoyage.IdOf(FantasyVoyage.ReachOf(o.Px));   // voyage: map changes by reach
            return map == "flooded-canopy";
        }

        // Helm eye (same boat-local frame as the hull contact points) → nearest contact that is under water.
        float HullDistanceFromHelm(SimOutput o, out float lift)
        {
            lift = 0f;
            var boat = runner.Sim.Boat;
            if (boat == null) return 0f;
            if (!ReferenceEquals(boat, _camBoat)) { _camBoat = boat; _camProfile = CameraModel.ProfileFor(boat); }
            if (_camProfile == null) return 0f;
            var eye = CameraModel.ComputeHelmEye(_camProfile, boat, o, o.CrewSide).EyeLocal;
            double best = double.MaxValue;
            var cs = o.Contacts;
            float left = 0, right = 0;
            for (int i = 0; i < cs.Length; i++)
            {
                if (cs[i].Depth <= 0) continue;                       // only hull points actually in the water
                float depth = (float)cs[i].Depth;
                if (cs[i].Local.z < 0) left = Mathf.Max(left, depth);   // boat frame: x bow, y up, z starboard
                else right = Mathf.Max(right, depth);
                double dx = eye.x - cs[i].Local.x, dy = eye.y - cs[i].Local.y, dz = eye.z - cs[i].Local.z;
                double d2 = dx * dx + dy * dy + dz * dz;
                if (d2 < best) best = d2;
            }
            _wetPort = Mathf.Clamp01(left / .06f); _wetStbd = Mathf.Clamp01(right / .06f);
            if (boat.Hull.Count != 2) _wetPort = _wetStbd = Mathf.Max(_wetPort, _wetStbd);
            if (cs.Length > 0)
            {
                float contact = boat.Hull.Count == 2
                    ? (Mathf.Clamp01(left / .06f) + Mathf.Clamp01(right / .06f)) * .5f
                    : Mathf.Clamp01(Mathf.Max(left, right) / .06f);
                lift = 1f - Mathf.Sqrt(contact);
            }
            return best == double.MaxValue ? 0f : (float)System.Math.Sqrt(best);   // 0 = no hull wet (foiling) → keep last distance
        }

        public bool TryGetAudioData(out BoatAudioData d)
        {
            d = default;
            var o = runner != null && runner.Sim != null ? runner.Sim.Out : null;
            if (o == null || runner.Paused) { _have = false; _vy = _trim = _liftRate = 0f; return false; }   // title screen and pause menu both set runner.Paused
            float main = (float)o.MainAngle * Mathf.Rad2Deg;

            float windFactor = (float)WaveModel.WindFactorOf(o.WindKt);
            d.ForwardSpeed = (float)o.U;
            d.LateralSpeed = (float)o.W;
            d.ApparentWindSpeed = (float)o.Aws;
            // Where the apparent wind comes FROM, off the sim's own air-flow vector (boat frame: +x bow, +z starboard), so the
            // sign cannot disagree with the sim's Awa convention: 0 = from the bow, +90 = from starboard.
            float from = Mathf.Atan2((float)-o.AirFlowZ, (float)-o.AirFlowX) * Mathf.Rad2Deg;
            d.ApparentWindAngle = invertAwa ? -from : from;
            // The sea the boat is actually sailing on (same WaveModel the physics and the water surface use); wind guess without one.
            if (runner.Waves != null) d.WaveHeight = (float)runner.Waves.Hs();
            else { d.SeaState = windFactor; d.WaveHeight = windFactor * waveHeightAtFullWind; }
            d.HeelAngle = (float)(-o.Roll * o.CrewSide * SimMath.R2D);
            d.VerticalVelocity = _vy;
            d.SailLuff = Mathf.Clamp01((float)System.Math.Max(o.MainLuff, o.JibLuff));
            d.RudderInput = Mathf.Clamp((float)o.RudderDeg / rudderFullDeg, -1f, 1f);
            d.SheetTrimRate = _trim;
            d.Airborne = (float)o.Flight;
            d.HullDistance = HullDistanceFromHelm(o, out d.HullLift);
            d.Slam = (float)o.SlamIntensity;
            d.BoomAngle = main;
            d.SwingRate = (float)o.BoomSwingRate;
            d.Maneuver = o.Maneuver;
            d.GybeSlam = o.GybeSlam;
            d.ShoreProximity = OnCanopy(o) ? Mathf.Max(shoreProximity, canopyFrogs) : shoreProximity; d.Rain = rain;
            d.Capsized = o.Capsized;
            d.SheetingIn = ManualHelm.PlayerSheetingIn;
            d.SmallCat = runner.Sim.Boat != null && SmallCatBuoyancy.IsSmallCat(runner.Sim.Boat.Id);
            // Foil sound: lift share (with look-ahead) starts it early; ventilation and a predicted breach fade it out smoothly.
            float lift = Mathf.Clamp01((float)(o.LiftPct / 100.0));
            const float lead = 0.6f;   // seconds of look-ahead for takeoff / breach
            d.FoilLift = Mathf.Clamp01(lift + Mathf.Max(0f, _liftRate) * lead);
            int side = Mathf.Abs((float)o.LiftSide[0]) >= Mathf.Abs((float)o.LiftSide[1]) ? 0 : 1;   // the loaded (leeward) foil
            float wet = 1f - Mathf.Clamp01((float)o.VentK[side]);
            if (_camProfile != null && _camProfile.FoilTipY < -0.3)
            {
                float tipDepth = (float)(-(o.Ride + _camProfile.FoilTipY));      // m of water over the shallowest point of the foil
                float predicted = tipDepth - _vy * lead;                          // _vy > 0 = rising
                wet *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.12f, predicted));
            }
            d.FoilBreach = 1f - Mathf.Clamp01(wet);
            var cls = runner.Sim.Boat;
            d.BoatId = cls != null ? cls.Id : null;
            // Every foiler, not a fixed list ("hobie" is the Hobie 14 Turbo: the default class, with no Mode set).
            d.FoilCraft = cls != null && (cls.Id == "hobie" || cls.Mode == "foil" || cls.Mode == "active-foil");
            d.RigLoad = Mathf.Clamp01((float)System.Math.Max(o.MainLoad, o.JibLoad));
            d.HullWetPort = _wetPort; d.HullWetStbd = _wetStbd;
            // Same shape as the bow-wave visuals (BoatTelemetry.BowWaveHiss): an immersed bow at speed, or a plunge.
            float bow = Mathf.Clamp01((float)o.BowImmersion * 6f) * Mathf.Clamp01((float)o.SpeedKt / 12f) * (1f - Mathf.Clamp01((float)o.Flight));
            d.Spray = Mathf.Max(bow, Mathf.Clamp01((float)o.SlamIntensity));
            d.Touchdown = _touchdown; d.TouchdownSpeed = _touchSpeed; d.Takeoff = _takeoff; d.CapsizeStart = _capsizeStart;
            _touchdown = _takeoff = _capsizeStart = false;
            if (_cam == null) _cam = FindFirstObjectByType<CameraRig>();
            d.PovCamera = _cam != null && _cam.Current == CameraRig.Preset.Fpv;
            d.CameraView = _cam == null || _cam.Current == CameraRig.Preset.Fpv ? AudioCameraView.Helm
                : _cam.Current == CameraRig.Preset.Orbit ? AudioCameraView.Free : AudioCameraView.Chase;
            return true;
        }

        CameraRig _cam; float _prevLift, _liftRate;
    }
}
