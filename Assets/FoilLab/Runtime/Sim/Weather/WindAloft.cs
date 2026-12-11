// WindAloft.cs — the wind above the boat. The surface wind is the sailing sim's (WindField: speed, gusts, shifts at
// 10 m); aloft it follows the marine surface layer's power law (V ∝ h^α, α ≈ 0.11 over water, the exponent the
// aerodynamics already use) up to the top of the boundary layer, then a steady speed shear above it. Direction turns
// with height (the Ekman spiral): the wind veers (turns clockwise) going up in the northern hemisphere and backs in
// the southern, ≈10–20° across the boundary layer over water and 25–40° over land, plus a slower thermal-wind turn
// above. Cloud layers drift with the mean wind at their own height, so cumulus at 1500 m runs faster and a few tens of
// degrees right of the surface breeze.
using System;

namespace FoilLab.Sim.Weather
{
    public sealed class WindAloft
    {
        /// <summary>Power-law exponent below the boundary-layer top (0.11 open water, ≈0.14 lake shores, 0.2+ over land).</summary>
        public double Alpha = 0.11;
        /// <summary>Top of the mixed (boundary) layer, metres.</summary>
        public double BoundaryLayerTopM = 900.0;
        /// <summary>Total turn of the wind from 10 m to the boundary-layer top, degrees (unsigned; the hemisphere sets the sense).</summary>
        public double VeerAcrossBoundaryLayerDeg = 15.0;
        /// <summary>Speed increase above the boundary layer, m/s per km.</summary>
        public double ShearAboveMsPerKm = 2.0;
        /// <summary>Further turn above the boundary layer, degrees per km (warm advection veers, cold backs).</summary>
        public double VeerAboveDegPerKm = 4.0;
        /// <summary>+1 north of the equator (veer = clockwise), −1 south.</summary>
        public double Hemisphere = 1.0;

        /// <summary>Mean wind speed (m/s) at height <paramref name="hM"/> for a 10 m mean speed.</summary>
        public double SpeedAt(double speed10, double hM)
        {
            double h = Math.Max(hM, 1.0);
            double top = Math.Max(BoundaryLayerTopM, 20.0);
            if (h <= top) return speed10 * Math.Pow(h / 10.0, Alpha);
            double vTop = speed10 * Math.Pow(top / 10.0, Alpha);
            return vTop + ShearAboveMsPerKm * (h - top) / 1000.0;
        }

        /// <summary>Signed turn of the wind direction (degrees, + = clockwise) at <paramref name="hM"/> relative to 10 m.</summary>
        public double VeerAt(double hM)
        {
            double top = Math.Max(BoundaryLayerTopM, 20.0);
            double h = Math.Max(hM, 10.0);
            double turn;
            if (h <= top)
            {
                // most of the Ekman turn happens in the lower half of the layer
                double s = (h - 10.0) / (top - 10.0);
                turn = VeerAcrossBoundaryLayerDeg * (1.0 - (1.0 - s) * (1.0 - s));
            }
            else turn = VeerAcrossBoundaryLayerDeg + VeerAboveDegPerKm * (h - top) / 1000.0;
            return Hemisphere * turn;
        }

        /// <summary>
        /// Mean wind velocity (m/s, web frame x / z, the direction the air moves toward) at height <paramref name="hM"/>, for a
        /// surface wind of <paramref name="speed10"/> m/s blowing toward compass azimuth <paramref name="toAzimuthDeg"/>.
        /// </summary>
        public void VelocityAt(in CompassFrame frame, double speed10, double toAzimuthDeg, double hM, out double vx, out double vz)
        {
            double s = SpeedAt(speed10, hM);
            frame.Dir(toAzimuthDeg + VeerAt(hM), out double dx, out double dz);
            vx = s * dx; vz = s * dz;
        }

        /// <summary>Set Ekman veer for the surface under the boundary layer: smooth water turns the wind less than land.</summary>
        public void SetSurface(bool overLand, double latitudeDeg)
        {
            Hemisphere = latitudeDeg >= 0 ? 1.0 : -1.0;
            VeerAcrossBoundaryLayerDeg = overLand ? 30.0 : 15.0;
            Alpha = overLand ? 0.16 : 0.11;
        }
    }
}
