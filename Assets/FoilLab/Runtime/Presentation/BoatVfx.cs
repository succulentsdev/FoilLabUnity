// BoatVfx.cs — drives bow spray, transom wake and wind streak ParticleSystems (swap for VFX Graph by driving its exposed Speed/Flight/HullWet properties from the same values)
// from boat speed and hull / foil submersion. Emission is GPU-friendly: set the systems to GPU-instanced rendering.
using UnityEngine;

namespace FoilLab
{
    public sealed class BoatVfx : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [SerializeField] ParticleSystem bowSpray, transomWake, windStreaks;
        [SerializeField] float bowRatePerKt = 12f, wakeRatePerKt = 8f, streakRatePerKt = 3f;
        void Awake() { if (runner == null) runner = FindFirstObjectByType<SimRunner>(); }

        void Update()
        {
            if (runner == null || runner.Sim == null) return;
            var o = runner.Sim.Out;
            float kt = (float)o.SpeedKt, flight = Mathf.Clamp01((float)o.Flight), hullWet = 1f - flight;
            Rate(bowSpray, kt * bowRatePerKt * hullWet);
            Rate(transomWake, kt * wakeRatePerKt * Mathf.Max(hullWet, 0.25f));   // a foiling boat still leaves a foil wake
            Rate(windStreaks, kt * streakRatePerKt);
        }

        static void Rate(ParticleSystem ps, float perSecond)
        {
            if (ps == null) return;
            var e = ps.emission; e.enabled = perSecond > 0.5f; e.rateOverTime = perSecond;
        }
    }
}
