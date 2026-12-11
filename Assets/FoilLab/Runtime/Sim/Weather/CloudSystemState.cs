// CloudSystemState.cs — the four cloud decks (cumulus, stratus, altocumulus, cirrus) and the squall line, advected by
// WindAloft at each deck's own height. It answers the questions the renderer and the sailing sim ask: how much cloud is
// above a point, how much sunlight reaches a point on the water (shadows thrown along the sun's direction, so a
// cumulus at 1500 m with the sun at 30° shades water 2.6 km down-sun of it), the mean sky cover for lighting, and it
// fills caller-owned buffers for the HDRP cloud map and the shadow texture. No allocation after construction.
using System;

namespace FoilLab.Sim.Weather
{
    public sealed class CloudSystemState
    {
        public const int LayerCount = 4;
        public const double DefaultPeriodM = 40960.0;

        public readonly CloudLayer[] Layers = new CloudLayer[LayerCount];
        public readonly SquallFront Squall = new SquallFront();
        public readonly double PeriodM;

        public CloudLayer Cumulus => Layers[(int)CloudGenus.Cumulus];
        public CloudLayer Stratus => Layers[(int)CloudGenus.Stratus];
        public CloudLayer Altocumulus => Layers[(int)CloudGenus.Altocumulus];
        public CloudLayer Cirrus => Layers[(int)CloudGenus.Cirrus];

        public CloudSystemState(double periodM = DefaultPeriodM, uint seed = 20261211u)
        {
            PeriodM = periodM;
            for (int i = 0; i < LayerCount; i++) Layers[i] = new CloudLayer((CloudGenus)i, periodM, seed + (uint)i * 7919u);
            Squall.PeriodM = Cumulus.PeriodM;
        }

        /// <summary>Drift every deck with the mean wind at its height for <paramref name="dt"/> weather seconds.</summary>
        public void Advance(double dt, in CompassFrame frame, WindAloft wind, double speed10, double toAzimuthDeg)
        {
            for (int i = 0; i < LayerCount; i++)
            {
                var l = Layers[i];
                wind.VelocityAt(frame, speed10, toAzimuthDeg, l.MidHeightM, out double vx, out double vz);
                l.Drift(vx, vz, dt);
            }
        }

        /// <summary>Cloud amount 0..1 of one deck above world point (x, z); the cumulus deck includes the squall line.</summary>
        public double CoverageAt(CloudGenus g, double x, double z)
        {
            var l = Layers[(int)g];
            double lx = x - l.OffsetX, lz = z - l.OffsetZ;
            double c = l.LocalCoverage(lx, lz);
            if (g == CloudGenus.Cumulus) c = Math.Max(c, Squall.Cloud(lx, lz));
            return c;
        }

        /// <summary>Fraction of the direct beam reaching world point (x, z) at the surface. (sx, sy, sz) is the unit vector
        /// toward the Sun (web frame); each deck is sampled where the ray to the Sun crosses its mid height.</summary>
        public double SunTransmittanceAt(double x, double z, double sx, double sy, double sz)
        {
            double up = Math.Max(sy, 0.05);
            double kx = sx / up, kz = sz / up;
            double tr = 1.0;
            for (int i = 0; i < LayerCount; i++)
            {
                var l = Layers[i];
                if (l.Coverage <= 0.002 && !(i == 0 && Squall.Intensity > 0.001)) continue;
                double h = l.MidHeightM;
                double c = CoverageAt((CloudGenus)i, x + kx * h, z + kz * h);
                double t = l.Transmittance(c);
                if (i == 0 && Squall.Intensity > 0.001)
                {
                    double lx = x + kx * h - l.OffsetX, lz = z + kz * h - l.OffsetZ;
                    t *= 1.0 - 0.6 * Squall.Cloud(lx, lz);   // towering cumulonimbus: darker than fair-weather cumulus
                }
                tr *= t;
            }
            return Astro.Clamp(tr, 0.0, 1.0);
        }

        /// <summary>Fraction of the sky dome covered (random overlap of the decks), 0..1.</summary>
        public double SkyCover()
        {
            double clear = 1.0;
            for (int i = 0; i < LayerCount; i++) clear *= 1.0 - Astro.Clamp(Layers[i].Coverage, 0, 1);
            clear *= 1.0 - 0.6 * Squall.Intensity;
            return 1.0 - clear;
        }

        /// <summary>Cover-weighted optical opacity of the decks, 0 (all cirrus) .. 1 (thick stratus).</summary>
        public double MeanOpacity()
        {
            double w = 0, s = 0;
            for (int i = 0; i < LayerCount; i++)
            {
                var l = Layers[i];
                w += l.Coverage; s += l.Coverage * l.MaxOpacity * l.Density;
            }
            s += Squall.Intensity; w += Squall.Intensity;
            return w > 1e-6 ? Astro.Clamp(s / w, 0, 1) : 0;
        }

        // fBm units: how far outside the sim's cloud edge the HDRP map's soft fringe reaches, and how deep inside it the
        // tops reach the full deck (the 4-octave fBm has a spread of about 0.1)
        const double CuFringe = 0.08, CuCore = 0.16;

        /// <summary>
        /// Fill rows [<paramref name="row0"/>, <paramref name="row0"/>+<paramref name="rows"/>) of a <paramref name="res"/>²
        /// RGBA float buffer (row-major, 4 floats per texel) with one tile of the cumulus-frame field in HDRP's manual cloud
        /// map layout: R coverage, G rain, B cloud type (0 stratus … 0.5 cumulus … 1 cumulonimbus), A max height (0..1 of the
        /// slab). Texel (i, j) is layer-frame point ((i+0.5)/res·P, (j+0.5)/res·P) with P the cumulus tile; stratus is
        /// resampled into the same tile (its own period divides it). Call over several frames to spread the cost.
        /// </summary>
        public void FillCloudMapRows(float[] rgba, int res, int row0, int rows, double slabBottomM, double slabTopM)
        {
            var cu = Cumulus; var st = Stratus;
            double p = cu.PeriodM, span = Math.Max(slabTopM - slabBottomM, 1.0);
            double cuTop = Astro.Clamp((cu.TopM - slabBottomM) / span, 0.05, 1.0);
            double cuBase = Astro.Clamp((cu.BaseM - slabBottomM) / span, 0.0, cuTop);
            double stTop = Astro.Clamp((st.TopM - slabBottomM) / span, 0.03, 1.0);
            int end = Math.Min(res, row0 + rows);
            for (int j = row0; j < end; j++)
            {
                double lz = (j + 0.5) / res * p;
                for (int i = 0; i < res; i++)
                {
                    double lx = (i + 0.5) / res * p;
                    // the cumulus cover is a near-step (Softness 0.035), so taken as is every cloud became its footprint
                    // extruded to one flat top: HDRP's shape noise cannot carve a column of full cover. The map instead takes
                    // a wider fringe outside the sim's edge (never less cover than the sim, so shadows still match) and a
                    // top that climbs from a third of the deck at the fringe to the full deck in the core, so each cloud
                    // domes up from low ragged edges to a tall centre.
                    cu.LocalField(lx, lz, out double fn, out double ft);
                    double ccu = Astro.Smooth(ft - cu.Softness - CuFringe, ft + cu.Softness, fn) * Math.Min(1.0, 0.35 + cu.Density);
                    double core = Astro.Smooth(ft - cu.Softness, ft + cu.Softness + CuCore, fn);
                    double cuTopHere = cuBase + (cuTop - cuBase) * (0.35 + 0.65 * Math.Sqrt(core));
                    // stratus lives in its own frame: map this cumulus-frame texel into it
                    double sx = lx + cu.OffsetX - st.OffsetX, sz = lz + cu.OffsetZ - st.OffsetZ;
                    double cst = st.LocalCoverage(sx, sz) * Math.Min(1.0, 0.35 + st.Density);
                    double cb = Squall.Cloud(lx, lz);
                    Squall.Surface(lx, lz, 1.0, out _, out _, out double rain);
                    double cov = Math.Max(Math.Max(ccu, cst), cb);
                    double type = cov > 1e-4 ? (0.5 * ccu + 0.0 * cst + 1.0 * cb) / Math.Max(ccu + cst + cb, 1e-4) : 0.5;
                    double top = cov > 1e-4 ? (ccu * cuTopHere + cst * stTop + cb * 1.0) / Math.Max(ccu + cst + cb, 1e-4) : cuTop;
                    int k = 4 * (j * res + i);
                    rgba[k] = (float)cov; rgba[k + 1] = (float)rain; rgba[k + 2] = (float)type; rgba[k + 3] = (float)top;
                }
            }
        }

        /// <summary>
        /// Where HDRP's VolumetricClouds must put the cloud map so that it shows this field: HDRP samples the map at
        /// uv = (x, z)/N · tiling + offset + 0.5 (Unity world x, z; N its normalization factor for the slab), and the map holds
        /// one cumulus period P with rows along the web frame's z (Unity −z). So tiling = (N/P, −N/P) and offset =
        /// (frac(−Ox/P) − 0.5, frac(−Oz/P) − 0.5), with the drift (Ox, Oz) of the cumulus deck, which carries the others.
        /// </summary>
        public void HdrpCloudMapPlacement(double normalization, out double tilingX, out double tilingY, out double offsetX, out double offsetY)
        {
            var cu = Cumulus; double p = cu.PeriodM, t = normalization / p;
            tilingX = t; tilingY = -t;
            offsetX = Frac(-cu.OffsetX / p) - 0.5; offsetY = Frac(-cu.OffsetZ / p) - 0.5;
        }

        /// <summary>HDRP's VolumetricClouds normalization factor for a slab (HDRenderPipeline.VolumetricClouds, Earth radius).</summary>
        public static double HdrpNormalization(double bottomM, double topM)
        {
            const double re = 6378100.0;
            double mid = 0.5 * (bottomM + topM);
            return Math.Sqrt((re + mid) * (re + mid) - re * re);
        }

        static double Frac(double x) => x - Math.Floor(x);

        /// <summary>
        /// Fill rows of a <paramref name="res"/>² single-channel buffer with the sun transmittance over a square of side
        /// <paramref name="extentM"/> centred on world point (cx, cz) — the texture the custom water / boat / terrain
        /// shaders read as their cloud shadow. Texel (i, j) is world (cx + ((i+0.5)/res − 0.5)·extent, cz + …) in the web frame.
        /// </summary>
        public void FillShadowRows(float[] dst, int res, int row0, int rows, double cx, double cz, double extentM, double sx, double sy, double sz)
        {
            int end = Math.Min(res, row0 + rows);
            for (int j = row0; j < end; j++)
            {
                double z = cz + ((j + 0.5) / res - 0.5) * extentM;
                for (int i = 0; i < res; i++)
                {
                    double x = cx + ((i + 0.5) / res - 0.5) * extentM;
                    dst[j * res + i] = (float)SunTransmittanceAt(x, z, sx, sy, sz);
                }
            }
        }

        /// <summary>Fill one channel of an upper-hemisphere lat-long sky map (<paramref name="w"/>×<paramref name="h"/>, 4 floats
        /// per texel) with a high deck's cover as seen from web point (<paramref name="cx"/>, <paramref name="cz"/>): HDRP's Cloud
        /// Layer map with "Upper Hemisphere Only". Unity's lat-long (SkyUtils GetLatLongCoords): u = atan2(dir.x, dir.z)/2π + 0.5,
        /// v = 2·elevation/π, so in the web frame (z flipped) the ray heads toward (−sin 2πu, cos 2πu). The deck's drift is
        /// included (CoverageAt), so a re-bake moves the pattern with the wind. <paramref name="channel"/> is 0 for R, 1 for G …</summary>
        public void FillSkyLayerRows(float[] rgba, int w, int h, int row0, int rows, CloudGenus g, int channel, double cx = 0, double cz = 0)
        {
            var l = Layers[(int)g];
            double hgt = l.MidHeightM;
            int end = Math.Min(h, row0 + rows);
            for (int j = row0; j < end; j++)
            {
                double elev = (j + 0.5) / h * 0.5 * Math.PI;
                // distance to the deck along the ray, clamped so the horizon shows a band rather than a smear
                double reach = Math.Min(hgt / Math.Tan(Math.Max(elev, 0.04)), 60000.0);
                double fade = Math.Min(1.0, elev / 0.05);
                for (int i = 0; i < w; i++)
                {
                    int k = 4 * (j * w + i) + channel;
                    double phi = (i + 0.5) / w * 2.0 * Math.PI;
                    double x = cx - Math.Sin(phi) * reach, z = cz + Math.Cos(phi) * reach;
                    rgba[k] = (float)(l.CoverageAt(x, z) * fade);
                }
            }
        }
    }
}
