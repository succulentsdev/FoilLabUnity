# hero_I_embarcadero.py: Segment I, the downtown Embarcadero waterfront strip (Navy Pier to Spanish Landing, Seaport to the Hilton Bayfront). Mid-size and low-rise
# buildings 8-40 m that the OSM block extrusions rendered as featureless boxes: B Street cruise terminal + pier head, Portside Pier, Fish Market, Seaport Village west
# (Edgewater Grill) and east cottages, Marriott Hall, Rady Shell, the Marina Park pier restaurant, two parking structures + a waterside garage, Edge / Alley / Harbor Dr
# mid-rise / Residence Inn / Valentina / Hilton Garden Inn, and the Coast Guard Sector office block + hangar. Each is a hero on its real OSM footprint
# (Resources/Skylines/sandiego.bytes, rings simplified to 0.6 m, metres east/north of the anchor = bbox centre, heading 90). Detail (window ribbons, piers, ledges,
# rails) only on the walls facing the bay ("bay" = compass bearing toward the nearest water); back and hidden faces are plain prisms. Heights are OSM unless a comment says
# otherwise. Self-contained (_ie_* helpers); exec'd into blender_sandiego_heroes.py. SD_HERO_MODULES=hero_I_embarcadero.py for an isolated test build.
_IE = {
    'cruise': {'lat': 32.71767, 'lon': -117.174988, 'hx': 134.0, 'hy': 25.6, 'bay': 274, 'parts': [
        {'H': 4.0, 'rect': (0.0, 0.0, 134.1, 25.4, 0.1), 'ring': [(-134.0, 21.1), (-54.2, 21.1), (-54.2, 24.1), (-49.7, 24.6), (42.2, 24.6), (42.2, 23.6), (47.2, 23.6), (47.2, 21.6), (120.5, 21.6), (120.5, 25.6), (134.0, 25.6), (134.0, -25.1), (-128.5, -25.6), (-128.5, -19.1), (-134.0, -19.1)]},
    ]},
    'bhead': {'lat': 32.717147, 'lon': -117.17571, 'hx': 41.9, 'hy': 11.5, 'bay': 277, 'parts': [
        {'H': 18.7, 'rect': (17.1, -2.0, 24.8, 9.0, 180.0), 'ring': [(-7.8, 7.0), (41.9, 7.0), (41.9, -11.0), (-7.8, -11.0)]},
        {'H': 28.8, 'rect': (-33.1, -0.0, 11.5, 8.8, 90.0), 'ring': [(-41.9, 11.5), (-24.3, 11.5), (-24.3, -11.5), (-41.9, -11.5)]},
    ]},
    'portside': {'lat': 32.719415, 'lon': -117.173645, 'hx': 17.3, 'hy': 36.4, 'bay': 270, 'parts': [
        {'H': 8.0, 'rect': (0.0, -0.0, 36.4, 17.3, 90.0), 'ring': [(-2.8, -26.8), (-17.3, -26.8), (-17.3, 32.9), (-15.3, 36.4), (-8.3, 36.4), (-8.3, 33.4), (13.8, 33.4), (13.8, 21.3), (15.8, 17.8), (13.8, 16.3), (11.8, 16.3), (11.8, 14.8), (17.3, 14.8), (17.3, -11.8), (13.8, -11.8), (13.3, -19.3), (14.8, -19.3), (14.8, -23.3), (16.3, -24.8), (17.3, -29.4), (12.3, -35.9), (6.8, -36.4), (1.8, -33.4), (0.3, -31.4), (-0.3, -24.8), (-2.8, -24.8)]},
    ]},
    'fish': {'lat': 32.711882, 'lon': -117.175466, 'hx': 12.0, 'hy': 15.8, 'bay': 246, 'parts': [
        {'H': 23.9, 'rect': (0.7, 0.6, 14.6, 10.0, 101.9), 'ring': [(-12.0, 12.8), (3.0, 15.8), (5.0, 6.8), (9.5, 7.3), (12.0, -5.3), (-0.5, -7.8), (1.0, -14.3), (-6.0, -15.8)]},
    ]},
    'garageW': {'lat': 32.710173, 'lon': -117.171992, 'hx': 25.8, 'hy': 33.6, 'bay': 234, 'parts': [
        {'H': 30.3, 'rect': (-2.1, -2.7, 32.4, 18.4, 109.1), 'ring': [(8.8, 22.1), (25.8, -27.1), (10.3, -32.6), (8.8, -27.1), (-10.8, -33.6), (-24.8, 8.0), (-23.8, 8.0), (-25.8, 13.6), (-22.3, 15.1), (-24.8, 22.1), (3.8, 33.6)]},
    ]},
    'edgewater': {'lat': 32.708826, 'lon': -117.171636, 'hx': 48.2, 'hy': 25.8, 'bay': 224, 'parts': [
        {'H': 23.1, 'rect': (28.2, -5.0, 28.6, 14.0, 126.6), 'ring': [(24.1, 17.8), (28.6, 17.8), (28.6, 8.3), (29.6, 8.3), (29.6, 4.3), (32.6, 4.8), (32.6, 1.3), (36.1, -1.3), (43.2, -1.8), (43.7, -8.3), (41.2, -8.3), (41.2, -9.8), (48.2, -9.8), (48.2, -25.8), (32.6, -25.8), (32.6, -21.8), (29.1, -21.8), (29.1, -18.3), (22.1, -18.3), (22.1, -14.8), (18.1, -10.8), (15.1, -10.8), (15.1, -3.3), (11.0, -3.3), (11.0, 0.3), (7.5, 0.3), (7.5, 15.3), (14.6, 15.3), (14.6, 18.8), (24.1, 18.8)]},
        {'H': 16.0, 'rect': (-37.6, 18.3, 10.5, 7.5, 0.0), 'ring': [(-29.6, 21.3), (-29.1, 23.3), (-27.1, 23.3), (-27.1, 16.3), (-28.6, 16.3), (-27.6, 14.8), (-28.6, 12.8), (-33.1, 12.8), (-35.6, 10.8), (-47.7, 10.8), (-48.2, 18.8), (-47.2, 18.3), (-47.2, 25.3), (-39.1, 25.8), (-39.1, 21.3)]},
    ]},
    'spe': {'lat': 32.708819, 'lon': -117.168323, 'hx': 71.5, 'hy': 30.6, 'bay': 199, 'parts': [
        {'H': 29.7, 'rect': (-17.6, -20.2, 19.4, 10.2, 0.8), 'ring': [(-12.3, -10.0), (-12.3, -13.0), (-5.3, -12.5), (-5.3, -23.1), (-3.8, -23.1), (-3.8, -20.6), (-0.8, -20.6), (-0.8, -22.6), (1.8, -22.6), (1.3, -28.6), (-0.3, -30.1), (-34.4, -30.6), (-34.9, -28.1), (-36.9, -28.1), (-36.9, -19.6), (-34.9, -19.6), (-34.9, -12.0), (-23.8, -12.0), (-23.8, -10.0)]},
        {'H': 28.9, 'rect': (-59.2, -13.0, 14.6, 12.3, 90.0), 'ring': [(-46.9, -15.1), (-53.0, -22.1), (-54.5, -20.6), (-59.0, -25.6), (-63.5, -25.6), (-63.5, -27.6), (-71.5, -27.6), (-71.5, 1.5), (-61.0, 1.5), (-61.0, -3.0)]},
        {'H': 28.0, 'rect': (5.0, 8.9, 27.4, 12.5, 113.4), 'ring': [(-0.8, 30.6), (-0.3, 28.6), (4.8, 28.6), (4.8, 27.6), (6.8, 27.6), (6.8, 23.6), (8.3, 23.6), (8.3, 21.1), (9.8, 21.1), (9.8, 17.6), (14.8, 17.6), (15.3, 5.0), (9.8, 5.0), (9.8, 1.0), (17.3, 1.0), (17.8, -10.0), (15.3, -10.0), (15.3, -16.6), (5.3, -17.1), (5.3, -10.5), (-0.3, -10.5), (-0.3, 0.5), (5.3, 0.5), (5.3, 5.0), (-0.3, 5.0), (-0.3, 20.1), (-13.3, 19.6), (-13.8, 30.6)]},
        {'H': 22.8, 'rect': (60.6, -2.5, 26.1, 10.7, 89.4), 'ring': [(60.0, 23.6), (71.5, 23.1), (71.0, -28.6), (59.0, -28.6), (52.4, -19.1), (50.4, -13.0), (49.9, -4.5), (52.4, 3.0), (59.5, 13.0)]},
        {'H': 19.5, 'rect': (-36.3, 11.8, 20.0, 10.9, 47.6), 'ring': [(-38.4, -4.5), (-39.9, -4.5), (-39.9, -6.0), (-46.4, -6.0), (-46.4, -4.5), (-47.9, -4.5), (-47.9, 6.0), (-46.9, 6.0), (-45.9, 16.1), (-43.4, 16.1), (-43.4, 17.1), (-38.4, 17.1), (-38.9, 25.1), (-34.4, 25.1), (-34.4, 27.1), (-24.8, 28.1), (-23.8, 27.6), (-23.8, 23.6), (-21.8, 23.6), (-21.3, 12.0), (-31.9, 3.5), (-31.9, 0.5), (-34.9, 0.5), (-34.9, 3.0), (-37.4, 3.0), (-37.4, 1.0), (-38.4, 1.0)]},
    ]},
    'mhall': {'lat': 32.709137, 'lon': -117.1661, 'hx': 61.2, 'hy': 49.9, 'bay': 205, 'parts': [
        {'H': 15.0, 'rect': (-3.0, 3.1, 63.0, 47.0, 6.0), 'ring': [(-53.2, 10.3), (-40.7, 27.9), (-45.2, 31.4), (-43.2, 33.4), (-44.7, 33.9), (-31.6, 42.9), (-24.6, 46.4), (-16.6, 48.9), (-3.0, 49.9), (18.6, 43.4), (17.6, 40.9), (41.7, 24.3), (42.2, 18.3), (47.7, 19.3), (51.7, 5.8), (57.2, -1.8), (61.2, -5.3), (47.7, -6.8), (49.7, -31.9), (43.2, -39.4), (-57.2, -49.9), (-60.7, -48.9), (-61.2, -44.9), (-55.7, -43.9), (-56.7, -37.9), (-48.7, -28.9)]},
    ]},
    'rady': {'lat': 32.704741, 'lon': -117.165815, 'hx': 20.1, 'hy': 19.8, 'bay': 225, 'parts': [
        {'H': 18.3, 'rect': (-4.0, 2.4, 19.9, 17.8, 54.7), 'ring': [(-12.0, 19.8), (13.6, 13.8), (20.1, 9.8), (18.1, 2.8), (9.5, -9.3), (0.0, -17.3), (-7.0, -19.8), (-15.6, -2.8), (-20.1, 8.8), (-18.1, 13.3)]},
    ]},
    'joes': {'lat': 32.704569, 'lon': -117.163318, 'hx': 25.8, 'hy': 28.9, 'bay': 210, 'parts': [
        {'H': 27.8, 'rect': (1.3, 7.2, 21.6, 17.1, 136.5), 'ring': [(11.3, 21.3), (8.3, 18.3), (25.8, 1.8), (6.8, -18.3), (-6.3, -6.3), (-7.8, -7.8), (-25.8, 9.8), (-12.3, 24.3), (-6.3, 18.8), (3.3, 28.9)]},
        {'H': 15.2, 'rect': (17.1, -20.0, 8.8, 3.9, 136.7), 'ring': [(17.3, -14.8), (25.8, -22.8), (20.8, -28.9), (11.8, -20.3), (14.3, -17.8), (10.8, -14.3), (11.8, -12.8), (15.8, -16.3)]},
    ]},
    'hgarage': {'lat': 32.704016, 'lon': -117.157669, 'hx': 66.0, 'hy': 67.8, 'bay': 237, 'parts': [
        {'H': 22.0, 'rect': (1.1, 2.3, 56.0, 42.2, 51.5), 'ring': [(-49.9, -27.3), (-49.9, 5.9), (-0.8, 67.8), (8.8, 67.8), (66.0, 18.1), (-0.8, -67.8)]},
        {'H': 22.0, 'rect': (-58.0, -10.1, 17.1, 8.0, 90.0), 'ring': [(-49.9, -27.3), (-66.0, -14.1), (-54.0, 1.0), (-57.5, 4.0), (-55.0, 7.0), (-51.4, 4.0), (-49.9, 5.9)]},
    ]},
    'alley': {'lat': 32.714091, 'lon': -117.172566, 'hx': 23.8, 'hy': 44.7, 'bay': 270, 'parts': [
        {'H': 15.0, 'rect': (-1.0, 25.3, 22.6, 19.1, 179.4), 'ring': [(-23.3, 44.7), (21.8, 44.2), (21.3, 7.0), (-23.8, 6.5)]},
        {'H': 15.0, 'rect': (0.0, -23.6, 23.6, 20.8, 0.6), 'ring': [(-23.8, -3.0), (23.3, -3.0), (23.8, -44.2), (-23.3, -44.7)]},
    ]},
    'edge': {'lat': 32.712062, 'lon': -117.172558, 'hx': 24.1, 'hy': 35.9, 'bay': 248, 'parts': [
        {'H': 15.0, 'rect': (0.0, 0.0, 36.1, 23.6, 91.1), 'ring': [(22.6, 30.4), (24.1, -26.3), (19.6, -33.9), (14.1, -35.9), (9.0, -34.4), (-0.5, -26.3), (-10.0, -13.8), (-15.1, -5.3), (-19.6, 5.3), (-22.1, 13.8), (-24.1, 27.9), (-19.6, 33.9), (-14.6, 35.9), (14.1, 35.4), (19.6, 33.4)]},
    ]},
    'wblock': {'lat': 32.718352, 'lon': -117.171542, 'hx': 25.8, 'hy': 37.1, 'bay': 273, 'parts': [
        {'H': 30.0, 'rect': (0.2, 0.0, 36.9, 25.8, 90.6), 'ring': [(21.8, 8.0), (25.8, 8.0), (25.8, -5.5), (20.8, -5.5), (21.3, -36.6), (-24.3, -37.1), (-24.3, -22.6), (6.8, -22.1), (6.8, -7.0), (-24.8, -7.5), (-24.8, 7.5), (4.3, 8.0), (4.3, 22.1), (-25.8, 22.1), (-25.8, 36.6), (21.3, 37.1)]},
    ]},
    'resinn': {'lat': 32.723395, 'lon': -117.17067, 'hx': 30.1, 'hy': 34.9, 'bay': 260, 'parts': [
        {'H': 34.1, 'rect': (-2.6, -3.3, 34.1, 26.4, 101.6), 'ring': [(1.0, 22.3), (0.5, 30.4), (9.0, 32.4), (9.0, 33.9), (16.1, 34.9), (22.1, 7.8), (-10.0, 1.3), (-8.5, -9.8), (24.1, -4.3), (30.1, -31.4), (12.0, -34.9), (10.0, -25.3), (-22.1, -30.9), (-25.6, -12.8), (-28.1, -10.8), (-29.1, -4.3), (-27.6, -1.8), (-30.1, 15.8)]},
    ]},
    'valentina': {'lat': 32.724074, 'lon': -117.170941, 'hx': 34.4, 'hy': 26.1, 'bay': 255, 'parts': [
        {'H': 30.0, 'rect': (0.0, -0.5, 31.0, 21.2, 10.8), 'ring': [(13.3, -1.0), (-29.9, -9.0), (-34.4, 14.6), (25.8, 26.1), (34.4, -15.1), (15.8, -19.1), (13.8, -5.5), (19.8, -4.5), (16.8, 11.5), (11.3, 10.5)]},
        {'H': 11.0, 'rect': (-4.8, -7.7, 24.8, 15.0, 10.6), 'ring': [(-29.9, -9.0), (13.3, -1.0), (11.3, 10.5), (16.8, 11.5), (19.8, -4.5), (13.8, -5.5), (15.8, -19.1), (-21.8, -26.1), (-22.8, -21.6), (-26.9, -22.1)]},
    ]},
    'hgi': {'lat': 32.726234, 'lon': -117.171695, 'hx': 39.1, 'hy': 51.4, 'bay': 239, 'parts': [
        {'H': 19.0, 'rect': (-0.2, 0.0, 45.7, 24.7, 110.8), 'ring': [(-39.1, 33.9), (6.5, 51.4), (39.1, -33.9), (-7.0, -51.4)]},
    ]},
    'uscg': {'lat': 32.726502, 'lon': -117.182563, 'hx': 70.8, 'hy': 34.6, 'bay': 190, 'parts': [
        {'H': 13.1, 'rect': (-46.5, 7.8, 22.2, 13.2, 158.6), 'ring': [(-60.7, 27.6), (-21.1, 12.0), (-30.6, -12.5), (-70.3, 3.0), (-69.3, 5.0), (-70.8, 5.5), (-69.3, 10.5), (-67.8, 10.0)]},
        {'H': 8.6, 'rect': (42.7, 1.1, 31.5, 19.9, 68.3), 'ring': [(15.1, -17.6), (34.1, 29.6), (33.1, 30.6), (33.6, 32.1), (36.1, 32.6), (37.1, 30.6), (41.7, 29.1), (42.2, 30.1), (41.2, 30.1), (42.7, 34.6), (48.7, 32.6), (46.7, 27.1), (70.8, 17.6), (49.7, -34.6), (16.6, -21.1), (14.6, -21.6), (13.0, -19.6)]},
    ]},
}

# ---- helpers (prefix _ie_) ----------------------------------------------------------------------------------------------------------------------------------
def _ie_off(ring, d):
    n = len(ring); out = []
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        def nr(a, b):
            l = math.hypot(b[0] - a[0], b[1] - a[1]) or 1.0
            return ((b[1] - a[1]) / l, -(b[0] - a[0]) / l)
        n1, n2 = nr(p0, p1), nr(p1, p2)
        k = d / max(0.35, 1.0 + n1[0] * n2[0] + n1[1] * n2[1])
        out.append((p1[0] + (n1[0] + n2[0]) * k, p1[1] + (n1[1] + n2[1]) * k))
    return out

def _ie_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

def _ie_new(key, name, water=False):
    d = _IE[key]
    h = Hero(name, d["lat"], d["lon"], 90.0, d["hx"] + 2.5, d["hy"] + 2.5, on_water=water)
    return h, d, [ccw([tuple(p) for p in q["ring"]]) for q in d["parts"]]

def _ie_edges(ring, bay, thr=-0.2, minlen=2.0):
    """Outward-facing edges of a CCW ring whose normal points toward the bay (within thr of the bay bearing)."""
    bx, by = math.sin(math.radians(bay)), math.cos(math.radians(bay)); out = []
    ring = ccw(ring)
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < minlen: continue
        t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0])
        if n[0] * bx + n[1] * by < thr: continue
        out.append((a, b, L, t, n))
    return out

def _ie_piers(h, g, ring, bay, z0, z1, sp, w, d, thr=-0.2, margin=0.3):
    for a, b, L, t, n in _ie_edges(ring, bay, thr, 3.0):
        nb = max(1, int(round((L - 2 * margin) / sp)))
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(nb + 1):
            u = margin + (L - 2 * margin) * k / nb
            u0, u1 = (u, u + w) if k == 0 else (u - w, u) if k == nb else (u - w / 2, u + w / 2)
            h.quad(g, P(u0, d, z0), P(u1, d, z0), P(u1, d, z1), P(u0, d, z1))
            if k < nb: h.quad(g, P(u1, d, z0), P(u1, 0, z0), P(u1, 0, z1), P(u1, d, z1))
            if k > 0: h.quad(g, P(u0, 0, z0), P(u0, d, z0), P(u0, d, z1), P(u0, 0, z1))

def _ie_bands(h, ring, bay, z0, z1, fl, tones, seg=4.5, thr=-0.2, sill=0.9, head=0.7, inset=0.08):
    """Window ribbons on the bay-facing walls: per floor, per ~seg m run, a quad whose glazing group is seeded from `tones` [(group, weight)]."""
    tot = sum(w for _, w in tones)
    for a, b, L, t, n in _ie_edges(ring, bay, thr, 3.0):
        ns = max(1, int(round((L - 0.6) / seg)))
        P = lambda u, z: (a[0] + t[0] * u + n[0] * inset, a[1] + t[1] * u + n[1] * inset, z)
        z = z0
        while z + fl <= z1 + 1e-6:
            for k in range(ns):
                u0 = 0.3 + (L - 0.6) * k / ns; u1 = 0.3 + (L - 0.6) * (k + 1) / ns - 0.25
                r = _ie_hash(a[0] + u0, a[1], z) % tot; g = tones[-1][0]; acc = 0
                for gg, w in tones:
                    acc += w
                    if r < acc: g = gg; break
                h.quad(g, P(u0, z + sill), P(u1, z + sill), P(u1, z + fl - head), P(u0, z + fl - head))
            z += fl

def _ie_ledges(h, g, ring, bay, z0, z1, every, thick, d, thr=-0.2):
    for a, b, L, t, n in _ie_edges(ring, bay, thr, 3.0):
        A = (a[0] + n[0] * d, a[1] + n[1] * d); B = (b[0] + n[0] * d, b[1] + n[1] * d)
        z = z0 + every
        while z < z1 - 0.4:
            h.quad(g, (A[0], A[1], z), (B[0], B[1], z), (B[0], B[1], z + thick), (A[0], A[1], z + thick))
            h.quad(g, (A[0], A[1], z + thick), (B[0], B[1], z + thick), (b[0], b[1], z + thick), (a[0], a[1], z + thick))
            z += every

def _ie_rail(h, ring, bay, z, hgt=1.0, g="metal", thr=-0.2, d=0.5):
    """Balcony / terrace rail: a dark band plus a top rail on the bay-facing edges."""
    for a, b, L, t, n in _ie_edges(ring, bay, thr, 3.0):
        A = (a[0] + n[0] * d, a[1] + n[1] * d); B = (b[0] + n[0] * d, b[1] + n[1] * d)
        h.quad("darkglass", (A[0], A[1], z), (B[0], B[1], z), (B[0], B[1], z + hgt), (A[0], A[1], z + hgt))
        h.quad(g, (A[0], A[1], z + hgt), (B[0], B[1], z + hgt), (B[0], B[1], z + hgt + 0.12), (A[0], A[1], z + hgt + 0.12))
        h.quad(g, (A[0], A[1], z), (B[0], B[1], z), (b[0], b[1], z), (a[0], a[1], z))

def _ie_rc(rc, u, v, z):
    cx, cy, hl, hw, ang = rc; c, s = math.cos(math.radians(ang)), math.sin(math.radians(ang))
    return (cx + c * u - s * v, cy + s * u + c * v, z)

def _ie_hip(h, rc, z0, zr, g="roof", over=0.5):
    """Hip roof on an oriented rectangle rc = (cx, cy, half-long, half-short, angle deg)."""
    cx, cy, hl, hw, ang = rc; hl += over; hw += over
    k = (hl - hw) if hl > hw else 0.0
    P = lambda u, v, z: _ie_rc(rc, u, v, z)
    h.poly(g, [P(-hl, -hw, z0), P(hl, -hw, z0), P(k, 0, zr), P(-k, 0, zr)])
    h.poly(g, [P(hl, -hw, z0), P(hl, hw, z0), P(k, 0, zr)])
    h.poly(g, [P(hl, hw, z0), P(-hl, hw, z0), P(-k, 0, zr), P(k, 0, zr)])
    h.poly(g, [P(-hl, hw, z0), P(-hl, -hw, z0), P(-k, 0, zr)])

def _ie_gable(h, rc, z0, zr, g="roof", gg="stucco", over=0.5):
    cx, cy, hl, hw, ang = rc; hl2 = hl + over; hw2 = hw + over
    P = lambda u, v, z: _ie_rc(rc, u, v, z)
    h.poly(g, [P(-hl2, -hw2, z0), P(hl2, -hw2, z0), P(hl2, 0, zr), P(-hl2, 0, zr)])
    h.poly(g, [P(hl2, hw2, z0), P(-hl2, hw2, z0), P(-hl2, 0, zr), P(hl2, 0, zr)])
    h.poly(gg, [P(hl, -hw, z0), P(hl, hw, z0), P(hl, 0, zr)])
    h.poly(gg, [P(-hl, hw, z0), P(-hl, -hw, z0), P(-hl, 0, zr)])

def _ie_roofflat(h, ring, z, par=0.9, pg="concrete"):
    h.prism(pg, ring, z, z + par, top=False)
    h.prism("roof", ring, z - 0.02, z, top=True)

def _ie_plant(h, ring, z, n=3, sz=3.5):
    c = centroid(ring); xs = [p[0] for p in ring]; ys = [p[1] for p in ring]
    sx = (max(xs) - min(xs)) * 0.18; sy = (max(ys) - min(ys)) * 0.14
    for k in range(n):
        ox = c[0] + (k - (n - 1) / 2) * sx * 1.6; oy = c[1] + (0.6 if k % 2 else -0.6) * sy
        h.obox("metal", ox, oy, 0.0, 2.2 + (k % 2), 1.6, z, z + sz * (0.7 + 0.3 * (k % 3)))

def _ie_deck(h, ring, margin=1.5, z=3.0):
    """Pier apron: concrete fascia from below the waterline to z, asphalt top."""
    r = _ie_off(ccw(ring), margin) if margin else ccw(ring)
    h.prism("concrete", r, -1.5, z, top=True, top_g="deck")

def _ie_park(h, ring, bay, z0, levels, lh, thr=-0.2, sp=7.5, spand="precast", pier="concrete"):
    """Open parking structure: spandrel beams + dark voids + piers on the bay-facing walls, solid precast elsewhere."""
    z1 = z0 + levels * lh
    h.prism(spand, ring, z0, z1, top=False)
    for a, b, L, t, n in _ie_edges(ring, bay, thr, 3.0):
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(levels):
            z = z0 + k * lh
            h.quad("darkglass", P(0.4, 0.12, z + 1.0), P(L - 0.4, 0.12, z + 1.0), P(L - 0.4, 0.12, z + lh - 0.1), P(0.4, 0.12, z + lh - 0.1))
    _ie_piers(h, pier, ring, bay, z0, z1, sp, 0.5, 0.3, thr)
    _ie_roofflat(h, ring, z1, 1.1)
    return z1

def _ie_stair(h, cx, cy, hx, hy, z0, z1):
    h.box("glass", cx - hx, cx + hx, cy - hy, cy + hy, z0, z1, top=False)
    for sx in (-hx, hx):
        for sy in (-hy, hy): h.box("metal", cx + sx - 0.25, cx + sx + 0.25, cy + sy - 0.25, cy + sy + 0.25, z0, z1 + 0.6)
    h.box("roof", cx - hx - 0.3, cx + hx + 0.3, cy - hy - 0.3, cy + hy + 0.3, z1, z1 + 0.6)

# ---- buildings ----------------------------------------------------------------------------------------------------------------------------------------------
def _ie_cruise():
    # B Street Pier cruise terminal: long white-grey shed on a concrete pier apron, clerestory under a low-pitched ridge roof, pilasters + dark door openings
    # on both long sides, covered gangway tower and canopy at the bay (west) end. OSM height is 4 m (1 level); the shed here is ~10 m (assumed).
    h, d, (ring,) = _ie_new("cruise", "B Street Cruise Ship Terminal", water=True)
    _ie_deck(h, ring, 0.0, 3.0)
    for x in range(-125, 132, 12):
        for y in (-24.2, 24.2): h.box("metal", x - 0.3, x + 0.3, y - 0.3, y + 0.3, 3.0, 3.9)
    shed = [(-72.0, -17.5), (126.0, -17.5), (126.0, 17.5), (-72.0, 17.5)]
    z0, z1 = 3.0, 12.8
    h.prism("paint", shed, z0, z1, top=False)
    _ie_piers(h, "concrete", shed, 274, z0, z1, 8.0, 0.7, 0.4, -0.3)
    for a, b, L, t, n in _ie_edges(shed, 274, -0.3, 10.0):
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        for k in range(int(L // 16)):
            u = 6 + 16 * k
            if k % 2 == 0 or L < 60: h.quad("darkglass", P(u, 0.1, z0 + 0.4), P(u + 9, 0.1, z0 + 0.4), P(u + 9, 0.1, z0 + 6.4), P(u, 0.1, z0 + 6.4))
            h.quad("window", P(u - 1, 0.1, z0 + 7.2), P(u + 11, 0.1, z0 + 7.2), P(u + 11, 0.1, z0 + 8.6), P(u - 1, 0.1, z0 + 8.6))
        h.quad("steel", P(0.0, 0.5, z0 + 9.0), P(L, 0.5, z0 + 9.0), P(L, 0.5, z0 + 9.5), P(0.0, 0.5, z0 + 9.5))
    h.prism("concrete", _ie_off(shed, 0.4), z1 - 0.1, z1 + 0.5, top=False)
    _ie_gable(h, (27.0, 0.0, 99.0, 17.5, 0.0), z1 + 0.5, z1 + 3.4, "roof", "paint", 0.6)
    for x in range(-56, 120, 22): h.box("metal", x - 3, x + 3, -2.0, 2.0, z1 + 3.0, z1 + 4.6)
    h.box("glass", -86.0, -72.0, -9.0, 9.0, z0, z0 + 11.0, top=False)
    for sy in (-9.0, 9.0):
        for sx in (-86.0, -72.0): h.box("steel", sx - 0.3, sx + 0.3, sy - 0.3, sy + 0.3, z0, z0 + 11.4)
    h.box("roof", -87.0, -71.0, -10.0, 10.0, z0 + 11.0, z0 + 11.8)
    h.box("steel", -110.0, -87.0, -3.5, 3.5, z0 + 7.5, z0 + 9.0)
    h.box("darkglass", -110.0, -87.0, -3.55, 3.55, z0 + 7.9, z0 + 8.8, top=False)

def _ie_bhead():
    # B Street Pier head: two-storey glazed annex with a barrel roof, and a taller glass head-house west of it (OSM 19 m + 29 m; here 11 m + 23 m).
    h, d, (e, w) = _ie_new("bhead", "B Street Pier Head", water=True)
    _ie_deck(h, e, 1.0, 3.0); _ie_deck(h, w, 1.0, 3.0)
    z0 = 3.0
    h.prism("stucco", e, z0, z0 + 11.0, top=False)
    _ie_bands(h, e, 277, z0, z0 + 11.0, 5.2, [("glass", 5), ("darkglass", 2)], 6.0, -0.5, 1.0, 0.8)
    _ie_piers(h, "paint", e, 277, z0, z0 + 11.0, 6.0, 0.5, 0.35, -0.5)
    _ie_roofflat(h, e, z0 + 11.0, 0.8)
    n = 8; y0 = 8.6; cx = 17.1; cy = -2.0
    prof = [(-y0 + 2 * y0 * k / n, z0 + 11.8 + 2.2 * math.sin(math.pi * k / n)) for k in range(n + 1)]
    for (ya, za), (yb, zb) in zip(prof, prof[1:]):
        h.quad("roof", (cx - 24.0, cy + ya, za), (cx + 24.0, cy + ya, za), (cx + 24.0, cy + yb, zb), (cx - 24.0, cy + yb, zb))
    h.prism("glass", w, z0, z0 + 23.0, top=False)
    _ie_piers(h, "metal", w, 277, z0, z0 + 23.0, 3.8, 0.35, 0.3, -0.6)
    _ie_ledges(h, "steel", w, 277, z0, z0 + 23.0, 5.8, 0.25, 0.25, -0.6)
    h.prism("roof", w, z0 + 23.0 - 0.02, z0 + 23.0, top=True)
    h.box("metal", -36.0, -30.0, -3.0, 3.0, z0 + 23.0, z0 + 25.5)
    h.beam("metal", (-33.0, 0.0, z0 + 25.5), (-33.0, 0.0, z0 + 33.0), 0.12)

def _ie_portside():
    # Portside Pier: two-storey bay-front restaurant on its own pier, cream walls, ground-floor glazing and an upper-floor terrace rail, gabled roof bay.
    h, d, (ring,) = _ie_new("portside", "Portside Pier", water=True)
    _ie_deck(h, ring, 1.2, 3.0)
    z0 = 3.0
    h.prism("stucco", ring, z0, z0 + 9.2, top=False)
    _ie_bands(h, ring, 270, z0, z0 + 4.6, 4.6, [("darkglass", 4), ("window", 1)], 4.6, -0.2, 0.5, 0.6)
    _ie_piers(h, "paint", ring, 270, z0, z0 + 9.2, 4.6, 0.4, 0.3, -0.2)
    _ie_bands(h, ring, 270, z0 + 4.6, z0 + 9.2, 4.6, [("window", 4), ("glass", 2)], 4.6, -0.2, 0.7, 0.9)
    h.prism("paint", _ie_off(ring, 0.4), z0 + 4.4, z0 + 4.9, top=False)
    h.prism("concrete", _ie_off(ring, 0.35), z0 + 9.2, z0 + 10.2, top=False)
    h.prism("roof", ring, z0 + 9.18, z0 + 9.2, top=True)
    _ie_gable(h, (0.0, 0.0, 8.0, 5.0, 90.0), z0 + 10.2, z0 + 13.2, "roof", "stucco", 0.4)
    h.obox("metal", 0.0, 9.0, 0.0, 1.8, 1.4, z0 + 10.2, z0 + 12.4)

def _ie_fish():
    # The Fish Market, Tuna Harbor: pale two-storey restaurant block (OSM 24 m, here 11 m), deck dining under a gable roof, big rooftop sign frame.
    h, d, (ring,) = _ie_new("fish", "The Fish Market (Tuna Harbor)")
    rc = d["parts"][0]["rect"]
    h.prism("paint", ring, SK, 5.6, top=False)
    h.prism("stucco", ring, 5.6, 11.4, top=False)
    _ie_bands(h, ring, d["bay"], 0.4, 5.6, 5.2, [("darkglass", 3), ("window", 1)], 5.0, -0.2, 0.6, 0.6)
    _ie_bands(h, ring, d["bay"], 5.6, 11.4, 5.8, [("glass", 3), ("window", 2)], 3.6, -0.2, 0.8, 0.8)
    _ie_piers(h, "concrete", ring, d["bay"], 0.0, 11.4, 4.2, 0.35, 0.25, -0.2)
    _ie_rail(h, ring, d["bay"], 5.6, 1.0, "metal", -0.2, 0.9)
    _ie_ledges(h, "paint", ring, d["bay"], 0.0, 11.4, 5.6, 0.35, 0.5, -0.2)
    _ie_piers(h, "concrete", ring, d["bay"], 5.6, 11.4, 3.6, 0.3, 0.2, -0.2)
    h.prism("paint", _ie_off(ring, 0.4), 11.4, 11.9, top=False)
    _ie_gable(h, rc, 11.9, 14.6, "roof", "stucco", 0.5)
    c = centroid(ring); h.beam("metal", (c[0] - 3.5, c[1], 14.6), (c[0] - 3.5, c[1], 18.8), 0.15); h.beam("metal", (c[0] + 3.5, c[1], 14.6), (c[0] + 3.5, c[1], 18.8), 0.15)
    h.obox("paint", c[0], c[1], math.radians(rc[4]), 5.2, 0.2, 16.0, 19.0)
    h.obox("glass", c[0] + 2.0, c[1] - 1.5, math.radians(rc[4]), 3.6, 2.2, 14.6, 17.6)       # rooftop dining pavilion
    for a, b, L, t, n in _ie_edges(ring, d["bay"], -0.2, 6.0):
        P = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        h.quad("fabric", P(1.0, 0.1, 5.4), P(L - 1.0, 0.1, 5.4), P(L - 1.0, 2.2, 4.2), P(1.0, 2.2, 4.2))      # sailcloth awning over the deck
        for u in (1.2, L / 2, L - 1.2): h.beam("wood", (P(u, 2.1, 0.0)[0], P(u, 2.1, 0.0)[1], 0.0), (P(u, 2.1, 4.2)[0], P(u, 2.1, 4.2)[1], 4.2), 0.12)

def _ie_garagew():
    # Waterside parking structure (unnamed, OSM 30 m; taken here as six open decks over a retail base, ~24 m).
    h, d, (ring,) = _ie_new("garageW", "Harbor Drive Parking Structure")
    h.prism("stucco", ring, SK, 4.8, top=False)
    _ie_bands(h, ring, d["bay"], 0.0, 4.8, 4.8, [("darkglass", 4), ("window", 1)], 5.5, -0.2, 0.5, 0.6)
    z = _ie_park(h, ring, d["bay"], 4.8, 6, 3.2)
    _ie_stair(h, ring[0][0] * 0.9, ring[0][1] * 0.9, 2.6, 2.6, 4.8, z + 3.8)
    for p in ring[::3]: h.beam("metal", (p[0] * 0.92, p[1] * 0.92, z), (p[0] * 0.92, p[1] * 0.92, z + 3.6), 0.1)

def _ie_edgewater():
    # Edgewater Grill at Seaport Village's west end: two-storey stucco restaurant on the boardwalk pier, wood balcony, terracotta hip roof; the small Shorebird hall beside it.
    h, d, (a, b) = _ie_new("edgewater", "Edgewater Grill and Shorebird", water=True)
    ra, rb = d["parts"][0]["rect"], d["parts"][1]["rect"]
    _ie_deck(h, a, 1.6, 3.0); _ie_deck(h, b, 1.2, 3.0)
    z0 = 3.0
    h.prism("stucco", a, z0, z0 + 9.4, top=False)
    _ie_bands(h, a, d["bay"], z0 + 0.4, z0 + 4.6, 4.2, [("darkglass", 3), ("window", 1)], 3.6, -0.2, 0.5, 0.5)
    _ie_bands(h, a, d["bay"], z0 + 4.8, z0 + 9.4, 4.6, [("window", 3), ("glass", 1)], 3.6, -0.2, 0.8, 0.8)
    _ie_rail(h, a, d["bay"], z0 + 4.8, 1.0, "wood", -0.2, 1.1)
    _ie_piers(h, "wood", a, d["bay"], z0, z0 + 4.6, 3.6, 0.3, 0.3, -0.2)
    _ie_hip(h, ra, z0 + 9.4, z0 + 13.6, "terracotta", 0.9)
    h.prism("stucco", b, z0, z0 + 6.4, top=False)
    _ie_bands(h, b, d["bay"], z0 + 0.5, z0 + 5.6, 5.0, [("darkglass", 2), ("window", 1)], 3.0, -0.2, 0.6, 0.6)
    _ie_gable(h, rb, z0 + 6.4, z0 + 9.2, "terracotta", "stucco", 0.5)

def _ie_spe():
    # Seaport Village east end: five 1-2 storey shop/restaurant cottages with terracotta hip and gable roofs, arcaded ground floors and wood balconies.
    # OSM gives them 20-30 m (a default guess); real Seaport Village is 1-2 storeys, so they are 8-9 m here.
    h, d, P = _ie_new("spe", "Seaport Village East Shops")
    mats = ["stucco", "sand", "stucco", "sand", "stucco"]; hts = [8.6, 8.0, 9.4, 8.2, 8.4]
    for i, (ring, part) in enumerate(zip(P, d["parts"])):
        H = hts[i]; rc = part["rect"]; g = mats[i]
        h.prism(g, ring, SK, H, top=False)
        _ie_bands(h, ring, d["bay"], 0.4, H - 0.4, 4.0, [("darkglass", 3), ("window", 1)], 4.0, -0.2, 0.6, 0.6)
        _ie_piers(h, "wood", ring, d["bay"], 0.0, 4.2, 4.0, 0.3, 0.25, -0.2)
        _ie_rail(h, ring, d["bay"], 4.3, 1.0, "wood", -0.2, 0.7)
        h.prism("paint", _ie_off(ring, 0.3), H - 0.1, H + 0.3, top=False)
        if i % 2 == 0: _ie_hip(h, rc, H + 0.3, H + 3.6, "terracotta", 0.7)
        else: _ie_gable(h, rc, H + 0.3, H + 3.2, "terracotta", g, 0.7)
        c = centroid(ring); h.box("stucco", c[0] + 1, c[0] + 2.4, c[1] + 1, c[1] + 2.2, H, H + 5.0)

def _ie_mhall():
    # Marriott Hall (Marriott Marquis ballroom/meeting block): big pale precast box with a glazed pre-function strip, pilasters and a plant roof.
    h, d, (ring,) = _ie_new("mhall", "Marriott Marquis Meeting Hall")
    H = 14.2
    h.prism("precast", ring, SK, H, top=False)
    _ie_piers(h, "stone", ring, d["bay"], 0.0, H, 9.0, 0.9, 0.4, -0.2)
    _ie_bands(h, ring, d["bay"], 0.0, 7.2, 7.2, [("darkglass", 3), ("glass", 2)], 7.5, -0.2, 0.8, 0.8)
    _ie_bands(h, ring, d["bay"], 7.7, 12.8, 5.1, [("glass", 1)], 9.0, -0.2, 0.5, 0.5)
    h.prism("stone", _ie_off(ring, 0.5), 7.0, 7.7, top=False)
    h.prism("stone", _ie_off(ring, 0.6), H - 0.9, H, top=False)
    _ie_roofflat(h, ring, H, 1.1, "stone")
    _ie_plant(h, ring, H, 5, 3.6)

def _ie_rady():
    # Rady Shell (Jacobs Park): white concha, ribbed sails over a stage house; the open side faces the park lawn (SE, assumed).
    h, d, (ring,) = _ie_new("rady", "The Rady Shell")
    rc = d["parts"][0]["rect"]; ang = math.radians(rc[4] - 90.0)
    cx, cy = rc[0], rc[1]; ax = (math.cos(ang), math.sin(ang)); ay = (-ax[1], ax[0])
    pt = lambda u, v, z: (cx + ax[0] * u + ay[0] * v, cy + ax[1] * u + ay[1] * v, z)
    h.prism("stucco", [pt(u, v, 0)[:2] for u, v in ((-10, -9), (-5, -9), (-5, 9), (-10, 9))], SK, 7.5, top=True, top_g="roof")
    h.prism("concrete", [pt(u, v, 0)[:2] for u, v in ((-6, -10), (9, -10), (9, 10), (-6, 10))], SK, 1.3, top=True, top_g="concrete")
    nr, ns = 9, 6
    def arch(s, k):
        th = math.pi * k / nr
        dd = (1.0 - s) * 10.8; rad = math.sqrt(max(11.5 ** 2 - dd * dd, 0.4))      # quarter-sphere concha, open toward +u
        return pt(-5.0 + 11.0 * s, -rad * math.cos(th), 1.3 + rad * 1.2 * math.sin(th))
    for s in range(ns):
        s0, s1 = s / ns, (s + 1) / ns
        for k in range(nr):
            a, b = arch(s0, k), arch(s0, k + 1); c2, d2 = arch(s1, k + 1), arch(s1, k)
            h.poly("fabric", [a, b, c2, d2])
    for k in range(0, nr + 1, 3):
        pts = [arch(s / ns, k) for s in range(ns + 1)]
        for p, q in zip(pts, pts[1:]): h.beam("paint", p, q, 0.18)
    for k in range(nr): h.beam("steel", arch(1.0, k), arch(1.0, k + 1), 0.22)

def _ie_joes():
    # Waterfront restaurant on a pier at Marina Park South (the old Joe's Crab Shack): weathered-wood 2-storey hall, hip metal roof, white lighthouse-style corner tower.
    # OSM 28 m; the tower reaches ~26 m here (assumed), the hall is ~12 m.
    h, d, (a, b) = _ie_new("joes", "Marina Park Pier Restaurant", water=True)
    ra = d["parts"][0]["rect"]
    _ie_deck(h, a, 2.5, 3.0); _ie_deck(h, b, 2.0, 3.0)
    z0 = 3.0
    h.prism("wood", a, z0, z0 + 8.6, top=False)
    _ie_bands(h, a, d["bay"], z0 + 0.4, z0 + 8.2, 3.9, [("window", 3), ("darkglass", 2)], 4.0, -0.2, 0.7, 0.7)
    _ie_rail(h, a, d["bay"], z0 + 4.1, 1.0, "paint", -0.2, 0.9)
    h.prism("paint", _ie_off(a, 0.3), z0 + 8.4, z0 + 8.8, top=False)
    _ie_hip(h, ra, z0 + 8.8, z0 + 12.4, "roof", 0.8)
    tc = _ie_rc(ra, ra[2] * 0.62, -ra[3] * 0.62, 0)
    h.prism("paint", ngon(tc[0], tc[1], 2.6, 8), z0 + 8.0, z0 + 17.5, top=False)
    h.prism("glass", ngon(tc[0], tc[1], 2.9, 8), z0 + 17.5, z0 + 19.8, top=False)
    h.pyramid("roof", ngon(tc[0], tc[1], 3.4, 8), z0 + 19.8, z0 + 23.0, tc[:2])
    for a_, b_, L, t, n in _ie_edges(a, d["bay"], -0.2, 5.0):
        for k in range(int(L // 4.5) + 1):
            u = min(L - 0.3, 0.3 + 4.5 * k); x = a_[0] + t[0] * u + n[0] * 1.3; y = a_[1] + t[1] * u + n[1] * 1.3
            h.beam("wood", (x, y, z0), (x, y, z0 + 4.2), 0.14)
    h.prism("wood", _ie_off(a, 1.3), z0 + 4.2, z0 + 4.55, top=False)
    for k in range(2):
        dc = _ie_rc(ra, ra[2] * (-0.3 + 0.55 * k), 0.0, 0.0)
        _ie_gable(h, (dc[0], dc[1], 2.6, 1.8, ra[4] + 90.0), z0 + 8.6, z0 + 11.2, "roof", "wood", 0.2)    # dormers
    h.prism("steel", ngon(tc[0], tc[1], 3.3, 8), z0 + 17.2, z0 + 17.5, top=False)
    h.beam("metal", (tc[0], tc[1], z0 + 23.0), (tc[0], tc[1], z0 + 27.0), 0.1)
    h.prism("wood", b, z0, z0 + 5.2, top=False)
    _ie_bands(h, b, d["bay"], z0 + 0.4, z0 + 4.8, 4.4, [("window", 1)], 3.0, -0.2, 0.6, 0.6)
    _ie_gable(h, d["parts"][1]["rect"], z0 + 5.2, z0 + 7.0, "roof", "wood", 0.5)

def _ie_hgarage():
    # Hilton Bayfront parking garage: five open precast decks over a retail base, glass stair/elevator tower at the west corner.
    h, d, (ring, tw) = _ie_new("hgarage", "Hilton Bayfront Parking Garage")
    h.prism("stucco", ring, SK, 4.4, top=False)
    _ie_bands(h, ring, d["bay"], 0.0, 4.4, 4.4, [("darkglass", 4), ("window", 1)], 8.0, -0.2, 0.5, 0.5)
    z = _ie_park(h, ring, d["bay"], 4.4, 5, 3.5, sp=8.0)
    h.prism("glass", tw, SK, z + 3.6, top=False)
    _ie_piers(h, "metal", tw, d["bay"], 0.0, z + 3.6, 4.0, 0.35, 0.3, -0.3)
    h.prism("roof", tw, z + 3.58, z + 3.6, top=True)
    for p in ring[::2]: h.beam("metal", (p[0] * 0.95, p[1] * 0.95, z), (p[0] * 0.95, p[1] * 0.95, z + 5.0), 0.1)

def _ie_alley():
    # "Alley" (two teal curtain-wall blocks, ~4 storeys, OSM colour #7faab8): glass body, pale spandrels, dark ground floor, flat roof with plant.
    h, d, P = _ie_new("alley", "The Alley (Pacific Hwy)")
    for ring in P:
        h.prism("darkglass", ring, SK, 4.6, top=False)
        _ie_piers(h, "paint", ring, d["bay"], 0.0, 4.6, 5.0, 0.5, 0.3, -0.2)
        h.prism("glass", ring, 4.6, 14.2, top=False)
        _ie_bands(h, ring, d["bay"], 4.6, 14.2, 3.2, [("glass", 3), ("darkglass", 2), ("window", 1)], 4.0, -0.2, 0.9, 0.6)
        _ie_ledges(h, "paint", ring, d["bay"], 4.6, 14.2, 3.2, 0.3, 0.2, -0.2)
        _ie_piers(h, "paint", ring, d["bay"], 4.6, 14.2, 8.0, 0.5, 0.3, -0.2)
        _ie_roofflat(h, ring, 14.2, 1.0, "paint")
        _ie_plant(h, ring, 14.2, 3, 3.0)

def _ie_edge():
    # "Edge" (teal #7faab8, four storeys, 72 x 47 m): glass body with pale ledge balconies, dark base.
    h, d, (ring,) = _ie_new("edge", "Edge (Pacific Hwy)")
    h.prism("darkglass", ring, SK, 4.4, top=False)
    _ie_piers(h, "concrete", ring, d["bay"], 0.0, 4.4, 6.0, 0.55, 0.3, -0.2)
    h.prism("glass", ring, 4.4, 14.4, top=False)
    _ie_bands(h, ring, d["bay"], 4.4, 14.4, 3.3, [("glass", 3), ("window", 1), ("darkglass", 2)], 4.5, -0.2, 0.9, 0.6)
    _ie_ledges(h, "paint", ring, d["bay"], 4.4, 14.4, 3.3, 0.3, 0.45, -0.2)
    _ie_piers(h, "paint", ring, d["bay"], 4.4, 14.4, 9.0, 0.5, 0.3, -0.2)
    _ie_roofflat(h, ring, 14.4, 1.1, "paint")
    _ie_plant(h, ring, 14.4, 4, 3.2)

def _ie_wblock():
    # Mid-rise block east of the Wyndham (unnamed, OSM 30 m): nine storeys of pale precast with punched windows, stone base, setback top floor.
    h, d, (ring,) = _ie_new("wblock", "Harbor Drive Mid-rise (unnamed)")
    h.prism("darkglass", ring, SK, 4.6, top=False)
    _ie_piers(h, "stone", ring, d["bay"], 0.0, 4.6, 5.5, 0.7, 0.4, -0.2)
    h.prism("stone", _ie_off(ring, 0.4), 4.6, 5.3, top=False)
    h.prism("precast", ring, 5.3, 27.5, top=False)
    _ie_piers(h, "stone", ring, d["bay"], 5.3, 27.5, 9.0, 0.8, 0.45, -0.2)
    _ie_ledges(h, "paint", ring, d["bay"], 5.3, 27.5, 6.9, 0.3, 0.3, -0.2)
    h.prism("stone", _ie_off(ring, 0.5), 27.5, 28.2, top=False)
    top = scale(ring, 0.86)
    h.prism("glass", top, 28.2, 31.6, top=False)
    _ie_piers(h, "metal", top, d["bay"], 28.2, 31.6, 4.0, 0.3, 0.2, -0.2)
    _ie_roofflat(h, top, 31.6, 0.8, "stone")
    _ie_plant(h, top, 31.6, 3, 3.0)

def _ie_resinn():
    # Residence Inn (OSM 34 m): ten storeys of tan precast with ribbon windows, darker stucco top two floors, flat roof with plant.
    h, d, (ring,) = _ie_new("resinn", "Residence Inn Downtown")
    h.prism("darkglass", ring, SK, 4.0, top=False)
    _ie_piers(h, "stone", ring, d["bay"], 0.0, 4.0, 5.0, 0.6, 0.35, -0.2)
    h.prism("sand", ring, 4.0, 28.6, top=False)
    _ie_bands(h, ring, d["bay"], 4.0, 28.6, 3.08, [("window", 4), ("darkglass", 1)], 3.4, -0.2, 0.9, 0.9)
    _ie_piers(h, "stucco", ring, d["bay"], 4.0, 28.6, 6.8, 0.6, 0.3, -0.2)
    _ie_ledges(h, "stucco", ring, d["bay"], 4.0, 28.6, 6.16, 0.3, 0.3, -0.2)
    h.prism("stucco", ring, 28.6, 34.0, top=False)
    _ie_bands(h, ring, d["bay"], 28.6, 34.0, 2.7, [("window", 3), ("darkglass", 1)], 3.4, -0.2, 0.7, 0.7)
    h.prism("concrete", _ie_off(ring, 0.4), 33.8, 34.6, top=False)
    _ie_roofflat(h, ring, 34.0, 0.8, "concrete")
    _ie_plant(h, ring, 34.0, 3, 3.4)

def _ie_valentina():
    # Valentina by Alta: eight-storey tower (stucco, glass balcony stacks, metal rail) with a lower 3-storey wing beside it.
    h, d, (tw, wing) = _ie_new("valentina", "Valentina and Podium Wing")
    h.prism("precast", tw, SK, 4.5, top=False)
    _ie_bands(h, tw, d["bay"], 0.0, 4.5, 4.5, [("darkglass", 3), ("window", 1)], 5.0, -0.2, 0.6, 0.6)
    h.prism("stucco", tw, 4.5, 28.5, top=False)
    _ie_bands(h, tw, d["bay"], 4.5, 28.5, 3.0, [("glass", 3), ("window", 2), ("darkglass", 1)], 3.6, -0.2, 0.7, 0.6)
    _ie_piers(h, "paint", tw, d["bay"], 4.5, 28.5, 7.2, 0.5, 0.35, -0.2)
    _ie_ledges(h, "metal", tw, d["bay"], 4.5, 28.5, 3.0, 0.15, 0.7, -0.2)
    h.prism("sand", tw, 28.5, 30.4, top=False)
    _ie_roofflat(h, tw, 30.4, 0.9, "paint")
    _ie_plant(h, tw, 30.4, 3, 3.0)
    h.prism("precast", wing, SK, 11.0, top=False)
    _ie_bands(h, wing, d["bay"], 0.0, 11.0, 3.6, [("window", 3), ("darkglass", 1)], 4.2, -0.2, 0.8, 0.7)
    _ie_piers(h, "stucco", wing, d["bay"], 0.0, 11.0, 7.0, 0.5, 0.3, -0.2)
    _ie_roofflat(h, wing, 11.0, 0.8, "concrete")

def _ie_hgi():
    # Hilton Garden Inn Bayside (OSM 19 m, 91 x 49): five-storey beige slab, ribbon windows, pilasters, low hip roof.
    h, d, (ring,) = _ie_new("hgi", "Hilton Garden Inn Downtown/Bayside")
    rc = d["parts"][0]["rect"]
    h.prism("stucco", ring, SK, 4.2, top=False)
    _ie_bands(h, ring, d["bay"], 0.0, 4.2, 4.2, [("darkglass", 3), ("window", 1)], 5.0, -0.2, 0.5, 0.6)
    h.prism("sand", ring, 4.2, 17.8, top=False)
    _ie_bands(h, ring, d["bay"], 4.2, 17.8, 3.4, [("window", 3), ("glass", 1)], 3.8, -0.2, 0.9, 0.8)
    _ie_piers(h, "stucco", ring, d["bay"], 4.2, 17.8, 6.8, 0.6, 0.3, -0.2)
    h.prism("stucco", _ie_off(ring, 0.5), 17.8, 18.6, top=False)
    _ie_hip(h, rc, 18.6, 21.6, "roof", 0.6)

def _ie_uscg():
    # Coast Guard Sector San Diego: three-storey Captain of the Port office block and a barrel-roofed Air Station hangar.
    h, d, (off, hang) = _ie_new("uscg", "Coast Guard Sector and Air Station hangar")
    h.prism("precast", off, SK, 11.4, top=False)
    _ie_bands(h, off, d["bay"], 0.4, 11.4, 3.8, [("window", 3), ("darkglass", 1)], 3.4, -0.2, 0.8, 0.8)
    _ie_piers(h, "paint", off, d["bay"], 0.0, 11.4, 6.0, 0.5, 0.3, -0.2)
    _ie_roofflat(h, off, 11.4, 0.8, "paint")
    rc = d["parts"][1]["rect"]; hl, hw = rc[2], rc[3]
    h.prism("metal", hang, SK, 5.2, top=False)
    h.prism("paint", hang, 4.2, 5.2, top=False)
    P = lambda u, v, z: _ie_rc(rc, u, v, z)
    n = 7; prof = [(-hw + 2 * hw * k / n, 5.2 + 3.6 * math.sin(math.pi * k / n)) for k in range(n + 1)]
    for (va, za), (vb, zb) in zip(prof, prof[1:]):
        h.poly("roof", [P(-hl, va, za), P(hl, va, za), P(hl, vb, zb), P(-hl, vb, zb)])
    h.poly("metal", [P(hl, v, z) for v, z in prof])
    h.poly("metal", [P(-hl, v, z) for v, z in reversed(prof)])
    h.quad("darkglass", P(hl + 0.05, -hw * 0.85, 0.2), P(hl + 0.05, hw * 0.85, 0.2), P(hl + 0.05, hw * 0.85, 6.4), P(hl + 0.05, -hw * 0.85, 6.4))
    h.quad("darkglass", P(-hl - 0.05, hw * 0.85, 0.2), P(-hl - 0.05, -hw * 0.85, 0.2), P(-hl - 0.05, -hw * 0.85, 6.4), P(-hl - 0.05, hw * 0.85, 6.4))
    for k in range(-2, 3):
        for sg in (-1, 1): h.beam("steel", P(k * hl * 0.4, sg * hw * 0.98, 0.5), P(k * hl * 0.4, sg * hw * 0.98, 5.4), 0.15)
    for a, b, L, t, n in _ie_edges(off, d["bay"], -0.2, 6.0):
        P2 = lambda u, o, z: (a[0] + t[0] * u + n[0] * o, a[1] + t[1] * u + n[1] * o, z)
        h.quad("darkglass", P2(L * 0.4, 0.1, 0.0), P2(L * 0.6, 0.1, 0.0), P2(L * 0.6, 0.1, 3.2), P2(L * 0.4, 0.1, 3.2))
        h.quad("metal", P2(L * 0.38, 0.1, 3.6), P2(L * 0.62, 0.1, 3.6), P2(L * 0.62, 2.6, 3.3), P2(L * 0.38, 2.6, 3.3))        # entrance canopy
    h.beam("metal", (off[0][0] * 0.3, off[0][1] * 0.3, 11.4), (off[0][0] * 0.3, off[0][1] * 0.3, 19.0), 0.12)               # mast

for _f in (_ie_cruise, _ie_bhead, _ie_portside, _ie_fish, _ie_garagew, _ie_edgewater, _ie_spe, _ie_mhall, _ie_rady, _ie_joes, _ie_hgarage,
           _ie_alley, _ie_edge, _ie_wblock, _ie_resinn, _ie_valentina, _ie_hgi, _ie_uscg):
    _f()
