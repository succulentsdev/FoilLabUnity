// CloudNoise.cs — deterministic, tileable value-noise fBm for cloud cover. Periodic in both axes with a whole number of
// lattice cells per tile, so the field baked into HDRP's cloud map repeats seamlessly while the sim samples the same
// field at any world position. Integer hashing, no tables, no allocation.
using System;

namespace FoilLab.Sim.Weather
{
    public static class CloudNoise
    {
        static double Hash(int ix, int iy, uint seed)
        {
            unchecked
            {
                uint h = (uint)ix * 374761393u + (uint)iy * 668265263u + seed * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFFu) / 16777215.0;
            }
        }

        static int Wrap(int i, int p) { int r = i % p; return r < 0 ? r + p : r; }

        /// <summary>Value noise in [0, 1] at (u, v) lattice units, periodic with <paramref name="period"/> cells.</summary>
        public static double Value(double u, double v, int period, uint seed)
        {
            double fu = Math.Floor(u), fv = Math.Floor(v);
            int iu = (int)fu, iv = (int)fv;
            double tu = u - fu, tv = v - fv;
            tu = tu * tu * tu * (tu * (tu * 6 - 15) + 10);
            tv = tv * tv * tv * (tv * (tv * 6 - 15) + 10);
            int x0 = Wrap(iu, period), x1 = Wrap(iu + 1, period), y0 = Wrap(iv, period), y1 = Wrap(iv + 1, period);
            double a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
            double ab = a + (b - a) * tu, cd = c + (d - c) * tu;
            return ab + (cd - ab) * tv;
        }

        /// <summary>fBm with gain 0.5 and lacunarity 2, normalised to [0, 1]; periodic like <see cref="Value"/>.</summary>
        public static double Fbm(double u, double v, int period, int octaves, uint seed)
        {
            double sum = 0, amp = 1, norm = 0, f = 1;
            int p = period;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Value(u * f + 17.31 * o, v * f - 9.17 * o, p, seed + (uint)o * 101u);
                norm += amp; amp *= 0.5; f *= 2; p *= 2;
            }
            return sum / norm;
        }

        // Quantiles of Fbm (4 octaves) at cumulative probabilities 0, 1/16, …, 1, measured over a large sample
        // (CloudNoiseCalibration in the tests). Coverage c covers the area where Fbm > Quantile(1 − c).
        static readonly double[] Q4 =
        {
            0.000000, 0.284158, 0.332821, 0.368616, 0.398727, 0.426175, 0.451907, 0.476648, 0.500913,
            0.525014, 0.549401, 0.574780, 0.602109, 0.632014, 0.667707, 0.715598, 1.000000,
        };

        /// <summary>The fBm value exceeded on a fraction <paramref name="coverage"/> of the plane.</summary>
        public static double Threshold(double coverage)
        {
            double p = Astro.Clamp(1.0 - coverage, 0, 1) * 16.0;
            int i = (int)Math.Floor(p);
            if (i >= 16) return Q4[16];
            double t = p - i;
            return Q4[i] + (Q4[i + 1] - Q4[i]) * t;
        }
    }
}
