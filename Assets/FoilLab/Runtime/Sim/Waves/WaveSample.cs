// WaveSample.cs — what one CPU wave query returns (WaveModel.SampleWave). Web frame: +y up, z mirrored from Unity's.
namespace FoilLab.Sim
{
    public struct WaveSample
    {
        /// <summary>Surface height (m) at the queried (x, z): the Gerstner surface with its horizontal displacement inverted.</summary>
        public double Height;
        /// <summary>Unit surface normal (analytic, from the Gerstner tangent frame at the solved point).</summary>
        public V3 Normal;
        /// <summary>Water particle velocity (m/s) at the surface point (finite-depth linear theory where the sea has a depth).</summary>
        public V3 OrbitalVelocity;
        /// <summary>0 smooth .. 1 folding: 1 − Jacobian of the horizontal displacement (what the shader's whitecaps read).</summary>
        public double CrestFactor;
        /// <summary>Water depth (m) at (x, z): the shelter grid's bathymetry, or the sea's reference depth without one.</summary>
        public double Depth;
        /// <summary>0 (lee of land) .. 1 (open fetch) for the current wind direction.</summary>
        public double Shelter;
        /// <summary>The amplitude factor applied at the solved point: depth fade × shelter (1 in open, deep water). For the Sea
        /// spectrum this is the wind-sea band's factor (fetch shelter, shoaling and the breaking cap).</summary>
        public double Attenuation;
        /// <summary>Sea spectrum: the swell band's factor at the solved point (swell shadow, shoaling, breaking cap); else 0.</summary>
        public double SwellAttenuation;
        /// <summary>The undisplaced surface point (x, z) the fixed-point solve converged on.</summary>
        public double SourceX, SourceZ;
    }

    /// <summary>The weather and water a Sea-spectrum wave field is built from.</summary>
    public struct SeaConditions
    {
        /// <summary>Wind speed (m/s) at 10 m.</summary>
        public double WindMs;
        /// <summary>World angle (atan2(z, x), web frame) the wind blows TOWARD.</summary>
        public double WindToward;
        /// <summary>Fetch (m): the open-water distance the wind has worked over (per lake).</summary>
        public double FetchM;
        /// <summary>Reference water depth (m) for dispersion and depth-limited spectra (per lake; large = deep water).</summary>
        public double DepthM;

        /// <summary>Surface current (m/s, web world x / z). Wind against tide steepens the waves (wave action: a/a0 =
        /// 1/sqrt(1 + 2U/c) for a current U along the wave of phase speed c); with the wind it lays them down.</summary>
        public double CurrentX, CurrentZ;

        public static SeaConditions Lake(double windMs, double toward, double fetchM = 8000, double depthM = 30)
            => new SeaConditions { WindMs = windMs, WindToward = toward, FetchM = fetchM, DepthM = depthM };
    }
}
