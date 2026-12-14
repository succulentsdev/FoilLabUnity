// San Diego International (Lindbergh Field) and NAS North Island (Halsey Field): runways, taxiways, aprons and terminals/hangars from OSM aeroway data,
// laid flat on TerrainQueries.HeightAt at real lat / lon (GeoFrame.ToWeb already applies the 0.7 world scale; widths here are scaled by S once).
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class SanDiegoAirfields
    {
        const float S = (float)TerrainQueries.S;
        static readonly Color Asphalt = new Color(.10f, .10f, .105f), Apron = new Color(.30f, .30f, .29f), Stripe = new Color(.80f, .80f, .76f), Terminal = new Color(.58f, .57f, .54f), Roof = new Color(.34f, .35f, .37f);

        // runways (real width m): SAN 09/27 and NAS North Island 18/36, 11/29
        static readonly (double la, double lo)[][] Runways = {
            new[] { (32.73000, -117.17498), (32.73232, -117.18453), (32.73660, -117.20222), (32.73713, -117.20437) },
            new[] { (32.68881, -117.21860), (32.71002, -117.21169) },
            new[] { (32.70230, -117.22129), (32.69136, -117.20060) } };
        // taxiways (23 m): SAN parallel B and connectors, North Island C, G, I, J/K loop, L, A, E
        static readonly (double la, double lo)[][] Taxiways = {
            new[] { (32.72946, -117.17706), (32.73029, -117.18046), (32.73592, -117.20370) },
            new[] { (32.73081, -117.17540), (32.73453, -117.19074) },
            new[] { (32.73303, -117.19460), (32.73112, -117.18684) },
            new[] { (32.73269, -117.17980), (32.73356, -117.17950) },
            new[] { (32.69357, -117.20227), (32.69421, -117.21684) },
            new[] { (32.70990, -117.21172), (32.70005, -117.22003) },
            new[] { (32.69951, -117.21352), (32.70886, -117.21065) },
            new[] { (32.70886, -117.21065), (32.71286, -117.20164), (32.70974, -117.21000) },
            new[] { (32.70325, -117.19898), (32.70803, -117.21232) },
            new[] { (32.69484, -117.20469), (32.70351, -117.19880) },
            new[] { (32.68893, -117.21856), (32.69756, -117.21231) } };
        // terminals (centre lat, lon, along-runway length m, depth m) and hangars / ramp buildings
        static readonly (double la, double lo, float len, float dep, float h)[] Buildings = {
            (32.73390, -117.20387, 380, 70, 14), (32.73154, -117.20103, 260, 60, 14), (32.73234, -117.19554, 200, 50, 12),
            (32.70420, -117.20180, 140, 60, 16), (32.70120, -117.20420, 140, 60, 16), (32.69880, -117.20620, 120, 50, 16), (32.70620, -117.20010, 120, 50, 14) };

        public static void Build(MeshKit k, TerrainQueries q, GeoFrame g)
        {
            foreach (var r in Runways) Strip(k, q, g, r, 61f * S, Asphalt, true);
            foreach (var t in Taxiways) Strip(k, q, g, t, 23f * S, Asphalt, false);
            // aprons: wide asphalt-grey pads in front of the terminals and hangar lines
            foreach (var b in Buildings)
            {
                var c = g.ToWeb(b.la, b.lo); float y = (float)q.HeightAt(c.x, c.y);
                var rw = Runways[b.la > 32.72 ? 0 : 2]; var d0 = g.ToWeb(rw[rw.Length - 1].la, rw[rw.Length - 1].lo) - g.ToWeb(rw[0].la, rw[0].lo); float yaw = Mathf.Atan2(d0.y, d0.x);   // buildings run parallel to the neighbouring runway
                k.BoxYaw(new Vector3(c.x, y + 0.1f, c.y), yaw, new Vector3(b.len * 0.5f * S * 1.2f, 0.1f, b.dep * S * 1.6f), Apron);
                k.BoxYaw(new Vector3(c.x, y + b.h * 0.5f * S, c.y), yaw, new Vector3(b.len * 0.5f * S, b.h * 0.5f * S, b.dep * 0.5f * S), Terminal);
                k.BoxYaw(new Vector3(c.x, y + b.h * S + 0.2f, c.y), yaw, new Vector3(b.len * 0.5f * S * 1.01f, 0.25f, b.dep * 0.5f * S * 1.01f), Roof);
            }
        }

        static void Strip(MeshKit k, TerrainQueries q, GeoFrame g, (double la, double lo)[] pts, float width, Color col, bool markings)
        {
            for (int i = 0; i + 1 < pts.Length; i++)
            {
                var a = g.ToWeb(pts[i].la, pts[i].lo); var b = g.ToWeb(pts[i + 1].la, pts[i + 1].lo);
                float total = Vector2.Distance(a, b); int n = Mathf.Max(1, Mathf.CeilToInt(total / 60f));
                for (int s = 0; s < n; s++)
                {
                    var p0 = Vector2.Lerp(a, b, (float)s / n); var p1 = Vector2.Lerp(a, b, (s + 1f) / n); var m = (p0 + p1) * 0.5f; var d = p1 - p0;
                    float y = (float)q.HeightAt(m.x, m.y), yaw = Mathf.Atan2(d.y, d.x), half = d.magnitude * 0.5f + 0.3f;   // slight overlap hides seams
                    k.BoxYaw(new Vector3(m.x, y + 0.12f, m.y), yaw, new Vector3(half, 0.12f, width * 0.5f), col);
                    if (markings && (s & 1) == 0) k.BoxYaw(new Vector3(m.x, y + 0.26f, m.y), yaw, new Vector3(half * 0.6f, 0.02f, 0.5f * S), Stripe);   // dashed centre-line
                }
            }
        }
    }
}
