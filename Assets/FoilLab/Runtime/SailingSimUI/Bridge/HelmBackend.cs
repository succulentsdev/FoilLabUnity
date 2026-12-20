// HelmBackend.cs - the game side of the Helm menu (IHelmBackend). Everything the menu shows is derived here from the sim's own
// class parameters (BoatClasses.Create) and the host's metadata tables; the screens never touch FoilLab.
using System;
using System.Collections.Generic;
using System.IO;
using FoilLab;
using FoilLab.Sim;
using SailingSim.UI.Helm;
using UnityEngine;

namespace SailingSim.UI.Bridge
{
    public sealed class HelmBackend : MonoBehaviour, IHelmBackend
    {
        const string Store = "foillab.menu.", QualityKey = "foillab.quality";
        static readonly string[] TierLabels = { "Lite", "High", "Ultra" };
        static readonly string[] TierKeys = { "mobile", "high", "ultra" };

        // ---- injected by the host
        SimRunner _runner; MenuOrbitCamera _cam;
        BoatProfileSO[] _hostBoats; VenueProfileSO[] _hostVenues;
        Action<BoatProfileSO, VenueProfileSO, string, string> _sail;
        Action<int> _swap;                       // host boat index -> live swap

        // ---- data
        readonly List<HelmBoat> _boats = new List<HelmBoat>();
        readonly List<HelmVenue> _venues = new List<HelmVenue>();
        readonly List<int> _boatHost = new List<int>();     // HelmBoat index -> index into the host's _boats
        readonly List<int> _venueHost = new List<int>();    // HelmVenue index -> index into the host's _venues
        HelmLaunch _pick;
        int _pendingBoat = -1; float _swapAt; bool _swapFailLogged;
        int _lastTod = -1;

        public IReadOnlyList<HelmBoat> Boats => _boats;
        public IReadOnlyList<HelmVenue> Venues => _venues;
        public IReadOnlyList<string> GraphicsTiers => TierLabels;

        public HelmLaunch Pick
        {
            get => _pick;
            set { _pick = value; SavePick(); }
        }

        // ------------------------------------------------------------------ setup
        public void Init(SimRunner runner, MenuOrbitCamera cam, BoatProfileSO[] hostBoats, VenueProfileSO[] hostVenues,
                         Action<BoatProfileSO, VenueProfileSO, string, string> sail, Action<int> swap)
        {
            _runner = runner; _cam = cam; _hostBoats = hostBoats; _hostVenues = hostVenues; _sail = sail; _swap = swap;
            BuildBoats(); BuildVenues(); LoadPick();
        }

        // ------------------------------------------------------------------ boats
        struct Raw { public float speed, stab, lift, resp; public bool foils; }

        // Display order inside a group is by length; Featured boats are pinned in this order.
        static readonly string[] FeaturedOrder = { "hobie16", "corsairF27", "ac75", "f50" };

        static BoatGroup GroupOf(string id)
        {
            switch (id)
            {
                case "hobie": case "hobie16": case "nacra17": return BoatGroup.BeachCats;
                case "ac75": case "ac40": case "ac50": case "ac72": case "f50": case "persico69f": return BoatGroup.FoilingCup;
                case "ilca": case "49er": case "skiff18": case "moth": case "jclass": return BoatGroup.SkiffsMonohulls;
                case "imoca": case "gitana17": return BoatGroup.Offshore;
                default: return BoatGroup.Multihulls;   // corsairF27 and any other multihull
            }
        }

        void BuildBoats()
        {
            int n = _hostBoats.Length;
            var raws = new Raw[n]; var parms = new BoatParams[n];
            float minSp = 1e9f, maxSp = -1e9f, minSt = 1e9f, maxSt = -1e9f, minLf = 1e9f, maxLf = -1e9f;
            float minPw = 1e9f, maxPw = -1e9f, minYw = 1e9f, maxYw = -1e9f;
            var pw = new float[n]; var yw = new float[n];
            for (int i = 0; i < n; i++)
            {
                var b = _hostBoats[i]; var p = BoatClasses.Create(b.id); parms[i] = p;
                float kt = Mathf.Max(1f, b.topSpeedKnots);
                // SPEED: log of the class top speed (kt, from the host's Info table), min-max across the fleet.
                raws[i].speed = Mathf.Log(kt);
                // STABILITY: righting-moment proxy over heeling-moment proxy.
                //   righting = total mass x half beam (platform) + ballast lever (FBallast x mass x 0.1 x length: keel depth ~ 10% LOA)
                //   heeling  = (main + jib area) x main centre-of-effort height (same wind pressure for every class)
                double half = Math.Max(p.Hull.BeamOverall * 0.5, p.Crew.LeverHike * 0.5);
                double righting = p.Mass.Total * (half + p.Realism.FBallast * p.Hull.Length * 0.1);
                double heeling = (p.Rig.MainArea + p.Rig.JibArea) * Math.Max(1.0, p.Rig.MainCE.y);
                raws[i].stab = Mathf.Log((float)(righting / Math.Max(1.0, heeling)));
                // LIFT: 0 without foils. Else foil-lift capacity vs weight: takeoff speed (CL 0.8 on the wing area, water 1025 kg/m3)
                //   against top speed; a boat that lifts off at a small fraction of its top speed flies easily.
                raws[i].foils = b.hasFoils;
                if (b.hasFoils)
                {
                    double area = FoilArea(p);
                    if (area <= 0) area = 0.10;   // class with the default Hobie foil set (no ClassFoil): nominal 0.10 m2 of wing
                    double vTake = Math.Sqrt(2.0 * p.Mass.Total * 9.81 / (1025.0 * 0.8 * area)) * 1.944;
                    raws[i].lift = Mathf.Clamp01(1f - (float)vTake / kt);
                }
                // RESPONSE: power-to-weight (sail area / mass^(2/3)) and yaw agility (YawRateMax / sqrt(length)), averaged
                pw[i] = (float)((p.Rig.MainArea + p.Rig.JibArea) / Math.Pow(p.Mass.Total, 2.0 / 3.0));
                yw[i] = (float)(p.Hydro.YawRateMax / Math.Sqrt(Math.Max(2.0, p.Hull.Length)));
                Mm(raws[i].speed, ref minSp, ref maxSp); Mm(raws[i].stab, ref minSt, ref maxSt);
                if (b.hasFoils) Mm(raws[i].lift, ref minLf, ref maxLf);
                Mm(pw[i], ref minPw, ref maxPw); Mm(yw[i], ref minYw, ref maxYw);
            }

            var list = new List<(HelmBoat hb, int host, float len)>();
            for (int i = 0; i < n; i++)
            {
                var b = _hostBoats[i]; var p = parms[i];
                float resp = 0.5f * Norm(pw[i], minPw, maxPw) + 0.5f * Norm(yw[i], minYw, maxYw);
                var hb = new HelmBoat
                {
                    Id = b.id,
                    Name = b.id == "corsairF27" ? "F-27 MAHANA" : b.displayName,   // the CDA trimaran's name in the project (MAHANA)
                    ClassTag = p.Sub,
                    Blurb = b.description,
                    Group = GroupOf(b.id),
                    Featured = Array.IndexOf(FeaturedOrder, b.id) >= 0,
                    TopSpeedKt = b.topSpeedKnots, LengthM = (float)p.Hull.Length, Crew = b.crew, Foils = b.hasFoils,
                    Difficulty01 = Mathf.Clamp01(b.difficulty / 10f),
                    Speed01 = Spread(Norm(raws[i].speed, minSp, maxSp)),
                    Stability01 = Spread(Norm(raws[i].stab, minSt, maxSt)),
                    Lift01 = b.hasFoils ? 0.25f + 0.75f * Norm(raws[i].lift, minLf, maxLf) : 0f,
                    Response01 = Spread(resp),
                };
                hb.Handling = HandlingLine(hb);
                list.Add((hb, i, hb.LengthM));
            }
            list.Sort((a, c) =>
            {
                int fa = Array.IndexOf(FeaturedOrder, a.hb.Id), fc = Array.IndexOf(FeaturedOrder, c.hb.Id);
                if (fa >= 0 || fc >= 0) { if (fa < 0) return 1; if (fc < 0) return -1; return fa.CompareTo(fc); }
                int g = a.hb.Group.CompareTo(c.hb.Group); return g != 0 ? g : a.len.CompareTo(c.len);
            });
            foreach (var e in list) { _boats.Add(e.hb); _boatHost.Add(e.host); }
        }

        static double FoilArea(BoatParams p)
        {
            if (p.Foil == null || p.Foil.Main == null) return 0;
            double a = 0;
            foreach (var s in p.Foil.Main.Segments)
            {
                if (s.Kind != FoilKind.Wing || s.Elevator) continue;
                double dx = s.B.x - s.A.x, dy = s.B.y - s.A.y, dz = s.B.z - s.A.z;
                a += Math.Sqrt(dx * dx + dy * dy + dz * dz) * s.Chord;
            }
            return p.Foil.Main.Centre ? a : a * 2.0;   // segments are described for the starboard side; port mirrors
        }

        static void Mm(float v, ref float lo, ref float hi) { if (v < lo) lo = v; if (v > hi) hi = v; }
        static float Norm(float v, float lo, float hi) => hi - lo < 1e-5f ? 0.5f : Mathf.Clamp01((v - lo) / (hi - lo));
        static float Spread(float t) => 0.12f + 0.88f * t;   // fleet-relative into ~0.12..1 so the bars spread

        static string HandlingLine(HelmBoat b)
        {
            string a = b.Stability01 > 0.66f ? "Forgiving and stable" : b.Stability01 < 0.35f ? "Twitchy and demanding" : "Balanced handling";
            string c;
            if (b.Foils && b.Lift01 > 0.6f) c = "lifts clear on the foils early";
            else if (b.Foils) c = "needs real speed to fly";
            else if (b.Speed01 > 0.7f) c = "very quick for a displacement hull";
            else if (b.Response01 > 0.65f) c = "sharp and responsive on the helm";
            else if (b.Response01 < 0.3f) c = "heavy, with a slow, deliberate helm";
            else c = "steady and easy to read";
            return a + " · " + c;
        }

        // ------------------------------------------------------------------ venues
        static readonly string[] VenueOrder = { "sandiego", "cda", "goldengate", "garda" };

        static string WaterTypeOf(string id, string kind)
        {
            switch (id)
            {
                case "cda": case "tahoe": case "garda": return "Alpine lake";
                case "sandiego": case "sydney": case "auckland": case "newport": return "Harbour";
                case "goldengate": case "sfbay": return "Open bay";
                case "hoodriver": return "River gorge";
                case "ocean": return "Open ocean";
                case "r2ak": return "Open sea";
                case "solent": return "Tidal strait";
                case "kiel": return "Fjord";
                default: return string.IsNullOrEmpty(kind) ? "Open water" : kind;
            }
        }

        void BuildVenues()
        {
            var list = new List<(HelmVenue hv, int host)>();
            for (int i = 0; i < _hostVenues.Length; i++)
            {
                var v = _hostVenues[i]; if (v.isFantasy) continue;
                var loc = FoilLabLocations.Find(v.id);
                string chart = "thumb-chart-v-" + v.id + ".png";
                bool has = false;
                try { has = File.Exists(Path.Combine(Application.streamingAssetsPath, "menu", chart)); } catch { }
                list.Add((new HelmVenue
                {
                    Id = v.id, Name = v.displayName,
                    Location = loc != null ? loc.Place + " · " + loc.Sub : v.location,
                    WaterType = WaterTypeOf(v.id, loc != null ? loc.Kind : null),
                    ChartFile = has ? chart : null,
                    Available = v.available, Featured = Array.IndexOf(VenueOrder, v.id) >= 0,
                    DefaultWindKt = v.windKnots, DefaultWaveM = v.waveHeightM,
                    Spawns = new[] { "Venue start" },   // the project has one real start point per venue (GeoFrame spawn); no fake routes
                }, i));
            }
            list.Sort((a, c) =>
            {
                if (a.hv.Available != c.hv.Available) return a.hv.Available ? -1 : 1;
                int fa = Array.IndexOf(VenueOrder, a.hv.Id), fc = Array.IndexOf(VenueOrder, c.hv.Id);
                if (fa >= 0 || fc >= 0) { if (fa < 0) return 1; if (fc < 0) return -1; return fa.CompareTo(fc); }
                return string.CompareOrdinal(a.hv.Name, c.hv.Name);
            });
            foreach (var e in list) { _venues.Add(e.hv); _venueHost.Add(e.host); }
        }

        // ------------------------------------------------------------------ picks
        void LoadPick()
        {
            string boat = PlayerPrefs.GetString(Store + "boat", "hobie16");
            string lake = PlayerPrefs.GetString(Store + "lake", "sandiego");
            int bi = _boats.FindIndex(b => b.Id == boat); if (bi < 0) bi = Mathf.Max(0, _boats.FindIndex(b => b.Id == "hobie16"));
            int vi = _venues.FindIndex(v => v.Id == lake && v.Available); if (vi < 0) vi = Mathf.Max(0, _venues.FindIndex(v => v.Available));
            _pick = new HelmLaunch
            {
                Boat = bi, Venue = vi,
                Spawn = 0,
                Livery = 0,
                Time = (TimeOfDayPick)Mathf.Clamp(PlayerPrefs.GetInt(Store + "tod", 1), 0, 2),
                Sea = (SeaStatePick)Mathf.Clamp(PlayerPrefs.GetInt(Store + "sea", 1), 0, 3),
                CustomWindKt = Mathf.Clamp(PlayerPrefs.GetFloat(Store + "wind", 15f), 0f, 40f),
            };
            int sp = PlayerPrefs.GetInt(Store + "spawn", 0);
            if (vi < _venues.Count && sp >= 0 && sp < _venues[vi].Spawns.Length) _pick.Spawn = sp;
        }

        void SavePick()
        {
            if (_pick.Boat >= 0 && _pick.Boat < _boats.Count) PlayerPrefs.SetString(Store + "boat", _boats[_pick.Boat].Id);
            if (_pick.Venue >= 0 && _pick.Venue < _venues.Count) { PlayerPrefs.SetString(Store + "lake", _venues[_pick.Venue].Id); PlayerPrefs.SetString(Store + "game", "lake"); }
            PlayerPrefs.SetInt(Store + "tod", (int)_pick.Time); PlayerPrefs.SetInt(Store + "sea", (int)_pick.Sea);
            PlayerPrefs.SetFloat(Store + "wind", _pick.CustomWindKt); PlayerPrefs.SetInt(Store + "spawn", _pick.Spawn); PlayerPrefs.SetInt(Store + "livery", _pick.Livery);
        }

        // ------------------------------------------------------------------ conditions
        /// <summary>The pick as sim conditions: Sunrise 6.3 h, Midday 13 h, Sunset 19.7 h; CalmGlass 4 kt / 0.05 m, Breeze 15 kt / venue wave,
        /// Strong 25 kt / max(1.8 x venue wave, 0.9 m), Custom CustomWindKt / venue wave.</summary>
        public SailingConditions ConditionsFor(HelmLaunch p)
        {
            var v = p.Venue >= 0 && p.Venue < _venues.Count ? _venues[p.Venue] : null;
            float defWave = v != null ? v.DefaultWaveM : 0.5f;
            var hv = p.Venue >= 0 && p.Venue < _venueHost.Count ? _hostVenues[_venueHost[p.Venue]] : null;
            var c = new SailingConditions { windDirectionDeg = hv != null ? hv.windDirectionDeg : 100f };
            switch (p.Sea)
            {
                case SeaStatePick.CalmGlass: c.windKnots = 4f; c.waveHeightM = 0.05f; break;
                case SeaStatePick.Strong25: c.windKnots = v != null && v.Id == "sandiego" ? 15f : 25f;   // San Diego Bay is held at 15 kt; the strong pick only raises the sea there
                    c.waveHeightM = Mathf.Max(1.8f * defWave, 0.9f); break;
                case SeaStatePick.Custom: c.windKnots = p.CustomWindKt; c.waveHeightM = defWave; break;
                default: c.windKnots = 15f; c.waveHeightM = defWave; break;
            }
            c.timeOfDay = p.Time == TimeOfDayPick.Sunrise ? 6.3f : p.Time == TimeOfDayPick.Sunset ? 19.7f : 13f;
            return c;
        }

        public void PreviewConditions(HelmLaunch pick)
        {
            var c = ConditionsFor(pick);
            SailingSession.Conditions = c;
            SailingConditionsApplier.HonorTime = true;
            int tod = (int)pick.Time;
            if (tod == _lastTod) { SailingConditionsApplier.ApplyWindSea(_runner, c); return; }   // sun solve only when the pill changes
            _lastTod = tod;
            SailingConditionsApplier.Apply(_runner, c);
        }

        // ------------------------------------------------------------------ preview / camera
        public void PreviewBoat(int index)
        {
            if (index < 0 || index >= _boats.Count) return;
            _pendingBoat = index; _swapAt = Time.unscaledTime + 0.35f;
        }

        public void PreviewLivery(int index) { }   // no sail / hull colour switch exists in the project (SailLivery is a fixed per-class texture)

        public void SetCameraShot(HelmCameraShot shot) { if (_cam != null) _cam.SetShot(shot); }

        void Update()
        {
            if (_pendingBoat < 0 || Time.unscaledTime < _swapAt) return;
            int i = _pendingBoat; _pendingBoat = -1;
            try { _swap?.Invoke(_boatHost[i]); }
            catch (Exception e) { if (!_swapFailLogged) { _swapFailLogged = true; Debug.LogError("HelmBackend: live boat swap failed: " + e); } }
        }

        // ------------------------------------------------------------------ launch / settings
        public void Launch(HelmLaunch pick)
        {
            Pick = pick;
            if (pick.Boat < 0 || pick.Boat >= _boats.Count || pick.Venue < 0 || pick.Venue >= _venues.Count) return;
            var c = ConditionsFor(pick);
            SailingSession.Conditions = c; SailingConditionsApplier.HonorTime = true;
            var boat = _hostBoats[_boatHost[pick.Boat]]; var venue = _hostVenues[_venueHost[pick.Venue]];
            SailingSession.Boat = boat; SailingSession.Venue = venue;
            PlayerPrefs.Save();
            if (_cam != null) _cam.Release();
            _sail?.Invoke(boat, venue, TierKeys[Mathf.Clamp(GraphicsTier, 0, TierKeys.Length - 1)], PlayerPrefs.GetString(Store + "look", "") == "stylized" ? "stylized" : "default");
        }

        public int GraphicsTier
        {
            get
            {
                string g = PlayerPrefs.GetString(QualityKey, SailingSimUIHost.DeviceGfx());
                int i = Array.IndexOf(TierKeys, g); return i < 0 ? 1 : i;
            }
            set { PlayerPrefs.SetString(QualityKey, TierKeys[Mathf.Clamp(value, 0, TierKeys.Length - 1)]); PlayerPrefs.Save(); }
        }

        public float MasterVolume { get => SailingSettings.MasterVolume; set => SailingSettings.MasterVolume = value; }

        // no steering-invert hook exists in the sim input; the choice is stored for when one does
        public bool InvertSteer
        {
            get => PlayerPrefs.GetInt(Store + "invsteer", 0) == 1;
            set { PlayerPrefs.SetInt(Store + "invsteer", value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
