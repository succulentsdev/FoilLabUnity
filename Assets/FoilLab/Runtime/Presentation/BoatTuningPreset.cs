// BoatTuningPreset.cs — live-tunable boat physics as a ScriptableObject. Edits made in Play Mode persist (unlike scene objects).
// Values are multipliers / offsets on the selected class's baseline (BoatClasses.Create), so one preset survives class changes
// and the all-defaults preset leaves the sim bit-identical (golden parity). SimRunner re-applies it whenever Revision changes.
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    [CreateAssetMenu(menuName = "Foil Lab/Boat Tuning Preset", fileName = "BoatTuning")]
    public sealed class BoatTuningPreset : ScriptableObject
    {
        [Header("Balance")]
        [Tooltip("Shift of the boat's own centre of gravity, m (+x bow)")] public float cgOffsetX;
        [Tooltip("Shift of the boat's own centre of gravity, m (+y up)")] public float cgOffsetY;
        [Range(0.5f, 1.5f)] public float totalMass = 1f;

        [Header("Sail")]
        [Range(0.5f, 1.5f)] public float sailClMax = 1f;
        [Range(0.5f, 2f)] public float sailDrag = 1f;
        [Range(0.5f, 2f)] public float sailInducedK = 1f;
        [Tooltip("Centre-of-effort shift, m (x = fore/aft, y = height). Moves helm balance and heel moment.")]
        public Vector2 mainCeOffset;
        [Range(0.5f, 1.5f)] public float heelCrewLever = 1f;

        [Header("Helm")]
        [Range(0.25f, 3f)] public float helmGain = 1f;
        [Range(0.25f, 3f)] public float helmDamping = 1f;

        [Header("Foil ride-height controller (classes that have one: AC75, AC50...)")]
        [Range(0.25f, 3f)] public float rideKp = 1f;
        [Range(0.25f, 3f)] public float rideKd = 1f;
        [Range(0.25f, 3f)] public float rideKi = 1f;
        [Tooltip("Added to the target ride height, m")] public float rideTargetOffset;

        [Header("Hydro")]
        [Range(0.25f, 3f)] public float heaveDamping = 1f;
        [Range(0.25f, 3f)] public float waterplaneStiffness = 1f;

        [Header("Sea (steepness)")]
        [Range(0f, 4f)] public float waveAmplitude = 1f;

        [HideInInspector] public int Revision;
        void OnValidate() { Revision++; }

        /// <summary>Write the preset onto the live boat. Baseline is rebuilt from the class so applying twice never compounds.</summary>
        public void ApplyTo(BoatParams boat, WaveModel waves)
        {
            var b = BoatClasses.Create(boat.Id);
            boat.Crew.CgBoatX = b.Crew.CgBoatX + cgOffsetX;
            boat.Crew.CgBoatY = b.Crew.CgBoatY + cgOffsetY;
            boat.Mass.Total = b.Mass.Total * totalMass;

            var p = b.Rig.Polar ?? SailPolar.Soft();
            boat.Rig.Polar = new SailPolar { ClMax = p.ClMax * sailClMax, AlphaPeak = p.AlphaPeak, Cd0 = p.Cd0 * sailDrag, KInduced = p.KInduced * sailInducedK, LuffAlpha = p.LuffAlpha };
            boat.Rig.MainCE = new V3(b.Rig.MainCE.x + mainCeOffset.x, b.Rig.MainCE.y + mainCeOffset.y, b.Rig.MainCE.z);
            boat.Crew.LeverTramp = b.Crew.LeverTramp * heelCrewLever;
            boat.Crew.LeverHike = b.Crew.LeverHike * heelCrewLever;
            boat.Crew.LeverTrapeze = b.Crew.LeverTrapeze * heelCrewLever;

            var h = boat.Hydro; var bh = b.Hydro;
            h.HelmKpsi = bh.HelmKpsi * helmGain; h.HelmFF = bh.HelmFF * helmGain; h.HelmKd = bh.HelmKd * helmDamping;
            h.BuoyDamp = bh.BuoyDamp * heaveDamping;
            if (bh.BuoyZeta.HasValue) h.BuoyZeta = bh.BuoyZeta.Value * heaveDamping;
            boat.Hull.WaterplaneStiffness = b.Hull.WaterplaneStiffness * waterplaneStiffness;

            if (b.Foil?.RideCtl != null)
            {
                boat.Foil = b.Foil.ShallowCopy();
                var r = boat.Foil.RideCtl = b.Foil.RideCtl.Clone();
                r.Kp *= rideKp; r.Kd *= rideKd; r.Ki *= rideKi; r.Target += rideTargetOffset;
            }
            waves?.SetAmpScale(waveAmplitude);
        }
    }
}
