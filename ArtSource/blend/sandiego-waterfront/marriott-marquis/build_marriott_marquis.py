"""Marriott Marquis San Diego Marina: twin 25-floor crescent towers, podium, pool terrace, meeting hall. Run:
D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P build_marriott_marquis.py [-- nopreview]
Real-metre model (X east, Y north, Z up, origin = anchor between the towers, Z = 0 the bay water line). Registration and plans come from the old
procedural hero (Tools/VenueBake/sandiego_heroes/marriott.py): circle-fit OSM tower outlines."""
import sys, os, math
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE)); sys.path.insert(0, HERE)
from sd_common import *
import bpy, bmesh
from mathutils import Vector, Matrix, geometry
import make_textures

ID = "marriott-marquis"
SCR = r"C:\Users\Grant\AppData\Local\Temp\claude\s\039730148563\scratchpad\blendassets\marriott-marquis"
A = Anchor(32.7081, -117.165403)
REPLACES = ["Marriott Marquis North Tower", "Marriott Marquis South Tower", "Marriott Marquis Meeting Hall"]
if not os.path.exists(os.path.join(make_textures.TEX, "curtain_glass.png")) or "--retex" in sys.argv: make_textures.make_all()

# ---- materials ----------------------------------------------------------------------------------------------------------------------
_mats = {}
def mat(name, tex=None, rgb=None, rough=0.7, metal=0.0, emit=None):
    if name in _mats: return _mats[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    if tex:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(os.path.join(make_textures.TEX, tex + ".png"), check_existing=True)
        t.image.colorspace_settings.name = "sRGB"; t.interpolation = "Linear"
        nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    else:
        b.inputs["Base Color"].default_value = tuple((c / 255.0) ** 2.2 for c in rgb) + (1,)
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if emit:
        b.inputs["Emission Color"].default_value = tuple((c / 255.0) ** 2.2 for c in emit[0]) + (1,); b.inputs["Emission Strength"].default_value = emit[1]
    _mats[name] = m; return m

MATS = {
    "curtain": lambda: mat("mq_curtain_glass", "curtain_glass", rough=0.10, metal=0.55),
    "mirror":  lambda: mat("mq_mirror_glass", "mirror_glass", rough=0.06, metal=0.65),
    "crown":   lambda: mat("mq_crown_glass", "crown_glass", rough=0.06, metal=0.65),
    "lobby":   lambda: mat("mq_lobby_glass", "lobby_glass", rough=0.12, metal=0.4),
    "rail":    lambda: mat("mq_rail_glass", rgb=(52, 84, 108), rough=0.08, metal=0.5),
    "concrete": lambda: mat("mq_concrete", "concrete_pale", rough=0.8),
    "red":     lambda: mat("mq_trim_red", rgb=(128, 42, 34), rough=0.55),
    "metal":   lambda: mat("mq_metal", rgb=(150, 154, 158), rough=0.35, metal=0.85),
    "roof":    lambda: mat("mq_roof", "roof_dark", rough=0.9),
    "deck":    lambda: mat("mq_deck", "deck_paver", rough=0.85),
    "pool":    lambda: mat("mq_pool", rgb=(44, 150, 176), rough=0.05),
    "bark":    lambda: mat("mq_bark", "bark", rough=0.9),
    "frond":   lambda: mat("mq_frond", "frond", rough=0.6),
    "sign":    lambda: mat("mq_sign_red", rgb=(196, 30, 30), rough=0.4, emit=((255, 40, 30), 0.6)),
    "glow":    lambda: mat("mq_crown_glow", rgb=(215, 220, 228), rough=0.4, emit=((255, 238, 205), 1.6)),
    "darkmetal": lambda: mat("mq_darkmetal", rgb=(40, 42, 46), rough=0.5, metal=0.6),
}

# ---- mesh accumulator (shared vertices, per-loop UVs, auto smooth by angle) ---------------------------------------------------------------
class M:
    xf = staticmethod(lambda p: p)
    def __init__(s, key):
        s.key = key; s.bm = bmesh.new(); s.uvl = s.bm.loops.layers.uv.new("UVMap"); s.cache = {}
    def vert(s, p):
        p = M.xf(p); k = (round(p[0], 3), round(p[1], 3), round(p[2], 3))
        v = s.cache.get(k)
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
    """Quad (or any convex polygon) wound so its normal faces `out` (3-vector)."""
    n = cross(sub(pts[1], pts[0]), sub(pts[2], pts[0]))
    if dot(n, out) < 0: pts = pts[::-1]; uvs = uvs[::-1]
    MK(key).face(pts, uvs)

def wall(key, a, b, z0, z1, s0, s1, tu, tv, vz0=0.0, out=None):
    """Vertical wall a->b (2D points), ring-outward = right of travel unless `out`. U from arc length s0..s1 / tu, V = (z - vz0) / tv."""
    dx, dy = b[0] - a[0], b[1] - a[1]
    out = out or (dy, -dx, 0.0)
    quad_to(key, [(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], out,
            [(s0 / tu, (z0 - vz0) / tv), (s1 / tu, (z0 - vz0) / tv), (s1 / tu, (z1 - vz0) / tv), (s0 / tu, (z1 - vz0) / tv)])

def flat(key, pts2, z, up, tile=4.0):
    """Horizontal polygon (concave ok), box-projected UV in metres / tile."""
    ps = [(p[0], p[1]) for p in pts2]
    for t in geometry.tessellate_polygon([[Vector((p[0], p[1], 0)) for p in ps]]):
        q = [ps[i] for i in t]
        quad_to(key, [(p[0], p[1], z) for p in q], (0, 0, 1.0 if up else -1.0), [(p[0] / tile, p[1] / tile) for p in q])

def area(r): return 0.5 * sum(r[i][0] * r[(i + 1) % len(r)][1] - r[(i + 1) % len(r)][0] * r[i][1] for i in range(len(r)))
def ccw(r): return list(r) if area(r) > 0 else list(reversed(r))

def offset(ring, d):
    """Mitred outward offset of a CCW ring."""
    out = []; n = len(ring)
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        e1 = (p1[0] - p0[0], p1[1] - p0[1]); e2 = (p2[0] - p1[0], p2[1] - p1[1])
        l1 = math.hypot(*e1) or 1; l2 = math.hypot(*e2) or 1
        n1 = (e1[1] / l1, -e1[0] / l1); n2 = (e2[1] / l2, -e2[0] / l2)
        m = (n1[0] + n2[0], n1[1] + n2[1]); l = math.hypot(*m)
        m = (m[0] / l, m[1] / l) if l > 1e-6 else n1
        k = d / max(0.35, m[0] * n1[0] + m[1] * n1[1])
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
    for i in range(len(ring)):
        wall(key, ring[i], ring[(i + 1) % len(ring)], z0, z1, s[i], s[i + 1], tile, tile)
    if top: flat(roofkey or key, ring, z1, True, tile)
    if bottom: flat(key, ring, z0, False, tile)

def box(key, cx, cy, ang, hx, hy, z0, z1, tile=4.0, top=True):
    ca, sa = math.cos(ang), math.sin(ang)
    P = [(cx + ca * x - sa * y, cy + sa * x + ca * y) for x, y in ((-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy))]
    prism(key, P, z0, z1, tile, top)

def rod(key, a, b, r, n=6):
    """Thin round rod between 3D points (mast, rail post)."""
    ax = Vector(sub(b, a)); L = ax.length; ax.normalize()
    t = Vector((1, 0, 0)) if abs(ax.x) < 0.9 else Vector((0, 1, 0)); u = ax.cross(t).normalized(); v = ax.cross(u).normalized()
    ring = [[Vector(p) + (u * math.cos(2 * math.pi * k / n) + v * math.sin(2 * math.pi * k / n)) * r for p in (a, b)] for k in range(n)]
    for k in range(n):
        p0, p1 = ring[k], ring[(k + 1) % n]; mid = (u * math.cos(2 * math.pi * (k + .5) / n) + v * math.sin(2 * math.pi * (k + .5) / n))
        quad_to(key, [tuple(p0[0]), tuple(p1[0]), tuple(p1[1]), tuple(p0[1])], tuple(mid), [(0, 0), (1, 0), (1, 1), (0, 1)])

# ---- plans (hero-local metres: x along heading, y to its left; +y = marina side for both towers) ---------------------------------------------
def arc(cx, cy, r, a0, a1, n): return [(cx + r * math.cos(a0 + (a1 - a0) * k / n), cy + r * math.sin(a0 + (a1 - a0) * k / n)) for k in range(n + 1)]
def yat(cx, cy, r, x, sign): return cy + sign * math.sqrt(max(r * r - (x - cx) ** 2, 0.0))

def north_ring():
    R, C, xe = 54.9, 38.2, 37.5; a = math.asin(xe / R); n = 38
    return arc(0.0, -C, R, math.pi / 2 - a, math.pi / 2 + a, n) + arc(0.0, C, R, -math.pi / 2 - a, -math.pi / 2 + a, n)

def south_ring():
    cx, ci, ri, co, ro = -0.8, 63.3, 58.6, 65.2, 79.4; pts = []
    xs = [-46.0 + 92.0 * k / 46 for k in range(47)]
    for i, x in enumerate(xs):
        if -11.1 < x < 11.6: continue
        pts.append((x, yat(cx, co, ro, x, -1)))
        if x < -11.1 and xs[i + 1] > -11.1: pts += [(-11.1, yat(cx, co, ro, -11.1, -1)), (-11.1, -14.9), (11.6, -14.9), (11.6, yat(cx, co, ro, 11.6, -1))]
    pts += [(47.1, 2.0), (47.0, 3.8), (43.4, 8.1), (39.7, 11.1), (36.6, 13.2)]
    pts += [(x, yat(cx, ci, ri, x, -1)) for x in (33.0 - 66.0 * k / 32 for k in range(33))]
    pts += [(-38.3, 11.5), (-43.6, 6.8), (-47.3, 2.6), (-47.2, 0.9)]
    return pts

TOWERS = {
    "N": dict(lat=32.708344, lon=-117.165793, head=253.0, ring=north_ring, end=31.0, kx=46.0, ky=26.5, seed=1, north=True,
              pod=[(37.0, -1.0), (46.0, -8.4), (46.0, -26.5), (-42.4, -26.5), (-45.7, -14.4), (-46.0, -12.6), (-46.0, 18.9), (-43.5, 15.4), (-39.2, 10.7), (-34.2, 6.2), (-34.5, 0.5)]),
    "S": dict(lat=32.707844, lon=-117.165013, head=0.0, ring=south_ring, end=33.0, kx=55.0, ky=25.0, seed=2, north=False,
              pod=[(-55.0, -25.0), (55.0, -25.0), (55.0, 25.0), (52.1, 25.0), (49.6, 21.5), (48.1, 19.9), (45.3, 16.9), (48.3, 13.5), (42.0, 5.0)] +
                  [(x, yat(-0.8, 65.2, 71.0, x, -1)) for x in (40.0, 30.0, 20.0, 10.0, 0.0, -10.0, -20.0, -30.0, -40.0)] + [(-41.0, -1.5), (-55.0, -19.9)]),
}
H = 110.0                 # roof height above the tower's ground
ZB = 10.5                 # lobby top / first floor slab
NF = 25
PITCH = (H - 5.5 - ZB) / NF
ZC = ZB + NF * PITCH      # crown band bottom
G = {"N": 3.4, "S": 3.4}  # ground heights (DEM near the towers is 3.4-4.4; the OSM podium is baked 7-8 in places)

def make_xf(t, g):
    ox, oy = A.xy(t["lat"], t["lon"]); th = math.radians(t["head"])
    c, s_ = math.sin(th), math.cos(th)     # x axis = (sin, cos) = compass bearing; y (left) = (-cos, sin)
    return lambda p: (ox + p[0] * c - p[1] * s_, oy + p[0] * s_ + p[1] * c, g + p[2])

# ---- tower --------------------------------------------------------------------------------------------------------------------------------
def tower(tk):
    t = TOWERS[tk]; M.xf = make_xf(t, G[tk])
    ring = ccw(t["ring"]()); n = len(ring); north = t["north"]; END = t["end"]; lim = END - 0.4
    S = arclen(ring); O1 = offset(ring, -1.1); OS = offset(ring, -0.12); OR = offset(ring, -0.2); OC = offset(ring, 0.38)
    kind = []
    for i in range(n):
        p, q = ring[i], ring[(i + 1) % n]; dx, dy = q[0] - p[0], q[1] - p[1]; l = math.hypot(dx, dy); mx = (p[0] + q[0]) / 2
        bal = abs(dx / l) > 0.25 and abs(mx) < lim and not (not north and -11.3 < mx < 11.8)
        kind.append("bal" if bal else "end")
    print(tk, "ring pts", n, "bal edges", kind.count("bal"))
    # lobby glazing, full ring behind the columns
    for i in range(n):
        j = (i + 1) % n
        wall("lobby", O1[i], O1[j], -3.0, ZB - 0.45, S[i], S[i + 1], 4.0, 4.5, 0.0)
    # recessed curtain glass on the balcony faces, flush mirror panels on the ends / core bay
    for i in range(n):
        j = (i + 1) % n
        if north and abs(ring[i][0]) > 36.5 and abs(ring[j][0]) > 36.5:      # the blunt tips of the lens: the red edge stripe in the photos
            for k in range(NF):
                zf = ZB + k * PITCH
                wall("mirror", ring[i], ring[j], zf, zf + PITCH, S[i], S[i + 1], 6.0, PITCH, zf)
            mx_, my_ = (ring[i][0] + ring[j][0]) / 2, (ring[i][1] + ring[j][1]) / 2; ux_, uy_ = ring[j][0] - ring[i][0], ring[j][1] - ring[i][1]; ul = math.hypot(ux_, uy_) or 1
            nx_, ny_ = uy_ / ul * 0.05, -ux_ / ul * 0.05
            e0 = (mx_ - ux_ / ul * 0.5 + nx_, my_ - uy_ / ul * 0.5 + ny_); e1 = (mx_ + ux_ / ul * 0.5 + nx_, my_ + uy_ / ul * 0.5 + ny_)
            wall("red", e0, e1, ZB, ZC, 0, 1, 4.0, 4.0, out=(uy_, -ux_, 0.0))      # a 1 m red stripe up the middle of each blunt tip
            continue
        if kind[i] == "bal":
            for k in range(NF):
                zf = ZB + k * PITCH
                wall("curtain", O1[i], O1[j], zf, zf + PITCH, S[i], S[i + 1], 6.0, PITCH, zf)
        else:
            for k in range(NF):
                zf = ZB + k * PITCH
                wall("mirror", ring[i], ring[j], zf, zf + PITCH, S[i], S[i + 1], 6.0, PITCH, zf)
    # the step where an end panel stands proud of the recessed face
    for i in range(n):
        a, b = kind[i - 1], kind[i]
        if a == b: continue
        tang = (ring[(i + 1) % n][0] - ring[i][0], ring[(i + 1) % n][1] - ring[i][1]) if b == "bal" else (ring[i - 1][0] - ring[i][0], ring[i - 1][1] - ring[i][1])
        for k in range(NF):
            zf = ZB + k * PITCH
            quad_to("mirror", [(ring[i][0], ring[i][1], zf), (O1[i][0], O1[i][1], zf), (O1[i][0], O1[i][1], zf + PITCH), (ring[i][0], ring[i][1], zf + PITCH)], (tang[0], tang[1], 0.0), [(0, 0), (0.18, 0), (0.18, 1), (0, 1)])
    # poured balcony slabs with the red edge accent, glass guards and handrails, dividers
    for i in range(n):
        if kind[i] != "bal": continue
        j = (i + 1) % n
        for k in range(NF + 1):
            zf = ZB + k * PITCH; z0 = zf - 0.45
            ia, ib, oa, ob = O1[i], O1[j], OS[i], OS[j]
            quad_to("concrete", [(ia[0], ia[1], zf), (ib[0], ib[1], zf), (ob[0], ob[1], zf), (oa[0], oa[1], zf)], (0, 0, 1), [(ia[0] / 4, ia[1] / 4), (ib[0] / 4, ib[1] / 4), (ob[0] / 4, ob[1] / 4), (oa[0] / 4, oa[1] / 4)])
            quad_to("concrete", [(ia[0], ia[1], z0), (ib[0], ib[1], z0), (ob[0], ob[1], z0), (oa[0], oa[1], z0)], (0, 0, -1), [(ia[0] / 4, ia[1] / 4), (ib[0] / 4, ib[1] / 4), (ob[0] / 4, ob[1] / 4), (oa[0] / 4, oa[1] / 4)])
            wall("concrete", oa, ob, z0 + 0.1, zf, S[i], S[i + 1], 4.0, 4.0)
            wall("red", oa, ob, z0, z0 + 0.1, S[i], S[i + 1], 4.0, 1.0)
            if k < NF:
                ra, rb = OR[i], OR[j]
                wall("rail", ra, rb, zf, zf + 1.0, S[i], S[i + 1], 4.0, 4.0)
                wall("metal", ra, rb, zf + 1.0, zf + 1.07, S[i], S[i + 1], 4.0, 1.0)
    for i in range(n):          # divider fins (a stack every other chord, some floors skipped)
        if kind[i] != "bal" or kind[i - 1] != "bal" or i % 2: continue
        full = hs(i, 7, t["seed"]) < 0.4
        tx, ty = ring[i][0] - ring[i - 1][0], ring[i][1] - ring[i - 1][1]; l = math.hypot(tx, ty); tx, ty = tx / l, ty / l
        for k in range(NF):
            if not full and hs(i, k, t["seed"]) > 0.35: continue
            zf = ZB + k * PITCH; h_ = 2.4 if full else 1.9
            pi_, po_ = O1[i], OS[i]; w = 0.07
            A_ = (pi_[0] - ty * w, pi_[1] + tx * w); B_ = (po_[0] - ty * w, po_[1] + tx * w); C_ = (po_[0] + ty * w, po_[1] - tx * w); D_ = (pi_[0] + ty * w, pi_[1] - tx * w)
            for (u, v, o) in ((B_, C_, (tx, ty, 0)), (A_, B_, (-ty, tx, 0)), (C_, D_, (ty, -tx, 0))):
                wall("concrete", u, v, zf, zf + h_, 0, 0.2, 4.0, 4.0, out=o)
            quad_to("concrete", [(A_[0], A_[1], zf + h_), (B_[0], B_[1], zf + h_), (C_[0], C_[1], zf + h_), (D_[0], D_[1], zf + h_)], (0, 0, 1), [(0, 0), (1, 0), (1, 1), (0, 1)])
    # lobby columns, entrance canopy on the +y (marina) face, ground-floor string accents
    for i in range(n):
        if kind[i] != "bal" or i % 2: continue
        for z0, z1 in ((-0.4, 4.8), (5.3, ZB - 0.45)):
            tx, ty = ring[(i + 1) % n][0] - ring[i - 1][0], ring[(i + 1) % n][1] - ring[i - 1][1]; l = math.hypot(tx, ty); tx, ty = tx / l, ty / l
            nx, ny = ty, -tx; ci_, co_ = O1[i], offset(ring, -0.25)[i]; w = 0.3
            pts = [(ci_[0] - tx * w, ci_[1] - ty * w), (co_[0] - tx * w, co_[1] - ty * w), (co_[0] + tx * w, co_[1] + ty * w), (ci_[0] + tx * w, ci_[1] + ty * w)]
            wall("concrete", pts[1], pts[2], z0, z1, 0, 0.6, 4.0, 4.0, out=(nx, ny, 0)); wall("concrete", pts[0], pts[1], z0, z1, 0, 1, 4.0, 4.0, out=(-tx, -ty, 0)); wall("concrete", pts[2], pts[3], z0, z1, 0, 1, 4.0, 4.0, out=(tx, ty, 0))
    OP = offset(ring, 0.5)
    for i in range(n):
        j = (i + 1) % n
        if kind[i] != "bal": continue
        dx, dy = ring[j][0] - ring[i][0], ring[j][1] - ring[i][1]
        if dx / math.hypot(dx, dy) >= -0.25: continue          # marina face only (outward normal +y)
        ia, ib, oa, ob = O1[i], O1[j], OP[i], OP[j]; z0, z1 = 4.8, 5.3
        quad_to("concrete", [(ia[0], ia[1], z1), (ib[0], ib[1], z1), (ob[0], ob[1], z1), (oa[0], oa[1], z1)], (0, 0, 1), [(0, 0), (1, 0), (1, 1), (0, 1)])
        quad_to("concrete", [(ia[0], ia[1], z0), (ib[0], ib[1], z0), (ob[0], ob[1], z0), (oa[0], oa[1], z0)], (0, 0, -1), [(0, 0), (1, 0), (1, 1), (0, 1)])
        wall("concrete", oa, ob, z0, z1, S[i], S[i + 1], 4.0, 4.0)
    # crown: plain mirror band, glow strip, overhanging cornice, roof
    for i in range(n):
        j = (i + 1) % n
        wall("crown", ring[i], ring[j], ZC - 0.2, H - 1.2, S[i], S[i + 1], 6.0, H - 1.4 - ZC, ZC - 0.2)
        wall("glow", ring[i], ring[j], H - 1.2, H - 0.8, S[i], S[i + 1], 6.0, 0.4, H - 1.2)
        wall("concrete", OC[i], OC[j], H - 0.8, H, S[i], S[i + 1], 4.0, 4.0)
    flat("concrete", [OC[i] for i in range(n)], H - 0.8, False)       # cornice soffit
    flat("roof", offset(ring, 0.38), H, True)
    # parapet band on the roof edge
    for i in range(n):
        j = (i + 1) % n
        wall("concrete", offset(ring, 0.3)[i], offset(ring, 0.3)[j], H, H + 0.55, S[i], S[i + 1], 4.0, 4.0)
    # rooftop mechanical penthouse + plant, masts
    pr = offset(ring, -3.0)
    keep = lambda p: abs(p[0]) < (29.0 if north else 38.0)
    idx = [i for i in range(n) if keep(pr[i])]
    i0 = next(i for i in range(n) if not keep(pr[i]) and keep(pr[(i + 1) % n]))
    pen = [pr[(i0 + 1 + k) % n] for k in range(n) if keep(pr[(i0 + 1 + k) % n])]
    prism("concrete", pen, H, H + 3.5, 4.0, True, "roof")
    ps = arclen(pen)
    for i in range(len(pen)):
        a, b = pen[i], pen[(i + 1) % len(pen)]; dx, dy = b[0] - a[0], b[1] - a[1]
        if -dx / max(math.hypot(dx, dy), 1e-6) > 0.25 and math.hypot(dx, dy) > 0.3:
            wall("darkmetal", a, b, H + 1.0, H + 2.7, ps[i], ps[i + 1], 1.0, 1.0)
            wall("metal", a, b, H + 3.3, H + 3.5, ps[i], ps[i + 1], 1.0, 1.0)
    ymid = (lambda x: 0.0) if north else (lambda x: (yat(-0.8, 63.3, 58.6, x, -1) + yat(-0.8, 65.2, 79.4, x, -1)) / 2)
    tang = (lambda x: 0.0) if north else (lambda x: math.atan2(ymid(x + 1) - ymid(x - 1), 2.0))
    for x, hx, hy, hz, g in ((-9.0, 3.6, 3.0, 3.2, "concrete"), (13.0, 3.0, 2.4, 2.2, "concrete"), (-24.0, 2.6, 2.0, 1.6, "metal")):
        box(g, x, ymid(x), tang(x), hx, hy, H + 3.5, H + 3.5 + hz)
    for x in ((-19.0, -15.0) if north else (22.0, 27.0)):
        box("metal", x, ymid(x), tang(x), 1.7, 1.4, H + 3.5, H + 5.3); box("darkmetal", x, ymid(x), tang(x), 1.2, 0.9, H + 5.3, H + 5.8)
    for x in ((26.0,) if north else (30.0,)): rod("metal", (x, ymid(x), H + 3.5), (x, ymid(x), H + 17.0), 0.14)
    rod("metal", (-1.0, ymid(-1.0), H + 3.5), (-1.0, ymid(-1.0), H + 11.0), 0.12)
    # window-washing rig on the roof edge
    rx = 12.0; ey = max(p[1] for p in ring if abs(p[0] - rx) < 4.0) - 0.8
    box("darkmetal", rx, ey - 2.2, 0.0, 1.4, 1.0, H + 0.55, H + 2.3)
    rod("metal", (rx, ey - 2.2, H + 2.1), (rx, ey + 2.2, H + 2.9), 0.1)
    # sign: red "Marriott" on the crown, marina face, centre (North tower only, like the photos)
    if north: sign(0.0, yat(0.0, -38.2, 54.9, 0.0, 1) + 0.45, H - 5.6)
    podium(tk, t, ring)
    terrace(tk, t, ring)

def sign(x, y, z):
    cu = bpy.data.curves.new("mq_text", "FONT"); cu.body = "Marriott"; cu.size = 3.4; cu.extrude = 0.18; cu.align_x = "CENTER"; cu.align_y = "CENTER"
    ob = bpy.data.objects.new("mq_text", cu); bpy.context.scene.collection.objects.link(ob)
    bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    R = Matrix.Rotation(math.pi, 3, "Z") @ Matrix.Rotation(math.pi / 2, 3, "X")
    m = MK("sign")
    for p in me.polygons:
        pts = []
        for vi in p.vertices:
            v = R @ me.vertices[vi].co; pts.append((x + v.x, y + v.y, z + v.z))
        n = R @ p.normal
        quad_to("sign", pts, (n.x, n.y, n.z), [(0, 0)] * len(pts))
    bpy.data.objects.remove(ob); bpy.data.curves.remove(cu)

# ---- podium: 2-level plinth on the city side, arcade bays, deck guard ------------------------------------------------------------------------
def podium(tk, t, ring):
    pod = ccw(t["pod"]); kx, ky = t["kx"], t["ky"]; z1 = 9.0; n = len(pod); S = arclen(pod); inner = offset(ring, 1.0)
    inside = lambda p, r: sum(1 for i in range(len(r)) if (r[i][1] > p[1]) != (r[(i + 1) % len(r)][1] > p[1]) and p[0] < r[i][0] + (p[1] - r[i][1]) * (r[(i + 1) % len(r)][0] - r[i][0]) / (r[(i + 1) % len(r)][1] - r[i][1])) % 2 == 1
    for i in range(n):
        a, b = pod[i], pod[(i + 1) % n]
        wall("concrete", a, b, -3.5, z1 - 0.7, S[i], S[i + 1], 4.0, 4.0)
        # stone string course under the deck edge and the deck parapet
        L = math.hypot(b[0] - a[0], b[1] - a[1]); dx, dy = (b[0] - a[0]) / (L or 1), (b[1] - a[1]) / (L or 1)
    ring_c = offset(pod, 0.25); Sc = arclen(ring_c)
    for i in range(n):
        wall("concrete", ring_c[i], ring_c[(i + 1) % n], z1 - 0.7, z1 + 0.5, Sc[i], Sc[i + 1], 4.0, 4.0)
    flat("roof", ring_c, z1 + 0.5, True); flat("concrete", ring_c, z1 - 0.7, False)
    for i in range(n):
        a, b = pod[i], pod[(i + 1) % n]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if (abs(a[0]) > kx - 0.6 and abs(b[0]) > kx - 0.6 and abs(a[0] - b[0]) < 0.6) or (abs(a[1]) > ky - 0.6 and abs(b[1]) > ky - 0.6 and abs(a[1] - b[1]) < 0.6): continue
        if L < 6.0 or inside(((a[0] + b[0]) / 2, (a[1] + b[1]) / 2), inner): continue
        tx, ty = (b[0] - a[0]) / L, (b[1] - a[1]) / L; nx, ny = ty, -tx; z0, zt = 1.6, z1 - 2.0; nb = max(1, round(L / 5.2))
        P = lambda u, d: (a[0] + tx * u + nx * d, a[1] + ty * u + ny * d)
        g0, g1 = P(0, 0.05), P(L, 0.05)
        wall("lobby", g0, g1, z0, zt, 0, L, 4.0, 3.0, 0.0, out=(nx, ny, 0))
        for k in range(nb + 1):
            u = L * k / nb; u0, u1 = max(0.0, u - 0.45), min(L, u + 0.45)
            p0, p1, q0, q1 = P(u0, 0.05), P(u1, 0.05), P(u0, 0.55), P(u1, 0.55)
            wall("concrete", q0, q1, z0, zt, 0, 1, 4.0, 4.0, out=(nx, ny, 0)); wall("concrete", q1, p1, z0, zt, 0, 0.5, 4.0, 4.0, out=(tx, ty, 0)); wall("concrete", p0, q0, z0, zt, 0, 0.5, 4.0, 4.0, out=(-tx, -ty, 0))
        h0, h1 = P(0, 0.55), P(L, 0.55)       # header beam over the arcade
        wall("concrete", h0, h1, zt, zt + 0.5, 0, L, 4.0, 4.0, out=(nx, ny, 0))
        r0, r1 = P(0, -0.2), P(L, -0.2)       # glass deck guard
        wall("rail", r0, r1, z1 + 0.5, z1 + 1.5, 0, L, 4.0, 4.0, out=(nx, ny, 0)); wall("metal", r0, r1, z1 + 1.5, z1 + 1.57, 0, L, 4.0, 1.0, out=(nx, ny, 0))

def terrace(tk, t, ring):
    """Pool deck between the marina face and the keep-out edge: pavers, a raised crescent pool with coping, palms."""
    sel = [i for i in range(len(ring)) if (ring[(i + 1) % len(ring)][0] - ring[i][0]) < -0.25 * math.hypot(ring[(i + 1) % len(ring)][0] - ring[i][0], ring[(i + 1) % len(ring)][1] - ring[i][1]) and abs(ring[i][0]) < 29 and abs(ring[(i + 1) % len(ring)][0]) < 29]
    sel.sort(key=lambda i: ring[i][0])
    # contiguous run on the marina face, ordered by increasing x: the ring runs +x -> -x there, so walk it reversed
    run = [i for i in sel]
    pin = offset(ring, 0.0); p1 = offset(ring, 1.2); p2 = offset(ring, 9.0 if tk == "N" else 8.0)
    pts_in = [p1[i] for i in run] + [p1[(run[-1] + 1) % len(ring)]]; pts_out = [p2[i] for i in run] + [p2[(run[-1] + 1) % len(ring)]]
    outline = ccw(pts_in + pts_out[::-1])
    S = arclen(outline)
    for i in range(len(outline)):
        wall("concrete", outline[i], outline[(i + 1) % len(outline)], -2.5, 0.35, S[i], S[i + 1], 4.0, 4.0)
    flat("deck", outline, 0.35, True)
    # raised crescent pool: between offsets 3.4 and 6.4, |x| < 15
    q1 = offset(ring, 3.4); q2 = offset(ring, 6.4)
    rr = [i for i in run if abs(ring[i][0]) < 15 and abs(ring[(i + 1) % len(ring)][0]) < 15]
    if len(rr) > 2:
        pool = ccw([q1[i] for i in rr] + [q1[(rr[-1] + 1) % len(ring)]] + [q2[(rr[-1] + 1) % len(ring)]] + [q2[i] for i in reversed(rr)])
        cp = offset(pool, 0.45); Sp = arclen(cp)
        for i in range(len(cp)): wall("concrete", cp[i], cp[(i + 1) % len(cp)], 0.35, 0.95, Sp[i], Sp[i + 1], 4.0, 4.0)
        flat("concrete", cp, 0.95, True)
        flat("pool", pool, 0.72, True)
        sp_ = arclen(pool)
        for i in range(len(pool)): wall("concrete", pool[(i + 1) % len(pool)], pool[i], 0.72, 0.95, sp_[i], sp_[i + 1], 4.0, 4.0)   # inner lip (faces the water)
    # palms along the outer edge
    k = 0
    for idx in run[::3]:
        a, b = p2[idx], p2[(idx + 1) % len(ring)]
        palm(((a[0] + b[0]) / 2, (a[1] + b[1]) / 2), 6.5 + 2.0 * hs(idx, 3, 9), idx + k); k += 1

def palm(p, h, seed):
    x, y = p; lean = (0.6 * (hs(seed, 1) - 0.5), 0.6 * (hs(seed, 2) - 0.5)); n = 8; r0, r1 = 0.28, 0.17
    pts = lambda z, r, ph=0: [(x + lean[0] * (z / h) ** 2 * 2 + r * math.cos(2 * math.pi * k / n + ph), y + lean[1] * (z / h) ** 2 * 2 + r * math.sin(2 * math.pi * k / n + ph), 0.35 + z) for k in range(n)]
    zs = [0.0, h * 0.35, h * 0.7, h]; rs = [r0, (r0 + r1) / 2 + 0.03, r1 + 0.02, r1]
    for a in range(3):
        A_, B_ = pts(zs[a], rs[a]), pts(zs[a + 1], rs[a + 1])
        for k in range(n):
            mid = (math.cos(2 * math.pi * (k + .5) / n), math.sin(2 * math.pi * (k + .5) / n), 0.0)
            quad_to("bark", [A_[k], A_[(k + 1) % n], B_[(k + 1) % n], B_[k]], mid, [(k / n, zs[a] / 4), ((k + 1) / n, zs[a] / 4), ((k + 1) / n, zs[a + 1] / 4), (k / n, zs[a + 1] / 4)])
    top = (x + lean[0] * 2, y + lean[1] * 2, 0.35 + h)
    for f in range(11):
        ang = 2 * math.pi * f / 11 + hs(seed, f) * 0.5; ln = 3.0 + 1.0 * hs(seed, f + 20); dr = (math.cos(ang), math.sin(ang)); pr = (-dr[1], dr[0]); w = 0.5
        prev = None
        for s in range(7):
            u = s / 6.0
            c = (top[0] + dr[0] * ln * u, top[1] + dr[1] * ln * u, top[2] + 0.9 * math.sin(math.pi * min(u * 1.1, 1.0) * 0.6) - 1.7 * u * u * u - 0.05)
            ww = w * (math.sin(math.pi * min(u + 0.12, 1.0)) ** 0.8)
            cur = (c[0] - pr[0] * ww, c[1] - pr[1] * ww, c[2] - 0.0), (c[0] + pr[0] * ww, c[1] + pr[1] * ww, c[2])
            if prev:
                quad_to("frond", [prev[0], prev[1], cur[1], cur[0]], (0, 0, 1), [(0, (s - 1) / 6), (1, (s - 1) / 6), (1, s / 6), (0, s / 6)])
                quad_to("frond", [(prev[0][0], prev[0][1], prev[0][2] - 0.02), (prev[1][0], prev[1][1], prev[1][2] - 0.02), (cur[1][0], cur[1][1], cur[1][2] - 0.02), (cur[0][0], cur[0][1], cur[0][2] - 0.02)], (0, 0, -1), [(0, (s - 1) / 6), (1, (s - 1) / 6), (1, s / 6), (0, s / 6)])
            prev = cur

# ---- meeting hall (ballroom block, city side, 15 m, precast + glazed pre-function strip) ----------------------------------------------------
HALL = dict(lat=32.709137, lon=-117.1661, ring=[(-53.2, 10.3), (-40.7, 27.9), (-45.2, 31.4), (-43.2, 33.4), (-44.7, 33.9), (-31.6, 42.9), (-24.6, 46.4), (-16.6, 48.9), (-3.0, 49.9), (18.6, 43.4), (17.6, 40.9), (41.7, 24.3), (42.2, 18.3), (47.7, 19.3), (51.7, 5.8), (57.2, -1.8), (61.2, -5.3), (47.7, -6.8), (49.7, -31.9), (43.2, -39.4), (-57.2, -49.9), (-60.7, -48.9), (-61.2, -44.9), (-55.7, -43.9), (-56.7, -37.9), (-48.7, -28.9)], bay=205)

def hall():
    ox, oy = A.xy(HALL["lat"], HALL["lon"]); g = 3.4
    M.xf = lambda p: (ox + p[0], oy + p[1], g + p[2])
    ring = ccw(HALL["ring"]); n = len(ring); S = arclen(ring); Hh = 15.0
    bx, by = math.sin(math.radians(HALL["bay"])), math.cos(math.radians(HALL["bay"]))
    for i in range(n):
        a, b = ring[i], ring[(i + 1) % n]; L = math.hypot(b[0] - a[0], b[1] - a[1]); tx, ty = (b[0] - a[0]) / L, (b[1] - a[1]) / L; nx, ny = ty, -tx
        wall("concrete", a, b, -3.5, Hh - 0.9, S[i], S[i + 1], 4.0, 4.0)
        wall("concrete", offset(ring, 0.5)[i], offset(ring, 0.5)[(i + 1) % n], Hh - 0.9, Hh, S[i], S[i + 1], 4.0, 4.0)
        if L < 3.0 or nx * bx + ny * by < -0.2: continue
        P = lambda u, d: (a[0] + tx * u + nx * d, a[1] + ty * u + ny * d)
        wall("lobby", P(0.3, 0.05), P(L - 0.3, 0.05), 0.4, 7.0, 0, L, 4.0, 3.0, 0.0, out=(nx, ny, 0))
        wall("mirror", P(0.3, 0.05), P(L - 0.3, 0.05), 8.0, 12.8, 0, L, 6.0, 4.8, 8.0, out=(nx, ny, 0))
        for k in range(max(1, round(L / 9.0)) + 1):
            u = L * k / max(1, round(L / 9.0)); u0, u1 = max(0.0, u - 0.45), min(L, u + 0.45)
            p0, p1, q0, q1 = P(u0, 0.05), P(u1, 0.05), P(u0, 0.5), P(u1, 0.5)
            wall("concrete", q0, q1, 0.0, Hh - 0.9, 0, 1, 4.0, 4.0, out=(nx, ny, 0)); wall("concrete", q1, p1, 0.0, Hh - 0.9, 0, 0.5, 4.0, 4.0, out=(tx, ty, 0)); wall("concrete", p0, q0, 0.0, Hh - 0.9, 0, 0.5, 4.0, 4.0, out=(-tx, -ty, 0))
        wall("concrete", P(0, 0.6), P(L, 0.6), 7.0, 7.7, 0, L, 4.0, 4.0, out=(nx, ny, 0))
    flat("roof", offset(ring, 0.5), Hh, True)
    c = (sum(p[0] for p in ring) / n, sum(p[1] for p in ring) / n)
    for k, (dx_, dy_, hx, hy, hz) in enumerate(((-12, -14, 5, 3, 3.6), (14, -18, 4, 3, 2.8), (-28, -30, 3, 2.5, 2.2), (6, 6, 6, 3.5, 3.2))):
        box("metal" if k == 2 else "concrete", c[0] + dx_, c[1] + dy_, 0.0, hx, hy, Hh, Hh + hz)

# ---- build ---------------------------------------------------------------------------------------------------------------------------------
for tk in ("N", "S"): tower(tk)
hall()

objs = []
for key, m in _meshes.items():
    bm = m.bm
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]) if False else None
    for f in bm.faces: f.smooth = True
    for e in bm.edges:
        e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(34))
    me = bpy.data.meshes.new("mq_" + key); bm.to_mesh(me); bm.free()
    me.materials.append(MATS[key]())
    ob = bpy.data.objects.new("mq_" + key, me); bpy.context.scene.collection.objects.link(ob); objs.append(ob)
    if key in ("concrete", "metal", "red", "sign", "darkmetal"):
        bv = ob.modifiers.new("bevel", "BEVEL"); bv.width = 0.03; bv.segments = 2; bv.limit_method = "ANGLE"; bv.angle_limit = math.radians(35)
    print("MESH", key, len(me.polygons), "faces")

blend = os.path.join(HERE, "marriott_marquis_master.blend")
export(ID, A, REPLACES, objs, blend)

if "nopreview" not in sys.argv:
    os.makedirs(SCR, exist_ok=True)
    # NOTE sd_common.preview() pitches the camera the wrong way for look_h > cam_h (acos(d/L) instead of acos(-d/L)); mirror look_h around cam_h.
    for name, cam, look, lh, lens in (("near", (-100, -45), (-30, 20), 40.0, 20), ("mid", (-190, -125), (0, 15), 45.0, 24), ("wide", (-260, -200), (10, 20), 45.0, 28), ("sign", (-7, -69), (-36, 27), 100.0, 22)):
        preview(A, A.latlon(*cam), A.latlon(*look), os.path.join(SCR, "prev_%s.png" % name), cam_h=3.0, look_h=3.0 - (lh - 3.0), lens=lens)
