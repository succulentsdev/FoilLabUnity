# Hilton San Diego Bayfront (Portman, 2008): 30 storeys, 117.3 m roof (Wikipedia / CTBUH 117.3 m; OSM 118 m).
# A sheared slab: two staggered glass slabs (NE wing pushed toward the bay-and-bridge side, SW wing toward the convention centre),
# precast end walls and step returns with light corner pilasters, a flat parapet roof with small plant rooms; a 26 m meeting podium
# to the SE (OSM rows 5647 + 7934) and a 42 m banded parking/podium block against the NW face (OSM row 5424).
# References: downtownsandiegofrommidwaytopastdowntown f21/f70 (broad NW face, recessed NE wing reads as a darker strip, flat top,
# light banded block at the base) and the Coronado-bridge aerial still (lit precast SW end wall, glass SE face stepped at the shear).
# Authored in the OSM tower frame (origin = OSM tower centroid, x along 42 deg, y toward 312 deg); the hero anchor is shifted to the centre
# of the whole complex so the keep-out stays tight around tower + podium + garage.
import math

def _hb_offset(ring, d):
    """Miter offset of a CCW ring (d > 0 outward)."""
    out, n = [], len(ring)
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nrm(a, b):
            dx, dy = b[0] - a[0], b[1] - a[1]; l = math.hypot(dx, dy); return (dy / l, -dx / l)
        n1, n2 = nrm(p0, p1), nrm(p1, p2); k = d / (1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _hb_walls(h, ring, z0, z1, mats, top_g=None):
    """Walls of a CCW ring, one material per edge; optional flat cap."""
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        h.quad(mats[i], (a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1))
    if top_g: h.cap(top_g, ring, z1, True)

def _hb_strip(h, p, q, u0, u1, z0, z1, d0, d1, g):
    """A box standing on wall p->q (CCW ring edge) from u0..u1 metres along it, d0..d1 outward."""
    dx, dy = q[0] - p[0], q[1] - p[1]; l = math.hypot(dx, dy); tx, ty = dx / l, dy / l; nx, ny = ty, -tx
    pt = lambda u, d: (p[0] + tx * u + nx * d, p[1] + ty * u + ny * d)
    h.prism(g, [pt(u0, d0), pt(u1, d0), pt(u1, d1), pt(u0, d1)], z0, z1)

def hilton_bayfront():
    lat0, lon0, hd = 32.703345, -117.158687, 42.0          # OSM tower centroid and long axis
    OX, OY = -2.0, -31.0                                  # hero anchor in the OSM tower frame (centre of tower + podium + garage)
    H = math.radians(hd); mlat = 6371000.0 * math.pi / 180; mlon = mlat * math.cos(math.radians(lat0))
    lat = lat0 + (OX * math.cos(H) + OY * math.sin(H)) / mlat
    lon = lon0 + (OX * math.sin(H) - OY * math.cos(H)) / mlon
    h = Hero("Hilton San Diego Bayfront", lat, lon, hd, 64.0, 79.0)
    T = lambda r: [(x - OX, y - OY) for x, y in r]

    ROOF, TOP = 114.8, 117.3
    # Tower: the union of the two staggered slabs (the OSM outline), CCW. Edges: NE-slab SE face, NE end, NE-slab NW face, step
    # return, SW-slab NW face, SW end, SW-slab SE face, step return.
    E, F, G, K, C, D, A, J = (-12.9, -16.6), (51.2, -13.2), (49.7, 7.1), (20.5, 4.9), (19.9, 15.2), (-57.8, 11.1), (-57.4, -5.3), (-13.1, -2.7)
    U = T([E, F, G, K, C, D, A, J])
    mats = ["glass", "precast", "glass", "precast", "glass", "precast", "glass", "precast"]
    _hb_walls(h, U, SK, ROOF, mats)
    h.prism("stone", _hb_offset(U, 0.35), ROOF, TOP, top_g="roof")             # light parapet band, flat roof
    h.prism("stone", _hb_offset(U, 0.25), 25.5, 26.6, top=False)               # podium-level string course
    # Light pilasters framing every glass face (the bold frame seen in the aerial), full height.
    for i in (0, 2, 4, 6):
        p, q = U[i], U[(i + 1) % 8]; L = math.hypot(q[0] - p[0], q[1] - p[1])
        _hb_strip(h, p, q, 0.0, 2.2, 0.0, ROOF, 0.0, 0.45, "stone")
        _hb_strip(h, p, q, L - 2.2, L, 0.0, ROOF, 0.0, 0.45, "stone")
    # Plant rooms on each slab, set back from the faces (they just break the skyline).
    h.prism("concrete", T([(-40, -1.5), (-16, 0.0), (-16.5, 9.5), (-40.5, 8.0)]), TOP, 119.6, top_g="roof")
    h.prism("concrete", T([(18, -10.5), (42, -9.0), (41.5, 0.5), (17.5, -1.0)]), TOP, 119.6, top_g="roof")
    h.prism("metal", T([(-6, -8), (6, -8), (6, 6), (-6, 6)]), TOP, 120.6, top_g="roof")   # the shared core's lift overrun

    # Meeting podium (OSM 5647 + 7934, 26 m): glazed ground floor under a solid concrete box, glass pre-function band on the bay end.
    Q = T([(-54.1, -106.3), (58.2, -97.8), (51.5, -14.3), (-62.1, 1.7)])
    h.prism("darkglass", _hb_offset(Q, -1.5), SK, 6.5, top=False)
    h.prism("concrete", Q, 6.5, 24.6, top=False, bottom=True)
    h.prism("stone", _hb_offset(Q, 0.3), 24.6, 26.0, top_g="roof")
    p, q = Q[3], Q[0]; L = math.hypot(q[0] - p[0], q[1] - p[1])
    _hb_strip(h, p, q, 6.0, L - 6.0, 11.0, 21.5, 0.0, 0.25, "glass")             # SW (bay) face
    p, q = Q[0], Q[1]; L = math.hypot(q[0] - p[0], q[1] - p[1])
    _hb_strip(h, p, q, 8.0, L - 8.0, 11.0, 21.5, 0.0, 0.25, "glass")             # SE face

    # Garage / podium block against the NW face (OSM 5424, 42 m): light spandrels and dark open bays, nine decks.
    Gr = ccw(T([(49.7, 7.1), (20.5, 4.9), (19.9, 15.2), (-17.2, 12.7), (-19.1, 39.5), (47.1, 43.4)]))
    Gi = _hb_offset(Gr, -0.9)
    h.prism("darkglass", Gi, SK, 5.0, top=False)
    for k in range(9):
        z = 5.0 + 4.0 * k
        h.prism("stone", Gr, z, z + 1.4, top=False, bottom=True)
        h.prism("darkglass", Gi, z + 1.4, z + 4.0, top=False)
    h.prism("stone", Gr, 41.0, 42.5, top_g="roof")

hilton_bayfront()
