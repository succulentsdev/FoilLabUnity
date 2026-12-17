// CrownLights.cs — the lit outline strips on the tops of the San Diego night towers: the Marriott Marquis twins' pale green-white roof lines and the Manchester Grand
// Hyatt's warm white crown edges (night references from Coronado). Finds each hero's top edges from the same baked groups VenueHeroes.Build places, then adds thin
// light strips (HarborLights.Strip) along them; HarborLights fades them in at night via _FlCityNight.x. Call Add once per hero inside Build's per-hero loop.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class CrownLights
    {
        /// <summary>Strip look per hero name prefix: colour (rgb is the light, a its opacity), strip half-width (web m, so a strip is 2*HalfWidth wide and tall) and how far below the highest roof (hero-frame m) edges still count as crown.</summary>
        static readonly (string match, string not, Color c, float half, float depth)[] Looks =
        {
            ("Marriott Marquis", "Meeting", new Color(0.78f, 1.00f, 0.86f, 0.92f), 0.45f, 6f),     // twin 110 m mirrored towers: flat roof under a one-floor crown band; pale white-green tube light
            ("Manchester Grand Hyatt", null, new Color(1.00f, 0.82f, 0.55f, 0.92f), 0.40f, 28f),   // 152 / 136 m: sawtooth crown rakes back over the top 28 m, flood-lit warm white; reach the whole rake
        };
        /// <summary>Colour multiplier on the strips (HarborLights._Gain 0.6 x this x alpha stays under the 1.2 bloom threshold at 1.5; raise to ~2.5 to bloom a little).</summary>
        public const float Glow = 1.5f;
        const float MinEdge = 0.6f, FlatCos = 0.9f, LevelTol = 0.15f, MaxStrips = 500, MinAreaFrac = 0.12f;

        public static bool Wants(string heroName) => Find(heroName) >= 0;
        static int Find(string n)
        {
            for (int i = 0; i < Looks.Length; i++) if (n.StartsWith(Looks[i].match) && (Looks[i].not == null || !n.Contains(Looks[i].not))) return i;
            return -1;
        }

        /// <summary>Adds the crown strips for one hero. c/u/v/baseY/S are exactly Build's locals (web-frame centre, heading axes, ground height, hero scale). Returns the strip count.</summary>
        public static int Add(VenueHeroes.Hero h, Vector2 c, Vector2 u, Vector2 v, float baseY, float S)
        {
            int li = Find(h.Name); if (li < 0) return 0;
            var look = Looks[li];
            // 1. roof-facing triangles (all three normals ~up, flat) bucketed by height; area per level
            var tris = new List<(int g, int a, int b, int cc, float z)>();
            var area = new SortedDictionary<int, float>(); float top = 0f;
            for (int gi = 0; gi < h.Groups.Count; gi++)
            {
                var gr = h.Groups[gi];
                for (int t = 0; t + 2 < gr.I.Length; t += 3)
                {
                    int a = gr.I[t], b = gr.I[t + 1], d = gr.I[t + 2];
                    if (gr.N[a].z < FlatCos || gr.N[b].z < FlatCos || gr.N[d].z < FlatCos) continue;
                    float z = gr.P[a].z; if (Mathf.Abs(gr.P[b].z - z) > LevelTol || Mathf.Abs(gr.P[d].z - z) > LevelTol) continue;
                    tris.Add((gi, a, b, d, z)); top = Mathf.Max(top, z);
                    var e1 = gr.P[b] - gr.P[a]; var e2 = gr.P[d] - gr.P[a];
                    int key = Mathf.RoundToInt(z / LevelTol); area.TryGetValue(key, out float s); area[key] = s + Mathf.Abs(e1.x * e2.y - e1.y * e2.x) * 0.5f;
                }
            }
            if (tris.Count == 0) return 0;
            // 2. crown levels: within `depth` of the top and not a sliver (skips the plant boxes and antenna bases on the roof)
            float maxA = 0f; foreach (var kv in area) if (kv.Key * LevelTol >= top - look.depth) maxA = Mathf.Max(maxA, kv.Value);
            var ok = new HashSet<int>();
            foreach (var kv in area) if (kv.Key * LevelTol >= top - look.depth && kv.Value >= maxA * MinAreaFrac) ok.Add(kv.Key);
            // 3. boundary edges of those triangles (an edge used once, welded to 1 cm across groups) is the roof outline
            var uses = new Dictionary<(long, long, long, long), (Vector3 a, Vector3 b, int n)>();
            foreach (var (g, a, b, d, z) in tris)
            {
                if (!ok.Contains(Mathf.RoundToInt(z / LevelTol))) continue;
                var P = h.Groups[g].P; Vector3 pa = P[a], pb = P[b], pd = P[d];
                Edge(uses, pa, pb); Edge(uses, pb, pd); Edge(uses, pd, pa);
            }
            int n = 0;
            foreach (var e in uses.Values)
            {
                if (e.n != 1 || n >= MaxStrips) continue;
                var wa = c + u * (e.a.x * S) + v * (e.a.y * S); var wb = c + u * (e.b.x * S) + v * (e.b.y * S);
                if ((wb - wa).magnitude < MinEdge) continue;
                // centred half a strip above the roof so it sits on the coping; web frame (x, up, y) like every HarborLights point
                HarborLights.Strip(new Vector3(wa.x, baseY + e.a.z * S + look.half, wa.y), new Vector3(wb.x, baseY + e.b.z * S + look.half, wb.y), look.half, new Color(look.c.r * Glow, look.c.g * Glow, look.c.b * Glow, look.c.a));
                n++;
            }
            return n;
        }

        // Records an edge keyed by its two 1 cm-quantised endpoints in sorted order, so the same edge from either side (or either group) counts twice.
        static void Edge(Dictionary<(long, long, long, long), (Vector3, Vector3, int)> m, Vector3 a, Vector3 b)
        {
            long ka = Q(a), kb = Q(b); if (ka == kb) return;
            var key = ka < kb ? (ka, kb, 0L, 0L) : (kb, ka, 0L, 0L);
            m[key] = m.TryGetValue(key, out var o) ? (o.Item1, o.Item2, o.Item3 + 1) : (a, b, 1);
        }
        static long Q(Vector3 p) => ((long)Mathf.RoundToInt(p.x * 100f) & 0x1FFFFF) << 42 | ((long)Mathf.RoundToInt(p.y * 100f) & 0x1FFFFF) << 21 | ((long)Mathf.RoundToInt(p.z * 100f) & 0x1FFFFF);
    }
}
