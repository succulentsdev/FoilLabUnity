// BoatTuningPreset.cs — live-tunable boat physics as a ScriptableObject. Edits made in Play Mode persist (unlike scene objects).
// Values are multipliers / offsets on the selected class's baseline (BoatClasses.Create), so one preset survives class changes
// and the all-defaults preset leaves the sim bit-identical (golden parity). SimRunner re-applies it whenever Revision changes.
// One asset per class lives in Resources/BoatTuning/{id}.asset and is picked up automatically; the logic is TuningMultipliers.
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
        [Tooltip("Legacy point springs only; the Realism waterplane comes from the hull sections")] [Range(0.25f, 3f)] public float waterplaneStiffness = 1f;

        [Header("Realism model (PhysicsModel.Realism only)")]
        [Tooltip("Multiplier on the inertia built from the class's mass split")] [Range(0.5f, 2f)] public float inertia = 1f;
        [Tooltip("Multiplier on all hydrodynamic added mass (hull strips + foil segments)")] [Range(0f, 2f)] public float addedMass = 1f;
        [Tooltip("Per-axis added mass on top of the above")] [Range(0f, 4f)] public float addedSurge = 1f; [Range(0f, 2f)] public float addedHeave = 1f, addedSway = 1f, addedRoll = 1f, addedPitch = 1f, addedYaw = 1f;
        [Tooltip("Wave-making (residuary) resistance, C_R")] [Range(0.25f, 3f)] public float residuary = 1f;
        [Tooltip("Friction form factor (1 + k)")] [Range(0.5f, 2f)] public float formFactor = 1f;
        [Tooltip("Surfing push down a wave face")] [Range(0f, 2f)] public float surf = 1f;
        [Tooltip("How fast planing lift falls as the hull rises (exponent multiplier)")] [Range(0.5f, 2f)] public float planeWet = 1f;
        [Tooltip("Sail lift over the Legacy polar")] [Range(0.5f, 1.5f)] public float sailLift = 1f;
        [Tooltip("Sail-fill / circulation lag, seconds. Half the change in lift acts at once, the rest builds over this (0 = off)")] [Range(0f, 3f)] public float sailFillTau = 0f;
        [Tooltip("Seconds for the sheets to travel their whole range when trimming in unloaded (0 = instant). Easing is 4x faster, trimming under load slower")] [Range(0f, 40f)] public float sheetSeconds = 0f;
        [Tooltip("Share of a lift change that waits for the sail-fill lag (rest acts at once)")] [Range(0.25f, 1f)] public float sailFillWeight = 0.5f;
        [Tooltip("How full the sails are on a fresh start")] [Range(0f, 1f)] public float sailFillStart = 0.6f;
        [Tooltip("Gust lift lag, in chords of travel")] [Range(0f, 4f)] public float liftLag = 1f;
        [Tooltip("Wind-shear exponent α (V ∝ h^α)")] [Range(0f, 2f)] public float shear = 1f;
        [Tooltip("Stall hysteresis width")] [Range(0f, 3f)] public float stallHysteresis = 1f;
        [Tooltip("Soft-rig flattening / head twist past the heel target")] [Range(0f, 3f)] public float flatten = 1f;
        [Tooltip("Rig lead: sail CEs moved forward, m (helm balance)")] public float rigLeadOffset;
        [Tooltip("Crew reaction time (moving, hiking, coming in)")] [Range(0.25f, 4f)] public float crewReaction = 1f;

        [Header("Small-Catamaran Realistic Mode (Hobie 14 / 16, Nacra 17)")]
        [Tooltip("Enable true dry+crew mass ratio, low reserve buoyancy, longitudinal trim and squat for small beach cats.")]
        public bool smallCatRealisticMode;
        [Tooltip("Dry hull mass override in kg (0 = class realistic default)")] public float dryBoatMassOverride;
        [Tooltip("Crew mass override in kg (0 = class realistic default)")] public float crewMassOverride;
        [Tooltip("Hydrodynamic stern squat adjustment")] [Range(-0.15f, 0.25f)] public float smallCatSquatDelta;
        [Tooltip("Vertical wave-cut heave damping adjustment")] [Range(-0.4f, 0.6f)] public float smallCatDampingDelta;
        [Tooltip("Reserve buoyancy / hull beam adjustment")] [Range(-0.3f, 0.4f)] public float smallCatReserveBuoyancyDelta;

        [Header("Sea (steepness)")]
        [Range(0f, 4f)] public float waveAmplitude = 1f;

        [HideInInspector] public int Revision;
        void OnValidate() { Revision++; }

        /// <summary>The preset as plain Sim multipliers (FoilLab.Sim.TuningMultipliers, testable without Unity).</summary>
        public TuningMultipliers ToMultipliers() => new TuningMultipliers
        {
            CgOffsetX = cgOffsetX, CgOffsetY = cgOffsetY, TotalMass = totalMass,
            SailClMax = sailClMax, SailDrag = sailDrag, SailInducedK = sailInducedK, MainCeOffsetX = mainCeOffset.x, MainCeOffsetY = mainCeOffset.y, HeelCrewLever = heelCrewLever,
            HelmGain = helmGain, HelmDamping = helmDamping,
            RideKp = rideKp, RideKd = rideKd, RideKi = rideKi, RideTargetOffset = rideTargetOffset,
            HeaveDamping = heaveDamping, WaterplaneStiffness = waterplaneStiffness,
            Inertia = inertia, AddedMass = addedMass, AddedSurge = addedSurge, AddedHeave = addedHeave, AddedSway = addedSway, AddedRoll = addedRoll, AddedPitch = addedPitch, AddedYaw = addedYaw,
            Residuary = residuary, FormFactor = formFactor, Surf = surf, PlaneWet = planeWet,
            SailLift = sailLift, SailFillTau = sailFillTau, SheetSeconds = sheetSeconds, SailFillWeight = sailFillWeight, SailFillStart = sailFillStart, LiftLag = liftLag, Shear = shear, StallHyst = stallHysteresis, Flatten = flatten, RigLeadOffset = rigLeadOffset,
            CrewReaction = crewReaction,
            SmallCatRealisticMode = smallCatRealisticMode, DryBoatMassOverride = dryBoatMassOverride, CrewMassOverride = crewMassOverride,
            SmallCatSquatDelta = smallCatSquatDelta, SmallCatDampingDelta = smallCatDampingDelta, SmallCatReserveBuoyancyDelta = smallCatReserveBuoyancyDelta,
            WaveAmplitude = waveAmplitude,
        };

        /// <summary>Write the preset onto the live boat. Baseline is rebuilt from the class so applying twice never compounds.</summary>
        public void ApplyTo(BoatParams boat, WaveModel waves) => ToMultipliers().ApplyTo(boat, waves);
    }
}
