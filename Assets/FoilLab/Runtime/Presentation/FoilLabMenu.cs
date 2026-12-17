// FoilLabMenu.cs — menu.js in UI Toolkit, built in code on its own UIDocument. A fresh start opens the title screen
// (Lake Sim | Fantasy Voyages) and the shared setup screen (Boat, Lake, Graphics, Sail) with the sim paused behind it.
// Sail stores the picks in FoilLabLaunch (the web's address: ?boat= &lake= &quality=) and in PlayerPrefs (the web's
// localStorage 'foillab.menu' and the quality choice), then reloads the scene, as the web reloads the page; a reload
// with picks goes straight in. In game a Menu button (and M) opens the side panel with the same picks plus Fine-tune
// graphics and Back to title; Esc closes it. Boat switches in place (the panel's class swap); Lake and Graphics reload
// (they are baked in at start: EnvironmentView reads FoilLabLaunch.Gfx in Awake). Only Coeur d'Alene and the web's
// boats exist in this port yet; lakes and fantasy maps are listed, and enabled once their data is wired in the Inspector.
// Menu art: unity/FoilLab/Assets/FoilLab/Resources/FoilLabMenu/*.jpg (copied from assets/menu).
// Setup: a second UIDocument (Sort Order above the panel's) sharing the Panel Settings asset, then this component.
using System;
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace FoilLab
{
    /// <summary>What the web keeps in the address: survives the scene reload that Sail, a Lake or a Graphics change does.</summary>
    public static class FoilLabLaunch
    {
        public static bool InGame;
        /// <summary>True while on the opaque start menu before the player clicks Sail: heavy gameplay scene views defer initialization until InGame reloads.</summary>
        public static bool DeferWorldForMenu => !InGame;
        /// <summary>Test / Look-Dev sandbox (InGame too): a bare water patch, the boat and the sky, no terrain, landmarks, buoys, course or venue streaming.</summary>
        public static bool TestMode;
        public static string Game = "lake", Boat = "hobie", Lake = "cda", Gfx, Map, Look = "default";   // Look: "default" | "stylized" (quality.js readStyle)
        // Each Play / app start begins at the title screen. Without this the flags below outlive the session (Enter Play Mode
        // without a domain reload, or a script reload) and the game boots straight into sailing. Scene reloads inside a session keep them.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetForNewSession() { InGame = false; TestMode = false; Game = "lake"; Boat = "hobie"; Lake = "cda"; Gfx = null; Map = null; Look = "default"; }
        // Map: a fantasy map id (index.js FANTASY_IDS, or "dreaming-river") or null;  Gfx: "ultra" | "high" | "mobile" | null (scene default)
    }

    [RequireComponent(typeof(UIDocument))]
    public sealed class FoilLabMenu : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [SerializeField] FoilLabPanel panel;
        [SerializeField] FoilLabGraphicsPanel graphics;
        [Tooltip("Open the title screen on a fresh start (the web's bare address). Off: straight into the sim.")]
        [SerializeField] bool titleOnStart = true;

        public static bool Present { get; private set; }

        const string Store = "foillab.menu.", QualityKey = "foillab.quality";
        // menu.js GAMES / LAKE_SUB / GFX; areas.js names; the lakes this port has baked
        static readonly (string id, string name, string sub, string img)[] Games =
        {
            ("lake", "Lake Sim", "Coeur d'Alene, more lakes, three harbours and the open ocean, in the Firewatch look.", "lake-cda"),
            ("fantasy", "Fantasy Voyages", "Ten impossible seas, and one river through them all.", "fantasy-cover"),
        };
        static readonly (string id, string name, string sub)[] Lakes =
        {
            ("cda", "Lake Coeur d'Alene", "Idaho, home water"), ("tahoe", "Lake Tahoe", "Tahoe City"), ("sfbay", "SF Bay", "Berkeley Circle"),
            ("garda", "Lake Garda", "Riva / Torbole"), ("hoodriver", "Columbia Gorge", "Cascade Locks"),
            ("ocean", "Open Ocean", "Pacific swell"), ("sydney", "Sydney Harbour", "Opera House & Bridge"), ("goldengate", "San Francisco Bay", "Golden Gate"),
            ("r2ak", "Race to Alaska", "Port Townsend → Ketchikan"),
            ("sandiego", "San Diego Bay", "Coronado Bridge & Point Loma"), ("auckland", "Waitematā Harbour", "Auckland, Rangitoto Channel"),
            ("newport", "Newport Harbor", "East Passage, Rhode Island"), ("solent", "The Solent", "Cowes, Isle of Wight"), ("kiel", "Kiel Fjord", "Kieler Woche"),
        };
        static readonly HashSet<string> Baked = new HashSet<string> { "cda" }, BakedMaps = new HashSet<string>();
        // index.js FANTASY_MAPS (id, name, category)
        static readonly (string id, string name, string sub)[] Maps =
        {
            ("dreaming-river", "The Dreaming River", "All ten worlds on one endless river"),
            ("bioluminescent-trench", "Bioluminescent Night Trench", "Fantasy"), ("sunken-megacity", "Sunken Megacity", "Fantasy"), ("cloud-sea", "Cloud Sea / Sky Islands", "Fantasy"),
            ("volcanic-caldera", "Volcanic Caldera", "Fantasy"), ("antarctic-labyrinth", "Antarctic Iceberg Labyrinth", "Fantasy"), ("flooded-canopy", "The Flooded Canopy", "Psychedelic"),
            ("prismatic-salt-flats", "The Prismatic Salt Flats", "Psychedelic"), ("astral-coral-reverie", "The Astral Coral Reverie", "Psychedelic"),
            ("clockwork-lotus", "The Clockwork Lotus Sanctuary", "Psychedelic"), ("chromatic-mirage", "The Chromatic Mirage Canyon", "Psychedelic"),
        };
        // menu.js LOOKS
        static readonly (string id, string name, string sub)[] Looks =
        {
            ("default", "Default", "The standard look"), ("stylized", "Stylized", "Fantasy maps: painted fog, matte light, art filter"),
        };
        static readonly (string id, string name, string sub)[] Gfx =
        {
            ("ultra", "Ultra", "Desktop / laptop: richest fantasy maps"), ("high", "Firewatch", "Full look: reflections, bloom, sharp shadows"), ("mobile", "Lite", "Same style, lighter on older GPUs and laptops"),
        };

        VisualElement _root, _title, _setup, _sheet, _gear, _overlay;
        string _game, _boat, _lake, _gfx, _map, _look = "default";
        readonly List<Action> _refresh = new List<Action>();

        void OnEnable()
        {
            Present = true;
            _root = GetComponent<UIDocument>().rootVisualElement;
            _root.Clear();
            _root.pickingMode = PickingMode.Ignore;
            _root.style.position = Position.Absolute; _root.style.left = 0; _root.style.right = 0; _root.style.top = 0; _root.style.bottom = 0;
            var tv = FindFirstObjectByType<TerrainView>();
            foreach (var l in Lakes) if (TerrainView.AnyHasLake(l.id)) Baked.Add(l.id);
            var fv = FindFirstObjectByType<FantasyMapView>(FindObjectsInactive.Include);
            if (fv != null) foreach (var m in Maps) if (fv.HasMap(m.id)) BakedMaps.Add(m.id);
            ReadPicks();
            if (FoilLabLaunch.InGame || !titleOnStart) Boot();
            else ShowTitle();
        }

        void OnDisable() { Present = false; if (runner != null) runner.Paused = false; AudioListener.pause = false; }

        // ---- state (menu.js startPicks / sail)
        // quality.js detectTier: a narrow window, at most 4 cores, or a touch device
        static string DeviceGfx() => Screen.width < 820 || SystemInfo.processorCount <= 4 || Application.isMobilePlatform ? "mobile" : "high";
        void ReadPicks()
        {
            if (FoilLabLaunch.InGame) { _game = FoilLabLaunch.Game; _boat = FoilLabLaunch.Boat; _lake = FoilLabLaunch.Lake; _map = FoilLabLaunch.Map; _gfx = FoilLabLaunch.Gfx ?? DeviceGfx(); _look = FoilLabLaunch.Look ?? "default"; return; }
            var mp = PlayerPrefs.GetString(Store + "map", ""); _map = BakedMaps.Contains(mp) ? mp : null;
            _game = PlayerPrefs.GetString(Store + "game", "lake") == "fantasy" && BakedMaps.Count > 0 ? "fantasy" : "lake";
            if (_game == "fantasy" && _map == null) foreach (var m in Maps) if (BakedMaps.Contains(m.id)) { _map = m.id; break; }
            var b = PlayerPrefs.GetString(Store + "boat", "hobie"); _boat = Array.IndexOf(BoatClasses.Ids, b) >= 0 ? b : "hobie";
            var l = PlayerPrefs.GetString(Store + "lake", "cda"); _lake = Baked.Contains(l) ? l : "cda";
            var q = PlayerPrefs.GetString(QualityKey, ""); _gfx = q == "ultra" || q == "high" || q == "mobile" ? q : DeviceGfx();
            _look = PlayerPrefs.GetString(Store + "look", "") == "stylized" ? "stylized" : "default";
        }
        void WriteStore() { PlayerPrefs.SetString(Store + "game", _game); PlayerPrefs.SetString(Store + "boat", _boat); PlayerPrefs.SetString(Store + "lake", _lake); PlayerPrefs.SetString(Store + "map", _map ?? ""); PlayerPrefs.Save(); }
        void Go(bool inGame)
        {
            WriteStore();
            PlayerPrefs.SetString(QualityKey, _gfx); PlayerPrefs.Save();
            FoilLabLaunch.InGame = inGame; FoilLabLaunch.Game = _game; FoilLabLaunch.Boat = _boat; FoilLabLaunch.Lake = _lake; FoilLabLaunch.Map = _game == "fantasy" ? _map : null; FoilLabLaunch.Gfx = _gfx; FoilLabLaunch.Look = _gfx == "mobile" ? "default" : _look;
            PlayerPrefs.SetString(Store + "look", _look == "stylized" ? "stylized" : ""); PlayerPrefs.Save();
            if (inGame) FoilLabBakedStream.LoadSceneWithVenue(SceneManager.GetActiveScene().buildIndex, FoilLabLaunch.Lake, FoilLabLaunch.Map);
            else SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        // ---- title + setup (menu.js showTitle)
        void ShowTitle()
        {
            if (runner != null) runner.Paused = true;
            SetPanelVisible(false);
            _title = MakeScreen(); _root.Add(_title);
            Style(_title, s => { s.alignItems = Align.Center; s.justifyContent = Justify.Center; });
            var brand = new VisualElement(); brand.style.alignItems = Align.Center; brand.style.marginBottom = 22; _title.Add(brand);
            brand.Add(FoilLabPanel.Text("HYDROFOIL SAILING", 11, FoilLabPanel.Dim));
            var logo = FoilLabPanel.Text("Foil Lab<color=#5CC7ED>.</color>", 48, FoilLabPanel.Ink); logo.enableRichText = true; logo.style.unityFontStyleAndWeight = FontStyle.Bold; brand.Add(logo);
            var games = FoilLabPanel.Row(); _title.Add(games);
            Style(games, s => { s.width = new Length(90, LengthUnit.Percent); s.maxWidth = 1120; s.height = new Length(60, LengthUnit.Percent); s.maxHeight = 520; });
            bool last = PlayerPrefs.HasKey(Store + "game");
            foreach (var g in Games)
            {
                var gg = g; bool ready = g.id == "lake" || BakedMaps.Count > 0;
                var card = Card(g.img, () => { if (!ready) return; _game = gg.id; if (_game == "fantasy" && _map == null) foreach (var m in Maps) if (BakedMaps.Contains(m.id)) { _map = m.id; break; } ShowSetup(); }, ready);
                Style(card, s => { s.flexGrow = 1; s.flexBasis = 0; s.marginLeft = 10; s.marginRight = 10; s.SetRadius(22); });
                var text = CardText(card, g.name, ready ? g.sub : "Ten impossible seas. Coming in a free update.", 30, 15);
                var goLbl = FoilLabPanel.Text(!ready ? "Coming soon" : g.id == _game && last ? "Last sailed  ›" : "Play  ›", 14, FoilLabPanel.Ink);
                Style(goLbl, s => { s.marginTop = 8; s.alignSelf = Align.FlexStart; s.backgroundColor = new Color(1, 1, 1, 0.14f); s.SetRadius(18); s.SetPadding(8, 16); });
                text.Add(goLbl);
                games.Add(card);
            }
            var foot = FoilLabPanel.Text("Keyboard or gamepad to steer. Drag or right stick to look around.", 13, FoilLabPanel.Dim); foot.style.marginTop = 18; _title.Add(foot);
            var opts = FoilLabPanel.Row(); opts.style.marginTop = 16; _title.Add(opts);

            foreach (var (label, act) in new (string, Action)[] { ("Settings", OpenSettings), ("Controls", OpenControls), ("Quit", Quit) })
            {
                var b = FoilLabPanel.Btn(label, act);
                Style(b, s => { s.fontSize = 15; s.SetPadding(8, 22); s.marginLeft = 6; s.marginRight = 6; s.SetRadius(18); s.backgroundColor = new Color(1, 1, 1, 0.08f); });
                opts.Add(b);
            }
            var ver = FoilLabPanel.Text("v" + Application.version, 11, FoilLabPanel.Dim);
            Style(ver, s => { s.position = Position.Absolute; s.right = 14; s.bottom = 10; }); _title.Add(ver);

            _setup = MakeScreen(); _setup.style.display = DisplayStyle.None; _root.Add(_setup);
            FocusFirst(_title);
        }

        // ---- setup: three steps (Location, Boat, Graphics) over the chosen water, with a Sail bar that is always there
        static readonly Color Tint = new Color(0.02f, 0.06f, 0.1f);
        string _preview;
        int _step, _boatGroup;
        readonly List<VisualElement> _pages = new List<VisualElement>();
        readonly List<Button> _tabs = new List<Button>();

        static readonly (string id, string name, string blurb, Color tint, string[] boats)[] BoatGroups =
        {
            ("dinghy", "Dinghies & Skiffs", "Light, quick and sailed on the edge of control.", new Color(0.18f, 0.42f, 0.55f), new[] { "ilca", "49er", "skiff18" }),
            ("cats", "Beach & Cruising Multihulls", "Wide, stable and fast on a reach.", new Color(0.62f, 0.40f, 0.16f), new[] { "hobie", "hobie16", "corsairF27" }),
            ("onedesign", "Foiling One-Design & Circuit", "Olympic, SailGP and one-design boats that fly.", new Color(0.22f, 0.52f, 0.36f), new[] { "moth", "nacra17", "persico69f", "f50" }),
            ("ac", "America's Cup", "Wing sails and foils: the fastest boats in the sport.", new Color(0.50f, 0.30f, 0.66f), new[] { "ac40", "ac50", "ac72", "ac75" }),
            ("offshore", "Offshore & Classic", "Ocean racers and a 40 m legend.", new Color(0.20f, 0.30f, 0.60f), new[] { "imoca", "gitana17", "jclass" }),
        };
        static int GroupOf(string boat) { for (int i = 0; i < BoatGroups.Length; i++) if (Array.IndexOf(BoatGroups[i].boats, boat) >= 0) return i; return 0; }
        static Color GroupTint(string boat) => BoatGroups[GroupOf(boat)].tint;
        static string ModeName(string m) => m == "displacement" ? "Displacement" : m == "displacement-planing" ? "Planing" : "Foiling";
        static string RigName(string t) => t == "wing" ? "Wing sail" : t == "double-wing" ? "Double wing" : "Soft sail";

        static Button Pill(string text, Action click)
        {
            var b = FoilLabPanel.Btn(text, click);
            Style(b, s => { s.fontSize = 14; s.SetPadding(9, 20); s.SetRadius(20); s.marginLeft = 3; s.marginRight = 3; s.marginTop = 0; s.marginBottom = 0; });
            return b;
        }
        static void Active(Button b, bool on)
        {
            b.style.backgroundColor = on ? FoilLabPanel.Accent : new Color(1, 1, 1, 0.08f);
            b.style.color = on ? Tint : FoilLabPanel.Ink;
        }
        static void SetBg(VisualElement e, Texture2D t, Color fallback)
        {
            e.style.backgroundColor = fallback;
            if (t != null) { e.style.backgroundImage = new StyleBackground(t); e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover); }
            else e.style.backgroundImage = StyleKeyword.None;
        }
        static Texture2D Art(string name) => Resources.Load<Texture2D>("FoilLabMenu/" + name);
        static string LocArt(string id) => "lake-" + id;
        static string MapArt(string id) => id == FantasyVoyage.Id ? "fantasy-cover" : "map-" + id;

        void ShowSetup()
        {
            _title.style.display = DisplayStyle.None;
            _setup.Clear(); _refresh.Clear(); _pages.Clear(); _tabs.Clear();
            _setup.style.display = DisplayStyle.Flex;
            bool fantasy = _game == "fantasy";
            _preview = _lake; _boatGroup = GroupOf(_boat); _step = 0;

            var bg = new VisualElement { pickingMode = PickingMode.Ignore };
            Style(bg, s => { s.position = Position.Absolute; s.left = 0; s.right = 0; s.top = 0; s.bottom = 0; });
            var veil = new VisualElement { pickingMode = PickingMode.Ignore };
            Style(veil, s => { s.position = Position.Absolute; s.left = 0; s.right = 0; s.top = 0; s.bottom = 0; s.backgroundColor = new Color(0.02f, 0.04f, 0.07f, 0.86f); });
            _setup.Add(bg); _setup.Add(veil);
            _refresh.Add(() => SetBg(bg, Art(fantasy ? MapArt(_map ?? FantasyVoyage.Id) : LocArt(_lake)), new Color(0.03f, 0.06f, 0.1f)));

            // top bar: back, heading, step tabs
            var bar = FoilLabPanel.Row(); _setup.Add(bar);
            Style(bar, s => { s.alignItems = Align.Center; s.SetPadding(18, 28); });
            var back = FoilLabPanel.Btn("‹", BackToTitle); back.tooltip = "Back to the title screen"; Style(back, s => { s.fontSize = 22; s.width = 42; s.height = 42; s.marginRight = 14; s.SetRadius(21); }); bar.Add(back);
            var heads = new VisualElement(); bar.Add(heads);
            heads.Add(FoilLabPanel.Text(fantasy ? "FANTASY VOYAGES" : "LAKE SIM", 11, FoilLabPanel.Dim));
            heads.Add(FoilLabPanel.Text("Set up your sail", 26, FoilLabPanel.Ink));
            var spacer = new VisualElement(); spacer.style.flexGrow = 1; bar.Add(spacer);
            var tabRow = FoilLabPanel.Row(); bar.Add(tabRow);
            Style(tabRow, s => { s.backgroundColor = new Color(1, 1, 1, 0.06f); s.SetRadius(24); s.SetPadding(4, 4); });
            string[] names = { fantasy ? "1   Map" : "1   Location", "2   Boat", "3   Graphics" };
            for (int i = 0; i < 3; i++) { int ii = i; var t = Pill(names[i], () => GoStep(ii)); tabRow.Add(t); _tabs.Add(t); }
            var spacer2 = new VisualElement(); spacer2.style.flexGrow = 1; spacer2.style.flexBasis = 0; bar.Add(spacer2);

            // pages
            var host = new VisualElement(); Style(host, s => { s.flexGrow = 1; s.minHeight = 0; s.SetPadding(0, 28); }); _setup.Add(host);
            _pages.Add(fantasy ? BuildMapPage(false) : BuildLocationPage(false));
            _pages.Add(BuildBoatPage());
            _pages.Add(BuildGraphicsPage());
            foreach (var p in _pages) host.Add(p);

            // bottom bar
            var sailbar = FoilLabPanel.Row(); _setup.Add(sailbar);
            Style(sailbar, s => { s.justifyContent = Justify.SpaceBetween; s.alignItems = Align.Center; s.SetPadding(14, 28); s.backgroundColor = new Color(0.02f, 0.04f, 0.07f, 0.92f); s.borderTopWidth = 1; s.borderTopColor = new Color(1, 1, 1, 0.08f); });
            var sum = FoilLabPanel.Text("", 15, FoilLabPanel.Ink); sum.enableRichText = true; sailbar.Add(sum);
            _refresh.Add(() => sum.text = $"<b>{BoatClasses.Create(_boat).Name}</b>   <color=#9AA9B8>on</color>   <b>{(fantasy ? MapName(_map) : LakeName(_lake))}</b>   <color=#9AA9B8>·  {GfxName(_gfx)}{(_look == "stylized" && _gfx != "mobile" ? " · Stylized" : "")}</color>");
            var right = FoilLabPanel.Row(); sailbar.Add(right);
            var next = Pill("Next  ›", () => GoStep(_step + 1)); Style(next, s => { s.fontSize = 16; s.SetPadding(10, 24); s.marginRight = 10; }); right.Add(next);
            Button sail = null;
            sail = FoilLabPanel.Btn("⛵  Sail", () => { sail.text = "Rigging…"; sail.SetEnabled(false); Go(true); });
            Style(sail, s => { s.fontSize = 17; s.backgroundColor = FoilLabPanel.Accent; s.color = Tint; s.SetPadding(10, 30); s.SetRadius(24); s.unityFontStyleAndWeight = FontStyle.Bold; });
            right.Add(sail);
            _refresh.Add(() => next.style.display = _step < 2 ? DisplayStyle.Flex : DisplayStyle.None);
            GoStep(0);
            sail.schedule.Execute(() => sail.Focus());
        }

        void GoStep(int i)
        {
            _step = Mathf.Clamp(i, 0, _pages.Count - 1);
            for (int k = 0; k < _pages.Count; k++) { _pages[k].style.display = k == _step ? DisplayStyle.Flex : DisplayStyle.None; Active(_tabs[k], k == _step); }
            Refresh();
        }

        void BackToTitle() { _setup.style.display = DisplayStyle.None; _title.style.display = DisplayStyle.Flex; FocusFirst(_title); }

        // ---- Location: a world map with a pin per water, a list grouped by region, and a detail card.
        // Setup: a click on a sailable water picks it. In game it only previews; the card's button reloads the scene.
        VisualElement BuildLocationPage(bool inGame)
        {
            var page = FoilLabPanel.Row(); page.style.flexGrow = 1; page.style.minHeight = 0;
            var left = new VisualElement(); Style(left, s => { s.flexGrow = 1; s.minWidth = 0; s.marginRight = 18; }); page.Add(left);
            var chips = FoilLabPanel.Row(); chips.style.marginBottom = 10; left.Add(chips);
            var map = new FoilLabWorldMap(id => Baked.Contains(id));
            var chipBtns = new List<(Button b, string id)>();
            foreach (var r in MapRegion.All) { var rr = r; var b = Pill(r.Label, () => { map.SetView(rr.Id); Refresh(); }); b.style.marginLeft = 0; b.style.marginRight = 6; b.style.fontSize = 13; b.style.SetPadding(7, 16); chips.Add(b); chipBtns.Add((b, r.Id)); }
            left.Add(map);
            var legend = FoilLabPanel.Text("<color=#F2C75A>●</color> Ready to sail     <color=#738090>●</color> Coming soon     <color=#5CC7ED>●</color> Selected", 12, FoilLabPanel.Dim); legend.enableRichText = true; legend.style.marginTop = 8; left.Add(legend);
            var startLoc = FoilLabLocations.Find(_lake);
            map.SetView(startLoc != null ? startLoc.View : "world");

            var side = new VisualElement(); Style(side, s => { s.width = 390; s.flexShrink = 0; s.minHeight = 0; }); page.Add(side);
            var hero = new VisualElement();
            Style(hero, s => { s.height = 190; s.overflow = Overflow.Hidden; s.SetRadius(16); s.justifyContent = Justify.FlexEnd; s.marginBottom = 10; s.flexShrink = 0; });
            var heroText = new VisualElement(); Style(heroText, s => { s.backgroundColor = new Color(0.01f, 0.02f, 0.05f, 0.74f); s.SetPadding(10, 16); });
            var hName = FoilLabPanel.Text("", 24, FoilLabPanel.Ink); hName.style.unityFontStyleAndWeight = FontStyle.Bold;
            var hPlace = FoilLabPanel.Text("", 13, FoilLabPanel.Accent);
            var hSub = FoilLabPanel.Text("", 13, FoilLabPanel.Dim); hSub.style.whiteSpace = WhiteSpace.Normal;
            heroText.Add(hName); heroText.Add(hPlace); heroText.Add(hSub); hero.Add(heroText); side.Add(hero);
            Button act = null;
            act = FoilLabPanel.Btn("", () => { var l = _preview; if (inGame && Baked.Contains(l) && l != _lake) { _lake = l; Go(true); } });
            Style(act, s => { s.fontSize = 15; s.SetPadding(11, 16); s.SetRadius(14); s.marginBottom = 10; s.flexShrink = 0; s.unityFontStyleAndWeight = FontStyle.Bold; });
            side.Add(act);

            var list = new ScrollView(); list.style.flexGrow = 1; side.Add(list);
            foreach (var region in FoilLabLocations.Regions)
            {
                bool any = false;
                foreach (var l in FoilLabLocations.All) if (l.Region == region) { any = true; break; }
                if (!any) continue;
                var h = FoilLabPanel.Text(region.ToUpperInvariant(), 11, FoilLabPanel.Dim); h.style.marginTop = 6; h.style.marginBottom = 4; h.style.unityFontStyleAndWeight = FontStyle.Bold; list.Add(h);
                foreach (var l in FoilLabLocations.All)
                {
                    if (l.Region != region) continue;
                    var loc = l; bool ready = Baked.Contains(l.Id);
                    var row = new Button(() => PreviewLocation(loc.Id, map, inGame)) { text = "" };
                    Style(row, s => { s.flexDirection = FlexDirection.Row; s.alignItems = Align.Center; s.SetPadding(7, 8); s.marginLeft = 0; s.marginRight = 0; s.marginBottom = 5; s.SetRadius(12); s.backgroundColor = new Color(1, 1, 1, 0.06f); s.SetBorder(1); });
                    var thumb = new VisualElement(); Style(thumb, s => { s.width = 52; s.height = 40; s.SetRadius(8); s.marginRight = 10; s.flexShrink = 0; });
                    SetBg(thumb, Art(LocArt(l.Id)), new Color(0.12f, 0.2f, 0.28f)); row.Add(thumb);
                    var tx = new VisualElement(); tx.style.flexGrow = 1; tx.style.flexShrink = 1; tx.style.alignItems = Align.FlexStart; row.Add(tx);
                    var nm = FoilLabPanel.Text(l.Name, 14, FoilLabPanel.Ink); nm.style.unityFontStyleAndWeight = FontStyle.Bold; tx.Add(nm);
                    var sb = FoilLabPanel.Text(l.Kind + "  ·  " + l.Place, 11, FoilLabPanel.Dim); tx.Add(sb);
                    var st = FoilLabPanel.Text("", 11, FoilLabPanel.Dim); row.Add(st);
                    Checked(row, () => _preview == loc.Id);
                    _refresh.Add(() => { st.text = loc.Id == _lake ? "<color=#5CC7ED>✓ Selected</color>" : ready ? "" : "Soon"; st.enableRichText = true; });
                    list.Add(row);
                }
            }

            _refresh.Add(() =>
            {
                var l = FoilLabLocations.Find(_preview) ?? FoilLabLocations.Find(_lake);
                if (l == null) return;
                bool ready = Baked.Contains(l.Id);
                map.SetSelected(l.Id);
                foreach (var (b, id) in chipBtns) Active(b, map.View.Id == id);
                SetBg(hero, Art(LocArt(l.Id)), new Color(0.1f, 0.18f, 0.26f));
                hName.text = l.Name; hPlace.text = l.Kind + "  ·  " + l.Place; hSub.text = l.Sub;
                bool cur = l.Id == _lake;
                act.text = !ready ? "Coming soon" : cur ? (inGame ? "You are here" : "✓  Selected") : inGame ? "Sail here  ›" : "Select";
                act.SetEnabled(inGame ? ready && !cur : ready && !cur);
                act.style.backgroundColor = ready && !cur ? FoilLabPanel.Accent : new Color(1, 1, 1, 0.08f);
                act.style.color = ready && !cur ? Tint : FoilLabPanel.Ink;
            });
            map.OnPick = id => PreviewLocation(id, map, inGame);
            return page;
        }

        void PreviewLocation(string id, FoilLabWorldMap map, bool inGame)
        {
            _preview = id;
            var l = FoilLabLocations.Find(id);
            if (l != null && map.View.Id != "world" && map.View.Id != l.View) map.SetView(l.View);
            if (!inGame && Baked.Contains(id)) _lake = id;
            Refresh();
        }

        // In game: the full-screen location picker the pause menu opens.
        void OpenLocationPicker()
        {
            var o = MakeScreen();
            var bar = FoilLabPanel.Row(); o.Add(bar);
            Style(bar, s => { s.alignItems = Align.Center; s.SetPadding(18, 28); });
            var close = FoilLabPanel.Btn("✕", CloseOverlay); close.tooltip = "Close"; Style(close, s => { s.fontSize = 18; s.width = 42; s.height = 42; s.marginRight = 14; s.SetRadius(21); }); bar.Add(close);
            var heads = new VisualElement(); bar.Add(heads);
            heads.Add(FoilLabPanel.Text("LAKE SIM", 11, FoilLabPanel.Dim));
            heads.Add(FoilLabPanel.Text("Choose a location", 26, FoilLabPanel.Ink));
            var host = new VisualElement(); Style(host, s => { s.flexGrow = 1; s.minHeight = 0; s.SetPadding(0, 28); s.paddingBottom = 24; }); o.Add(host);
            _preview = _lake;
            host.Add(BuildLocationPage(true));
            ShowOverlay(o); Refresh(); FocusFirst(o);
        }

        // ---- Map (Fantasy Voyages): the maps in groups, as picture cards
        VisualElement BuildMapPage(bool inGame)
        {
            var scroll = inGame ? new VisualElement() : (VisualElement)new ScrollView(); scroll.style.flexGrow = 1;
            foreach (var (head, pick) in new (string, Func<string, bool>)[] { ("Featured", id => id == FantasyVoyage.Id), ("Fantasy", id => MapSub(id) == "Fantasy"), ("Psychedelic", id => MapSub(id) == "Psychedelic") })
            {
                var sec = FoilLabPanel.Section(scroll, head);
                var grid = FoilLabPanel.Row(); grid.style.flexWrap = Wrap.Wrap; sec.Add(grid);
                foreach (var m in Maps)
                {
                    if (!pick(m.id)) continue;
                    var mm = m; bool ready = BakedMaps.Contains(m.id);
                    var tile = Card(MapArt(m.id), () => { if (!ready) return; if (inGame && mm.id != _map) { _map = mm.id; Go(true); } else { _map = mm.id; Refresh(); } }, ready);
                    Style(tile, s => { s.width = inGame ? 190 : 250; s.height = inGame ? 100 : 140; s.marginRight = 10; s.marginBottom = 10; });
                    CardText(tile, m.name, ready ? m.sub : "Coming soon", inGame ? 13 : 15, 11);
                    Checked(tile, () => _map == mm.id);
                    grid.Add(tile);
                }
            }
            return scroll;
        }
        static string MapSub(string id) { foreach (var m in Maps) if (m.id == id) return m.sub; return ""; }

        // ---- Boat: class rail, the boats of that class, and a spec card
        VisualElement BuildBoatPage()
        {
            var page = FoilLabPanel.Row(); page.style.flexGrow = 1; page.style.minHeight = 0;
            var rail = new VisualElement(); Style(rail, s => { s.width = 270; s.flexShrink = 0; s.marginRight = 18; }); page.Add(rail);
            var rh = FoilLabPanel.Text("CLASS", 11, FoilLabPanel.Dim); rh.style.marginBottom = 6; rh.style.unityFontStyleAndWeight = FontStyle.Bold; rail.Add(rh);
            var center = new VisualElement(); Style(center, s => { s.flexGrow = 1; s.minWidth = 0; s.minHeight = 0; }); page.Add(center);
            var grids = new List<VisualElement>();
            var railBtns = new List<Button>();
            for (int g = 0; g < BoatGroups.Length; g++)
            {
                int gi = g; var grp = BoatGroups[g];
                var rb = new Button(() => { _boatGroup = gi; Refresh(); }) { text = "" };
                Style(rb, s => { s.alignItems = Align.FlexStart; s.SetPadding(11, 14); s.marginLeft = 0; s.marginRight = 0; s.marginBottom = 6; s.SetRadius(12); s.SetBorder(0); s.borderLeftWidth = 4; s.backgroundColor = new Color(1, 1, 1, 0.06f); });
                var nm = FoilLabPanel.Text(grp.name, 15, FoilLabPanel.Ink); nm.style.unityFontStyleAndWeight = FontStyle.Bold; rb.Add(nm);
                rb.Add(FoilLabPanel.Text(grp.boats.Length + (grp.boats.Length == 1 ? " boat" : " boats"), 11, FoilLabPanel.Dim));
                rail.Add(rb); railBtns.Add(rb);

                var scroll = new ScrollView(); scroll.style.flexGrow = 1; center.Add(scroll); grids.Add(scroll);
                var title = FoilLabPanel.Text(grp.name, 22, FoilLabPanel.Ink); title.style.unityFontStyleAndWeight = FontStyle.Bold; scroll.Add(title);
                var blurb = FoilLabPanel.Text(grp.blurb, 13, FoilLabPanel.Dim); blurb.style.marginBottom = 12; scroll.Add(blurb);
                var row = FoilLabPanel.Row(); row.style.flexWrap = Wrap.Wrap; scroll.Add(row);
                foreach (var id in grp.boats)
                {
                    var b = BoatClasses.Create(id); var bid = id;
                    var card = Card("boat-" + id, () => PickBoat(bid, false), true);
                    Style(card, s => { s.width = 210; s.height = 150; s.marginRight = 10; s.marginBottom = 10; });
                    if (Art("boat-" + id) == null)
                    {
                        card.style.backgroundColor = new Color(grp.tint.r * 0.5f, grp.tint.g * 0.5f, grp.tint.b * 0.5f);
                        var mono = FoilLabPanel.Text(b.Short, 38, new Color(1, 1, 1, 0.28f)); mono.pickingMode = PickingMode.Ignore; mono.style.unityFontStyleAndWeight = FontStyle.Bold;
                        Style(mono, s => { s.position = Position.Absolute; s.left = 0; s.right = 0; s.top = 26; s.unityTextAlign = TextAnchor.MiddleCenter; });
                        card.Add(mono);
                    }
                    CardText(card, b.Name, b.Sub, 15, 11);
                    Checked(card, () => _boat == bid);
                    row.Add(card);
                }
            }
            var detail = new VisualElement(); Style(detail, s => { s.width = 320; s.flexShrink = 0; s.marginLeft = 18; s.backgroundColor = new Color(0.04f, 0.07f, 0.11f, 0.85f); s.SetRadius(16); s.overflow = Overflow.Hidden; }); page.Add(detail);
            var art = new VisualElement(); Style(art, s => { s.height = 170; s.justifyContent = Justify.Center; s.flexShrink = 0; }); detail.Add(art);
            var artMono = FoilLabPanel.Text("", 46, new Color(1, 1, 1, 0.3f)); artMono.style.unityTextAlign = TextAnchor.MiddleCenter; artMono.style.unityFontStyleAndWeight = FontStyle.Bold; art.Add(artMono);
            var body = new VisualElement(); body.style.SetPadding(14, 18); detail.Add(body);
            var dName = FoilLabPanel.Text("", 22, FoilLabPanel.Ink); dName.style.unityFontStyleAndWeight = FontStyle.Bold; body.Add(dName);
            var dSub = FoilLabPanel.Text("", 13, FoilLabPanel.Accent); dSub.style.marginBottom = 10; body.Add(dSub);
            var specVals = new List<Label>(); var specKeys = new[] { "Length", "Beam", "Weight with crew", "Sailing", "Rig" };
            foreach (var k in specKeys)
            {
                var r = FoilLabPanel.Row(); r.style.justifyContent = Justify.SpaceBetween; r.style.paddingTop = 6; r.style.paddingBottom = 6; r.style.borderTopWidth = 1; r.style.borderTopColor = new Color(1, 1, 1, 0.07f); body.Add(r);
                r.Add(FoilLabPanel.Text(k, 13, FoilLabPanel.Dim)); var v = FoilLabPanel.Text("", 13, FoilLabPanel.Ink); r.Add(v); specVals.Add(v);
            }
            _refresh.Add(() =>
            {
                for (int g = 0; g < grids.Count; g++)
                {
                    grids[g].style.display = g == _boatGroup ? DisplayStyle.Flex : DisplayStyle.None;
                    bool on = g == _boatGroup; var tc = BoatGroups[g].tint;
                    railBtns[g].style.backgroundColor = on ? new Color(1, 1, 1, 0.14f) : new Color(1, 1, 1, 0.06f);
                    railBtns[g].style.borderLeftColor = on ? tc : new Color(tc.r, tc.g, tc.b, 0.35f);
                }
                var p = BoatClasses.Create(_boat);
                SetBg(art, Art("boat-" + _boat), new Color(GroupTint(_boat).r * 0.5f, GroupTint(_boat).g * 0.5f, GroupTint(_boat).b * 0.5f));
                artMono.text = Art("boat-" + _boat) == null ? p.Short : "";
                dName.text = p.Name; dSub.text = BoatGroups[GroupOf(_boat)].name + "  ·  " + p.Sub;
                specVals[0].text = $"{p.Hull.Length:0.0} m"; specVals[1].text = $"{p.Hull.BeamOverall:0.0} m"; specVals[2].text = $"{p.Mass.Total:0} kg";
                specVals[3].text = ModeName(p.Mode); specVals[4].text = RigName(p.Rig.Type);
            });
            return page;
        }

        // ---- Graphics + Look
        VisualElement BuildGraphicsPage()
        {
            var scroll = new ScrollView(); scroll.style.flexGrow = 1;
            Style(scroll, s => s.maxWidth = 900);
            var gs = FoilLabPanel.Section(scroll, "Graphics quality");
            Options(gs, Gfx, () => _gfx, id => { _gfx = id; Refresh(); }, DeviceGfx());
            var ls = FoilLabPanel.Section(scroll, "Look");
            Options(ls, Looks, () => _look, id => { _look = id; Refresh(); }, null);
            var note = FoilLabPanel.Text("Stylized applies to Fantasy maps and the Ultra and Firewatch tiers. You can change these in game; the scene reloads.", 12, FoilLabPanel.Dim); note.style.marginTop = 14; note.style.whiteSpace = WhiteSpace.Normal; scroll.Add(note);
            return scroll;
        }

        void Options(VisualElement parent, (string id, string name, string sub)[] items, Func<string> get, Action<string> pick, string best)
        {
            var row = FoilLabPanel.Row(); row.style.flexWrap = Wrap.Wrap; parent.Add(row);
            foreach (var it in items)
            {
                var i = it;
                var opt = new Button(() => pick(i.id));
                Style(opt, s => { s.width = 270; s.alignItems = Align.FlexStart; s.backgroundColor = new Color(1, 1, 1, 0.06f); s.SetRadius(14); s.SetPadding(14, 16); s.marginLeft = 0; s.marginRight = 10; s.marginBottom = 10; s.SetBorder(1); });
                var name = FoilLabPanel.Text(i.name + (best != null && i.id == best ? "   <color=#5CC7ED><i>Best here</i></color>" : ""), 16, FoilLabPanel.Ink); name.enableRichText = true; name.style.unityFontStyleAndWeight = FontStyle.Bold; opt.Add(name);
                var sub = FoilLabPanel.Text(i.sub, 12, FoilLabPanel.Dim); sub.style.whiteSpace = WhiteSpace.Normal; opt.Add(sub);
                Checked(opt, () => get() == i.id);
                row.Add(opt);
            }
        }

        // ---- the in-game side panel: current water, boats by class, graphics (menu.js inGameMenu)
        void BuildSheetPicks(VisualElement parent)
        {
            if (_game == "fantasy")
            {
                var ms = FoilLabPanel.Section(parent, "Map · reloads");
                ms.Add(BuildMapPage(true));
            }
            else
            {
                var ls = FoilLabPanel.Section(parent, "Location");
                var cur = new VisualElement(); Style(cur, s => { s.height = 96; s.overflow = Overflow.Hidden; s.SetRadius(14); s.justifyContent = Justify.FlexEnd; s.marginBottom = 6; });
                var ct = new VisualElement(); Style(ct, s => { s.backgroundColor = new Color(0.01f, 0.02f, 0.05f, 0.74f); s.SetPadding(8, 12); });
                var cn = FoilLabPanel.Text("", 16, FoilLabPanel.Ink); cn.style.unityFontStyleAndWeight = FontStyle.Bold; var cs = FoilLabPanel.Text("", 11, FoilLabPanel.Dim);
                ct.Add(cn); ct.Add(cs); cur.Add(ct); ls.Add(cur);
                _refresh.Add(() => { var l = FoilLabLocations.Find(_lake); SetBg(cur, Art(LocArt(_lake)), new Color(0.1f, 0.18f, 0.26f)); cn.text = l != null ? l.Name : _lake; cs.text = l != null ? l.Kind + "  ·  " + l.Place : ""; });
                ls.Add(Row("🌍  Change location on the map", OpenLocationPicker));
            }
            var bs = FoilLabPanel.Section(parent, "Boat");
            foreach (var grp in BoatGroups)
            {
                var h = FoilLabPanel.Text(grp.name, 12, FoilLabPanel.Dim); h.style.marginTop = 6; h.style.marginBottom = 4; bs.Add(h);
                var row = FoilLabPanel.Row(); row.style.flexWrap = Wrap.Wrap; bs.Add(row);
                foreach (var id in grp.boats)
                {
                    var b = BoatClasses.Create(id); var bid = id;
                    var card = Card("boat-" + id, () => PickBoat(bid, true), true);
                    Style(card, s => { s.width = 126; s.height = 78; s.marginRight = 6; s.marginBottom = 6; });
                    if (Art("boat-" + id) == null) card.style.backgroundColor = new Color(grp.tint.r * 0.5f, grp.tint.g * 0.5f, grp.tint.b * 0.5f);
                    CardText(card, b.Name, b.Short, 12, 10);
                    Checked(card, () => _boat == bid);
                    row.Add(card);
                }
            }
            var gs = FoilLabPanel.Section(parent, "Graphics · reloads");
            Options(gs, Gfx, () => _gfx, id => { if (id != _gfx) { _gfx = id; Go(true); } }, DeviceGfx());
            var lk = FoilLabPanel.Section(parent, "Look · reloads");
            Options(lk, Looks, () => _look, id => { if (id != _look) { _look = id; Go(true); } }, null);
        }

        void PickBoat(string id, bool inGame)
        {
            _boat = id;
            if (inGame)
            {
                if (runner != null && runner.Sim != null && runner.Sim.Boat.Id != id) runner.SetBoatClass(id);
                FoilLabLaunch.Boat = id;
                PlayerPrefs.SetString(Store + "boat", id); PlayerPrefs.Save();
            }
            Refresh();
        }

        // ---- in game (menu.js boot / inGameMenu)
        void Boot()
        {
            if (runner != null && runner.Sim != null && FoilLabLaunch.InGame && runner.Sim.Boat.Id != _boat) runner.SetBoatClass(_boat);
            _gear = FoilLabPanel.Btn("⚙  Menu", () => SetOpen(_sheet == null || _sheet.style.display == DisplayStyle.None));
            _gear.tooltip = "Menu and pause (M / Esc)";
            Style(_gear, s => { s.position = Position.Absolute; s.left = 16; s.top = 16; s.backgroundColor = FoilLabPanel.Glass; s.SetRadius(12); s.SetPadding(8, 14); s.fontSize = 14; });
            _root.Add(_gear);
            if (!FoilLabSettings.SeenControls) { FoilLabSettings.SeenControls = true; PlayerPrefs.Save(); OpenControls(); }   // first sail: how to steer
        }

        void SetOpen(bool open)
        {
            if (_sheet != null && (_sheet.style.display == DisplayStyle.Flex) == open) return;
            if (open)
            {
                if (_sheet != null) _root.Remove(_sheet);
                _refresh.Clear();
                var b = runner != null && runner.Sim != null ? runner.Sim.Boat.Id : _boat; _boat = b;
                _sheet = new VisualElement();
                Style(_sheet, s => { s.position = Position.Absolute; s.left = 0; s.right = 0; s.top = 0; s.bottom = 0; s.flexDirection = FlexDirection.Row; });
                var scrim = new VisualElement(); scrim.style.flexGrow = 1; scrim.style.backgroundColor = new Color(0, 0, 0, 0.35f);
                scrim.RegisterCallback<ClickEvent>(_ => SetOpen(false));
                var aside = new VisualElement();
                Style(aside, s => { s.width = 440; s.maxWidth = new Length(100, LengthUnit.Percent); s.backgroundColor = new Color(0.04f, 0.07f, 0.11f, 0.94f); s.SetPadding(16, 18); });
                _sheet.Add(aside); _sheet.Add(scrim);
                var bar = FoilLabPanel.Row(); bar.style.justifyContent = Justify.SpaceBetween; bar.style.alignItems = Align.Center; aside.Add(bar);
                var heads = new VisualElement(); bar.Add(heads);
                heads.Add(FoilLabPanel.Text("LAKE SIM", 11, FoilLabPanel.Dim));
                heads.Add(FoilLabPanel.Text("Paused", 22, FoilLabPanel.Ink));
                var close = FoilLabPanel.Btn("✕", () => SetOpen(false)); close.tooltip = "Close the menu"; bar.Add(close);
                var scroll = new ScrollView(); scroll.style.flexGrow = 1; aside.Add(scroll);
                BuildSheetPicks(scroll);
                var rows = FoilLabPanel.Section(scroll, " ");
                rows.Add(Row("▶  Resume", () => SetOpen(false)));
                rows.Add(Row("↺  Reset boat", () => { if (runner != null) runner.ResetBoat(); SetOpen(false); }));
                rows.Add(Row("⚙  Fine-tune graphics", () => { SetOpen(false); if (graphics != null) graphics.Open = true; }));
                rows.Add(Row("☰  Settings", OpenSettings));
                rows.Add(Row("⌨  Controls", OpenControls));
                rows.Add(Row("⌂  Back to title", () => Go(false)));
                rows.Add(Row("✕  Quit to desktop", Quit));
                _root.Add(_sheet);
                Refresh();
            }
            else _sheet.style.display = DisplayStyle.None;
            if (open) _sheet.style.display = DisplayStyle.Flex;
            if (runner != null) runner.Paused = open;   // the menu is the pause screen
            AudioListener.pause = open;
            if (open) FocusFirst(_sheet);
        }

        void Update()
        {
            bool esc = FoilLabInput.Pressed(FoilLabInput.K.Esc);
            if (_overlay != null) { if (esc) CloseOverlay(); return; }
            if (esc)
            {
                if (_sheet != null && _sheet.style.display == DisplayStyle.Flex) SetOpen(false);
                else if (_setup != null && _setup.style.display == DisplayStyle.Flex) BackToTitle();
                else if (_gear != null) SetOpen(true);   // in game, Esc pauses
            }
            else if (_gear != null && FoilLabInput.Pressed(FoilLabInput.K.M)) SetOpen(_sheet == null || _sheet.style.display == DisplayStyle.None);
        }

        // ---- settings / controls overlays, quit
        void OpenSettings() => ShowOverlay(FoilLabOptionsScreen.Settings(CloseOverlay));
        void OpenControls() => ShowOverlay(FoilLabOptionsScreen.Controls(CloseOverlay));
        void ShowOverlay(VisualElement o) { CloseOverlay(); _overlay = o; _root.Add(o); }
        void CloseOverlay()
        {
            if (_overlay == null) return;
            _root.Remove(_overlay); _overlay = null;
            if (_sheet != null && _sheet.style.display == DisplayStyle.Flex) FocusFirst(_sheet);
            else if (_title != null && _title.style.display == DisplayStyle.Flex) FocusFirst(_title);
        }
        static void Quit()
        {
            PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
        /// <summary>Give keyboard / gamepad navigation a starting point: the first enabled button under e.</summary>
        static void FocusFirst(VisualElement e) => e.schedule.Execute(() => { var b = e.Query<Button>().Where(x => x.enabledInHierarchy).First(); b?.Focus(); });

        // ---- builders
        void SetPanelVisible(bool on) { if (panel != null) { var d = panel.GetComponent<UIDocument>(); if (d != null) d.rootVisualElement.style.display = on ? DisplayStyle.Flex : DisplayStyle.None; } }
        static void Style(VisualElement e, Action<IStyle> f) => f(e.style);
        static string MapName(string id) { foreach (var m in Maps) if (m.id == id) return m.name; return id ?? ""; }
        static string LakeName(string id) { foreach (var l in Lakes) if (l.id == id) return l.name.Replace("Lake ", ""); return id; }
        static string GfxName(string id) => id == "mobile" ? "Lite" : id == "ultra" ? "Ultra" : "Firewatch";
        static VisualElement MakeScreen()
        {
            var s = new VisualElement();
            Style(s, st => { st.position = Position.Absolute; st.left = 0; st.right = 0; st.top = 0; st.bottom = 0; st.flexDirection = FlexDirection.Column; st.backgroundColor = new Color(0.03f, 0.06f, 0.1f, 1f); });
            return s;
        }
        static Button Card(string img, Action click, bool enabled)
        {
            var c = new Button(click) { text = "" };
            Style(c, s => { s.overflow = Overflow.Hidden; s.SetRadius(14); s.SetBorder(1); s.SetPadding(0, 0); s.backgroundColor = new Color(0.06f, 0.1f, 0.15f); s.justifyContent = Justify.FlexEnd; s.marginLeft = 0; });
            var tex = Resources.Load<Texture2D>("FoilLabMenu/" + img);
            if (tex != null) { c.style.backgroundImage = new StyleBackground(tex); c.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Cover); }
            if (!enabled) { c.SetEnabled(false); c.style.opacity = 0.5f; }
            return c;
        }
        static VisualElement CardText(VisualElement card, string name, string sub, int nameSize, int subSize)
        {
            var t = new VisualElement();
            Style(t, s => { s.backgroundColor = new Color(0.01f, 0.02f, 0.05f, 0.72f); s.SetPadding(8, 12); });
            var n = FoilLabPanel.Text(name, nameSize, FoilLabPanel.Ink); n.style.unityFontStyleAndWeight = FontStyle.Bold; n.style.whiteSpace = WhiteSpace.Normal; t.Add(n);
            var su = FoilLabPanel.Text(sub, subSize, FoilLabPanel.Dim); su.style.whiteSpace = WhiteSpace.Normal; t.Add(su);
            card.Add(t);
            return t;
        }
        void Checked(VisualElement e, Func<bool> on) => _refresh.Add(() =>
        {
            var c = on() ? FoilLabPanel.Accent : new Color(1, 1, 1, 0.12f);
            e.style.borderTopColor = c; e.style.borderBottomColor = c; e.style.borderLeftColor = c; e.style.borderRightColor = c;
            float w = on() ? 2 : 1; e.style.SetBorder(w);
        });
        static Button Row(string label, Action click)
        {
            var b = FoilLabPanel.Btn(label, click);
            Style(b, s => { s.unityTextAlign = TextAnchor.MiddleLeft; s.SetPadding(12, 14); s.marginBottom = 6; s.fontSize = 14; });
            return b;
        }
        void Refresh() { foreach (var r in _refresh) r(); }
    }
}
