# barrio_logan.py: Barrio Logan / Tenth Avenue Marine Terminal / NASSCO / BAE shipyard waterfront (the NE shore of the bay under the Coronado
# Bridge, seen from the water to the SW). exec'd into blender_sandiego_heroes.py. Far-field read only: the water-facing (SW) long face of each big
# shipyard / terminal shed gets a dark door band + pilasters, a low-pitch ribbed-look gable roof and a roof vent; plus 3 wharf gantry cranes.
# Footprints = min-area rectangles fitted to OSM extrusions in Resources/Skylines/sandiego.bytes (lat, lon, angle of the u axis deg CCW from east,
# half-u, half-v m, OSM height) in the front row (nothing between them and the bay). Each hero keep-out clears the flat OSM box under it.
# Not built (not visible from the water / no data): backsides, yards, the floating drydocks (position of the dock mooring is not in the OSM data).
# ESTIMATED: crane positions (wharf edge ~ 24 m SW of the shed face) and heights (real NASSCO/BAE gantries ~ 40-60 m), shed eave heights (OSM 8-16 m;
# shipyard halls raised to the OSM height + 2 m eave so the gable reads).
SHEDS = [
    # name, lat, lon, ang, hu, hv, eave
    ("TAMT Transit Shed",   32.698594, -117.154405, 141, 149.0, 62.0, 13.0),
    ("TAMT Shed 2",         32.701579, -117.150956, 141,  77.1, 27.7, 11.0),
    ("TAMT Shed 3",         32.703533, -117.151910, 141,  73.6, 31.9, 14.0),
    ("Barrio Logan Shed",   32.700678, -117.149642,  49,  25.7, 46.1, 12.0),
    ("NASSCO Shed 1",       32.693768, -117.146051,  57,  53.4, 29.7, 12.0),
    ("NASSCO Shed 2",       32.691225, -117.142493,  57,  59.4, 24.8, 10.0),
    ("BAE Shed 1",          32.690430, -117.138280,  56,  31.1, 35.8, 14.0),
    ("BAE Shed 2",          32.690077, -117.133833,  89,  16.3, 68.6, 14.0),
]
# wharf gantry cranes: name, lat, lon, boom bearing deg (compass, out over the water), height of the portal, boom reach
CRANES = [("NASSCO Gantry Crane", 32.6933, -117.1479, 225.0, 46.0, 46.0),
          ("BAE Gantry Crane", 32.6903, -117.1402, 220.0, 38.0, 40.0),
          ("TAMT Wharf Crane", 32.6992, -117.1560, 225.0, 34.0, 38.0)]

def _bl_shed(name, lat, lon, ang, hx, hy, EAVE):
    th = math.radians(ang); c, s = math.cos(th), math.sin(th)
    R = lambda u, v, z=0.0: (c * u - s * v, s * u + c * v, z)
    kx = abs(c) * hx + abs(s) * hy + 3.0; ky = abs(s) * hx + abs(c) * hy + 3.0
    h = Hero(name, lat, lon, 90.0, kx, ky)
    h.prism("steel", [R(-hx, -hy)[:2], R(hx, -hy)[:2], R(hx, hy)[:2], R(-hx, hy)[:2]], SK, EAVE, top=False)
    def fq(g, pts, want):
        n = cross(tuple(pts[1][i] - pts[0][i] for i in range(3)), tuple(pts[2][i] - pts[0][i] for i in range(3)))
        if sum(n[i] * want[i] for i in range(3)) < 0: pts = list(reversed(pts))
        h.poly(g, pts)
    o, RISE = 0.4, 2.2 + 0.04 * min(hx, hy) * 2
    top = EAVE + RISE
    long_u = hx >= hy                        # ridge along u when u is the long axis
    if long_u:
        for sg in (-1, 1):
            fq("roof", [R(-hx - o, sg * (hy + o), EAVE - 0.3), R(hx + o, sg * (hy + o), EAVE - 0.3), R(hx + o, 0, top), R(-hx - o, 0, top)], (-s * sg, c * sg, 1.0))
        for su in (-1, 1): fq("steel", [R(su * hx, -hy, EAVE), R(su * hx, hy, EAVE), R(su * hx, 0, top)], (c * su, s * su, 0))
    else:
        for sg in (-1, 1):
            fq("roof", [R(sg * (hx + o), -hy - o, EAVE - 0.3), R(sg * (hx + o), hy + o, EAVE - 0.3), R(0, hy + o, top), R(0, -hy - o, top)], (sg * c, sg * s, 1.0))
        for sv in (-1, 1): fq("steel", [R(-hx, sv * hy, EAVE), R(hx, sv * hy, EAVE), R(0, sv * hy, top)], (-s * sv, c * sv, 0))
    # the water-facing long face: the long-axis wall whose outward normal points most to the SW (-1,-1)
    if long_u: nrm = (-s, c); L = hx; sd = 1 if (-nrm[0] - nrm[1]) >= 0 else -1
    else:      nrm = (c, s);  L = hy; sd = 1 if (-nrm[0] - nrm[1]) >= 0 else -1
    L -= 6.0
    P = (lambda a, z, d: R(a, sd * (hy + d), z)) if long_u else (lambda a, z, d: R(sd * (hx + d), a, z))
    w = (-nrm[0] * 0 + nrm[0] * sd, nrm[1] * sd, 0)
    dz = min(EAVE - 3.0, 8.0)
    fq("darkglass", [P(-L, 0.0, 0.25), P(L, 0.0, 0.25), P(L, dz, 0.25), P(-L, dz, 0.25)], w)
    n = 4 if L > 40 else 2
    for k in range(n + 1):
        a = -L + 2 * L * k / n
        fq("concrete", [P(a - 0.7, 0.0, 0.5), P(a + 0.7, 0.0, 0.5), P(a + 0.7, EAVE - 0.5, 0.5), P(a - 0.7, EAVE - 0.5, 0.5)], w)   # pilaster strip
    if hx * hy > 2500: h.obox("metal", 0.0, 0.0, th, min(max(hx, hy) * 0.4, 14.0), 2.0, top, top + 1.4)   # roof vent / ridge monitor

def _bl_crane(name, lat, lon, bearing, H, reach):
    h = Hero(name, lat, lon, 90.0, reach + 12.0, reach + 12.0)
    a = math.radians(90.0 - bearing)      # boom direction (CCW from east)
    d = (math.cos(a), math.sin(a)); p = (-d[1], d[0])
    X = lambda t, w, z: (d[0] * t + p[0] * w, d[1] * t + p[1] * w, z)
    G, hw, hl = 8.0, 9.0, 7.0             # leg gauge (along rail), half width, half depth
    top = H - 6.0
    for st in (-1, 1):
        for sw_ in (-1, 1):
            h.beam("steel", X(st * hl, sw_ * hw, -1.0), X(st * hl * 0.8, sw_ * hw * 0.9, top), 0.9)
    h.obox("steel", 0.0, 0.0, a, hl * 0.9, hw * 0.95, top - 2.0, top + 1.0)       # portal deck / girders
    h.beam("metal", X(-hl * 0.8, 0, top + 3.0), X(reach, 0, top + 9.0), 1.4)       # boom, raised out over the water
    h.beam("metal", X(-hl * 0.8, 0, top + 3.0), X(-hl - 12.0, 0, top + 2.0), 1.2)  # backreach

for _bs in SHEDS: _bl_shed(*_bs)
for _bc in CRANES: _bl_crane(*_bc)
