// CdaForest.cs — the "smart" part of the Coeur d'Alene pine placement: site analysis (slope, aspect, ridge / draw, distance to shore, stand
// openings, age cohorts), variable-radius blue-noise spacing and the species / size pick. Pure functions of a height callback, a seed and a
// position, so a given map always plants the same forest and the rules can be unit-tested without assets. CdaProps.Conifers feeds it the
// candidate points and draws the result (PropInstancer, Book of the Dead props when imported).
// Units are the web frame used by CdaProps: positions and heights in scene units, real metres = scene units / S.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class CdaForest
    {
        public delegate float Height(float x, float z);

        public struct Site
        {
            public Vector2 P;
            public float Y, Slope;   // slope: rise over run
            public float South;      // +1 on a slope facing south (sun-baked, dry), -1 facing north (cool, wet)
            public float Convex;     // > 0 ridge / knoll, < 0 draw / hollow (scene units)
            public float Dry;        // 0 wet fir ground .. 1 dry open ponderosa ground
            public float Patch;      // 0 stand opening .. 1 dense thicket
            public float Age;        // 0 young cohort .. 1 old cohort (patchy: even-aged stands)
        }

        // ---- deterministic hashing (no shared RNG stream: the result does not depend on scan order) ----------------------------------------
        public static uint Hash(int x, int z, uint seed)
        {
            uint h = (uint)x * 0x8da6b343u ^ (uint)z * 0xd8163841u ^ seed * 0xcb1ab31fu; h ^= h >> 13; h *= 0x5bd1e995u; return h ^ (h >> 15);
        }
        public static float Rand(int x, int z, uint seed, int k) => (Hash(x * 31 + k, z, seed) & 0xffffff) / 16777216f;

        /// <summary>Site analysis at p. north = the unit vector toward geographic north in the web frame (z is mirrored, so it is derived from the GeoFrame).</summary>
        public static Site Sample(Height h, Vector2 p, Vector2 north, float scale)
        {
            float y = h(p.x, p.y);
            float dx = (h(p.x + 3, p.y) - h(p.x - 3, p.y)) / 6f, dz = (h(p.x, p.y + 3) - h(p.x, p.y - 3)) / 6f;
            float slope = Mathf.Sqrt(dx * dx + dz * dz);
            var down = slope > 1e-4f ? -new Vector2(dx, dz) / slope : Vector2.zero;
            float south = Vector2.Dot(down, -north);
            float convex = y - 0.25f * (h(p.x + 12, p.y) + h(p.x - 12, p.y) + h(p.x, p.y + 12) + h(p.x, p.y - 12));
            float dry = Mathf.Clamp01(0.5f + 0.35f * south * Mathf.Clamp01(slope / 0.3f) + 0.06f * Mathf.Clamp(convex / scale, -3f, 3f) + 0.12f * Mathf.Clamp01((y / scale - 20f) / 80f));
            return new Site
            {
                P = p, Y = y, Slope = slope, South = south, Convex = convex, Dry = dry,
                Patch = Mathf.PerlinNoise(p.x / 60f + 137.1f, p.y / 60f + 91.7f),
                Age = Mathf.PerlinNoise(p.x / 35f + 12.3f, p.y / 35f + 55.9f),
            };
        }

        // ---- variable-radius blue noise ----------------------------------------------------------------------------------------------------
        /// <summary>Accepts a point only when it is at least 0.5 * (r + r_neighbour) from every accepted point: Poisson-disc spacing with per-tree radii.</summary>
        public sealed class Spacing
        {
            readonly Dictionary<long, List<(Vector2 p, float r)>> _cells = new Dictionary<long, List<(Vector2, float)>>();
            readonly float _cell; readonly int _reach;
            public int Count { get; private set; }
            public Spacing(float cell = 8f, float maxRadius = 16f) { _cell = cell; _reach = Mathf.CeilToInt(maxRadius / cell); }
            static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;
            public bool TryAdd(Vector2 p, float r)
            {
                int cx = Mathf.FloorToInt(p.x / _cell), cz = Mathf.FloorToInt(p.y / _cell);
                for (int i = -_reach; i <= _reach; i++)
                    for (int j = -_reach; j <= _reach; j++)
                        if (_cells.TryGetValue(Key(cx + i, cz + j), out var l))
                            foreach (var (q, rq) in l) { float need = 0.5f * (r + rq); if ((q - p).sqrMagnitude < need * need) return false; }
                if (!_cells.TryGetValue(Key(cx, cz), out var own)) _cells[Key(cx, cz)] = own = new List<(Vector2, float)>();
                own.Add((p, r)); Count++; return true;
            }
        }

        /// <summary>Spacing radius (scene units) for a tree of real height hReal m on a site: wide on dry ground, tight in thickets, wider for big trees.</summary>
        public static float Radius(in Site s, float hReal, float scale, bool clump, bool sapling)
        {
            float r = scale * Mathf.Lerp(5f, 9f, s.Dry) * Mathf.Lerp(0.8f, 1.25f, Mathf.Clamp01(hReal / 35f));
            if (s.Patch > 0.70f) r *= 0.8f;
            if (clump) r *= 1.6f; if (sapling) r *= 0.45f;
            return r;
        }

        /// <summary>Target real height (m): older cohorts and sheltered ground grow tall; the shore fringe and stand edges stay short.</summary>
        public static float TargetHeight(in Site s, float inlandM, float edgeM, float jitter01)
        {
            float fringe = Mathf.Clamp01((inlandM - 3f) / 22f), edgeF = Mathf.Clamp01(edgeM / 20f);
            return Mathf.Lerp(7f, 34f, s.Age) * Mathf.Lerp(0.55f, 1f, Mathf.Min(fringe, edgeF)) * (0.9f + 0.2f * jitter01);
        }

        // ---- species ----------------------------------------------------------------------------------------------------------------------
        public static readonly (string id, float h)[] Open = { ("botd_pine_002_xxl", 31.4f), ("botd_pine_002_l", 21.6f), ("botd_pine_002_m", 11.9f), ("botd_pine_002_s2", 6.9f) };
        public static readonly (string id, float h)[] Stand = { ("botd_pine_004_5", 33.7f), ("botd_pine_005_2", 29.2f), ("botd_pine_004_4", 27.5f), ("botd_pine_005_1", 21.4f), ("botd_pine_004_1", 21.2f), ("botd_pine_004_2", 21.2f), ("botd_pine_004_3", 20.2f) };
        public static readonly (string id, float h)[] Young = { ("botd_sapling_4", 10.7f), ("botd_pine_002_m3", 9.6f), ("botd_sapling_3", 9.5f), ("botd_pine_002_m2", 9.1f), ("botd_pine_004_young", 8.5f), ("botd_sapling_2", 7.9f), ("botd_sapling_1", 6.5f) };
        public static readonly string[] Clumps = { "botd_pine_clump_1a", "botd_pine_clump_1b", "botd_pine_clump_2a", "botd_pine_clump_2b", "botd_pine_clump_2c" };
        public static readonly (string id, float h)[] Veterans = { ("botd_pine_007", 33.2f), ("botd_pine_004_6", 42.3f) };
        public enum Kind { Open, Stand, Young, Clump, Veteran, Fir }

        /// <summary>The species class for a site: shore fringe is young / open, dry ground is open ponderosa-like pine, wet north slopes are fir.</summary>
        public static Kind Pick(in Site s, float inlandM, float tgtH, System.Random rng, bool veteranAllowed)
        {
            if (tgtH < 10f) return Kind.Young;
            if (inlandM < 8f) return rng.NextDouble() < 0.6 ? Kind.Young : Kind.Open;
            float open = Mathf.Lerp(0.15f, 0.70f, s.Dry) * (inlandM < 25f ? 1.5f : 1f), stand = Mathf.Lerp(0.30f, 0.22f, s.Dry);
            double r = rng.NextDouble() * (open + stand + 0.3f);
            if (inlandM > 8f && inlandM < 40f && veteranAllowed && r < 0.025 * open + 0.01) return Kind.Veteran;
            if (r < open) return Kind.Open;
            if (r < open + stand) return s.Patch > 0.70f && s.Dry > 0.4f && rng.NextDouble() < 0.3 ? Kind.Clump : Kind.Stand;
            return Kind.Fir;
        }

        /// <summary>Id of the prop in the class whose real height is nearest tgtH (one of the two nearest, at random).</summary>
        public static string Nearest((string id, float h)[] set, float tgtH, System.Random rng)
        {
            int a = 0, b = -1; float da = float.MaxValue, db = float.MaxValue;
            for (int i = 0; i < set.Length; i++)
            {
                float d = Mathf.Abs(set[i].h - tgtH);
                if (d < da) { b = a; db = da; a = i; da = d; } else if (d < db) { b = i; db = d; }
            }
            return set[b >= 0 && rng.NextDouble() < 0.4 ? b : a].id;
        }

        public static string IdFor(Kind k, float tgtH, System.Random rng)
        {
            switch (k)
            {
                case Kind.Open: return Nearest(Open, tgtH, rng);
                case Kind.Stand: return Nearest(Stand, tgtH, rng);
                case Kind.Young: return Nearest(Young, tgtH, rng);
                case Kind.Veteran: return Nearest(Veterans, tgtH, rng);
                case Kind.Clump: return Clumps[rng.Next(Clumps.Length)];
                default: return null;
            }
        }
    }
}
