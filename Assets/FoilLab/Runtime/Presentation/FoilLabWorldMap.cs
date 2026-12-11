// FoilLabWorldMap.cs — the location data (where each playable water is on Earth) and a stylised world-map element for the
// location selector: coarse continent outlines drawn with Painter2D, a graticule, a dashed route for the Race to Alaska,
// and a pin per location. Region chips (World / US West Coast / Europe / Australia) zoom the view; a pin click or a
// hover reports through callbacks and the owner restyles pins through Refresh(). Pure UI Toolkit, no textures.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FoilLab
{
    public sealed class FoilLabLocation
    {
        public string Id, Name, Sub, Place, Kind, Region;   // Region: the list heading; Place: "Idaho, USA"
        public double Lat, Lon;
        public string View;                                 // the map region that frames it
        public (double lat, double lon)[] Route;            // optional course line (Race to Alaska)
    }

    public static class FoilLabLocations
    {
        public static readonly FoilLabLocation[] All =
        {
            new FoilLabLocation { Id = "cda", Name = "Lake Coeur d'Alene", Sub = "Home water: NIC, City Park and the Resort", Place = "Idaho, USA", Kind = "Lake", Region = "North America", Lat = 47.67, Lon = -116.78, View = "west" },
            new FoilLabLocation { Id = "tahoe", Name = "Lake Tahoe", Sub = "Tahoe City, high and clear", Place = "California / Nevada, USA", Kind = "Alpine lake", Region = "North America", Lat = 39.17, Lon = -120.14, View = "west" },
            new FoilLabLocation { Id = "hoodriver", Name = "Columbia Gorge", Sub = "Cascade Locks, Bridge of the Gods", Place = "Oregon, USA", Kind = "River gorge", Region = "North America", Lat = 45.676, Lon = -121.896, View = "west" },
            new FoilLabLocation { Id = "sfbay", Name = "SF Bay", Sub = "Berkeley Circle", Place = "California, USA", Kind = "Bay", Region = "North America", Lat = 37.87, Lon = -122.31, View = "west" },
            new FoilLabLocation { Id = "goldengate", Name = "San Francisco Bay", Sub = "Under the Golden Gate", Place = "California, USA", Kind = "Harbour", Region = "North America", Lat = 37.81, Lon = -122.50, View = "west" },
            new FoilLabLocation { Id = "r2ak", Name = "Race to Alaska", Sub = "Port Townsend to Ketchikan", Place = "Salish Sea to Alaska", Kind = "Race", Region = "North America", Lat = 48.12, Lon = -122.76, View = "west",
                Route = new[] { (48.12, -122.76), (48.9, -123.4), (49.8, -125.0), (50.6, -127.4), (52.2, -128.6), (54.2, -130.4), (55.34, -131.65) } },
            new FoilLabLocation { Id = "garda", Name = "Lake Garda", Sub = "Riva and Torbole, the Ora", Place = "Italy", Kind = "Alpine lake", Region = "Europe", Lat = 45.65, Lon = 10.70, View = "europe" },
            new FoilLabLocation { Id = "sydney", Name = "Sydney Harbour", Sub = "Opera House and the Bridge", Place = "New South Wales, Australia", Kind = "Harbour", Region = "Australia", Lat = -33.86, Lon = 151.22, View = "australia" },
            new FoilLabLocation { Id = "sandiego", Name = "San Diego Bay", Sub = "Coronado Bridge and Point Loma", Place = "California, USA", Kind = "Harbour", Region = "North America", Lat = 32.70, Lon = -117.19, View = "west" },
            new FoilLabLocation { Id = "newport", Name = "Newport Harbor", Sub = "East Passage, Pell Bridge to Castle Hill", Place = "Rhode Island, USA", Kind = "Harbour", Region = "North America", Lat = 41.49, Lon = -71.34, View = "east" },
            new FoilLabLocation { Id = "solent", Name = "The Solent", Sub = "Cowes and the Bramble Bank", Place = "Isle of Wight, England", Kind = "Strait", Region = "Europe", Lat = 50.78, Lon = -1.30, View = "europe" },
            new FoilLabLocation { Id = "kiel", Name = "Kiel Fjord", Sub = "Kieler Woche, Schilksee to the city", Place = "Schleswig-Holstein, Germany", Kind = "Fjord", Region = "Europe", Lat = 54.42, Lon = 10.20, View = "europe" },
            new FoilLabLocation { Id = "auckland", Name = "Waitematā Harbour", Sub = "Rangitoto Channel, Auckland", Place = "Auckland, New Zealand", Kind = "Harbour", Region = "New Zealand", Lat = -36.84, Lon = 174.80, View = "nz" },
            new FoilLabLocation { Id = "ocean", Name = "Open Ocean", Sub = "Pacific swell, no land in sight", Place = "North Pacific", Kind = "Open sea", Region = "Open water", Lat = 36.0, Lon = -128.0, View = "west" },
        };
        public static FoilLabLocation Find(string id) { foreach (var l in All) if (l.Id == id) return l; return null; }
        public static readonly string[] Regions = { "North America", "Europe", "Australia", "New Zealand", "Open water" };
    }

    /// <summary>A map view: a lon/lat window and how many map pixels one degree of latitude is across one of longitude.</summary>
    public sealed class MapRegion
    {
        public string Id, Label; public double LonMin, LonMax, LatMin, LatMax;
        public double Aspect => (LonMax - LonMin) * (Id == "world" ? 1 : Math.Cos((LatMin + LatMax) * 0.5 * Math.PI / 180)) / (LatMax - LatMin);
        public static readonly MapRegion[] All =
        {
            new MapRegion { Id = "world", Label = "World", LonMin = -180, LonMax = 180, LatMin = -58, LatMax = 84 },
            new MapRegion { Id = "west", Label = "US West Coast", LonMin = -140, LonMax = -108, LatMin = 33, LatMax = 57 },
            new MapRegion { Id = "europe", Label = "Europe", LonMin = -12, LonMax = 30, LatMin = 35, LatMax = 60 },
            new MapRegion { Id = "australia", Label = "Australia", LonMin = 110, LonMax = 158, LatMin = -45, LatMax = -10 },
            new MapRegion { Id = "east", Label = "US East Coast", LonMin = -82, LonMax = -64, LatMin = 32, LatMax = 47 },
            new MapRegion { Id = "nz", Label = "New Zealand", LonMin = 165, LonMax = 180, LatMin = -48, LatMax = -33 },
        };
        public static MapRegion Find(string id) { foreach (var r in All) if (r.Id == id) return r; return All[0]; }
    }

    public sealed class FoilLabWorldMap : VisualElement
    {
        static readonly Color Sea = new Color(0.035f, 0.075f, 0.12f), Land = new Color(0.115f, 0.17f, 0.21f), LandEdge = new Color(0.30f, 0.45f, 0.52f, 0.9f),
            Grid = new Color(1, 1, 1, 0.05f), Accent = new Color(0.36f, 0.78f, 0.93f), Dim = new Color(0.62f, 0.68f, 0.75f);

        // Coarse outlines, (lon, lat) pairs. Enough for a recognisable globe at menu scale; not for navigation.
        static readonly double[][] Lands =
        {
            new[] { -168,66, -162,70, -156,71.3, -141,69.6, -128,70, -115,68.5, -95,72, -85,69, -82,66, -90,64, -93,59, -94,57, -85,55, -80,52, -79,58, -77,62, -70,61, -65,60, -61,56, -56,52, -60,48, -65,49, -67,45, -70,43, -74,40.5, -76,37, -76,35, -81,31, -80,26, -82,26, -84,30, -89,30, -94,29.5, -97,26, -97.5,22, -95,18.5, -91,18.5, -90,21, -87,21.5, -88,16, -84,15.5, -83,10, -79.5,9, -77.5,8.5, -80,7.5, -84,9, -86,11, -88,13, -92,14.5, -96,15.8, -105,20, -106,23, -109,26, -112.5,29.5, -114.8,31.5, -112,27, -110,23, -112,25, -115,29, -117,32.5, -120.5,34.5, -122.5,37.5, -124,40.5, -124,46, -124.5,48.3, -127,50.5, -130,54, -134,57.5, -139,59.5, -145,60.5, -152,59, -158,57, -163,54.8, -158,58.5, -162,60, -165,62, -161,64.5, -168,65.5 },
            new[] { -73,78, -60,82, -30,83.5, -20,80, -18,75, -22,70, -33,68, -42,60, -48,61, -53,66, -55,70, -68,76 },
            new[] { -77.5,8.5, -72,12, -64,10.5, -60,8.5, -52,5, -50,0, -44,-2.5, -35,-5.5, -35,-9, -39,-15, -41,-22, -48,-25.5, -49,-29, -53,-34, -58,-34.5, -57,-38, -62,-39, -65,-42, -67.5,-46, -69,-51, -68.5,-54, -72,-53.5, -75,-50, -74,-44, -73,-38, -71.5,-30, -70.5,-18.5, -76,-14, -81,-6, -80,-2, -78.5,2 },
            new[] { -9.5,37, -9,43.5, -1.5,43.5, -4.5,48.5, 2,51, 5,53.5, 8.5,57, 10.5,57.7, 11,59.5, 5,58.5, 5,62, 14,67.5, 20,70, 28,71, 40,67.5, 44,68.5, 60,69, 68,69, 73,72.5, 80,73, 88,75.5, 100,77, 113,74, 130,71.5, 140,72.5, 160,70, 170,70, 180,68.5, 180,65, 165,60, 160,54, 156,51, 150,59, 142,59, 137,54, 141,52, 140,48, 135,43, 130,42.5, 129,39, 127.5,39.5, 126.5,35, 129,35.2, 126,34.5, 125,37.5, 125,40, 121.5,39, 118,38.5, 119,37, 122.5,37, 120.5,34, 121.5,31, 122,29.5, 119,25.5, 114,22.3, 110.5,21, 108,21.5, 106,19, 109,15, 108.5,11.5, 105,8.7, 105,10.5, 101,13, 100,10, 103,5, 104,1.5, 101,3, 98.5,8, 98.5,13, 97,17, 94.5,16, 94,19, 91.5,22.5, 88,21.5, 86.5,20, 84,18, 80.5,15, 80,10, 77.5,8, 76,10.5, 73,17, 72.8,21, 70,21, 67,24.5, 62,25, 57,25.8, 56.5,27, 51,27.8, 49,30, 48,29.5, 50,26, 51.5,24.5, 54,24, 56.3,26, 57,23.5, 59.8,22.5, 55.5,17, 52,16, 45,12.8, 43,13, 39,21, 35,28, 34.8,29.5, 34.5,31.3, 36,34.5, 36,36.5, 30.5,36.5, 27,37, 26.3,40, 23.5,40, 24,38, 22.5,36.5, 21,38.5, 19.5,41.5, 13.5,45.5, 12.3,45, 16,41, 18.5,40, 16,38, 15.7,40, 12.5,41.8, 10,44, 7,43.5, 3.5,43.3, 3,42, 0,39, -0.5,38, -2,36.7, -5.5,36 },
            new[] { -9.5,35.8, -2,35.2, 10,37, 11,33.5, 20,30.5, 32,31.2, 32.5,29.5, 35,24, 37.2,20, 39,15.5, 43,12.5, 51,12, 51,10.5, 47,4, 41,-2, 39.5,-8, 40.5,-15, 35,-20, 35.5,-24.5, 32.5,-28.5, 28,-33, 20,-34.8, 18,-32, 14.5,-22.5, 12,-17, 13.5,-11, 12,-5, 9,-1, 9.5,4, 5,6, -2,5, -8,4.5, -13,8, -17,14.5, -16.5,19.5, -13,27.5, -9.8,30 },
            new[] { 44,-25, 47,-25, 50,-15.5, 49.5,-12, 47,-15, 44,-20 },
            new[] { 114,-22, 114,-26, 115,-34, 118,-35, 123,-34, 129,-31.5, 135,-34.8, 138,-35.5, 140,-38, 146,-39, 150,-37.5, 153,-31, 153,-25, 146,-19, 145.5,-14.5, 142.5,-10.8, 141.5,-17, 136,-12, 132,-11.5, 129.5,-15, 125,-14.5, 122,-18 },
            new[] { 172.7,-34.5, 178.5,-37.5, 175,-41.5, 174.5,-39, 173,-37 }, new[] { 172.5,-40.5, 174,-41.5, 171,-44.5, 169,-46.5, 166.5,-46, 170.5,-43.5 },
            new[] { 130,31, 132,33.5, 135,34, 140,35, 141,38.5, 142,40, 141,41.5, 140,40, 139.5,38, 136.5,37, 132,35.5, 130,33.5 }, new[] { 140,42, 143,42, 145.5,43.5, 142,45.5, 141.5,43.5 },
            new[] { -5.5,50, 1.5,51, 1.7,53, -0.5,54.5, -2,57.5, -3.5,58.6, -5.5,58, -6,56, -3,55, -3,54, -4.5,53.3, -4,51.5 }, new[] { -10,52, -6,52, -6,54.5, -8,55.3, -10,54 },
            new[] { -24,65.5, -18,66.3, -13.5,65, -18,63.5, -22,63.8 },
            new[] { 95,5.5, 98,4, 104,-2, 106,-6, 102,-4, 97,1 }, new[] { 109,1.5, 114,4.5, 117.5,7, 119,5, 118,1, 116,-3.5, 111,-3, 109,-1.5 }, new[] { 105.5,-6.5, 114.5,-7.8, 114.5,-8.7, 106,-7.5 },
            new[] { 131,-1, 138,-1.5, 145,-4.5, 150,-10.5, 146,-8, 141,-9, 138,-8, 134,-4, 132,-2.5 }, new[] { 120,18.5, 122,18.5, 122,14, 124,12.5, 120.5,14, 120,16 },
            new[] { -80,73, -68,70, -62,66, -65,62.5, -72,64, -78,65, -90,70 }, new[] { -118,72, -105,73, -101,69, -115,68.5 }, new[] { -90,77.0, -78,79, -62,82, -80,83, -92,81 },
            new[] { -59,47.5, -55,47, -53,47, -53,49.5, -56,51.5, -59,48.5 }, new[] { -85,22, -78,23, -74,20, -78,20, -82,22.5 },
        };
        static readonly double[][] Seas =
        {
            new[] { 28,41.5, 41.5,41, 41,43.5, 37,45, 33,46, 30.5,46.5, 28.5,44 },
            new[] { 47,45, 53,47, 53,41, 54,37, 50,37, 49,40, 47.5,42 },
        };

        readonly VisualElement _map = new VisualElement();       // exactly the view's aspect, fitted inside this element
        readonly Dictionary<string, VisualElement> _pins = new Dictionary<string, VisualElement>();
        readonly Dictionary<string, Label> _tags = new Dictionary<string, Label>();
        MapRegion _view = MapRegion.All[0];
        Func<string, bool> _enabled = _ => true;
        string _selected, _hover;
        /// <summary>Called with a location id when its pin is clicked.</summary>
        public Action<string> OnPick;

        public MapRegion View => _view;

        public FoilLabWorldMap(Func<string, bool> enabled)
        {
            _enabled = enabled ?? _enabled;
            style.flexGrow = 1; style.overflow = Overflow.Hidden; style.alignItems = Align.Center; style.justifyContent = Justify.Center;
            _map.style.overflow = Overflow.Hidden;
            _map.style.borderTopLeftRadius = _map.style.borderTopRightRadius = _map.style.borderBottomLeftRadius = _map.style.borderBottomRightRadius = 14;
            _map.style.borderTopWidth = _map.style.borderBottomWidth = _map.style.borderLeftWidth = _map.style.borderRightWidth = 1;
            var edge = new Color(1, 1, 1, 0.10f);
            _map.style.borderTopColor = _map.style.borderBottomColor = _map.style.borderLeftColor = _map.style.borderRightColor = edge;
            _map.generateVisualContent += Draw;
            Add(_map);
            foreach (var l in FoilLabLocations.All) BuildPin(l);
            RegisterCallback<GeometryChangedEvent>(_ => Fit());
            _map.RegisterCallback<GeometryChangedEvent>(_ => PlacePins());
        }

        public void SetView(string id) { _view = MapRegion.Find(id); Fit(); Reposition(); _map.MarkDirtyRepaint(); }
        public void SetSelected(string id) { _selected = id; Restyle(); _map.MarkDirtyRepaint(); }

        void Fit()
        {
            float aw = resolvedStyle.width, ah = resolvedStyle.height;
            if (float.IsNaN(aw) || float.IsNaN(ah) || aw < 10 || ah < 10) return;
            float asp = (float)_view.Aspect, w = aw, h = aw / asp;
            if (h > ah) { h = ah; w = ah * asp; }
            _map.style.width = w; _map.style.height = h;
            _map.MarkDirtyRepaint();
        }

        Vector2 Proj(double lat, double lon, Vector2 size) =>
            new Vector2((float)((lon - _view.LonMin) / (_view.LonMax - _view.LonMin)) * size.x, (float)((_view.LatMax - lat) / (_view.LatMax - _view.LatMin)) * size.y);

        void BuildPin(FoilLabLocation l)
        {
            var pin = new VisualElement { pickingMode = PickingMode.Ignore };
            pin.style.position = Position.Absolute; pin.style.width = 0; pin.style.height = 0;
            var dot = new Button(() => { OnPick?.Invoke(l.Id); }) { text = "", tooltip = l.Name };
            var s = dot.style;
            s.position = Position.Absolute; s.width = 18; s.height = 18; s.left = -9; s.top = -9;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 9;
            s.borderTopWidth = s.borderBottomWidth = s.borderLeftWidth = s.borderRightWidth = 2;
            s.marginLeft = s.marginRight = s.marginTop = s.marginBottom = 0; s.paddingLeft = s.paddingRight = s.paddingTop = s.paddingBottom = 0;
            dot.RegisterCallback<PointerEnterEvent>(_ => { _hover = l.Id; Restyle(); });
            dot.RegisterCallback<PointerLeaveEvent>(_ => { if (_hover == l.Id) _hover = null; Restyle(); });
            pin.Add(dot);
            var tag = new Label(l.Name) { pickingMode = PickingMode.Ignore };
            tag.style.position = Position.Absolute; tag.style.left = 14; tag.style.top = -10; tag.style.fontSize = 12; tag.style.whiteSpace = WhiteSpace.NoWrap;
            tag.style.color = Color.white; tag.style.backgroundColor = new Color(0.02f, 0.05f, 0.09f, 0.88f);
            tag.style.paddingLeft = tag.style.paddingRight = 7; tag.style.paddingTop = tag.style.paddingBottom = 2;
            tag.style.borderTopLeftRadius = tag.style.borderTopRightRadius = tag.style.borderBottomLeftRadius = tag.style.borderBottomRightRadius = 8;
            pin.Add(tag);
            _map.Add(pin); _pins[l.Id] = pin; _tags[l.Id] = tag;
        }

        void Reposition() => _map.schedule.Execute(PlacePins).ExecuteLater(0);
        void PlacePins()
            {
                var size = new Vector2(_map.resolvedStyle.width, _map.resolvedStyle.height);
                foreach (var l in FoilLabLocations.All)
                {
                    var p = Proj(l.Lat, l.Lon, size); var pin = _pins[l.Id];
                    pin.style.left = p.x; pin.style.top = p.y;
                    pin.style.display = p.x >= -4 && p.y >= -4 && p.x <= size.x + 4 && p.y <= size.y + 4 ? DisplayStyle.Flex : DisplayStyle.None;
                }
                Restyle();
            }

        void Restyle()
        {
            foreach (var l in FoilLabLocations.All)
            {
                var pin = _pins[l.Id]; var dot = (Button)pin[0]; var tag = _tags[l.Id];
                bool sel = l.Id == _selected, hov = l.Id == _hover, ok = _enabled(l.Id);
                var fill = sel ? Accent : ok ? new Color(0.95f, 0.78f, 0.35f) : new Color(0.45f, 0.5f, 0.56f);
                dot.style.backgroundColor = new Color(fill.r, fill.g, fill.b, sel ? 1f : 0.85f);
                var bc = sel ? Color.white : new Color(0, 0, 0, 0.55f);
                dot.style.borderTopColor = dot.style.borderBottomColor = dot.style.borderLeftColor = dot.style.borderRightColor = bc;
                float sc = sel ? 1.35f : hov ? 1.2f : 1f; dot.style.scale = new Scale(new Vector3(sc, sc, 1));
                tag.style.display = sel || hov ? DisplayStyle.Flex : DisplayStyle.None;
                pin.BringToFront();
                if (sel) pin.BringToFront();
            }
        }

        void Draw(MeshGenerationContext mgc)
        {
            var size = new Vector2(_map.resolvedStyle.width, _map.resolvedStyle.height);
            if (size.x < 4 || size.y < 4) return;
            var p = mgc.painter2D;
            p.fillColor = Sea; p.BeginPath(); p.MoveTo(Vector2.zero); p.LineTo(new Vector2(size.x, 0)); p.LineTo(size); p.LineTo(new Vector2(0, size.y)); p.ClosePath(); p.Fill();
            // graticule
            p.strokeColor = Grid; p.lineWidth = 1;
            double step = _view.Id == "world" ? 30 : 10;
            for (double lon = Math.Ceiling(_view.LonMin / step) * step; lon <= _view.LonMax; lon += step) { p.BeginPath(); p.MoveTo(Proj(_view.LatMax, lon, size)); p.LineTo(Proj(_view.LatMin, lon, size)); p.Stroke(); }
            for (double lat = Math.Ceiling(_view.LatMin / step) * step; lat <= _view.LatMax; lat += step) { p.BeginPath(); p.MoveTo(Proj(lat, _view.LonMin, size)); p.LineTo(Proj(lat, _view.LonMax, size)); p.Stroke(); }
            p.lineJoin = LineJoin.Round;
            foreach (var poly in Lands) Poly(p, poly, size, Land, LandEdge);
            foreach (var poly in Seas) Poly(p, poly, size, Sea, LandEdge);
            // routes
            foreach (var l in FoilLabLocations.All)
            {
                if (l.Route == null) continue;
                p.strokeColor = new Color(Accent.r, Accent.g, Accent.b, l.Id == _selected ? 0.95f : 0.45f); p.lineWidth = l.Id == _selected ? 3f : 2f;
                for (int i = 0; i + 1 < l.Route.Length; i++)
                {
                    if (i % 2 == 1) continue;   // dashed
                    p.BeginPath(); p.MoveTo(Proj(l.Route[i].lat, l.Route[i].lon, size)); p.LineTo(Proj(l.Route[i + 1].lat, l.Route[i + 1].lon, size)); p.Stroke();
                }
            }
        }

        void Poly(Painter2D p, double[] pts, Vector2 size, Color fill, Color edge)
        {
            p.fillColor = fill; p.strokeColor = edge; p.lineWidth = 1.2f;
            p.BeginPath();
            for (int i = 0; i + 1 < pts.Length; i += 2)
            {
                var v = Proj(pts[i + 1], pts[i], size);
                if (i == 0) p.MoveTo(v); else p.LineTo(v);
            }
            p.ClosePath(); p.Fill(); p.Stroke();
        }
    }
}
