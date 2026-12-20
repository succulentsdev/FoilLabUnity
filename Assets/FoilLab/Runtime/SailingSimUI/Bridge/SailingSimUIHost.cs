// SailingSimUIHost.cs - ZERO-SETUP bootstrap. On every scene that contains a SimRunner it replaces the old UI Toolkit
// menu / HUD with SailingSim.UI, building all data in code from the sim's own boat classes and the game's lakes:
//   fresh start  -> foil-lab's start menu (title screen, Where, Boat + Graphics + Look; Sail reloads into the game)
//   in game      -> instrument HUD + pause overlay (Esc), with Change Boat/Venue returning to the menu
// The old panels stay available as developer tools: F2 shows / hides them. Nothing to configure.
using System.Collections.Generic;
using FoilLab;
using FoilLab.Sim;
using SailingSim.UI.Helm;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SailingSim.UI.Bridge
{
    public sealed class SailingSimUIHost : MonoBehaviour
    {
        // AfterSceneLoad fires once per Play session, but Sail and Change Boat/Venue reload the scene, so the host also
        // boots on every later scene load (else the game scene came up with the old UI Toolkit panels and no HUD).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHooks() => SceneManager.sceneLoaded -= OnSceneLoaded;   // domain reload may be off

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded; SceneManager.sceneLoaded += OnSceneLoaded;
            Boot();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Boot();

        /// <summary>FOILLAB_UI_LEGACY=1 keeps the old SiteMenu / FleetStage / WorldMapStage start menu.</summary>
        static bool Legacy => System.Environment.GetEnvironmentVariable("FOILLAB_UI_LEGACY") == "1";

        /// <summary>True while the Helm menu is up OVER the live world: FoilLabLaunch.InGame is true (so the venue, water, terrain and boat are
        /// built behind the menu instead of staying deferred) but the host builds the menu, not the sailing HUD.</summary>
        public static bool MenuMode;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetMenuMode() { MenuMode = false; }

        // ------------------------------------------------------------------ v1.0 scope
        // The boats and venues players see. The rest stay in the project: Test / Look-Dev mode and FOILLAB_FULL_FLEET=1 show everything,
        // and the hidden venues read "Coming soon" in the venue list.
        internal static readonly HashSet<string> ShipBoats = new HashSet<string> { "hobie16", "corsairF27", "nacra17", "ilca", "ac75" };
        internal static readonly HashSet<string> ShipVenues = new HashSet<string> { "sandiego", "cda", "garda", "goldengate", "r2ak", "ocean" };
        internal static bool FullFleet => FoilLabLaunch.TestMode || System.Environment.GetEnvironmentVariable("FOILLAB_FULL_FLEET") == "1";


        // A fresh start boots the Helm menu over the last-picked venue (San Diego by default): the launch state is set BEFORE the scene's
        // views wake, so their DeferWorldForMenu gates stay open. Skipped for the legacy menu, batch / shot tools and tests that set their own.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void PrimeLiveMenuWorld()
        {
            if (FoilLabLaunch.InGame || Legacy || Application.isBatchMode) return;
            if (SceneManager.GetActiveScene().name != "FoilLab") return;   // only the game scene: LookDev / test scenes set up their own launch state
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("FOILLAB_SHOT_LAKE")) || !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("FOILLAB_SHOT_MAP"))) return;
            string gfx = PlayerPrefs.GetString(QualityKey, DeviceGfx());
            if (gfx != "ultra" && gfx != "high" && gfx != "mobile") gfx = DeviceGfx();
            MenuMode = true;
            FoilLabLaunch.InGame = true; FoilLabLaunch.TestMode = false; FoilLabLaunch.Game = "lake"; FoilLabLaunch.Map = null;
            FoilLabLaunch.Lake = PlayerPrefs.GetString(Store + "lake", "sandiego"); FoilLabLaunch.Boat = PlayerPrefs.GetString(Store + "boat", "hobie16");
            if (!FullFleet && !ShipBoats.Contains(FoilLabLaunch.Boat)) FoilLabLaunch.Boat = "hobie16";   // a saved pick from before the v1.0 trim
            if (!FullFleet && !ShipVenues.Contains(FoilLabLaunch.Lake)) FoilLabLaunch.Lake = "sandiego";
            FoilLabLaunch.Gfx = gfx; FoilLabLaunch.Look = gfx == "mobile" || PlayerPrefs.GetString(Store + "look", "") != "stylized" ? "default" : "stylized";
        }

        static void Boot()
        {
            if (FindFirstObjectByType<SailingSimUIHost>() != null) return;
            var runner = FindFirstObjectByType<SimRunner>();
            if (runner == null) return;
            var go = new GameObject("SailingSimUI");
            go.AddComponent<SailingSimUIHost>().Begin(runner);
        }

        // same keys / values as FoilLabMenu so both UIs share the player's saved picks
        const string Store = "foillab.menu.", QualityKey = "foillab.quality";

        struct BoatInfo { public float kt, agility, stability, difficulty; public int crew; public bool foils; public string blurb; }
        static readonly Dictionary<string, BoatInfo> Info = new Dictionary<string, BoatInfo>
        {
            ["hobie"]      = new BoatInfo { kt = 25, crew = 2, agility = 7.5f, stability = 4.5f, difficulty = 6.0f, foils = true,  blurb = "The lab's home boat: a Hobie cat on hydrofoils. Bear away, sheet in and feel it lift." },
            ["hobie16"]    = new BoatInfo { kt = 18, crew = 2, agility = 6.0f, stability = 5.5f, difficulty = 4.0f, foils = false, blurb = "The classic beach cat. Forgiving, fun and fast enough to fly a hull." },
            ["corsairF27"] = new BoatInfo { kt = 22, crew = 3, agility = 5.0f, stability = 6.5f, difficulty = 4.5f, foils = false, blurb = "A stable folding trimaran - big power, calm manners." },
            ["nacra17"]    = new BoatInfo { kt = 30, crew = 2, agility = 7.0f, stability = 4.5f, difficulty = 8.0f, foils = true,  blurb = "Olympic foiling catamaran. Stay on the foils and the speed is addictive." },
            ["ilca"]       = new BoatInfo { kt = 11, crew = 1, agility = 6.5f, stability = 6.5f, difficulty = 3.0f, foils = false, blurb = "The honest single-hander. Hike hard and learn what trim really feels like." },
            ["49er"]       = new BoatInfo { kt = 22, crew = 2, agility = 7.5f, stability = 3.5f, difficulty = 7.0f, foils = false, blurb = "Twin-trapeze skiff. Fast, wet and unforgiving - every gust is a decision." },
            ["skiff18"]    = new BoatInfo { kt = 24, crew = 3, agility = 7.0f, stability = 3.0f, difficulty = 8.0f, foils = false, blurb = "Enormous sail area on a tiny hull. Pure adrenaline." },
            ["moth"] = new BoatInfo { kt = 35, crew = 1, agility = 9.0f, stability = 2.5f, difficulty = 9.5f, foils = true,  blurb = "A 3.4 m singlehanded foiler: a bow wand flies the main foil; twitchy, fast, unforgiving." },
            ["persico69f"] = new BoatInfo { kt = 38, crew = 5, agility = 5.0f, stability = 5.0f, difficulty = 8.5f, foils = true,  blurb = "A foiling monohull-style racer: huge loads, huge rewards." },
            ["imoca"]      = new BoatInfo { kt = 35, crew = 1, agility = 3.0f, stability = 6.5f, difficulty = 8.0f, foils = true,  blurb = "The ocean-racing foiler: powerful, heavy and built to go the distance." },
            ["gitana17"]   = new BoatInfo { kt = 45, crew = 5, agility = 3.5f, stability = 5.5f, difficulty = 9.0f, foils = true,  blurb = "A flying Ultim trimaran that treats wind like a launch ramp." },
            ["ac75"]       = new BoatInfo { kt = 50, crew = 8, agility = 4.5f, stability = 4.5f, difficulty = 9.5f, foils = true,  blurb = "America's Cup foiling monohull. Wingsail, canting foils, no margin for error." },
            ["ac40"]       = new BoatInfo { kt = 45, crew = 5, agility = 5.5f, stability = 5.0f, difficulty = 9.0f, foils = true,  blurb = "One-design match racer that sits on its foils at twice the wind speed." },
            ["ac50"]       = new BoatInfo { kt = 42, crew = 6, agility = 5.5f, stability = 5.0f, difficulty = 9.0f, foils = true,  blurb = "Rigid-wing Cup catamaran, the speed benchmark of its day." },
            ["f50"]        = new BoatInfo { kt = 50, crew = 5, agility = 5.0f, stability = 4.0f, difficulty = 9.5f, foils = true,  blurb = "SailGP's wingsail 50 footer - precision or consequences." },
            ["ac72"]       = new BoatInfo { kt = 44, crew = 11, agility = 4.0f, stability = 5.0f, difficulty = 9.0f, foils = true,  blurb = "The giant wingsail cat that proved big boats could fly." },
            ["jclass"]     = new BoatInfo { kt = 14, crew = 30, agility = 2.0f, stability = 8.5f, difficulty = 6.0f, foils = false, blurb = "A 1930s J-Class: pure grace, huge momentum, no foils at all." },
        };

        // id, name, location (FoilLabMenu.Lakes) + a sensible default for each
        static readonly (string id, string name, string loc, VenueDifficulty d, WindProfile w, float kt, float wave, Color water, Color sky)[] Lakes =
        {
            ("cda", "Lake Coeur d'Alene", "Idaho, home water", VenueDifficulty.Easy, WindProfile.Moderate, 15, 0.6f, new Color(0.05f, 0.28f, 0.40f), new Color(0.55f, 0.74f, 0.92f)),
            ("tahoe", "Lake Tahoe", "Tahoe City", VenueDifficulty.Medium, WindProfile.Fresh, 16, 0.6f, new Color(0.03f, 0.25f, 0.45f), new Color(0.50f, 0.72f, 0.95f)),
            ("sfbay", "SF Bay", "Berkeley Circle", VenueDifficulty.Hard, WindProfile.Fresh, 20, 0.9f, new Color(0.05f, 0.24f, 0.34f), new Color(0.55f, 0.68f, 0.84f)),
            ("garda", "Lake Garda", "Riva / Torbole", VenueDifficulty.Easy, WindProfile.Moderate, 12, 0.3f, new Color(0.05f, 0.35f, 0.45f), new Color(0.60f, 0.80f, 0.94f)),
            ("hoodriver", "Columbia Gorge", "Cascade Locks", VenueDifficulty.Hard, WindProfile.Gusty, 22, 0.7f, new Color(0.05f, 0.27f, 0.33f), new Color(0.58f, 0.72f, 0.85f)),
            ("ocean", "Open Ocean", "Pacific swell", VenueDifficulty.Hard, WindProfile.Fresh, 18, 1.8f, new Color(0.02f, 0.18f, 0.32f), new Color(0.50f, 0.66f, 0.84f)),
            ("sydney", "Sydney Harbour", "Opera House & Bridge", VenueDifficulty.Medium, WindProfile.Shifty, 14, 0.4f, new Color(0.04f, 0.30f, 0.40f), new Color(0.60f, 0.78f, 0.95f)),
            ("goldengate", "San Francisco Bay", "Golden Gate", VenueDifficulty.Hard, WindProfile.Fresh, 22, 1.0f, new Color(0.04f, 0.22f, 0.32f), new Color(0.62f, 0.70f, 0.82f)),
            ("r2ak", "Race to Alaska", "Port Townsend to Ketchikan", VenueDifficulty.Hard, WindProfile.Shifty, 14, 0.8f, new Color(0.04f, 0.22f, 0.28f), new Color(0.58f, 0.68f, 0.78f)),
            ("sandiego", "San Diego Bay", "Coronado Bridge & Point Loma", VenueDifficulty.Easy, WindProfile.Moderate, 15, 0.4f, new Color(0.03f, 0.27f, 0.36f), new Color(0.62f, 0.78f, 0.94f)),
            ("auckland", "Waitematā Harbour", "Rangitoto Channel", VenueDifficulty.Hard, WindProfile.Fresh, 18, 0.7f, new Color(0.04f, 0.26f, 0.30f), new Color(0.56f, 0.72f, 0.90f)),
            ("newport", "Newport Harbor", "East Passage", VenueDifficulty.Medium, WindProfile.Moderate, 15, 0.6f, new Color(0.04f, 0.22f, 0.30f), new Color(0.60f, 0.72f, 0.86f)),
            ("solent", "The Solent", "Cowes", VenueDifficulty.Medium, WindProfile.Shifty, 16, 0.7f, new Color(0.06f, 0.24f, 0.28f), new Color(0.62f, 0.70f, 0.80f)),
            ("kiel", "Kiel Fjord", "Kieler Woche", VenueDifficulty.Medium, WindProfile.Gusty, 16, 0.5f, new Color(0.04f, 0.20f, 0.30f), new Color(0.60f, 0.70f, 0.82f)),
        };

        // FoilLabMenu.Maps (Fantasy Voyages): id, name, subtitle, water tint, sky tint
        static readonly (string id, string name, string sub, Color water, Color sky)[] Maps =
        {
            ("dreaming-river", "The Dreaming River", "All ten worlds on one endless river", new Color(0.10f, 0.20f, 0.45f), new Color(0.75f, 0.60f, 0.90f)),
            ("bioluminescent-trench", "Bioluminescent Night Trench", "Fantasy", new Color(0.00f, 0.25f, 0.35f), new Color(0.03f, 0.05f, 0.18f)),
            ("sunken-megacity", "Sunken Megacity", "Fantasy", new Color(0.02f, 0.25f, 0.30f), new Color(0.30f, 0.55f, 0.60f)),
            ("cloud-sea", "Cloud Sea / Sky Islands", "Fantasy", new Color(0.55f, 0.70f, 0.90f), new Color(0.85f, 0.90f, 1.00f)),
            ("volcanic-caldera", "Volcanic Caldera", "Fantasy", new Color(0.30f, 0.10f, 0.08f), new Color(0.55f, 0.25f, 0.15f)),
            ("antarctic-labyrinth", "Antarctic Iceberg Labyrinth", "Fantasy", new Color(0.10f, 0.35f, 0.50f), new Color(0.75f, 0.88f, 0.97f)),
            ("flooded-canopy", "The Flooded Canopy", "Psychedelic", new Color(0.05f, 0.35f, 0.25f), new Color(0.50f, 0.85f, 0.55f)),
            ("prismatic-salt-flats", "The Prismatic Salt Flats", "Psychedelic", new Color(0.55f, 0.45f, 0.75f), new Color(0.95f, 0.75f, 0.85f)),
            ("astral-coral-reverie", "The Astral Coral Reverie", "Psychedelic", new Color(0.35f, 0.10f, 0.50f), new Color(0.20f, 0.10f, 0.40f)),
            ("clockwork-lotus", "The Clockwork Lotus Sanctuary", "Psychedelic", new Color(0.50f, 0.35f, 0.10f), new Color(0.90f, 0.75f, 0.45f)),
            ("chromatic-mirage", "The Chromatic Mirage Canyon", "Psychedelic", new Color(0.60f, 0.25f, 0.35f), new Color(0.95f, 0.60f, 0.40f)),
        };

        SimRunner _runner; FoilLabHudAdapter _adapter;
        BoatProfileSO[] _boats; VenueProfileSO[] _venues;
        bool _dev; bool _pendingApply, _swapping;
        int _hidePass; float _bootAt, _timeReapplyAt = -1f;   // old-UI sweeps at +0.5 / 2 / 5 s after boot; one sun re-apply once the venue profile has set the clock
        static readonly float[] HidePasses = { 0.5f, 2f, 5f };
        HelmMenu _helm; HelmVenueScreen _venueScreen;
        FleetStage _gameFleet;

        // ------------------------------------------------------------------ boot
        void Begin(SimRunner runner)
        {
            _runner = runner; _bootAt = Time.unscaledTime;
            var oldMenu = FindFirstObjectByType<FoilLabMenu>(FindObjectsInactive.Include);
            if (oldMenu != null) oldMenu.enabled = false;           // OnDisable also un-pauses the sim

            BuildData();
            string boat = FoilLabLaunch.InGame ? FoilLabLaunch.Boat : PlayerPrefs.GetString(Store + "boat", "hobie");
            bool fantasy = FoilLabLaunch.InGame ? FoilLabLaunch.Game == "fantasy" : PlayerPrefs.GetString(Store + "game", "lake") == "fantasy";
            string lake = fantasy ? (FoilLabLaunch.InGame ? FoilLabLaunch.Map : PlayerPrefs.GetString(Store + "map", ""))
                                  : (FoilLabLaunch.InGame ? FoilLabLaunch.Lake : PlayerPrefs.GetString(Store + "lake", "cda"));
            SailingSession.Boat = Find(_boats, b => b.id == boat) ?? Find(_boats, b => b.id == "hobie16") ?? _boats[0];
            var venue = Find(_venues, v => v.id == lake && v.isFantasy == fantasy);
            if (venue == null || !venue.available) venue = _venues[0];
            if (SailingSession.Venue == null) SailingSession.Conditions = venue.DefaultConditions;
            SailingSession.Venue = venue;

            _runner.Rebuilt += OnRebuilt;
            if (FoilLabLaunch.InGame && !MenuMode) BuildGame(); else BuildMenu();
            HideOldUi();
        }

        void OnDestroy()
        {
            if (_runner != null) _runner.Rebuilt -= OnRebuilt;
            if (_helm != null) _helm.Close();
            if (_toastSink != null && FoilLab.GameToast.Sink == _toastSink) FoilLab.GameToast.Sink = null;
        }

        void OnRebuilt()
        {
            // a new boat / reset keeps the chosen wind and sea; a live boat swap keeps the boat's own heading, and Test Mode has its own sea slider
            if (!_swapping && !SkylineCapture.Placing && !FoilLabLaunch.TestMode && (FoilLabLaunch.Game != "fantasy" || !FoilLabLaunch.InGame)) SailingConditionsApplier.Apply(_runner, SailingSession.Conditions);
            HideOldUi();   // a rebuilt boat / venue can bring views that spawn their own Toolkit documents
            if (_adapter != null && _runner.Sim != null) _adapter.HasFoils = Info.TryGetValue(_runner.Sim.Boat.Id, out var i) ? i.foils : true;
        }

        // the start menu: foil-lab's title screen and two-step setup (SiteMenu), over the 3D boat row and the world map
        void BuildMenu()
        {
            // the game's camera rig stays off under the menu: it locks the cursor for mouse look, which swallows every click
            var rig = FindFirstObjectByType<CameraRig>();
            if (rig != null) rig.enabled = false;
            UnityEngine.Cursor.lockState = CursorLockMode.None; UnityEngine.Cursor.visible = true;
            if (!Legacy && MenuMode) { BuildHelm(); return; }
            var fleet = gameObject.AddComponent<FleetStage>();
            var entries = MakeFleetEntries();
            fleet.Begin(entries);
            var map = gameObject.AddComponent<WorldMapStage>();

            string device = DeviceGfx();
            var start = new SiteMenu.Picks
            {
                Game = PlayerPrefs.GetString(Store + "game", "lake") == "fantasy" ? "fantasy" : "lake",
                Boat = Mathf.Max(0, System.Array.FindIndex(_boats, b => b.id == PlayerPrefs.GetString(Store + "boat", "hobie"))),
                Lake = IndexOf(v => !v.isFantasy && v.id == PlayerPrefs.GetString(Store + "lake", "cda"), v => !v.isFantasy),
                Map = IndexOf(v => v.isFantasy && v.id == PlayerPrefs.GetString(Store + "map", ""), v => v.isFantasy),
                Gfx = PlayerPrefs.GetString(QualityKey, device),
                Look = PlayerPrefs.GetString(Store + "look", "") == "stylized" ? "stylized" : "default",
                Sailed = PlayerPrefs.HasKey(Store + "game"),
            };
            if (start.Gfx != "ultra" && start.Gfx != "high" && start.Gfx != "mobile") start.Gfx = device;
            SiteMenu.Create(_boats, entries, _venues, fleet, map, start, device, p => Sail(_boats[p.Boat], _venues[p.Game == "fantasy" ? p.Map : p.Lake], p.Gfx, p.Look),
                p => SailTest(_boats[p.Boat], p.Gfx, p.Look));
        }

        // the Helm menu: glass screens over the LIVE boat on the live water, an orbit camera, and a backend that derives everything from the sim
        void BuildHelm()
        {
            var cam = gameObject.AddComponent<MenuOrbitCamera>(); cam.Begin(_runner);
            var be = gameObject.AddComponent<HelmBackend>();
            be.Init(_runner, cam, _boats, _venues, Sail, i => SwapBoat(i));
            SailingConditionsApplier.HonorTime = true;
            be.PreviewConditions(be.Pick);
            be.PreviewBoat(be.Pick.Boat);
            _timeReapplyAt = Time.unscaledTime + 1.5f;
            _helm = HelmMenu.Create(be, HelmScreen);
        }

        // The menu calls this lazily once per page and again for every page after a theme change. One venue screen serves Venues AND Conditions
        // per generation: a page asked for twice means the menu rebuilt, so that starts a fresh venue screen.
        bool _askedVenues, _askedConditions;
        IHelmScreen HelmScreen(HelmPage page)
        {
            switch (page)
            {
                case HelmPage.Home: return new HelmHomeScreen();
                case HelmPage.Boats: return new HelmBoatScreen();
                case HelmPage.Venues:
                case HelmPage.Conditions:
                    bool again = page == HelmPage.Venues ? _askedVenues : _askedConditions;
                    if (again || _venueScreen == null) { _venueScreen = new HelmVenueScreen(); _askedVenues = _askedConditions = false; }
                    if (page == HelmPage.Venues) _askedVenues = true; else _askedConditions = true;
                    return _venueScreen;
                default: return new HelmSettingsScreen();
            }
        }

        FleetEntry[] MakeFleetEntries()
        {
            var entries = new FleetEntry[_boats.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var p = BoatClasses.Create(_boats[i].id);
                entries[i] = new FleetEntry { Id = _boats[i].id, Name = p.Name, Sub = p.Sub, Loa = (float)p.Hull.Length, Beam = (float)p.Hull.BeamOverall };
            }
            return entries;
        }

        // quality.js detectTier: phones and small machines get Lite, the rest Firewatch
        internal static string DeviceGfx() => Screen.width < 820 || SystemInfo.processorCount <= 4 ? "mobile" : "high";

        int IndexOf(System.Predicate<VenueProfileSO> want, System.Predicate<VenueProfileSO> fallback)
        {
            int i = System.Array.FindIndex(_venues, want);
            return i >= 0 ? i : System.Array.FindIndex(_venues, fallback);
        }

        void BuildGame()
        {
            bool test = FoilLabLaunch.TestMode;
            if (!test && (FoilLabLaunch.Game != "fantasy" || !FoilLabLaunch.InGame)) SailingConditionsApplier.Apply(_runner, SailingSession.Conditions);
            _adapter = gameObject.AddComponent<FoilLabHudAdapter>(); _adapter.Bind(_runner);
            OnRebuilt();
            var pauseGo = new GameObject("Pause"); pauseGo.transform.SetParent(transform, false);
            var pause = pauseGo.AddComponent<PauseMenuController>();
            pause.RestartOverride = RestartSession;
            if (FoilLabLaunch.Game != "fantasy") pause.RaceVsAiOverride = FoilLab.AiRaceController.ShowSetup;
            pause.ChangeBoatVenueOverride = () => { MenuMode = !Legacy; FoilLabLaunch.InGame = MenuMode; FoilLabLaunch.TestMode = false; FoilLabBakedStream.ClearCache(); LoadingScreen.Show("Back to the dock", "Boats and venues", () => SceneManager.LoadScene(GameScene)); };

            // the boat carousel in the pause overlay (Normal and Test Mode alike): the menu's own row, picking swaps the live boat in place
            _gameFleet = gameObject.AddComponent<FleetStage>();
            var entries = MakeFleetEntries();
            _gameFleet.Begin(entries); _gameFleet.DropWhenHidden = true;
            pause.UseCarousel(_gameFleet, entries, CurrentBoatIndex, SwapBoat, test);
            pause.ModeSwitchOverride = SwitchMode;
            if (test) LookDevMode.Begin(_runner);

            // foil-lab's in-game HUD (SiteHud): the bottom-left dock (Menu, camera, telemetry), the right-side control
            // panel, the foil switcher, the demo card and the toasts. The older SailingHUDController stays in the
            // project but is no longer built here.
            var siteHost = _siteHost = gameObject.AddComponent<SiteHudHost>();
            siteHost.Begin(_runner, pause, transform);

            // the wind compass: point-of-sail ring on the apparent wind, true wind chevron, AWA readout and the one cue to act on
            // (not in the look-dev sandbox)
            if (!test) WindCompass.Create(transform, ReadWind);

            // race and time-trial messages (start, OCS, splits, new best, finish) go to the live HUD's toast
            var siteHud = GetComponentInChildren<SiteHud>(true) ?? FindFirstObjectByType<SiteHud>(FindObjectsInactive.Include);
            if (siteHud != null) FoilLab.GameToast.Sink = _toastSink = siteHud.Toast;

            // the menu's "Race vs AI": straight into the race setup once on the water
            if (SailingSession.RaceOnLaunch)
            {
                SailingSession.RaceOnLaunch = false;
                if (!test && FoilLabLaunch.Game != "fantasy") FoilLab.AiRaceController.ShowSetup();
            }
            else if (!test) HowToSailCard.ShowFirstTime(transform);   // first time on the water (a race-from-menu start waits for the next sail)
        }

        System.Action<string> _toastSink;

        // P (pad X) autopilot and 1 / 2 / 3 assist level: these used to live in the old FoilLabHud, which the release UI disables
        ManualHelm _keysHelm;
        void GameKeys()
        {
            if (!FoilLabLaunch.InGame || MenuMode || Time.timeScale <= 0f) return;
            if (_dev) return;   // the dev FoilLabHud is on and handles them itself
            if (_keysHelm == null) { _keysHelm = FindFirstObjectByType<ManualHelm>(); if (_keysHelm == null) return; }
            FoilLab.GameHotkeys.Poll(_keysHelm);
        }

        // AirFlowX/Z is the apparent air velocity in the boat frame (+x bow, +z starboard): the apparent wind comes FROM -AirFlow, the true
        // wind from -AirFlow minus the boat's own velocity (U surge, W sway; current ignored)
        WindReading? ReadWind()
        {
            var o = _runner != null && _runner.Sim != null ? _runner.Sim.Out : null;
            if (o == null) return null;
            if (_keysHelm == null) _keysHelm = FindFirstObjectByType<ManualHelm>();
            return new WindReading
            {
                TwaDeg = Mathf.Atan2((float)(-o.AirFlowZ - o.W), (float)(-o.AirFlowX - o.U)) * Mathf.Rad2Deg,
                AwaDeg = Mathf.Atan2((float)-o.AirFlowZ, (float)-o.AirFlowX) * Mathf.Rad2Deg,
                AppKt = (float)(System.Math.Sqrt(o.AirFlowX * o.AirFlowX + o.AirFlowZ * o.AirFlowZ) / SimMath.KT),
                WindKt = (float)o.WindKt, BoatKt = (float)(o.U / SimMath.KT), MainEaseDeg = (float)o.MainEaseDeg, Capsized = o.Capsized,
                TrimByHand = _keysHelm != null && _keysHelm.Manual && _keysHelm.Level != ManualHelm.Assist.Full,
            };
        }

        SiteHudHost _siteHost;

        // Restart without a scene reload (the reload re-processes the whole city). Build() makes a fresh sim and sea on a new clock: Rebuilt resets the
        // camera, crew, deck walk, wetness, conditions and ends a race, and the zeroed sim time makes the water driver clear wake, foam and spray.
        // Test Mode, the fantasy maps and a marina session that boarded another boat keep the reload.
        void RestartSession()
        {
            var marina = PlayerMarina.Instance;
            if (_runner == null || _runner.Sim == null || FoilLabLaunch.TestMode || FoilLabLaunch.Game == "fantasy" || (marina != null && marina.NeedsReload))
            { SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); return; }
            if (marina != null) marina.ResetForRestart();
            if (_siteHost != null) _siteHost.ResetDemo(); else { _runner.StopDemo(); _runner.ResetBoat(); }
            var race = FindFirstObjectByType<R2akRace>(); if (race != null) race.Restart();   // back on the course start pose, clock zero
            var course = FindFirstObjectByType<CourseView>(); if (course != null) course.Restart();
        }

        int CurrentBoatIndex() => _runner != null && _runner.Sim != null ? Mathf.Max(0, System.Array.FindIndex(_boats, b => b.id == _runner.Sim.Boat.Id)) : 0;

        // the pause carousel's pick: the live boat becomes the class (same spot and tack, fresh dynamics) with no scene or venue reload;
        // ClassBoatView builds the new model on demand and frees the old one's meshes and textures. In Test Mode the camera, time and sea stay.
        void SwapBoat(int i)
        {
            if (_runner == null || _runner.Sim == null || i < 0 || i >= _boats.Length || _boats[i].id == _runner.Sim.Boat.Id) return;
            _swapping = true;
            try { _runner.SwapBoatClass(_boats[i].id); }
            finally { _swapping = false; }
            SailingSession.Boat = _boats[i];
            FoilLabLaunch.Boat = _boats[i].id; PlayerPrefs.SetString(Store + "boat", _boats[i].id);   // a Restart or mode switch keeps the new boat
            if (LookDevMode.Instance != null) LookDevMode.Instance.OnBoatSwapped();
        }

        // Normal <-> Test: the other mode needs (or drops) the venue, so it is one scene reload; the boat in use comes along
        void SwitchMode()
        {
            var boat = _runner != null && _runner.Sim != null ? Find(_boats, b => b.id == _runner.Sim.Boat.Id) ?? _boats[0] : _boats[0];
            string gfx = FoilLabLaunch.Gfx ?? DeviceGfx(), look = FoilLabLaunch.Look ?? "default";
            if (!FoilLabLaunch.TestMode) { SailTest(boat, gfx, look); return; }
            bool fan = PlayerPrefs.GetString(Store + "game", "lake") == "fantasy";
            string id = PlayerPrefs.GetString(Store + (fan ? "map" : "lake"), fan ? "" : "cda");
            var venue = Find(_venues, v => v.id == id && v.isFantasy == fan);
            if (venue == null || !venue.available) venue = _venues[0];
            Sail(boat, venue, gfx, look);
        }

        // TEST / LOOK-DEV: the boat on a small patch of live water, no terrain, landmarks, course or venue streaming - just a scene reload
        void SailTest(BoatProfileSO boat, string gfx, string look)
        {
            if (gfx != "ultra" && gfx != "high" && gfx != "mobile") gfx = DeviceGfx();
            PlayerPrefs.SetString(Store + "boat", boat.id); PlayerPrefs.SetString(QualityKey, gfx); PlayerPrefs.Save();   // the venue picks stay for Normal Mode
            MenuMode = false;
            FoilLabLaunch.InGame = true; FoilLabLaunch.TestMode = true; FoilLabLaunch.Game = "lake"; FoilLabLaunch.Boat = boat.id;
            FoilLabLaunch.Lake = "cda"; FoilLabLaunch.Map = null; FoilLabLaunch.Gfx = gfx; FoilLabLaunch.Look = gfx == "mobile" || look != "stylized" ? "default" : "stylized";
            LoadingScreen.Show("Test Mode", boat.DisplayName + "  ·  look-dev water", () => SceneManager.LoadScene(GameScene));
        }

        // Launches and menu round-trips always load the GAME scene. Reloading "the active scene" sent a launch started from LookDev_Sailing
        // back into LookDev, whose LookDevSailingRig forces Test Mode on every load - so every venue launch came up in Test Mode.
        const string GameScenePath = "Assets/FoilLab/Scenes/FoilLab.unity";
        static int GameScene
        {
            get
            {
                int i = SceneUtility.GetBuildIndexByScenePath(GameScenePath);
                return i >= 0 ? i : SceneManager.GetActiveScene().buildIndex;
            }
        }

        // SAIL: the same hand-off FoilLabMenu.Go(true) does - write the picks, reload into the game.
        void Sail(BoatProfileSO boat, VenueProfileSO venue, string gfx, string look)
        {
            if (gfx != "ultra" && gfx != "high" && gfx != "mobile") gfx = DeviceGfx();
            bool fan = venue.isFantasy;
            string lookKey = gfx == "mobile" || look != "stylized" ? "default" : "stylized";
            // the Helm menu already runs this venue live behind it (same graphics tier and look): keep that world instead of reloading the
            // scene, which threw the built city away and built it all again (~10 s and ~2 GB of garbage on San Diego)
            bool inPlace = MenuMode && !Legacy && !fan && FoilLabLaunch.InGame && !FoilLabLaunch.TestMode && FoilLabLaunch.Game == "lake"
                && FoilLabLaunch.Lake == venue.id && FoilLabLaunch.Gfx == gfx && FoilLabLaunch.Look == lookKey && _runner != null && _runner.Sim != null;
            PlayerPrefs.SetString(Store + "boat", boat.id); PlayerPrefs.SetString(Store + "game", fan ? "fantasy" : "lake");
            if (fan) PlayerPrefs.SetString(Store + "map", venue.id); else { PlayerPrefs.SetString(Store + "lake", venue.id); PlayerPrefs.SetString(Store + "map", ""); }
            PlayerPrefs.SetString(QualityKey, gfx); PlayerPrefs.SetString(Store + "look", look == "stylized" ? "stylized" : ""); PlayerPrefs.Save();
            if (inPlace) { SailInPlace(boat); return; }
            MenuMode = false;
            FoilLabLaunch.InGame = true; FoilLabLaunch.TestMode = false; FoilLabLaunch.Game = fan ? "fantasy" : "lake"; FoilLabLaunch.Boat = boat.id;
            if (!fan) FoilLabLaunch.Lake = venue.id; else if (string.IsNullOrEmpty(FoilLabLaunch.Lake)) FoilLabLaunch.Lake = "cda";
            FoilLabLaunch.Map = fan ? venue.id : null; FoilLabLaunch.Gfx = gfx; FoilLabLaunch.Look = gfx == "mobile" || look != "stylized" ? "default" : "stylized";
            string lake = FoilLabLaunch.Lake, map = FoilLabLaunch.Map;
            LoadingScreen.Show(venue.DisplayName, boat.DisplayName, () => FoilLabBakedStream.LoadSceneWithVenue(GameScene, lake, map));
        }

        // Menu -> game on the world the menu already built: the Helm menu closes itself after Launch, so this drops its orbit camera and
        // backend, gives the camera back to CameraRig, swaps in the picked boat if the preview has not, builds the sailing HUD and pause
        // menu (BuildGame, which applies the picked conditions) and restarts the session so the boat starts on the line, clock at zero.
        void SailInPlace(BoatProfileSO boat)
        {
            MenuMode = false;
            FoilLabLaunch.Boat = boat.id;
            int bi = System.Array.FindIndex(_boats, b => b.id == boat.id);
            if (bi >= 0) SwapBoat(bi);   // no-op when the menu's preview already swapped it
            var orbit = GetComponent<MenuOrbitCamera>(); if (orbit != null) { orbit.Release(); Destroy(orbit); }
            var be = GetComponent<HelmBackend>(); if (be != null) Destroy(be);
            _helm = null; _venueScreen = null; _askedVenues = _askedConditions = false; _timeReapplyAt = -1f;
            var rig = FindFirstObjectByType<CameraRig>(); if (rig != null) rig.enabled = true;
            BuildGame();
            RestartSession();
            Debug.Log($"[SailingSimUI] Set Sail on the live {FoilLabLaunch.Lake} world (no scene reload), boat {boat.id}");
        }

        // ------------------------------------------------------------------ data from the game itself
        void BuildData()
        {
            var boats = new List<BoatProfileSO>();
            foreach (var id in BoatClasses.Ids)
            {
                if (!FullFleet && !ShipBoats.Contains(id)) continue;
                var p = BoatClasses.Create(id);
                Info.TryGetValue(id, out var i);
                if (i.kt <= 0) i = new BoatInfo { kt = 20, crew = 2, agility = 5, stability = 5, difficulty = 5, foils = true, blurb = p.Sub };
                float len = Mathf.Max(3.5f, (float)p.Hull.Length);
                var b = ScriptableObject.CreateInstance<BoatProfileSO>();
                b.name = id; b.id = id; b.displayName = p.Name; b.className = p.Sub; b.description = i.blurb;
                b.topSpeedKnots = i.kt; b.topSpeed = Mathf.Clamp(i.kt / 5f, 1f, 10f);
                b.agility = i.agility; b.stability = i.stability; b.difficulty = i.difficulty;
                b.crew = i.crew; b.hasFoils = i.foils; b.lengthMeters = len;
                b.cameraDistance = Mathf.Clamp(len * 1.9f + 5f, 9f, 42f);
                b.cameraTargetHeight = Mathf.Clamp(len * 0.16f + 0.6f, 1.2f, 4.5f);
                boats.Add(b);
            }
            boats.Sort((a, c) => a.lengthMeters.CompareTo(c.lengthMeters));   // boatCarousel.js: the row runs smallest to largest
            _boats = boats.ToArray();

            var allTvs = FindObjectsByType<TerrainView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var venues = new List<VenueProfileSO>();
            foreach (var l in Lakes)
            {
                var v = ScriptableObject.CreateInstance<VenueProfileSO>();
                v.name = l.id; v.id = l.id; v.displayName = l.name; v.location = l.loc; v.difficulty = l.d; v.windProfile = l.w;
                v.windKnots = l.kt; v.windDirectionDeg = 100f; v.waveHeightM = l.wave; v.timeOfDay = 14f;
                v.waterColor = l.water; v.skyColor = l.sky;
                bool hasLake = l.id == "cda";
                if (!hasLake) foreach (var tvItem in allTvs) if (tvItem.HasLake(l.id)) { hasLake = true; break; }
                v.available = hasLake && (FullFleet || ShipVenues.Contains(l.id));
                foreach (var loc in FoilLabLocations.All)
                    if (loc.Id == l.id) { v.hasGeo = true; v.latitude = (float)loc.Lat; v.longitude = (float)loc.Lon; v.mapSub = loc.Sub; break; }   // only lakes with baked ground in this port can be sailed
                venues.Add(v);
            }
            var fv = FindFirstObjectByType<FantasyMapView>(FindObjectsInactive.Include);
            foreach (var m in Maps)
            {
                var v = ScriptableObject.CreateInstance<VenueProfileSO>();
                v.name = m.id; v.id = m.id; v.displayName = m.name; v.location = m.sub; v.isFantasy = true;
                v.difficulty = VenueDifficulty.Medium; v.windProfile = WindProfile.Moderate; v.windKnots = 12; v.windDirectionDeg = 100f; v.waveHeightM = 0.5f; v.timeOfDay = 14f;
                v.waterColor = m.water; v.skyColor = m.sky; v.extraTags.Add(m.sub == "Psychedelic" ? "Psychedelic" : "Fantasy");
                v.available = fv != null && fv.HasMap(m.id);
                venues.Add(v);
            }
            _venues = venues.ToArray();
        }

        static T Find<T>(T[] a, System.Predicate<T> f) where T : class { foreach (var x in a) if (f(x)) return x; return null; }

        // ------------------------------------------------------------------ old UI Toolkit panels
        void Update()
        {
            // old-UI sweeps run a few times right after boot (late-spawned documents), on every Rebuilt and every scene load (a new host boots) - never on a timer
            if (_hidePass < HidePasses.Length && Time.unscaledTime - _bootAt >= HidePasses[_hidePass]) { _hidePass++; HideOldUi(); }
            // the venue profile sets the sim clock shortly after the scene loads; put the picked time of day back once
            if (_timeReapplyAt > 0f && Time.unscaledTime >= _timeReapplyAt) { _timeReapplyAt = -1f; SailingConditionsApplier.Apply(_runner, SailingSession.Conditions); }
            GameKeys();
        }

        /// <summary>The old Toolkit documents (panel, HUD readout, telemetry, menu leftovers) are hidden and their components disabled; the dev ones come back with _dev.</summary>
        void HideOldUi()
        {
            foreach (var w in FindObjectsByType<WaterStyleControls>(FindObjectsInactive.Include, FindObjectsSortMode.None)) w.enabled = _dev;   // IMGUI look-preset bar
            foreach (var d in FindObjectsByType<BoatDebugHud>(FindObjectsInactive.Include, FindObjectsSortMode.None)) d.enabled = _dev;
            foreach (var h in FindObjectsByType<FoilLabHud>(FindObjectsInactive.Include, FindObjectsSortMode.None)) h.enabled = _dev;
            foreach (var t in FindObjectsByType<FoilLabTelemetry>(FindObjectsInactive.Include, FindObjectsSortMode.None)) t.enabled = _dev;
            var oldMenu = FindFirstObjectByType<FoilLabMenu>(FindObjectsInactive.Include);
            var menuDoc = oldMenu != null ? oldMenu.GetComponent<UIDocument>() : null;
            foreach (var d in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                var root = d.rootVisualElement; if (root == null) continue;
                bool hide = !_dev || d == menuDoc || FoilLabLaunch.InGame == false;
                root.style.display = hide ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }
    }
}
