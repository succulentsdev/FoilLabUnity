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

        void Awake() { if (runner == null) runner = FindFirstObjectByType<SimRunner>(); }
    }
}
