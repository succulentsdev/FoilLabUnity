using System;
using static FoilLab.Sim.SimMath;

namespace FoilLab.Sim
{
    public struct HullPressureStep
    {
        public int LoadedSections;
        public double PeakHeadM;
        public V3 ForceN;
        public V3 MomentNm;
        public double RelativePowerW;
        public double NetBoatPowerW;
    }

    public sealed partial class FoilSim
    {
        const double HullPressureLayerM = 0.8;
        const double HullPressureDecayS = 0.18;
        const double HullPressureMaxHeadM = 0.12;

        double[] _hullPressureHead = Array.Empty<double>();
        double _hullPressureBlend;
        bool _hullPressureWasActive;

        /// <summary>Enable the experimental CPU pressure reaction for the realism hull.</summary>
        public bool ExperimentalHullPressure { get; set; }

        HullPressureStep _hullPressureDiagnostics;

        /// <summary>Pressure force and CG moment in the heading-aligned simulation frame for the latest step.
        /// NetBoatPowerW accounts for removed empirical damping.</summary>
        public HullPressureStep HullPressureDiagnostics => _hullPressureDiagnostics;

        void ResetHullPressure(int count)
        {
            if (_hullPressureHead.Length != count) _hullPressureHead = new double[count];
            else Array.Clear(_hullPressureHead, 0, count);
            _hullPressureWasActive = false;
            _hullPressureDiagnostics = default;
        }

        bool BeginHullPressure(bool realism, double dt)
        {
            _hullPressureDiagnostics = default;
            bool active = ExperimentalHullPressure && realism && dt > 0;
            if (!active && _hullPressureWasActive)
                Array.Clear(_hullPressureHead, 0, _hullPressureHead.Length);
            _hullPressureWasActive = active;
            if (active) _hullPressureBlend = 1 - Math.Exp(-dt / HullPressureDecayS);
            return active;
        }

        double HullPressureAt(int index, V3 point, double relativeVertical, double waterplane,
            double heaveDamping, double weightShare, double baselineAboveFloor)
        {
            if (!(waterplane > 0) || !double.IsFinite(relativeVertical))
            {
                _hullPressureHead[index] = 0;
                return 0;
            }

            // Linear shallow-water impedance gives a signed pressure head from normal velocity.
            // The local relaxation models a short radiation lag and uses no rendered-wave feedback.
            double waveSpeed = Math.Sqrt(G * HullPressureLayerM);
            double target = Clamp(-0.2 * waveSpeed * relativeVertical / G,
                -HullPressureMaxHeadM, HullPressureMaxHeadM);
            double head = Lerp(_hullPressureHead[index], target, _hullPressureBlend);
            _hullPressureHead[index] = head;
            _hullPressureDiagnostics.PeakHeadM = Math.Max(_hullPressureDiagnostics.PeakHeadM, Math.Abs(head));

            // Suppress an out-of-phase head and clip to a share of the existing damping and weight.
            // Gate power in both frames so the experimental term remains passive in a calm coast-down.
            double boatVertical = VelAt(point).y;
            if (head * relativeVertical >= 0 || head * boatVertical > 0 || baselineAboveFloor <= 0)
                return 0;

            double damping = heaveDamping * Math.Abs(relativeVertical);
            double magnitude = Math.Min(RHO_WATER * G * waterplane * Math.Abs(head),
                Math.Min(0.25 * damping, 0.08 * weightShare));
            if (head < 0) magnitude = Math.Min(magnitude, baselineAboveFloor);
            if (!(magnitude > 0)) return 0;

            double direction = Sign(head);
            double reaction = direction * magnitude;
            double removedDamping = direction * Math.Min(magnitude, 0.15 * damping);
            double net = reaction - removedDamping;
            var force = new V3(0, net, 0);
            _hullPressureDiagnostics.LoadedSections++;
            _hullPressureDiagnostics.ForceN += force;
            _hullPressureDiagnostics.MomentNm += V3.Cross(point - _cgPos, force);
            _hullPressureDiagnostics.RelativePowerW += net * relativeVertical;
            _hullPressureDiagnostics.NetBoatPowerW += net * boatVertical;
            return net;
        }
    }
}
