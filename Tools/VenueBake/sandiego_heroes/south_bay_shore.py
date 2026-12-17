# south_bay_shore.py: National City / Chula Vista bay shore, seen from the bay (NW / W faces only; nothing here is modelled behind the water-facing side).
# exec'd into blender_sandiego_heroes.py (Hero, helpers, gable, SK). Footprints are the OSM ways in ArtSource/OSM2World/bay.osm, as (east, north) metres about
# the way centroid (111000 / 93500 m per degree), simplified to oriented rectangles for the sheds. Heights are estimates (OSM has none): sheds 11 m with a low
# ribbed roof; Gaylord Pacific is 81 m (22 levels per OSM) plus crown and plant.
#   * Gaylord Pacific Resort (OSM 1303723229, 32.628273,-117.104237; HKS, opened 2024, ~1,600 rooms, "wave" massing): ring prism, glazed lobby/convention
#     podium with a canopy and column rhythm, a curtain-wall guestroom shaft (floor spandrels, piers, seeded dark panes, balcony stacks on the water-facing
#     wall runs only), two setback crown tiers with a pale fascia, and a roof plant with cooling units and a mast.
#   * 5 port warehouses (OSM 103001753/754/748, 337410927, 337410919): the ones on / near the west wharf and the bayfront. Pasha auto terminal sheds:
#     ribbed-metal clad boxes with a low-pitch roof (standing ribs, skylight strips, ridge vent, turbines), gutter + downspouts, wall panel seams on a concrete
#     kick plate, roll-up doors on loading docks with bumpers, frames and man doors, on the water-facing long wall.
#   * 2 ship-to-shore container cranes at the west wharf edge of the National City Marine Terminal (position estimated from the DEM tile: edge at about
#     lon -117.1222, lat 32.6535-32.656; boom out over the water to the west): box legs with X bracing, portal ties, lattice boom + back reach, A-frame
#     with stays, machinery house, trolley with cab and spreader on its hoist ropes, wheel bogies.
import math as _m
import random as _r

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

def _sb_poly(h, g, pts, want):
    """Flat polygon whose normal is flipped to face `want` (a direction vector); saves hand-checking winding."""
    n = [0.0, 0.0, 0.0]
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1])
    h.poly(g, pts if sum(n[i] * want[i] for i in range(3)) >= 0 else pts[::-1])

def _sb_rib(h, g, a, b, w, off=(0.0, 0.0, 1.0)):
    """Thin double-sided ribbon from a to b, w wide along `off` (a lattice member seen from either side)."""
    p = [(a[i] - off[i] * w / 2, b[i] - off[i] * w / 2, b[i] + off[i] * w / 2, a[i] + off[i] * w / 2) for i in range(3)]
    q = [(p[0][k], p[1][k], p[2][k]) for k in range(4)]
    h.poly(g, q); h.poly(g, q[::-1])

# ---- sheds ----------------------------------------------------------------------------------------------------------------------------------
def sb_shed(name, lat, lon, ring, H=11.0):
    ce, cn, t, hx, hy = _sb_rect(ring)
    la, lo = _sb_off(lat, lon, ce, cn)
    bearing = (90.0 - _m.degrees(t)) % 360.0            # compass bearing of the long axis (local x)
    h = Hero(name, la, lo, bearing, hx + 3.0, hy + 3.0)
    th = _m.radians(bearing); rng = _r.Random(sum(ord(ch) * (i + 7) for i, ch in enumerate(name)))
    # local +y is "left of heading": ENU direction (-cos th, sin th); the water side is the long wall whose outward normal points most to the NW
    ny_e, ny_n = -_m.cos(th), _m.sin(th)
    side = 1.0 if (-ny_e + ny_n) > 0 else -1.0           # +1: the +y wall faces the water
    s = side
    rh = min(2.6, hy * 0.18); over = 0.4
    h.box("precast", -hx, hx, -hy, hy, SK, H, top=False)
    h.box("concrete", -hx, hx, -hy, hy, H - 1.2, H, top=False)    # parapet / eave fascia band
    gable(h, -hx, hx, -hy, hy, H, H + rh, along="x", wall="precast", g="roof", over=over)
    yw = s * (hy + 0.06)                                  # just proud of the water wall
    out = (0.0, s, 0.0)
    def wall(g, x0, x1, z0, z1, d=0.06):                 # a flat strip on the water wall
        y = s * (hy + d)
        _sb_poly(h, g, [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)], out)
    def end(g, sx, y0, y1, z0, z1, d=0.06):               # a flat strip on an end wall (sx = +1 / -1)
        x = sx * (hx + d)
        _sb_poly(h, g, [(x, y0, z0), (x, y1, z0), (x, y1, z1), (x, y0, z1)], (sx, 0.0, 0.0))
    # kick plate and a seeded mix of lighter / darker wall panels, then panel seams (steel-clad panel joints every 3 m)
    wall("concrete", -hx, hx, 0.0, 1.1, 0.09)
    npan = max(4, int(2 * hx // 6.0)); pw = 2 * hx / npan
    for k in range(npan):
        r = rng.random()
        if r < 0.22: wall("paint", -hx + pw * k + 0.1, -hx + pw * (k + 1) - 0.1, 1.1, H - 1.3, 0.04)
        elif r < 0.32: wall("concrete", -hx + pw * k + 0.1, -hx + pw * (k + 1) - 0.1, 1.1, H - 1.3, 0.04)
    nseam = int(2 * hx // 3.0)
    for k in range(1, nseam):
        x = -hx + 2 * hx * k / nseam; wall("steel", x - 0.05, x + 0.05, 0.0, H - 1.2, 0.11)
    for e in (-1, 1):                                      # end walls: kick plate, seams, a man door
        end("concrete", e, -hy, hy, 0.0, 1.1, 0.09)
        for k in range(1, int(2 * hy // 3.0)):
            y = -hy + 2 * hy * k / int(2 * hy // 3.0); end("steel", e, y - 0.05, y + 0.05, 0.0, H - 1.2, 0.11)
        end("metal", e, -1.0, 0.0, 0.0, 2.3, 0.14)
        end("concrete", e, -1.2, 0.2, 2.3, 2.55, 0.12)
    # roll-up doors on loading docks
    nd = max(3, int(2 * hx // 14.0)); dw = 2 * hx / nd
    for k in range(nd):
        xc = -hx + dw * (k + 0.5)
        if k % 5 == 4:                                      # a man door instead (with a pane)
            wall("steel", xc - 0.55, xc + 0.55, 0.0, 2.3, 0.12); wall("window", xc - 0.3, xc + 0.3, 1.2, 2.0, 0.15)
            wall("concrete", xc - 0.8, xc + 0.8, 2.3, 2.55, 0.14)
            continue
        z0 = 1.25; w2 = 2.15 + (0.35 if k % 3 == 0 else 0.0)
        wall("concrete", xc - w2 - 0.3, xc + w2 + 0.3, z0 + 4.15, z0 + 4.55, 0.14)          # header
        wall("concrete", xc - w2 - 0.3, xc - w2, z0, z0 + 4.15, 0.14); wall("concrete", xc + w2, xc + w2 + 0.3, z0, z0 + 4.15, 0.14)   # jambs
        wall("metal", xc - w2, xc + w2, z0, z0 + 4.15, 0.12)                                  # door leaf, slatted
        for zz in (z0 + 1.05, z0 + 2.1, z0 + 3.15): wall("steel", xc - w2, xc + w2, zz, zz + 0.07, 0.14)
        # dock platform, 1.25 m high, 2.6 m deep: front, top and the two ends only
        y1, y2 = s * (hy + 0.0), s * (hy + 2.6); xa, xb = xc - w2 - 0.9, xc + w2 + 0.9
        _sb_poly(h, "concrete", [(xa, y2, 0.0), (xb, y2, 0.0), (xb, y2, z0), (xa, y2, z0)], out)
        _sb_poly(h, "concrete", [(xa, y1, z0), (xb, y1, z0), (xb, y2, z0), (xa, y2, z0)], (0, 0, 1))
        _sb_poly(h, "concrete", [(xa, y1, 0.0), (xa, y2, 0.0), (xa, y2, z0), (xa, y1, z0)], (-1, 0, 0))
        _sb_poly(h, "concrete", [(xb, y1, 0.0), (xb, y2, 0.0), (xb, y2, z0), (xb, y1, z0)], (1, 0, 0))
        for bx in (xc - w2 + 0.2, xc + w2 - 0.6):                                            # rubber bumpers
            _sb_poly(h, "metal", [(bx, y2 + 0.02 * s, 0.35), (bx + 0.4, y2 + 0.02 * s, 0.35), (bx + 0.4, y2 + 0.02 * s, 1.0), (bx, y2 + 0.02 * s, 1.0)], out)
        if k % 3 == 1:                                                                        # a canopy over some doors
            ya, yb = s * (hy + 0.0), s * (hy + 3.0); z = z0 + 5.0
            _sb_poly(h, "metal", [(xc - 3.4, ya, z), (xc + 3.4, ya, z), (xc + 3.4, yb, z - 0.35), (xc - 3.4, yb, z - 0.35)], (0, 0, 1))
            _sb_poly(h, "metal", [(xc - 3.4, yb, z - 0.35), (xc + 3.4, yb, z - 0.35), (xc + 3.4, yb, z - 0.05), (xc - 3.4, yb, z - 0.05)], out)
    # gutter and downspouts
    ye = s * (hy + over + 0.05)
    _sb_poly(h, "steel", [(-hx - 0.1, ye, H - 0.28), (hx + 0.1, ye, H - 0.28), (hx + 0.1, ye, H + 0.12), (-hx - 0.1, ye, H + 0.12)], out)
    for k in range(int(2 * hx // 24) + 1):
        xs = -hx + 2.0 + k * 24.0
        if xs < hx - 1.0: wall("steel", xs - 0.12, xs + 0.12, 0.0, H - 0.3, 0.2)
    # roof: standing ribs (water-side slope), skylight strips, ridge vent, turbine vents
    L2 = hy + over; nrm = (0.0, s * rh, L2); nl = _m.hypot(rh, L2); nrm = tuple(v / nl for v in nrm)
    def slope(x, f, lift):                                # point on the water-side slope: f = 0 eave .. 1 ridge
        return (x, s * L2 * (1 - f), H + rh * f)
    def raised(p, k): return (p[0] + nrm[0] * k, p[1] + nrm[1] * k, p[2] + nrm[2] * k)
    nrib = int(2 * hx // 4.0)
    for k in range(nrib + 1):
        x = -hx + 2 * hx * k / nrib
        a, b = slope(x, 0.0, 0), slope(x, 1.0, 0)
        pts = [raised(a, 0.09), raised(b, 0.09), raised((b[0] + 0.12, b[1], b[2]), 0.09), raised((a[0] + 0.12, a[1], a[2]), 0.09)]
        _sb_poly(h, "steel", pts, nrm)
    for k in range(max(2, int(2 * hx // 28))):
        xc = -hx + (k + 0.5) * 2 * hx / max(2, int(2 * hx // 28))
        a, b = slope(xc - 2.0, 0.12, 0), slope(xc + 2.0, 0.12, 0); c, d = slope(xc + 2.0, 0.88, 0), slope(xc - 2.0, 0.88, 0)
        _sb_poly(h, "glass", [raised(a, 0.11), raised(b, 0.11), raised(c, 0.11), raised(d, 0.11)], nrm)
    zr = H + rh
    x0, x1 = -hx * 0.7, hx * 0.7
    h.box("metal", x0, x1, -0.75, 0.75, zr - 0.2, zr + 0.85, top=False)                          # continuous ridge vent
    h.box("steel", x0 - 0.2, x1 + 0.2, -1.05, 1.05, zr + 0.85, zr + 1.0, top=True)               # its cap
    for k in range(int(2 * hx // 20)):
        xc = -hx + 8.0 + k * 20.0
        if abs(xc) < hx - 3.0: h.box("metal", xc - 0.45, xc + 0.45, s * (L2 * 0.5) - 0.45, s * (L2 * 0.5) + 0.45, H + rh * 0.5 - 0.1, H + rh * 0.5 + 0.9, top=True)
    # wall-pack lights over the personnel doors / dock lights
    for k in range(nd):
        xc = -hx + dw * (k + 0.5)
        if k % 2 == 0: h.box("metal", xc - 0.2, xc + 0.2, s * (hy + 0.05), s * (hy + 0.35), H - 2.6, H - 2.25, top=True)

# ---- ship-to-shore gantry cranes -------------------------------------------------------------------------------------------------------------
def sb_crane(name, lat, lon, gauge=15.0, reach=52.0, back=24.0, hz=46.0):
    """Ship-to-shore gantry, heading 90 (x east, y north): boom out to the west (-x), rails run N-S."""
    h = Hero(name, lat, lon, 90.0, reach + 6.0, gauge + 6.0)
    lx = lambda sx, z: sx * (1.0 - 0.2 * z / hz)                       # leg centre line x at height z (slight inward rake)
    for sx in (-9.0, 9.0):
        for sy in (-gauge, gauge):
            h.beam("steel", (sx, sy, 1.4), (lx(sx, hz), sy, hz), 0.8)    # box legs
            h.box("metal", sx - 1.7, sx + 1.7, sy - 1.2, sy + 1.2, 0.0, 1.4, top=True)   # wheel bogie
    for sy in (-gauge, gauge):                                          # portal frames in the x-z plane: girders, X bracing, struts
        h.beam("steel", (lx(-9, hz - 2.5), sy, hz - 2.5), (lx(9, hz - 2.5), sy, hz - 2.5), 0.9)
        h.beam("steel", (lx(-9, hz * 0.45), sy, hz * 0.45), (lx(9, hz * 0.45), sy, hz * 0.45), 0.5)
        for (z0, z1) in ((1.4, hz * 0.45), (hz * 0.45, hz - 2.5)):
            _sb_rib(h, "steel", (lx(-9, z0), sy, z0), (lx(9, z1), sy, z1), 0.45, (0, 0, 1))
            _sb_rib(h, "steel", (lx(9, z0), sy, z0), (lx(-9, z1), sy, z1), 0.45, (0, 0, 1))
    for sx in (-9.0, 9.0):                                              # portal tie girders across the gauge
        h.beam("steel", (lx(sx, hz - 2.5), -gauge, hz - 2.5), (lx(sx, hz - 2.5), gauge, hz - 2.5), 1.1)
        h.beam("steel", (lx(sx, hz * 0.45), -gauge, hz * 0.45), (lx(sx, hz * 0.45), gauge, hz * 0.45), 0.45)
    # lattice boom (out over the water) and back reach: two truss planes, chords, verticals, diagonals, bottom ties
    zb, zt, bw = hz + 0.5, hz + 3.9, 1.6
    def truss(xa, xb, panels, tip_taper=0.0):
        xs = [xa + (xb - xa) * i / panels for i in range(panels + 1)]
        for sy in (-bw, bw):
            h.beam("steel", (xa, sy, zb), (xb, sy, zb), 0.2); h.beam("steel", (xa, sy, zt), (xb, sy, zt), 0.2)
        for i, x in enumerate(xs):
            for sy in (-bw, bw): _sb_rib(h, "steel", (x, sy, zb), (x, sy, zt), 0.28, (1, 0, 0))
            _sb_rib(h, "steel", (x, -bw, zb), (x, bw, zb), 0.3, (1, 0, 0))
            if i < panels:
                for sy in (-bw, bw):
                    if i % 2 == 0: _sb_rib(h, "steel", (x, sy, zb), (xs[i + 1], sy, zt), 0.28)
                    else: _sb_rib(h, "steel", (x, sy, zt), (xs[i + 1], sy, zb), 0.28)
    truss(-reach, -9.0, 12)
    truss(-9.0, back, 9)
    h.box("steel", -reach - 1.2, -reach, -bw - 0.4, bw + 0.4, zb - 0.3, zt + 0.3, top=True)          # boom tip head
    # A-frame mast and stays
    for sy in (-3.5, 3.5):
        h.beam("steel", (-8.5, sy, zt), (-4.0, sy * 0.45, hz + 24.0), 0.4)
        h.beam("steel", (4.0, sy, zt), (-3.2, sy * 0.45, hz + 24.0), 0.3)
    h.box("steel", -5.0, -2.5, -2.0, 2.0, hz + 23.2, hz + 24.4, top=True)
    for sy in (-bw, bw):
        h.beam("metal", (-4.0, sy * 0.6, hz + 24.2), (-reach + 0.5, sy, zt), 0.10)                  # forestay to the boom tip
        h.beam("metal", (-3.5, sy * 0.6, hz + 24.2), (back - 0.5, sy, zt), 0.10)                    # backstay
    # machinery house, cab, trolley, spreader
    h.obox("paint", 0.0, 0.0, 0.0, 6.0, 4.0, hz + 1.0, hz + 8.0)
    h.obox("darkglass", -2.5, 0.0, 0.0, 1.0, 4.1, hz + 3.0, hz + 6.0, top=False)
    for k in range(5):                                                                              # louvre panels on the west face of the house
        zz = hz + 1.6 + k * 0.45; _sb_poly(h, "metal", [(-6.05, -3.0, zz), (-6.05, 3.0, zz), (-6.05, 3.0, zz + 0.22), (-6.05, -3.0, zz + 0.22)], (-1, 0, 0))
    h.obox("concrete", 3.0, 0.0, 0.0, 1.4, 1.4, hz + 8.0, hz + 9.0)                                 # roof vent
    h.obox("metal", -2.0, 1.8, 0.0, 0.8, 0.8, hz + 8.0, hz + 9.2)
    tx = -35.0
    h.obox("steel", tx, 0.0, 0.0, 3.2, 2.2, zt + 0.2, zt + 1.9)                                      # trolley
    h.obox("paint", tx + 0.8, 0.0, 0.0, 1.8, 1.6, hz - 2.4, zb - 0.2)                                # operator cab hung under the boom
    h.obox("darkglass", tx - 1.0, 0.0, 0.0, 0.1, 1.5, hz - 2.0, hz - 0.2, top=False)
    for ax, ay in ((-0.9, -2.2), (0.9, -2.2), (-0.9, 2.2), (0.9, 2.2)):                             # hoist ropes to the spreader
        _sb_rib(h, "metal", (tx + ax, ay, zt + 0.2), (tx + ax * 0.8, ay * 2.2, hz - 14.0), 0.12, (1, 0, 0))
    h.obox("steel", tx, 0.0, 0.0, 1.6, 6.2, hz - 14.6, hz - 13.9)                                    # spreader
    h.obox("steel", tx, 0.0, 0.0, 1.5, 0.9, hz - 13.9, hz - 12.8)                                    # headblock

# ---- Gaylord Pacific Resort ---------------------------------------------------------------------------------------------------------------
GAYLORD = (32.628273, -117.104237, [(-16.4, 33.7), (-2.7, 27.4), (-0.3, 25.7), (1.2, 23.7), (6.7, 7.6), (5.5, 5.0), (6.3, 2.2), (14.9, -28.3), (17.1, -30.4),
    (18.2, -32.9), (22.6, -46.8), (22.9, -49.3), (21.9, -51.8), (14.6, -65.2), (8.3, -80.4), (7.5, -83.8), (8.2, -87.2), (19.8, -120.8), (44.5, -114.5),
    (33.6, -82.5), (46.3, -57.2), (61.7, -51.5), (29.3, 47.2), (14.8, 42.4), (6.0, 46.9), (-12.0, 102.8), (-46.1, 91.8), (-46.6, 93.3), (-48.4, 92.7),
    (-57.2, 89.9), (-55.7, 85.7), (-60.5, 84.2), (-45.2, 31.8), (-21.4, 21.1), (-19.2, 27.7)])

def sb_gaylord(lat, lon, ring, H=85.0):
    ring = ccw(ring)
    kx = max(abs(p[0]) for p in ring) + 3.0; ky = max(abs(p[1]) for p in ring) + 3.0
    h = Hero("Gaylord Pacific Resort", lat, lon, 90.0, kx, ky)
    rng = _r.Random(2024)
    pod, shaft = 9.0, 72.0
    c = centroid(ring)
    h.prism("darkglass", ring, SK, pod, top=False)
    h.prism("precast", ring, pod, shaft, top=False)
    # setback crown: two tiers stepping in, a pale fascia, then the plant
    r1 = scale(ring, 0.965, c); r2 = scale(ring, 0.915, c); r1f = scale(ring, 0.975, c)
    h.cap("roof", ring, shaft, True)
    h.prism("glass", r1, shaft, shaft + 5.0, top=False)
    h.prism("paint", r1f, shaft + 5.0, shaft + 6.3, top_g="roof")
    h.prism("glass", r2, shaft + 6.3, H - 2.0, top=False)
    h.prism("paint", scale(ring, 0.925, c), H - 2.0, H - 0.6, top_g="roof")
    # roof plant: screened plant blocks, cooling units, a mast
    h.obox("concrete", c[0], c[1], 0.0, 9.0, 6.0, H - 0.6, H + 2.4)
    h.obox("metal", c[0] - 18.0, c[1] + 10.0, 0.3, 5.0, 2.5, H - 0.6, H + 1.4)
    h.obox("metal", c[0] + 20.0, c[1] - 14.0, 0.3, 6.0, 2.5, H - 0.6, H + 1.4)
    for k in range(5): h.prism("steel", ngon(c[0] - 16.0 + k * 3.6, c[1] - 8.0, 1.3, 8), H - 0.6, H + 0.9, top_g="roof")
    h.beam("metal", (c[0], c[1], H + 2.4), (c[0], c[1], H + 11.0), 0.12)
    h.beam("metal", (c[0] + 2.0, c[1] + 1.0, H + 2.4), (c[0] + 2.0, c[1] + 1.0, H + 6.5), 0.08)
    floors = 18; pitch = (shaft - pod) / floors
    for i in range(len(ring)):
        p, q = ring[i], ring[(i + 1) % len(ring)]
        L = _m.hypot(q[0] - p[0], q[1] - p[1])
        if L < 8.0: continue
        tx, ty = (q[0] - p[0]) / L, (q[1] - p[1]) / L; nx, ny = ty, -tx
        if -nx + ny < 0.25: continue                                       # not facing NW/W/N
        pt = lambda u, d: (p[0] + tx * u + nx * d, p[1] + ty * u + ny * d)
        def front(g, u0, u1, z0, z1, d):
            A, B = pt(u0, d), pt(u1, d); h.quad(g, (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))
        def slab(g, u0, u1, z0, z1, d):                                      # proud band: face + soffit
            A, B, C, D = pt(u0, d), pt(u1, d), pt(u1, 0.0), pt(u0, 0.0)
            h.quad(g, (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))
            h.quad(g, (D[0], D[1], z0), (C[0], C[1], z0), (B[0], B[1], z0), (A[0], A[1], z0))
        def fin(g, u, w, z0, z1, d):                                         # a pier: face and two flanks
            u0, u1 = max(0.0, u - w / 2), min(L, u + w / 2)
            A, B, C, D = pt(u0, d), pt(u1, d), pt(u1, 0.0), pt(u0, 0.0)
            h.quad(g, (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))
            h.quad(g, (D[0], D[1], z0), (A[0], A[1], z0), (A[0], A[1], z1), (D[0], D[1], z1))
            h.quad(g, (B[0], B[1], z0), (C[0], C[1], z0), (C[0], C[1], z1), (B[0], B[1], z1))
        # ground-floor glazing: mullions + transom, columns carrying the canopy, canopy, pale cornice
        nm = max(2, int(round(L / 3.0)))
        for j in range(1, nm): front("metal", L * j / nm - 0.07, L * j / nm + 0.07, 0.4, pod - 3.2, 0.08)
        front("metal", 0.0, L, 3.0, 3.18, 0.08); front("metal", 0.0, L, pod - 3.4, pod - 3.2, 0.08)
        nc = max(2, int(round(L / 9.0)))
        for j in range(1, nc): fin("concrete", L * j / nc, 0.9, SK, pod - 3.0, 0.55)
        slab("concrete", 0.0, L, pod - 3.0, pod - 2.5, 2.2)                  # entry canopy / podium overhang
        slab("stone", 0.0, L, pod - 0.9, pod + 0.4, 0.45)                   # cornice at the top of the podium
        # curtain wall: blue-green glass skin with floor spandrels, piers every third bay, seeded dark / blind panes, balcony stacks
        z0w, z1w = pod + 0.4, shaft - 0.2
        front("glass", 0.0, L, z0w, z1w, 0.05)
        nb = max(1, int(round(L / 3.2))); bw = L / nb
        for k in range(floors + 1):
            z = pod + pitch * k
            slab("precast" if k % 6 else "stone", 0.0, L, z - 0.35, z + 0.55, 0.22 if k % 6 else 0.4)
        for j in range(3, nb, 3): fin("stone", j * bw, 0.5, z0w, z1w, 0.4)
        bal = set(range(2, nb, 5))
        for k in range(1, floors):
            zf = pod + pitch * k
            for b in range(nb):
                if b in bal:
                    u0, u1 = b * bw + 0.2, (b + 1) * bw - 0.2
                    slab("concrete", u0, u1, zf - 0.28, zf + 0.0, 1.1)                           # balcony slab
                    front("glass", u0, u1, zf + 0.0, zf + 1.1, 1.1)                              # glass balustrade
                elif rng.random() < 0.06:
                    front("darkglass", b * bw + 0.15, (b + 1) * bw - 0.15, zf + 0.8, zf + pitch - 1.0, 0.1)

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
