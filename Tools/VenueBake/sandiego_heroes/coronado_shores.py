# coronado_shores.py: the Coronado Shores condominium towers on the Silver Strand (ten 59 m, ~18-storey towers, the pale row seen across the bay).
# exec'd into blender_sandiego_heroes.py; defines and calls coronado_shores_tower(...) once per tower (a new hero each, all in the same module).
# Footprints: the OSM extrusions already in Resources/Skylines/sandiego.bytes (height 59 m, render_height). They arrive as tile-clipped pieces, so the
# pieces of each tower are merged and their convex hull is the plan here (local frame heading 90: x east, y north, metres from the hull centre);
# each hero's keep-out box is the hull's bounding box + 3 m, which clears those flat OSM boxes (centroid test) so the towers do not double up.
# Far-field read only (seen from 1-2 km): pale cream precast shaft with punched windows (facade projection), a poured balcony fascia at every
# floor on the two long faces (the horizontal banding), a dark-glazed ground storey/garage plinth, a setback crown tier and a roof plant block.
# Budget ~130 tris per tower.

CORONADO_SHORES = [   # (lat, lon, hull ring east/north metres about the centre)
    (32.676604, -117.174757, [(-54.8, 21.0), (19.0, -36.3), (27.3, -25.7), (41.1, -8.1), (-32.7, 49.1)]),
    (32.677569, -117.175509, [(-43.7, -23.6), (-15.6, -47.2), (43.7, 23.6), (15.6, 47.2)]),
    (32.677964, -117.176281, [(-33.6, 21.8), (-27.1, -29.4), (33.6, -21.8), (27.1, 29.4)]),
    (32.678695, -117.175726, [(-46.9, 14.9), (23.3, -43.3), (46.9, -15.2), (-23.3, 43.6)]),
    (32.677283, -117.174379, [(-28.9, 37.9), (-22.4, -24.9), (-11.3, -30.4), (34.8, -25.9), (27.8, 43.4)]),
    (32.676193, -117.173835, [(-24.6, 27.0), (-24.0, 20.0), (-18.6, -41.8), (36.6, -36.8), (30.6, 31.5)]),
    (32.676858, -117.173100, [(-46.2, 15.3), (23.6, -42.4), (46.2, -15.3), (-23.6, 42.4)]),
    (32.676091, -117.172276, [(-43.5, -30.9), (-15.9, -53.5), (40.3, 15.3), (12.2, 37.9), (6.9, 31.3)]),
    (32.674762, -117.172337, [(-52.8, 11.9), (23.5, -48.8), (53.1, -12.2), (-23.7, 49.1)]),
    (32.675534, -117.171456, [(-35.8, 36.6), (-28.8, -31.2), (20.4, -27.2), (24.4, -19.2), (19.9, 41.1)]),
]

def coronado_shores_tower(name, lat, lon, ring, H=59.0):
    ring = ccw(ring)
    kx = max(abs(p[0]) for p in ring) + 3.0; ky = max(abs(p[1]) for p in ring) + 3.0
    h = Hero(name, lat, lon, 90.0, kx, ky)
    plinth, crown0 = 4.5, H - 3.4
    h.prism("darkglass", ring, SK, plinth, top=False)                      # garage / lobby storey
    h.prism("precast", ring, plinth, crown0, top=False)                    # the shaft: punched windows in cream precast
    c = centroid(ring); top = scale(ring, 0.8, c)
    h.prism("precast", top, crown0, H, top_g="roof", bottom=False)          # setback crown tier
    h.obox("concrete", c[0], c[1], 0.0, 4.5, 3.5, H, H + 3.2)              # lift / stair head
    h.obox("metal", c[0] + 8.0, c[1] - 4.0, 0.0, 2.5, 1.8, H, H + 1.8)      # roof plant
    # balcony fascia: every floor on the longest faces (edges within 80 % of the longest), proud of the wall by 1.1 m
    edges = [(ring[i], ring[(i + 1) % len(ring)]) for i in range(len(ring))]
    lens = [math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in edges]; Lmax = max(lens)
    floors = 17; pitch = (crown0 - plinth) / floors
    for (a, b), L in zip(edges, lens):
        if L < 0.8 * Lmax: continue
        tx, ty = (b[0] - a[0]) / L, (b[1] - a[1]) / L; nx, ny = ty, -tx   # outward for a CCW ring
        p0 = (a[0] + tx * 2.5 + nx * 1.1, a[1] + ty * 2.5 + ny * 1.1); p1 = (b[0] - tx * 2.5 + nx * 1.1, b[1] - ty * 2.5 + ny * 1.1)
        for k in range(1, floors):
            z1 = plinth + pitch * k; z0 = z1 - 0.55
            h.quad("concrete", (p0[0], p0[1], z0), (p1[0], p1[1], z0), (p1[0], p1[1], z1), (p0[0], p0[1], z1))

for _i, (_la, _lo, _ring) in enumerate(CORONADO_SHORES):
    coronado_shores_tower("Coronado Shores Tower %d" % (_i + 1), _la, _lo, _ring)
