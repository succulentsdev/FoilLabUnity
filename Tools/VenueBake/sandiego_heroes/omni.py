# Omni San Diego Hotel (Hornberger + Worstell, 2004): 32 storeys (34 CTBUH), 114.3 m roof (CTBUH 375 ft; Wikipedia 117 m; OSM 114 m).
# A wedge-plan tower whose WSW face (toward the convention centre and the bay) is a convex curved curtain wall; the straight ENE face
# (Petco Park) and the ends are precast with punched glazing. Precast panels set the vertical rhythm (PCI project profile), so the curved
# glass face carries full-height precast fins. A three-storey glazed base (the street-front restaurant), a string course at the
# 6th-floor terrace level, and the Metropolitan penthouses (floors 22-32) finish in a set-back glass top under a metal crown screen.
# Plan from the OSM outline (row 5684); the setback/crown proportions are inferred (no clear footage of the top), kept conservative.
# Detail pass: expressed precast floor bands every ~4 storeys around the whole tower (the horizontal banding in the Midway footage), a real
# cantilevered terrace slab + guard rail at the 6th-floor level on the curved face, full-height corner piers on the precast faces, a guard rail on
# the Metropolitan setback terrace, a stepped plant screen, the L Street entry canopy on the SSE end and a stub of the Petco-side skybridge.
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

def _om_chain(h, ring, i0, i1, d_out, d_in, z0, z1, g, soffit=True):
    """Fascia (and soffit) along the ring edges i0 -> i1 (inclusive points) at offset d_out; the soffit runs back to d_in."""
    out, inn = _om_offset(ring, d_out), _om_offset(ring, d_in); n = len(ring)
    for i in range(i0, i1):
        a, b = out[i % n], out[(i + 1) % n]
        h.quad(g, (a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1))
        if soffit:
            c, d = inn[i % n], inn[(i + 1) % n]
            h.poly(g, [(c[0], c[1], z0), (d[0], d[1], z0), (b[0], b[1], z0), (a[0], a[1], z0)])

def _om_post(h, x, y, hx, hy, z0, z1, g):
    h.prism(g, [(x - hx, y - hy), (x + hx, y - hy), (x + hx, y + hy), (x - hx, y + hy)], z0, z1, top=False)


# ---- quality pass: curtain-wall spandrels, mullion rhythm and seeded pane variation on the curved water-side face (the tower reads as a floor-by-floor
# glass wall, not an extruded block). Only the curved WSW face and the penthouse are detailed; the precast faces are left flat.
def _om_hash(a, b, c): return (a * 73856093 ^ b * 19349663 ^ c * 83492791) & 0xffff

def _om_facet(h, p0, p1, z0, floors, fh, tag, zmull, bay=2.25):
    dx, dy = p1[0] - p0[0], p1[1] - p0[1]; L = math.hypot(dx, dy); t = (dx / L, dy / L); n = (t[1], -t[0])
    nb = max(1, int(round(L / bay))); w = L / nb
    P = lambda u, d, z: (p0[0] + t[0] * u + n[0] * d, p0[1] + t[1] * u + n[1] * d, z)
    for f in range(floors):
        zf = z0 + f * fh
        a, b = P(0, 0.14, zf), P(L, 0.14, zf)
        h.quad("metal", a, b, (b[0], b[1], zf + 1.1), (a[0], a[1], zf + 1.1))                     # dark spandrel
        h.quad("metal", (a[0], a[1], zf + 1.1), (b[0], b[1], zf + 1.1), P(L, 0.0, zf + 1.1), P(0, 0.0, zf + 1.1))
        for i in range(nb):
            r = _om_hash(i, f, tag) % 100
            if r < 18:
                za, zb = zf + 1.15, zf + fh - 0.08
                h.quad("darkglass", P(i * w + 0.1, 0.04, za), P((i + 1) * w - 0.1, 0.04, za), P((i + 1) * w - 0.1, 0.04, zb), P(i * w + 0.1, 0.04, zb))
            elif r < 26:
                za, zb = zf + fh * 0.55, zf + fh - 0.08
                h.quad("steel", P(i * w + 0.1, 0.04, za), P((i + 1) * w - 0.1, 0.04, za), P((i + 1) * w - 0.1, 0.04, zb), P(i * w + 0.1, 0.04, zb))
    for i in range(1, nb):                                                                       # mullion, three faces
        u = i * w; hw = 0.06; d = 0.2
        A, B = P(u - hw, d, z0), P(u + hw, d, z0); A1, B1 = P(u - hw, d, zmull), P(u + hw, d, zmull)
        h.quad("metal", A, B, (B1[0], B1[1], zmull), (A1[0], A1[1], zmull))
        a0, b0 = P(u - hw, 0, z0), P(u + hw, 0, z0)
        h.quad("metal", a0, A, (A1[0], A1[1], zmull), (a0[0], a0[1], zmull))
        h.quad("metal", B, b0, (b0[0], b0[1], zmull), (B1[0], B1[1], zmull))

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
    # 6th-floor terrace: a cantilevered slab over the glazed base on the curved face (1.7 m deep, 0.7 thick) with a guard rail, and a string course round the rest
    _om_chain(h, ring, 0, NA, 1.7, -1.0, 21.6, 22.3, "stone")
    _om_chain(h, ring, 0, NA, 1.55, 1.55, 22.3, 23.4, "metal", soffit=False)
    _om_chain(h, ring, NA, len(ring), 0.35, 0.0, 22.0, 23.0, "stone", soffit=False)
    h.prism("stone", _om_offset(ring, 0.25), 75.0, 75.8, top=False, bottom=True)           # base of the Metropolitan (floor 22)
    for z in (34.4, 46.6, 58.8, 87.0):                                                     # expressed floor bands, one per ~4 storeys
        h.prism("stone", _om_offset(ring, 0.3), z, z + 0.55, top=False)
    # structural piers carry the fin rhythm down through the glazed base on the curved face
    for k in range(0, NA + 1):
        _om_strip(h, ring[k], ring[k + 1], -0.45, 0.45, SK, 9.0, -1.0, 0.25, "stone")
    # precast fins on the curved glass face: every facet joint and both corners (the vertical rhythm of the precast frame)
    for k in range(0, NA + 1):
        p = ring[k]; q = ring[k + 1]
        _om_strip(h, p, q, -0.7, 0.7, 10.2, 98.0, 0.0, 0.55, "precast")
    # full-height precast corner piers on the punched-window faces (SSE end, ENE face corners, NNW end)
    for k in (11, 12, 13, 14):
        p, q = ring[k - 1], ring[k]
        dx, dy = q[0] - p[0], q[1] - p[1]; l = math.hypot(dx, dy); tx, ty = dx / l, dy / l; nx, ny = ty, -tx
        P = lambda u, dd: (q[0] + tx * u + nx * dd, q[1] + ty * u + ny * dd)
        h.prism("stone", [P(-0.9, 0.0), P(0.9, 0.0), P(0.9, 0.5), P(-0.9, 0.5)], 10.2, 98.0, top=False)
    # cornice ledge, set-back penthouse glass, crown screen
    h.prism("stone", _om_offset(ring, 0.6), 98.0, 99.2, top_g="roof", bottom=True)
    _om_chain(h, ring, 0, len(ring), 0.45, 0.0, 99.2, 100.4, "metal", soffit=False)            # guard rail round the set-back terrace
    up = _om_offset(ring, -2.6)
    _om_walls(h, up, 99.2, 108.5, ["glass"] * NA + ["glass", "precast", "glass", "precast", "precast"])
    h.prism("metal", _om_offset(ring, -2.2), 108.5, 109.3, top_g="roof", bottom=True)      # thin projecting roof blade
    h.prism("metal", T([(-18, -6.5), (6, -4.5), (7, 8.5), (-16, 13.5)]), 109.3, 112.0, top_g="roof")   # plant screen, lower step
    h.prism("metal", T([(-15, -3.5), (3, -2.0), (4, 5.5), (-13, 9.0)]), 112.0, 114.3, top_g="roof")    # upper step (lift overrun / aviation light stand)
    # curtain-wall detail on the 10 curved facets: tower floors 10.2 -> 98 (24 floors of 3.66 m); the penthouse glass gets its own stack
    for k in range(NA):
        _om_facet(h, ring[k], ring[k + 1], 10.2, 24, (98.0 - 10.2) / 24.0, k + 1, 98.0)
    # crown: vertical blades on the penthouse glass and a plant mast
    for k in range(NA):
        a, b = up[k], up[k + 1]
        dx, dy = b[0] - a[0], b[1] - a[1]; l = math.hypot(dx, dy); t = (dx / l, dy / l); n = (t[1], -t[0])
        for u in (0.0, l / 2):
            _om_strip(h, a, b, u - 0.1, u + 0.1, 99.2, 108.5, 0.0, 0.35, "metal")
    h.beam("metal", (-8.5 - OX, 2.0 - OY, 114.3), (-8.5 - OX, 2.0 - OY, 128.0), 0.12)
    # L Street entry: a flat canopy slab on slim posts off the SSE end (the hotel's street front is 675 L Street; OSM-frame coordinates)
    h.prism("concrete", T([(16.3, 0.5), (22.8, 0.5), (22.8, 10.0), (16.3, 10.0)]), 6.2, 6.8, top_g="roof", bottom=True)
    for yy in (1.2, 9.3):
        _om_post(h, 22.2 + 5.0, yy - 2.75, 0.2, 0.2, 0.0, 6.2, "metal")
    # Petco-side skybridge stub: a closed glazed link from the ENE face towards the ballpark (the real bridge crosses the street beyond the keep-out)
    m = ((ring[12][0] + ring[13][0]) / 2, (ring[12][1] + ring[13][1]) / 2); dx, dy = ring[13][0] - ring[12][0], ring[13][1] - ring[12][1]; l = math.hypot(dx, dy)
    tx, ty = dx / l, dy / l; nx, ny = ty, -tx
    Q = lambda u, dd: (m[0] + tx * u + nx * dd, m[1] + ty * u + ny * dd)
    h.prism("concrete", [Q(-2.4, -0.3), Q(2.4, -0.3), Q(2.4, 3.4), Q(-2.4, 3.4)], 14.0, 18.2, top_g="roof", bottom=True)
    h.prism("darkglass", [Q(-2.5, 0.6), Q(2.5, 0.6), Q(2.5, 3.5), Q(-2.5, 3.5)], 15.2, 17.0, top=False)

omni_hotel()
