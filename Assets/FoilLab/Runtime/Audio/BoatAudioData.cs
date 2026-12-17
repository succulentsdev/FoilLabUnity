// BoatAudioData.cs — the only contract between your boat physics and the sailing audio system.
// Implement IBoatAudioTelemetry on (or next to) your boat controller and fill one BoatAudioData per call.
// Everything is a plain struct: no allocation, no references to the physics code.
using UnityEngine;

namespace FoilLab.SailingAudio
{
    /// <summary>Where the listener is, for the per-view mix in the profile.</summary>
    public enum AudioCameraView { Helm, Chase, Free }

    /// <summary>One frame of physics state, in SI units / degrees. Unset fields default to 0 (= calm, in the water, sail full).</summary>
    public struct BoatAudioData
    {
        /// <summary>Speed through the water along the hull axis, m/s (negative = astern).</summary>
        public float ForwardSpeed;
        /// <summary>Sideways slip (leeway), m/s. Sign is ignored.</summary>
        public float LateralSpeed;
        /// <summary>Apparent wind speed at the rig, m/s (true wind + boat motion).</summary>
        public float ApparentWindSpeed;
        /// <summary>Apparent wind angle, degrees. 0 = from the bow, +90 = from starboard, -90 = from port, ±180 = from astern.</summary>
        public float ApparentWindAngle;
        /// <summary>Significant wave height around the boat, m. Optional if SeaState is set.</summary>
        public float WaveHeight;
        /// <summary>Overall sea state 0..1 (0 = flat, 1 = storm). Optional if WaveHeight is set; the larger of the two wins.</summary>
        public float SeaState;
        /// <summary>Roll angle, degrees. Sign ignored for tuning, but kept for debugging.</summary>
        public float HeelAngle;
        /// <summary>Hull vertical velocity relative to the water surface, m/s (+ up). Drives slam / splash one-shots.</summary>
        public float VerticalVelocity;
        /// <summary>0 = sail drawing and tensioned, 1 = fully luffing / flogging.</summary>
        public float SailLuff;
        /// <summary>Rudder or tiller input / angle, -1..1.</summary>
        public float RudderInput;
        /// <summary>Sheet trim rate, -1..1. +1 = hauling in fast (winch), -1 = easing fast (rope running out), 0 = static.</summary>
        public float SheetTrimRate;
        /// <summary>0 = hull in the water, 1 = fully clear of it (foiling / launched off a wave). Mutes hull noise.</summary>
        public float Airborne;
        public float Slam, BoomAngle, SwingRate;
        public bool GybeSlam;
        public int Maneuver; // 1 tack, 2 gybe
        public float HullLift; // fraction of hulls clear or barely touching
        /// <summary>Distance in metres from the helm / camera POV to the nearest hull point that is in the water. 0 = unknown (profile defaults apply).</summary>
        public float HullDistance;
        /// <summary>0 = open water, 1 = right next to the shore. Fades in the shoreline ambience. Optional.</summary>
        public float ShoreProximity;
        /// <summary>Rain / weather intensity 0..1. Optional.</summary>
        public float Rain;
        /// <summary>True while capsized; silences sail one-shots.</summary>
        public bool Capsized;
        /// <summary>True on small beach catamarans (Hobie 14/16, Nacra 17): enables the sheet pulley/rope sound.</summary>
        public bool SmallCat;
        /// <summary>True while the player is hauling the sheets in by hand (drives the one-shot pulley sound).</summary>
        public bool SheetingIn;
        /// <summary>True on foil-flying cats (Hobie 14 Turbo, Nacra 17, Persico 69F): enables the foiling loops while Airborne.</summary>
        public bool FoilCraft;
        /// <summary>True while the helm (first-person) camera is active: plays the close POV foil loop instead of the 15-20 ft chase recording.</summary>
        public bool PovCamera;
        /// <summary>Which camera the player is on: on board at the helm, the chase views, or the free / drone orbit. Picks the profile's mix.</summary>
        public AudioCameraView CameraView;
        /// <summary>0..1: foil lift share of weight, plus a short look-ahead on its rise. Starts the foil sound before the hulls are clear.</summary>
        public float FoilLift;
        /// <summary>0..1: 0 = foil well under the surface and wetted, 1 = ventilated or about to breach (predicted from ride height and rise rate).</summary>
        public float FoilBreach;
        /// <summary>0..1: how hard the sails are loaded (lift coefficient / maximum, the larger of main and jib). For rig and hull creaks.</summary>
        public float RigLoad;
        /// <summary>0..1 per side: 0 = that side's hull is clear of the water, 1 = properly immersed. A monohull reports the same on both.</summary>
        public float HullWetPort, HullWetStbd;
        /// <summary>0..1: water being thrown by the bow (immersed bow at speed, or a slam). Drives the spray loop.</summary>
        public float Spray;
        /// <summary>True for one read when the hulls come back down after flying. TouchdownSpeed is the downward speed, m/s.</summary>
        public bool Touchdown;
        public float TouchdownSpeed;
        /// <summary>True for one read when the hulls lift clear.</summary>
        public bool Takeoff;
        /// <summary>True for one read when the boat goes over.</summary>
        public bool CapsizeStart;
        /// <summary>Boat class id (e.g. "nacra17"). The controller loads Resources/SailingAudio/{id} when one exists. Optional.</summary>
        public string BoatId;
    }

    /// <summary>Implement on a MonoBehaviour next to your boat controller, then drag it into SailingAudioController.</summary>
    public interface IBoatAudioTelemetry
    {
        /// <summary>Fill <paramref name="data"/> for this frame. Return false when the boat is not ready (audio idles).</summary>
        bool TryGetAudioData(out BoatAudioData data);
    }
}
