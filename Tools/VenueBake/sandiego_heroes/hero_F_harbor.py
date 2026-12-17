# hero_F_harbor.py: segment F waterline (Harbor Island, Shelter Island, Point Loma bay side, Spanish Landing / NTC, Rosecrans). exec'd into blender_sandiego_heroes.py.
# Footprints = the OSM extrusions in Resources/Skylines/sandiego.bytes (min-rotated-rect frame, simplified 1.3 m); each hero is turned to heading 90-ang so its keep-out
# is the footprint's rectangle + 2.5 m. Detail (window grid, slabs, doors, portholes) only on edges whose outward normal faces the water (per-hero `dirs`); the rest are plain walls.
# Heights: OSM extrusion heights (roof top); storey counts / colours / roof forms are visual estimates from general knowledge (no web lookup). Private prefix _fb_.
_FB = {}
_FB['Hilton HI Tower'] = dict(lat=32.725206, lon=-117.209029, ang=-53.1, kx=24.6, ky=23.1, dirs=[(-0.8, 0.6), (0.8, -0.6)],
    parts=[(14030, 33.0, [(-9.8, -21.2), (-3.1, -23.1), (10.9, -20.4), (10.3, -11.1), (13.5, -3.5), (17.5, 1.0), (24.6, 3.8), (21.0, 19.1), (14.0, 23.1), (0.4, 18.3), (-13.6, 23.1), (-20.9, 16.7), (-23.7, 11.2), (-24.6, 2.5), (-13.3, -4.1), (-9.1, -16.1)])])
_FB['Hilton HI Wing'] = dict(lat=32.725101, lon=-117.210649, ang=-171.7, kx=36.1, ky=32.4, dirs=[(-0.14, -0.99), (0.14, 0.99)],
    parts=[(14029, 25.0, [(35.9, -23.2), (36.1, -4.0), (5.7, -4.1), (5.4, 32.4), (-12.9, 32.1), (-12.8, -1.9), (-36.1, -2.1), (-36.1, -26.4), (-11.3, -26.5), (-11.1, -32.1), (1.5, -32.4), (1.4, -23.3)])])
_FB['Sheraton Bay Wing'] = dict(lat=32.725707, lon=-117.202791, ang=8.2, kx=64.7, ky=29.4, dirs=[(0.14, 0.99), (-0.14, -0.99)],
    parts=[(14008, 6.0, [(56.8, -27.3), (64.7, 27.7), (49.8, 29.4), (49.4, 23.4), (21.4, 26.4), (20.4, 19.5), (-62.3, 29.4), (-64.7, 5.9), (17.7, -2.9), (16.7, -13.4), (19.2, -13.8), (17.6, -27.8), (32.6, -29.4), (34.1, -15.5), (41.6, -16.5), (40.9, -21.0), (45.5, -21.2), (45.3, -26.2)])])
_FB['Sheraton Eventide Tent'] = dict(lat=32.725644, lon=-117.198991, ang=-90.5, kx=30.9, ky=17.1, dirs=[(-1.0, -0.01), (1.0, 0.01), (-0.01, 1.0), (0.01, -1.0)],
    parts=[(15043, 10.0, [(-30.6, -17.1), (30.6, -16.6), (30.9, 17.1), (-30.9, 17.1)])])
_FB['Harbor Island East Restaurant'] = dict(lat=32.724568, lon=-117.188013, ang=105.1, kx=41.4, ky=17.4, dirs=[(-0.26, -0.97), (-0.97, 0.26), (0.97, -0.26)],
    parts=[(14995, 10.7, [(35.8, 13.8), (27.5, 13.9), (27.4, 15.5), (-41.2, 17.4), (-41.4, 5.0), (-38.3, 5.2), (-39.3, -4.4), (-32.1, -4.8), (-34.4, -13.0), (-14.2, -17.4), (-13.2, -15.6), (22.9, -16.6), (23.6, -6.3), (37.6, -6.5), (38.3, 0.1), (41.4, -0.2), (41.4, 17.4), (36.1, 16.8)])])
_FB['Bay Club Hotel'] = dict(lat=32.715685, lon=-117.224965, ang=-135.0, kx=56.1, ky=24.0, dirs=[(0.0, -0.99), (-0.0, 0.99)],
    parts=[(207, 15.7, [(27.7, 4.4), (-9.9, 6.6), (-9.2, 20.8), (-11.7, 24.0), (-25.9, 24.0), (-28.7, 21.1), (-29.5, 7.6), (-52.5, 8.7), (-55.7, 5.5), (-56.1, -13.3), (-52.9, -16.5), (-33.4, -17.6), (-33.7, -19.3), (-28.7, -19.3), (-25.2, -23.6), (-15.6, -24.0), (-12.8, -20.4), (-6.4, -19.7), (53.9, -21.8), (56.1, 20.1), (52.9, 23.2), (33.7, 24.0), (30.5, 20.8), (29.8, 5.9)])])
_FB['Casa del Mar'] = dict(lat=32.712396, lon=-117.229, ang=45.4, kx=87.2, ky=20.9, dirs=[(0.01, 0.99), (-0.01, -0.99)],
    parts=[(12682, 10.2, [(-32.9, 17.2), (-38.4, -17.2), (-19.3, -20.9), (-16.4, -6.0), (14.1, -10.4), (16.0, -4.4), (31.2, -4.8), (31.9, -11.9), (64.9, -5.4), (68.0, -20.0), (87.2, -15.8), (80.7, 17.2), (23.8, 6.9)]), (12681, 12.9, [(-47.8, 20.9), (-84.0, 19.7), (-84.0, 12.6), (-87.2, 12.2), (-86.9, 4.8), (-83.7, 5.1), (-84.8, -4.5), (-83.1, -6.3), (-46.2, -5.1), (-45.8, 1.0), (-43.6, 1.0), (-44.2, 18.0), (-48.1, 17.7)])])
_FB['Kona Kai'] = dict(lat=32.709356, lon=-117.232036, ang=43.0, kx=81.6, ky=33.7, dirs=[(-0.03, 0.99), (0.03, -0.99)],
    parts=[(12687, 8.0, [(68.8, -12.7), (68.3, -10.3), (60.2, -10.9), (59.2, 6.5), (70.6, 6.9), (76.0, -6.4), (81.6, -4.1), (79.3, 1.5), (74.4, -0.8), (61.7, 28.9), (24.4, 28.7), (24.2, 33.7), (8.2, 33.5), (8.4, 27.8), (1.1, 33.2), (-6.7, 33.7), (-12.5, 27.4), (-11.9, 21.4), (-18.7, 20.8), (-17.9, 9.8), (-13.3, 10.4), (-7.4, 4.2), (-7.3, 0.6), (-0.2, 0.9), (-0.9, -11.6), (8.4, -11.3), (8.2, -15.9), (26.6, -16.0), (26.5, -12.4)]), (12688, 8.0, [(-81.6, 3.4), (-55.6, -29.8), (-43.6, -29.4), (-43.4, -32.9), (7.4, -33.7), (7.9, -27.3), (22.0, -26.1), (22.0, -15.8), (8.2, -15.9), (8.4, -11.3), (-44.2, -11.7), (-66.8, 15.6)])])
_FB['Rosecrans Warehouse A'] = dict(lat=32.706093, lon=-117.237726, ang=91.6, kx=53.3, ky=24.8, dirs=[(-0.03, -1.0)],
    parts=[(12501, 13.4, [(53.3, 20.5), (49.3, 20.6), (49.4, 24.6), (25.3, 24.8), (25.6, 14.7), (24.0, 14.8), (24.3, 22.8), (21.3, 22.9), (20.0, 14.9), (19.8, 24.4), (-53.0, 23.0), (-53.3, -22.2), (-48.8, -22.3), (-48.9, -24.3), (-31.8, -24.8), (-32.0, -14.2), (-30.5, -14.3), (-30.7, -22.3), (-27.7, -22.4), (-26.5, -14.4), (-26.8, -24.4), (19.9, -24.8), (20.2, -14.2), (21.0, -21.3), (24.5, -21.4), (24.2, -14.3), (25.7, -14.4), (25.5, -23.9), (49.5, -24.1), (49.7, -19.6), (52.7, -19.7)])])
_FB['Rosecrans Warehouse B'] = dict(lat=32.705955, lon=-117.23714, ang=91.3, kx=50.3, ky=13.0, dirs=[(-0.02, -1.0)],
    parts=[(12536, 14.2, [(-50.3, 5.7), (-50.2, -11.4), (-34.6, -11.3), (-34.9, -3.7), (-31.4, -3.8), (-31.5, -7.8), (1.1, -7.5), (1.3, 3.0), (4.3, 1.4), (4.6, -8.6), (21.7, -8.5), (21.6, -13.0), (34.6, -12.8), (34.7, -8.3), (50.3, -8.1), (50.3, 13.0), (4.6, 13.0), (4.4, 6.0), (0.9, 6.0), (0.9, 4.5), (-2.1, 4.6), (-2.0, 10.6), (-28.6, 10.2), (-28.8, 2.7), (-31.3, 2.7), (-31.4, -1.3), (-33.4, -1.2), (-33.2, 5.8)])])
_FB['Point Loma Fuel Tanks'] = dict(lat=32.705811, lon=-117.240947, ang=0.0, kx=69.5, ky=160.9, dirs=[(1.0, 0.0)],
    parts=[(12498, 16.0, [(58.5, 120.2), (63.5, 125.2), (67.5, 139.3), (62.0, 152.8), (49.9, 160.4), (34.9, 158.4), (28.9, 154.3), (24.3, 147.8), (22.3, 140.3), (22.3, 132.8), (25.3, 125.7), (37.4, 116.2), (44.9, 115.2)]), (12559, 10.0, [(59.5, 29.4), (64.5, 34.4), (67.5, 41.4), (66.5, 55.5), (63.0, 62.0), (50.4, 69.5), (43.4, 70.0), (35.9, 68.0), (29.4, 63.5), (22.8, 49.9), (23.3, 41.9), (26.4, 34.9), (37.9, 25.9), (45.9, 24.3)]), (12560, 10.5, [(60.5, -62.0), (65.5, -57.0), (68.5, -49.9), (68.0, -35.9), (64.0, -29.4), (51.9, -21.8), (36.9, -23.3), (26.4, -34.4), (24.3, -49.4), (27.4, -56.5), (32.9, -62.0), (46.9, -67.0)]), (12562, 15.5, [(61.5, -153.3), (69.5, -141.8), (68.5, -127.2), (65.0, -120.7), (52.4, -113.2), (45.4, -112.7), (31.4, -119.2), (24.8, -132.8), (25.3, -140.8), (28.4, -147.8), (39.9, -157.4), (47.9, -158.4)]), (12563, 12.5, [(-29.9, -156.3), (-21.8, -144.3), (-22.8, -129.7), (-26.9, -123.7), (-32.4, -118.7), (-46.4, -115.7), (-60.0, -122.2), (-64.5, -128.2), (-66.5, -135.8), (-66.0, -143.3), (-58.0, -156.3), (-51.4, -159.9), (-43.4, -160.9)]), (12564, 13.3, [(-30.9, -65.0), (-22.8, -53.0), (-21.8, -45.4), (-23.3, -38.4), (-27.4, -32.4), (-32.9, -27.4), (-46.9, -24.3), (-60.5, -30.4), (-67.5, -44.4), (-64.0, -59.0), (-51.9, -68.5), (-36.9, -68.5)]), (12565, 12.2, [(-31.9, 26.9), (-24.3, 38.9), (-23.3, 46.4), (-24.8, 53.5), (-28.9, 59.5), (-34.4, 64.5), (-48.4, 67.5), (-62.0, 61.0), (-66.5, 55.0), (-68.5, 47.4), (-65.5, 32.9), (-53.5, 23.3), (-38.4, 23.3)]), (12566, 14.8, [(-32.9, 120.2), (-27.9, 125.2), (-24.8, 132.3), (-25.8, 146.3), (-29.4, 152.8), (-41.9, 160.4), (-48.9, 160.9), (-56.5, 158.9), (-63.0, 154.3), (-69.5, 140.8), (-69.0, 132.8), (-66.0, 125.7), (-61.0, 120.2), (-46.4, 115.2)])])
_FB['NTC Barracks 822'] = dict(lat=32.723871, lon=-117.220618, ang=143.6, kx=109.7, ky=11.0, dirs=[(-0.21, 0.96), (0.21, -0.96)],
    parts=[(822, 14.2, [(-107.0, 8.9), (-109.5, 9.0), (-109.7, -9.3), (-107.9, -11.0), (109.5, -9.7), (109.7, 11.0), (-106.7, 11.0)])])
_FB['NTC Hall 824'] = dict(lat=32.723146, lon=-117.219173, ang=143.9, kx=30.2, ky=25.7, dirs=[(-0.43, 0.93), (0.29, -0.9)],
    parts=[(824, 12.0, [(30.1, 20.3), (25.4, 20.0), (25.5, 25.0), (3.4, 23.8), (3.3, 25.6), (-4.2, 25.7), (-4.3, 20.7), (-30.2, 20.5), (-30.2, -16.2), (-18.6, -15.8), (-18.7, -18.3), (-4.3, -18.4), (-4.1, -21.3), (1.4, -21.1), (1.0, -25.7), (19.0, -25.7), (19.3, -21.1), (25.8, -21.3), (25.9, -13.8), (30.2, -13.8)])])
_FB['Point Loma Crescent'] = dict(lat=32.720464, lon=-117.229158, ang=54.4, kx=39.9, ky=30.7, dirs=[(0.02, -0.97), (-0.02, 0.97)],
    parts=[(780, 22.0, [(33.5, 30.7), (23.4, 24.1), (21.7, 26.6), (14.0, 21.7), (16.4, 18.5), (19.6, 20.8), (22.0, 17.5), (23.4, 13.0), (21.8, 1.4), (13.9, -9.2), (7.5, -13.2), (0.2, -14.1), (-11.5, -10.7), (-9.8, -8.9), (-15.1, -4.0), (-17.6, -6.5), (-22.4, 3.7), (-22.8, 14.5), (-19.5, 21.2), (-17.0, 19.3), (-15.4, 22.3), (-20.6, 25.3), (-21.7, 23.3), (-33.8, 30.7), (-38.7, 18.6), (-39.9, 6.6), (-37.6, -5.3), (-31.1, -16.1), (-19.8, -25.9), (-5.8, -30.7), (13.6, -28.6), (25.9, -21.6), (35.0, -10.2), (39.9, 4.5), (39.6, 15.3)])])
_FB['USS Recruit'] = dict(lat=32.72847, lon=-117.216308, ang=21.2, kx=36.1, ky=3.8, dirs=[(0.93, -0.36), (-0.36, -0.93), (0.36, 0.93), (-0.93, 0.36)],
    parts=[(899, 22.0, [(21.6, -3.5), (36.1, 0.5), (20.7, 3.8), (-32.1, 3.8), (-36.1, 0.5), (-35.6, -2.4), (-31.8, -3.8)])])
_FB['SDYC Clubhouse'] = dict(lat=32.718189, lon=-117.229243, ang=53.9, kx=24.4, ky=20.4, dirs=[(-0.81, -0.59), (0.59, -0.81)],
    parts=[(710, 8.0, [(-24.4, 19.0), (-24.4, -20.2), (11.9, -20.4), (11.4, -9.6), (24.4, -9.5), (24.3, 15.3), (16.9, 16.1), (16.8, 20.4)])])

def _fb_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

class _FbFace:
    """Wall frame on edge a->b of a CCW ring: u along the wall, d outward, z up. Quads wind CCW seen from outside."""
    def __init__(self, h, a, b):
        self.h = h; self.a = a; L = math.hypot(b[0] - a[0], b[1] - a[1]); self.L = L
        self.tx, self.ty = (b[0] - a[0]) / L, (b[1] - a[1]) / L; self.nx, self.ny = self.ty, -self.tx
    def P(self, u, d, z): return (self.a[0] + self.tx * u + self.nx * d, self.a[1] + self.ty * u + self.ny * d, z)
    def quad(self, g, u0, u1, z0, z1, d): self.h.quad(g, self.P(u0, d, z0), self.P(u1, d, z0), self.P(u1, d, z1), self.P(u0, d, z1))
    def box(self, g, u0, u1, z0, z1, d0, d1, top=False, bottom=False, sides=False):
        P = self.P; h = self.h
        h.quad(g, P(u0, d1, z0), P(u1, d1, z0), P(u1, d1, z1), P(u0, d1, z1))
        if sides:
            h.quad(g, P(u0, d0, z0), P(u0, d1, z0), P(u0, d1, z1), P(u0, d0, z1))
            h.quad(g, P(u1, d1, z0), P(u1, d0, z0), P(u1, d0, z1), P(u1, d1, z1))
        if top: h.quad(g, P(u0, d0, z1), P(u0, d1, z1), P(u1, d1, z1), P(u1, d0, z1))
        if bottom: h.quad(g, P(u0, d0, z0), P(u1, d0, z0), P(u1, d1, z0), P(u0, d1, z0))

def _fb_edges(ring, dirs):
    """(a, b, length, faces-the-water) for each edge of a CCW ring; only water-facing edges get detail."""
    out = []
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < 0.5: continue
        nx, ny = (b[1] - a[1]) / L, -(b[0] - a[0]) / L
        out.append((a, b, L, any(nx * d[0] + ny * d[1] > 0.3 for d in dirs)))
    return out

def _fb_inset(ring, d):
    """Mitred inward offset of a CCW ring (negative d grows it)."""
    n = len(ring); ln = []
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]; L = math.hypot(b[0] - a[0], b[1] - a[1]) or 1e-9
        tx, ty = (b[0] - a[0]) / L, (b[1] - a[1]) / L
        ln.append((a[0] - ty * d, a[1] + tx * d, tx, ty))
    out = []
    for i in range(n):
        p, q = ln[i - 1], ln[i]; den = p[2] * q[3] - p[3] * q[2]
        pt = (q[0], q[1])
        if abs(den) > 1e-3:
            t = ((q[0] - p[0]) * q[3] - (q[1] - p[1]) * q[2]) / den
            x, y = p[0] + p[2] * t, p[1] + p[3] * t
            if math.hypot(x - ring[i][0], y - ring[i][1]) <= 3.0 * abs(d) + 0.5: pt = (x, y)
        out.append(pt)
    return out

def _fb_perim(ring): return sum(math.hypot(ring[(i + 1) % len(ring)][0] - ring[i][0], ring[(i + 1) % len(ring)][1] - ring[i][1]) for i in range(len(ring)))

def _fb_hip(h, ring, z0, rise, over, g, top_g=None, d=None, wall=None):
    """Hipped / pavilion roof on a ring: eave overhang, sloped skirt to an inset ring, flat top. d = horizontal run of the slope."""
    if d is None: d = min(max(0.8 * abs(area(ring)) / _fb_perim(ring), 1.5), 9.0)
    out = _fb_inset(ring, -over); inn = _fb_inset(ring, d); n = len(ring); ze = z0 - 0.3
    for i in range(n):
        j = (i + 1) % n
        h.quad(g, (out[i][0], out[i][1], ze), (out[j][0], out[j][1], ze), (inn[j][0], inn[j][1], z0 + rise), (inn[i][0], inn[i][1], z0 + rise))
    h.cap(top_g or g, inn, z0 + rise, True)

def _fb_windows(h, ring, dirs, z0, nfl, pitch, bw=3.4, pw=2.0, ph=1.9, sill=0.9, tones=None, slab=None, slab_d=1.0, rail=None, pier=None, edge=1.0, minL=4.0):
    """Window grid, floor slabs, rails and piers on the water-facing edges only."""
    tones = tones or ("darkglass", "darkglass", "darkglass", "window", "glass")
    for a, b, L, det in _fb_edges(ring, dirs):
        if not det or L < max(minL, bw * 0.8): continue
        f = _FbFace(h, a, b); u0, u1 = edge, L - edge
        n = max(1, int(round((u1 - u0) / bw))); step = (u1 - u0) / n
        for fl in range(nfl):
            zb = z0 + fl * pitch
            if slab: f.box(slab, u0 - 0.15, u1 + 0.15, zb - 0.28, zb + 0.04, 0.0, slab_d, bottom=True)
            if rail and slab_d > 0.2 and fl > 0: f.quad(rail, u0, u1, zb, zb + 1.0, slab_d - 0.02)
            for k in range(n):
                uc = u0 + (k + 0.5) * step
                g = tones[_fb_hash(a[0] + uc, a[1], zb) % len(tones)]
                f.quad(g, uc - pw / 2, uc + pw / 2, zb + sill, zb + sill + ph, 0.06)
        if pier:
            for k in range(n + 1):
                uc = u0 + k * step
                f.box(pier, uc - 0.17, uc + 0.17, z0, z0 + nfl * pitch, 0.0, 0.3)

def _fb_ground(h, ring, dirs, z0, z1, mat="darkglass", post="concrete", bw=4.0, edge=1.0):
    """Lobby / storefront glazing band with posts on water-facing edges."""
    for a, b, L, det in _fb_edges(ring, dirs):
        if not det or L < 6.0: continue
        f = _FbFace(h, a, b); u0, u1 = edge, L - edge
        n = max(1, int(round((u1 - u0) / bw))); step = (u1 - u0) / n
        for k in range(n):
            f.quad(mat, u0 + k * step + 0.25, u0 + (k + 1) * step - 0.25, z0, z1, 0.06)
        for k in range(n + 1): f.box(post, u0 + k * step - 0.2, u0 + k * step + 0.2, 0.0, z1 + 0.2, 0.0, 0.35)
        f.box(post, u0 - 0.2, u1 + 0.2, z1 + 0.2, z1 + 0.55, 0.0, 0.8, top=True, bottom=True)

def _fb_bbox(ring):
    xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
    return min(xs), max(xs), min(ys), max(ys)

def _fb_hero(name):
    d = _FB[name]
    return Hero(name, d["lat"], d["lon"], 90.0 - d["ang"], d["kx"] + 2.5, d["ky"] + 2.5), d

def _fb_roofbits(h, ring, H, seed, n=2, g="roof"):
    """Roof plant: lift overrun, louvre blocks, a mast, scattered on a flat roof."""
    c = centroid(ring); x0, x1, y0, y1 = _fb_bbox(ring)
    for k in range(n):
        r = _fb_hash(seed, k) % 100 / 100.0
        px = c[0] + (r - 0.5) * (x1 - x0) * 0.35; py = c[1] + ((_fb_hash(seed, k + 5) % 100) / 100.0 - 0.5) * (y1 - y0) * 0.35
        h.obox("concrete" if k == 0 else g, px, py, 0.0, 3.2 - k * 0.5, 2.4, H, H + 3.0 - k * 0.6)
    h.beam("metal", (c[0], c[1], H + 2.5), (c[0], c[1], H + 8.0), 0.07)

def _fb_tower(name, H, p0, nfl, pitch, wall="stucco", bw=3.6, pw=2.1, ph=1.9, sill=0.85, slab="concrete", slab_d=1.1, rail="glass", pier=None, lobby=True):
    """Modern hotel block: glazed lobby storey, punched window grid with balcony slabs, projecting cornice, parapet and roof plant."""
    h, d = _fb_hero(name); ring = ccw(d["parts"][0][2]); dirs = d["dirs"]
    ze = p0 + nfl * pitch
    h.prism(wall, ring, SK, ze + 0.8, top=False)
    if lobby: _fb_ground(h, ring, dirs, 0.5, p0 - 0.6, bw=4.2)
    _fb_windows(h, ring, dirs, p0 + 0.3, nfl, pitch, bw, pw, ph, sill, slab=slab, slab_d=slab_d, rail=rail, pier=pier)
    h.prism("stone", _fb_inset(ring, -0.45), ze + 0.1, ze + 0.75, top=False, bottom=True)
    h.prism("concrete", _fb_inset(ring, -0.2), ze + 0.75, H, top_g="roof")
    _fb_roofbits(h, ring, H, int(H * 10), 3)
    return h

def _fb_lowrise(name, part, z_eave, wall="stucco", roof="terracotta", rise=2.6, nfl=2, p0=0.0, bw=3.0, pw=1.5, ph=1.6, sill=0.9, slab="wood", slab_d=0.9, rail="wood", over=0.8, cornice=True, arcade=False, d=None, hero=None):
    """Mediterranean / tiki low-rise: stucco walls, window grid + balcony rail on the water faces, tile pavilion roof."""
    h, dd = hero if hero else _fb_hero(name)
    ring = ccw(dd["parts"][part][2]); dirs = dd["dirs"]
    h.prism(wall, ring, SK, z_eave, top=False)
    if arcade: _fb_ground(h, ring, dirs, 0.5, 3.0, bw=3.6)
    pitch = (z_eave - p0 - 0.6) / nfl
    _fb_windows(h, ring, dirs, p0, nfl, pitch, bw, pw, ph, sill, slab=slab, slab_d=slab_d, rail=rail, pier=None, tones=("window", "window", "darkglass", "glass"))
    if cornice: h.prism("stone", _fb_inset(ring, -0.3), z_eave - 0.5, z_eave, top=False)
    _fb_hip(h, ring, z_eave, rise, over, roof, d=d)
    return h

# ---- 1-2. Hilton San Diego Airport / Harbor Island: tower (9 floors) and the lower wing -------------------------------------------------
def _fb_hilton():
    h = _fb_tower("Hilton HI Tower", 33.0, 4.8, 8, 3.4, wall="stucco", slab="concrete", pier="precast" if False else None)
    c = centroid(_FB["Hilton HI Tower"]["parts"][0][2])
    h.pyramid("metal", rect(1.2, 1.2, c[0] + 4, c[1] - 2), 36.0, 38.5)          # roof sign mast
    _fb_tower("Hilton HI Wing", 25.0, 4.6, 6, 3.3, wall="stucco", slab="concrete", slab_d=1.0)

# ---- 3. Sheraton Bay Tower low wing: three-storey stucco, tile roof -----------------------------------------------------------------------
def _fb_sheraton_wing():
    h, d = _fb_hero("Sheraton Bay Wing")
    _fb_lowrise("", 0, 5.2, wall="stucco", roof="terracotta", rise=2.0, nfl=2, p0=0.3, bw=3.3, pw=1.8, ph=1.7, slab="stone", rail="paint", slab_d=0.8, hero=(h, d))
    ring = d["parts"][0][2]
    for k in range(3):                                                                   # chimney / vent stacks on the pavilion roof
        r = ring[(k * 5 + 2) % len(ring)]; c = centroid(ring)
        h.box("stucco", (r[0] + c[0]) / 2 - 0.6, (r[0] + c[0]) / 2 + 0.6, (r[1] + c[1]) / 2 - 0.6, (r[1] + c[1]) / 2 + 0.6, 5.0, 8.4)

# ---- 4. Sheraton Eventide convention tent: white peaked tent, clear side panels --------------------------------------------------------------
def _fb_tent():
    h, d = _fb_hero("Sheraton Eventide Tent"); hx, hy = 30.4, 16.8; nx, ny = 4, 2; ew = 3.7
    h.box("fabric", -hx, hx, -hy, hy, SK, ew, top=False)
    wx, wy = 2 * hx / nx, 2 * hy / ny
    for i in range(nx):
        for j in range(ny):
            x0, y0 = -hx + i * wx, -hy + j * wy
            h.pyramid("fabric", rect(wx / 2, wy / 2, x0 + wx / 2, y0 + wy / 2), ew, 9.8)
            ax, ay = x0 + wx / 2, y0 + wy / 2
            h.beam("metal", (ax, ay, 9.7), (ax, ay, 11.2), 0.07)
    for sy in (-1, 1):                                                                   # clear vinyl side windows + poles
        for k in range(15): h.quad("window", *[(-hx + 1.0 + k * 4.0 + a, sy * (hy + 0.05), z) for a, z in ((0, 0.5), (3.0, 0.5), (3.0, 2.9), (0, 2.9))][::sy])
    for sx in (-1, 1):
        for k in range(8): h.quad("window", *[(sx * (hx + 0.05), -hy + 1.0 + k * 4.0 + a, z) for a, z in ((0, 0.5), (3.0, 0.5), (3.0, 2.9), (0, 2.9))][::-sx])
    for i in range(nx + 1):
        for sy in (-1, 1): h.beam("metal", (-hx + i * wx, sy * (hy + 0.1), 0.0), (-hx + i * wx, sy * (hy + 0.1), ew + 0.2), 0.12)

# ---- 5. Harbor Island east restaurant ------------------------------------------------------------------------------------------------
def _fb_hi_east():
    h, d = _fb_hero("Harbor Island East Restaurant"); ring = ccw(d["parts"][0][2]); dirs = d["dirs"]
    h.prism("stucco", ring, SK, 9.0, top=False)
    _fb_ground(h, ring, dirs, 0.5, 4.2, bw=3.2)
    _fb_windows(h, ring, dirs, 4.8, 1, 4.2, bw=3.2, pw=2.4, ph=2.2, sill=0.9, slab="stone", slab_d=1.8, rail="glass", tones=("glass", "darkglass", "glass", "window"))   # upper dining floor + terrace
    h.prism("metal", _fb_inset(ring, -1.0), 8.7, 9.4, top=True, bottom=True)
    h.prism("stone", ring, 9.4, 10.7, top_g="roof")
    c = centroid(ring); h.obox("metal", c[0], c[1], 0.0, 4.0, 2.6, 10.7, 13.0)         # kitchen exhaust hood / stair penthouse
    h.beam("metal", (c[0] + 3, c[1], 13.0), (c[0] + 3, c[1], 17.5), 0.07)

# ---- 6. Bay Club Hotel & Marina (Shelter Island): tiki-style pitched roofs --------------------------------------------------------------------------------
def _fb_bay_club():
    h, d = _fb_hero("Bay Club Hotel")
    _fb_lowrise("", 0, 11.5, wall="stucco", roof="roof", rise=2.8, d=2.8, nfl=3, p0=0.4, bw=3.4, pw=1.7, ph=1.7, sill=0.9, slab="wood", slab_d=1.2, rail="wood", over=1.2, hero=(h, d))
    for x, y in ((-30.0, 15.0), (33.0, -2.0), (-48.0, -5.0)):                            # cupola / vent turrets on the ridge
        h.prism("roof", ngon(x, y, 1.6, 8), 15.5, 16.2); h.pyramid("roof", ngon(x, y, 1.6, 8), 16.2, 18.0)

# ---- 7. Casa del Mar / Casa Marina (Shelter Island) ----------------------------------------------------------------------------------------------
def _fb_casa():
    h, d = _fb_hero("Casa del Mar")
    for k, (z, nfl) in enumerate(((9.0, 2), (10.5, 3))):
        _fb_lowrise("", k, z, wall="stucco", roof="terracotta", rise=2.5, d=3.0, nfl=nfl, p0=0.3, bw=3.1, pw=1.6, ph=1.5, slab="stucco", slab_d=0.85, rail="wood", hero=(h, d), arcade=False)

# ---- 8. Kona Kai resort ------------------------------------------------------------------------------------------------------------------
def _fb_kona():
    h, d = _fb_hero("Kona Kai")
    for k in range(2):
        _fb_lowrise("", k, 6.8, wall="stucco", roof="terracotta", rise=2.2, d=2.6, nfl=2, p0=0.2, bw=3.0, pw=1.5, ph=1.6, slab="stucco", slab_d=0.85, rail="wood", hero=(h, d))

# ---- 9-10. Rosecrans waterfront sheds (Naval Base Point Loma): painted block, gable roof, roller doors on the bay face ------------------------------------------
def _fb_shed(name, eave, rise):
    h, d = _fb_hero(name); ring = ccw(d["parts"][0][2]); dirs = d["dirs"]
    x0, x1, y0, y1 = _fb_bbox(ring)
    h.prism("concrete", ring, SK, eave, top=False)
    for a, b, L, det in _fb_edges(ring, dirs):
        if not det or L < 8.0: continue
        f = _FbFace(h, a, b); n = max(2, int(L / 7.0)); step = (L - 4.0) / n
        for k in range(n):
            u = 2.0 + k * step
            f.quad("metal", u + 0.8, u + step - 0.8, 0.4, 5.0, 0.07)                          # roller doors
            f.quad("darkglass", u + 1.2, u + step - 1.2, eave - 3.2, eave - 1.3, 0.07)          # clerestory strip
        for k in range(n + 1): f.box("steel", 2.0 + k * step - 0.25, 2.0 + k * step + 0.25, 0.0, eave + 0.2, 0.0, 0.4)
        f.box("steel", 1.7, L - 1.7, eave - 0.5, eave + 0.3, 0.0, 0.6, top=True, bottom=True)
    for a, b, L, det in _fb_edges(ring, dirs):
        if not det or L < 8.0: continue
        f = _FbFace(h, a, b)
        for k in range(int(L / 2.4)): f.quad("steel", 1.0 + k * 2.4, 1.15 + k * 2.4, 5.2, eave - 3.4, 0.05)       # cladding ribs above the doors
        f.box("metal", 3.0, L - 3.0, 5.4, 5.7, 0.0, 2.2, top=True, bottom=True)                                  # dock canopy
    along = "x" if (x1 - x0) >= (y1 - y0) else "y"
    gable(h, x0, x1, y0, y1, eave, eave + rise, along=along, wall="concrete", g="metal", over=0.5)
    if along == "x": h.box("steel", x0 + 4, x1 - 4, -0.9, 0.9, eave + rise - 0.4, eave + rise + 0.9)               # ridge monitor
    else: h.box("steel", -0.9, 0.9, y0 + 4, y1 - 4, eave + rise - 0.4, eave + rise + 0.9)

# ---- 11. Point Loma fuel tank farm (DFSP): eight 45 m tanks, floating roofs at different fill levels --------------------------------------------------------
def _fb_tanks():
    h, d = _fb_hero("Point Loma Fuel Tanks")
    for i, (pid, ht, ring) in enumerate(d["parts"]):
        cx = sum(p[0] for p in ring) / len(ring); cy = sum(p[1] for p in ring) / len(ring)
        r = sum(math.hypot(p[0] - cx, p[1] - cy) for p in ring) / len(ring); top = 15.5
        rg = ngon(cx, cy, r, 24)
        h.prism("paint", rg, SK, top, top=False)
        h.prism("steel", ngon(cx, cy, r + 0.15, 24), top - 0.7, top, top=False)             # rim / wind girder
        h.prism("steel", ngon(cx, cy, r - 0.4, 24), top - 0.5 - (top - max(ht, 9.0)) * 0.55, top - 0.4 - (top - max(ht, 9.0)) * 0.55, top=True, top_g="steel")   # floating roof deck
        for k in range(10):                                                              # spiral stair as stepped beams
            a0 = 0.5 + k * 0.28; a1 = a0 + 0.28; z0 = 0.5 + k * (top - 1.5) / 10; z1 = z0 + (top - 1.5) / 10
            h.beam("steel", (cx + (r + 0.35) * math.cos(a0), cy + (r + 0.35) * math.sin(a0), z0), (cx + (r + 0.35) * math.cos(a1), cy + (r + 0.35) * math.sin(a1), z1), 0.16)
        h.box("steel", cx + r * 0.2, cx + r * 0.2 + 1.4, cy - 0.7, cy + 0.7, top - 0.5, top + 0.5)

# ---- 12-13. Naval Training Center bayside buildings (Spanish Landing): long stucco barracks with tile roofs ---------------------------------------------------
def _fb_ntc():
    h, d = _fb_hero("NTC Barracks 822")
    _fb_lowrise("", 0, 11.6, wall="stucco", roof="terracotta", rise=3.0, nfl=3, p0=0.3, bw=3.2, pw=1.7, ph=1.8, sill=0.8, slab="stone", slab_d=0.5, rail=None, over=1.0, arcade=False, hero=(h, d))
    ring = ccw(d["parts"][0][2])
    h2, d2 = _fb_hero("NTC Hall 824")
    _fb_lowrise("", 0, 9.4, wall="stucco", roof="terracotta", rise=2.2, d=3.2, nfl=2, p0=0.3, bw=3.2, pw=1.7, ph=1.8, sill=0.9, slab="stone", slab_d=0.5, rail=None, over=1.0, hero=(h2, d2))

# ---- 14. Point Loma crescent apartments ---------------------------------------------------------------------------------------------------
def _fb_crescent():
    h = _fb_tower("Point Loma Crescent", 22.0, 3.4, 5, 3.4, wall="stucco", bw=3.0, pw=1.7, ph=1.7, sill=0.9, slab="concrete", slab_d=1.1, rail="paint", lobby=False)

# ---- 15. USS Recruit (NTC): the landlocked ship-shaped training building ------------------------------------------------------------------------------------------
def _fb_recruit():
    h, d = _fb_hero("USS Recruit"); ring = ccw(d["parts"][0][2])
    h.prism("steel", ring, SK, 4.6, top=False)
    h.cap("deck", ring, 4.6, True)
    for a, b, L, det in _fb_edges(ring, d["dirs"]):
        if L < 4.0: continue
        f = _FbFace(h, a, b)
        for k in range(int((L - 2.0) / 2.6)): f.quad("darkglass", 1.4 + k * 2.6, 2.3 + k * 2.6, 2.6, 3.4, 0.05)   # portholes
        f.box("steel", 0.0, L, 4.6, 5.2, 0.0, 0.18)                                                                 # bulwark
    h.box("steel", -20.0, -3.0, -2.3, 2.3, 4.6, 8.2)                                      # forward superstructure
    h.box("steel", -17.0, -6.0, -1.9, 1.9, 8.2, 10.8); h.box("darkglass", -17.2, -16.6, -1.6, 1.6, 8.6, 10.2)
    h.box("steel", 2.0, 11.0, -2.0, 2.0, 4.6, 7.4)
    h.prism("paint", ngon(-0.5, 0.0, 1.6, 10), 7.4, 13.4); h.prism("paint", ngon(8.0, 0.0, 1.5, 10), 7.4, 12.4)    # funnels
    h.prism("metal", ngon(-0.5, 0.0, 1.7, 10), 13.4, 14.0); h.prism("metal", ngon(8.0, 0.0, 1.6, 10), 12.4, 13.0)
    for sx in (-1, 1):
        for y in (-1.2, 1.2): h.beam("steel", (-12.0 + sx * 1.0, y, 10.8), (-11.0, y * 0.2, 21.0), 0.18)           # mast legs
    h.beam("steel", (-11.0, 0.0, 14.0), (-11.0, 0.0, 22.5), 0.2)
    h.beam("steel", (-11.0, -3.0, 18.0), (-11.0, 3.0, 18.0), 0.12)
    h.prism("steel", ngon(24.0, 0.0, 1.8, 10), 4.6, 6.4); h.prism("steel", ngon(-27.0, 0.0, 1.8, 10), 4.6, 6.4)    # gun mounts
    h.beam("metal", (24.0, 0.0, 5.6), (30.0, 0.0, 5.9), 0.2); h.beam("metal", (-27.0, 0.0, 5.6), (-32.5, 0.0, 5.9), 0.2)

# ---- 16. San Diego Yacht Club clubhouse -----------------------------------------------------------------------------------------------------
def _fb_sdyc():
    h, d = _fb_hero("SDYC Clubhouse")
    _fb_lowrise("", 0, 6.2, wall="paint", roof="terracotta", rise=3.0, nfl=2, p0=0.3, bw=3.2, pw=1.6, ph=1.7, sill=0.8, slab="stone", slab_d=0.8, rail="paint", over=0.8, arcade=False, hero=(h, d))
    c = centroid(d["parts"][0][2])
    h.beam("paint", (c[0], c[1], 8.0), (c[0], c[1], 20.0), 0.1)                           # flagstaff
    h.box("fabric", c[0] + 0.1, c[0] + 2.4, c[1] - 0.05, c[1] + 0.05, 17.0, 19.2)

for _f in (_fb_hilton, _fb_sheraton_wing, _fb_tent, _fb_hi_east, _fb_bay_club, _fb_casa, _fb_kona, _fb_tanks, _fb_ntc, _fb_crescent, _fb_recruit, _fb_sdyc):
    _f()
_fb_shed("Rosecrans Warehouse A", 10.8, 2.6)
_fb_shed("Rosecrans Warehouse B", 11.2, 3.0)
