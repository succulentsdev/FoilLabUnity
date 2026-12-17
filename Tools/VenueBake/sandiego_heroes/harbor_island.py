# harbor_island.py: the Sheraton San Diego Hotel & Marina tower slab on Harbor Island (12 floors, ~39 m; the tallest block on the island, seen across the
# bay from the sailing area). exec'd into blender_sandiego_heroes.py. Footprint = the OSM extrusion already in Resources/Skylines/sandiego.bytes (the
# merged tile-clipped pieces, 12 vertices, height 39 m, centroid 32.727226,-117.197919), taken as the plan about its centroid (heading 90: x east, y
# north); the keep-out is its bounding box + 3 m so the flat OSM block does not double up. Quality pass: dark-glazed lobby storey behind a pier colonnade, a pale
# concrete shaft whose faces carry per-room recessed panes (seeded glass/warm/drawn-blind tone) between full-height balcony party-wall fins, a continuous
# poured balcony slab with a glass rail at every floor, a projecting cornice, a recessed top floor with its own windows, parapet and roof plant (lift
# overruns, stair towers, louvre blocks, antenna). Every long face is detailed (water on several sides). ~3,000 tris.
# Not built: Hilton Harbor Island / Sheraton Suites (no tall OSM extrusions in the data, 12-storey-or-less) -- only this block is a skyline landmark.
HARBOR_ISLAND = (32.727226, -117.197919, [(24.8, 39.0), (-0.8, -14.2), (-1.3, -22.2), (14.3, -70.4), (-2.3, -76.9), (-18.8, -28.8), (-11.3, -26.3),
                 (-11.3, -11.7), (-18.8, -8.7), (0.3, 35.0), (-0.3, 92.7), (25.3, 92.7)])

def _hi_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

class _HiFace:
    """Wall-aligned frame on an outward-facing edge a->b of a CCW ring: u along the wall, d outward, z up. Winding is CCW from outside."""
    def __init__(self, h, a, b):
        self.h = h; self.a = a; L = math.hypot(b[0] - a[0], b[1] - a[1]); self.L = L
        self.tx, self.ty = (b[0] - a[0]) / L, (b[1] - a[1]) / L; self.nx, self.ny = self.ty, -self.tx
    def P(self, u, d, z): return (self.a[0] + self.tx * u + self.nx * d, self.a[1] + self.ty * u + self.ny * d, z)
    def quad(self, g, u0, u1, z0, z1, d):
        self.h.quad(g, self.P(u0, d, z0), self.P(u1, d, z0), self.P(u1, d, z1), self.P(u0, d, z1))
    def box(self, g, u0, u1, z0, z1, d0, d1, top=False, bottom=False, sides=False):
        P = self.P; h = self.h
        h.quad(g, P(u0, d1, z0), P(u1, d1, z0), P(u1, d1, z1), P(u0, d1, z1))
        if sides:
            h.quad(g, P(u0, d0, z0), P(u0, d1, z0), P(u0, d1, z1), P(u0, d0, z1))
            h.quad(g, P(u1, d1, z0), P(u1, d0, z0), P(u1, d0, z1), P(u1, d1, z1))
        if top: h.quad(g, P(u0, d0, z1), P(u0, d1, z1), P(u1, d1, z1), P(u1, d0, z1))
        if bottom: h.quad(g, P(u0, d0, z0), P(u1, d0, z0), P(u1, d1, z0), P(u0, d1, z0))

def harbor_island_sheraton(lat, lon, ring, H=39.0):
    ring = ccw(ring)
    kx = max(abs(p[0]) for p in ring) + 3.0; ky = max(abs(p[1]) for p in ring) + 3.0
    h = Hero("Sheraton Harbor Island", lat, lon, 90.0, kx, ky)
    plinth, crown0 = 4.5, H - 3.3
    h.prism("darkglass", ring, SK, plinth, top=False)
    h.prism("concrete", ring, plinth, crown0, top=False)
    h.prism("concrete", ring, crown0, H, top_g="roof", bottom=False)
    c = centroid(ring)
    h.obox("concrete", c[0], c[1], 0.0, 4.0, 3.0, H, H + 3.0)                # lift overrun
    h.obox("concrete", c[0] + 1.0, c[1] - 14.0, 0.0, 2.5, 2.5, H, H + 2.4)  # stair tower
    h.obox("metal", c[0] + 4.0, c[1] + 25.0, 0.0, 3.0, 2.0, H, H + 1.8)
    h.obox("roof", c[0] + 3.0, c[1] + 48.0, 0.0, 3.5, 2.2, H, H + 2.0)      # louvre / plant blocks on the north tower
    h.obox("roof", c[0] - 2.0, c[1] - 52.0, 0.0, 3.0, 2.0, H, H + 1.8)
    h.beam("metal", (c[0] + 4.0, c[1] + 25.0, H + 1.8), (c[0] + 4.0, c[1] + 25.0, H + 9.0), 0.08)
    floors = 10; pitch = (crown0 - plinth) / floors
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < 14.0: continue
        f = _HiFace(h, a, b)
        u_lo, u_hi = 1.2, L - 1.2
        n = max(2, int(round((u_hi - u_lo) / 5.2))); step = (u_hi - u_lo) / n
        for k in range(n + 1):                                           # party-wall fins, full height from the ground
            uc = u_lo + k * step
            f.box("concrete", uc - 0.28, uc + 0.28, 0.0, crown0, 0.0, 1.35, sides=True)
        for k in range(n):
            u0 = u_lo + k * step + 0.28; u1 = u_lo + (k + 1) * step - 0.28
            f.quad("darkglass", u0, u1, 0.5, plinth - 0.4, 0.05)            # lobby glazing
            for fl in range(floors):
                z0 = plinth + fl * pitch + 0.5
                r = _hi_hash(a[0] + u0, a[1], z0) % 24
                g = "darkglass" if r < 14 else ("window" if r < 19 else ("glass" if r < 22 else "concrete"))
                f.quad(g, u0 + 0.35, u1 - 0.35, z0, z0 + pitch - 1.15, 0.05)
            f.quad("window" if _hi_hash(a[0] + u0, a[1], 99) % 5 else "darkglass", u0 + 0.3, u1 - 0.3, crown0 + 0.5, H - 0.7, 0.05)   # top-floor pane
        for fl in range(1, floors + 1):                                  # balcony slab + glass rail
            z1 = plinth + fl * pitch
            f.box("stone", u_lo, u_hi, z1 - 0.3, z1, 0.0, 1.35, bottom=True)
            if fl < floors: f.quad("glass", u_lo + 0.3, u_hi - 0.3, z1, z1 + 1.0, 1.3)
        f.box("stone", u_lo - 0.2, u_hi + 0.2, plinth - 0.3, plinth + 0.05, 0.0, 1.9, bottom=True, top=True)   # podium canopy
        f.box("stone", u_lo - 0.2, u_hi + 0.2, crown0 - 0.5, crown0 + 0.15, 0.0, 1.7, bottom=True, sides=True)   # cornice over the typical floors
        f.box("stone", u_lo - 0.2, u_hi + 0.2, H - 0.1, H + 0.9, 0.0, 0.45, top=True)                          # parapet

harbor_island_sheraton(*HARBOR_ISLAND)
