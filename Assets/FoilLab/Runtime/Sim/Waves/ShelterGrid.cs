// ShelterGrid.cs — per-lake wave attenuation near shore, shared by the CPU wave query and the water shader.
//
// Two baked inputs over one square (web frame, texel (i, j) centred at x0 + (i + .5)·cell, z0 + (j + .5)·cell, row j along
// +z — ShoreField's convention, so the shader samples it with the same transform):
//   Depth[j·n + i]            water depth (m), 0 on land (fine grid, n²)
//   Fetch[(j·m + i)·8 + d]    open-water distance (m) upwind along compass direction d (d·45°, angle atan2(z, x)) before land,
//                             on a coarse m² grid over the same square (fetch varies slowly; marching it at full res is costly)
// For the current wind, Rebuild() folds them into Atten[] = DepthFade(depth) × Shelter(fetch): one float per texel.
// The CPU (Attenuation) and the shader (FoilLabGerstner.hlsl, which loads the 4 texels and blends them in the same order)
// both bilinearly interpolate that one array, so the two agree to float rounding.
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

        public readonly int N, M;
        public readonly double X0, Z0, Cell, FetchCell;
        public readonly float[] Depth, Fetch, Atten;
        double _builtToward = double.NaN;
        /// <summary>Bumped by every Rebuild that changed Atten (the GPU upload watches it).</summary>
        public int Version { get; private set; }

        public ShelterGrid(int n, double x0, double z0, double cell, int fetchN = 128)
        {
            if (n < 2 || fetchN < 2) throw new ArgumentOutOfRangeException(nameof(n));
            N = n; M = fetchN; X0 = x0; Z0 = z0; Cell = cell; FetchCell = cell * n / fetchN;
            Depth = new float[n * n]; Fetch = new float[fetchN * fetchN * Dirs]; Atten = new float[n * n];
            for (int i = 0; i < Atten.Length; i++) Atten[i] = 1;
        }

        public double Size => N * Cell;

        /// <summary>Recompute Atten for wind blowing toward `toward` (rad). Skips the work for changes under ~1°. Allocates nothing.</summary>
        public bool Rebuild(double toward, bool force = false)
        {
            if (!force && !double.IsNaN(_builtToward) && Math.Abs(Math.Atan2(Math.Sin(toward - _builtToward), Math.Cos(toward - _builtToward))) < 0.0175) return false;
            _builtToward = toward;
            // upwind = where the wind comes FROM
            double from = toward + Math.PI;
            double u = from / (2 * Math.PI / Dirs);
            u -= Math.Floor(u / Dirs) * Dirs;
            int d0 = (int)Math.Floor(u) % Dirs, d1 = (d0 + 1) % Dirs; double fu = u - Math.Floor(u);
            for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                int c = j * N + i;
                double depth = Depth[c];
                if (depth <= 0) { Atten[c] = 0; continue; }
                double fetch = FetchAt(X0 + (i + 0.5) * Cell, Z0 + (j + 0.5) * Cell, d0, d1, fu);
                Atten[c] = (float)(WaveModel.DepthFadeOf(depth) * ShelterOf(fetch));
            }
            Version++;
            return true;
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

        /// <summary>Bilinear attenuation at web-frame (x, z): 1 outside the grid (open lake), as the shader.</summary>
        public double Attenuation(double x, double z) => Bilinear(Atten, x, z, 1);

        /// <summary>Bilinear depth at (x, z) (m); `outside` beyond the grid.</summary>
        public double DepthAt(double x, double z, double outside) => Bilinear(Depth, x, z, outside);

        /// <summary>Shelter for the last Rebuild's wind at (x, z), nearest texel (diagnostic).</summary>
        public double ShelterAt(double x, double z)
        {
            if (double.IsNaN(_builtToward) || x < X0 || z < Z0 || x > X0 + Size || z > Z0 + Size) return 1;
            double from = _builtToward + Math.PI, u = from / (2 * Math.PI / Dirs); u -= Math.Floor(u / Dirs) * Dirs;
            int d0 = (int)Math.Floor(u) % Dirs, d1 = (d0 + 1) % Dirs; double fu = u - Math.Floor(u);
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
            double r0 = a00 + (a10 - a00) * fx, r1 = a01 + (a11 - a01) * fx;
            return r0 + (r1 - r0) * fz;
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
            _builtToward = double.NaN;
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
