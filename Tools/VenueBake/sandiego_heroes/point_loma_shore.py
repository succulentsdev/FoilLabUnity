# point_loma_shore.py: Point Loma bay (east) shore seen from the Point Loma route 0.3-3 km out: Naval Base Point Loma submarine base waterfront
# (two finger piers with a shed and a nested submarine each, and the four big waterfront sheds that are flat OSM boxes today) plus the Cabrillo
# National Monument visitor buildings on the ridge. exec'd into blender_sandiego_heroes.py. Far-field read only: only the east/bay faces get detail.
# Sheds: footprints = min-area rectangles fitted to the OSM building ways (bay.osm ids 1308100705, 1308100976, 1308100977, 1174547120; lat, lon,
# angle of the u axis deg CCW from east, half-u, half-v m); the hero is turned to heading 90-ang so its keep-out is the rectangle itself.
# OSM heights are absent here: eaves 9-11 m are estimates. Piers are NOT in OSM (no man_made=pier way): positions are ESTIMATED from the building
# line / the mid-DEM shore (+-40 m); pier length/width and the 110 m submarines are generic. Cabrillo: OSM ways 48980197 (visitor centre), 48980198,
# 48980200 (library), 1177252038; heights 5-6 m estimated. Not built: backsides, the Ballast Point tip, anything on the Pacific (west) side.
_PL_SHEDS = [
    ("Point Loma Sub Base Shed 1", 32.683028, -117.237893, 156, 22.7, 78.9, 9.0, 3.0),
    ("Point Loma Sub Base Shed 2", 32.684901, -117.237777, 42, 20.7, 60.5, 9.0, 3.0),
    ("Point Loma Sub Base Shed 3", 32.685178, -117.237243, 135, 44.9, 29.3, 11.0, 3.5),
    ("Point Loma Sub Base Shed 4", 32.686144, -117.237908, 135, 37.1, 20.2, 9.0, 3.0)]

def _pl_shed(name, lat, lon, ang, hx, hy, eave, rise):
    a = math.radians(ang); c, s = math.cos(a), math.sin(a)
    h = Hero(name, lat, lon, 90.0 - ang, hx + 3.0, hy + 3.0)
    h.box("concrete", -hx, hx, -hy, hy, SK, eave, top=False)
    gable(h, -hx, hx, -hy, hy, eave, eave + rise, along=("x" if hx >= hy else "y"), wall="concrete", g="roof", over=0.5)
    bay = (1.0, -0.3)                                  # the bay lies east / south-east
    dz = eave - 2.5
    if hx >= hy:
        sg = 1 if sg_dot((-s, c), bay) >= 0 else -1
        L = hx - 5.0; y = sg * (hy + 0.12)
        _face(h, "darkglass", [(-L, y, 0.5), (L, y, 0.5), (L, y, dz), (-L, y, dz)], (0, sg, 0))
        for k in range(-1, 2):                         # door piers
            h.beam("concrete", (L * k / 1.0, sg * (hy + 0.3), 0.0), (L * k / 1.0, sg * (hy + 0.3), dz + 1.0), 0.5)
    else:
        sg = 1 if sg_dot((c, s), bay) >= 0 else -1
        L = hy - 5.0; x = sg * (hx + 0.12)
        _face(h, "darkglass", [(x, -L, 0.5), (x, L, 0.5), (x, L, dz), (x, -L, dz)], (sg, 0, 0))
        for k in range(-1, 2):
            h.beam("concrete", (sg * (hx + 0.3), L * k / 1.0, 0.0), (sg * (hx + 0.3), L * k / 1.0, dz + 1.0), 0.5)

def sg_dot(a, b): return a[0] * b[0] + a[1] * b[1]

def _pl_sub(h, cx, cy, L=110.0, R=6.2):
    """Submarine alongside (x east): the upper half of a tapered whale-back hull, a fin and a rudder."""
    st = [(-1.0, 0.18), (-0.82, 0.7), (-0.4, 1.0), (0.45, 1.0), (0.8, 0.72), (1.0, 0.2)]
    n = 4
    P = lambda i, k: (cx + st[i][0] * L / 2, cy + st[i][1] * R * math.cos(math.pi * k / n), 0.6 + st[i][1] * R * 0.55 * math.sin(math.pi * k / n))
    for i in range(len(st) - 1):
        for k in range(n):
            h.quad("steel", P(i, k), P(i, k + 1), P(i + 1, k + 1), P(i + 1, k))
    h.box("steel", cx - 18, cx - 6, cy - 1.4, cy + 1.4, 3.0, 8.0)                       # fin (sail)
    h.box("metal", cx - 12, cx - 6, cy - 0.3, cy + 0.3, 8.0, 8.4)

def _pl_pier(name, lat, lon, L, w, shed_side, sub_side):
    h = Hero(name, lat, lon, 90.0, L / 2 + 3.0, w / 2 + 28.0, on_water=True)
    h.box("concrete", -L / 2, L / 2, -w / 2, w / 2, 1.2, 3.0)                           # deck slab
    h.box("wood", -L / 2, L / 2, -w / 2 + 0.8, w / 2 - 0.8, -2.0, 1.2, top=False)         # pile bents (dark band under the deck)
    sy = shed_side * (w / 2 - 6.0)
    h.box("stucco", -L / 2 + 10, L / 2 - 20, sy - 5.0, sy + 5.0, 3.0, 8.5, top=False)
    gable(h, -L / 2 + 10, L / 2 - 20, sy - 5.0, sy + 5.0, 8.5, 10.5, along="x", wall="stucco", g="roof", over=0.4)
    face = sy + shed_side * 5.12
    _face(h, "darkglass", [(-L / 2 + 14, face, 3.4), (L / 2 - 24, face, 3.4), (L / 2 - 24, face, 6.5), (-L / 2 + 14, face, 6.5)], (0, shed_side, 0))
    _pl_sub(h, 6.0, sub_side * (w / 2 + 6.5))
    return h

# the nested submarine's rounded hull sits half-submerged beside the deck edge (z 0.6 is just proud of the water)
_pl_pier("Point Loma Sub Pier A", 32.6880, -117.23759, 170.0, 16.0, 1, -1)
_pl_pier("Point Loma Sub Pier B", 32.6915, -117.23850, 150.0, 16.0, -1, 1)
for _s in _PL_SHEDS: _pl_shed(*_s)

def cabrillo_visitor():
    lat0, lon0, ang = 32.674843, -117.239509, 162.0
    a = math.radians(ang); c, s = math.cos(a), math.sin(a)
    mlat = R * math.pi / 180; mlon = mlat * math.cos(math.radians(lat0))
    h = Hero("Cabrillo Visitor Center", lat0, lon0, 90.0 - ang, 45.0, 38.0)
    for lat, lon, an, hx, hy, ht in ((32.674843, -117.239509, 162, 14.4, 9.5, 6.0), (32.67465, -117.239724, 159, 10.5, 10.6, 5.5),
                                     (32.674488, -117.239499, 162, 6.2, 17.4, 5.5), (32.674547, -117.239622, 69, 25.2, 8.9, 4.5)):
        e, n = (lon - lon0) * mlon, (lat - lat0) * mlat
        u, v = e * c + n * s, -e * s + n * c
        da = math.radians(an - ang)
        h.obox("stucco", u, v, da, hx, hy, SK, ht, top=False)
        h.obox("roof", u, v, da, hx + 0.5, hy + 0.5, ht, ht + 0.4)
        if hx > 10: h.obox("darkglass", u, v, da, hx + 0.1, hy + 0.1, 1.6, ht - 1.4, top=False)
cabrillo_visitor()
