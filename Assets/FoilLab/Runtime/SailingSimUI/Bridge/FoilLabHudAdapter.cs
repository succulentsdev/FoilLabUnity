// FoilLabHudAdapter.cs - wires the FoilLab sim (SimRunner -> SimOutput) into the HUD through ISailingHUDData.
// Lives in its own assembly so SailingSim.UI stays free of any FoilLab dependency.
using FoilLab;
using FoilLab.Sim;
using UnityEngine;

namespace SailingSim.UI.Bridge
{
    public sealed class FoilLabHudAdapter : MonoBehaviour, ISailingHUDData
    {
        [SerializeField] SimRunner runner;
        [Tooltip("Flip if the wind arrow points to the wrong side of the dial.")]
        [SerializeField] bool invertAwaSign = false;
        public bool HasFoils { get; set; } = true;

        public void Bind(SimRunner r) { runner = r; }
        void Awake() { if (runner == null) runner = FindFirstObjectByType<SimRunner>(); }

        public SailingHUDData Snapshot
        {
            get
            {
                var sim = runner != null ? runner.Sim : null;
                var o = sim != null ? sim.Out : null;
                if (o == null) return default;

                float awa = Mathf.DeltaAngle(0f, (float)(o.Awa * SimMath.R2D));   // sim stores radians
                if (invertAwaSign) awa = -awa;
                float heelLee = (float)(-o.Roll * o.CrewSide * SimMath.R2D);      // + = leaning to leeward (as BoatTelemetry)
                float heelSigned = heelLee * (awa >= 0f ? -1f : 1f);              // wind from starboard => leeward is port
                float flight = (float)o.Flight;
                float boom = Mathf.Abs((float)(o.MainAngle * SimMath.R2D));       // boom angle off the centreline: small = sheeted in

                return new SailingHUDData
                {
                    speedKnots = (float)o.SpeedKt,
                    apparentWindAngleDeg = awa,
                    apparentWindKnots = (float)(o.Aws / SimMath.KT),
                    heelDeg = heelSigned,
                    sheetTension01 = 1f - Mathf.Clamp01(boom / 80f),
                    rideHeightM = (float)o.Ride,
                    foilState = flight < 0.05f ? FoilState.Displacement : flight > 0.99f ? FoilState.Foiling : FoilState.Skimming,
                    hasFoils = HasFoils
                };
            }
        }
    }
}
