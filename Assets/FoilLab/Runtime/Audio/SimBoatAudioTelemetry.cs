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
        [Tooltip("Flip if wind panning/whistle sides sound mirrored (SimOutput.Awa sign convention).")]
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

        float _prevRide, _vy, _prevMain, _trim; bool _have;

        void Awake() { if (runner == null) runner = FindFirstObjectByType<SimRunner>(); }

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
                if (cs[i].Local.x < 0) left = Mathf.Max(left, depth);
                else right = Mathf.Max(right, depth);
                double dx = eye.x - cs[i].Local.x, dy = eye.y - cs[i].Local.y, dz = eye.z - cs[i].Local.z;
                double d2 = dx * dx + dy * dy + dz * dz;
                if (d2 < best) best = d2;
            }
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
            if (o == null || runner.Paused) { _have = false; _vy = _trim = 0f; _prevLift = -1f; _liftRate = 0f; return false; }   // title screen and pause menu both set runner.Paused
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);

            float ride = (float)o.Ride, main = (float)o.MainAngle * Mathf.Rad2Deg;
            if (!_have) { _prevRide = ride; _prevMain = main; _have = true; }
            _vy = Mathf.Lerp(_vy, (ride - _prevRide) / dt, 0.5f);          // light smoothing; impact detector needs the sharp edge
            float trimRate = (main - _prevMain) / dt / trimFullDegPerSec;  // closing the sail = hauling in
            _trim = Mathf.Lerp(_trim, Mathf.Clamp(-trimRate, -1f, 1f), 0.3f);
            _prevRide = ride; _prevMain = main;

            float windFactor = (float)WaveModel.WindFactorOf(o.WindKt);
            d.ForwardSpeed = (float)o.U;
            d.LateralSpeed = (float)o.W;
            d.ApparentWindSpeed = (float)o.Aws;
            d.ApparentWindAngle = (float)o.Awa * Mathf.Rad2Deg * (invertAwa ? -1f : 1f);
            d.SeaState = windFactor;
            d.WaveHeight = windFactor * waveHeightAtFullWind;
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
            if (_prevLift < 0f) _prevLift = lift;
            _liftRate = Mathf.Lerp(_liftRate, (lift - _prevLift) / dt, 0.2f); _prevLift = lift;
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
            string id = runner.Sim.Boat != null ? runner.Sim.Boat.Id : null;
            d.FoilCraft = id == "hobie" || id == "nacra17" || id == "persico69f";
            if (_cam == null) _cam = FindFirstObjectByType<CameraRig>();
            d.PovCamera = _cam != null && _cam.Current == CameraRig.Preset.Fpv;
            return true;
        }

        CameraRig _cam; float _prevLift = -1f, _liftRate;
    }
}
