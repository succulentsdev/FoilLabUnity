// ShelterGrid.cs — per-lake wave attenuation near shore, shared by the CPU wave query and the water shader.
//
// Two baked inputs over one square (web frame, texel (i, j) centred at x0 + (i + .5)·cell, z0 + (j + .5)·cell, row j along
// +z — ShoreField's convention, so the shader samples it with the same transform):
//   Depth[j·n + i]            water depth (m), 0 on land (fine grid, n²)
//   Fetch[(j·m + i)·8 + d]    open-water distance (m) upwind along compass direction d (d·45°, angle atan2(z, x)) before land,
//                             on a coarse m² grid over the same square (fetch varies slowly; marching it at full res is costly)
// For the current wind, Rebuild() folds them into Atten[] = DepthFade(depth) × Shelter(fetch): the wind sea's factor, one float
// per texel; and, for the swell's heading, SwellAtten[] = DepthFade(depth) × SwellShelter(open water toward where the swell comes
// from): headlands and the bay's mouth cast a swell shadow that energy only partly refracts and diffracts into.
// The CPU (Attenuation, SwellAttenuation, DepthAt) and the shader (FoilLabGerstner.hlsl, which loads the 4 texels and blends
// them in the same order) bilinearly interpolate the same arrays, so the two agree to float rounding.
using System;

namespace FoilLab.Sim
{
    public sealed class ShelterGrid
    {
        public const int Dirs = 8;
        /// <summary>Upwind fetch (m) at which shelter reaches 1 (the sea is "fully developed" for this lake's chop).</summary>
        public double FullFetchM = 600;
        /// <summary>Shelter floor right at a lee shore (some wave energy wraps around points and refracts in).</summary>
        public double MinShelter = 0.12;
        /// <summary>Open water (m) toward the swell's source at which the swell is unblocked, and the floor in its shadow.</summary>
        public double FullSwellFetchM = 3000, MinSwellShelter = 0.06;

        public readonly int N, M;
        public readonly double X0, Z0, Cell, FetchCell;
        public readonly float[] Depth, Fetch, Atten, SwellAtten;
        double _builtToward = double.NaN, _builtSwell = double.NaN;
        /// <summary>Bumped by every Rebuild that changed Atten (the GPU upload watches it).</summary>
        public int Version { get; private set; }

        public ShelterGrid(int n, double x0, double z0, double cell, int fetchN = 128)
        {
            if (n < 2 || fetchN < 2) throw new ArgumentOutOfRangeException(nameof(n));
            N = n; M = fetchN; X0 = x0; Z0 = z0; Cell = cell; FetchCell = cell * n / fetchN;
            Depth = new float[n * n]; Fetch = new float[fetchN * fetchN * Dirs]; Atten = new float[n * n]; SwellAtten = new float[n * n];
            for (int i = 0; i < Atten.Length; i++) { Atten[i] = 1; SwellAtten[i] = 1; }
        }

        public double Size => N * Cell;

        /// <summary>Recompute Atten for wind blowing toward `toward` (rad), and SwellAtten for a swell travelling toward `swellToward`
        /// (NaN = same as the wind). Skips the work for changes under ~1°. Allocates nothing.</summary>
        public bool Rebuild(double toward, bool force = false) => Rebuild(toward, double.NaN, force);

        public bool Rebuild(double toward, double swellToward, bool force)
        {
            if (double.IsNaN(swellToward)) swellToward = toward;
            if (!force && Near(toward, _builtToward) && Near(swellToward, _builtSwell)) return false;
            _builtToward = toward; _builtSwell = swellToward;
            Dir(toward + Math.PI, out int d0, out int d1, out double fu);          // upwind = where the wind comes FROM
            Dir(swellToward + Math.PI, out int s0, out int s1, out double su);     // where the swell comes from
            for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                int c = j * N + i;
                double depth = Depth[c];
                if (depth <= 0) { Atten[c] = 0; SwellAtten[c] = 0; continue; }
                double x = X0 + (i + 0.5) * Cell, z = Z0 + (j + 0.5) * Cell, df = WaveModel.DepthFadeOf(depth);
                Atten[c] = (float)(df * ShelterOf(FetchAt(x, z, d0, d1, fu)));
                SwellAtten[c] = (float)(df * SwellShelterOf(FetchAt(x, z, s0, s1, su)));
            }
            Version++;
            return true;
        }

        static bool Near(double a, double b) => !double.IsNaN(b) && Math.Abs(Math.Atan2(Math.Sin(a - b), Math.Cos(a - b))) < 0.0175;

        static void Dir(double from, out int d0, out int d1, out double fu)
        {
            double u = from / (2 * Math.PI / Dirs);
            u -= Math.Floor(u / Dirs) * Dirs;
            d0 = (int)Math.Floor(u) % Dirs; d1 = (d0 + 1) % Dirs; fu = u - Math.Floor(u);
        }

        double FetchAt(double x, double z, int d0, int d1, double fu)
        {
            double gx = SimMath.Clamp((x - X0) / FetchCell - 0.5, 0, M - 1), gz = SimMath.Clamp((z - Z0) / FetchCell - 0.5, 0, M - 1);
            int i0 = (int)gx, j0 = (int)gz, i1 = Math.Min(M - 1, i0 + 1), j1 = Math.Min(M - 1, j0 + 1);
            double fx = gx - i0, fz = gz - j0;
            double F(int i, int j) => Fetch[(j * M + i) * Dirs + d0] * (1 - fu) + Fetch[(j * M + i) * Dirs + d1] * fu;
            double r0 = F(i0, j0) + (F(i1, j0) - F(i0, j0)) * fx, r1 = F(i0, j1) + (F(i1, j1) - F(i0, j1)) * fx;
            return r0 + (r1 - r0) * fz;
        }

        public double ShelterOf(double fetchM)
        {
            double t = SimMath.Clamp(fetchM / Math.Max(FullFetchM, 1e-3), 0, 1);
            double s = t * t * (3 - 2 * t);
            return MinShelter + (1 - MinShelter) * s;
        }

        public double SwellShelterOf(double fetchM)
        {
            double t = SimMath.Clamp(fetchM / Math.Max(FullSwellFetchM, 1e-3), 0, 1);
            double s = t * t * (3 - 2 * t);
            return MinSwellShelter + (1 - MinSwellShelter) * s;
        }

        /// <summary>Bilinear (wind-sea) attenuation at web-frame (x, z): 1 outside the grid (open lake), as the shader.</summary>
        public double Attenuation(double x, double z) => Bilinear(Atten, x, z, 1);

        /// <summary>Bilinear swell attenuation at (x, z): 1 outside the grid.</summary>
        public double SwellAttenuation(double x, double z) => Bilinear(SwellAtten, x, z, 1);

        /// <summary>All three fields at once (one texel lookup): wind-sea and swell attenuation, and depth (`outside` off the grid).</summary>
        public void Fields(double x, double z, double outside, out double wind, out double swell, out double depth)
        {
            if (x < X0 || z < Z0 || x > X0 + Size || z > Z0 + Size) { wind = 1; swell = 1; depth = outside; return; }
            double gx = (x - X0) / Cell - 0.5, gz = (z - Z0) / Cell - 0.5;
            int i0 = (int)Math.Floor(gx), j0 = (int)Math.Floor(gz);
            double fx = gx - i0, fz = gz - j0;
            int i1 = Math.Min(N - 1, Math.Max(0, i0 + 1)), j1 = Math.Min(N - 1, Math.Max(0, j0 + 1));
            i0 = Math.Min(N - 1, Math.Max(0, i0)); j0 = Math.Min(N - 1, Math.Max(0, j0));
            int c00 = j0 * N + i0, c10 = j0 * N + i1, c01 = j1 * N + i0, c11 = j1 * N + i1;
            wind = Lerp2(Atten[c00], Atten[c10], Atten[c01], Atten[c11], fx, fz);
            swell = Lerp2(SwellAtten[c00], SwellAtten[c10], SwellAtten[c01], SwellAtten[c11], fx, fz);
            depth = Lerp2(Depth[c00], Depth[c10], Depth[c01], Depth[c11], fx, fz);
        }

        // same blend order as FoilLabGerstner.hlsl
        static double Lerp2(double a00, double a10, double a01, double a11, double fx, double fz)
        {
            double r0 = a00 + (a10 - a00) * fx, r1 = a01 + (a11 - a01) * fx;
            return r0 + (r1 - r0) * fz;
        }

        /// <summary>Bilinear depth at (x, z) (m); `outside` beyond the grid.</summary>
        public double DepthAt(double x, double z, double outside) => Bilinear(Depth, x, z, outside);

        /// <summary>Shelter for the last Rebuild's wind at (x, z), nearest texel (diagnostic).</summary>
        public double ShelterAt(double x, double z)
        {
            if (double.IsNaN(_builtToward) || x < X0 || z < Z0 || x > X0 + Size || z > Z0 + Size) return 1;
            Dir(_builtToward + Math.PI, out int d0, out int d1, out double fu);
            return ShelterOf(FetchAt(x, z, d0, d1, fu));
        }

        double Bilinear(float[] a, double x, double z, double outside)
        {
            if (x < X0 || z < Z0 || x > X0 + Size || z > Z0 + Size) return outside;
            double gx = (x - X0) / Cell - 0.5, gz = (z - Z0) / Cell - 0.5;
            int i0 = (int)Math.Floor(gx), j0 = (int)Math.Floor(gz);
            double fx = gx - i0, fz = gz - j0;
            int i1 = Math.Min(N - 1, Math.Max(0, i0 + 1)), j1 = Math.Min(N - 1, Math.Max(0, j0 + 1));
            i0 = Math.Min(N - 1, Math.Max(0, i0)); j0 = Math.Min(N - 1, Math.Max(0, j0));
            // same blend order as FoilLabGerstner.hlsl FL_WaveAtten
            double a00 = a[j0 * N + i0], a10 = a[j0 * N + i1], a01 = a[j1 * N + i0], a11 = a[j1 * N + i1];
            return Lerp2(a00, a10, a01, a11, fx, fz);
        }

        /// <summary>Fill Fetch by marching upwind on the coarse grid from every water cell (a cell is water when the fine Depth at its
        /// centre is), up to maxM metres. Call once after Depth is filled: a bake step, O(M²·Dirs·maxM/FetchCell), allocates only the mask.</summary>
        public void ComputeFetch(double maxM = 4000)
        {
            var water = new bool[M * M];
            for (int j = 0; j < M; j++)
            for (int i = 0; i < M; i++)
                water[j * M + i] = DepthAt(X0 + (i + 0.5) * FetchCell, Z0 + (j + 0.5) * FetchCell, 0) > 0;
            int maxSteps = (int)Math.Ceiling(maxM / FetchCell);
            for (int d = 0; d < Dirs; d++)
            {
                double a = d * 2 * Math.PI / Dirs, sx = Math.Cos(a), sz = Math.Sin(a);
                for (int j = 0; j < M; j++)
                for (int i = 0; i < M; i++)
                {
                    int c = j * M + i;
                    if (!water[c]) { Fetch[c * Dirs + d] = 0; continue; }
                    double px = i, pz = j; int k = 0;
                    for (; k < maxSteps; k++)
                    {
                        px += sx; pz += sz;
                        int ii = (int)Math.Round(px), jj = (int)Math.Round(pz);
                        if (ii < 0 || jj < 0 || ii >= M || jj >= M) { k = maxSteps; break; }   // off the grid: open water beyond
                        if (!water[jj * M + ii]) break;
                    }
                    Fetch[c * Dirs + d] = (float)Math.Min(maxM, k * FetchCell);
                }
            }
            _builtToward = double.NaN; _builtSwell = double.NaN;
        }

        /// <summary>A grid with no land: depth `depth` everywhere and full fetch (tests, open lakes).</summary>
        public static ShelterGrid Open(int n, double x0, double z0, double cell, double depth)
        {
            var g = new ShelterGrid(n, x0, z0, cell, Math.Max(2, n / 4));
            for (int i = 0; i < g.Depth.Length; i++) g.Depth[i] = (float)depth;
            for (int i = 0; i < g.Fetch.Length; i++) g.Fetch[i] = 1e5f;
            g.Rebuild(0, true);
            return g;
        }
    }
}
