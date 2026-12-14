// SanDiegoSetPieces.cs — the harbour's big ships from VenuePropLibrary, drawn instanced at their real berths (waterline y 0, bow along the
// berth heading, uniform world scale 0.7 applied once here via the real size x S; GeoFrame.ToWeb is not scaled again):
//   cruise_ship     B Street Cruise Ship Terminal: OSM way 846798426 "B Street Pier" (lat 32.71688-32.71798, lon -117.17668..-117.17346, long axis E-W);
//                   alongside the pier's north face, clear of Portside Pier and the Navy Pier / USS Midway keep-out.
//   frigate         Naval Base San Diego: OSM "Pier 3" (32.68296,-117.1277 -> 32.68079,-117.13128) / "Pier 4" (32.6813,-117.12617 -> 32.67917,-117.12971);
//                   in the slip between them, alongside Pier 4's north-west face, bow seaward (SW).
//   aircraft_carrier NAS North Island: OSM has no named carrier piers; the berths are on the island's bay (east) shore around the "Carrier Gate"
//                   (OSM way 1166012860, 32.70304,-117.18258). The hull is set on the first sheltered, lane-clear water found going
//                   south / north from there off that shore, parallel to it (bow north).
// Each berth is searched outward from its anchor until every sample along the hull is water, off the race lanes, outside the hero keep-outs
// and (cruise ship) not inside the Midway keep-out; nothing is placed, and a warning logged, if none is found.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class SanDiegoSetPieces
    {
        const float S = (float)TerrainQueries.S;
        public static int Placed;

        public static void Build(TerrainQueries q, GeoFrame g, List<VenueHeroes.KeepOut> keep, List<VenueSkyline.Building> bs, List<(Vector2 a, Vector2 b)> lanes)
        {
            Placed = 0;
            var inst = PropInstancer.Ready; if (inst == null) return;
            var rng = new System.Random(32710);
            // cruise ship: north face of B Street Pier, bow west
            var cruise = inst.Find("cruise_ship");
            if (cruise != null)
            {
                var anchor = g.ToWeb(32.71798, -117.17507); var north = g.Dir(0); var bow = g.Dir(270);
                Berth(inst, q, keep, lanes, cruise, "B Street Cruise Terminal", anchor, north, bow, 6f, 60f, 4f, rng);
            }
            // Viking-class ferry: the south face of the same pier (the slip toward Broadway Pier, OSM way 275609725), bow east
            var ferry = inst.Find("ferry_cruise");
            if (ferry != null)
                Berth(inst, q, keep, lanes, ferry, "B Street Pier south slip", g.ToWeb(32.71688, -117.17507), g.Dir(180), g.Dir(90), 6f, 40f, 4f, rng);
            // second warship: the other (south-east) face of Pier 4's slip
            var destroyer = inst.Find("destroyer_modern");
            if (destroyer != null)
            {
                var root4 = g.ToWeb(32.6813, -117.12617); var tip4 = g.ToWeb(32.67917, -117.12971); var p5 = g.ToWeb(32.68214, -117.12907);
                var ax = (tip4 - root4).normalized; var sd = new Vector2(-ax.y, ax.x); if (Vector2.Dot(p5 - root4, sd) > 0) sd = -sd;   // away from Pier 3
                Berth(inst, q, keep, lanes, destroyer, "Naval Base San Diego Pier 4 (south)", Vector2.Lerp(root4, tip4, 0.55f), sd, ax, 4f, 40f, 3f, rng);
            }
            // marine life: a bottlenose pod and a green turtle on open water well off the shore and the lanes
            var dolphin = inst.Find("dolphin_bottlenose"); var turtle = inst.Find("turtle_green");
            foreach (var (lat, lon) in new[] { (32.6965, -117.1590), (32.6890, -117.1470), (32.7030, -117.2010) })
            {
                var anchor = g.ToWeb(lat, lon); int n = 0;
                for (int tries = 0; tries < 60 && n < (dolphin != null ? 3 : 0); tries++)
                {
                    var p = anchor + new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 700f;
                    if (!q.IsWater(p.x, p.y) || q.DistanceToShore(p.x, p.y) < 70 || !LaneFree(lanes, p) || (keep != null && VenueHeroes.Inside(keep, p))) continue;
                    float yaw = (float)rng.NextDouble() * 6.283f;
                    inst.Add(dolphin, new Vector3(p.x, -dolphin.Embed * 0.9f, p.y), yaw, S * 1.5f); n++;
                    if (n == 1 && turtle != null) { inst.Add(turtle, new Vector3(p.x + 12f, -turtle.Embed * 0.5f, p.y + 8f), yaw + 1f, S * 1.6f); }
                }
            }
            // frigate: Pier 4's north-west face (towards Pier 3), bow seaward
            var frigate = inst.Find("frigate");
            if (frigate != null)
            {
                var root = g.ToWeb(32.6813, -117.12617); var tip = g.ToWeb(32.67917, -117.12971); var p3 = g.ToWeb(32.68214, -117.12907);
                var axis = (tip - root).normalized; var side = new Vector2(-axis.y, axis.x); if (Vector2.Dot(p3 - root, side) < 0) side = -side;
                var anchor = Vector2.Lerp(root, tip, 0.55f);
                Berth(inst, q, keep, lanes, frigate, "Naval Base San Diego", anchor, side, axis, 4f, 40f, 3f, rng);
            }
            // aircraft carrier: NAS North Island, bay shore near Carrier Gate, bow north along the shore
            var carrier = inst.Find("aircraft_carrier");
            if (carrier != null)
            {
                var gate = g.ToWeb(32.70304, -117.18258); var east = g.Dir(90); var north = g.Dir(0);
                // find the island's east shore on this latitude: first water going east from inside the island (a few hundred m west of the gate)
                Vector2 shore = Vector2.zero; bool found = false;
                for (int step = 0; step < 3 && !found; step++)
                    foreach (int sgn in new[] { 1, -1 })
                    {
                        var row = gate + north * (sgn * step * 240f);
                        for (float d = -700f; d < 900f; d += 6f) { var p = row + east * d; if (q.IsWater(p.x, p.y) && !q.IsWater((p - east * 6f).x, (p - east * 6f).y)) { shore = p; found = true; break; } }
                        if (found) break;
                    }
                if (found) Berth(inst, q, keep, lanes, carrier, "NAS North Island", shore, east, north, 10f, 90f, 5f, rng);
                else Debug.LogWarning("SanDiegoSetPieces: no shore found near NAS North Island's Carrier Gate");
            }
            Debug.Log($"SanDiegoSetPieces: {Placed} harbour ships placed");
        }

        /// <summary>Moves the hull from its anchor out along `outward` (away from the berth face) until its footprint is clear water, then draws it.</summary>
        static void Berth(PropInstancer inst, TerrainQueries q, List<VenueHeroes.KeepOut> keep, List<(Vector2 a, Vector2 b)> lanes, VenuePropLibrary.Prop ship, string name,
            Vector2 anchor, Vector2 outward, Vector2 bow, float from, float to, float step, System.Random rng)
        {
            float scale = S, halfL = ship.Length * scale * 0.5f, halfB = ship.Beam * scale * 0.5f;
            var axis = bow.normalized; var across = new Vector2(-axis.y, axis.x);
            for (float off = from + halfB; off <= to + halfB; off += step)
            {
                var c = anchor + outward * off;
                if (!Footprint(q, keep, lanes, c, axis, across, halfL, halfB)) continue;
                inst.Add(ship, new Vector3(c.x, 0f, c.y), Mathf.Atan2(axis.y, axis.x), scale);
                Placed++; Debug.Log($"SanDiegoSetPieces: {ship.Id} at {name}, {off:F0} m off the berth face, {ship.Length * scale:F0} m long"); return;
            }
            Debug.LogWarning($"SanDiegoSetPieces: no clear water for {ship.Id} at {name}");
        }

        static bool Footprint(TerrainQueries q, List<VenueHeroes.KeepOut> keep, List<(Vector2 a, Vector2 b)> lanes, Vector2 c, Vector2 axis, Vector2 across, float halfL, float halfB)
        {
            for (float t = -halfL; t <= halfL + 0.1f; t += halfL * 0.25f)
                foreach (float w in new[] { -halfB, 0f, halfB })
                {
                    var p = c + axis * t + across * w;
                    if (!q.IsWater(p.x, p.y)) return false;
                    if (keep != null && VenueHeroes.Inside(keep, p)) return false;
                    if (!LaneFree(lanes, p)) return false;
                }
            return true;
        }

        static bool LaneFree(List<(Vector2 a, Vector2 b)> lanes, Vector2 p) { foreach (var l in lanes) if (VenueProps.SegDist(p, l.a, l.b) < VenueProps.LaneClear) return false; return true; }
    }
}
