# blender_sandiego_heroes.py: the San Diego Bay front-row hero landmarks, built procedurally in Blender (deterministic, no randomness).
# Run: blender -b --factory-startup -P blender_sandiego_heroes.py -- <out.bytes> [out.fbx] [preview.png]
#   out.bytes -> Assets/StreamingAssets/baked/landmarks/sandiego-heroes.bytes (streamed by FoilLabBakedStream, read by VenueHeroes.cs)
#   out.fbx   -> Assets/FoilLab/Art/Venues/SanDiego/SanDiegoHeroes.fbx (the art reference: one object per hero, shared material slots)
# Anchors and heights are the OSM footprints already in Resources/Skylines/sandiego.bytes (oriented bounding box centre, long axis, height):
#   USS Midway (CV-41) at Navy Pier 296 m, Broadway Pier + Port Pavilion 141 x 24 m, Manchester Grand Hyatt 152 m + 136 m, Marriott Marquis
#   twin crescents 110 m, One America Plaza 152 m, Emerald Plaza 136 m (eight hexagons), Convention Center 619 x 219 m with the Sails
#   Pavilion, Harbor Club twins 130 m, Symphony Towers 152 m.
# Local frame per hero: x along `heading` (compass bearing), y to its left (heading - 90), z up; real metres. z = 0 is the ground (towers,
# placed on the DEM, walls skirt to z = -4) or the water line (on_water: the carrier and the pier).
# Output "FLHS" v1 (little-endian): u8 heroes; per hero: u16 name len + UTF-8 name, f64 lat, f64 lon, f32 heading, f32 keep half x, f32 keep
# half y (the keep-out box the OSM skyline and detail bakes are cleared from), u8 on_water, u8 groups; per group: u16 name len + name, u32 nv,
# nv x (3 f32 pos, 3 f32 normal), u32 ni, ni x u32 (CCW seen from outside, z up).
# Groups (the shared material slots): glass (curtain wall: facade projection), precast (punched windows in sandstone: facade projection),
# stone, metal, concrete, steel (naval grey), deck (flight-deck asphalt), paint (deck markings), fabric (Sails Pavilion), darkglass, roof.
import bpy, struct, sys, math

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "sandiego-heroes.bytes"
FBX = argv[1] if len(argv) > 1 else None
PNG = argv[2] if len(argv) > 2 else None
GROUPS = ("glass", "precast", "stone", "metal", "concrete", "steel", "deck", "paint", "fabric", "darkglass", "roof")
L0, O0, R = 32.709, -117.182, 6371000.0   # venue frame origin (VenueCatalog / venues.json), for the FBX layout only

heroes = []

class Hero:
    def __init__(self, name, lat, lon, heading, keep_x, keep_y, on_water=False):
        self.name, self.lat, self.lon, self.heading, self.kx, self.ky, self.water = name, lat, lon, heading, keep_x, keep_y, on_water
        self.g = {k: ([], []) for k in GROUPS}
        heroes.append(self)

    # ---- primitives ------------------------------------------------------------------------------------------------------------------
    def poly(self, g, pts, n=None):
        """Flat polygon (convex, or a star-shaped fan from vertex 0), its own normal from the winding."""
        V, I = self.g[g]
        if n is None:
            n = (0.0, 0.0, 0.0)
            for i in range(len(pts)):   # Newell
                a, b = pts[i], pts[(i + 1) % len(pts)]
                n = (n[0] + (a[1] - b[1]) * (a[2] + b[2]), n[1] + (a[2] - b[2]) * (a[0] + b[0]), n[2] + (a[0] - b[0]) * (a[1] + b[1]))
            l = math.sqrt(n[0] ** 2 + n[1] ** 2 + n[2] ** 2)
            if l < 1e-9: return
            n = (n[0] / l, n[1] / l, n[2] / l)
        base = len(V)
        for q in pts: V.append((q[0], q[1], q[2], n[0], n[1], n[2]))
        for i in range(1, len(pts) - 1): I += [base, base + i, base + i + 1]

    def quad(self, g, a, b, c, d): self.poly(g, [a, b, c, d])

    def prism(self, g, ring, z0, z1, top=True, top_g=None, bottom=False):
        """Extruded ring (x, y), CCW from above: outward walls, convex cap (or ear-clipped when concave)."""
        ring = ccw(ring)
        for i in range(len(ring)):
            a, b = ring[i], ring[(i + 1) % len(ring)]
            self.quad(g, (a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1))
        if top: self.cap(top_g or g, ring, z1, True)
        if bottom: self.cap(g, ring, z0, False)

    def cap(self, g, ring, z, up):
        V, I = self.g[g]
        base = len(V); nz = 1.0 if up else -1.0
        for p in ring: V.append((p[0], p[1], z, 0.0, 0.0, nz))
        for a, b, c in earclip(ring): I += [base + a, base + b, base + c] if up else [base + a, base + c, base + b]

    def box(self, g, x0, x1, y0, y1, z0, z1, top=True):
        self.prism(g, [(x0, y0), (x1, y0), (x1, y1), (x0, y1)], z0, z1, top)

    def obox(self, g, cx, cy, ang, hx, hy, z0, z1, top=True):
        """Box rotated by ang (radians, CCW from local x) about its centre."""
        c, s = math.cos(ang), math.sin(ang)
        pts = [(cx + c * x - s * y, cy + s * x + c * y) for x, y in ((-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy))]
        self.prism(g, pts, z0, z1, top)

    def pyramid(self, g, ring, z0, apex_z, apex=None):
        ring = ccw(ring); ax, ay = apex if apex else centroid(ring)
        for i in range(len(ring)):
            a, b = ring[i], ring[(i + 1) % len(ring)]
            self.poly(g, [(a[0], a[1], z0), (b[0], b[1], z0), (ax, ay, apex_z)])

    def beam(self, g, a, b, r):
        """Square beam of half side r from a to b (3D)."""
        d = [b[i] - a[i] for i in range(3)]; L = math.sqrt(sum(x * x for x in d))
        if L < 1e-6: return
        ex = [x / L for x in d]; up = (1.0, 0.0, 0.0) if abs(ex[2]) > 0.95 else (0.0, 0.0, 1.0)
        ez = norm(cross(ex, up)); ey = cross(ez, ex)
        cor = lambda p, sy, sz: tuple(p[i] + ey[i] * sy * r + ez[i] * sz * r for i in range(3))
        ring = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
        for k in range(4):
            s0, s1 = ring[k], ring[(k + 1) % 4]
            self.quad(g, cor(a, *s0), cor(a, *s1), cor(b, *s1), cor(b, *s0))
        self.poly(g, [cor(b, *s) for s in ring]); self.poly(g, [cor(a, *s) for s in reversed(ring)])

def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def norm(a): l = math.sqrt(sum(x * x for x in a)); return tuple(x / l for x in a)
def area(r): return 0.5 * sum(r[i][0] * r[(i + 1) % len(r)][1] - r[(i + 1) % len(r)][0] * r[i][1] for i in range(len(r)))
def ccw(r): return list(r) if area(r) > 0 else list(reversed(r))
def centroid(r): return (sum(p[0] for p in r) / len(r), sum(p[1] for p in r) / len(r))
def scale(r, k, c=None):
    cx, cy = c if c else centroid(r); return [(cx + (x - cx) * k, cy + (y - cy) * k) for x, y in r]
def rect(hx, hy, cx=0.0, cy=0.0): return [(cx - hx, cy - hy), (cx + hx, cy - hy), (cx + hx, cy + hy), (cx - hx, cy + hy)]
def chamfer(hx, hy, c): return [(-hx + c, -hy), (hx - c, -hy), (hx, -hy + c), (hx, hy - c), (hx - c, hy), (-hx + c, hy), (-hx, hy - c), (-hx, -hy + c)]
def ngon(cx, cy, r, n, rot=0.0): return [(cx + r * math.cos(rot + 2 * math.pi * k / n), cy + r * math.sin(rot + 2 * math.pi * k / n)) for k in range(n)]

def earclip(p):
    idx = list(range(len(p))); tri = []
    cr = lambda a, b, c: (b[0] - a[0]) * (c[1] - b[1]) - (b[1] - a[1]) * (c[0] - b[0])
    def inside(x, a, b, c): return cr(a, b, x) >= 0 and cr(b, c, x) >= 0 and cr(c, a, x) >= 0
    guard = 0
    while len(idx) > 3 and guard < len(p) * len(p):
        guard += 1; done = False
        for i in range(len(idx)):
            ia, ib, ic = idx[i - 1], idx[i], idx[(i + 1) % len(idx)]
            if cr(p[ia], p[ib], p[ic]) <= 0: continue
            if any(inside(p[j], p[ia], p[ib], p[ic]) for j in idx if j not in (ia, ib, ic)): continue
            tri.append((ia, ib, ic)); idx.pop(i); done = True; break
        if not done: break
    for i in range(1, len(idx) - 1): tri.append((idx[0], idx[i], idx[i + 1]))
    return tri

SK = -4.0   # wall skirt below the local ground

# ---- 1. USS Midway (CV-41) at Navy Pier --------------------------------------------------------------------------------------------------
def midway():
    h = Hero("USS Midway", 32.7137, -117.1751, 268.0, 165.0, 95.0, on_water=True)
    # hull: stations (x, half beam at the boot top, half beam at the gallery deck), symmetric and flared; the enclosed hurricane bow runs
    # the plating up to the flight deck, the point at x = 152
    st = [(-149, 15.0, 18.5), (-120, 17.0, 19.5), (-60, 18.0, 19.5), (0, 18.0, 19.5), (60, 17.5, 19.3), (100, 14.0, 18.0), (125, 9.0, 15.0), (142, 3.5, 10.0), (152, 0.0, 4.0)]
    zb, zt = -1.0, 16.8
    for (xa, wa0, wa1), (xb, wb0, wb1) in zip(st, st[1:]):
        h.quad("steel", (xa, -wa0, zb), (xb, -wb0, zb), (xb, -wb1, zt), (xa, -wa1, zt))     # starboard (-y)
        h.quad("steel", (xb, wb0, zb), (xa, wa0, zb), (xa, wa1, zt), (xb, wb1, zt))         # port
    h.poly("steel", [(-149, 15.0, zb), (-149, -15.0, zb), (-149, -18.5, zt), (-149, 18.5, zt)])   # transom
    h.poly("steel", [(152, 4.0, zt), (152, -4.0, zt), (152, 0, zb)])
    # the dark hangar-bay openings on the starboard side
    for x0 in (-95, -30, 35):
        h.quad("darkglass", (x0, -19.6, 12.0), (x0 + 30, -19.6, 12.0), (x0 + 30, -19.6, 15.6), (x0, -19.6, 15.6))
    # the angled flight deck (78 m at the angle), 1 m thick, dark weathered asphalt, with sponson knees under the overhang
    deck = [(-150, -19), (118, -19), (146, -10), (153, 0), (146, 9), (118, 17), (62, 23), (32, 38.5), (-8, 41), (-62, 39.5), (-118, 29), (-150, 17)]
    h.prism("steel", deck, 16.8, 17.8, top=True, top_g="deck")
    for x in (-110, -80, -50, -20, 10, 40):
        yo = 29 if x < -90 else 37 if x < 30 else 33
        h.beam("steel", (x, 19.0, 12.0), (x, yo - 2, 16.8), 0.9)
    # deck markings: axial centre line, the angled landing area's edges and centre line (8.5 degrees to port), elevator outlines
    def stripe(ax, ay, bx, by, w):
        dx, dy = bx - ax, by - ay; L = math.hypot(dx, dy); nx, ny = -dy / L * w, dx / L * w; z = 17.82
        h.poly("paint", [(ax - nx, ay - ny, z), (bx - nx, by - ny, z), (bx + nx, by + ny, z), (ax + nx, ay + ny, z)], (0, 0, 1))
    stripe(-140, 0, 140, 0, 0.35)
    a = math.radians(8.5)
    for off in (-11, 0, 11):
        ox, oy = -140, 8 + off
        stripe(ox, oy, ox + 190 * math.cos(a), oy + 190 * math.sin(a), 0.3 if off else 0.5)
    for x0 in (-70, 25):
        for (ax, ay, bx, by) in ((x0, -18, x0 + 16, -18), (x0 + 16, -18, x0 + 16, -4), (x0 + 16, -4, x0, -4), (x0, -4, x0, -18)):
            stripe(ax, ay, bx, by, 0.2)
    # starboard island: base, bridge, pilothouse (dark glazing band), stack, tripod mast with the SPS-49 / SPS-48 arrays
    h.box("steel", -8, 44, -27, -18.5, 17.8, 26.0)
    h.box("steel", 0, 36, -26, -19.5, 26.0, 33.0)
    h.box("steel", 6, 30, -25.5, -20, 33.0, 37.5)
    h.quad("darkglass", (6, -25.55, 34.2), (30, -25.55, 34.2), (30, -25.55, 36.4), (6, -25.55, 36.4))
    h.quad("darkglass", (30.05, -25.5, 34.2), (30.05, -20, 34.2), (30.05, -20, 36.4), (30.05, -25.5, 36.4))
    h.prism("steel", rect(6.5, 4.0, -2.0, -22.5), 26.0, 39.0, top=True, top_g="metal")    # stack
    h.box("metal", -6.0, 2.0, -24.5, -20.5, 38.9, 39.3)
    top = (18.0, -22.5, 58.0)
    for fx, fy in ((12, -25), (24, -25), (18, -20)):
        h.beam("steel", (fx, fy, 37.5), top, 0.35)
    h.beam("steel", (18, -22.5, 50.0), (18, -22.5, 64.0), 0.25)
    h.beam("metal", (18, -29.5, 55.0), (18, -15.5, 55.0), 0.2)                              # yardarm
    h.obox("metal", 18, -22.5, 0.0, 0.6, 4.2, 58.5, 61.5)                                    # SPS-49 air search
    h.obox("metal", 18, -22.5, math.pi / 2, 0.5, 2.0, 62.0, 64.0)                             # SPS-48 height finder
    # parked aircraft (fuselage, delta wing, fin), aft and forward of the island
    for i, (x, y, yaw) in enumerate(((-130, -8, 0.0), (-112, -8, 0.0), (-94, -8, 0.0), (-130, 8, 0.4), (-108, 12, 0.4), (60, -10, 3.14), (78, -10, 3.14), (96, -10, 3.14), (112, -6, 2.8), (128, 2, 2.8))):
        c, s = math.cos(yaw), math.sin(yaw); P = lambda lx, ly, z: (x + c * lx - s * ly, y + s * lx + c * ly, z)
        h.beam("paint" if i % 4 == 0 else "steel", P(-8, 0, 19.2), P(8, 0, 19.2), 0.9)
        for side in (-1, 1): h.poly("steel", [P(-4, 0, 19.0), P(2, 0, 19.0), P(-3, side * 6, 19.0)] if side > 0 else [P(2, 0, 19.0), P(-4, 0, 19.0), P(-3, side * 6, 19.0)], (0, 0, 1))
        h.beam("steel", P(-6.5, 0, 19.8), P(-7.5, 0, 22.5), 0.15)
    # Navy Pier along the starboard (north) side: concrete apron on pilings, dark fender line
    h.box("concrete", -165, 150, -88, -24, -1.5, 2.6)
    h.box("metal", -160, 145, -24.6, -24.0, -0.8, 2.4)
    for x in range(-160, 150, 12):
        for y in (-80, -56, -32): h.box("metal", x - 0.4, x + 0.4, y - 0.4, y + 0.4, -3.0, -1.5, top=False)

# ---- 2. Broadway Pier and the Port Pavilion ------------------------------------------------------------------------------------------------
def broadway():
    h = Hero("Broadway Pier", 32.715702, -117.175546, 270.0, 180.0, 30.0, on_water=True)   # x points west, out into the bay
    h.box("concrete", -175, 130, -22, 22, -1.5, 3.0)                                          # apron
    for x in range(-170, 130, 10):
        for y in (-18, 0, 18): h.box("metal", x - 0.35, x + 0.35, y - 0.35, y + 0.35, -3.0, -1.5, top=False)
    for x in range(-165, 125, 14):
        for y in (-21.4, 21.4): h.box("metal", x - 0.3, x + 0.3, y - 0.3, y + 0.3, 3.0, 3.7)  # bollards
    # pavilion: dark glass bays between slim steel ribs, a ribbed barrel roof with a deep overhang along both long sides
    h.box("darkglass", -70, 70, -12, 12, 3.0, 13.5, top=False)
    for x in range(-70, 71, 7):
        for y in (-12.15, 12.15): h.box("metal", x - 0.22, x + 0.22, y - 0.18, y + 0.18, 3.0, 13.6, top=False)
    n, y0 = 16, 17.0
    prof = [(-y0 + 2 * y0 * k / n, 13.6 + 4.6 * math.cos(math.pi * (k / n - 0.5))) for k in range(n + 1)]
    for (ya, za), (yb, zb) in zip(prof, prof[1:]):
        h.quad("roof", (-76, ya, za), (76, ya, za), (76, yb, zb), (-76, yb, zb))
        h.quad("roof", (-76, yb, zb - 0.5), (76, yb, zb - 0.5), (76, ya, za - 0.5), (-76, ya, za - 0.5))   # soffit
    for x in range(-72, 73, 12):
        for (ya, za), (yb, zb) in zip(prof, prof[1:]): h.beam("metal", (x, ya, za + 0.2), (x, yb, zb + 0.2), 0.25)
    for sx in (-76, 76):   # gable ends of the vault
        ring = [(sx, y, z) for y, z in prof] + [(sx, y0, 13.1), (sx, -y0, 13.1)]
        h.poly("roof", list(reversed(ring)) if sx > 0 else ring)

# ---- 3. Manchester Grand Hyatt: twin stepped sandstone slabs with dark glass spines ------------------------------------------------------------
def hyatt_tower(name, lat, lon, axis, L, W, H):
    """Setback tiers (stone cornice and roof terrace at each step), notched corners, proud stone pilasters that cast shadow lines on the
    punched-window precast, spandrel bands, a two-storey plinth, the stepped gable crown, a mechanical penthouse and an antenna."""
    h = Hero(name, lat, lon, axis, L / 2 + 8, W / 2 + 8)
    hx, hy = L / 2, W / 2
    body = H * 0.80
    # tiers: (z0, z1, half length, half width). The long ends step in more than the sides, so the slab reads as terraced from the water.
    tiers = [(SK, H * 0.40, hx, hy), (H * 0.40, H * 0.62, hx - 3.0, hy - 1.2), (H * 0.62, body, hx - 6.0, hy - 2.4)]
    # plinth and dark-glass lobby: a stone base course ringing the tower two storeys high
    h.prism("stone", chamfer(hx + 2.2, hy + 2.2, 4.2), SK, 9.0, top_g="roof")
    h.prism("darkglass", chamfer(hx + 1.0, hy + 1.0, 3.6), 1.2, 7.4, top=False)
    for i, (z0, z1, tx, ty) in enumerate(tiers):
        c = 3.4
        z0 = 9.0 if i == 0 else z0
        h.prism("precast", chamfer(tx, ty, c), z0, z1, top=False)
        h.prism("stone", chamfer(tx + 0.7, ty + 0.7, c + 0.3), z1 - 0.2, z1 + 1.0, top_g="roof")             # cornice and roof terrace at the step
        # spandrel bands every ~7 floors, a touch proud so each reads as a horizontal shadow line
        z = z0 + 24.5
        while z < z1 - 3.0:
            h.prism("stone", chamfer(tx + 0.35, ty + 0.35, c + 0.15), z, z + 0.9, top=False)
            z += 24.5
        # pilasters: stone piers 0.9 m wide standing 0.55 m proud, every ~6 m on the long faces and ~7 m on the ends
        nx = max(2, int((2 * (tx - c - 1.5)) / 6.0)); ny = max(1, int((2 * (ty - c - 1.5)) / 7.0))
        for k in range(nx + 1):
            x = -(tx - c - 1.5) + k * (2 * (tx - c - 1.5)) / nx
            for sy in (-1, 1): h.box("stone", x - 0.45, x + 0.45, sy * ty if sy > 0 else -ty - 0.55, sy * ty + 0.55 if sy > 0 else -ty, z0 + 0.5, z1 - 0.3, top=False)
        for k in range(ny + 1):
            y = -(ty - c - 1.5) + k * (2 * (ty - c - 1.5)) / ny
            for sx in (-1, 1): h.box("stone", tx if sx > 0 else -tx - 0.55, tx + 0.55 if sx > 0 else -tx, y - 0.45, y + 0.45, z0 + 0.5, z1 - 0.3, top=False)
    hx, hy = tiers[-1][2], tiers[-1][3]
    # the dark-glass spine up the middle of each long face (inset into the top two tiers)
    for sy in (-1, 1):
        h.box("glass", -5.5, 5.5, sy * tiers[1][3] - 0.6, sy * tiers[1][3] + 0.6, 9.0, H * 0.62 + 0.5)
        h.box("glass", -5.5, 5.5, sy * hy - 0.6, sy * hy + 0.6, H * 0.62 + 1.0, H * 0.90)
    # stepped gable crown: five steps in from both ends, a stone cornice under each
    z, cx = body + 1.0, hx
    for k in range(5):
        h.box("stone", -cx - 0.5, cx + 0.5, -hy - 0.5, hy + 0.5, z, z + 0.9)
        cx *= 0.80; zn = z + (H * 0.12) / 5
        h.box("precast", -cx, cx, -hy, hy, z + 0.9, zn)
        z = zn
    h.prism("metal", [(-cx, -hy), (cx, -hy), (cx, hy), (-cx, hy)], z, z + 1.0, top=False)
    for sy in (-1, 1): h.poly("metal", [(-cx, sy * hy, z + 1.0), (cx, sy * hy, z + 1.0), (0, sy * hy, H)] if sy < 0 else [(cx, sy * hy, z + 1.0), (-cx, sy * hy, z + 1.0), (0, sy * hy, H)])
    h.quad("metal", (cx, -hy, z + 1.0), (cx, hy, z + 1.0), (0, hy, H), (0, -hy, H))
    h.quad("metal", (-cx, hy, z + 1.0), (-cx, -hy, z + 1.0), (0, -hy, H), (0, hy, H))
    # mechanical penthouse on the ridge and a lightning mast
    h.box("concrete", -cx * 0.45, cx * 0.45, -hy * 0.35, hy * 0.35, H, H + 3.2)
    h.box("metal", -0.25, 0.25, -0.25, 0.25, H + 3.2, H + 16.0)

# ---- 4. Marriott Marquis: twin crescent towers in mirrored glass, stepped down at the ends ---------------------------------------------------
def marriott_tower(name, lat, lon, heading, L, W, H):
    h = Hero(name, lat, lon, heading, L / 2 + 8, W / 2 + 10)
    t, sag = 19.0, W - 19.0            # slab thickness; the arc's sagitta fills the rest of the footprint width
    half = L / 2; Rr = (half * half + sag * sag) / (2 * sag)
    cy = -W / 2 + Rr                   # arc centre on +y (the concave face looks left, at the marina); the outer arc's middle at y = -W/2
    def arc(r, a0, a1, n=14): return [(r * math.sin(a), cy - r * math.cos(a)) for a in [a0 + (a1 - a0) * k / n for k in range(n + 1)]]
    th = math.asin(min(half / Rr, 1.0))
    def tier(frac, z0, z1, g="glass"):
        a = th * frac; outer = arc(Rr, -a, a); inner = arc(Rr - t, a, -a)
        ring = outer + inner
        for i in range(len(ring)):   # walls
            p, q = ring[i], ring[(i + 1) % len(ring)]
            h.quad(g, (p[0], p[1], z0), (q[0], q[1], z0), (q[0], q[1], z1), (p[0], p[1], z1))
        for i in range(len(outer) - 1):   # roof strip
            o0, o1, i0, i1 = outer[i], outer[i + 1], inner[len(inner) - 1 - i], inner[len(inner) - 2 - i]
            h.quad("roof", (o0[0], o0[1], z1), (o1[0], o1[1], z1), (i1[0], i1[1], z1), (i0[0], i0[1], z1))
        return outer, inner
    tier(1.0, SK, 9.0, "darkglass")    # lobby glazing
    tier(1.0, 9.0, H * 0.84)
    tier(0.72, H * 0.84, H * 0.92)
    o, i_ = tier(0.42, H * 0.92, H)
    for p in (o[0], o[-1]): h.beam("metal", (p[0], p[1], H), (p[0], p[1], H + 6.0), 0.4)

# ---- 5. One America Plaza: chamfered granite obelisk with glass corners and a pyramidal crown ---------------------------------------------------
def one_america():
    h = Hero("One America Plaza", 32.716142, -117.168699, 0.0, 33.0, 30.0)
    H = 152.0
    h.prism("stone", chamfer(30, 26, 6), SK, 12.0)                                            # podium
    h.prism("precast", chamfer(21, 21, 6.5), 12.0, H * 0.74)
    for sx in (-1, 1):
        for sy in (-1, 1):   # vertical glass in the chamfered corners
            c = (sx * (21 - 3.25), sy * (21 - 3.25)); a = math.atan2(sy, sx) + math.pi / 2
            h.obox("glass", c[0], c[1], a, 3.4, 0.5, 12.0, H * 0.86, top=False)
    h.prism("stone", chamfer(21.6, 21.6, 6.8), H * 0.74, H * 0.74 + 1.2)
    h.prism("precast", chamfer(18, 18, 6.0), H * 0.74 + 1.2, H * 0.86)
    h.prism("stone", chamfer(18.6, 18.6, 6.2), H * 0.86, H * 0.86 + 1.2)
    h.prism("glass", chamfer(14, 14, 5.0), H * 0.86 + 1.2, H * 0.90)
    h.pyramid("metal", chamfer(14.4, 14.4, 5.1), H * 0.90, H)

# ---- 6. Emerald Plaza: eight hexagonal emerald-glass towers of stepped height ---------------------------------------------------------------
def emerald():
    h = Hero("Emerald Plaza", 32.716233, -117.165043, 0.0, 42.0, 24.0)
    r = 9.2
    cells = [(-25, -6, 76), (-9, -6, 112), (7, -6, 136), (23, -6, 100), (-17, 8, 64), (-1, 8, 124), (15, 8, 118), (29, 6, 88)]
    for x, y, H in cells:
        hexr = ngon(x, y, r, 6, math.pi / 6)
        h.prism("glass", hexr, SK, H - 4.0, top=False)
        h.prism("metal", ngon(x, y, r + 0.4, 6, math.pi / 6), H - 4.0, H - 3.0)                # the crown ring
        h.prism("glass", ngon(x, y, r * 0.8, 6, math.pi / 6), H - 3.0, H, top_g="roof")
    h.box("stone", -36, 38, -17, 19, SK, 9.0, top=True)                                       # the shared base

# ---- 7. Convention Center: the long bayfront hall and the Sails Pavilion's tensile peaks --------------------------------------------------------
def convention():
    h = Hero("San Diego Convention Center", 32.706264, -117.161938, 123.0, 318.0, 118.0)
    L, Wl, Wr = 309.0, 109.0, 100.0   # half length; the city (+y) and bay (-y) half widths
    h.box("concrete", -L, L, -Wr, Wl, SK, 22.0, top=False)
    h.cap("roof", rect(L, (Wl + Wr) / 2, 0, (Wl - Wr) / 2), 22.0, True)
    # the bay face: a long glazed concourse with a stepped terrace roof
    h.box("darkglass", -L + 10, L - 10, -Wr - 12, -Wr, SK, 12.0, top=False)
    h.box("concrete", -L + 8, L - 8, -Wr - 14, -Wr, 12.0, 13.2)
    for x in range(int(-L + 12), int(L - 10), 18): h.box("metal", x - 0.4, x + 0.4, -Wr - 12.2, -Wr - 11.4, SK, 12.0, top=False)
    h.box("concrete", -L, L, Wl - 0.5, Wl + 0.5, 22.0, 24.5, top=True)                        # parapets
    h.box("concrete", -L, L, -Wr - 0.5, -Wr + 0.5, 22.0, 24.5, top=True)
    # Sails Pavilion (the NW end, upper level): two rows of eight tensile peaks on masts, a glazed clerestory under them
    x0, x1, y0, y1 = -L + 18, -L + 210, -62, 62
    h.box("darkglass", x0, x1, y0, y1, 22.0, 26.0, top=False)
    nx, ny = 8, 2; dx, dy = (x1 - x0) / nx, (y1 - y0) / ny
    for i in range(nx):
        for j in range(ny):
            cx, cy = x0 + dx * (i + 0.5), y0 + dy * (j + 0.5)
            ring = [(cx - dx / 2, cy - dy / 2), (cx, cy - dy / 2 - 2.0), (cx + dx / 2, cy - dy / 2), (cx + dx / 2 + 2.0, cy), (cx + dx / 2, cy + dy / 2), (cx, cy + dy / 2 + 2.0), (cx - dx / 2, cy + dy / 2), (cx - dx / 2 - 2.0, cy)]
            # each sail sags between its corners: a two-ring cone (eave ring, mid ring pulled up and in), apex on a mast
            mid = scale(ring, 0.45, (cx, cy))
            ring, mid = ccw(ring), ccw(mid)
            for k in range(len(ring)):
                a, b, c, d = ring[k], ring[(k + 1) % 8], mid[(k + 1) % 8], mid[k]
                za = 26.0 if k % 2 == 0 else 27.2; zb = 26.0 if (k + 1) % 2 == 0 else 27.2
                h.quad("fabric", (a[0], a[1], za), (b[0], b[1], zb), (c[0], c[1], 33.5), (d[0], d[1], 33.5))
                h.poly("fabric", [(d[0], d[1], 33.5), (c[0], c[1], 33.5), (cx, cy, 39.0)])
            h.beam("metal", (cx, cy, 26.0), (cx, cy, 42.0), 0.3)

# ---- 8. Harbor Club twins and Symphony Towers ---------------------------------------------------------------------------------------------
def harbor_club(name, lat, lon, axis, L, W, H):
    h = Hero(name, lat, lon, axis, L / 2 + 7, W / 2 + 7)
    hx, hy = L / 2, W / 2
    h.prism("precast", chamfer(hx, hy, min(hx, hy) * 0.42), SK, H * 0.82)
    for sx in (-1, 1): h.box("glass", sx * hx - 0.5, sx * hx + 0.5, -hy * 0.45, hy * 0.45, 6.0, H * 0.82, top=False)
    h.prism("stone", chamfer(hx + 0.6, hy + 0.6, min(hx, hy) * 0.44), H * 0.82, H * 0.82 + 1.0)
    h.prism("precast", chamfer(hx * 0.82, hy * 0.82, min(hx, hy) * 0.36), H * 0.82 + 1.0, H * 0.91)
    h.prism("stone", chamfer(hx * 0.86, hy * 0.86, min(hx, hy) * 0.37), H * 0.91, H * 0.91 + 1.0)
    h.prism("glass", chamfer(hx * 0.62, hy * 0.62, min(hx, hy) * 0.28), H * 0.91 + 1.0, H * 0.96)
    h.pyramid("metal", chamfer(hx * 0.64, hy * 0.64, min(hx, hy) * 0.29), H * 0.96, H)

def symphony():
    h = Hero("Symphony Towers", 32.718056, -117.157854, 90.0, 41.0, 24.0)
    H, hx, hy = 152.0, 32.0, 15.0
    h.box("glass", -hx, hx, -hy, hy, SK, H * 0.80)
    for sx in (-1, 1):
        for sy in (-1, 1): h.box("stone", sx * hx - 1.8, sx * hx + 1.8, sy * hy - 1.8, sy * hy + 1.8, SK, H * 0.80 + 1.0)
    h.box("stone", -hx - 0.6, hx + 0.6, -hy - 0.6, hy + 0.6, H * 0.80, H * 0.80 + 1.0)
    z, ax, ay = H * 0.80 + 1.0, hx, hy
    for k in range(5):   # the stepped pyramid crown
        ax -= 3.6; ay -= 1.8; zn = z + H * 0.025
        h.box("glass" if k % 2 == 0 else "stone", -ax, ax, -ay, ay, z, zn)
        z = zn
    h.pyramid("metal", rect(ax, ay), z, H)
    h.box("stone", -hx - 6, hx + 6, -hy - 6, hy + 6, SK, 8.0)                                 # podium (the symphony hall's lobby)

midway()
broadway()
hyatt_tower("Manchester Grand Hyatt Harbor Tower", 32.709632, -117.167941, 33.0, 69.0, 29.0, 152.0)
hyatt_tower("Manchester Grand Hyatt Seaport Tower", 32.710440, -117.168768, 32.0, 76.0, 24.0, 136.0)
marriott_tower("Marriott Marquis North Tower", 32.708344, -117.165793, 244.0, 76.0, 33.0, 110.0)
marriott_tower("Marriott Marquis South Tower", 32.707844, -117.165013, 0.0, 94.0, 30.0, 110.0)
one_america()
emerald()
convention()
harbor_club("Harbor Club West", 32.709055, -117.162932, 34.0, 33.0, 21.0, 130.0)
harbor_club("Harbor Club East", 32.708742, -117.162373, 33.0, 29.0, 25.0, 130.0)
symphony()

# ---- write -------------------------------------------------------------------------------------------------------------------------------
stats = {}
with open(OUT, "wb") as f:
    f.write(b"FLHS"); f.write(struct.pack("<IB", 1, len(heroes)))
    for hh in heroes:
        nb = hh.name.encode(); f.write(struct.pack("<H", len(nb)) + nb)
        f.write(struct.pack("<ddfffB", hh.lat, hh.lon, hh.heading, hh.kx, hh.ky, 1 if hh.water else 0))
        used = [(k, v) for k, v in hh.g.items() if v[1]]
        f.write(struct.pack("<B", len(used)))
        tris = 0
        for name, (V, I) in used:
            nb = name.encode(); f.write(struct.pack("<H", len(nb)) + nb)
            f.write(struct.pack("<I", len(V)))
            for v in V: f.write(struct.pack("<6f", *v))
            f.write(struct.pack("<I", len(I))); f.write(struct.pack("<%dI" % len(I), *I))
            tris += len(I) // 3
        stats[hh.name] = tris
print("FLHS", OUT, stats, "total tris", sum(stats.values()))

# ---- FBX (the art reference) and an optional preview render ---------------------------------------------------------------------------------
if FBX or PNG:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cols = {"glass": (0.09, 0.14, 0.19), "precast": (0.56, 0.52, 0.46), "stone": (0.62, 0.58, 0.52), "metal": (0.06, 0.065, 0.07), "concrete": (0.55, 0.54, 0.51),
            "steel": (0.29, 0.31, 0.345), "deck": (0.18, 0.196, 0.22), "paint": (0.72, 0.72, 0.69), "fabric": (0.92, 0.92, 0.90), "darkglass": (0.03, 0.04, 0.05), "roof": (0.36, 0.35, 0.34)}
    mats = {}
    for g in GROUPS:
        m = bpy.data.materials.new("FL_" + g); m.use_nodes = True; b = m.node_tree.nodes["Principled BSDF"]
        b.inputs["Base Color"].default_value = (*cols[g], 1.0)
        b.inputs["Metallic"].default_value = 0.15 if g in ("glass", "darkglass") else 0.0
        b.inputs["Roughness"].default_value = 0.13 if g in ("glass", "darkglass") else 0.8
        mats[g] = m
    mlat = R * math.pi / 180; mlon = mlat * math.cos(math.radians(L0))
    for hh in heroes:
        verts, faces, fm, uvs = [], [], [], []
        for gi, g in enumerate(GROUPS):
            V, I = hh.g[g]
            base = len(verts); verts += [v[:3] for v in V]
            for k in range(0, len(I), 3):
                faces.append((base + I[k], base + I[k + 1], base + I[k + 2])); fm.append(gi)
                for j in range(3):   # upright world-space UVs (3 m tiles): walls u along the wall, v = height; flat faces u = x, v = y
                    v = V[I[k + j]]
                    if abs(v[5]) > 0.7: uvs.append((v[0] / 3.0, v[1] / 3.0))
                    else: uvs.append(((v[0] * -v[4] + v[1] * v[3]) / 3.0, v[2] / 3.0))
        me = bpy.data.meshes.new(hh.name); me.from_pydata(verts, [], faces)
        for g in GROUPS: me.materials.append(mats[g])
        for p, gi in zip(me.polygons, fm): p.material_index = gi
        uvl = me.uv_layers.new(name="UVMap")
        for li, uv in enumerate(uvs): uvl.data[li].uv = uv
        me.validate()
        ob = bpy.data.objects.new(hh.name, me); bpy.context.scene.collection.objects.link(ob)
        ob.location = ((hh.lon - O0) * mlon, (hh.lat - L0) * mlat, 0.0)
        ob.rotation_euler = (0.0, 0.0, math.radians(90.0 - hh.heading))
    if FBX:
        bpy.ops.export_scene.fbx(filepath=FBX, use_selection=False, apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_mesh_modifiers=False, bake_space_transform=True)
        print("FBX", FBX)
    if PNG:
        sc = bpy.context.scene
        cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
        cam.location = (150.0, -650.0, 160.0); cam.rotation_euler = (math.radians(83), 0, math.radians(-52)); cam.data.lens = 32; cam.data.clip_end = 20000
        sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sun.data.energy = 4; sc.collection.objects.link(sun)
        sun.rotation_euler = (math.radians(40), 0, math.radians(-60))
        w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.45, 0.6, 0.8, 1)
        sc.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE" if "BLENDER_EEVEE" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "CYCLES"
        sc.render.resolution_x, sc.render.resolution_y = 1600, 800; sc.render.filepath = PNG
        bpy.ops.render.render(write_still=True)
