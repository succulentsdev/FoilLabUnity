// CloudLayer.cs — one cloud deck: genus, cover, density, base and thickness, and its position in the drifting
// cloud field. The field is CloudNoise fBm in the layer's own frame; the layer frame slides over the ground with the
// mean wind at the deck's height (CloudSystemState.Advance), so the same cell is in the same place for the sim's
// shadows, the baked HDRP cloud map and every later query.
using System;

namespace FoilLab.Sim.Weather
{
    public enum CloudGenus { Cumulus = 0, Stratus = 1, Altocumulus = 2, Cirrus = 3 }

    public sealed class CloudLayer
    {
        public readonly CloudGenus Genus;
        /// <summary>Fraction of the sky the deck covers, 0..1.</summary>
        public double Coverage;
        /// <summary>Optical density 0..1 (thin and bright to thick and grey).</summary>
        public double Density = 0.7;
        public double BaseM, ThicknessM;
        /// <summary>Typical cell size, metres.</summary>
        public readonly double CellM;
        /// <summary>Edge softness in fBm units (sharp cumulus, soft stratus).</summary>
        public readonly double Softness;
        public readonly int Octaves;
        /// <summary>Fraction of the beam a fully covered, density-1 deck stops.</summary>
        public readonly double MaxOpacity;
        public readonly uint Seed;

        /// <summary>Tile length of the field, metres (whole cells; the HDRP cloud map is one tile).</summary>
        public readonly double PeriodM;
        public readonly int PeriodCells;
        /// <summary>How far the field has drifted, metres in the web frame, wrapped to one period.</summary>
        public double OffsetX, OffsetZ;
        /// <summary>Drift velocity from the last Advance, m/s (web frame).</summary>
        public double DriftX, DriftZ;
        /// <summary>Cirrus streaks: stretch along <see cref="StretchAzimuthDeg"/> (1 = round cells).</summary>
        public double Stretch = 1.0;
        public double StretchX = 0.0, StretchZ = -1.0;

        public double MidHeightM => BaseM + 0.5 * ThicknessM;
        public double TopM => BaseM + ThicknessM;

        public CloudLayer(CloudGenus genus, double periodM, uint seed)
        {
            Genus = genus; Seed = seed;
            switch (genus)
            {
                case CloudGenus.Cumulus: CellM = 1280; Softness = 0.035; Octaves = 4; MaxOpacity = 0.86; BaseM = 1200; ThicknessM = 1000; break;
                case CloudGenus.Stratus: CellM = 5120; Softness = 0.10; Octaves = 4; MaxOpacity = 0.92; BaseM = 450; ThicknessM = 350; break;
                case CloudGenus.Altocumulus: CellM = 640; Softness = 0.04; Octaves = 4; MaxOpacity = 0.55; BaseM = 3600; ThicknessM = 400; break;
                default: CellM = 2560; Softness = 0.12; Octaves = 4; MaxOpacity = 0.18; BaseM = 8000; ThicknessM = 600; Stretch = 4.0; break;
            }
            PeriodCells = Math.Max(1, (int)Math.Round(periodM / CellM));
            PeriodM = PeriodCells * CellM;
        }

        /// <summary>Cloud amount 0..1 at a point of the layer's own (drift-free) frame; soft-edged, mean ≈ <see cref="Coverage"/>.</summary>
        public double LocalCoverage(double lx, double lz)
        {
            LocalField(lx, lz, out double n, out double t);
            return Astro.Smooth(t - Softness, t + Softness, n);
        }

        /// <summary>The layer's fBm value <paramref name="n"/> at a local point and the threshold <paramref name="t"/> it must
        /// pass to be cloud (n − t is how deep inside a cloud the point is): <see cref="LocalCoverage"/> is a smoothstep of it,
        /// and HDRP's cloud map shapes each cumulus from it (soft fringe, taller core).</summary>
        public void LocalField(double lx, double lz, out double n, out double t)
        {
            if (Coverage <= 0.002) { n = 0; t = 1; return; }
            if (Coverage >= 0.998) { n = 1; t = 0; return; }
            double u = lx / CellM, v = lz / CellM;
            if (Stretch > 1.0001)
            {
                double a = lx * StretchX + lz * StretchZ, b = lx * StretchZ - lz * StretchX;   // along / across the streaks
                u = a / (CellM * Stretch); v = b / CellM;
            }
            n = CloudNoise.Fbm(u, v, PeriodCells, Octaves, Seed);
            t = CloudNoise.Threshold(Coverage);
        }

        /// <summary>Cloud amount 0..1 above world point (x, z) (web frame) at the deck's height.</summary>
        public double CoverageAt(double x, double z) => LocalCoverage(x - OffsetX, z - OffsetZ);

        /// <summary>Fraction of sunlight passing a vertical column through the deck with this cloud amount.</summary>
        public double Transmittance(double amount) => 1.0 - MaxOpacity * Density * amount;

        public void Drift(double vx, double vz, double dt)
        {
            DriftX = vx; DriftZ = vz;
            OffsetX += vx * dt; OffsetZ += vz * dt;
            if (Stretch <= 1.0001)
            {
                OffsetX -= PeriodM * Math.Floor(OffsetX / PeriodM);
                OffsetZ -= PeriodM * Math.Floor(OffsetZ / PeriodM);
            }
            else
            {
                // streaked cirrus is not tileable in an arbitrary direction: keep the offset small but continuous
                const double big = 1e7;
                if (Math.Abs(OffsetX) > big) OffsetX = 0;
                if (Math.Abs(OffsetZ) > big) OffsetZ = 0;
            }
        }

        public void SetStretchAzimuth(in CompassFrame frame, double azDeg) => frame.Dir(azDeg, out StretchX, out StretchZ);
    }
}
