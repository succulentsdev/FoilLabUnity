// ISailingHUDData.cs - the only thing the HUD knows about your physics. Implement it on any MonoBehaviour
// (see FoilLabHudAdapter for the FoilLab sim) and drag that component into SailingHUDController.dataSource.
using UnityEngine;

namespace SailingSim.UI
{
    public enum FoilState { Displacement, Skimming, Foiling }

    public struct SailingHUDData
    {
        public float speedKnots;
        [Tooltip("Apparent wind angle, degrees. 0 = head to wind, + = wind from starboard, - = from port. -180..180.")]
        public float apparentWindAngleDeg;
        public float apparentWindKnots;
        [Tooltip("Degrees, + = leaning to starboard.")]
        public float heelDeg;
        [Tooltip("0 = sheet fully eased, 1 = sheeted in hard.")]
        public float sheetTension01;
        [Tooltip("Hull clearance above the water, metres (negative = hull in the water).")]
        public float rideHeightM;
        public FoilState foilState;
        [Tooltip("False hides the ride-height gauge (non-foiling boats).")]
        public bool hasFoils;
    }

    public interface ISailingHUDData
    {
        /// <summary>Latest values. Called once per frame; keep it allocation-free.</summary>
        SailingHUDData Snapshot { get; }
    }

    /// <summary>Animated fake data so the HUD can be tuned without a running sim.</summary>
    public sealed class DemoSailingHUDData : ISailingHUDData
    {
        public SailingHUDData Snapshot
        {
            get
            {
                float t = Time.unscaledTime;
                float spd = 17f + 9f * Mathf.Sin(t * 0.25f) + Mathf.Sin(t * 1.7f);
                return new SailingHUDData
                {
                    speedKnots = spd,
                    apparentWindAngleDeg = 38f + 20f * Mathf.Sin(t * 0.18f),
                    apparentWindKnots = 18f + 3f * Mathf.Sin(t * 0.5f),
                    heelDeg = 9f + 7f * Mathf.Sin(t * 0.4f),
                    sheetTension01 = 0.55f + 0.25f * Mathf.Sin(t * 0.3f),
                    rideHeightM = Mathf.Max(-0.1f, 0.5f * Mathf.Sin(t * 0.25f) + 0.1f),
                    foilState = spd > 20 ? FoilState.Foiling : spd > 12 ? FoilState.Skimming : FoilState.Displacement,
                    hasFoils = true
                };
            }
        }
    }
}
