# Omni San Diego Hotel (Hornberger + Worstell, 2004): 32 storeys (34 CTBUH), 114.3 m roof (CTBUH 375 ft; Wikipedia 117 m; OSM 114 m).
# A wedge-plan tower whose WSW face (toward the convention centre and the bay) is a convex curved curtain wall; the straight ENE face
# (Petco Park) and the ends are precast with punched glazing. Precast panels set the vertical rhythm (PCI project profile), so the curved
# glass face carries full-height precast fins. A three-storey glazed base (the street-front restaurant), a string course at the
# 6th-floor terrace level, and the Metropolitan penthouses (floors 22-32) finish in a set-back glass top under a metal crown screen.
# Plan from the OSM outline (row 5684); the setback/crown proportions are inferred (no clear footage of the top), kept conservative.
# Authored in the OSM frame (origin = OSM centroid, x along 164 deg, y toward 74 deg); the anchor is shifted so the keep-out hugs the
# footprint and stays off the 50 m neighbour on the Petco side (OSM 5662) and the low block to the SSE (OSM 5626).
import math

def _om_offset(ring, d):
    out, n = [], len(ring)
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nrm(a, b):
            dx, dy = b[0] - a[0], b[1] - a[1]; l = math.hypot(dx, dy); return (dy / l, -dx / l)
        n1, n2 = nrm(p0, p1), nrm(p1, p2); k = d / (1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _om_walls(h, ring, z0, z1, mats, top_g=None):
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        h.quad(mats[i], (a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1))
    if top_g: h.cap(top_g, ring, z1, True)

def _om_strip(h, p, q, u0, u1, z0, z1, d0, d1, g):
    dx, dy = q[0] - p[0], q[1] - p[1]; l = math.hypot(dx, dy); tx, ty = dx / l, dy / l; nx, ny = ty, -tx
    pt = lambda u, d: (p[0] + tx * u + nx * d, p[1] + ty * u + ny * d)
    h.prism(g, [pt(u0, d0), pt(u1, d0), pt(u1, d1), pt(u0, d1)], z0, z1)

def omni_hotel():
    lat0, lon0, hd = 32.706913, -117.158938, 164.0
    OX, OY = -5.0, 2.75
    H = math.radians(hd); mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat0))
    lat = lat0 + (OX * math.cos(H) + OY * math.sin(H)) / mlat
    lon = lon0 + (OX * math.sin(H) - OY * math.cos(H)) / mlon
    h = Hero("Omni San Diego Hotel", lat, lon, hd, 31.5, 21.0)
    T = lambda r: [(x - OX, y - OY) for x, y in r]

    # The curved WSW face: circle through the OSM corners and its outermost vertex, sampled in 10 facets.
    (x1, y1), (x2, y2), (x3, y3) = (-30.6, -9.5), (-14.4, -13.1), (14.5, -5.2)
    d = 2 * (x1 * (y2 - y3) + x2 * (y3 - y1) + x3 * (y1 - y2))
    cx = ((x1 * x1 + y1 * y1) * (y2 - y3) + (x2 * x2 + y2 * y2) * (y3 - y1) + (x3 * x3 + y3 * y3) * (y1 - y2)) / d
    cy = ((x1 * x1 + y1 * y1) * (x3 - x2) + (x2 * x2 + y2 * y2) * (x1 - x3) + (x3 * x3 + y3 * y3) * (x2 - x1)) / d
    r = math.hypot(x1 - cx, y1 - cy); a0, a1 = math.atan2(y1 - cy, x1 - cx), math.atan2(y3 - cy, x3 - cx)
    NA = 10
    arc = [(cx + r * math.cos(a0 + (a1 - a0) * k / NA), cy + r * math.sin(a0 + (a1 - a0) * k / NA)) for k in range(NA + 1)]
    ring = T(arc + [(16.3, -3.2), (15.2, 11.3), (-20.9, 20.8), (-26.5, 0.8)])   # CCW: curve, SSE end, ENE face, NNW end (two facets)
    mats = ["glass"] * NA + ["precast"] * 5
    # the darker restaurant/lobby glazing under the tower, then the shaft
    h.prism("darkglass", _om_offset(ring, -1.0), SK, 9.0, top=False)
    h.prism("stone", _om_offset(ring, 0.15), 9.0, 10.2, top=False, bottom=True)            # canopy line over the glazed base
    _om_walls(h, ring, 10.2, 98.0, mats)
    h.prism("stone", _om_offset(ring, 0.35), 22.0, 23.0, top=False, bottom=True)           # 6th-floor terrace string course
    h.prism("stone", _om_offset(ring, 0.25), 75.0, 75.8, top=False, bottom=True)           # base of the Metropolitan (floor 22)
    # precast fins on the curved glass face: every facet joint and both corners (the vertical rhythm of the precast frame)
    for k in range(0, NA + 1):
        p = ring[k]; q = ring[k + 1]
        _om_strip(h, p, q, -0.7, 0.7, 10.2, 98.0, 0.0, 0.55, "precast")
    # cornice ledge, set-back penthouse glass, crown screen
    h.prism("stone", _om_offset(ring, 0.6), 98.0, 99.2, top_g="roof", bottom=True)
    up = _om_offset(ring, -2.6)
    _om_walls(h, up, 99.2, 108.5, ["glass"] * NA + ["glass", "precast", "glass", "precast", "precast"])
    h.prism("metal", _om_offset(ring, -2.2), 108.5, 109.3, top_g="roof", bottom=True)      # thin projecting roof blade
    h.prism("metal", T([(-18, -6.5), (6, -4.5), (7, 8.5), (-16, 13.5)]), 109.3, 114.3, top_g="roof")   # crown / plant screen

omni_hotel()
