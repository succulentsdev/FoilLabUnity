# county_admin.py: San Diego County Administration Center (1600 Pacific Hwy, 1938 Moderne/Beaux-Arts, five storeys, stone block with a central tower).
# exec'd into blender_sandiego_heroes.py; defines and calls county_admin() (a new hero). Footprint = the OSM building already in Resources/Skylines/
# (cached OpenFreeMap tile, 19 m, 25-vertex U/E-shaped outline, 76 x 168 m) plus the 17 x 17 m, 48 m tower piece; both are cleared by this hero's keep-out
# (centroid test). Local frame heading 90 (x east, y north), origin = the footprint bbox centre (32.72190, -117.17187 estimated from OSM, +-5 m).
# Water-side (west) read only: a rusticated stone base course on a stepped plinth, a string course, four upper storeys of paired recessed windows between
# tall banded stone piers with panelled spandrels (per-pane tone variation, seeded), a bracketed cornice and parapet, a central six-column portico with
# steps and lamp standards under a pilastered attic pavilion, and the stepped tower (corner pilasters, tall window stacks, louvered second stage, colonnaded
# lantern, copper-roofed pyramid, flagpole with flag). Rooftop plant. Real heights are 5 storeys (~22 m wings, ~48 m tower per OSM); the park is left to the
# ground bake. Hidden courtyard/back faces are not detailed. ~3,200 tris.
COUNTY_ADMIN_RING = [(51, -3), (80, -3), (80, 12), (97, 12), (97, -23), (51, -23), (51, -121), (97, -121), (97, -156), (80, -156), (80, -142), (52, -142),
                     (40, -144), (29, -144), (29, -142), (22, -142), (22, -121), (30, -121), (30, -23), (21, -23), (21, -3), (30, -3), (30, 0), (51, 0)]

def _ca_hash(*v):
    x = 2166136261
    for i in v: x = ((x ^ (int(round(i * 7)) & 0xffff)) * 16777619) & 0xffffffff
    return (x >> 8) & 0xffff

class _CaFace:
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
    def pane(self, u0, u1, z0, z1, s, d=0.04):
        """One window pane; seeded tone variation (dark glass, warm glazing, a lit/blind-drawn pane)."""
        r = _ca_hash(self.a[0] + u0, self.a[1], z0, s) % 23
        g = "darkglass" if r < 14 else ("window" if r < 19 else ("glass" if r < 22 else "concrete"))
        self.quad(g, u0, u1, z0, z1, d)

def _ca_bays(h, f, u_lo, u_hi, skip=None, pier=1.3, pitch=6.0):
    """Window bays on one face between u_lo and u_hi: banded stone piers, paired recessed windows, panelled spandrels, ground-floor openings."""
    n = max(1, int(round((u_hi - u_lo) / pitch))); step = (u_hi - u_lo) / n
    for k in range(n + 1):                                            # piers: full height, proud, with a base block and a capital
        uc = u_lo + k * step
        if skip and skip(uc): continue
        w = pier * (0.62 if k in (0, n) else 1.0) / 2
        uL, uR = (uc - w, uc + w) if 0 < k < n else ((uc - w * 2, uc + 0.0) if k == 0 else (uc, uc + w * 2))
        if k == 0: uL, uR = uc, uc + w * 2
        if k == n: uL, uR = uc - w * 2, uc
        f.box("stone", uL, uR, 0.9, 21.0, 0.0, 0.62, sides=True)
        f.box("stone", uL - 0.12, uR + 0.12, 0.9, 1.5, 0.0, 0.74)             # pier base
        f.box("stone", uL - 0.14, uR + 0.14, 20.2, 20.9, 0.0, 0.78, bottom=True)   # capital
    for k in range(n):
        u0 = u_lo + k * step; u1 = u0 + step
        if skip and skip((u0 + u1) / 2): continue
        a0, a1 = u0 + pier / 2 + 0.12, u1 - pier / 2 - 0.12
        if k == 0: a0 = u0 + pier * 0.62 + 0.12
        if k == n - 1: a1 = u1 - pier * 0.62 - 0.12
        mid = (a0 + a1) / 2; mw = 0.28
        # ground floor: tall openings in the rusticated base (stone surround, recessed pane, keystone block)
        for (p0, p1) in ((a0 + 0.35, mid - mw - 0.1), (mid + mw + 0.1, a1 - 0.35)):
            f.pane(p0, p1, 1.7, 4.55, k)
            f.box("stone", p0 - 0.22, p1 + 0.22, 4.55, 5.05, 0.0, 0.34, bottom=True)   # lintel
            f.box("stone", p0 - 0.18, p1 + 0.18, 1.35, 1.7, 0.0, 0.4)                   # sill
        f.box("stone", mid - mw, mid + mw, 1.7, 4.6, 0.0, 0.3)
        # four storeys of paired windows with panelled spandrels
        for fl in range(4):
            z0 = 6.55 + fl * 3.75; z1 = z0 + 2.45
            for (p0, p1) in ((a0, mid - mw), (mid + mw, a1)):
                f.pane(p0, p1, z0, z1, fl * 5 + k)
                f.box("stone", p0 - 0.1, p1 + 0.1, z0 - 0.16, z0, 0.0, 0.3)               # sill
                if fl == 3: f.box("stone", p0 - 0.12, p1 + 0.12, z1, z1 + 0.22, 0.0, 0.3, bottom=True)   # head
            f.box("stone", mid - mw, mid + mw, z0, z1, 0.0, 0.2)                         # mullion
            f.box("concrete", a0, a1, z0 - 1.25, z0 - 0.16, 0.0, 0.2)                       # spandrel panel
    # string course over the base, cornice with brackets, parapet
    f.box("stone", u_lo, u_hi, 5.15, 5.75, 0.0, 0.5, bottom=True)
    f.box("stone", u_lo, u_hi, 0.0, 0.9, 0.0, 0.4, top=True)                              # plinth step
    f.box("stone", u_lo, u_hi, 21.0, 21.6, 0.0, 0.95, bottom=True)
    f.box("stone", u_lo, u_hi, 21.6, 22.4, 0.0, 1.1, bottom=True, top=True)
    for j in range(int((u_hi - u_lo) / 3.0)):
        bu = u_lo + 1.0 + j * 3.0
        f.box("concrete", bu, bu + 0.5, 20.55, 21.0, 0.95, 1.0, sides=False)
    f.box("stone", u_lo, u_hi, 22.4, 23.1, 0.2, 0.7)                                      # parapet
    for j in range(int((u_hi - u_lo) / 3.0) + 1):
        bu = min(u_lo + j * 3.0, u_hi - 0.5)
        f.box("stone", bu, bu + 0.5, 22.4, 23.5, 0.1, 0.8, top=True)

def county_admin():
    cx, cy = 59.0, -72.0                                     # bbox centre of the ring, web east/north metres about (32.7226, -117.1725)
    ring = [(x - cx, y - cy) for x, y in COUNTY_ADMIN_RING]
    lat = 32.7226 + cy / 111195.0; lon = -117.1725 + cx / (111195.0 * math.cos(math.radians(32.7226)))
    h = Hero("County Administration Center", lat, lon, 90.0, 42.0, 88.0)
    base, top, cor = 5.5, 21.0, 22.2
    h.prism("stone", ring, SK, base, top=False)                          # rusticated base course
    h.prism("stone", ring, base, top, top=False)                         # limestone upper floors (flat wall PBR: windows are real geometry below)
    h.prism("stone", scale(ring, 1.0), top, cor, top_g="roof")           # cornice / parapet
    tx, ty = 38.5 - cx, -72.0 - cy
    wx = 30.0 - cx
    r = ccw(ring)
    for i in range(len(r)):
        a, b = r[i], r[(i + 1) % len(r)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < 8.0: continue
        nx, ny = (b[1] - a[1]) / L, -(b[0] - a[0]) / L
        if nx > -0.7: continue
        f = _CaFace(h, a, b)
        if abs(a[0] - wx) < 0.5 and abs(b[0] - wx) < 0.5:               # the long centre block: leave the portico bay open
            uc = a[1] - ty                                              # ring is CCW so a west face runs north->south: u grows toward -y
            _ca_bays(h, f, 2.0, uc - 11.6); _ca_bays(h, f, uc + 11.6, L - 2.0)
            # attic pavilion above the portico: pilastered, three tall windows
            for j in range(-2, 3):
                f.box("stone", uc + j * 4.4 - 0.5, uc + j * 4.4 + 0.5, 13.0, 21.0, 0.0, 0.7)
            for j in (-2, -1, 0, 1):
                u0 = uc + j * 4.4 + 0.95
                f.pane(u0, u0 + 2.5, 14.6, 20.0, j + 9, 0.05)
                f.box("stone", u0 - 0.15, u0 + 2.65, 20.0, 20.45, 0.0, 0.34, bottom=True)
                f.box("stone", u0 - 0.15, u0 + 2.65, 14.25, 14.6, 0.0, 0.4)
                f.box("concrete", u0, u0 + 2.5, 13.0, 14.25, 0.0, 0.18)
            f.box("stone", uc - 11.6, uc + 11.6, 21.0, 21.6, 0.0, 0.95, bottom=True)
            f.box("stone", uc - 11.6, uc + 11.6, 21.6, 22.4, 0.0, 1.1, bottom=True, top=True)
            f.box("stone", uc - 11.6, uc + 11.6, 22.4, 23.1, 0.2, 0.7)
            f.box("stone", uc - 11.6, uc + 11.6, 0.0, 0.9, 0.0, 0.4, top=True)
            f.box("stone", uc - 11.6, uc + 11.6, 5.15, 5.75, 0.0, 0.5, bottom=True)
        else:
            _ca_bays(h, f, 1.4, L - 1.4, pitch=6.0)
    # ---- tower: three stepped stages on the centre of the west block, the lower one flush with the west face (wall x = 30 - cx) -----------
    h.box("stone", tx - 8.5, tx + 8.5, ty - 8.5, ty + 8.5, cor, 36.0)
    h.box("stone", tx - 9.0, tx + 9.0, ty - 9.0, ty + 9.0, 36.0, 37.6)
    h.box("stone", tx - 6.4, tx + 6.4, ty - 6.4, ty + 6.4, 37.6, 44.0)
    h.box("stone", tx - 7.0, tx + 7.0, ty - 7.0, ty + 7.0, 44.0, 45.4)
    f = _CaFace(h, (tx - 8.5, ty + 8.5), (tx - 8.5, ty - 8.5))
    for (u0, u1) in ((0.0, 1.4), (4.1, 5.3), (11.7, 12.9), (15.6, 17.0)):      # corner piers and two pilasters
        f.box("stone", u0, u1, cor, 36.0, 0.0, 0.7)
    for (u0, u1) in ((5.7, 7.7), (9.3, 11.3)):                                 # two tall window stacks with a transom panel
        f.pane(u0, u1, 25.0, 34.2, 77, 0.04)
        f.box("stone", u0 - 0.2, u1 + 0.2, 34.2, 34.7, 0.0, 0.3, bottom=True)
        f.box("stone", u0 - 0.2, u1 + 0.2, 24.6, 25.0, 0.0, 0.34)
        f.box("concrete", u0, u1, 29.4, 30.0, 0.0, 0.16)
    f.box("stone", 0.0, 17.0, 35.0, 36.0, 0.0, 0.5, bottom=True)         # frieze
    f.box("stone", 0.0, 17.0, 36.0, 37.6, 0.0, 0.9 + 0.0, bottom=True)
    for j in range(9):                                                   # corbels under the stage-1 cornice
        f.box("concrete", 0.9 + j * 1.9, 1.5 + j * 1.9, 34.6, 35.0, 0.5, 0.7, sides=False)
    # stage 2: three tall louvred openings and corner pilasters
    g2 = _CaFace(h, (tx - 6.4, ty + 6.4), (tx - 6.4, ty - 6.4))
    for u in (0.0, 12.8):
        g2.box("stone", u if u == 0.0 else u - 1.0, u + 1.0 if u == 0.0 else u, 37.6, 44.0, 0.0, 0.5)
    for u0 in (1.8, 5.2, 8.6):
        g2.pane(u0, u0 + 2.4, 38.7, 42.6, u0, 0.04)
        g2.box("stone", u0 - 0.2, u0 + 2.6, 42.6, 43.0, 0.0, 0.3, bottom=True)
        g2.box("stone", u0 - 0.15, u0 + 2.55, 38.4, 38.7, 0.0, 0.34)
        for s in range(5):
            g2.quad("concrete", u0 + 0.1, u0 + 2.3, 39.0 + s * 0.7, 39.15 + s * 0.7, 0.07)
    g2.box("stone", 0.0, 12.8, 43.4, 44.0, 0.0, 0.7, bottom=True)
    # lantern: drum with eight columns, glazed, entablature, copper pyramid, flagpole and flag
    lx, ly = tx, ty
    h.prism("darkglass", ngon(lx, ly, 3.6, 8, math.pi / 8), 45.4, 48.4, top=False)
    for k in range(8):
        an = math.pi / 8 + k * math.pi / 4
        h.prism("stone", ngon(lx + 4.0 * math.cos(an), ly + 4.0 * math.sin(an), 0.34, 6), 45.4, 48.5, top=False)
    h.prism("stone", ngon(lx, ly, 4.7, 8, math.pi / 8), 48.5, 49.4, top_g="stone", bottom=True)
    h.prism("stone", ngon(lx, ly, 4.15, 8, math.pi / 8), 49.4, 50.1, top_g="roof")
    h.pyramid("roof", ngon(lx, ly, 3.8, 8, math.pi / 8), 50.1, 52.6)
    h.beam("metal", (tx, ty, 52.6), (tx, ty, 58.0), 0.09)
    h.poly("fabric", [(tx, ty, 57.9), (tx - 0.02, ty + 2.4, 57.7), (tx - 0.02, ty + 2.4, 56.5), (tx, ty, 56.9)])
    # ---- entrance portico on the west face under the tower: stepped terrace, six octagonal columns, entablature, lamp standards ----------------
    h.box("stone", wx - 9.0, wx, ty - 12.6, ty + 12.6, 0.0, 0.5)
    h.box("stone", wx - 7.6, wx, ty - 11.8, ty + 11.8, 0.5, 1.0)
    h.box("stone", wx - 6.5, wx, ty - 11.0, ty + 11.0, 1.0, 1.5)
    for s in range(3):                                                   # central steps down toward the park (each a half-metre tread on 0.5 riser)
        h.box("stone", wx - 9.0 - 0.9 * (s + 1), wx - 9.0 - 0.9 * s, ty - 4.2 + 0.4 * s, ty + 4.2 - 0.4 * s, 0.0, 0.5 - 0.15 * (s + 1) + 0.15)
    for k in range(6):
        py = ty - 8.5 + k * 3.4
        px = wx - 5.2
        h.box("stone", px - 0.9, px + 0.9, py - 0.9, py + 0.9, 1.5, 2.0)                                  # plinth
        h.prism("stone", ngon(px, py, 0.62, 8, math.pi / 8), 2.0, 11.2, top=False)
        h.prism("stone", ngon(px, py, 0.74, 8, math.pi / 8), 10.9, 11.5, top=False)
        h.box("stone", px - 0.95, px + 0.95, py - 0.95, py + 0.95, 11.2, 11.8)                           # abacus
    h.box("stone", wx - 6.2, wx, ty - 10.8, ty + 10.8, 11.8, 12.6)                                       # architrave
    h.box("stone", wx - 6.4, wx, ty - 11.0, ty + 11.0, 12.6, 13.4, top=True)                              # frieze + cornice
    h.box("stone", wx - 6.6, wx - 6.2, ty - 11.0, ty + 11.0, 13.4, 14.4)                                  # balustrade rail
    # recessed entry wall: three tall doors with bronze grilles
    pf = _CaFace(h, (wx, ty + 10.0), (wx, ty - 10.0))
    for j in range(3):
        u = 2.6 + j * 5.2
        pf.pane(u, u + 3.4, 1.6, 9.2, j + 31, 0.08)
        pf.box("metal", u - 0.1, u + 3.5, 9.2, 9.5, 0.0, 0.12)
        pf.box("stone", u - 0.3, u + 3.7, 9.5, 10.2, 0.0, 0.3, bottom=True)
    for sgn in (-1, 1):                                                  # lamp standards flanking the steps
        lyy = ty + sgn * 6.2; lxx = wx - 9.6
        h.beam("metal", (lxx, lyy, 0.0), (lxx, lyy, 4.2), 0.1)
        h.box("window", lxx - 0.3, lxx + 0.3, lyy - 0.3, lyy + 0.3, 4.2, 5.0)
        h.box("stone", lxx - 0.4, lxx + 0.4, lyy - 0.4, lyy + 0.4, 0.0, 0.6)
    # roof plant: penthouses with louvres, stair bulkheads, vents
    h.box("roof", -25.0, -14.0, -62.0, -50.0, cor, cor + 3.0)
    h.box("roof", -22.0, -12.0, 52.0, 62.0, cor, cor + 3.0)
    h.box("stone", -26.0, -24.0, -66.0, -64.0, cor, cor + 4.0)
    h.box("stone", 0.0, 3.0, -8.0, -5.0, cor, cor + 2.6)
    h.box("metal", -24.0, -18.0, 54.0, 56.0, cor + 3.0, cor + 3.8)
    for k in range(5): h.box("metal", -33.0 + k * 1.2, -32.4 + k * 1.2, 20.0, 21.0, cor, cor + 1.4)

county_admin()
