// FoilLabSimSettings.cs — Inspector-editable start conditions for a SimRunner (boat class, controls, sea).
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    [CreateAssetMenu(menuName = "Foil Lab/Sim Settings", fileName = "SimSettings")]
    public sealed class FoilLabSimSettings : ScriptableObject
    {
        [Tooltip("hobie, hobie16, nacra17, ilca, 49er, skiff18, imoca, ac75, ac50, jclass")]
        public string boatClass = "hobie";

        [Tooltip("Start controls (physics.js DEFAULTS). Edited at runtime with 'Live controls' on, they drive the sim directly.")]
        public SimControls controls = new SimControls { AutoRake = true };

        [Tooltip("Legacy: the web build's model (golden parity). Realism: component inertia, geometric added mass, 6-DOF integrator. Switchable in Play Mode.")]
        public PhysicsModel physicsModel = PhysicsModel.Legacy;

        [Tooltip("Realistic displacement, dry+crew mass ratio, and stern squat for small beach catamarans (hobie, hobie16, nacra17).")]
        public bool smallCatRealisticMode = false;

        [Tooltip("Surge speed at reset, m/s")]
        public float startSpeed = 3f;

        [Header("Sea")]
        public bool waves = true;
        public WaveSpectrum spectrum = WaveSpectrum.Sea;   // SeaSpectrum: 8 physics + 6 visual waves from wind / fetch / depth
        [Tooltip("Sea spectrum: the multi-cascade FFT ocean (SpectralOcean) as the drawn and ridden surface, instead of the Gerstner slots.")]
        public bool spectralOcean = true;
        public WaveMode waveMode = WaveMode.Calm;
        [Range(0, 4)] public float waveAmplitude = 1f;

        [Header("Demo")]
        [Tooltip("Run the scripted takeoff demo (demo.js) instead of holding the start controls")]
        public bool takeoffDemo = false;
    }
}
