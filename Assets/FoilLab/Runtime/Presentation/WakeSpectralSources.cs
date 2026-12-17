// WakeSpectralSources.cs: what the spectral wake solver is fed each frame (Docs/WAKE_OVERHAUL_PLAN.md 3.2, 3.3, 6.B).
//   * the pressure footprint: hull segments (WakeSpectralReference.BuildHullSegments) and one Gaussian point per piercing strut;
//   * the white-water deposit blobs (FoilLabWakeSpectral.compute _Blobs, 3 float4 each): one per piercing rudder or board blade,
//     one transom blob per wet hull.
// Frame: web frame metres (x, z), the frame of WaterUniformDriver.RenderHullSections. Window texel (i, j) has its centre at
// ((ox + i + 0.5) dx, (oz + j + 0.5) dx), so a point at metres x is at texel coordinate x / dx - ox (the reference's convention).
// "Mid-frame place": section and blade positions are end-of-frame (where the boat is drawn); blobs are centred half a frame's
// move behind that, like the footprint that forces the waves.
// Two layers: WakeSpectralSourcesCore (plain C#, FoilLab.Sim types only, no Unity: testable offline) and WakeSpectralSources
// (reads the driver and FoilSim; compiled only inside Unity).
using System;
using FoilLab.Sim;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace FoilLab
{
    /// <summary>A rudder or board blade crossing the surface: web-frame position, its velocity through the water (m/s,
    /// horizontal), chord and the vertical depth of its deepest immersed end (m).</summary>
    public struct WakeBlade
    {
        public double X, Z, VelX, VelZ, Chord, Depth;
    }

    /// <summary>One white-water deposit blob in window texels, as the compute reads it: centre, unit direction of travel, quartic
    /// half-length and half-width (texels), and what the centre gains this frame (foam, bubbles, agitation: the Foam kernel's
    /// units, already multiplied by the look constants).</summary>
    public struct WakeBlob
    {
        public float Cx, Cz, DirX, DirZ, HalfLength, HalfWidth, Foam, Bubbles, Agitation;
    }

    public static class WakeSpectralSourcesCore
    {
        public const int HullStations = 33;           // FoilSim.SectionCount
        public const double MinSpeed = 0.3;           // m/s: a slower hull or blade lays no white water
        public const double ThicknessShare = 0.12;    // strut thickness / chord (FoilSegment has no thickness)
        public const double MinSprayHalfWidth = 0.06; // m
        public const double TransomDraftBeams = 1.4;  // transom draft = Area / (1.4 HalfBeam)
        public const double MinBlobTexels = 1.5;
        public const double DraftSmoothTime = 1.5;    // s, longer than one wave encounter

        /// <summary>Hull footprints (every hull's stations in <paramref name="sections"/>, HullStations each) then one point per
        /// blade. Writes up to the spans' capacity (3 x 34 segments and 16 points hold the driver's maximum).</summary>
        public static void BuildFootprint(ReadOnlySpan<HullSection> sections, int hullCount, ReadOnlySpan<WakeBlade> blades, double dx, long ox, long oz,
            Span<WakeFootprintSegment> segs, Span<WakeFootprintPoint> pts, out int segments, out int points)
        {
            segments = 0; points = 0;
            for (int h = 0; h < hullCount && (h + 1) * HullStations <= sections.Length; h++)
                segments += WakeSpectralReference.BuildHullSegments(sections.Slice(h * HullStations, HullStations), dx, ox, oz, segs.Slice(segments));
            for (int i = 0; i < blades.Length && points < pts.Length; i++)
            {
                var b = blades[i];
                double u = Math.Sqrt(b.VelX * b.VelX + b.VelZ * b.VelZ);
                double volume = WakeSpectralReference.AppendageVolume(b.Chord, ThicknessShare * b.Chord, b.Depth, u);
                if (!(volume > 0)) continue;
                pts[points++] = WakeSpectralReference.Point(b.X, b.Z, volume, dx, ox, oz);
            }
        }

        /// <summary>Deposit blobs for one frame. Units: BlobCentreEnergy is J/m^2 (power W x dt s over the blob's area
        /// (16/15)^2 x halfLength[m] x halfWidth[m]); foam = FoamPerJoule x that, bubbles BubblesPerJoule x that, agitation
        /// AgitationPerJoule x that. Blade blobs: half-length max(U dt, 1.5 dx), half-width max(SprayHalfWidth, 0.06 m, 1.5 dx).
        /// Transom blobs (one per wet hull, from its aftmost wet station along fwd): half-width max(HalfBeam, 1.5 dx), draft
        /// Area / (1.4 HalfBeam), foam scaled by TransomDry (bubbles and agitation not). fwdX/fwdZ: the boat's horizontal
        /// forward unit vector (the driver's BoatFwdX/Z), to tell stern from bow and to turn Surge/Sway into a velocity.
        /// Then, per wet hull, a friction-wake blob at the same place: power HullFrictionPower (ITTC-57 over the wet stations'
        /// girth x spacing), half-width max(widest HalfBeam, 1.5 dx), no foam, bubbles and agitation times HullWakeShare.</summary>
        public static void BuildBlobs(ReadOnlySpan<HullSection> sections, int hullCount, ReadOnlySpan<WakeBlade> blades, double fwdX, double fwdZ,
            double dt, double dx, long ox, long oz, Span<WakeBlob> blobs, out int count, double[] draftLP = null)
        {
            count = 0;
            if (!(dt > 0)) return;
            double minHalf = MinBlobTexels * dx;
            for (int i = 0; i < blades.Length && count < blobs.Length; i++)
            {
                var b = blades[i];
                double u = Math.Sqrt(b.VelX * b.VelX + b.VelZ * b.VelZ);
                if (u < MinSpeed || !(b.Chord > 0)) continue;
                double power = WakeWhiteWater.BladePower(u, ThicknessShare * b.Chord, b.Depth);
                if (!(power > 0)) continue;
                double halfLength = Math.Max(u * dt, minHalf);
                double halfWidth = Math.Max(WakeWhiteWater.SprayHalfWidth(u), Math.Max(MinSprayHalfWidth, minHalf));
                blobs[count++] = Make(b.X - 0.5 * b.VelX * dt, b.Z - 0.5 * b.VelZ * dt, b.VelX / u, b.VelZ / u, power, 1.0, dt, halfLength, halfWidth, dx, ox, oz);
            }
            double rightX = -fwdZ, rightZ = fwdX;
            for (int h = 0; h < hullCount && (h + 1) * HullStations <= sections.Length && count < blobs.Length; h++)
            {
                var hull = sections.Slice(h * HullStations, HullStations);
                int stern = -1; double best = double.MaxValue;
                for (int k = 0; k < hull.Length; k++)
                {
                    if (!(hull[k].Area > 1e-7) || !(hull[k].HalfBeam > 0)) continue;
                    double along = hull[k].X * fwdX + hull[k].Z * fwdZ;
                    if (along < best) { best = along; stern = k; }
                }
                if (stern < 0) { if (draftLP != null && h < draftLP.Length) draftLP[h] = 0; continue; }   // a flown hull lays no transom blob
                var s = hull[stern];
                double vx = fwdX * s.Surge + rightX * s.Sway, vz = fwdZ * s.Surge + rightZ * s.Sway;
                double u = Math.Sqrt(vx * vx + vz * vz);
                if (u < MinSpeed) continue;
                double draft = s.Area / (TransomDraftBeams * s.HalfBeam);
                if (draftLP != null && h < draftLP.Length)
                {
                    double raw = draft;
                    if (draftLP[h] <= 0) draftLP[h] = raw; else draftLP[h] += (1 - Math.Exp(-dt / DraftSmoothTime)) * (raw - draftLP[h]);
                    draft = draftLP[h];
                }
                double power = WakeWhiteWater.TransomPower(u, s.HalfBeam, draft);
                if (!(power > 0)) continue;
                double dry = WakeWhiteWater.TransomDry(u, draft);
                double halfLength = Math.Max(u * dt, minHalf);
                double halfWidth = Math.Max(s.HalfBeam, minHalf);
                blobs[count++] = Make(s.X - 0.5 * vx * dt, s.Z - 0.5 * vz * dt, vx / u, vz / u, power, dry, dt, halfLength, halfWidth, dx, ox, oz);
                // the hull's skin-friction wake: a turbulent lane a beam wide behind the stern; stirs (bubbles, agitation), never whitens
                double wetArea = 0, maxHalf = 0, fore = best;
                for (int k = 0; k < hull.Length; k++)
                {
                    var st = hull[k];
                    if (!(st.Area > 1e-7) || !(st.HalfBeam > 0)) continue;
                    double t = st.Area / (TransomDraftBeams * st.HalfBeam);
                    wetArea += Math.PI * Math.Sqrt(0.5 * (st.HalfBeam * st.HalfBeam + t * t)) * st.Spacing;   // wetted half-ellipse girth x station spacing
                    maxHalf = Math.Max(maxHalf, st.HalfBeam);
                    fore = Math.Max(fore, st.X * fwdX + st.Z * fwdZ);
                }
                double friction = WakeWhiteWater.HullFrictionPower(u, Math.Max(fore - best, s.Spacing), wetArea);
                if (friction > 0 && count < blobs.Length)
                    blobs[count++] = Make(s.X - 0.5 * vx * dt, s.Z - 0.5 * vz * dt, vx / u, vz / u, friction, 0.0, dt, halfLength,
                        Math.Max(maxHalf, minHalf), dx, ox, oz, WakeWhiteWater.HullWakeShare);
            }
        }

        static WakeBlob Make(double x, double z, double dirX, double dirZ, double power, double foamShare, double dt,
            double halfLength, double halfWidth, double dx, long ox, long oz, double stirShare = 1.0)
        {
            double centre = WakeWhiteWater.BlobCentreEnergy(power, dt, halfLength, halfWidth);   // J/m^2
            return new WakeBlob
            {
                Cx = (float)(x / dx - ox), Cz = (float)(z / dx - oz), DirX = (float)dirX, DirZ = (float)dirZ,
                HalfLength = (float)(halfLength / dx), HalfWidth = (float)(halfWidth / dx),
                Foam = (float)(WakeWhiteWater.FoamPerJoule * centre * foamShare),
                Bubbles = (float)(WakeWhiteWater.BubblesPerJoule * centre * stirShare),
                Agitation = (float)(WakeWhiteWater.AgitationPerJoule * centre * stirShare),
            };
        }
    }

#if UNITY_5_3_OR_NEWER
    /// <summary>Reads the driver and the sim, hands the plain arrays to <see cref="WakeSpectralSourcesCore"/>. Call after
    /// WaterUniformDriver.Update for the frame (it reads RenderHullSections, HullFxCount, SeaTime, BoatFwdX/Z).</summary>
    public static class WakeSpectralSources
    {
        public const int MaxSegments = FoilSim.MaxHullEmitters * (FoilSim.SectionCount + 1);   // 3 x 34
        public const int MaxPoints = 16, MaxBlobs = 16;

        static readonly WakeBlade[] _blades = new WakeBlade[MaxPoints];
        static readonly WakeBlob[] _blobScratch = new WakeBlob[MaxBlobs];
        static readonly double[] _draftLP = new double[4];   // low-passed transom draft per hull (stops foam switching on/off each wave)

        /// <summary>Footprint (hull segments, strut points) for the window whose corner is texel (ox, oz). The blade positions
        /// use the pose RenderWaterPose.FromOutput(sim.Out); pass a pose to match a Unity-interpolated hull transform.</summary>
        public static void BuildFootprint(WaterUniformDriver d, FoilSim sim, double dx, long ox, long oz,
            Span<WakeFootprintSegment> segs, Span<WakeFootprintPoint> pts, out int segments, out int points)
            => BuildFootprint(d, sim, RenderWaterPose.FromOutput(sim.Out), dx, ox, oz, segs, pts, out segments, out points);

        public static void BuildFootprint(WaterUniformDriver d, FoilSim sim, in RenderWaterPose pose, double dx, long ox, long oz,
            Span<WakeFootprintSegment> segs, Span<WakeFootprintPoint> pts, out int segments, out int points)
        {
            int blades = FindBlades(d, sim, pose);
            WakeSpectralSourcesCore.BuildFootprint(d.RenderHullSections, d.HullFxCount, new ReadOnlySpan<WakeBlade>(_blades, 0, blades), dx, ox, oz,
                segs, pts, out segments, out points);
        }

        /// <summary>Blobs in the compute's layout: blobs[3 k .. 3 k + 2] = (cx, cz, dirX, dirZ), (halfLength, halfWidth, foam,
        /// bubbles), (agitation, 0, 0, 0). <paramref name="blobs"/> needs 3 x 16 = 48 entries; <paramref name="count"/> is the
        /// number of blobs written (the compute's _BlobCount).</summary>
        public static void BuildBlobs(WaterUniformDriver d, FoilSim sim, double dt, double dx, long ox, long oz, Span<Vector4> blobs, out int count)
            => BuildBlobs(d, sim, RenderWaterPose.FromOutput(sim.Out), dt, dx, ox, oz, blobs, out count);

        public static void BuildBlobs(WaterUniformDriver d, FoilSim sim, in RenderWaterPose pose, double dt, double dx, long ox, long oz, Span<Vector4> blobs, out int count)
        {
            int blades = FindBlades(d, sim, pose);
            int cap = Math.Min(MaxBlobs, blobs.Length / 3);
            WakeSpectralSourcesCore.BuildBlobs(d.RenderHullSections, d.HullFxCount, new ReadOnlySpan<WakeBlade>(_blades, 0, blades), d.BoatFwdX, d.BoatFwdZ,
                dt, dx, ox, oz, new Span<WakeBlob>(_blobScratch, 0, cap), out count, _draftLP);
            for (int k = 0; k < count; k++)
            {
                var b = _blobScratch[k];
                blobs[k * 3] = new Vector4(b.Cx, b.Cz, b.DirX, b.DirZ);
                blobs[k * 3 + 1] = new Vector4(b.HalfLength, b.HalfWidth, b.Foam, b.Bubbles);
                blobs[k * 3 + 2] = new Vector4(b.Agitation, 0, 0, 0);
            }
        }

        // The same crossings WaterUniformDriver.BuildPiercings finds (struts, not elevators; a rudder blade drowned to its head
        // counts), with the velocity of the point through the water as the driver computes it (RelativeVelocity).
        static int FindBlades(WaterUniformDriver d, FoilSim sim, in RenderWaterPose pose)
        {
            var waves = sim.Waves;
            var o = sim.Out;
            var fwd = new V3(d.BoatFwdX, 0, d.BoatFwdZ);
            var right = new V3(-d.BoatFwdZ, 0, d.BoatFwdX);
            var cg = pose.Point(sim.St.CgB);
            var vel = fwd * o.U + right * o.W + new V3(0, sim.St.Vy, 0);
            var omega = fwd * sim.St.P + right * sim.St.Q + new V3(0, o.YawRate, 0);
            double time = d.SeaTime;
            int n = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                var list = pass == 0 ? sim.MainSegments : sim.RudderSegments;
                for (int i = 0; i < list.Count && n < _blades.Length; i++)
                {
                    var seg = list[i];
                    if (seg.Kind != FoilKind.Strut || seg.Elevator) continue;
                    var a = pose.Point(seg.A); var b = pose.Point(seg.B);
                    double d0 = Depth(waves, time, a), d1 = Depth(waves, time, b);
                    bool drowned = seg.Rudder && d0 > 0 && d1 > 0;
                    if ((d0 > 0) == (d1 > 0) && !drowned) continue;
                    V3 point;
                    if (drowned) point = d0 < d1 ? a : b;
                    else
                    {
                        double lo = 0, hi = 1, f = 0, e0 = d0, e1 = d1;
                        for (int k = 0; k < 12; k++)
                        {
                            f = RenderHullContact.RootStep(lo, hi, e0, e1);
                            double dd = Depth(waves, time, a + (b - a) * f);
                            if (Math.Abs(dd) < 0.001) break;
                            if ((dd > 0) == (e0 > 0)) { lo = f; e0 = dd; } else { hi = f; e1 = dd; }
                        }
                        point = a + (b - a) * f;
                    }
                    var v = vel + V3.Cross(omega, point - cg);
                    if (waves != null)
                    {
                        waves.VelocityAt(point.x, point.y, point.z, time, false, out double wx, out double wy, out double wz);
                        v = v - new V3(wx, wy, wz);
                    }
                    _blades[n++] = new WakeBlade { X = point.x, Z = point.z, VelX = v.x, VelZ = v.z, Chord = seg.Chord, Depth = Math.Max(Math.Max(d0, d1), 0) };
                }
            }
            return n;
        }

        static double Depth(IWaveField waves, double time, V3 p) => (waves?.HeightAt(p.x, p.z, time, false) ?? 0) - p.y;
    }
#endif
}
