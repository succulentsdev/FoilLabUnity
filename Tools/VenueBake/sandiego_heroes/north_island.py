# north_island.py: NAS North Island (Halsey Field) aircraft hangars, the big rectangular blocks behind the carrier piers on the Coronado flight line.
# exec'd into blender_sandiego_heroes.py; each hangar is a new hero (keep-out = its bounding box) replacing the flat 8-13 m OSM box.
# The carrier itself is NOT here: VenueCatalog/SanDiegoSetPieces already place the aircraft_carrier prop (USS JFK model) at the Carrier Gate berth.
# Footprints: min-area rectangles fitted to the 4-8 vertex OSM extrusions > 9000 m2 in Resources/Skylines/sandiego.bytes (lat, lon, angle of the
# u axis deg CCW from east, half-u, half-v m). OSM heights are fallbacks (8-13 m); real Navy hangars here are ~20 m tall, so eaves are raised to 15 m
# with a low-pitch gable, plus the long bay-facing face gets a dark door-opening band and pilaster rhythm: the far-field read of an aircraft hangar.
# Seen from 1.5-3 km; ~85 tris each.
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
    ring = [R(-hx, -hy)[:2], R(hx, -hy)[:2], R(hx, hy)[:2], R(-hx, hy)[:2]]
    h.prism("concrete", ring, SK, EAVE, top=False)
    def fq(g, pts, want):
        n = cross(tuple(pts[1][i] - pts[0][i] for i in range(3)), tuple(pts[2][i] - pts[0][i] for i in range(3)))
        if sum(n[i] * want[i] for i in range(3)) < 0: pts = list(reversed(pts))
        h.poly(g, pts)
    o = 0.5   # eave overhang
    top = EAVE + RISE
    # gable roof, ridge along v (the long axis) when hy >= hx, else along u
    if hy >= hx:
        for sg in (-1, 1):
            fq("roof", [R(sg * (hx + o), -hy - o, EAVE - 0.3), R(sg * (hx + o), hy + o, EAVE - 0.3), R(0, hy + o, top), R(0, -hy - o, top)], (sg * c, sg * s, 1.0))
        for sv in (-1, 1): fq("concrete", [R(-hx, sv * hy, EAVE), R(hx, sv * hy, EAVE), R(0, sv * hy, top)], (-s * sv, c * sv, 0))
        face_u, door_len = True, hy
    else:
        for sg in (-1, 1):
            fq("roof", [R(-hx - o, sg * (hy + o), EAVE - 0.3), R(hx + o, sg * (hy + o), EAVE - 0.3), R(hx + o, 0, top), R(-hx - o, 0, top)], (-s * sg, c * sg, 1.0))
        for su in (-1, 1): fq("concrete", [R(su * hx, -hy, EAVE), R(su * hx, hy, EAVE), R(su * hx, 0, top)], (c * su, s * su, 0))
        face_u, door_len = False, hx
    # door-opening band on the long face that looks most toward the bay (east); the long-axis faces' normals are +-(c,s) when face_u else +-(-s,c)
    nrm = (c, s) if face_u else (-s, c)
    sd = 1 if nrm[0] >= 0 else -1
    L = door_len - 7.0
    def P(a, z, d):   # a along the long axis, d out from the wall
        return R(sd * (hx + d), a, z) if face_u else R(a, sd * (hy + d), z)
    dz = EAVE - 2.5
    fq("darkglass", [P(-L, 0.0, 0.25), P(L, 0.0, 0.25), P(L, dz, 0.25), P(-L, dz, 0.25)], (nrm[0] * sd, nrm[1] * sd, 0))
    # pilasters (door piers) every ~ L/3
    n = 4
    for k in range(n + 1):
        a = -L + 2 * L * k / n
        h.beam("concrete", P(a, 0.0, 0.5), P(a, dz + 1.0, 0.5), 0.9)
    # a plant box on the roof ridge
    h.obox("metal", 0.0, 0.0, th, 6.0, 4.0, top, top + 1.8)

for _i, _hd in enumerate(HANGARS):
    _ni_hangar("NAS North Island Hangar %d" % (_i + 1), *_hd)
