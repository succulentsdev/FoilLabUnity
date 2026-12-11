// SquallFront.cs — a squall line: a band of cumulonimbus with a rain curtain, and ahead of it the gust front where
// rain-cooled outflow spreads along the surface. Passing the front the breeze jumps 30–60 %, veers 20–40° and then
// eases off in the rain behind. The line rides in the cumulus layer's frame (it is steered by the cloud-level wind),
// so it stays put in the baked cloud map and needs no re-bake as it crosses the course; only its strength eases.
//
// Geometry along the line's axis (the steering wind's direction, metres, + = downwind):
//      … clear │ gust front  │ rain curtain │ trailing rain … 
//              d = +lead      d = 0          d = −width
using System;

namespace FoilLab.Sim.Weather
{
    public sealed class SquallFront
    {
        /// <summary>Overall strength 0..1 (WeatherSim eases it from the preset / script).</summary>
        public double Intensity;
        /// <summary>Unit direction the line advances (web frame), set when the squall is laid down.</summary>
        public double AxisX = 0.0, AxisZ = -1.0;
        /// <summary>Position of the rain curtain's leading edge along the axis, in the carrying layer's frame (metres).</summary>
        public double FrontAlongM;
        /// <summary>Depth of the rain curtain, metres.</summary>
        public double RainWidthM = 3500.0;
        /// <summary>How far the gust front runs ahead of the rain, metres.</summary>
        public double GustLeadM = 1800.0;
        /// <summary>Peak surface wind factor at the gust front for Intensity 1.</summary>
        public double PeakGust = 1.55;
        /// <summary>Peak veer at the gust front for Intensity 1, degrees.</summary>
        public double PeakVeerDeg = 30.0;
        public double PeriodM = 40960.0;

        /// <summary>Signed distance (metres, + = downwind, ahead of the rain) of layer-frame point (lx, lz) from the front.</summary>
        public double Distance(double lx, double lz)
        {
            double along = lx * AxisX + lz * AxisZ;
            double d = along - FrontAlongM;
            d -= PeriodM * Math.Floor(d / PeriodM + 0.5);   // nearest copy on the tiled field
            return d;
        }

        /// <summary>Surface effects at layer-frame point: wind factor (×), veer (radians, + clockwise) and rain 0..1.</summary>
        public void Surface(double lx, double lz, double hemisphere, out double gustFactor, out double veerRad, out double rain)
        {
            gustFactor = 1.0; veerRad = 0.0; rain = 0.0;
            if (Intensity <= 0.001) return;
            double d = Distance(lx, lz);
            // gust front: rises over the last third of the lead, peaks just ahead of the rain, eases through the curtain
            double ahead = Astro.Smooth(GustLeadM, GustLeadM * 0.35, d);
            double behind = Math.Exp(-Math.Max(-d, 0.0) / (RainWidthM * 0.6));
            double front = ahead * behind;
            gustFactor = 1.0 + Intensity * (PeakGust - 1.0) * front;
            // the veer holds after the front passes and relaxes in the trailing rain
            veerRad = hemisphere * Intensity * PeakVeerDeg * Astro.D2R * ahead * Math.Exp(-Math.Max(-d - RainWidthM, 0.0) / RainWidthM);
            double inRain = Astro.Smooth(300.0, -400.0, d) * Astro.Smooth(-RainWidthM * 1.6, -RainWidthM * 0.7, d);
            rain = Intensity * inRain;
        }

        /// <summary>Cumulonimbus cloud amount 0..1 the line adds at a layer-frame point (anvil spreads ahead of the rain).</summary>
        public double Cloud(double lx, double lz)
        {
            if (Intensity <= 0.001) return 0;
            double d = Distance(lx, lz);
            double c = Astro.Smooth(GustLeadM * 1.4, GustLeadM * 0.2, d) * Astro.Smooth(-RainWidthM * 2.2, -RainWidthM * 0.9, d);
            return Intensity * c;
        }
    }
}
