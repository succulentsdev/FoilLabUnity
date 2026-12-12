// BoatTelemetry.cs — clean read-only physics telemetry for cameras, audio and VFX (Cinemachine damping, heel response,
// water / wind / foil audio layers, crew stance/trim). Reads SimRunner's latest SimOutput; allocates nothing.
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    public sealed class BoatTelemetry : MonoBehaviour
    {
        [SerializeField] SimRunner runner;

        SimOutput O => runner != null && runner.Sim != null ? runner.Sim.Out : null;

        public float BoatSpeedKnots => O != null ? (float)O.SpeedKt : 0f;
        /// <summary>Apparent wind speed at the rig, m/s.</summary>
        public float ApparentWindSpeed => O != null ? (float)O.Aws : 0f;
        public float ApparentWindKnots => ApparentWindSpeed / (float)SimMath.KT;
        /// <summary>Degrees, positive when heeling to leeward.</summary>
        public float HeelAngle => O != null ? (float)(-O.Roll * O.CrewSide * SimMath.R2D) : 0f;
        /// <summary>Lowest-hull clearance above the water, m (negative: hull in the water). On hydrofoils this is the flying ride height.</summary>
        public float FoilRideHeight => O != null ? (float)O.Ride : 0f;
        /// <summary>1 = hulls fully in the water, 0 = fully flying clear of it.</summary>
        public float SubmergedRatio => O != null ? 1f - (float)O.Flight : 1f;
        public float LeewayDeg => O != null ? (float)O.LeewayDeg : 0f;
        public bool Capsized => O != null && O.Capsized;

        // Crew & small-catamaran buoyancy telemetry (for HUD, camera & audio layers)
        public CatamaranCrewStance CrewStance => O != null ? (CatamaranCrewStance)Mathf.Clamp(O.CrewStance, 0, 2) : CatamaranCrewStance.OnTrampoline;
        public float CrewForeAft => O != null ? (float)O.CrewForeAftNorm : 0f;
        public float CrewLateral => O != null ? (float)O.CrewLateralNorm : 0f;
        public float TrapezeExtension => O != null ? (float)O.TrapezeExtension : 0f;
        public bool IsTrapezeHooked => O != null && O.TrapezeHooked;
        public float CrewCrouch => O != null ? (float)O.CrewCrouch : 0f;
        public bool CanHookTrapeze => O != null && O.CanHookTrapeze;
        public Vector3 CrewLocalPosition => O != null ? new Vector3((float)O.CrewX, (float)O.CrewY, (float)-O.CrewZ) : Vector3.zero;
        public bool IsSmallCatRealisticMode => O != null && O.SmallCatRealisticActive;
        public float BowImmersion => O != null ? (float)O.BowImmersion : 0f;
        public float SternImmersion => O != null ? (float)O.SternImmersion : 0f;

        // ---- bow wave / spray / audio inputs (Sim-side values; 0 while the hulls are clear of the water) ----
        public float HullWettedLength => O != null ? (float)O.HullWettedLength : 0f;
        /// <summary>m/s the bow is plunging into the surface (positive down).</summary>
        public float BowVerticalEntrySpeed => O != null ? (float)O.BowVerticalEntrySpeed : 0f;
        /// <summary>0..1, spikes when the bow plunges into a wave and decays over ~0.3 s.</summary>
        public float SlamIntensity => O != null ? (float)O.SlamIntensity : 0f;
        public float FoilStrutSpeed => O != null ? (float)O.FoilStrutSpeed : 0f;
        public float FoilStrutImmersion => O != null ? (float)O.FoilStrutImmersion : 0f;
        public float SternImmersionDepth => SternImmersion;
        public float BowImmersionDepth => BowImmersion;
        /// <summary>Direction and speed the apparent wind carries the air (Unity world, m/s): where mist and spray get blown.</summary>
        public Vector3 ApparentWindWorld
        {
            get
            {
                var o = O; if (o == null) return Vector3.zero;
                float ch = Mathf.Cos((float)o.Heading), sh = Mathf.Sin((float)o.Heading), x = (float)o.AirFlowX, z = (float)o.AirFlowZ;
                // web frame fwd (ch, -sh), stb (sh, ch); Unity mirrors z
                return new Vector3(ch * x + sh * z, 0f, -(-sh * x + ch * z));
            }
        }
        /// <summary>0..1 continuous bow-wave hiss level for audio: speed × bow immersion, gone when foiling.</summary>
        public float BowWaveHiss => Mathf.Clamp01(BowImmersion * 6f) * Mathf.Clamp01(BoatSpeedKnots / 12f) * SubmergedRatio;
        /// <summary>One-shot: raised once per bow plunge (intensity 0..1). Subscribe from audio; no allocation.</summary>
        public event System.Action<float> SlamSplash;
        bool _slamArmed = true;

        void LateUpdate()
        {
            float s = SlamIntensity;
            if (_slamArmed && s > 0.35f) { _slamArmed = false; SlamSplash?.Invoke(s); }
            else if (!_slamArmed && s < 0.15f) _slamArmed = true;
        }

        void Awake() { if (runner == null) runner = FindFirstObjectByType<SimRunner>(); }
    }
}
