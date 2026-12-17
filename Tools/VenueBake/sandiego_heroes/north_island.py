# north_island.py: NAS North Island (Halsey Field) aircraft hangars, the big rectangular blocks behind the carrier piers on the Coronado flight line.
# exec'd into blender_sandiego_heroes.py; each hangar is a new hero (keep-out = its bounding box) replacing the flat 8-13 m OSM box.
# The carrier itself is NOT here: VenueCatalog/SanDiegoSetPieces already place the aircraft_carrier prop (USS JFK model) at the Carrier Gate berth.
# Footprints: min-area rectangles fitted to the 4-8 vertex OSM extrusions > 9000 m2 in Resources/Skylines/sandiego.bytes (lat, lon, angle of the
# u axis deg CCW from east, half-u, half-v m). OSM heights are fallbacks (8-13 m); real Navy hangars here are ~20 m tall, so eaves are raised to 15 m
# with a low-pitch gable, plus the long bay-facing face gets a dark door-opening band and pilaster rhythm: the far-field read of an aircraft hangar.
# Detail pass: each hangar is now the shared `_nv_shed` (navbase_sd.py, must load first) with seeded bay tones (stucco/precast/concrete), pilasters,
# a plinth, cornice stripe, eave fascia, standing-seam roof panel tones with ridge cap and ridge ventilators, louvred gables, and on the bay-facing
# long face a 13 m hangar-door run split into 14 m leaves (alternating dark glass / metal) under a steel track header with jambs. ~300-400 tris each.
# Seen from 1.5-3 km.
HANGARS = [
    (32.709408, -117.201741, 31, 47.9, 68.5), (32.708460, -117.197028, 177, 93.7, 28.8), (32.708074, -117.194552, 177, 108.2, 61.9),
    (32.706327, -117.194807, 178, 55.0, 67.4), (32.705673, -117.199842, 88, 74.7, 49.1), (32.695660, -117.196221, 64, 34.2, 91.7),
    (32.696428, -117.195769, 64, 33.0, 91.8), (32.700988, -117.195453, 150, 46.5, 71.6), (32.697911, -117.194901, 63, 33.7, 92.6),
    (32.697141, -117.195348, 64, 33.1, 91.6), (32.693464, -117.197514, 63, 33.7, 92.6), (32.694181, -117.197093, 154, 92.5, 33.2)]

def _ni_hangar(name, lat, lon, ang, hx, hy, EAVE=15.0, RISE=4.5):
    th = math.radians(ang); c, s = math.cos(th), math.sin(th)
    R = lambda u, v, z=0.0: (c * u - s * v, s * u + c * v, z)
    kx = abs(c) * hx + abs(s) * hy + 3.0; ky = abs(s) * hx + abs(c) * hy + 3.0
    h = Hero(name, lat, lon, 90.0, kx, ky)
    ridge_v = hy >= hx                                    # ridge along the long axis
    ha, hb = (hy, hx) if ridge_v else (hx, hy)
    P = (lambda a, b, z: R(b, a, z)) if ridge_v else (lambda a, b, z: R(a, b, z))
    nrm = (c, s) if ridge_v else (-s, c)                  # outward normal of the b = +hb long face; doors go on the face looking toward the bay (east)
    sb = 1 if nrm[0] >= 0 else -1
    L = ha - 7.0
    n = int(L // 14.0)
    _nv_shed(h, P, ha, hb, SK, 0.0, EAVE, RISE, int(abs(lat * 1e5)) % 997, ("stucco", "stucco", "precast", "concrete"), ("roof", "roof", "steel", "roof", "concrete"),
             [(-L, L)], EAVE - 2.5, 14.0, (sb,), bay=15.0, panel=8.0, vents=max(2, int(2 * ha // 32)), pil_w=0.45, pil_d=0.3, ov=0.5,
             doorg=("darkglass", "metal"))

for _i, _hd in enumerate(HANGARS):
    _ni_hangar("NAS North Island Hangar %d" % (_i + 1), *_hd)
