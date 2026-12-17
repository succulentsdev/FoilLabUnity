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
import math, random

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


def _hb_frame(p, q):
    dx, dy = q[0] - p[0], q[1] - p[1]; l = math.hypot(dx, dy); tx, ty = dx / l, dy / l
    return l, tx, ty, ty, -tx

def _hb_front(h, g, p, q, u0, u1, z0, z1, d):
    """One flat quad on wall p->q, d metres proud (outward), facing out."""
    l, tx, ty, nx, ny = _hb_frame(p, q); pt = lambda u: (p[0] + tx * u + nx * d, p[1] + ty * u + ny * d)
    A, B = pt(u0), pt(u1)
    h.quad(g, (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))

def _hb_slab(h, g, p, q, u0, u1, z0, z1, d):
    """A proud band: outer face + underside (the top is never seen from the water level)."""
    l, tx, ty, nx, ny = _hb_frame(p, q); pt = lambda u, dd: (p[0] + tx * u + nx * dd, p[1] + ty * u + ny * dd)
    A, B, C, D = pt(u0, d), pt(u1, d), pt(u1, 0.0), pt(u0, 0.0)
    h.quad(g, (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))
    h.quad(g, (D[0], D[1], z0), (C[0], C[1], z0), (B[0], B[1], z0), (A[0], A[1], z0))

def _hb_pier(h, g, p, q, u, w, z0, z1, d):
    """A fin w wide, d proud: front and both flanks only (no hidden back, no top)."""
    l, tx, ty, nx, ny = _hb_frame(p, q); u0, u1 = max(0.0, u - w / 2), min(l, u + w / 2)
    pt = lambda uu, dd: (p[0] + tx * uu + nx * dd, p[1] + ty * uu + ny * dd)
    A, B, C, D = pt(u0, d), pt(u1, d), pt(u1, 0.0), pt(u0, 0.0)
    h.quad(g, (A[0], A[1], z0), (B[0], B[1], z0), (B[0], B[1], z1), (A[0], A[1], z1))
    h.quad(g, (D[0], D[1], z0), (A[0], A[1], z0), (A[0], A[1], z1), (D[0], D[1], z1))
    h.quad(g, (B[0], B[1], z0), (C[0], C[1], z0), (C[0], C[1], z1), (B[0], B[1], z1))

def _hb_curtain(h, rng, p, q, k0, k1, FP, piers=True):
    """Curtain-wall face p->q: slab-edge spandrels every floor, fins every second bay, a seeded mix of lit / dark / blinded panes."""
    L = math.hypot(q[0] - p[0], q[1] - p[1]); nb = max(2, int(round(L / 3.2))); bw = L / nb
    for k in range(k0, k1 + 1):
        z = k * FP
        _hb_slab(h, "precast", p, q, 0.0, L, z - 0.45, z + 0.55, 0.14)                      # slab-edge spandrel, a pale ribbon
        if k >= k1: break
        zw0, zw1 = z + 0.55, z + FP - 0.45; b = 0
        while b < nb:
            r = rng.random()
            if r < 0.10:                                                                     # dark / unlit bays, runs of 1-3
                run = min(nb - b, 1 + int(rng.random() * 3)); _hb_front(h, "darkglass", p, q, b * bw + 0.05, (b + run) * bw - 0.05, zw0 + 0.05, zw1 - 0.05, 0.05); b += run
            elif r < 0.145:                                                                   # blinds half drawn
                _hb_front(h, "precast", p, q, b * bw + 0.1, (b + 1) * bw - 0.1, zw1 - (zw1 - zw0) * rng.choice((0.35, 0.5, 0.7)), zw1 - 0.05, 0.05); b += 1
            else: b += 1
    if piers:
        for j in range(2, nb, 2): _hb_pier(h, "stone", p, q, j * bw, 0.55, k0 * FP - 0.45, k1 * FP + 0.55, 0.42)

def _hb_mullions(h, g, ring, z0, z1, spacing, w=0.14, d=0.07, faces=None, transoms=()):
    n = len(ring)
    for i in (faces if faces is not None else range(n)):
        p, q = ring[i], ring[(i + 1) % n]; L = math.hypot(q[0] - p[0], q[1] - p[1]); m = max(1, int(round(L / spacing)))
        for j in range(1, m): _hb_front(h, g, p, q, L * j / m - w / 2, L * j / m + w / 2, z0, z1, d)
        for zt in transoms: _hb_front(h, g, p, q, 0.0, L, zt - 0.07, zt + 0.07, d)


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
    # Curtain walls: 30 floors of slab-edge spandrels, fins every second bay and a seeded mix of lit / dark / blinded panes on every visible glass face.
    rng = random.Random(2008); FP = ROOF / 30.0
    _hb_curtain(h, rng, U[0], U[1], 7, 29, FP)                      # bay (SE) face of the NE slab, above the 26 m podium
    _hb_curtain(h, rng, U[6], U[7], 7, 29, FP)                      # bay (SE) face of the SW slab
    _hb_curtain(h, rng, U[4], U[5], 3, 29, FP)                      # long NW face of the SW slab (garage covers the NE part)
    _hb_curtain(h, rng, U[2], U[3], 12, 29, FP)                     # NW face of the NE slab above the garage
    for i in (0, 6, 4, 2):                                          # darker plant storey under the parapet
        _hb_front(h, "darkglass", U[i], U[(i + 1) % 8], 2.3, math.hypot(U[(i + 1) % 8][0] - U[i][0], U[(i + 1) % 8][1] - U[i][1]) - 2.3, 29 * FP + 0.55, ROOF - 0.95, 0.1)
    # end walls (solid precast): vertical rib pairs and a stair-core strip so they are not blank
    for i, ks in ((1, (2, 17)), (5, (2, 17))):
        p, q = U[i], U[(i + 1) % 8]; L = math.hypot(q[0] - p[0], q[1] - p[1])
        for fr in (0.33, 0.67): _hb_pier(h, "stone", p, q, L * fr, 0.6, 26.6, ROOF - 0.9, 0.3)
        _hb_slab(h, "concrete", p, q, L * 0.45, L * 0.55, 26.6, ROOF - 3.0, 0.12)
    for k in (11, 15, 19, 23, 27):                                  # a deeper slab band every fourth floor, wrapped round the outline
        _hb_band(h, "stone", U, 0.32, k * FP - 0.45, k * FP + 0.55, top=False)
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
    # roof clutter: fan stacks on the SW plant room, a window-washing rig on the NE slab, mast + stair-cap louvres, parapet lip shadow line
    for cx in (-35.0, -28.5, -22.0):
        h.prism("metal", [(x - OX, y - OY) for x, y in ngon(cx, 4.5, 1.5, 8)], 119.6, 121.0, top_g="roof")
    h.prism("concrete", T([(28, -8), (34, -8), (34, -4.5), (28, -4.5)]), TOP, 119.4, top_g="roof")          # BMU cab
    h.beam("metal", (31 - OX, -6.5 - OY, 119.0), (31 - OX, -15.8 - OY, 119.0), 0.22)                        # BMU boom out over the parapet
    h.beam("metal", (31 - OX, -15.8 - OY, 119.0), (31 - OX, -15.8 - OY, 115.8), 0.1)
    h.beam("metal", (-OX, -OY, 123.4), (-OX, -OY, 131.0), 0.14); h.beam("metal", (-OX + 2.0, -OY + 1.0, 123.4), (-OX + 2.0, -OY + 1.0, 127.5), 0.1)
    for u in range(10, 56, 4):                                                                                # louvre fins on the roof screens
        for i in (0, 6):
            p, q = U[i], U[(i + 1) % 8]
            if u < math.hypot(q[0] - p[0], q[1] - p[1]) - 8.0: _hb_pier(h, "concrete", p, q, u, 0.3, TOP, TOP + 1.5, -3.2)
    _hb_band(h, "metal", U, 0.4, ROOF - 0.15, ROOF + 0.05, top=False)                                       # shadow line under the parapet lip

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

    # podium detail seen from the water: ground-floor mullions + transom, panel reveals, glazing bars on the pre-function band, cornice, pavilion mullions
    Qi = _hb_offset(Q, -1.5)
    _hb_mullions(h, "metal", Qi, SK + 0.5, 6.3, 2.8, 0.16, 0.06, faces=(0, 1, 3), transoms=(3.3, 6.2))
    for i in (0, 1, 3):
        p, q = Q[i], Q[(i + 1) % 4]; L = math.hypot(q[0] - p[0], q[1] - p[1]); n = max(4, int(round(L / 5.6)))
        for k in range(1, n):
            _hb_front(h, "metal", p, q, L * k / n - 0.07, L * k / n + 0.07, 6.5, 24.6, 0.06)                    # precast panel joints
        for z in (11.0, 21.5): _hb_front(h, "metal", p, q, 0.0, L, z - 0.1, z + 0.1, 0.07)
    _hb_mullions(h, "metal", Q, 11.1, 21.4, 2.8, 0.2, 0.3, faces=(0, 3), transoms=(16.2,))
    _hb_band(h, "stone", Q, 0.55, 23.7, 24.6, top=False)                                                    # cornice under the parapet
    for g, i, u0, u1, d0, d1, z1 in (("darkglass", 0, 14.0, 52.0, -20.0, -6.0, 31.0), ("darkglass", 3, 14.0, 36.0, -18.0, -6.0, 30.0)):
        p, q = Q[i], Q[(i + 1) % 4]
        dx, dy = q[0] - p[0], q[1] - p[1]; l = math.hypot(dx, dy); tx, ty = dx / l, dy / l; nx, ny = ty, -tx
        pt = lambda u, d: (p[0] + tx * u + nx * d, p[1] + ty * u + ny * d)
        _hb_mullions(h, "metal", ccw([pt(u0, d0), pt(u1, d0), pt(u1, d1), pt(u0, d1)]), 26.2, z1 - 0.9, 2.4, 0.14, 0.06)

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
