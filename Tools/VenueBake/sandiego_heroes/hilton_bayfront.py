# Hilton San Diego Bayfront (Portman, 2008): 30 storeys, 117.3 m roof (Wikipedia / CTBUH 117.3 m; OSM 118 m).
# A sheared slab: two staggered glass slabs (NE wing pushed toward the bay-and-bridge side, SW wing toward the convention centre),
# precast end walls and step returns with light corner pilasters, a flat parapet roof with small plant rooms; a 26 m meeting podium
# to the SE (OSM rows 5647 + 7934) and a 42 m banded parking/podium block against the NW face (OSM row 5424).
# References: downtownsandiegofrommidwaytopastdowntown f21/f70 (broad NW face, recessed NE wing reads as a darker strip, flat top,
# light banded block at the base) and the Coronado-bridge aerial still (lit precast SW end wall, glass SE face stepped at the shear).
# Detail pass (brief 2): from the same frames the tower reads as a grid of window cells framed by pale piers and slab bands, a pale lip at the
# roof, a banded base with a row of piers; so: piers on the glass faces, a slab band every four floors wrapped round the whole outline, a
# roof lip and screens; the meeting podium gets a pier colonnade under the overhang, fins on the solid storeys, glazed pavilions on its roof and
# an entry canopy; the garage gets deck piers, a stair core and a roof parapet.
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

def _hb_post(h, p, q, u, w, z0, z1, d0, d1, g, top=False):
    """A pier w metres wide centred u metres along wall p->q (clamped to the wall), d0..d1 outward."""
    l = math.hypot(q[0] - p[0], q[1] - p[1]); _hb_strip_t(h, p, q, max(0.0, u - w / 2), min(l, u + w / 2), z0, z1, d0, d1, g, top)

def _hb_strip_t(h, p, q, u0, u1, z0, z1, d0, d1, g, top):
    dx, dy = q[0] - p[0], q[1] - p[1]; l = math.hypot(dx, dy); tx, ty = dx / l, dy / l; nx, ny = ty, -tx
    pt = lambda u, d: (p[0] + tx * u + nx * d, p[1] + ty * u + ny * d)
    h.prism(g, [pt(u0, d0), pt(u1, d0), pt(u1, d1), pt(u0, d1)], z0, z1, top)

def _hb_band(h, g, ring, d, z0, z1, top=True):
    """A slab band d metres proud of a CCW ring wall: outer face, top and soffit per edge (no hidden caps)."""
    o = _hb_offset(ring, d); n = len(ring)
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]; A, B = o[i], o[(i + 1) % n]
        h.quad(g, (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))
        if top: h.quad(g, (A[0], A[1], z1), (B[0], B[1], z1), (b[0], b[1], z1), (a[0], a[1], z1))
        h.quad(g, (a[0], a[1], z0), (b[0], b[1], z0), (B[0], B[1], z0), (A[0], A[1], z0))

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
    # Piers between the glass bays (every ~10 m), a slab band every fourth floor wrapped round the outline, a deep lip under the parapet.
    for i in (0, 2, 4, 6):
        p, q = U[i], U[(i + 1) % 8]; L = math.hypot(q[0] - p[0], q[1] - p[1]); n = max(2, int(round(L / 10.0)))
        z0 = 26.6 if i in (0, 6) else 0.0
        for k in range(1, n):
            _hb_post(h, p, q, L * k / n, 0.7, z0, ROOF, 0.0, 0.4, "stone")
    for z in (41.9, 57.2, 72.5, 87.8, 103.1):
        _hb_band(h, "stone", U, 0.3, z, z + 0.6)
    _hb_band(h, "stone", U, 0.6, ROOF - 0.9, ROOF, top=False)
    # Plant rooms on each slab, set back from the faces (they just break the skyline).
    h.prism("concrete", T([(-40, -1.5), (-16, 0.0), (-16.5, 9.5), (-40.5, 8.0)]), TOP, 119.6, top_g="roof")
    h.prism("concrete", T([(18, -10.5), (42, -9.0), (41.5, 0.5), (17.5, -1.0)]), TOP, 119.6, top_g="roof")
    h.prism("metal", T([(-6, -8), (6, -8), (6, 6), (-6, 6)]), TOP, 120.6, top_g="roof")   # the shared core's lift overrun
    # roof screens: a louvred screen wall behind the parapet on the bay faces, small stair caps at the slab ends
    for i in (0, 6):
        p, q = U[i], U[(i + 1) % 8]; L = math.hypot(q[0] - p[0], q[1] - p[1])
        _hb_strip(h, p, q, 8.0, L - 8.0, TOP, TOP + 1.5, -3.6, -3.2, "metal")
    h.prism("concrete", T([(-52, -4), (-46, -4), (-46, 8), (-52, 8)]), TOP, 120.2, top_g="roof")
    h.prism("concrete", T([(44, -10.5), (49, -10.5), (49, 3), (44, 3)]), TOP, 120.2, top_g="roof")
    h.prism("metal", T([(-3.5, -3.5), (3.5, -3.5), (3.5, 3.5), (-3.5, 3.5)]), 120.6, 123.4, top_g="roof")

    # Meeting podium (OSM 5647 + 7934, 26 m): glazed ground floor under a solid concrete box, glass pre-function band on the bay end.
    Q = T([(-54.1, -106.3), (58.2, -97.8), (51.5, -14.3), (-62.1, 1.7)])
    h.prism("darkglass", _hb_offset(Q, -1.5), SK, 6.5, top=False)
    h.prism("concrete", Q, 6.5, 24.6, top=False, bottom=True)
    h.prism("stone", _hb_offset(Q, 0.3), 24.6, 26.0, top_g="roof")
    p, q = Q[3], Q[0]; L = math.hypot(q[0] - p[0], q[1] - p[1])
    _hb_strip(h, p, q, 6.0, L - 6.0, 11.0, 21.5, 0.0, 0.25, "glass")             # SW (bay) face
    p, q = Q[0], Q[1]; L = math.hypot(q[0] - p[0], q[1] - p[1])
    _hb_strip(h, p, q, 8.0, L - 8.0, 11.0, 21.5, 0.0, 0.25, "glass")             # SE face
    # podium: a colonnade of piers carrying the overhang, fins on the solid storeys, glazed pavilions and an entry canopy
    for i in (0, 1, 3):
        p, q = Q[i], Q[(i + 1) % 4]; L = math.hypot(q[0] - p[0], q[1] - p[1]); n = max(2, int(round(L / 8.8)))
        for k in range(n + 1): _hb_post(h, p, q, L * k / n, 1.0, SK, 6.5, -1.5, 0.0, "concrete")
        n = max(2, int(round(L / 11.0)))
        for k in range(1, n): _hb_post(h, p, q, L * k / n, 0.9, 6.5, 24.6, 0.0, 0.45, "stone")
    for g, i, u0, u1, d0, d1, z1 in (("darkglass", 0, 14.0, 52.0, -20.0, -6.0, 31.0), ("darkglass", 3, 14.0, 36.0, -18.0, -6.0, 30.0)):
        p, q = Q[i], Q[(i + 1) % 4]
        dx, dy = q[0] - p[0], q[1] - p[1]; l = math.hypot(dx, dy); tx, ty = dx / l, dy / l; nx, ny = ty, -tx
        pt = lambda u, d: (p[0] + tx * u + nx * d, p[1] + ty * u + ny * d)
        ring = [pt(u0, d0), pt(u1, d0), pt(u1, d1), pt(u0, d1)]
        h.prism(g, ring, 26.0, z1 - 0.7, top=False)
        h.prism("concrete", _hb_offset(ccw(ring), 0.9), z1 - 0.7, z1, top_g="roof", bottom=True)
    p, q = Q[1], Q[2]
    _hb_strip(h, p, q, 10.0, 36.0, 5.9, 6.6, 0.0, 5.2, "concrete")
    for u in (11.0, 23.0, 35.0): _hb_strip(h, p, q, u - 0.25, u + 0.25, SK, 5.9, 4.5, 5.0, "metal")

    # Garage / podium block against the NW face (OSM 5424, 42 m): light spandrels and dark open bays, nine decks.
    Gr = ccw(T([(49.7, 7.1), (20.5, 4.9), (19.9, 15.2), (-17.2, 12.7), (-19.1, 39.5), (47.1, 43.4)]))
    Gi = _hb_offset(Gr, -0.9)
    h.prism("darkglass", Gi, SK, 5.0, top=False)
    for k in range(9):
        z = 5.0 + 4.0 * k
        h.prism("stone", Gr, z, z + 1.4, top=False, bottom=True)
        h.prism("darkglass", Gi, z + 1.4, z + 4.0, top=False)
    h.prism("stone", Gr, 41.0, 42.5, top_g="roof")
    # deck piers on the three outward faces, a stair core at the NE end, a parapet round the top deck
    for i in (0, 1, 5):
        p, q = Gr[i], Gr[(i + 1) % len(Gr)]; L = math.hypot(q[0] - p[0], q[1] - p[1]); n = max(2, int(round(L / 8.0)))
        for k in range(1, n): _hb_post(h, p, q, L * k / n, 0.8, 5.0, 41.0, 0.0, 0.4, "concrete")
    p, q = Gr[5], Gr[0]
    _hb_strip(h, p, q, 22.0, 31.0, 0.0, 46.0, 0.0, 1.2, "concrete")      # stair / lift core
    _hb_walls(h, _hb_offset(Gr, -0.25), 42.5, 43.6, ["concrete"] * len(Gr))

hilton_bayfront()
