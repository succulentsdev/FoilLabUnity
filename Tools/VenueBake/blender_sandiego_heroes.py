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
# Output "FLHS" v2 (little-endian; v1 had a u8 count): u16 heroes; per hero: u16 name len + UTF-8 name, f64 lat, f64 lon, f32 heading, f32 keep half x, f32 keep
# half y (the keep-out box the OSM skyline and detail bakes are cleared from), u8 on_water, u8 groups; per group: u16 name len + name, u32 nv,
# nv x (3 f32 pos, 3 f32 normal), u32 ni, ni x u32 (CCW seen from outside, z up).
# Groups (the shared material slots): glass (curtain wall: facade projection), precast (punched windows in sandstone: facade projection),
# stone, metal, concrete, steel (naval grey), deck (flight-deck asphalt), paint (deck markings), fabric (Sails Pavilion), darkglass, roof, plus sand (Hyatt
# warm cream-sand precast), window (Hyatt warm-dark glazing), terracotta, stucco, wood (Seaport Village).
import bpy, struct, sys, math

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else "sandiego-heroes.bytes"
FBX = argv[1] if len(argv) > 1 else None
PNG = argv[2] if len(argv) > 2 else None
GROUPS = ("glass", "precast", "stone", "metal", "concrete", "steel", "deck", "paint", "fabric", "darkglass", "roof", "sand", "window", "terracotta", "stucco", "wood", "foliage", "turquoise")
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
    """Harbor-facing elevations from the two waterfront passes. Keep OSM anchors and original exclusions."""
    h = Hero(name, lat, lon, axis, L / 2 + 8, W / 2 + 8)
    gable = "Seaport" in name
    a, b = L / 2, W / 2
    eave = H - (23 if gable else 12)
    rooms = eave - (13 if gable else 22)
    floors = 24 if gable else 29
    pitch = (rooms - 12) / floors
    # All elevations are in local wall coordinates. Positive d projects toward the viewer.
    def block(end, side, u, v, z, top, d, proud, mat="sand"):
        lo, hi = sorted((side*((a if end else b)+d), side*((a if end else b)+proud)))
        h.box(mat, lo, hi, u, v, z, top) if end else h.box(mat, u, v, lo, hi, z, top)

    # Glazing behind a continuous stone grid. Model the reveals, including the horizontal
    # underside visible from a deck, instead of relying on a generic office texture.
    def window(end, side, u, v, z, top, inset=.06, depth=.32):
        def pt(w, d, height):
            r = side * ((a if end else b) + d)
            return (r,w,height) if end else (w,r,height)
        def corners(d, pad):
            ring = [pt(u-pad,d,z-pad),pt(v+pad,d,z-pad),pt(v+pad,d,top+pad),pt(u-pad,d,top+pad)]
            return ring if (end and side>0) or (not end and side<0) else ring[::-1]
        back, front = corners(inset,0), corners(depth,.09)
        # Occasional partially closed room shades. Keep the variation fixed across views and bakes.
        seed = (round((u+60)*31)*73856093 ^ round(z*17)*19349663 ^ side*83492791) & 0xffff
        room = top-z < 3.4 and z < rooms
        h.poly("steel" if room and seed%13 == 0 else "window",back)
        if room and seed%7 == 0:
            edge = top - (top-z) * (.23 + .32*((seed//7)%5)/4)
            shade = [pt(u,inset+.04,edge),pt(v,inset+.04,edge),pt(v,inset+.04,top),pt(u,inset+.04,top)]
            h.poly("concrete",shade if (end and side>0) or (not end and side<0) else shade[::-1])
        for i in range(4):
            j = (i+1)%4
            h.quad("sand",front[i],front[j],back[j],back[i])

    # Tower over the low-rise terrace.
    h.prism("sand",chamfer(a,b,.65),18.7,eave)
    # Lower return wing and a shaded rooftop terrace contained in the hotel exclusion.
    h.prism("sand",chamfer(a+5.9,b+5.7,3),SK,18.7)
    h.prism("concrete",chamfer(a+6,b+5.8,3),18.7,19.25,top_g="roof")
    for side in (-1,1):
        for end in (True,False):
            radius = b if end else a
            count = 4 if end else 9
            spacing = (radius*2+4)/count
            d = 5.9 if end else 5.7
            for j in range(count):
                u = -radius-2 + j*spacing
                window(end,side,u+.72,u+spacing-.72,4,9,d+.04,d+.45)
                window(end,side,u+.72,u+spacing-.72,11,16.8,d+.04,d+.45)
            block(end,side,-radius-2.4,radius+2.4,9.45,10.25,d,d+.62)
        # Eight paired bays on the pitched tower and seven on the angled one.
        bays = 8 if gable else 7
        edge = a-1.6 if gable else a-4.3
        span = 2*edge/bays
        for k in range(bays+1):
            u = -edge+k*span
            w = .62 if k in (0,bays) else .42
            block(False,side,u-w,u+w,19.25,eave-.6 if gable else rooms+.6,0,.88)
            if k==bays: continue
            for split in (0,1):
                mid = u+span*(.25+.5*split)
                half = span*.25-.51
                for level in range(2,floors):
                    z = 12+level*pitch
                    window(False,side,mid-half,mid+half,z+.48,z+pitch-.59)
        if gable:
            # Deep top loggia and the small square openings below the cool metal roof.
            for k in range(bays):
                u = -edge+k*span
                window(False,side,u+.72,u+span-.72,rooms+.65,eave-6,.09,.7)
                for j in (0,1):
                    mid = u+span*(.25+.5*j)
                    window(False,side,mid-1.32,mid+1.32,eave-4.75,eave-1.25)
            block(False,side,-a,a,eave-5.9,eave-5.1,0,1.1)
            # Narrow ends have pairs of punched windows on either side of a recessed central strip.
            for u in (-b+1, -2, 2, b-1):
                block(True,side,u-.46,u+.46,19.25,eave-.55,0,.68)
            for u in (-8.55,-4.6,0,4.6,8.55):
                for level in range(2,floors):
                    z = 12+level*pitch
                    window(True,side,u-1.34,u+1.34,z+.5,z+pitch-.58)
                window(True,side,u-1.35,u+1.35,rooms+.5,eave-6)
                window(True,side,u-1.32,u+1.32,eave-4.65,eave-1.15)
            block(True,side,-b,b,eave-5.9,eave-5.1,0,1)
        else:
            # Narrow blank service walls are conspicuous in the close waterline footage.
            block(True,side,-4.6,4.6,19.25,eave,0,1.1)
            block(True,side,-4,4,eave-12,eave-1,1.12,1.2,"window")
            for sign in (-1,1):
                u=sign*5.32
                block(True,side,u-.6,u+.6,19.25,eave-.2,.02,.12,"metal" if sign==side else "sand")
                for level in range(2,floors):
                    z=12+pitch*level
                    block(True,side,6.1*sign-2.2,6.1*sign+2.2,z,z+.24,.03,.33,"sand")
                    block(True,side,u-.63,u+.63,z,z+.48,.1,.46)
                u=sign*10.15
                window(True,side,u-2.3,u+2.3,rooms-4,rooms+.45)
            for sign in (-1,1):
                u=sign*(b-1.1)
                block(True,side,u-.36,u+.36,19.25,rooms+.5,.01,.58)
            # Raking buttresses and shadowed penthouse slots under the shallow folded crown.
            for k in range(bays):
                u=-edge+k*span
                window(False,side,u+.72,u+span-.72,rooms+1.3,eave-1,.08,.36)
            for k in range(bays+1):
                u=-edge+span*k
                low, high=side*(b+2.8),side*(b+.68)
                ring=[(u-.52,side*(b-.2)),(u+.52,side*(b-.2)),(u+.52,low),(u-.52,low)]
                lower=[(xx,yy,rooms) for xx,yy in ccw(ring)]
                upper=[(xx,high if yy==low else yy,eave) for xx,yy,_ in lower]
                for i in range(4):
                    j=(i+1)%4
                    h.quad("sand",lower[i],lower[j],upper[j],upper[i])
                h.poly("sand",upper)
            block(False,side,-a+.65,a-.65,rooms-.12,rooms+.84,0,2.88)
    h.prism("sand",chamfer(a+.83,b+.83,1.1),eave-.8,eave+.3,bottom=True)
    # Seaport's tall pale standing-seam gable versus Harbor's shallower roof and high central parapet.
    c = a-.5
    ridge = .35 if gable else 5.
    high = H-1.0
    for side in (-1,1):
        def slope(u):
            return [(u,side*b,eave+.3),(u,side*ridge,high)]
        face = [slope(-c)[0],slope(c)[0],slope(c)[1],slope(-c)[1]]
        h.poly("paint" if gable else "sand",face if side<0 else face[::-1])
        for j in range(10):
            u = -c+.35+(2*c-.7)*j/9
            w = .115 if gable else .27
            lo,hi=slope(u-w); ro,ri=slope(u+w)
            raised=[(x,y+side*.16,z+.22) for x,y,z in (lo,ro,ri,hi)]
            h.poly("sand",raised if side<0 else raised[::-1])
        end=[(side*c,-b,eave+.3),(side*c,b,eave+.3),(side*c,ridge,high),(side*c,-ridge,high)]
        h.poly("paint" if gable else "sand",end if side>0 else end[::-1])
    h.box("paint",-c,c,-ridge,ridge,high-.08,H)
    # A continuous shadow reveal and coping beneath the metal roof.
    for side in (-1,1):
        for end in (False,True):
            reach = (b if end else a)-.7
            block(end,side,-reach,reach,eave-1.04,eave-.8,.01,.47,"roof")
            block(end,side,-reach,reach,eave-.55,eave+.1,.83,1.2,"paint")
        if gable:
            for j in range(6):
                u=-b+2.0+j*(2*b-4)/5
                block(True,side,u-.85,u+.85,eave-1.87,eave-1.04,.35,.51,"steel")
    if gable:
        for u in (-c+1,c-1):
            h.box("steel",u-.19,u+.19,-.19,.19,H,H+2.45)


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

# ---- 9. Seaport Village: the low waterfront shops at the foot of the Hyatt -------------------------------------------------------------------
# Heading 125 (along the shore, toward the marina), +y landward. Reference: sandiegodowntownclosewaterfront / downtownviewsandiegocloser frames:
# white stucco arcade with terracotta hip roof, white campanile, two-storey building with a dark timber upper floor, a Dutch gable house,
# small shops, and the big dark-timber hall with a grey shingle roof at the marina end. Dimensions are estimated from those frames.
def hip(h, x0, x1, y0, y1, z0, z1, over=0.6, g="terracotta"):
    x0, x1, y0, y1 = x0 - over, x1 + over, y0 - over, y1 + over
    A, B, C, D = (x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0)
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    if x1 - x0 >= y1 - y0:
        hw = (y1 - y0) / 2; R1, R2 = (x0 + hw, cy, z1), (x1 - hw, cy, z1)
        faces = [[A, B, R2, R1], [B, C, R2], [C, D, R1, R2], [D, A, R1]]
    else:
        hw = (x1 - x0) / 2; R1, R2 = (cx, y0 + hw, z1), (cx, y1 - hw, z1)
        faces = [[A, B, R1], [B, C, R2, R1], [C, D, R2], [D, A, R1, R2]]
    for f in faces: h.poly(g, f)

def gable(h, x0, x1, y0, y1, z0, z1, along="x", wall="stucco", g="terracotta", over=0.55):
    """Gable roof; ridge along x or y. The two gable ends are filled with `wall`. Eaves overhang by `over`, the gable ends by a third of it."""
    ax = along == "x"
    u0, u1, v0, v1 = (x0, x1, y0, y1) if ax else (y0, y1, x0, x1)
    u0, u1, v0, v1 = u0 - over / 3, u1 + over / 3, v0 - over, v1 + over
    cv = (v0 + v1) / 2
    P = (lambda u, v, z: (u, v, z)) if ax else (lambda u, v, z: (v, u, z))
    def poly(m, pts): h.poly(m, pts if ax else pts[::-1])
    A, B, C, D = P(u0, v0, z0), P(u1, v0, z0), P(u1, v1, z0), P(u0, v1, z0)
    R0, R1 = P(u0, cv, z1), P(u1, cv, z1)
    poly(g, [A, B, R1, R0]); poly(g, [C, D, R0, R1]); poly(wall, [B, C, R1]); poly(wall, [D, A, R0])

def shopfront(h, x0, x1, y, z0, z1, n, margin=0.5, gap=0.7, face=-1, mat="window"):
    """n dark window / arch openings along a wall at y (face -1 = seaward, +1 = landward), a hair proud of it."""
    w = ((x1 - x0) - 2 * margin - gap * (n - 1)) / n
    yy = y + face * 0.05
    for i in range(n):
        a = x0 + margin + i * (w + gap); b = a + w
        q = [(a, yy, z0), (b, yy, z0), (b, yy, z1), (a, yy, z1)]
        h.poly(mat, q if face < 0 else q[::-1])

def side_windows(h, y0, y1, x, z0, z1, n, face, margin=1.2, gap=0.9):
    w = ((y1 - y0) - 2 * margin - gap * (n - 1)) / n
    xx = x + face * 0.05
    for i in range(n):
        a = y0 + margin + i * (w + gap); b = a + w
        q = [(xx, a, z0), (xx, b, z0), (xx, b, z1), (xx, a, z1)]
        h.poly("window", q if face > 0 else q[::-1])

def seaport_village():
    h = Hero("Seaport Village", 32.708657, -117.170075, 125.0, 110.0, 26.0)
    SKs = -2.0
    # A: the long arcaded restaurant at the west end, one storey, white with a terracotta hip roof and a dark arcade of openings
    h.box("stucco", -108, -72, -9, 3, SKs, 4.6); hip(h, -108, -72, -9, 3, 4.6, 7.6)
    shopfront(h, -108, -72, -9, 0.4, 3.3, 9, 0.8, 1.2); h.box("stucco", -108.4, -71.6, -9.5, -9.0, 3.5, 3.9)   # arcade lintel
    side_windows(h, -9, 3, -72, 0.8, 3.0, 2, 1)
    for i in range(10): h.box("stucco", -108.4 + i * 4.0, -107.8 + i * 4.0, -9.7, -9.0, 0.0, 3.9, top=False)    # arcade piers
    for i in range(8): h.box("wood", -59.0 + i * 5.3, -58.7 + i * 5.3, -9.6, -9.4, 4.6, 5.6)                       # balcony posts
    h.box("stucco", -45, -43.6, -3, -1.6, 8.0, 13.6); h.box("stucco", -6, -4.8, -1, 0.2, 9.0, 13.2); h.box("stucco", 14, 15.2, -3, -1.8, 5.0, 8.0)   # chimneys
    # B: the white campanile, dark belfry openings on four faces, terracotta pyramid cap
    h.box("stucco", -69, -62, -6, 1, SKs, 13.5); hip(h, -69, -62, -6, 1, 13.5, 18.2, 0.7)
    for face in (-1, 1): shopfront(h, -69, -62, -6 if face < 0 else 1, 9.4, 12.2, 2, 1.2, 1.2, face)
    for face in (-1, 1): side_windows(h, -6, 1, -69 if face < 0 else -62, 9.4, 12.2, 2, face, 1.2, 1.2)
    h.box("stucco", -69.4, -61.6, -6.4, 1.4, 13.0, 13.5)
    # C: two-storey main hall: white ground floor, dark-timber upper storey with a balcony rail, terracotta hip roof
    h.box("stucco", -58, -22, -8, 4, SKs, 4.3); h.box("wood", -58.2, -21.8, -8.2, 4.2, 4.3, 8.0)
    h.box("wood", -59.2, -20.8, -9.6, -8.2, 4.3, 4.6); h.box("wood", -59.2, -20.8, -9.6, -9.4, 4.6, 5.6, top=False)   # balcony slab and rail
    hip(h, -58, -22, -8, 4, 8.0, 12.4, 0.8)
    shopfront(h, -58, -22, -8, 0.4, 3.4, 6, 1.5, 1.4); shopfront(h, -58.2, -21.8, -8.2, 5.2, 7.2, 7, 1.2, 1.3, -1, "window")
    side_windows(h, -8, 4, -22, 0.8, 3.2, 2, 1); side_windows(h, -8, 4, -58, 0.8, 3.2, 2, -1)
    # D: the Dutch-style gable house, front gable to the bay
    h.box("stucco", -14, 2, -7, 5, SKs, 5.4); gable(h, -14, 2, -7, 5, 5.4, 11.6, "y", "stucco", "terracotta", 0.6)
    shopfront(h, -14, 2, -7, 0.5, 3.3, 3, 1.4, 1.5); shopfront(h, -14, 2, -7, 6.2, 8.2, 2, 3.0, 2.8)
    side_windows(h, -7, 5, 2, 1.0, 3.4, 3, 1, 1.0, 1.2)
    # E: small shop and a few low stucco annexes behind (terracotta hip roofs)
    h.box("stucco", 8, 22, -6, 2, SKs, 3.8); hip(h, 8, 22, -6, 2, 3.8, 6.4, 0.6); shopfront(h, 8, 22, -6, 0.5, 2.9, 3, 1.0, 1.4)
    for (xa, xb, ya, yb, zh) in ((-98, -82, 6, 16, 3.9), (-30, -12, 9, 18, 4.2), (4, 22, 8, 17, 3.8)):
        h.box("stucco", xa, xb, ya, yb, SKs, zh); hip(h, xa, xb, ya, yb, zh, zh + 2.7, 0.55)
        shopfront(h, xa, xb, ya, 0.6, 2.8, 3, 1.0, 1.4)
    # F: the big dark-timber hall, steep grey-brown shingle roof, front gable to the bay; a low wing to the east
    h.box("wood", 28, 58, -9, 5, SKs, 5.4); gable(h, 28, 58, -9, 5, 5.4, 12.4, "y", "wood", "roof", 0.8)
    shopfront(h, 28, 58, -9, 0.6, 3.6, 6, 1.4, 1.2); shopfront(h, 28, 58, -9, 6.4, 8.8, 3, 7.0, 5.0)
    h.box("wood", 58, 70, -6, 3, SKs, 3.8); gable(h, 58, 70, -6, 3, 3.8, 6.6, "x", "wood", "roof", 0.6); shopfront(h, 58, 70, -6, 0.6, 2.8, 2, 1.2, 1.5)
    # G: a second small dark-timber building at the marina end
    h.box("wood", 76, 92, -5, 3, SKs, 3.8); gable(h, 76, 92, -5, 3, 3.8, 7.0, "x", "wood", "roof", 0.6); shopfront(h, 76, 92, -5, 0.6, 2.8, 3, 1.2, 1.4)

# ---- 14. Maritime Museum of San Diego fleet and the North Embarcadero timber piers ------------------------------------------------------------
# The tallest silhouettes on the waterfront north of B Street Pier, and missing until now. Footprints are the OSM ship ways (building=ship,
# OpenFreeMap z14 tile 2859/6614): Star of India alongside the seawall bow south, HMS Surprise, Berkeley, USS Dolphin and Medea off the museum
# float, San Salvador and Californian along the outer float. Heights from the museum's published particulars (Star of India 62.5 m on deck,
# main truck ~39 m; Surprise 41 m, main ~40 m; Californian 28.5 m, ~30 m; Berkeley 85 m double-ended ferry). The DEM shore here is ~-117.1734,
# so each keep-out stops ~5 m short of it: the seawall, rail and palms in SanDiegoWaterfront stay. Rigging is a few 10-12 cm square beams per
# mast (shrouds, stays, backstays), sized to survive at 300 m rather than to scale; sails are furled (fabric beams on the yards).
def _local(lat0, lon0):
    """lat / lon -> this hero's local (x west, y south) for heading 270."""
    mlat = R * math.pi / 180; mlon = mlat * math.cos(math.radians(lat0))
    return lambda lat, lon: (-(lon - lon0) * mlon, -(lat - lat0) * mlat)

def _face(h, g, pts, hint):
    """Polygon facing along hint (any vector pointing out of the solid)."""
    n = (0.0, 0.0, 0.0)
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n = (n[0] + (a[1] - b[1]) * (a[2] + b[2]), n[1] + (a[2] - b[2]) * (a[0] + b[0]), n[2] + (a[0] - b[0]) * (a[1] + b[1]))
    h.poly(g, pts if n[0] * hint[0] + n[1] * hint[1] + n[2] * hint[2] >= 0 else list(reversed(pts)))

class _Ship:
    """A hull frame: s along the keel toward the bow, t to port, z up from the waterline."""
    def __init__(self, h, c, bow, L, B, fb, sheer=0.8, blunt=False):
        self.h, self.c, self.L, self.B, self.fb, self.sheer, self.blunt = h, c, L, B, fb, sheer, blunt
        l = math.hypot(*bow); self.a = (bow[0] / l, bow[1] / l)
    def P(self, s, t, z):
        ax, ay = self.a; return (self.c[0] + ax * s - ay * t, self.c[1] + ay * s + ax * t, z)
    def ang(self): return math.atan2(self.a[1], self.a[0])
    def half(self, s):
        u = max(-1.0, min(1.0, 2 * s / self.L))
        if self.blunt: return self.B / 2 * math.sqrt(max(0.0, 1 - u ** 8))
        return self.B / 2 * (1 - max(0.0, u) ** 2.2) * (1 - 0.3 * max(0.0, -u) ** 4)
    def top(self, s): u = 2 * s / self.L; return self.fb + self.sheer * u * u
    def hull(self, bands, n=12):
        """bands: [(z at midships, group)] bottom-up, the last boundary is the sheer. Sides, transom, deck."""
        h = self.h; zs = [b[0] for b in bands] + [None]
        ss = [-self.L / 2 + self.L * k / n for k in range(n + 1)]
        def Z(i, s): return self.top(s) if zs[i] is None else zs[i] + (self.top(s) - self.fb) * max(0.0, zs[i]) / self.fb
        def W(z, s): return self.half(s) * (0.8 + 0.2 * min(1.0, (z + 0.9) / 1.4))
        for i, (_, g) in enumerate(bands):
            for sa, sb in zip(ss, ss[1:]):
                for side in (-1, 1):
                    za0, za1, zb0, zb1 = Z(i, sa), Z(i + 1, sa), Z(i, sb), Z(i + 1, sb)
                    q = [self.P(sa, side * W(za0, sa), za0), self.P(sb, side * W(zb0, sb), zb0), self.P(sb, side * W(zb1, sb), zb1), self.P(sa, side * W(za1, sa), za1)]
                    m = self.P((sa + sb) / 2, side * 50, 0); cc = self.P((sa + sb) / 2, 0, 0)
                    _face(h, g, q, (m[0] - cc[0], m[1] - cc[1], 0))
            if not self.blunt:   # transom
                s0 = -self.L / 2; z0, z1 = Z(i, s0), Z(i + 1, s0); b = self.P(-1, 0, 0); c = self.P(0, 0, 0)
                _face(h, g, [self.P(s0, -W(z0, s0), z0), self.P(s0, W(z0, s0), z0), self.P(s0, W(z1, s0), z1), self.P(s0, -W(z1, s0), z1)], (b[0] - c[0], b[1] - c[1], 0))
        ring = [self.P(s, -self.half(s) * 0.98, self.top(s) - 0.15) for s in ss] + [self.P(s, self.half(s) * 0.98, self.top(s) - 0.15) for s in reversed(ss)]
        _face(h, "roof", ring, (0, 0, 1))
    def house(self, g, s0, s1, hw, z0, z1, top_g=None):
        c = self.P((s0 + s1) / 2, 0, 0); h = self.h
        h.obox(g, c[0], c[1], self.ang(), (s1 - s0) / 2, hw, z0, z1)
        if top_g: h.obox(top_g, c[0], c[1], self.ang(), (s1 - s0) / 2 + 0.2, hw + 0.2, z1, z1 + 0.25)
    def beam(self, g, a, b, r): self.h.beam(g, self.P(*a), self.P(*b), r)
    def mast(self, s, z_low, z_top, yards=(), lower="metal", upper="metal", gaff=None, shrouds=3, brace=0.0):
        """A mast at s: lower mast to z_low (a top there), topmasts to z_top, square yards [(z, half span)] with furled sails,
        a fore-and-aft gaff / boom (gaff = (length, boom length)), shrouds and a topmast backstay each side. brace: yard angle off square (deg)."""
        fb = self.top(s); hw = self.half(s)
        self.beam(lower, (s, 0, fb - 1), (s, 0, z_low + 1.5), 0.32)
        self.beam(upper, (s, 0, z_low - 1.0), (s, 0, z_top), 0.17)
        self.h.obox("roof", *self.P(s, 0, 0)[:2], self.ang(), 1.4, 2.0, z_low, z_low + 0.3)
        for z, sp in yards:
            bs, bc = math.sin(math.radians(brace)), math.cos(math.radians(brace))   # braced round about the mast
            self.beam("metal", (s + 0.35 - sp * bs, -sp * bc, z), (s + 0.35 + sp * bs, sp * bc, z), 0.13)
            self.beam("fabric", (s + 0.15 - sp * 0.9 * bs, -sp * 0.9 * bc, z + 0.32), (s + 0.15 + sp * 0.9 * bs, sp * 0.9 * bc, z + 0.32), 0.27)
        if gaff:
            gl, bl = gaff
            self.beam("metal", (s - 0.4, 0, z_low - 1.5), (s - 0.4 - gl, 0, z_low - 1.5 + gl * 0.45), 0.11)
            self.beam("fabric", (s - 0.6, 0, fb + 1.9), (s - 0.6 - bl, 0, fb + 2.1), 0.3)
        for side in (-1, 1):
            for k in range(shrouds):
                ds = (k - (shrouds - 1) / 2) * 1.3 - 0.6
                self.beam("metal", (s + ds, side * hw * 1.02, fb + 0.4), (s, side * 0.6, z_low), 0.055)
            self.beam("metal", (s - 4.5, side * hw * 0.95, fb + 0.4), (s, side * 0.25, z_top - 1.5), 0.045)
    def stay(self, a, b): self.beam("metal", a, b, 0.05)

def maritime_museum():
    lat0, lon0 = 32.720475, -117.174443
    h = Hero("Maritime Museum of San Diego", lat0, lon0, 270.0, 93.5, 72.0, on_water=True)
    L = _local(lat0, lon0)
    W_, E_, S_, N_ = (1, 0), (-1, 0), (0, 1), (0, -1)   # bow directions in the local frame
    # floats: the museum's float between Surprise and Berkeley, the outer float that San Salvador and Californian lie along
    for (la0, la1, lo0, lo1) in ((32.72079, 32.72083, -117.17357, -117.17440), (32.72088, 32.72099, -117.17453, -117.17536)):
        a, b = L(la0, lo0), L(la1, lo1)
        h.box("concrete", min(a[0], b[0]), max(a[0], b[0]), min(a[1], b[1]), max(a[1], b[1]), -0.6, 0.55, top=False)
        h.box("wood", min(a[0], b[0]) + 0.2, max(a[0], b[0]) - 0.2, min(a[1], b[1]) + 0.2, max(a[1], b[1]) - 0.2, 0.55, 0.7)
    # Star of India (1863 iron barque): black hull, buff band, red boot top; fore and main square (5 yards), mizzen gaff
    st = _Ship(h, L(32.72027, -117.17356), S_, 62.5, 10.6, 4.6, 1.0)
    st.hull([(-0.9, "terracotta"), (0.35, "metal"), (2.9, "sand"), (3.6, "metal")])
    st.house("stucco", -24, -14, 3.0, 4.4, 6.4, "roof"); st.house("stucco", 2, 8, 2.5, 4.4, 6.2, "roof"); st.house("wood", 18, 22, 2.0, 4.4, 5.6)
    st.beam("sand", (28, 0, 5.6), (48, 0, 9.4), 0.3)                                          # bowsprit and jibboom
    for s, zl, zt, ys in ((17, 19, 37, ((11, 11.5), (16, 10), (22, 8.6), (27, 7), (31.5, 5.6))), (-1, 20, 39, ((11.5, 12), (17, 10.5), (23, 9), (28.5, 7.4), (33, 5.8)))):
        st.mast(s, zl, zt, ys, lower="sand", brace=35)   # braced: her yards stay clear of the promenade
    st.mast(-19, 17, 33, (), lower="sand", gaff=(11, 13))
    st.stay((17, 0, 19), (46, 0, 9)); st.stay((17, 0, 30), (48, 0, 9.3)); st.stay((-1, 0, 20), (17, 0, 7)); st.stay((-1, 0, 31), (17, 0, 21)); st.stay((-19, 0, 17), (-1, 0, 8))
    # HMS Surprise (the 1970 Rose replica): full-rigged ship, black and yellow-ochre gunport strake, raised quarterdeck
    su = _Ship(h, L(32.720745, -117.173775), W_, 40.5, 9.6, 4.2, 1.4)
    su.hull([(-0.9, "wood"), (2.0, "sand"), (2.9, "wood")])
    su.house("wood", -20.2, -13, 4.6, 4.4, 6.0, "roof")
    su.beam("wood", (17, 0, 5.2), (31, 0, 11.5), 0.3)
    for s, zl, zt, ys in ((12, 17, 35, ((12, 9.0), (19, 7.4), (26, 5.6))), (0, 18.5, 40, ((13, 10.0), (21, 8.0), (28.5, 6.0))), (-12, 15, 31, ((17, 5.0), (23, 3.8)))):
        su.mast(s, zl, zt, ys, gaff=(8, 10) if s < 0 else None)
    su.stay((12, 0, 17), (29, 0, 10.6)); su.stay((12, 0, 27), (31, 0, 11.4)); su.stay((0, 0, 18.5), (12, 0, 6)); su.stay((-12, 0, 15), (0, 0, 7))
    # Californian (1984 replica revenue cutter): topsail schooner, black hull over a red bottom, two raked gaff masts
    ca = _Ship(h, L(32.721025, -117.175195), W_, 28.5, 7.4, 2.6, 0.7)
    ca.hull([(-0.9, "terracotta"), (0.3, "wood")])
    ca.house("wood", -6, -1, 1.8, 2.6, 4.0)
    ca.beam("wood", (12, 0, 3.4), (22, 0, 5.4), 0.22)
    ca.mast(7, 20, 28, ((15, 6.0), (20.5, 4.6)), gaff=(8, 9), shrouds=2)
    ca.mast(-3, 21, 30, (), gaff=(9, 13), shrouds=2)
    ca.stay((7, 0, 20), (21, 0, 5.2)); ca.stay((-3, 0, 21), (7, 0, 15))
    # San Salvador (2015 replica galleon): brown timber, high aftercastle, square fore and main, a lateen mizzen
    sv = _Ship(h, L(32.721025, -117.174685), W_, 30.0, 7.4, 3.0, 1.6)
    sv.hull([(-0.9, "wood"), (2.2, "terracotta"), (2.6, "wood")])
    sv.house("wood", -15, -8, 3.4, 3.6, 7.2, "roof"); sv.house("wood", 9, 13.5, 2.8, 3.8, 5.8, "roof")
    sv.beam("wood", (12, 0, 5.0), (21, 0, 10.0), 0.22)
    sv.mast(8, 13, 19, ((10, 6.6), (16, 4.6)), shrouds=2)
    sv.mast(-1, 15, 24, ((12, 8.0), (19, 5.6)), shrouds=2)
    sv.beam("wood", (-9.5, 0, 3.4), (-9.5, 0, 14), 0.18); sv.beam("metal", (-5, 0, 8), (-15, 0, 16), 0.1); sv.beam("fabric", (-5.2, 0, 8.4), (-14.8, 0, 16.2), 0.24)
    sv.stay((8, 0, 13), (20, 0, 9.6)); sv.stay((-1, 0, 15), (8, 0, 5))
    # Berkeley (1898 double-ended steam ferry): dark hull, two white saloon decks with window bands, pilothouses at both ends, a tall stack
    be = _Ship(h, L(32.72095, -117.17400), W_, 84.0, 16.0, 2.4, 0.3, blunt=True)
    be.hull([(-0.9, "metal"), (0.4, "wood")])
    for (z0, z1, kl, kw, w0, w1) in ((2.4, 6.0, 0.47, 0.47, 3.5, 5.2), (6.0, 9.2, 0.40, 0.40, 6.9, 8.5)):
        ring = [be.P(be.L * kl * math.cos(a), be.B * kw * math.sin(a) * (1 - 0.15 * math.cos(a) ** 8), 0)[:2] for a in [2 * math.pi * k / 28 for k in range(28)]]
        h.prism("stucco", ring, z0, z1, top=True, top_g="roof")
        hw = be.B * kw; cc = be.P(0, 0, 0)
        for side in (-1, 1):
            n = int(be.L * kl * 1.2 / 3.2)
            for k in range(n):
                s = -be.L * kl * 0.6 + (k + 0.15) * 3.2
                t = side * hw * (1 - 0.15 * (s / (be.L * kl)) ** 8) * math.sqrt(max(0.0, 1 - (s / (be.L * kl)) ** 2)) + side * 0.15
                q = [be.P(s, t, w0), be.P(s + 2.2, t, w0), be.P(s + 2.2, t, w1), be.P(s, t, w1)]
                m = be.P(s, side * 50, 0); _face(h, "darkglass", q, (m[0] - cc[0], m[1] - cc[1], 0))
    for s in (-27, 27):
        be.house("stucco", s - 2.5, s + 2.5, 3.2, 9.2, 12.0, "roof")
        c = be.P(s, 0, 0); h.obox("darkglass", c[0], c[1], be.ang(), 2.55, 3.25, 10.4, 11.5, top=False)
    c = be.P(0, 0, 0)
    h.prism("sand", ngon(c[0], c[1], 1.3, 10), 9.2, 19.5, top=False); h.prism("metal", ngon(c[0], c[1], 1.35, 10), 19.5, 21.0)
    be.house("wood", -4, 4, 1.2, 9.2, 13.5)                                                    # the walking-beam housing
    # USS Dolphin (AGSS-555): low black research submarine alongside, sail forward
    do = _Ship(h, L(32.72107, -117.173765), W_, 46.0, 5.8, 1.3, 0.2, blunt=True)
    do.hull([(-0.9, "steel")]); do.house("steel", 4, 11, 0.9, 1.3, 6.5)
    # Medea (1904 steam yacht): black hull, white deckhouse, buff funnel, two masts
    me = _Ship(h, L(32.72106, -117.17423), E_, 37.0, 5.2, 2.4, 0.6)
    me.hull([(-0.9, "terracotta"), (0.3, "metal")])
    me.house("stucco", -9, 7, 1.7, 2.4, 4.6, "roof"); c = me.P(1, 0, 0); h.prism("sand", ngon(c[0], c[1], 0.7, 8), 4.6, 9.5, top=True, top_g="metal")
    me.beam("wood", (10, 0, 2.4), (10, 0, 17), 0.14); me.beam("wood", (-11, 0, 2.4), (-11, 0, 15), 0.13)
    me.stay((10, 0, 16), (18, 0, 3.0)); me.stay((10, 0, 16), (-11, 0, 14))

def embarcadero_piers():
    """The three long timber piers north of the museum (OSM pier ways at 32.7232-32.7247): planked decks on bents of three or four piles,
    T-heads at the two northern ones, and two white excursion yachts on the southern pier."""
    lat0, lon0 = 32.72393, -117.174415
    h = Hero("North Embarcadero Piers", lat0, lon0, 270.0, 91.0, 95.0, on_water=True)
    L = _local(lat0, lon0)
    def pier(a, b, w, z=2.7, bent=6.0):
        a, b = L(*a), L(*b); dx, dy = b[0] - a[0], b[1] - a[1]; ln = math.hypot(dx, dy); ux, uy = dx / ln, dy / ln
        h.obox("roof", (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, math.atan2(uy, ux), ln / 2, w / 2, z - 0.45, z)   # deck, side fascia included
        n = max(1, int(ln / bent)); k = 3 if w < 7 else 4
        for i in range(n + 1):
            px, py = a[0] + ux * ln * i / n, a[1] + uy * ln * i / n
            for j in range(k):
                t = (j / (k - 1) - 0.5) * (w - 0.8)
                h.obox("wood", px - uy * t, py + ux * t, math.atan2(uy, ux), 0.2, 0.2, -2.5, z - 0.45, top=False)
        for side in (-1, 1):   # a low timber curb each side
            o = side * (w / 2 - 0.15); h.obox("wood", (a[0] + b[0]) / 2 - uy * o, (a[1] + b[1]) / 2 + ux * o, math.atan2(uy, ux), ln / 2, 0.15, z, z + 0.3)
        return (a, b, ux, uy)
    p1 = pier((32.723475, -117.17346), (32.72328, -117.17502), 8.0)
    pier((32.72355, -117.17346), (32.72355, -117.17352), 23.0)                                   # its wide root
    pier((32.724095, -117.17346), (32.72391, -117.17491), 5.5); pier((32.72389, -117.17491), (32.72389, -117.17525), 12.0)
    pier((32.724685, -117.17346), (32.72452, -117.17505), 6.0); pier((32.72449, -117.17505), (32.72449, -117.17537), 12.0)
    a, b, ux, uy = p1
    for frac, side, Ln, B in ((0.45, 1, 38.0, 9.0), (0.62, -1, 30.0, 8.0)):
        off = side * (4.0 + B / 2 + 1.0); c = (a[0] + (b[0] - a[0]) * frac - uy * off, a[1] + (b[1] - a[1]) * frac + ux * off)
        y = _Ship(h, c, (ux, uy), Ln, B, 2.3, 0.5)
        y.hull([(-0.9, "metal"), (0.5, "stucco")])
        y.house("stucco", -Ln * 0.42, Ln * 0.22, B * 0.44, 2.3, 4.8, "roof"); y.house("stucco", -Ln * 0.36, Ln * 0.12, B * 0.40, 4.8, 7.2, "roof")
        y.house("stucco", -Ln * 0.05, Ln * 0.08, B * 0.25, 7.2, 8.8, "roof")
        for z0, z1, k in ((3.2, 4.3, 0.445), (5.6, 6.7, 0.405)):
            c0 = y.P(-Ln * 0.38, 0, 0); c1 = y.P(Ln * 0.18 if k > 0.43 else Ln * 0.08, 0, 0)
            h.obox("darkglass", (c0[0] + c1[0]) / 2, (c0[1] + c1[1]) / 2, y.ang(), math.hypot(c1[0] - c0[0], c1[1] - c0[1]) / 2, B * k + 0.03, z0, z1, top=False)

# ---- per-landmark modules: Tools/VenueBake/sandiego_heroes/*.py, exec'd in this namespace (Hero, helpers, SK). A module may redefine a builder
# above (hyatt_tower, marriott_tower) or define and call a new hero. SD_HERO_MODULES="a.py,b.py" limits the set (for isolated test builds).
import os, glob
_mods = sorted(glob.glob(os.path.join(os.path.dirname(os.path.abspath(__file__)), "sandiego_heroes", "*.py")))
_only = [s.strip() for s in os.environ.get("SD_HERO_MODULES", "").split(",") if s.strip()]
for _m in _mods:
    if _only and os.path.basename(_m) not in _only: continue
    exec(compile(open(_m, encoding="utf-8").read(), _m, "exec"), globals())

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
seaport_village()
maritime_museum()
embarcadero_piers()

# ---- write -------------------------------------------------------------------------------------------------------------------------------
stats = {}
with open(OUT, "wb") as f:
    f.write(b"FLHS"); f.write(struct.pack("<IH", 2, len(heroes)))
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
            "steel": (0.29, 0.31, 0.345), "deck": (0.18, 0.196, 0.22), "paint": (0.72, 0.72, 0.69), "fabric": (0.92, 0.92, 0.90), "darkglass": (0.03, 0.04, 0.05), "roof": (0.36, 0.35, 0.34),
            "sand": (0.578, 0.412, 0.254), "window": (0.03, 0.02, 0.014), "terracotta": (0.515, 0.162, 0.08), "stucco": (0.871, 0.807, 0.681), "wood": (0.061, 0.034, 0.021), "foliage": (0.09, 0.2, 0.07), "turquoise": (0.06, 0.62, 0.58)}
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
