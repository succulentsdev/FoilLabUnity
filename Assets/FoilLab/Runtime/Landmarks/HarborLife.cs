// HarborLife.cs — San Diego Bay's waterline life, data driven: boats on swing moorings and at anchor, channel markers, navy ships at extra
// piers, sea life, and slow ambient harbour traffic (Coronado ferry, tour boat, patrol boat, sportfisher, tug...). Everything comes from one
// catalog, StreamingAssets/landmarks/sandiego-harborlife.json (hand authored, see the "_doc" entry in that file), so a new model drops in by
// NAME: import it into VenuePropLibrary (Editor/VenuePropImporter.cs, one Spec line) and put its id in the catalog's "asset" field. An entry
// whose asset (and fallback) is not in the library is skipped, with one summary log line; nothing here is required for the venue to load.
// Static boats / ships / markers are drawn by PropInstancer (GPU instanced, the library's shared materials). The few moving vessels are plain
// MeshRenderers on the library's shared materials, moved along their route by a tiny component: no physics, no colliders, never touches the
// sailing sim. All world coordinates are web frame, scaled by TerrainQueries.S like the rest of the venue.
// Entry kinds:  field  mooring field / anchorage: count boats scattered in a disc, bows into the wind (headingDeg), on open water off the lanes,
//                      off the marina docks (VenueProps.Marinas) and the hero keep-outs; `mix` picks the hulls
//               single a prop at an exact lat / lon (buoys, sea lions, a berthed boat): water-checked only
//               berth  a ship alongside a pier face: anchor on the pier, sideDeg = bearing from the pier out over the water, headingDeg = bow;
//                      slid outward (searchM) until its whole hull is on clear water
//               line   markers every spacingM along `route`, alternating sides, radiusM off the line
//               moving a vessel travelling `route` at speedKn (pingPong back and forth, or loop when the route is closed), dwelling dwellS at the ends
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FoilLab
{
    public static class HarborLife
    {
        const float S = (float)TerrainQueries.S;
        public const string CatalogFile = "landmarks/sandiego-harborlife.json";
        public static int Placed, Moving, Skipped;

        [Serializable] public sealed class LL { public double lat, lon; }
        [Serializable] public sealed class Mix { public string asset; public float weight = 1f, lenMin, lenMax; }
        [Serializable]
        public sealed class Entry
        {
            public string id, kind, asset, fallback;
            public double lat, lon;
            public float headingDeg = 250f;     // compass bow bearing (fields: bows into the prevailing WSW wind)
            public float headingJitterDeg = 12f;
            public float lengthM;               // real length overall; 0 = the model's own size
            public float scaleMul;              // markers / wildlife: explicit uniform scale instead of lengthM
            public float yOffset;               // metres above the waterline (markers sit a little low)
            public int count = 1;
            public float radiusM = 200f, spacingM = 40f, minShoreM = 25f, laneClearM = -1f;
            public float sideDeg, searchM = 60f;
            public int seed = 1;
            public bool snap = true, pingPong = true, ignoreKeepOut;
            public float speedKn = 6f, dwellS = 20f, phase;
            public Mix[] mix;
            public LL[] route;
        }
        [Serializable] sealed class Catalog { public Entry[] entries; }

        static List<Entry> LoadCatalog()
        {
            try
            {
                var path = Path.Combine(Application.streamingAssetsPath, CatalogFile);
                if (!File.Exists(path)) { Debug.LogWarning("HarborLife: no catalog at " + path); return null; }
                var c = JsonUtility.FromJson<Catalog>(File.ReadAllText(path));
                return c?.entries != null ? new List<Entry>(c.entries) : null;
            }
            catch (Exception e) { Debug.LogWarning("HarborLife: catalog unreadable: " + e.Message); return null; }
        }

        public static void Build(TerrainQueries q, GeoFrame g, List<VenueHeroes.KeepOut> keep, List<(Vector2 a, Vector2 b)> lanes)
        {
            Placed = Moving = Skipped = 0;
            var inst = PropInstancer.Ready; if (inst == null || q == null) return;
            var entries = LoadCatalog(); if (entries == null) return;
            var missing = new SortedSet<string>();
            var docks = new List<(Vector2 a, Vector2 b, float reach)>();
            foreach (var (lat, lon, heading, len, rows, style) in VenueProps.Marinas("sandiego"))
            {
                var c = g.ToWeb(lat, lon); var d = g.Dir(heading); float half = len * S * 0.5f;
                docks.Add((c - d * half, c + d * half, (rows - 1) * 15f + 30f));   // the docks, their fingers and the outer yachts
            }
            var root = new GameObject("harbor life").transform; root.SetParent(inst.transform, false);
            foreach (var e in entries)
            {
                if (e == null || string.IsNullOrEmpty(e.kind)) continue;
                try
                {
                    int n = Place(e, inst, q, g, keep, lanes, docks, root, missing);
                    if (n == 0) Skipped++;
                    else if (e.kind != "moving") Placed += n;
                }
                catch (Exception ex) { Skipped++; Debug.LogWarning($"HarborLife: entry '{e.id}' failed: {ex.Message}"); }
            }
            Debug.Log($"HarborLife: {Placed} static props, {Moving} moving vessels, {Skipped} entries skipped" + (missing.Count > 0 ? "; assets not in the library: " + string.Join(", ", missing) : ""));
        }

        static int IdHash(string id) { int h = 17; if (id != null) foreach (char c in id) h = h * 31 + c; return Mathf.Abs(h % 9973); }

        static VenuePropLibrary.Prop Resolve(PropInstancer inst, Entry e, SortedSet<string> missing)
        {
            var p = string.IsNullOrEmpty(e.asset) ? null : inst.Find(e.asset);
            if (p == null && !string.IsNullOrEmpty(e.fallback)) p = inst.Find(e.fallback);
            if (p == null || p.Lods == null || p.Lods.Length == 0 || p.Lods[0].Mesh == null) { missing.Add(e.asset ?? "?"); return null; }
            return p;
        }

        static bool Clear(List<(Vector2 a, Vector2 b)> lanes, Vector2 p, float clear) { foreach (var l in lanes) if (VenueProps.SegDist(p, l.a, l.b) < clear) return false; return true; }
        static bool OffDocks(List<(Vector2 a, Vector2 b, float reach)> docks, Vector2 p) { foreach (var d in docks) if (VenueProps.SegDist(p, d.a, d.b) < d.reach) return false; return true; }

        /// <summary>Uniform scale for an entry: lengthM real metres (scaled to the world) on the prop's own length, else scaleMul, else the model as authored.</summary>
        static float ScaleOf(Entry e, VenuePropLibrary.Prop p, float lengthM)
        {
            if (lengthM > 0f && p.Length > 0.1f) return lengthM * S / p.Length;
            if (e.scaleMul > 0f) return e.scaleMul;
            return S;
        }

        static int Place(Entry e, PropInstancer inst, TerrainQueries q, GeoFrame g, List<VenueHeroes.KeepOut> keep, List<(Vector2 a, Vector2 b)> lanes,
            List<(Vector2 a, Vector2 b, float reach)> docks, Transform root, SortedSet<string> missing)
        {
            var rng = new System.Random(e.seed * 7919 + IdHash(e.id));
            float laneClear = e.laneClearM >= 0f ? e.laneClearM : VenueProps.LaneClear;
            bool Free(Vector2 p, float shore) => q.IsWater(p.x, p.y) && q.DistanceToShore(p.x, p.y) >= shore && Clear(lanes, p, laneClear) && (e.ignoreKeepOut || keep == null || !VenueHeroes.Inside(keep, p));
            float Yaw(float compass) { var d = g.Dir(compass); return Mathf.Atan2(d.y, d.x); }

            switch (e.kind)
            {
                case "single":
                {
                    var p = Resolve(inst, e, missing); if (p == null) return 0;
                    var at = g.ToWeb(e.lat, e.lon);
                    if (e.snap && !(q.IsWater(at.x, at.y) && (e.ignoreKeepOut || keep == null || !VenueHeroes.Inside(keep, at)))) return 0;
                    float L = e.lengthM > 0f ? e.lengthM : 0f;
                    inst.Add(p, new Vector3(at.x, e.yOffset, at.y), Yaw(e.headingDeg), ScaleOf(e, p, L), 0f, 0f, rng.Next(PropInstancer.Buckets), p.Kind == VenuePropKind.MooredBoat ? PropInstancer.Palette.Canvas : PropInstancer.Palette.None);
                    return 1;
                }
                case "field":
                {
                    if (e.mix == null || e.mix.Length == 0) return 0;
                    var props = new VenuePropLibrary.Prop[e.mix.Length]; float tw = 0f;
                    for (int i = 0; i < props.Length; i++) { props[i] = inst.Find(e.mix[i].asset); if (props[i] == null || props[i].Lods == null || props[i].Lods.Length == 0 || props[i].Lods[0].Mesh == null) { props[i] = null; missing.Add(e.mix[i].asset); } else tw += e.mix[i].weight; }
                    if (tw <= 0f) return 0;
                    var c = g.ToWeb(e.lat, e.lon); float R = e.radiusM * S, gap = e.spacingM * S, shore = e.minShoreM * S;
                    var placed = new List<Vector2>(); int n = 0;
                    for (int tries = 0; tries < e.count * 60 && n < e.count; tries++)
                    {
                        float r = R * Mathf.Sqrt((float)rng.NextDouble()), a = (float)rng.NextDouble() * 6.2832f; var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                        if (!Free(p, shore) || !OffDocks(docks, p) || q.DistanceToShore(p.x, p.y) > 220f * S) continue;   // no boats out in open water: moorings hug the shore
                        bool near = false; foreach (var o in placed) if ((o - p).sqrMagnitude < gap * gap) { near = true; break; }
                        if (near) continue;
                        float pick = (float)rng.NextDouble() * tw; int k = 0; for (; k < props.Length - 1; k++) { if (props[k] != null) { pick -= e.mix[k].weight; if (pick <= 0f) break; } }
                        while (k < props.Length && props[k] == null) k++;
                        if (k >= props.Length) break;
                        var m = e.mix[k]; float lenM = m.lenMax > m.lenMin ? m.lenMin + (float)rng.NextDouble() * (m.lenMax - m.lenMin) : (m.lenMin > 0f ? m.lenMin : props[k].Length);
                        float yaw = Yaw(e.headingDeg + ((float)rng.NextDouble() - 0.5f) * 2f * e.headingJitterDeg);
                        VenueProps.PlaceMoored(inst, props[k], p, yaw, lenM * S, rng);
                        placed.Add(p); n++;
                    }
                    return n;
                }
                case "berth":
                {
                    var p = Resolve(inst, e, missing); if (p == null) return 0;
                    float scale = ScaleOf(e, p, e.lengthM); float halfL = p.Length * scale * 0.5f, halfB = (p.Beam > 0.5f ? p.Beam : p.Length * 0.15f) * scale * 0.5f;
                    var anchor = g.ToWeb(e.lat, e.lon); var outward = g.Dir(e.sideDeg); var axis = g.Dir(e.headingDeg); var across = new Vector2(-axis.y, axis.x);
                    for (float off = 3f * S + halfB; off <= (e.searchM + 3f) * S + halfB; off += 4f * S)
                    {
                        var c = anchor + outward * off; bool ok = true;
                        for (float t = -halfL; t <= halfL + 0.1f && ok; t += halfL * 0.25f)
                            foreach (float w in new[] { -halfB, 0f, halfB }) { var pt = c + axis * t + across * w; if (!q.IsWater(pt.x, pt.y) || (keep != null && VenueHeroes.Inside(keep, pt)) || !Clear(lanes, pt, 40f)) { ok = false; break; } }
                        if (!ok) continue;
                        inst.Add(p, new Vector3(c.x, e.yOffset, c.y), Mathf.Atan2(axis.y, axis.x), scale, 0f, 0f, 0, p.Kind == VenuePropKind.MooredBoat ? PropInstancer.Palette.Canvas : PropInstancer.Palette.None);
                        return 1;
                    }
                    return 0;
                }
                case "line":
                {
                    var p = Resolve(inst, e, missing); if (p == null || e.route == null || e.route.Length < 2) return 0;
                    var pts = new List<Vector2>(); foreach (var r in e.route) pts.Add(g.ToWeb(r.lat, r.lon));
                    float step = Mathf.Max(20f, e.spacingM * S), off = e.radiusM * S, along = step * 0.5f; int n = 0, side = 1;
                    for (int i = 0; i + 1 < pts.Count; i++)
                    {
                        var a = pts[i]; var d = pts[i + 1] - a; float len = d.magnitude; if (len < 1f) continue; d /= len; var nrm = new Vector2(-d.y, d.x);
                        for (; along <= len; along += step, side = -side)
                        {
                            var at = a + d * along + nrm * (side * off);
                            if (!Free(at, e.minShoreM * S)) continue;
                            inst.Add(p, new Vector3(at.x, e.yOffset - 0.3f, at.y), (float)rng.NextDouble() * 6.283f, e.scaleMul > 0f ? e.scaleMul : 2.2f);   // the marina buoys' scale
                            n++;
                        }
                        along -= len;
                    }
                    return n;
                }
                case "moving":
                {
                    var p = Resolve(inst, e, missing); if (p == null || e.route == null || e.route.Length < 2) return 0;
                    var pts = new List<Vector2>(); foreach (var r in e.route) pts.Add(g.ToWeb(r.lat, r.lon));
                    if (e.snap)
                        for (int i = 0; i + 1 < pts.Count; i++)
                        {
                            float len = Vector2.Distance(pts[i], pts[i + 1]);
                            for (float t = 0f; t <= len; t += 15f)
                            {
                                var pt = Vector2.Lerp(pts[i], pts[i + 1], len > 0f ? t / len : 0f);
                                if (!q.IsWater(pt.x, pt.y) || (keep != null && !e.ignoreKeepOut && VenueHeroes.Inside(keep, pt))) { Debug.LogWarning($"HarborLife: route '{e.id}' crosses land or a keep-out near {pt}; vessel not added"); return 0; }
                            }
                        }
                    var go = new GameObject("traffic: " + e.id); go.transform.SetParent(root, false);
                    var lod = p.Lods[0]; var mats = lod.Materials ?? Array.Empty<Material>();
                    int subs = lod.Mesh.subMeshCount; var shared = new Material[subs];
                    for (int s = 0; s < subs; s++) shared[s] = mats.Length > 0 ? mats[Mathf.Min(s, mats.Length - 1)] : null;
                    var body = new GameObject("hull"); body.transform.SetParent(go.transform, false); body.layer = root.gameObject.layer;
                    body.transform.localScale = Vector3.one * ScaleOf(e, p, e.lengthM);
                    body.AddComponent<MeshFilter>().sharedMesh = lod.Mesh;
                    var mr = body.AddComponent<MeshRenderer>(); mr.sharedMaterials = shared; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; mr.receiveShadows = true;
                    var tr = go.AddComponent<Traveler>(); tr.Init(pts.ToArray(), e.speedKn * 0.5144f * S, e.pingPong, e.dwellS, e.phase, e.yOffset);
                    Moving++; return 1;
                }
            }
            return 0;
        }

        /// <summary>Moves one vessel back and forth along a route (or round a closed one) at a steady speed, yawing to the course and rocking a little.</summary>
        public sealed class Traveler : MonoBehaviour
        {
            Vector2[] _pts; float[] _cum; float _total, _speed, _dwell, _s, _wait, _yawDeg, _y; int _dir = 1; bool _ping; float _ph;

            public void Init(Vector2[] pts, float speed, bool pingPong, float dwell, float phase, float y)
            {
                _pts = pts; _speed = Mathf.Max(0.1f, speed); _dwell = Mathf.Max(0f, dwell); _y = y; _ph = phase * 6.28f + pts[0].x * 0.01f;
                _cum = new float[pts.Length]; for (int i = 1; i < pts.Length; i++) _cum[i] = _cum[i - 1] + Vector2.Distance(pts[i - 1], pts[i]);
                _total = _cum[pts.Length - 1];
                bool closed = Vector2.Distance(pts[0], pts[pts.Length - 1]) < 5f * S; _ping = pingPong && !closed;
                _s = Mathf.Repeat(phase, 1f) * _total; Sample(_s, out var p, out var tan); _lastTan = tan; _yawDeg = YawOf(tan); Apply(p, 0f);
            }

            float YawOf(Vector2 tan) => 90f + Mathf.Atan2(tan.y, tan.x) * Mathf.Rad2Deg;

            void Sample(float s, out Vector2 pos, out Vector2 tan)
            {
                int i = 1; while (i < _cum.Length - 1 && _cum[i] < s) i++;
                float seg = Mathf.Max(0.001f, _cum[i] - _cum[i - 1]), t = Mathf.Clamp01((s - _cum[i - 1]) / seg);
                pos = Vector2.Lerp(_pts[i - 1], _pts[i], t); tan = (_pts[i] - _pts[i - 1]).normalized; if (_dir < 0) tan = -tan;
            }

            void Apply(Vector2 p, float dt)
            {
                float target = YawOf(_lastTan); _yawDeg = dt <= 0f ? target : Mathf.LerpAngle(_yawDeg, target, 1f - Mathf.Exp(-1.2f * dt));
                float tm = Time.time + _ph; float roll = Mathf.Sin(tm * 0.7f) * 1.2f, pitch = Mathf.Sin(tm * 0.53f + 1f) * 0.7f;
                transform.SetPositionAndRotation(new Vector3(p.x, _y + Mathf.Sin(tm * 0.9f) * 0.04f, -p.y), Quaternion.Euler(0f, _yawDeg, 0f) * Quaternion.Euler(pitch, 0f, roll));
            }

            Vector2 _lastTan = Vector2.right;

            void Update()
            {
                if (_pts == null) return;
                float dt = Mathf.Min(Time.deltaTime, 0.1f);
                if (_wait > 0f) _wait -= dt;
                else
                {
                    _s += _dir * _speed * dt;
                    if (_ping) { if (_s >= _total) { _s = _total; _dir = -1; _wait = _dwell; } else if (_s <= 0f) { _s = 0f; _dir = 1; _wait = _dwell; } }
                    else if (_s >= _total) _s -= _total;
                }
                Sample(_s, out var p, out var tan); _lastTan = tan; Apply(p, dt);
            }
        }
    }
}
