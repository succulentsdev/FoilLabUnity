// MarinaSite.cs — where the walkable San Diego guest pier goes and its plan: a main walkway out from the seawall, four fingers on one
// side making three slips, the berths' nominal boat poses and the bow / stern cleats. Everything is web frame (GeoFrame.ToWeb: x, z;
// Unity is (x, y, -z)) at boat scale (real metres: the boats are not drawn at the venue's 0.7). The site is searched once per terrain
// (deterministic), so VenueProps can keep its decorative marina out of the same footprint before PlayerMarina builds the pier.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public sealed class MarinaSite
    {
        public const string Venue = "sandiego";
        public const int Slips = 3;
        public const float WalkHalfW = 1.25f, FingerLen = 11f, FingerHalfW = 0.6f, SlipPitch = 13f, FirstFinger = 4f, DeckY = 0.6f;
        public const float WalkLen = FirstFinger + Slips * SlipPitch + 2.5f;
        /// <summary>Clear water a slip needs off its open end for the approach.</summary>
        public const float Approach = 30f;

        public string Name;
        /// <summary>Pier root on the seawall, unit direction out over the water, unit direction the fingers run (Out turned a quarter).</summary>
        public Vector2 Root, Out, Side;
        public bool Valid;

        public Vector2 At(float along, float across) => Root + Out * along + Side * across;

        /// <summary>Along-walkway station of finger i (0..Slips) and of slip k's centre line.</summary>
        public static float FingerS(int i) => FirstFinger + i * SlipPitch;
        public static float SlipS(int k) => FirstFinger + (k + 0.5f) * SlipPitch;

        /// <summary>Nominal pose of a boat of length len lying in slip k, bow to the walkway: centre (web) and sim heading (radians).</summary>
        public void BerthPose(int k, float len, out Vector2 centre, out double psi)
        {
            centre = At(SlipS(k), WalkHalfW + 0.9f + len * 0.5f);
            var fwd = -Side;   // bow toward the walkway
            psi = System.Math.Atan2(-fwd.y, fwd.x);   // sim: forward = (cos psi, -sin psi) in web x / z
        }

        /// <summary>Bow cleat (walkway edge, on the slip's centre line) and stern cleat (the next finger's slip-side edge).</summary>
        public Vector2 BowCleat(int k) => At(SlipS(k), WalkHalfW - 0.22f);
        public Vector2 SternCleat(int k) => At(FingerS(k + 1) - FingerHalfW + 0.22f, WalkHalfW + FingerLen * 0.72f);

        /// <summary>Slip k's water (its centre and half extents along Side / along Out) for "is she in the slip".</summary>
        public void SlipBox(int k, out Vector2 centre, out float halfAcross, out float halfAlong)
        {
            centre = At(SlipS(k), WalkHalfW + FingerLen * 0.5f + 1f);
            halfAcross = FingerLen * 0.5f + 3f; halfAlong = SlipPitch * 0.5f - FingerHalfW;
        }

        (Vector2 c, Vector2 axis, float halfLen, float halfWid)[] _boxes;
        /// <summary>The dock as rectangles (centre, axis, half length, half width): the walkway, then the fingers. Built once.</summary>
        public (Vector2 c, Vector2 axis, float halfLen, float halfWid)[] BoxList
        {
            get
            {
                if (_boxes != null) return _boxes;
                _boxes = new (Vector2, Vector2, float, float)[Slips + 2];
                _boxes[0] = (At(WalkLen * 0.5f, 0), Out, WalkLen * 0.5f, WalkHalfW);
                for (int i = 0; i <= Slips; i++) _boxes[i + 1] = (At(FingerS(i), WalkHalfW + FingerLen * 0.5f), Side, FingerLen * 0.5f, FingerHalfW);
                return _boxes;
            }
        }

        /// <summary>True when p (web) is inside the pier, its slips or their approach (with a margin).</summary>
        public bool Covers(Vector2 p, float margin = 8f)
        {
            var d = p - Root; float a = Vector2.Dot(d, Out), c = Vector2.Dot(d, Side);
            return a > -margin && a < WalkLen + margin && c > -WalkHalfW - margin && c < WalkHalfW + FingerLen + Approach + margin;
        }

        // ------------------------------------------------------------------ the search

        // seeds in the water near downtown (lat, lon, compass bearing toward the seawall): Tuna Harbor (both halves), the Embarcadero
        // north of the G Street Mole, Marina Park North; the first that fits pier + slips + approach in clear water wins
        static readonly (string name, double lat, double lon, double shore)[] Seeds =
        {
            ("Tuna Harbor", 32.70985, -117.17290, 90), ("Tuna Harbor south", 32.70895, -117.17290, 90),
            ("Embarcadero (Tuna Harbor mouth)", 32.70960, -117.17420, 90), ("Embarcadero (B Street)", 32.71300, -117.17430, 90),
            ("Marina Park North", 32.70760, -117.16920, 40),
        };

        static TerrainQueries _for; static MarinaSite _site;

        /// <summary>The pier's site on this terrain (cached). Never null: the best partial fit when nothing fits fully (Valid false).</summary>
        public static MarinaSite Find(TerrainQueries q)
        {
            if (q == null) return null;
            if (ReferenceEquals(q, _for) && _site != null) return _site;
            var v = VenueCatalog.Find(Venue); if (v == null) return null;
            var g = v.Frame;
            MarinaSite best = null; int bestScore = -1;
            foreach (var (name, lat, lon, shore) in Seeds)
            {
                var p = g.ToWeb(lat, lon); var toShore = g.Dir(shore).normalized;
                if (!q.IsWater(p.x, p.y)) continue;
                // walk to the seawall
                Vector2 edge = p; bool hit = false;
                for (float t = 0; t < 400f; t += 1.5f) { var e = p + toShore * t; if (!q.IsWater(e.x, e.y)) { edge = e; hit = true; break; } }
                if (!hit) continue;
                foreach (float s in new[] { 1f, -1f })
                {
                    var site = new MarinaSite { Name = name, Root = edge + toShore * 0.5f, Out = -toShore };
                    site.Side = new Vector2(-site.Out.y, site.Out.x) * s;
                    int score = Score(q, site, out bool full);
                    if (full) { site.Valid = true; return Cache(q, site); }
                    if (score > bestScore) { bestScore = score; best = site; }
                }
            }
            return Cache(q, best);
        }

        static MarinaSite Cache(TerrainQueries q, MarinaSite s) { _for = q; _site = s; return s; }

        static int Score(TerrainQueries q, MarinaSite s, out bool full)
        {
            int ok = 0, n = 0;
            void Need(Vector2 p, double clear) { n++; if (q.IsWater(p.x, p.y) && q.DistanceToShore(p.x, p.y) >= clear) ok++; }
            for (float a = 4f; a <= WalkLen; a += 3f) Need(s.At(a, 0), 0.5);
            for (int i = 0; i <= Slips; i++) for (float c = WalkHalfW + 1f; c <= WalkHalfW + FingerLen; c += 2.5f) Need(s.At(FingerS(i), c), 0.5);
            for (int k = 0; k < Slips; k++)
                for (float c = WalkHalfW + 1.5f; c <= WalkHalfW + FingerLen + Approach; c += 3f)
                    for (float da = -4f; da <= 4f; da += 4f) Need(s.At(SlipS(k) + da, c), 2.0);
            full = ok == n;
            return ok;
        }

        /// <summary>VenueProps: keep the decorative marina's docks and boats out of the guest pier's footprint.</summary>
        public static bool Reserved(string venue, TerrainQueries q, Vector2 p)
        {
            if (venue != Venue || q == null) return false;
            var s = Find(q);
            return s != null && s.Covers(p);
        }
    }
}
