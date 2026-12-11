// DeckLayout.cs — where a person can stand on a walkable boat, in the boat's own frame (sim frame: +x bow, +y up, +z starboard,
// origin on the keel line midships). Walk regions are convex plan polygons with a floor height (flat or a fore-aft ramp); the last
// region that contains a point sets its floor, so a cockpit listed after the deck sinks below it. Blockers are boxes in plan that
// raise the floor to their top (a coachroof you can jump onto, a mast you can't). An optional heightmap, measured from the boat's
// own model in Unity, replaces the region floors where it has data. Stations are the hardware you press E on.
// Pure C#, no UnityEngine; every query is allocation-free.
using System;
using System.Collections.Generic;

namespace FoilLab.Sim
{
    public enum DeckStationKind { Helm, Autopilot, JibFurl, MainSheet, JibSheet, FoilCant, RideHeight }

    public sealed class DeckRegion
    {
        public string Name;
        public double[] X, Z;                      // convex polygon in plan, either winding
        public double FloorY, SlopeX, RefX;        // floor = FloorY + SlopeX · (x − RefX)

        public DeckRegion(string name, double floorY, params double[] xz)
        {
            Name = name; FloorY = floorY;
            int n = xz.Length / 2; X = new double[n]; Z = new double[n];
            for (int i = 0; i < n; i++) { X[i] = xz[2 * i]; Z[i] = xz[2 * i + 1]; }
        }

        public double Floor(double x) => FloorY + SlopeX * (x - RefX);

        /// <summary>Signed distance inside the polygon (≥ 0 inside, the distance to the nearest edge; negative outside).</summary>
        public double Depth(double x, double z)
        {
            int n = X.Length; double area = 0;
            for (int i = 0, j = n - 1; i < n; j = i++) area += (X[j] - X[i]) * (Z[j] + Z[i]);
            double sg = area >= 0 ? -1 : 1, d = double.PositiveInfinity;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double ex = X[i] - X[j], ez = Z[i] - Z[j], len = Math.Sqrt(ex * ex + ez * ez);
                if (len < 1e-9) continue;
                // left-hand normal, flipped by the winding, points inward
                double e = sg * ((x - X[j]) * ez - (z - Z[j]) * ex) / len;
                if (e < d) d = e;
            }
            return d;
        }
    }

    public sealed class DeckBlocker
    {
        public string Name;
        public double X0, X1, Z0, Z1, TopY;
        public DeckBlocker(string name, double x0, double x1, double z0, double z1, double topY)
        { Name = name; X0 = Math.Min(x0, x1); X1 = Math.Max(x0, x1); Z0 = Math.Min(z0, z1); Z1 = Math.Max(z0, z1); TopY = topY; }
        public bool Contains(double x, double z, double pad) => x > X0 - pad && x < X1 + pad && z > Z0 - pad && z < Z1 + pad;
    }

    public sealed class DeckStation
    {
        public DeckStationKind Kind;
        public string Label;                       // "Helm", "Jib furler", "Port foil"...
        public double X, Z, Height = 0.9, Radius = 0.35;
        public int Side;                           // −1 port, +1 starboard, 0 centreline
        public double Y;                           // resolved: floor under (X, Z) + Height
        public double SeatX, SeatZ, SeatEyeY;      // Helm: where the eye sits when seated
        public double StandX, StandZ;              // where you stand up to (Helm), else unused
    }

    public sealed class DeckHeightmap
    {
        public double X0, Z0, Cell; public int Nx, Nz;
        public float[] H;                          // row-major (x fastest); NaN = no deck measured there
        public DeckHeightmap(double x0, double z0, double cell, int nx, int nz)
        {
            X0 = x0; Z0 = z0; Cell = cell; Nx = nx; Nz = nz; H = new float[nx * nz];
            for (int i = 0; i < H.Length; i++) H[i] = float.NaN;
        }
        public bool Sample(double x, double z, out double y)
        {
            int i = (int)Math.Round((x - X0) / Cell), k = (int)Math.Round((z - Z0) / Cell);
            y = 0;
            if (i < 0 || k < 0 || i >= Nx || k >= Nz) return false;
            float h = H[k * Nx + i];
            if (float.IsNaN(h)) return false;
            y = h; return true;
        }
    }

    public sealed class DeckLayout
    {
        public string ClassId;
        public readonly List<DeckRegion> Regions = new List<DeckRegion>();
        public readonly List<DeckBlocker> Blockers = new List<DeckBlocker>();
        public readonly List<DeckStation> Stations = new List<DeckStation>();
        public double SpawnX, SpawnZ;
        public double RailInset = 0.25;            // the rails: how far inside a region's edge the walker's centre stays
        public double StepUp = 0.38;               // highest edge you walk up without jumping
        public double MaxHeightmapRise = 0.9;      // a heightmap cell this far over the region floor is clutter (boom, winch), ignored
        public DeckHeightmap Heightmap;

        /// <summary>True when (x, z) is on the deck, at least RailInset inside some region.</summary>
        public bool Inside(double x, double z)
        {
            for (int i = 0; i < Regions.Count; i++) if (Regions[i].Depth(x, z) >= RailInset) return true;
            return false;
        }

        /// <summary>Floor height under (x, z) (rails not applied). False off the deck.</summary>
        public bool FloorAt(double x, double z, out double y)
        {
            y = double.NegativeInfinity; bool any = false;
            for (int i = 0; i < Regions.Count; i++)
                if (Regions[i].Depth(x, z) >= 0) { y = Regions[i].Floor(x); any = true; }
            if (!any) return false;
            if (Heightmap != null && Heightmap.Sample(x, z, out double hy) && hy < y + MaxHeightmapRise && hy > y - 1.5) y = hy;
            for (int i = 0; i < Blockers.Count; i++)
                if (Blockers[i].Contains(x, z, 0) && Blockers[i].TopY > y) y = Blockers[i].TopY;
            return true;
        }

        /// <summary>Highest floor under a walker of radius r centred on (x, z): the centre and four rim points.</summary>
        public bool FloorUnder(double x, double z, double r, out double y)
        {
            if (!FloorAt(x, z, out y)) return false;
            if (r <= 0) return true;
            for (int k = 0; k < 4; k++)
            {
                double px = x + (k == 0 ? r : k == 1 ? -r : 0), pz = z + (k == 2 ? r : k == 3 ? -r : 0);
                for (int i = 0; i < Blockers.Count; i++)
                    if (Blockers[i].Contains(px, pz, 0) && Blockers[i].TopY > y) y = Blockers[i].TopY;
            }
            return true;
        }

        /// <summary>Put every station at its floor + Height (after the regions or the heightmap change).</summary>
        public void ResolveStations()
        {
            for (int i = 0; i < Stations.Count; i++)
            {
                var s = Stations[i];
                s.Y = (FloorAt(s.X, s.Z, out double f) ? f : 0) + s.Height;
            }
        }

        public int IndexOf(DeckStationKind kind)
        {
            for (int i = 0; i < Stations.Count; i++) if (Stations[i].Kind == kind) return i;
            return -1;
        }
    }
}
