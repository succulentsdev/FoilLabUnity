# north_island_shore.py: NAS North Island waterline for the playable (north/east) bay water, plus the Commissary / Navy Exchange block.
# exec'd into blender_sandiego_heroes.py (Hero, helpers, SK). Far-field read only, water-facing side only.
# 1) East wharf: the carrier quay along the NE shore (lon about -117.1906..-117.1881, lat 32.7067..32.7119). OSM has no pier/quay ways and the
#    industrial boxes stop ~20 m short of the water, so the shore is bare. Shore polyline was read off the DEM water mask (tile_northisland_map.png,
#    +-15 m): a concrete apron 22 m wide, a darker fender/curb line at the water edge, two portal gantry cranes and a few pier light masts.
# 2) Commissary + Navy Exchange (OSM ways "North Island Commissary" 9 m, "North Island Navy Exchange" 9 m): the audit's out-of-zone block; built as a
#    hero (keep-out = bounding box) with stucco walls, grey roof, a dark entrance/storefront band on the north (water) faces and rooftop plant.
# Detail pass (uses the shared `_nv_*` helpers in navbase_sd.py, which must load first): the wharf gains a dark roadway lane + joints, curb, crane rails, a
# timber fender rail with rubber blocks and fender piles on the seaward face, bollards, quay light poles, portal cranes rebuilt as full gantries with
# bracing/cab/counterweight; the Commissary/Exchange gets window bays on two floors with pilasters, a plinth, cornice, entrance canopies and varied roof plant.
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
    rng = _nv_rnd.Random(4412)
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
        h.quad("wood", q(b, -0.45, 0.3), q(a, -0.45, 0.3), q(a, -0.45, 1.15), q(b, -0.45, 1.15))   # timber fender rail
        h.quad("paint", q(a, 3.0, DECK + 0.03), q(b, 3.0, DECK + 0.03), q(b, 3.25, DECK + 0.03), q(a, 3.25, DECK + 0.03))   # edge stripe
        for d0, d1 in ((9.2, 14.2),):                                                          # dark roadway lane
            h.quad("deck", q(a, d0, DECK + 0.02), q(b, d0, DECK + 0.02), q(b, d1, DECK + 0.02), q(a, d1, DECK + 0.02))
        for d in (7.0, 16.0):                                                                  # crane rails
            h.quad("steel", q(a, d - .15, DECK + 0.04), q(b, d - .15, DECK + 0.04), q(b, d + .15, DECK + 0.04), q(a, d + .15, DECK + 0.04))
        for k in range(1, int(L // 24.0)):                                                     # expansion joints
            f = k / int(L // 24.0); pa = (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f)
            h.quad("deck", q(pa, 0.5, DECK + 0.025), q(pa, W - 0.5, DECK + 0.025), q((pa[0] + tx * .2, pa[1] + ty * .2), W - 0.5, DECK + 0.025), q((pa[0] + tx * .2, pa[1] + ty * .2), 0.5, DECK + 0.025))
        for k in range(int(L // 9.0)):                                                         # rubber fender blocks on the seaward face
            pf = (a[0] + tx * (k + 0.5) * 9.0, a[1] + ty * (k + 0.5) * 9.0)
            h.quad("metal", q((pf[0] - tx * .5, pf[1] - ty * .5), -0.5, -0.3), q((pf[0] + tx * .5, pf[1] + ty * .5), -0.5, -0.3),
                   q((pf[0] + tx * .5, pf[1] + ty * .5), -0.5, 1.9), q((pf[0] - tx * .5, pf[1] - ty * .5), -0.5, 1.9))
        for k in range(int(L // 24.0)):                                                        # bollards along the quay edge
            pb = (a[0] + tx * (k + 0.5) * 24.0, a[1] + ty * (k + 0.5) * 24.0)
            _nv_bollard(h, pb[0] + nx * 1.6, pb[1] + ny * 1.6, math.atan2(ty, tx), DECK, -0.85)
        for k in range(int(L // 60.0)):                                                        # fender piles
            pp = (a[0] + tx * (k + 0.5) * 60.0 + nx * -0.9, a[1] + ty * (k + 0.5) * 60.0 + ny * -0.9)
            h.obox("wood", pp[0], pp[1], math.atan2(ty, tx), 0.3, 0.3, -1.5, DECK + 0.4)
    # portal gantry cranes (ship-service/mooring) at two spots along the quay
    for si, f in ((0, 0.5), (2, 0.5)):
        a, b, tx, ty, nx, ny, L = segs[si]
        cx, cy = a[0] + tx * L * f + nx * 11.5, a[1] + ty * L * f + ny * 11.5
        _nv_crane(h, 0.0, DECK, 19.0, 4.5, 14.0, 1, cx, cy, math.atan2(ty, tx))
    # pier flood-light masts, alternating with taller lamp heads on the inland edge
    for si in range(3):
        a, b, tx, ty, nx, ny, L = segs[si]
        for k in range(max(1, int(L // 45.0))):
            pf = a[0] + tx * (k + 0.5) * L / max(1, int(L // 45.0)), a[1] + ty * (k + 0.5) * L / max(1, int(L // 45.0))
            _nv_pole(h, pf[0] + nx * 19.5, pf[1] + ny * 19.5, DECK, 15.0, -nx * 1.6, -ny * 1.6)

def _ni_commissary():
    lat0, lon0 = 32.70235, -117.1842
    h = Hero("North Island Commissary and Exchange", lat0, lon0, 90.0, 80.0, 60.0)
    rng = _nv_rnd.Random(5521)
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
            o = 0.15
            Q = lambda u, d, z: (a[0] + tx * u + ty * d, a[1] + ty * u - tx * d, z)    # u along the face, d out from the wall, z up
            ou = (ty, -tx, 0.0)
            def FQ(g, u0, u1, z0, z1, d):
                pts = [Q(u0, d, z0), Q(u1, d, z0), Q(u1, d, z1), Q(u0, d, z1)]
                h.poly(g, pts)                           # ring is CCW so this winding already faces outward
            FQ("precast", 0.0, L, 0.0, 1.0, 0.06)                                           # plinth
            FQ("paint", 0.0, L, H - 0.9, H - 0.2, 0.08)                                     # cornice band under the parapet
            nbay = max(3, int(L // 5.0)); w = L / nbay
            for k in range(nbay):                                                           # storefront + upper-floor window bays
                u0, u1 = k * w + 0.9, (k + 1) * w - 0.9
                FQ("darkglass", u0, u1, 1.0, 4.7, 0.15)
                FQ("darkglass", u0 + 0.2, u1 - 0.2, 5.9, 7.7, 0.12)
                if k % 3 == 0: FQ("steel", u0 - 0.1, u1 + 0.1, 4.7, 5.0, 0.4)               # shading canopy lip over some bays
            for k in range(nbay + 1):                                                       # pilasters (front face only, 2 tris)
                FQ("paint" if k % 2 else "precast", k * w - 0.3, k * w + 0.3, 0.0, H - 0.9, 0.2)
            # entrance canopy + doors near the middle
            um = L * (0.35 + 0.3 * rng.random())
            for pts in ([Q(um - 4, 0.0, 4.6), Q(um + 4, 0.0, 4.6), Q(um + 4, 3.0, 4.9), Q(um - 4, 3.0, 4.9)],):
                h.poly("steel", pts[::-1])
        c = centroid(ring)
        for k in range(10):                              # rooftop plant: AC units, vents, a penthouse, seeded sizes
            dx, dy = rng.uniform(-24, 24), rng.uniform(-16, 16)
            if k == 0:
                h.obox("stucco", c[0], c[1], 0.0, 5.0, 3.5, H + 0.8, H + 3.8); continue
            hx, hy = rng.uniform(1.2, 3.2), rng.uniform(1.0, 2.2)
            h.obox(("metal", "steel", "concrete")[k % 3], c[0] + dx, c[1] + dy, rng.uniform(0, 3.14), hx, hy, H + 0.8, H + 0.8 + rng.uniform(1.2, 2.4))

_ni_wharf()
_ni_commissary()
