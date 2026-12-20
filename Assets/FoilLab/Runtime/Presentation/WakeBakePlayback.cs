// WakeBakePlayback.cs - plays back foam baked from an offline fluid simulation (Tools/WakeBake) along each hull's
// real track, in place of the procedural foam emitters.
//
// The bake (see Tools/WakeBake/make_wake_cache.py) describes foam as "x metres along the track, y to the side,
// z up, `age` seconds after the stern passed that x", sorted into age bins (one per simulated frame) and 12.5 cm
// cells along the track; the recorded stretch repeats every Nx cells. Here each wet hull lays one cell per
// 12.5 cm it travels (position, heading, time). Every frame, each cell picks the age bin for the time since the
// stern passed it, and the compute kernel CSBake (WakeFoamParticles.compute) places that bin's points on the
// cell and on the sea surface. Cells ahead of the stern (negative age: the hull is still alongside) lie along
// the current heading and carry the bow-wave and hull-side foam. Laid cells stay where the water is, so the
// trail follows turns. Past the baked age the last bin is held and the grains shrink away.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    public sealed class WakeBakePlayback : IDisposable
    {
        /// <summary>Off: WakeParticleView runs its procedural emitters as before.</summary>
        public static bool Enabled = true;
        /// <summary>Grain radius range, m (seed-spread), and how long past the baked age the trail takes to shrink away.</summary>
        public static Vector2 Radius = new Vector2(0.006f, 0.011f);
        public static float FadeSeconds = 3.5f;
        /// <summary>Share of the bake's own foam relief (z above its still water) kept on the drawn sea; format 2 only.</summary>
        public static float Relief = 1f;
        /// <summary>Ageing applied on top of the bake: the trail's width grows by this share per second, wanders sideways
        /// by up to this many metres per second, and thins to this share of its grains by the end.</summary>
        /// <summary>Turbulent mixing: whole 3 cm patches drift sideways at random, spread (m) = this * sqrt(age s).
        /// About sqrt(2Kt) for an eddy diffusivity K of ~0.05 m^2/s behind a small fast hull.</summary>
        public static float DiffusePerRootSecond = 0.12f;   // edge fraying only; the width comes from the coherent patch displacement in CSBake
        /// <summary>Voronoi break-up of the aged trail: cell size (m) of the young pattern and of the large one that
        /// takes over with age and toward the edges. Fresh foam behind the transom has no gaps.</summary>
        /// (Border lace: four geometric lattices from CellSmall to CellBig; strands are the cell borders, interiors bare water.)
        public static float CellSmall = 0.22f, CellBig = 1.25f;
        public static float WidenPerSecond = 0.80f /* now the TOTAL extra lateral stretch by ~3 s (1 -> 1.8), not per second */, MeanderPerSecond = 0.035f, EndShare = 0.22f;
        public float TrailSeconds => _sets.Count > 0 ? _sets[0].MaxAge + FadeSeconds : 1f;
        /// <summary>Only hulls this slender use the Hobie bake; a beamier boat keeps the procedural foam.</summary>
        public const double MaxHalfBeam = 0.32;
        const int MaxCells = 2048;
        // Tools/WakeBake's three Hobie speed sets share this model length.
        const float BakedHullLength = 5.04f;

        sealed class Set
        {
            public float Speed, CellLen, DtAge, TauMin, YHalf, ZMin, ZRange;
            public int Nx, NAge, Count, Base;
            public uint[] Table;
            public float MaxAge => TauMin + NAge * DtAge;
        }

        struct Cell
        {
            public Vector2 Origin, Fwd;
            public double T0, T1;
            public int G, Set;
            public float Strength;
        }

        sealed class Track
        {
            public readonly List<Cell> Cells = new List<Cell>(512);
            public Vector2 LastPos;
            public double LastT;
            public bool Laying;
            public int NextG;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct GpuCell
        {
            public Vector2 Origin, Fwd;
            public uint Start, Count, Cum, Seed;
            public float Age, Scale, Mirror, Pad;
        }

        readonly List<Set> _sets = new List<Set>();
        readonly Track[] _tracks = new Track[FoilSim.MaxHullEmitters];
        readonly GpuCell[] _gpu = new GpuCell[MaxCells];
        ComputeBuffer _points, _cells;
        public bool Ready => _points != null && _sets.Count > 0;
        public ComputeBuffer Points => _points;
        public ComputeBuffer Cells => _cells;
        public int CellCount { get; private set; }
        /// <summary>Cache format of the loaded sets: 1 (bit 15 of the tag = spray) or 2 (bits 15..14 kind: foam/bubble/spray).</summary>
        public int Format { get; private set; } = 1;
        /// <summary>(cellLen, yHalf, zMin, zRange) of the bake's quantisation; identical for every set by construction.</summary>
        public Vector4 Quant { get; private set; }

        public WakeBakePlayback(string folder, string prefix)
        {
            for (int i = 0; i < _tracks.Length; i++) _tracks[i] = new Track();
            try
            {
                if (!Directory.Exists(folder)) return;
                var files = Directory.GetFiles(folder, prefix + "*.bytes");
                Array.Sort(files, StringComparer.Ordinal);
                var all = new List<uint[]>();
                int total = 0;
                foreach (var f in files)
                {
                    var b = File.ReadAllBytes(f);
                    if (b.Length < 48 || b[0] != 'F' || b[1] != 'L' || b[2] != 'W' || b[3] != 'K') continue;
                    int ver = (int)BitConverter.ToUInt32(b, 4);
                    if (ver != 1 && ver != 2) continue;
                    if (_sets.Count > 0 && ver != Format)
                    {
                        Debug.LogWarning($"[FoilLab] Wake bake: skipping {Path.GetFileName(f)} (format {ver}, loaded sets are format {Format})");
                        continue;
                    }
                    var s = new Set
                    {
                        Speed = BitConverter.ToSingle(b, 8), CellLen = BitConverter.ToSingle(b, 12), DtAge = BitConverter.ToSingle(b, 16),
                        TauMin = BitConverter.ToSingle(b, 20), YHalf = BitConverter.ToSingle(b, 24), ZMin = BitConverter.ToSingle(b, 28),
                        ZRange = BitConverter.ToSingle(b, 32), Nx = (int)BitConverter.ToUInt32(b, 36), NAge = (int)BitConverter.ToUInt32(b, 40),
                        Count = (int)BitConverter.ToUInt32(b, 44), Base = total,
                    };
                    int tableLen = s.Nx * s.NAge + 1;
                    if (b.Length < 48 + tableLen * 4 + s.Count * 8 || s.Count <= 0) continue;
                    if (_sets.Count > 0 && Mathf.Abs(s.CellLen - _sets[0].CellLen) > 1e-5f) continue;   // one cell length for all sets
                    s.Table = new uint[tableLen];
                    Buffer.BlockCopy(b, 48, s.Table, 0, tableLen * 4);
                    var pts = new uint[s.Count * 2];   // two uints per point: (x | y << 16, z | tag << 16)
                    Buffer.BlockCopy(b, 48 + tableLen * 4, pts, 0, s.Count * 8);
                    all.Add(pts);
                    if (_sets.Count == 0) Format = ver;
                    total += s.Count;
                    _sets.Add(s);
                }
                if (_sets.Count == 0) return;
                _points = new ComputeBuffer(total * 2, 4, ComputeBufferType.Structured);
                int at = 0;
                foreach (var pts in all) { _points.SetData(pts, 0, at, pts.Length); at += pts.Length; }
                _cells = new ComputeBuffer(MaxCells, Marshal.SizeOf<GpuCell>(), ComputeBufferType.Structured);
                var q = _sets[0];
                Quant = new Vector4(q.CellLen, q.YHalf, q.ZMin, q.ZRange);
                Debug.Log($"[FoilLab] Wake bake: {_sets.Count} speed set(s), {total} points");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[FoilLab] Wake bake not loaded: " + e.Message);
                Dispose();
            }
        }

        public void Clear()
        {
            foreach (var t in _tracks) { t.Cells.Clear(); t.Laying = false; t.NextG = 0; }
            CellCount = 0;
        }

        /// <summary>True when every wet hull is slender enough for the Hobie bake.</summary>
        public bool Applies(WaterUniformDriver d)
        {
            if (!Ready || !Enabled) return false;
            bool any = false;
            for (int h = 0; h < d.HullFxCount && h < _tracks.Length; h++)
            {
                if (d.Hulls[h].HalfBeam > MaxHalfBeam) return false;
                any = true;
            }
            return any;
        }

        int SetFor(double speed)
        {
            int best = 0;
            for (int i = 1; i < _sets.Count; i++)
                if (Math.Abs(_sets[i].Speed - speed) < Math.Abs(_sets[best].Speed - speed)) best = i;
            return best;
        }

        static float Smooth(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3 - 2 * x); }

        /// <summary>Advance the tracks and upload this frame's cells. Returns the number of points to dispatch
        /// CSBake over (0: nothing to draw). drift is the water's own motion, Unity xz, m/s.</summary>
        public int Build(WaterUniformDriver d, float dt, Vector2 drift, int maxPoints)
        {
            double now = d.Time;
            float cellLen = _sets[0].CellLen;
            int n = 0;
            uint cum = 0;
            int active = 0;
            for (int h = 0; h < _tracks.Length; h++)
                if (_tracks[h].Cells.Count > 0 || (h < d.HullFxCount && d.Hulls[h].Wet)) active++;
            int perHull = maxPoints / Mathf.Max(1, active);
            for (int h = 0; h < _tracks.Length; h++)
            {
                var tr = _tracks[h];
                int budget = (int)cum + perHull;   // each hull gets an equal share; over budget, its oldest cells go first
                bool wet = h < d.HullFxCount && d.Hulls[h].Wet && d.Hulls[h].Speed > 0.6;
                Vector2 stern = default, fwd = default;
                float speed = 0, strength = 0;
                if (wet)
                {
                    var hull = d.Hulls[h];
                    var sp = SimToUnity.Point(hull.Stern);
                    var fd = SimToUnity.Direction(hull.Fwd);
                    stern = new Vector2(sp.x, sp.z);
                    fwd = new Vector2(fd.x, fd.z);
                    fwd = fwd.sqrMagnitude > 1e-8f ? fwd.normalized : new Vector2(1, 0);
                    speed = (float)hull.Speed;
                    // grain size follows speed too: the 5 kt bake is as dense as the budget allows, but a slow hull's foam should read thin
                    strength = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01((float)hull.Strength)) * Smooth(1.0f, 2.2f, speed) * Mathf.Lerp(0.5f, 1f, Smooth(2.2f, 4.5f, speed));
                    if (!tr.Laying || (stern - tr.LastPos).sqrMagnitude > 25f)
                    { tr.LastPos = stern; tr.LastT = now; tr.Laying = true; }
                    var delta = stern - tr.LastPos;
                    float dist = delta.magnitude;
                    int set = SetFor(speed);
                    while (dist >= cellLen)
                    {
                        var dir = delta / dist;
                        double t1 = tr.LastT + (now - tr.LastT) * (cellLen / dist);
                        tr.Cells.Add(new Cell { Origin = tr.LastPos, Fwd = dir, T0 = tr.LastT, T1 = t1, G = tr.NextG++, Set = set, Strength = strength });
                        tr.LastPos += dir * cellLen;
                        tr.LastT = t1;
                        delta = stern - tr.LastPos;
                        dist = delta.magnitude;
                    }
                }
                else tr.Laying = false;

                // cells ahead of the stern, along the current heading: the water the hull is still passing through
                if (wet)
                {
                    var s = _sets[SetFor(speed)];
                    var hull = d.Hulls[h];
                    float wetLength = (float)WhiteWater.WetLength(hull);
                    float acc = Vector2.Dot(stern - tr.LastPos, fwd);
                    for (int i = 0; i < 96; i++)
                    {
                        // Ahead of the stern this is a spatial slice. Using the
                        // live speed here would move the 6.5 m/s bake's bow over
                        // a metre ahead of the real bow when sailing at 16 knots.
                        float ahead = (i + 0.5f) * cellLen - acc;
                        if (ahead >= wetLength) break;
                        float age = -ahead * BakedHullLength / (Mathf.Max(wetLength, cellLen) * s.Speed);
                        if (age < s.TauMin) break;
                        float stem = Smooth(0, 0.30f, wetLength - ahead);
                        float entry = Smooth(0.45f, 0.92f, ahead / Mathf.Max(cellLen, wetLength));
                        float load = Mathf.Lerp(1f, (float)hull.Pierce, entry);
                        Emit(ref n, ref cum, budget, s, tr.LastPos + fwd * (i * cellLen), fwd, tr.NextG + i, h,
                            age, strength * load * stem);
                    }
                }

                // laid cells, newest first: drift with the water, age, drop the dead ones from the old end
                int dead = 0;
                for (int i = 0; i < tr.Cells.Count; i++)
                {
                    var c0 = tr.Cells[i];
                    float a0 = (float)(now - 0.5 * (c0.T0 + c0.T1));
                    if (a0 > _sets[c0.Set].MaxAge + FadeSeconds || a0 < -1f) dead++; else break;
                }
                if (dead > 0) tr.Cells.RemoveRange(0, dead);
                for (int i = tr.Cells.Count - 1; i >= 0; i--)
                {
                    var c = tr.Cells[i];
                    var s = _sets[c.Set];
                    float age = (float)(now - 0.5 * (c.T0 + c.T1));
                    c.Origin += drift * dt;
                    tr.Cells[i] = c;
                    float scale = c.Strength * (1f - Smooth(s.MaxAge, s.MaxAge + FadeSeconds, age));
                    Emit(ref n, ref cum, budget, s, c.Origin, c.Fwd, c.G, h, age, scale);
                }

            }
            CellCount = n;
            if (n > 0) _cells.SetData(_gpu, 0, 0, n);
            return n > 0 ? (int)cum : 0;
        }

        void Emit(ref int n, ref uint cum, int maxPoints, Set s, Vector2 origin, Vector2 fwd, int g, int hull, float age, float scale)
        {
            if (n >= MaxCells || scale < 0.05f) return;
            int k = Mathf.Clamp(Mathf.FloorToInt((age - s.TauMin) / s.DtAge), 0, s.NAge - 1);
            int j = ((g + hull * 17) % s.Nx + s.Nx) % s.Nx;   // the second hull reads the slab from a different phase
            int idx = k * s.Nx + j;
            uint start = s.Table[idx], count = s.Table[idx + 1] - start;
            if (count == 0 || cum + count > (uint)maxPoints) return;
            _gpu[n++] = new GpuCell
            {
                Origin = origin, Fwd = fwd, Start = (uint)s.Base + start, Count = count, Cum = cum, Seed = (uint)(g * 7919 + hull * 104729),
                // the hull is symmetric, so every other repeat of the slab is mirrored: the same meander does not come round every 5 m
                Age = age, Scale = scale, Mirror = (((g + hull * 17) / s.Nx + hull) & 1) == 0 ? 1f : -1f,
            };
            cum += count;
        }

        public void Dispose()
        {
            _points?.Release(); _points = null;
            _cells?.Release(); _cells = null;
        }
    }
}
