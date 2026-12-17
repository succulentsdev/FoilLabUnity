# north_island_shore.py: NAS North Island waterline for the playable (north/east) bay water, plus the Commissary / Navy Exchange block.
# exec'd into blender_sandiego_heroes.py (Hero, helpers, SK). Far-field read only, water-facing side only.
# 1) East wharf: the carrier quay along the NE shore (lon about -117.1906..-117.1881, lat 32.7067..32.7119). OSM has no pier/quay ways and the
#    industrial boxes stop ~20 m short of the water, so the shore is bare. Shore polyline was read off the DEM water mask (tile_northisland_map.png,
#    +-15 m): a concrete apron 22 m wide, a darker fender/curb line at the water edge, two portal gantry cranes and a few pier light masts.
# 2) Commissary + Navy Exchange (OSM ways "North Island Commissary" 9 m, "North Island Navy Exchange" 9 m): the audit's out-of-zone block; built as a
#    hero (keep-out = bounding box) with stucco walls, grey roof, a dark entrance/storefront band on the north (water) faces and rooftop plant.
# South/west (Pacific-facing) shore of the island is not seen from the sailing routes and is skipped. The 12 inland hangars in north_island.py are
# 1.5-3 km from the north shore and mostly occluded by the OSM industrial strip; hangars 6-10 (lat 32.693-32.701) are the best candidates to drop.
_NI_R = 6371000.0 * math.pi / 180.0

def _ni_xy(lat0, lon0, lat, lon):
    return ((lon - lon0) * _NI_R * math.cos(math.radians(lat0)), (lat - lat0) * _NI_R)

def _ni_wharf():
    lat0, lon0 = 32.70844, -117.1898
    shore = [(32.71187, -117.1881), (32.71080, -117.1888), (32.70844, -117.1898), (32.70666, -117.1906)]
    P = [_ni_xy(lat0, lon0, a, b) for a, b in shore]
    h = Hero("NAS North Island East Wharf", lat0, lon0, 90.0, 1.0, 1.0)
    W, DECK = 22.0, 2.6
    segs = []
    for i in range(len(P) - 1):
        a, b = P[i], P[i + 1]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        tx, ty = (b[0] - a[0]) / L, (b[1] - a[1]) / L; nx, ny = -ty, tx   # (tx,ty) runs south; (nx,ny) = inland normal (west)
        if nx > 0: nx, ny = -nx, -ny
        segs.append((a, b, tx, ty, nx, ny, L))
        q = lambda p, d, z: (p[0] + nx * d, p[1] + ny * d, z)
        # apron deck (top), seaward wall (the face seen from the water), fender line
        h.quad("concrete", q(a, 0, DECK), q(b, 0, DECK), q(b, W, DECK), q(a, W, DECK))
        h.quad("concrete", q(b, 0, SK), q(a, 0, SK), q(a, 0, DECK), q(b, 0, DECK))
        h.quad("steel", q(b, -0.3, 0.2), q(a, -0.3, 0.2), q(a, -0.3, 1.4), q(b, -0.3, 1.4))     # fender rail just above the waterline
        h.quad("deck", q(a, 0.5, DECK + 0.02), q(b, 0.5, DECK + 0.02), q(b, 2.0, DECK + 0.02), q(a, 2.0, DECK + 0.02))   # dark rail/curb strip
    # portal gantry cranes (ship-service/mooring) at two spots along the quay
    for si, f in ((0, 0.5), (2, 0.5)):
        a, b, tx, ty, nx, ny, L = segs[si]
        cx, cy = a[0] + tx * L * f + nx * 6.0, a[1] + ty * L * f + ny * 6.0
        G, HT, LEN = 5.5, 19.0, 11.0     # half gauge (across), height, half length along the quay
        pt = lambda s, d, z: (cx + tx * s + nx * d, cy + ty * s + ny * d, z)
        for s in (-LEN, LEN):
            for d in (-G, G): h.beam("steel", pt(s, d, DECK), pt(s, d, HT), 0.45)
        for s in (-LEN, LEN): h.beam("steel", pt(s, -G, HT), pt(s, G, HT), 0.55)
        for d in (-G, G): h.beam("steel", pt(-LEN, d, HT), pt(LEN, d, HT), 0.5)
        h.beam("metal", pt(0, -G - 14.0, HT + 3.0), pt(0, G, HT + 3.0), 0.7)          # boom reaching over the water
        h.beam("metal", pt(0, 0, HT), pt(0, 0, HT + 5.0), 0.8)                        # machinery house
    # pier flood-light masts
    for si, fr in ((0, 0.15), (1, 0.7), (2, 0.9)):
        a, b, tx, ty, nx, ny, L = segs[si]
        h.beam("steel", (a[0] + tx * L * fr + nx * 2.5, a[1] + ty * L * fr + ny * 2.5, DECK), (a[0] + tx * L * fr + nx * 2.5, a[1] + ty * L * fr + ny * 2.5, 16.0), 0.25)

def _ni_commissary():
    lat0, lon0 = 32.70235, -117.1842
    h = Hero("North Island Commissary and Exchange", lat0, lon0, 90.0, 80.0, 60.0)
    XY = lambda pts: [_ni_xy(lat0, lon0, a, b) for a, b in pts]
    nex = XY([(32.7027874, -117.1843359), (32.7023868, -117.1833315), (32.7018484, -117.1836348), (32.7016871, -117.1837257), (32.7016504, -117.1838564),
              (32.7016976, -117.1839685), (32.7017866, -117.1840059), (32.7018141, -117.1840757), (32.7020761, -117.1847404)])
    com = XY([(32.7020761, -117.1847404), (32.7022406, -117.1851488), (32.7023753, -117.1850722), (32.7024623, -117.1852884), (32.7029132, -117.185032),
              (32.7027291, -117.1845747), (32.7027874, -117.1843359)])
    allp = nex + com
    h.kx = max(abs(p[0]) for p in allp) + 3.0; h.ky = max(abs(p[1]) for p in allp) + 3.0
    for ring, H in ((nex, 9.5), (com, 9.0)):
        ring = ccw(ring)
        h.prism("stucco", ring, SK, H, top=False)
        h.prism("roof", ring, H, H + 0.8, top=True)      # parapet band + flat roof
        n = len(ring)
        for i in range(n):
            a, b = ring[i], ring[(i + 1) % n]; L = math.hypot(b[0] - a[0], b[1] - a[1])
            if L < 20.0: continue
            tx, ty = (b[0] - a[0]) / L, (b[1] - a[1]) / L
            if -tx <= 0.25: continue                    # outward normal of a CCW ring is (ty,-tx); keep north-ish (water-facing) faces only
            o = 0.15; ax_, ay_, bx_, by_ = a[0] + ty * o, a[1] - tx * o, b[0] + ty * o, b[1] - tx * o
            h.quad("darkglass", (ax_ + tx * 2, ay_ + ty * 2, 1.0), (bx_ - tx * 2, by_ - ty * 2, 1.0), (bx_ - tx * 2, by_ - ty * 2, 4.8), (ax_ + tx * 2, ay_ + ty * 2, 4.8))
        c = centroid(ring)
        for dx, dy in ((-14, -8), (10, -12), (6, 12), (-10, 14)):
            h.obox("metal", c[0] + dx, c[1] + dy, 0.0, 3.0, 2.2, H + 0.8, H + 2.4)

_ni_wharf()
_ni_commissary()
