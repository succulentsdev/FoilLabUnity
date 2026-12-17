# south_bay_shore.py: National City / Chula Vista bay shore, seen from the bay (NW / W faces only; nothing here is modelled behind the water-facing side).
# exec'd into blender_sandiego_heroes.py (Hero, helpers, gable, SK). Footprints are the OSM ways in ArtSource/OSM2World/bay.osm, as (east, north) metres about
# the way centroid (111000 / 93500 m per degree), simplified to oriented rectangles for the sheds. Heights are estimates (OSM has none): sheds 11 m with a low
# ribbed roof and a dark door band on the water-facing long side; Gaylord Pacific is 81 m (22 levels per OSM).
#   * Gaylord Pacific Resort (OSM 1303723229, 32.628273,-117.104237): ring prism, dark lobby/podium storey, precast shaft, window bands + a poured fascia on the
#     NW-facing wall runs only, setback crown and a roof plant block.
#   * 5 port warehouses (OSM 103001753/754/748, 337410927, 337410919): the ones on / near the west wharf and the bayfront.
#   * 2 ship-to-shore container cranes at the west wharf edge of the National City Marine Terminal (position estimated from the DEM tile: edge at about
#     lon -117.1222, lat 32.6535-32.656; boom out over the water to the west).
import math as _m

_SB_LAT, _SB_LON = 111000.0, 93500.0

def _sb_off(lat, lon, de, dn): return lat + dn / _SB_LAT, lon + de / _SB_LON

def _sb_rect(ring):
    """Minimum-area oriented rectangle of an (e, n) ring: (centre e, centre n, theta (rad, long axis angle CCW from east), half long, half short)."""
    best = None
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        t = _m.atan2(b[1] - a[1], b[0] - a[0]); c, s = _m.cos(t), _m.sin(t)
        u = [p[0] * c + p[1] * s for p in ring]; v = [-p[0] * s + p[1] * c for p in ring]
        w, d = max(u) - min(u), max(v) - min(v)
        if best is None or w * d < best[0]: best = (w * d, t, (max(u) + min(u)) / 2, (max(v) + min(v)) / 2, w / 2, d / 2)
    _, t, cu, cv, hu, hv = best
    if hv > hu: t += _m.pi / 2; cu, cv, hu, hv = cv, -cu, hv, hu
    c, s = _m.cos(t), _m.sin(t)
    # recompute the centre in (e, n) for the final axis
    u = [p[0] * c + p[1] * s for p in ring]; v = [-p[0] * s + p[1] * c for p in ring]
    cu, cv = (max(u) + min(u)) / 2, (max(v) + min(v)) / 2
    return (cu * c - cv * s, cu * s + cv * c, t, (max(u) - min(u)) / 2, (max(v) - min(v)) / 2)

def sb_shed(name, lat, lon, ring, H=11.0):
    ce, cn, t, hx, hy = _sb_rect(ring)
    la, lo = _sb_off(lat, lon, ce, cn)
    bearing = (90.0 - _m.degrees(t)) % 360.0            # compass bearing of the long axis (local x)
    h = Hero(name, la, lo, bearing, hx + 3.0, hy + 3.0)
    th = _m.radians(bearing)
    # local +y is "left of heading": ENU direction (-cos th, sin th); the water side is the long wall whose outward normal points most to the NW
    ny_e, ny_n = -_m.cos(th), _m.sin(th)
    side = 1.0 if (-ny_e + ny_n) > 0 else -1.0           # +1: the +y wall faces the water
    h.box("precast", -hx, hx, -hy, hy, SK, H, top=False)
    h.box("concrete", -hx, hx, -hy, hy, H - 1.2, H, top=False)    # parapet / eave fascia band
    gable(h, -hx, hx, -hy, hy, H, H + min(2.6, hy * 0.18), along="x", wall="precast", g="roof", over=0.4)
    yf = side * (hy + 0.12)
    n = max(3, int(2 * hx // 22)); w = 2 * hx / n
    for k in range(n):                                    # dark roll-up door band, one panel per bay
        x0 = -hx + w * k + w * 0.2; x1 = -hx + w * (k + 1) - w * 0.2
        a, b = (x0, yf, 0.0), (x1, yf, 0.0)
        pts = [a, b, (x1, yf, 5.4), (x0, yf, 5.4)]
        h.poly("metal", pts if side < 0 else pts[::-1])

def sb_crane(name, lat, lon, gauge=15.0, reach=52.0, back=24.0, hz=46.0):
    """Ship-to-shore gantry, heading 90 (x east, y north): boom out to the west (-x), rails run N-S."""
    h = Hero(name, lat, lon, 90.0, reach + 6.0, gauge + 6.0)
    for sx in (-9.0, 9.0):
        for sy in (-gauge, gauge):
            h.beam("steel", (sx, sy, 0.0), (sx * 0.8, sy, hz), 0.95)       # legs, slight inward rake
    for sy in (-gauge, gauge):
        h.beam("steel", (-8.0, sy, hz - 3.0), (8.0, sy, hz - 3.0), 0.9)    # portal girders
    h.beam("steel", (-reach, 0.0, hz + 2.0), (back, 0.0, hz + 2.0), 1.1)   # boom + back reach on the trolley rail
    h.obox("paint", 0.0, 0.0, 0.0, 6.0, 4.0, hz + 1.0, hz + 8.0)           # machinery house / cab
    h.obox("darkglass", -2.5, 0.0, 0.0, 1.0, 4.1, hz + 3.0, hz + 6.0, top=False)

# ---- Gaylord Pacific Resort ---------------------------------------------------------------------------------------------------------------
GAYLORD = (32.628273, -117.104237, [(-16.4, 33.7), (-2.7, 27.4), (-0.3, 25.7), (1.2, 23.7), (6.7, 7.6), (5.5, 5.0), (6.3, 2.2), (14.9, -28.3), (17.1, -30.4),
    (18.2, -32.9), (22.6, -46.8), (22.9, -49.3), (21.9, -51.8), (14.6, -65.2), (8.3, -80.4), (7.5, -83.8), (8.2, -87.2), (19.8, -120.8), (44.5, -114.5),
    (33.6, -82.5), (46.3, -57.2), (61.7, -51.5), (29.3, 47.2), (14.8, 42.4), (6.0, 46.9), (-12.0, 102.8), (-46.1, 91.8), (-46.6, 93.3), (-48.4, 92.7),
    (-57.2, 89.9), (-55.7, 85.7), (-60.5, 84.2), (-45.2, 31.8), (-21.4, 21.1), (-19.2, 27.7)])

def sb_gaylord(lat, lon, ring, H=81.0):
    ring = ccw(ring)
    kx = max(abs(p[0]) for p in ring) + 3.0; ky = max(abs(p[1]) for p in ring) + 3.0
    h = Hero("Gaylord Pacific Resort", lat, lon, 90.0, kx, ky)
    pod, crown0 = 9.0, H - 5.0
    h.prism("darkglass", ring, SK, pod, top=False)
    h.prism("precast", ring, pod, crown0, top=False)
    h.prism("glass", ring, crown0, H, top_g="roof", bottom=False)         # darker top floor band
    c = centroid(ring)
    h.obox("concrete", c[0], c[1], 0.0, 9.0, 6.0, H, H + 4.0)             # roof plant
    # window bands + fascia on wall runs facing the water (NW half-plane); longer runs only
    floors = 15; pitch = (crown0 - pod) / floors
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        L = _m.hypot(b[0] - a[0], b[1] - a[1])
        if L < 18.0: continue
        tx, ty = (b[0] - a[0]) / L, (b[1] - a[1]) / L; nx, ny = ty, -tx
        if -nx + ny < 0.25: continue                                       # not facing NW/W/N
        p0 = (a[0] + tx * 1.5 + nx * 0.15, a[1] + ty * 1.5 + ny * 0.15); p1 = (b[0] - tx * 1.5 + nx * 0.15, b[1] - ty * 1.5 + ny * 0.15)
        for k in range(1, floors + 1, 2):
            z1 = pod + pitch * k; z0 = z1 - 0.7
            h.quad("concrete", (p0[0], p0[1], z0), (p1[0], p1[1], z0), (p1[0], p1[1], z1), (p0[0], p0[1], z1))
        for k in range(0, floors, 2):                                      # dark glazing band between the fascias
            z0 = pod + pitch * k + 1.2; z1 = z0 + pitch * 0.9
            h.quad("window", (p0[0], p0[1], z0), (p1[0], p1[1], z0), (p1[0], p1[1], z1), (p0[0], p0[1], z1))

sb_gaylord(*GAYLORD)

# ---- port warehouses (water-facing long wall only gets the door band) ------------------------------------------------------------------------
sb_shed("NC Marine Terminal shed A", 32.653392, -117.118156, [(-45.3, -85.0), (-75.2, 60.2), (45.3, 85.0), (75.2, -60.2)])
sb_shed("NC Marine Terminal shed B", 32.655216, -117.11944, [(-67.9, 26.0), (52.2, 50.6), (67.9, -26.0), (-52.2, -50.6)])
sb_shed("NC Marine Terminal shed C", 32.656725, -117.119682, [(-41.4, -26.2), (-46.4, 15.9), (41.4, 26.2), (46.4, -15.9)])
sb_shed("NC bayfront warehouse D", 32.659041, -117.116662, [(16.0, 41.2), (-38.3, 23.5), (-43.2, 1.2), (-18.5, -74.2), (59.8, -48.6), (34.7, 28.2)], H=13.0)
sb_shed("NC bayfront warehouse E", 32.662567, -117.113225, [(8.9, 79.2), (-53.6, 59.1), (-8.9, -79.2), (53.6, -59.1)], H=12.0)

# ---- ship-to-shore cranes at the west wharf edge ----------------------------------------------------------------------------------------------
sb_crane("NC Marine Terminal crane 1", 32.6560, -117.1219)
sb_crane("NC Marine Terminal crane 2", 32.6542, -117.1219)
