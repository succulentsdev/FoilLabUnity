"""Hilton San Diego Bayfront (30 floors, 2008) + parking garage + bay-front apron. Run:
D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P build_hilton_bayfront.py [-- nopreview] [--retex]
Anchor = OSM tower centroid (32.703345, -117.158687). Tower frame: x along 42 deg, y to its left (312 deg); world: X east, Y north, Z up, Z=0 water line."""
import sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE)); sys.path.insert(0, HERE)
from sd_common import *
import bpy, bmesh
from mathutils import Vector, geometry
import make_textures

ID = "hilton-bayfront"
SCR = r"C:\Users\Grant\AppData\Local\Temp\claude\s\039730148563\scratchpad\blendassets\hilton-bayfront"
A = Anchor(32.703345, -117.158687)
REPLACES = ["Hilton San Diego Bayfront", "Hilton Bayfront Parking Garage"]
if not os.path.exists(os.path.join(make_textures.TEX, "tower_glass.png")) or "--retex" in sys.argv: make_textures.make_all()

_mats = {}
def mat(name, tex=None, rgb=None, rough=0.7, metal=0.0, emit=None):
    if name in _mats: return _mats[name]
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    if tex:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(os.path.join(make_textures.TEX, tex + ".png"), check_existing=True)
        t.image.colorspace_settings.name = "sRGB"; nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    else: b.inputs["Base Color"].default_value = tuple((c / 255.0) ** 2.2 for c in rgb) + (1,)
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if emit:
        b.inputs["Emission Color"].default_value = tuple((c / 255.0) ** 2.2 for c in emit[0]) + (1,); b.inputs["Emission Strength"].default_value = emit[1]
    _mats[name] = m; return m

MATS = {
    "tglass": lambda: mat("hb_tower_glass", "tower_glass", rough=0.08, metal=0.6),
    "pwin":   lambda: mat("hb_precast_win", "precast_win", rough=0.55, metal=0.1),
    "lobby":  lambda: mat("hb_lobby_glass", "lobby_glass", rough=0.12, metal=0.45),
    "concrete": lambda: mat("hb_concrete", "concrete_pale", rough=0.8),
    "frame":  lambda: mat("hb_frame", rgb=(200, 205, 210), rough=0.45, metal=0.3),
    "white":  lambda: mat("hb_white", "white_paint", rough=0.6),
    "roof":   lambda: mat("hb_roof", "roof_dark", rough=0.9),
    "paver":  lambda: mat("hb_paver", "paver", rough=0.85),
    "prom":   lambda: mat("hb_promenade", "promenade", rough=0.85),
    "lawn":   lambda: mat("hb_lawn", "lawn", rough=0.95),
    "deck":   lambda: mat("hb_garage_deck", "garage_deck", rough=0.85),
    "seawall": lambda: mat("hb_seawall", "seawall", rough=0.9),
    "bark":   lambda: mat("hb_bark", "bark", rough=0.9),
    "frond":  lambda: mat("hb_frond", "frond", rough=0.6),
    "metal":  lambda: mat("hb_metal", rgb=(160, 164, 168), rough=0.35, metal=0.85),
    "dark":   lambda: mat("hb_void", rgb=(18, 22, 28), rough=0.4, metal=0.3),
    "rail":   lambda: mat("hb_rail_glass", rgb=(70, 100, 120), rough=0.08, metal=0.5),
    "navy":   lambda: mat("hb_sign_navy", rgb=(18, 32, 92), rough=0.45),
    "signw":  lambda: mat("hb_sign_white", rgb=(240, 240, 240), rough=0.4),
}

class M:
    xf = staticmethod(lambda p: p)
    def __init__(s, key): s.key = key; s.bm = bmesh.new(); s.uvl = s.bm.loops.layers.uv.new("UVMap"); s.cache = {}
    def vert(s, p):
        p = M.xf(p); k = (round(p[0], 3), round(p[1], 3), round(p[2], 3)); v = s.cache.get(k)
        if v is None: v = s.cache[k] = s.bm.verts.new(p)
        return v
    def face(s, pts, uvs):
        vs = [s.vert(p) for p in pts]
        if len(set(vs)) < len(vs): return
        try: f = s.bm.faces.new(vs)
        except ValueError: return
        for l, uv in zip(f.loops, uvs): l[s.uvl].uv = uv
_meshes = {}
def MK(key):
    if key not in _meshes: _meshes[key] = M(key)
    return _meshes[key]
def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def dot(a, b): return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]
def quad_to(key, pts, out, uvs):
    n = cross(sub(pts[1], pts[0]), sub(pts[2], pts[0]))
    if dot(n, out) < 0: pts = pts[::-1]; uvs = uvs[::-1]
    MK(key).face(pts, uvs)
def wall(key, a, b, z0, z1, s0, s1, tu, tv, vz0=0.0, out=None):
    dx, dy = b[0] - a[0], b[1] - a[1]; out = out or (dy, -dx, 0.0)
    quad_to(key, [(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], out,
            [(s0 / tu, (z0 - vz0) / tv), (s1 / tu, (z0 - vz0) / tv), (s1 / tu, (z1 - vz0) / tv), (s0 / tu, (z1 - vz0) / tv)])
def flat(key, pts2, z, up, tile=4.0):
    ps = [(p[0], p[1]) for p in pts2]
    for t in geometry.tessellate_polygon([[Vector((p[0], p[1], 0)) for p in ps]]):
        q = [ps[i] for i in t]; quad_to(key, [(p[0], p[1], z) for p in q], (0, 0, 1.0 if up else -1.0), [(p[0] / tile, p[1] / tile) for p in q])
def area(r): return 0.5 * sum(r[i][0] * r[(i + 1) % len(r)][1] - r[(i + 1) % len(r)][0] * r[i][1] for i in range(len(r)))
def ccw(r): return list(r) if area(r) > 0 else list(reversed(r))
def offset(ring, d):
    out = []; n = len(ring)
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        e1 = (p1[0] - p0[0], p1[1] - p0[1]); e2 = (p2[0] - p1[0], p2[1] - p1[1]); l1 = math.hypot(*e1) or 1; l2 = math.hypot(*e2) or 1
        n1 = (e1[1] / l1, -e1[0] / l1); n2 = (e2[1] / l2, -e2[0] / l2); m = (n1[0] + n2[0], n1[1] + n2[1]); l = math.hypot(*m)
        m = (m[0] / l, m[1] / l) if l > 1e-6 else n1; k = d / max(0.35, m[0] * n1[0] + m[1] * n1[1])
        out.append((p1[0] + m[0] * k, p1[1] + m[1] * k))
    return out
def arclen(ring):
    s = [0.0]
    for i in range(len(ring)): s.append(s[-1] + math.hypot(ring[(i + 1) % len(ring)][0] - ring[i][0], ring[(i + 1) % len(ring)][1] - ring[i][1]))
    return s
def hs(a, b, c=0):
    x = (a * 73856093) ^ (b * 19349663) ^ (c * 83492791); x = (x ^ (x >> 13)) * 1274126177 & 0xffffffff
    return ((x ^ (x >> 16)) & 0xffff) / 65536.0
def prism(key, ring, z0, z1, tile=4.0, top=True, roofkey=None, bottom=False):
    ring = ccw(ring); s = arclen(ring)
    for i in range(len(ring)): wall(key, ring[i], ring[(i + 1) % len(ring)], z0, z1, s[i], s[i + 1], tile, tile)
    if top: flat(roofkey or key, ring, z1, True, tile)
    if bottom: flat(key, ring, z0, False, tile)
def box(key, cx, cy, ang, hx, hy, z0, z1, tile=4.0, top=True):
    ca, sa = math.cos(ang), math.sin(ang)
    prism(key, [(cx + ca * x - sa * y, cy + sa * x + ca * y) for x, y in ((-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy))], z0, z1, tile, top)
def frame(p, q):
    dx, dy = q[0] - p[0], q[1] - p[1]; l = math.hypot(dx, dy); tx, ty = dx / l, dy / l; return l, tx, ty, ty, -tx
def strip(key, p, q, u0, u1, z0, z1, d0, d1, top=False):
    """Box standing on a ring edge p->q (CCW), u0..u1 along, d0..d1 outward."""
    l, tx, ty, nx, ny = frame(p, q); u0 = max(0.0, u0); u1 = min(l, u1)
    pt = lambda u, d: (p[0] + tx * u + nx * d, p[1] + ty * u + ny * d)
    prism(key, [pt(u0, d0), pt(u1, d0), pt(u1, d1), pt(u0, d1)], z0, z1, top=top)
def band(key, ring, d, z0, z1, top=False, tile=4.0):
    o = offset(ring, d); n = len(ring); S = arclen(ring)
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]; A_, B_ = o[i], o[(i + 1) % n]
        wall(key, A_, B_, z0, z1, S[i], S[i + 1], tile, tile)
        quad_to(key, [(a[0], a[1], z0), (b[0], b[1], z0), (B_[0], B_[1], z0), (A_[0], A_[1], z0)], (0, 0, -1), [(0, 0)] * 4)
        if top: quad_to(key, [(a[0], a[1], z1), (b[0], b[1], z1), (B_[0], B_[1], z1), (A_[0], A_[1], z1)], (0, 0, 1), [(0, 0)] * 4)
def cyl(key, cx, cy, r, z0, z1, n=20, tile=4.0, top=True):
    ring = [(cx + r * math.cos(2 * math.pi * k / n), cy + r * math.sin(2 * math.pi * k / n)) for k in range(n)]
    prism(key, ring, z0, z1, tile, top)
def rod(key, a, b, r, n=6):
    ax = Vector(sub(b, a)); L = ax.length; ax.normalize(); t = Vector((1, 0, 0)) if abs(ax.x) < 0.9 else Vector((0, 1, 0))
    u = ax.cross(t).normalized(); v = ax.cross(u).normalized()
    ring = [[Vector(p) + (u * math.cos(2 * math.pi * k / n) + v * math.sin(2 * math.pi * k / n)) * r for p in (a, b)] for k in range(n)]
    for k in range(n):
        p0, p1 = ring[k], ring[(k + 1) % n]; mid = (u * math.cos(2 * math.pi * (k + .5) / n) + v * math.sin(2 * math.pi * (k + .5) / n))
        quad_to(key, [tuple(p0[0]), tuple(p1[0]), tuple(p1[1]), tuple(p0[1])], tuple(mid), [(0, 0), (1, 0), (1, 1), (0, 1)])

G = 3.5                       # ground height of the apron / plinth
FP = 114.8 / 30.0             # tower floor pitch
ROOF, TOP, ZC = 114.8, 117.3, 111.0
TG, TV = 12.8, 2 * FP         # tower glass tile (4 bays x 2 floors)
_tsin, _tcos = math.sin(math.radians(42)), math.cos(math.radians(42))
def tower_xf(p): return (p[0] * _tsin - p[1] * _tcos, p[0] * _tcos + p[1] * _tsin, p[2])
def to_world(x, y): return (x * _tsin - y * _tcos, x * _tcos + y * _tsin)

# ---- tower --------------------------------------------------------------------------------------------------------------------------------
def tower():
    M.xf = tower_xf
    U = [(-12.9, -16.6), (51.2, -13.2), (49.7, 7.1), (20.5, 4.9), (19.9, 15.2), (-57.8, 11.1), (-57.4, -5.3), (-13.1, -2.7)]
    n = len(U); S = arclen(U)
    for i in range(n):
        p, q = U[i], U[(i + 1) % n]; L, tx, ty, nx, ny = frame(p, q)
        if i in (3, 7):
            wall("pwin", p, q, G - 0.2, ZC, 0, L, 4.8, FP, 0.0)
        else:
            wall("tglass", p, q, G - 0.2, ZC, 0, L, TG, TV, 0.0)
            k = 0
            while k * TG <= L + 0.01:                                           # white fins on the tile joints
                u = k * TG; strip("frame", p, q, u - 0.12, u + 0.12, G, ZC, 0.0, 0.3); k += 1
            strip("frame", p, q, L - 0.24, L, G, ZC, 0.0, 0.3) if L % TG > 2 else None
    for i in (0, 1, 2, 4, 5, 6):                                                # thin mullions every bay + a slim spandrel line every floor
        p, q = U[i], U[(i + 1) % n]; L = frame(p, q)[0]; nb = int(L // 3.2)
        for j in range(1, nb + 1):
            u = j * 3.2
            if abs(u / TG - round(u / TG)) > 0.01 and u < L - 0.5: strip("frame", p, q, u - 0.04, u + 0.04, G + 4.0, ZC, 0.0, 0.16)
    for k in range(1, 30):
        if True: band("frame", U, 0.16, k * FP - 0.2, k * FP + 0.2)
    for k in range(1, 15):                                                      # white slab-edge band every two floors, wrapped round the outline
        band("frame", U, 0.2, k * TV - 0.22, k * TV + 0.22)
    # crown: white band with open roof-terrace slots on the long faces
    OC = offset(U, 0.4)
    band("concrete", U, 0.4, ZC - 0.1, TOP, top=False)
    flat("roof", OC, TOP, True)
    band("white", U, 0.55, ZC - 0.5, ZC + 0.4); band("white", U, 0.6, TOP - 0.6, TOP, top=True)
    for (i, u0, u1) in ((0, 3.0, 15.0), (0, 43.0, 56.0), (4, 8.0, 24.0), (4, 52.0, 66.0), (6, 6.0, 18.0)):
        p, q = U[i], U[(i + 1) % n]; l, tx, ty, nx, ny = frame(p, q)
        P = lambda u, d: (p[0] + tx * u + nx * d, p[1] + ty * u + ny * d)
        wall("dark", P(u0, 0.41), P(u1, 0.41), ZC + 3.0, TOP - 0.8, 0, 1, 4.0, 4.0, out=(nx, ny, 0))
    # roof: plant rooms, screens, mast, window-washing rig
    prism("concrete", [(-40, -1.5), (-16, 0.0), (-16.5, 9.5), (-40.5, 8.0)], TOP, 120.2, top=True, roofkey="roof")
    prism("concrete", [(18, -10.5), (42, -9.0), (41.5, 0.5), (17.5, -1.0)], TOP, 120.2, top=True, roofkey="roof")
    prism("metal", [(-6, -8), (6, -8), (6, 6), (-6, 6)], TOP, 121.0, top=True, roofkey="roof")
    prism("concrete", [(-3.5, -3.5), (3.5, -3.5), (3.5, 3.5), (-3.5, 3.5)], 121.0, 123.6, top=True, roofkey="roof")
    rod("metal", (0, 0, 123.6), (0, 0, 131.0), 0.14); rod("metal", (2.0, 1.0, 123.6), (2.0, 1.0, 127.5), 0.1)
    for cx in (-35.0, -28.5, -22.0): cyl("metal", cx, 4.5, 1.4, 120.2, 121.5, 10)
    prism("concrete", [(28, -8), (34, -8), (34, -4.5), (28, -4.5)], TOP, 119.4, top=True, roofkey="roof")
    rod("metal", (31, -6.5, 119.0), (31, -15.8, 119.0), 0.2); rod("metal", (31, -15.8, 119.0), (31, -15.8, 115.8), 0.1)
    # entrance lobby podium meets tower: nothing more

# ---- podium -------------------------------------------------------------------------------------------------------------------------------
Q = [(-54.1, -106.3), (58.2, -97.8), (51.5, -14.3), (-62.1, 1.7)]
def podium():
    M.xf = tower_xf; ZL, ZT = 6.5, 24.5; ZU = 15.5
    n = 4; S = arclen(Q); Qi = offset(Q, -1.5)
    # upper mass: precast panels with punched windows (5.6 x 4.5 tile), overhanging the glazed base
    for i in range(n):
        a, b = Q[i], Q[(i + 1) % n]; L, tx, ty, nx, ny = frame(a, b)
        wall("pwin", a, b, ZU, ZT - 0.9, 0, L, 5.6, 4.5, ZU)
        wall("concrete", a, b, ZT - 0.9, ZT, 0, L, 4.0, 4.0)
        if i != 2:
            o2 = offset(Q, -0.8); wall("lobby", o2[i], o2[(i + 1) % n], ZL, ZU, 0, L, 3.0, 3.0)      # two-storey glazed bays, recessed between piers
            band("concrete", Q, 0.35, ZU - 0.4, ZU + 0.4); band("concrete", Q, 0.15, 11.0 - 0.15, 11.0 + 0.15)
            wall("concrete", a, b, ZL, ZU, 0, L, 4.0, 4.0, out=(0, 0, 0)) if False else None
        if i == 2: continue
        # soffit of the overhang
        o = Qi[i], Qi[(i + 1) % n]
        quad_to("concrete", [(a[0], a[1], ZL), (b[0], b[1], ZL), (o[1][0], o[1][1], ZL), (o[0][0], o[0][1], ZL)], (0, 0, -1), [(0, 0), (1, 0), (1, 1), (0, 1)])
        wall("lobby", o[0], o[1], G - 0.2, ZL, 0, L, 3.0, 3.0)
        k = max(2, int(round(L / 8.4)))
        for j in range(k + 1):
            u = L * j / k; strip("concrete", a, b, u - 0.45, u + 0.45, G - 0.2, ZL, -1.5, 0.0)
        m = max(2, int(round(L / 11.2)))
        for j in range(m + 1):
            u = L * j / m; strip("concrete", a, b, u - 0.5, u + 0.5, ZL, ZT - 0.9, -0.8, 0.5)
    band("concrete", Q, 0.5, ZT - 0.2, ZT + 0.3, top=True); band("concrete", Q, 0.0, ZT + 0.3, ZT + 1.1)
    flat("roof", offset(Q, -0.1), ZT + 0.3, True)
    band("concrete", Q, 0.6, ZL - 0.6, ZL, top=False)
    # glazed pre-function pavilions on the roof (SW and SE faces) and plant
    def pav(i, u0, u1, d0, d1, z1):
        p, q = Q[i], Q[(i + 1) % 4]; l, tx, ty, nx, ny = frame(p, q); pt = lambda u, d: (p[0] + tx * u + nx * d, p[1] + ty * u + ny * d)
        r = ccw([pt(u0, d0), pt(u1, d0), pt(u1, d1), pt(u0, d1)])
        prism("lobby", r, ZT + 0.3, z1 - 0.7, tile=3.0, top=False)
        band("white", r, 0.6, z1 - 0.7, z1, top=True); flat("white", offset(r, 0.6), z1, True)
    pav(0, 14.0, 52.0, -20.0, -6.0, 31.0); pav(3, 14.0, 36.0, -18.0, -6.0, 30.5)
    prism("concrete", [(-20, -60), (10, -60), (10, -40), (-20, -40)], ZT + 0.3, ZT + 3.5, top=True, roofkey="roof")
    prism("metal", [(24, -50), (34, -50), (34, -42), (24, -42)], ZT + 0.3, ZT + 2.6, top=True, roofkey="roof")
    # entry canopy over the SW face, a cantilevered slab on slim posts
    p, q = Q[3], Q[0]; strip("white", p, q, 34.0, 62.0, 8.4, 9.1, 0.0, 6.5, top=True)
    for u in (36.0, 48.0, 60.0): strip("metal", p, q, u - 0.15, u + 0.15, G - 0.2, 8.4, 5.9, 6.2)
    # drum stair towers (banded) at the east and south corners
    for cx, cy in ((52.0, -92.0), (-47.0, -99.0)):
        cyl("concrete", cx, cy, 5.5, G - 0.2, 30.0, 28, tile=4.0)
        for z in range(4, 30, 4): cyl("white", cx, cy, 5.9, z, z + 0.5, 28, top=False)
        cyl("roof", cx, cy, 5.6, 30.0, 30.2, 28)
        for a in range(0, 360, 60):
            ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a))
            box("dark", cx + 5.6 * ca, cy + 5.6 * sa, math.radians(a), 0.1, 0.9, 6.0, 26.0, top=False)

# ---- garage (hero frame: x east, y north, heading 90) --------------------------------------------------------------------------------------
GAR = [(-49.9, -27.3), (-49.9, 5.9), (-0.8, 67.8), (8.8, 67.8), (66.0, 18.1), (-0.8, -67.8)]
GTW = [(-49.9, -27.3), (-66.0, -14.1), (-54.0, 1.0), (-57.5, 4.0), (-55.0, 7.0), (-51.4, 4.0), (-49.9, 5.9)]
def garage():
    ox, oy = A.xy(32.704016, -117.157669); M.xf = lambda p: (ox + p[0], oy + p[1], p[2])
    ring = ccw(GAR); n = len(ring); S = arclen(ring); gx, gy = math.sin(math.radians(237)), math.cos(math.radians(237))
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]; L, tx, ty, nx, ny = frame(a, b)
        if nx * gx + ny * gy < -0.55 or L < 3: continue                          # only faces that can be seen from the SW/S/E; back faces skipped
        wall("pwin", a, b, G - 0.2, 4.6, 0, L, 5.6, 4.5, 0.0); wall("lobby", a, b, G - 0.2, 4.6, 0, L, 3.0, 3.0) if False else None
        wall("deck", a, b, 4.6, 22.0 + 0.5, 0, L, 8.0, 3.5, 4.6)
        k = max(2, int(round(L / 8.0)))
        for j in range(k + 1): strip("concrete", a, b, L * j / k - 0.3, L * j / k + 0.3, 4.6, 22.5, 0.0, 0.3)
        for z in (4.6 + 3.5 * m for m in range(1, 6)): strip("concrete", a, b, 0, L, z - 0.45, z + 0.05, 0.0, 0.35)
    # back faces: plain concrete so no void shows
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]; L, tx, ty, nx, ny = frame(a, b)
        if nx * gx + ny * gy < -0.55 or L < 3: wall("concrete", a, b, G - 0.2, 22.5, S[i], S[i + 1], 4.0, 4.0)
    band("concrete", ring, 0.35, 22.0, 23.4, top=True); flat("roof", offset(ring, -0.1), 22.5, True)
    tw = ccw(GTW); prism("rail", tw, G - 0.2, 26.0, tile=3.0, top=False); flat("roof", tw, 26.0, True)
    for p in tw:
        for k in range(1): box("white", p[0], p[1], 0, 0.3, 0.3, G - 0.2, 26.2, top=True)

# ---- ground, promenade, lawn, landscape (world frame) ---------------------------------------------------------------------------------------
def ground():
    M.xf = lambda p: p
    P = [(-46.5, -49.7), (39.0, -116.0), (62.0, -136.0), (78.0, -146.0), (92.0, -142.0), (150.0, -72.0), (150.0, -5.0), (100.0, 45.0), (-60.0, 40.0), (-100.0, 12.0), (-85.0, -8.0), (-70.0, -30.0)]
    P = ccw(P); n = len(P); S = arclen(P)
    flat("prom", P, G, True, 4.0)
    for i in range(n):
        a, b = P[i], P[(i + 1) % n]
        if a[0] < 79 and b[0] < 93 and (a[1] < 12 or b[1] < 12) and not (a[0] > 100):
            wall("seawall", a, b, -1.4, G, S[i], S[i + 1], 4.0, 4.0)                     # seawall
            l, tx, ty, nx, ny = frame(a, b)
            wall("seawall", (a[0] + nx * 0.25, a[1] + ny * 0.25), (b[0] + nx * 0.25, b[1] + ny * 0.25), G, G + 0.3, 0, 1, 4.0, 4.0)
        else: wall("concrete", a, b, 2.2, G, S[i], S[i + 1], 4.0, 4.0)
    LAWN = [(48.3, -115.6), (62.0, -128.0), (76.0, -137.0), (90.0, -134.0), (140.0, -66.0), (140.0, -20.0), (117.0, -26.5)]
    flat("lawn", ccw(LAWN), G + 0.06, True, 6.0)
    # rail along the seawall + lamps + palms
    sea = [(-70, -30), (-46.5, -49.7), (39.0, -116.0), (62.0, -136.0), (78.0, -146.0)]
    for (a, b) in zip(sea[:-1], sea[1:]):
        l, tx, ty, nx, ny = frame(a, b); nx, ny = -nx, -ny                                  # a->b is CCW travel: outward = right; shoreline is outward
        nx, ny = -nx, -ny
        k = int(l // 3.0)
        for j in range(k + 1):
            u = l * j / max(1, k); x, y = a[0] + tx * u + nx * 0.45, a[1] + ty * u + ny * 0.45
            rod("metal", (x, y, G + 0.3), (x, y, G + 1.15), 0.035, 4)
        quad_to("metal", [(a[0] + nx * .45, a[1] + ny * .45, G + 1.1), (b[0] + nx * .45, b[1] + ny * .45, G + 1.1), (b[0] + nx * .45, b[1] + ny * .45, G + 1.16), (a[0] + nx * .45, a[1] + ny * .45, G + 1.16)], (nx, ny, 0), [(0, 0)] * 4)
        quad_to("rail", [(a[0] + nx * .45, a[1] + ny * .45, G + 0.35), (b[0] + nx * .45, b[1] + ny * .45, G + 0.35), (b[0] + nx * .45, b[1] + ny * .45, G + 1.1), (a[0] + nx * .45, a[1] + ny * .45, G + 1.1)], (nx, ny, 0), [(0, 0)] * 4)
        quad_to("rail", [(a[0] + nx * .45, a[1] + ny * .45, G + 0.35), (b[0] + nx * .45, b[1] + ny * .45, G + 0.35), (b[0] + nx * .45, b[1] + ny * .45, G + 1.1), (a[0] + nx * .45, a[1] + ny * .45, G + 1.1)], (-nx, -ny, 0), [(0, 0)] * 4)
        for j in range(int(l // 22.0) + 1):
            u = 4.0 + 22.0 * j
            if u > l: break
            x, y = a[0] + tx * u + nx * -2.0, a[1] + ty * u + ny * -2.0
            rod("metal", (x, y, G), (x, y, G + 5.0), 0.07, 5); box("white", x, y, 0, 0.3, 0.12, G + 5.0, G + 5.25)
            palm((a[0] + tx * (u + 11.0) - nx * 2.5, a[1] + ty * (u + 11.0) - ny * 2.5), 7.0 + 2.5 * hs(j, 5), j * 7 + 3) if u + 11.0 < l else None
    # lawn palms and trees
    k = 0
    for x in range(52, 140, 14):
        for y in (-120, -90, -60):
            px, py = x + 6 * (hs(x, y) - 0.5), y + 6 * (hs(y, x) - 0.5) + (x - 52) * 0.5
            if (px - 76) * 0.6 + (py + 137) * 0.79 > -2 and py < -22: palm((px, py), 6.5 + 3 * hs(x, y, 4), x * 3 + y); k += 1
    # planting bed along the podium SW face and a lawn wedge, hedge boxes
    a, b2 = Q[3], Q[0]; l, tx, ty, _, _ = frame(a, b2); sw = to_world(ty, -tx)
    pa = to_world(*a); pb = to_world(*b2)
    bed = [(pa[0] + sw[0] * 0.2, pa[1] + sw[1] * 0.2), (pb[0] + sw[0] * 0.2, pb[1] + sw[1] * 0.2), (pb[0] + sw[0] * 2.6, pb[1] + sw[1] * 2.6), (pa[0] + sw[0] * 2.6, pa[1] + sw[1] * 2.6)]
    flat("lawn", ccw(bed), G + 0.05, True, 3.0)
    # steps in front of the podium SW face: a paved plaza strip and bollards
    for u in range(0, 108, 9):
        a, b = Q[3], Q[0]; l, tx, ty, nx, ny = frame(a, b); nx, ny = -nx, -ny
        x, y = to_world(a[0] + tx * u, a[1] + ty * u); wx, wy = to_world(tx, ty)
        px, py = x - wy * -1.0 * 0 + 0.0, y
    # planters at the podium base
    for u in range(6, 104, 14):
        a, b = Q[3], Q[0]; l, tx, ty, _, _ = frame(a, b); x, y = to_world(a[0] + tx * u, a[1] + ty * u); dx, dy = to_world(ty, -tx)
        cx, cy = x - dx * -1.5, y - dy * -1.5
        prism("concrete", [(cx - 1.0, cy - 1.0), (cx + 1.0, cy - 1.0), (cx + 1.0, cy + 1.0), (cx - 1.0, cy + 1.0)], G, G + 0.7, top=False)
        flat("lawn", [(cx - 0.9, cy - 0.9), (cx + 0.9, cy - 0.9), (cx + 0.9, cy + 0.9), (cx - 0.9, cy + 0.9)], G + 0.7, True)

def palm(p, h, seed):
    x, y = p; lean = (0.6 * (hs(seed, 1) - 0.5), 0.6 * (hs(seed, 2) - 0.5)); n = 8; r0, r1 = 0.28, 0.17; zb = G
    pts = lambda z, r, ph=0: [(x + lean[0] * (z / h) ** 2 * 2 + r * math.cos(2 * math.pi * k / n + ph), y + lean[1] * (z / h) ** 2 * 2 + r * math.sin(2 * math.pi * k / n + ph), zb + z) for k in range(n)]
    zs = [0.0, h * 0.35, h * 0.7, h]; rs = [r0, (r0 + r1) / 2 + 0.03, r1 + 0.02, r1]
    for a in range(3):
        A_, B_ = pts(zs[a], rs[a]), pts(zs[a + 1], rs[a + 1])
        for k in range(n):
            mid = (math.cos(2 * math.pi * (k + .5) / n), math.sin(2 * math.pi * (k + .5) / n), 0.0)
            quad_to("bark", [A_[k], A_[(k + 1) % n], B_[(k + 1) % n], B_[k]], mid, [(k / n, zs[a] / 4), ((k + 1) / n, zs[a] / 4), ((k + 1) / n, zs[a + 1] / 4), (k / n, zs[a + 1] / 4)])
    top = (x + lean[0] * 2, y + lean[1] * 2, zb + h)
    for f in range(11):
        ang = 2 * math.pi * f / 11 + hs(seed, f) * 0.5; ln = 3.0 + 1.0 * hs(seed, f + 20); dr = (math.cos(ang), math.sin(ang)); pr = (-dr[1], dr[0]); w = 0.5; prev = None
        for s in range(7):
            u = s / 6.0; c = (top[0] + dr[0] * ln * u, top[1] + dr[1] * ln * u, top[2] + 0.9 * math.sin(math.pi * min(u * 1.1, 1.0) * 0.6) - 1.7 * u * u * u - 0.05)
            ww = w * (math.sin(math.pi * min(u + 0.12, 1.0)) ** 0.8); cur = (c[0] - pr[0] * ww, c[1] - pr[1] * ww, c[2]), (c[0] + pr[0] * ww, c[1] + pr[1] * ww, c[2])
            if prev:
                quad_to("frond", [prev[0], prev[1], cur[1], cur[0]], (0, 0, 1), [(0, (s - 1) / 6), (1, (s - 1) / 6), (1, s / 6), (0, s / 6)])
                quad_to("frond", [(prev[0][0], prev[0][1], prev[0][2] - 0.02), (prev[1][0], prev[1][1], prev[1][2] - 0.02), (cur[1][0], cur[1][1], cur[1][2] - 0.02), (cur[0][0], cur[0][1], cur[0][2] - 0.02)], (0, 0, -1), [(0, (s - 1) / 6), (1, (s - 1) / 6), (1, s / 6), (0, s / 6)])
            prev = cur

# ---- sign (extruded text) ------------------------------------------------------------------------------------------------------------------
def text_obj(name, body, size, pos_tower, key):
    """Text standing on the SE face (edge 0 of the tower) reading toward the bay; pos_tower = (x, y, z) in the tower frame."""
    cu = bpy.data.curves.new(name, "FONT"); cu.body = body; cu.size = size; cu.extrude = 0.18; cu.align_x = "CENTER"; cu.align_y = "CENTER"
    ob = bpy.data.objects.new(name, cu); bpy.context.scene.collection.objects.link(ob)
    wx, wy = to_world(pos_tower[0], pos_tower[1])
    ob.location = (wx, wy, pos_tower[2]); ob.rotation_euler = (math.pi / 2, 0, math.radians(48))
    bpy.context.view_layer.objects.active = ob; ob.select_set(True); bpy.ops.object.convert(target="MESH")
    me = ob.data; me.materials.append(MATS[key]()); return ob

def logo(name, pos_tower, r):
    wx, wy = to_world(pos_tower[0], pos_tower[1])
    bpy.ops.mesh.primitive_cylinder_add(vertices=40, radius=r, depth=0.3, location=(wx, wy, pos_tower[2]), rotation=(math.pi / 2, 0, math.radians(48)))
    ob = bpy.context.active_object; ob.name = name; ob.data.materials.append(MATS["navy"]()); return ob

# ---- build ---------------------------------------------------------------------------------------------------------------------------------
tower(); podium(); garage(); ground()
objs = []
for key, m in _meshes.items():
    bm = m.bm
    for f in bm.faces: f.smooth = True
    for e in bm.edges: e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(34))
    me = bpy.data.meshes.new("hb_" + key); bm.to_mesh(me); bm.free(); me.materials.append(MATS[key]())
    ob = bpy.data.objects.new("hb_" + key, me); bpy.context.scene.collection.objects.link(ob); objs.append(ob)
    if key in ("concrete", "white", "metal", "dark", "frame"):
        bv = ob.modifiers.new("bevel", "BEVEL"); bv.width = 0.03; bv.segments = 2; bv.limit_method = "ANGLE"; bv.angle_limit = math.radians(35)
    print("MESH", key, len(me.polygons), "faces")
# sign on the long SE face (edge 0 of the tower outline, y = -16.6 -> -13.2): "Hilton" at the west end, round logo at the east end
objs.append(text_obj("hb_sign_text", "Hilton", 4.2, (22.0, -16.6 + (22.0 + 12.9) * 0.0531 - 0.62, 114.0), "navy"))
lg = logo("hb_logo", (47.0, -16.6 + (47.0 + 12.9) * 0.0531 - 0.6, 114.0), 2.7); lg.location = (lg.location[0] - 0.0, lg.location[1], lg.location[2]); objs.append(lg)
objs.append(text_obj("hb_logo_h", "H", 4.0, (47.0, -16.6 + (47.0 + 12.9) * 0.0531 - 0.8, 114.0 - 0.1), "signw"))

blend = os.path.join(HERE, "hilton_bayfront_master.blend")
export(ID, A, REPLACES, objs, blend)

if "nopreview" not in sys.argv:
    os.makedirs(SCR, exist_ok=True)
    for name, cam, look, lh, lens in (("sw100", (-60, -160), (0, -60), 40.0, 24), ("se100", (30, -200), (30, -80), 40.0, 24),
                                       ("sw300", (-220, -320), (0, -40), 45.0, 30), ("se_far", (150, -330), (30, -60), 50.0, 30), ("east", (160, -120), (20, -50), 40.0, 22)):
        preview(A, A.latlon(*cam), A.latlon(*look), os.path.join(SCR, "prev_%s.png" % name), cam_h=3.0, look_h=lh, lens=lens)
