// CdaCity.cs — Lake Coeur d'Alene's real waterfront data (Tools/VenueBake/bake_cda_city.py: OSM footprints with lidar heights, piers and
// the floating boardwalk, beaches, woods, islets, golf greens / bunkers / pins), streamed from StreamingAssets/baked/landmarks/cda-city.bytes
// ("FLCC", web frame, world m; heights in real m). Also the masks the CDA props and the bake filter share: an occupancy grid of building
// footprints and docks (no tree inside one) and the beach / wood / islet polygons.
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace FoilLab
{
    public sealed class CdaCity
    {
        public const string Path = "landmarks/cda-city.bytes";
        public enum Cat : byte { House = 0, Downtown = 1, Campus = 2, Tower = 3, Resort = 4, Utility = 5 }
        public enum Roof : byte { Flat = 0, Gable = 1, Hip = 2 }
        public enum PierKind : byte { Fixed = 0, Floating = 1, DeckArea = 2, Boardwalk = 3 }
        public enum AreaKind : byte { Beach = 0, Wood = 1, Islet = 2, Green = 3, Bunker = 4, Rock = 5, Park = 6 }

        public sealed class Building { public Vector2[] Foot; public float Eave, Ridge, MinHeight; public Cat Cat; public Roof Roof; public byte Hero; public Vector2 Centre; }
        public sealed class Pier { public Vector2[] Pts; public float Width; public PierKind Kind; public bool Closed; }
        public sealed class Area { public Vector2[] Pts; public AreaKind Kind; public Rect Bounds; }

        public readonly List<Building> Buildings = new List<Building>();
        public readonly List<Pier> Piers = new List<Pier>();
        public readonly List<Area> Areas = new List<Area>();
        public readonly List<(byte kind, Vector2 p)> Points = new List<(byte, Vector2)>();

        static CdaCity _cached; static bool _tried;
        /// <summary>The streamed bake, or null if it is missing (then CDA keeps the web bake's buildings).</summary>
        public static CdaCity Load()
        {
            if (_tried) return _cached;
            _tried = true;
            var b = FoilLabBakedStream.LoadSync(Path);
            if (b == null) { Debug.LogWarning("CdaCity: no " + Path + " (run Tools/VenueBake/bake_cda_city.py)"); return null; }
            try { _cached = Read(b); CdaAstra.ApplyToCity(_cached); CdaWaterfront.ApplyToCity(_cached); } catch (InvalidDataException ex) { Debug.LogWarning("CdaCity: " + ex.Message); }   // Astra's authored structures replace the OSM buildings / piers under them
            return _cached;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset() { _cached = null; _tried = false; }

        public static CdaCity Read(byte[] b)
        {
            var c = new CdaCity();
            using (var r = new BinaryReader(new MemoryStream(b)))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "FLCC") throw new InvalidDataException("not a CDA city bake");
                if (r.ReadUInt32() != 1) throw new InvalidDataException("CDA city bake version");
                Vector2[] Pts(int n) { var p = new Vector2[n]; for (int i = 0; i < n; i++) p[i] = new Vector2(r.ReadSingle(), r.ReadSingle()); return p; }
                int nb = (int)r.ReadUInt32();
                for (int i = 0; i < nb; i++)
                {
                    int n = r.ReadUInt16();
                    var bd = new Building { Eave = r.ReadSingle(), Ridge = r.ReadSingle(), MinHeight = r.ReadSingle(), Cat = (Cat)r.ReadByte(), Roof = (Roof)r.ReadByte(), Hero = r.ReadByte() };
                    bd.Foot = Pts(n); foreach (var p in bd.Foot) bd.Centre += p; bd.Centre /= n;
                    c.Buildings.Add(bd);
                }
                int np = (int)r.ReadUInt32();
                for (int i = 0; i < np; i++) { int n = r.ReadUInt16(); var pr = new Pier { Width = r.ReadSingle(), Kind = (PierKind)r.ReadByte(), Closed = r.ReadByte() != 0 }; pr.Pts = Pts(n); c.Piers.Add(pr); }
                int na = (int)r.ReadUInt32();
                for (int i = 0; i < na; i++) { int n = r.ReadUInt16(); var a = new Area { Kind = (AreaKind)r.ReadByte() }; a.Pts = Pts(n); a.Bounds = BoundsOf(a.Pts); c.Areas.Add(a); }
                int nq = (int)r.ReadUInt32();
                for (int i = 0; i < nq; i++) { byte k = r.ReadByte(); c.Points.Add((k, new Vector2(r.ReadSingle(), r.ReadSingle()))); }
                if (r.BaseStream.Position != b.Length) throw new InvalidDataException("CDA city bake: trailing bytes");
            }
            c.BuildMask();
            return c;
        }

        public static Rect BoundsOf(Vector2[] p)
        {
            Vector2 lo = p[0], hi = p[0];
            foreach (var q in p) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); }
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }

        public static bool Inside(Vector2 pt, Vector2[] poly)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                var a = poly[i]; var b = poly[j];
                if ((a.y > pt.y) != (b.y > pt.y) && pt.x < a.x + (pt.y - a.y) * (b.x - a.x) / (b.y - a.y)) c = !c;
            }
            return c;
        }

        // ---- occupancy: footprints (+1.5 m) and dock decks (+1 m) on a 2 m grid over the waterfront -------------------------------------
        public const float Cell = 2f; public static readonly Rect MaskRect = Rect.MinMaxRect(-3200, -2400, 5200, 2600);
        byte[] _occ; int _mw, _mh;

        /// <summary>Rebuilds the occupancy grid from the (since filtered) buildings and piers.</summary>
        public void RebuildMask() => BuildMask();

        void BuildMask()
        {
            _mw = Mathf.CeilToInt(MaskRect.width / Cell); _mh = Mathf.CeilToInt(MaskRect.height / Cell); _occ = new byte[_mw * _mh];
            foreach (var b in Buildings) StampPoly(b.Foot, 1.5f);
            foreach (var p in Piers)
            {
                for (int i = 0; i + 1 < p.Pts.Length; i++) StampSeg(p.Pts[i], p.Pts[i + 1], p.Width * 0.35f + 1f);
                if (p.Closed && p.Pts.Length > 2) StampSeg(p.Pts[p.Pts.Length - 1], p.Pts[0], p.Width * 0.35f + 1f);
            }
        }

        /// <summary>Marks a disc / segment / polygon occupied (props built later: hero resort podium, finger slips, private docks).</summary>
        public void StampSeg(Vector2 a, Vector2 b, float r)
        {
            var lo = Vector2.Min(a, b) - Vector2.one * r; var hi = Vector2.Max(a, b) + Vector2.one * r;
            ForCells(lo, hi, (x, z, k) => { if (SegDist(new Vector2(x, z), a, b) <= r) _occ[k] = 1; });
        }
        public void StampPoly(Vector2[] poly, float pad)
        {
            var bb = BoundsOf(poly); var lo = bb.min - Vector2.one * pad; var hi = bb.max + Vector2.one * pad;
            ForCells(lo, hi, (x, z, k) => { var q = new Vector2(x, z); if (Inside(q, poly) || EdgeDist(q, poly) <= pad) _occ[k] = 1; });
        }
        void ForCells(Vector2 lo, Vector2 hi, System.Action<float, float, int> f)
        {
            int i0 = Mathf.Max(0, Mathf.FloorToInt((lo.x - MaskRect.xMin) / Cell)), i1 = Mathf.Min(_mw - 1, Mathf.FloorToInt((hi.x - MaskRect.xMin) / Cell));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((lo.y - MaskRect.yMin) / Cell)), j1 = Mathf.Min(_mh - 1, Mathf.FloorToInt((hi.y - MaskRect.yMin) / Cell));
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) f(MaskRect.xMin + (i + 0.5f) * Cell, MaskRect.yMin + (j + 0.5f) * Cell, j * _mw + i);
        }

        /// <summary>True where a building or a dock stands (web x, z).</summary>
        public bool Occupied(float x, float z)
        {
            int i = Mathf.FloorToInt((x - MaskRect.xMin) / Cell), j = Mathf.FloorToInt((z - MaskRect.yMin) / Cell);
            return i >= 0 && j >= 0 && i < _mw && j < _mh && _occ[j * _mw + i] != 0;
        }

        /// <summary>Inside any area of that kind.</summary>
        public bool InArea(AreaKind k, Vector2 p, float pad = 0)
        {
            foreach (var a in Areas)
            {
                if (a.Kind != k) continue;
                var bb = a.Bounds; if (p.x < bb.xMin - pad || p.x > bb.xMax + pad || p.y < bb.yMin - pad || p.y > bb.yMax + pad) continue;
                if (Inside(p, a.Pts) || (pad > 0 && EdgeDist(p, a.Pts) <= pad)) return true;
            }
            return false;
        }

        public static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, 1e-6f));
            return (p - (a + d * t)).magnitude;
        }
        public static float EdgeDist(Vector2 p, Vector2[] poly)
        {
            float m = float.MaxValue;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++) m = Mathf.Min(m, SegDist(p, poly[j], poly[i]));
            return m;
        }
    }
}
