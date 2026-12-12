// ShelterGridBuilder.cs — the per-venue ShelterGrid: depth = the water shader's 3-zone bathymetry (bathyCurve) of the signed
// distance offshore, then the upwind fetch per compass direction. Two sources: CdA's baked shore field (terrain.js SHORE_FIELD,
// 4096 m round CdA), and any other venue with DEMs through TerrainQueries.DistanceToShore (Tahoe, SF Bay, Garda, Hood River),
// so the shore and fetch damping covers every map with land in it. Venues with no terrain (open ocean) have no grid: the sea is
// unbounded there. Runs off the main thread (pure C#); EnvironmentView hands the result to the WaveModel and the GPU.
using System.Threading.Tasks;
using FoilLab.Sim;

namespace FoilLab
{
    public static class ShelterGridBuilder
    {
        public const int FineRes = 512, FetchRes = 128;

        /// <summary>WaterRealistic / WaterVS bathyCurve: metres offshore -> water depth (m).</summary>
        public static double BathyCurve(double d)
        {
            d = System.Math.Max(d, 0.0);
            if (d <= 25.0) { double u = d / 25.0; return 2.0 * u * u * (3.0 - 2.0 * u); }
            if (d <= 120.0) { double u = (d - 25.0) / 95.0; return 2.0 + 2.6 * u * u * (3.0 - 2.0 * u); }
            double s = System.Math.Min((d - 120.0) / 180.0, 1.0);
            return 4.6 + (22.0 - 4.6) * s * s * (3.0 - 2.0 * s);
        }

        public static ShelterGrid Build(ShoreField shore, double windToward, int fineRes = FineRes, int fetchRes = FetchRes)
        {
            double size = ShoreField.Size, x0 = ShoreField.CentreX - size / 2, z0 = ShoreField.CentreZ - size / 2, cell = size / fineRes;
            var g = new ShelterGrid(fineRes, x0, z0, cell, fetchRes);
            int R = ShoreField.Res; double sc = (double)R / fineRes;
            for (int j = 0; j < fineRes; j++)
            for (int i = 0; i < fineRes; i++)
            {   // bilinear signed distance at the fine texel centre
                double gx = (i + 0.5) * sc - 0.5, gz = (j + 0.5) * sc - 0.5;
                int i0 = System.Math.Max(0, System.Math.Min(R - 1, (int)System.Math.Floor(gx))), j0 = System.Math.Max(0, System.Math.Min(R - 1, (int)System.Math.Floor(gz)));
                int i1 = System.Math.Min(R - 1, i0 + 1), j1 = System.Math.Min(R - 1, j0 + 1);
                double fx = SimMath.Clamp(gx - i0, 0, 1), fz = SimMath.Clamp(gz - j0, 0, 1);
                double a = shore.Sdf[j0 * R + i0] + (shore.Sdf[j0 * R + i1] - shore.Sdf[j0 * R + i0]) * fx;
                double b = shore.Sdf[j1 * R + i0] + (shore.Sdf[j1 * R + i1] - shore.Sdf[j1 * R + i0]) * fx;
                double sd = a + (b - a) * fz;
                g.Depth[j * fineRes + i] = sd > 0 ? (float)BathyCurve(sd) : 0f;
            }
            g.ComputeFetch();
            g.Rebuild(windToward, true);
            return g;
        }

        #if UNITY_WEBGL && !UNITY_EDITOR
        // WebGL runs one thread: build inline (the task is already complete when it returns)
        public static Task<ShelterGrid> BuildAsync(ShoreField shore, double windToward) => Task.FromResult(Build(shore, windToward));
#else
        public static Task<ShelterGrid> BuildAsync(ShoreField shore, double windToward) => Task.Run(() => Build(shore, windToward));
#endif

        /// <summary>Terrain grid size (m) and resolution: 6144 m square at 12 m texels round the start, so the boat's usual sailing
        /// area has its shore. Beyond it the sea is open water at the sea state's reference depth.</summary>
        public const double TerrainSize = 6144;

        /// <summary>The grid from a venue's DEM queries, centred on (cx, cz) (web frame). Land reads as depth 0; off the grid is open water.</summary>
        public static ShelterGrid Build(TerrainQueries q, double cx, double cz, double windToward, double size = TerrainSize, int fineRes = FineRes, int fetchRes = FetchRes)
        {
            double x0 = cx - size / 2, z0 = cz - size / 2, cell = size / fineRes;
            var g = new ShelterGrid(fineRes, x0, z0, cell, fetchRes);
            for (int j = 0; j < fineRes; j++)
            for (int i = 0; i < fineRes; i++)
            {
                double x = x0 + (i + 0.5) * cell, z = z0 + (j + 0.5) * cell;
                double sd = q.DistanceToShore(x, z);
                g.Depth[j * fineRes + i] = sd > 0 ? (float)BathyCurve(sd) : 0f;
            }
            g.ComputeFetch();
            g.Rebuild(windToward, true);
            return g;
        }

        #if UNITY_WEBGL && !UNITY_EDITOR
        public static Task<ShelterGrid> BuildAsync(TerrainQueries q, double cx, double cz, double windToward) => Task.FromResult(Build(q, cx, cz, windToward));
#else
        public static Task<ShelterGrid> BuildAsync(TerrainQueries q, double cx, double cz, double windToward) => Task.Run(() => Build(q, cx, cz, windToward));
#endif
    }
}
