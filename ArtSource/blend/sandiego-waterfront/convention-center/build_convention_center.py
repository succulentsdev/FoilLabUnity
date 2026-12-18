"""San Diego Convention Center, bay side (id convention-center). Run:
D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P build_convention_center.py [-- nopreview] [--retex]
Real-metre model, X east, Y north, Z up, origin = hero anchor, Z = 0 = bay water line. Plans are the OSM-derived footprints of
Tools/VenueBake/sandiego_heroes/convention.py (hero-local frame: +x along bearing 123, +y landward), re-expressed with one transform."""
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE)); sys.path.insert(0, HERE)
from sd_common import *
import bpy, bmesh
from mathutils import Vector, geometry
import make_textures

ID = "convention-center"
SCR = r"C:\Users\Grant\AppData\Local\Temp\claude\s\039730148563\scratchpad\blendassets\convention-center"
A = Anchor(32.70626, -117.16194)
REPLACES = ["San Diego Convention Center"]
if not os.path.exists(os.path.join(make_textures.TEX, "teal_vault.png")) or "--retex" in sys.argv: make_textures.make_all()

# ---- materials ---------------------------------------------------------------------------------------------------------------------------
_mats = {}
def mat(name, tex=None, rgb=None, rough=0.7, metal=0.0, emit=None):
    if name in _mats: return _mats[name]
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    if tex:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(os.path.join(make_textures.TEX, tex + ".png"), check_existing=True)
        t.image.colorspace_settings.name = "sRGB"; nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    else: b.inputs["Base Color"].default_value = tuple((c / 255.0) ** 2.2 for c in rgb) + (1,)
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if emit: b.inputs["Emission Color"].default_value = tuple((c / 255.0) ** 2.2 for c in emit[0]) + (1,); b.inputs["Emission Strength"].default_value = emit[1]
    _mats[name] = m; return m

MATS = {
    "concrete": lambda: mat("cc_concrete", "concrete_cream", rough=0.82),
    "white":    lambda: mat("cc_white_concrete", "concrete_white", rough=0.7),
    "vault":    lambda: mat("cc_vault_glass", "teal_vault", rough=0.10, metal=0.5),
    "dark":     lambda: mat("cc_dark_glass", "dark_glass", rough=0.08, metal=0.55),
    "blue":     lambda: mat("cc_blue_panel", "blue_panel", rough=0.45, metal=0.1),
    "fabric":   lambda: mat("cc_fabric", "fabric", rough=0.85),
    "gravel":   lambda: mat("cc_roof_gravel", "roof_gravel", rough=0.95),
    "silver":   lambda: mat("cc_silver_roof", "silver_roof", rough=0.35, metal=0.7),
    "paver":    lambda: mat("cc_paver", "paver", rough=0.85),
    "foliage":  lambda: mat("cc_foliage", "foliage", rough=0.7),
    "ivy":      lambda: mat("cc_ivy", "ivy", rough=0.7),
    "bark":     lambda: mat("cc_bark", "bark", rough=0.9),
    "rail":     lambda: mat("cc_rail_glass", rgb=(70, 110, 120), rough=0.08, metal=0.5),
    "metal":    lambda: mat("cc_metal", rgb=(176, 180, 184), rough=0.35, metal=0.85),
    "darkmetal": lambda: mat("cc_darkmetal", rgb=(44, 46, 50), rough=0.5, metal=0.6),
}

# ---- mesh accumulator ----------------------------------------------------------------------------------------------------------------------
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
def norm(v):
    l = math.sqrt(dot(v, v)) or 1.0; return (v[0] / l, v[1] / l, v[2] / l)

def newell(pts):
    n = (0.0, 0.0, 0.0)
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n = (n[0] + (a[1] - b[1]) * (a[2] + b[2]), n[1] + (a[2] - b[2]) * (a[0] + b[0]), n[2] + (a[0] - b[0]) * (a[1] + b[1]))
    return n

def P(key, pts, out, tile=4.0, uv=None):
    """Polygon wound to face `out`; planar metre UVs (tile m per texture repeat): top-down for flat faces, (along, z) for walls."""
    n = newell(pts)
    if dot(n, out) < 0: pts = pts[::-1]; n = (-n[0], -n[1], -n[2])
    n = norm(n)
    if uv is None:
        if abs(n[2]) > 0.6: uv = [(p[0] / tile, p[1] / tile) for p in pts]
        else:
            t = norm((-n[1], n[0], 0.0)) if (n[0] or n[1]) else (1, 0, 0)
            uv = [(dot(p, t) / tile, p[2] / tile) for p in pts]
    MK(key).face(pts, uv)

def tess(key, ring2, z, up, tile=4.0):
    ps = [(p[0], p[1]) for p in ring2]
    for t in geometry.tessellate_polygon([[Vector((p[0], p[1], 0)) for p in ps]]):
        q = [ps[i] for i in t]; P(key, [(p[0], p[1], z) for p in q], (0, 0, 1.0 if up else -1.0), tile)

def area(r): return 0.5 * sum(r[i][0] * r[(i + 1) % len(r)][1] - r[(i + 1) % len(r)][0] * r[i][1] for i in range(len(r)))
def ccw(r): return list(r) if area(r) > 0 else list(reversed(r))

def offset(ring, d):
    """Mitred outward offset of a ring (any winding)."""
    ring = ccw(ring); out = []; n = len(ring)
    for i in range(n):
        p0, p1, p2 = ring[i - 1], ring[i], ring[(i + 1) % n]
        e1 = (p1[0] - p0[0], p1[1] - p0[1]); e2 = (p2[0] - p1[0], p2[1] - p1[1]); l1 = math.hypot(*e1) or 1; l2 = math.hypot(*e2) or 1
        n1 = (e1[1] / l1, -e1[0] / l1); n2 = (e2[1] / l2, -e2[0] / l2); m = (n1[0] + n2[0], n1[1] + n2[1]); l = math.hypot(*m)
        m = (m[0] / l, m[1] / l) if l > 1e-6 else n1; k = d / max(0.4, m[0] * n1[0] + m[1] * n1[1])
        out.append((p1[0] + m[0] * k, p1[1] + m[1] * k))
    return out

def offset_open(pts, d):
    """Offset of an open polyline to the right of travel."""
    out = []
    for i, p in enumerate(pts):
        if i == 0: e = (pts[1][0] - p[0], pts[1][1] - p[1]); l = math.hypot(*e); out.append((p[0] + e[1] / l * d, p[1] - e[0] / l * d)); continue
        if i == len(pts) - 1: e = (p[0] - pts[i - 1][0], p[1] - pts[i - 1][1]); l = math.hypot(*e); out.append((p[0] + e[1] / l * d, p[1] - e[0] / l * d)); continue
        e1 = (p[0] - pts[i - 1][0], p[1] - pts[i - 1][1]); e2 = (pts[i + 1][0] - p[0], pts[i + 1][1] - p[1]); l1 = math.hypot(*e1); l2 = math.hypot(*e2)
        n1 = (e1[1] / l1, -e1[0] / l1); n2 = (e2[1] / l2, -e2[0] / l2); m = (n1[0] + n2[0], n1[1] + n2[1]); l = math.hypot(*m); m = (m[0] / l, m[1] / l)
        k = d / max(0.4, m[0] * n1[0] + m[1] * n1[1]); out.append((p[0] + m[0] * k, p[1] + m[1] * k))
    return out

def inside(pt, ring):
    x, y = pt; c = False
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        if (a[1] > y) != (b[1] > y) and x < (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]) + a[0]: c = not c
    return c

def prism(key, ring, z0, z1, tile=4.0, top=True, roofkey=None, bottom=False):
    ring = ccw(ring)
    for i in range(len(ring)):
        a, b = ring[i], ring[(i + 1) % len(ring)]
        P(key, [(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], (b[1] - a[1], a[0] - b[0], 0.0), tile)
    if top: tess(roofkey or key, ring, z1, True, tile)
    if bottom: tess(key, ring, z0, False, tile)

def band(key, ring, z0, z1, d, tile=4.0):
    """A projecting band round a ring (outer face, top, underside)."""
    ring = ccw(ring); out = offset(ring, d)
    for i in range(len(ring)):
        j = (i + 1) % len(ring); a, b, A_, B_ = ring[i], ring[j], out[i], out[j]; nn = (b[1] - a[1], a[0] - b[0], 0.0)
        P(key, [(A_[0], A_[1], z0), (B_[0], B_[1], z0), (B_[0], B_[1], z1), (A_[0], A_[1], z1)], nn, tile)
        P(key, [(A_[0], A_[1], z1), (B_[0], B_[1], z1), (b[0], b[1], z1), (a[0], a[1], z1)], (0, 0, 1), tile)
        P(key, [(a[0], a[1], z0), (b[0], b[1], z0), (B_[0], B_[1], z0), (A_[0], A_[1], z0)], (0, 0, -1), tile)

def solid(key, bot, top, tile=4.0, bottom=False, topkey=None):
    """Convex-ish solid from a bottom polygon and a top polygon with the same vertex order."""
    n = len(bot); c = [sum(p[i] for p in bot + top) / (2 * n) for i in range(3)]
    def hint(pts): m = [sum(p[i] for p in pts) / len(pts) for i in range(3)]; return (m[0] - c[0], m[1] - c[1], m[2] - c[2])
    for i in range(n):
        j = (i + 1) % n; q = [bot[i], bot[j], top[j], top[i]]; P(key, q, hint(q), tile)
    P(topkey or key, list(top), hint(top), tile)
    if bottom: P(key, list(bot), hint(bot), tile)

def obox(key, cx, cy, ang, hx, hy, z0, z1, tile=4.0, top=True, bottom=False, topkey=None):
    ca, sa = math.cos(ang), math.sin(ang)
    pp = [(cx + ca * x - sa * y, cy + sa * x + ca * y) for x, y in ((-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy))]
    solid(key, [(p[0], p[1], z0) for p in pp], [(p[0], p[1], z1) for p in pp], tile, bottom, topkey)

def rod(key, a, b, r, n=6):
    ax = Vector(sub(b, a)); ax.normalize(); t = Vector((1, 0, 0)) if abs(ax.x) < 0.9 else Vector((0, 1, 0)); u = ax.cross(t).normalized(); v = ax.cross(u).normalized()
    ring = [[Vector(p) + (u * math.cos(2 * math.pi * k / n) + v * math.sin(2 * math.pi * k / n)) * r for p in (a, b)] for k in range(n)]
    for k in range(n):
        p0, p1 = ring[k], ring[(k + 1) % n]; mid = u * math.cos(2 * math.pi * (k + .5) / n) + v * math.sin(2 * math.pi * (k + .5) / n)
        P(key, [tuple(p0[0]), tuple(p1[0]), tuple(p1[1]), tuple(p0[1])], tuple(mid), 1.0, uv=[(0, 0), (1, 0), (1, 1), (0, 1)])

def hs(a, b, c=0):
    x = (a * 73856093) ^ (b * 19349663) ^ (c * 83492791); x = (x ^ (x >> 13)) * 1274126177 & 0xffffffff
    return ((x ^ (x >> 16)) & 0xffff) / 65536.0

# ---- frame -----------------------------------------------------------------------------------------------------------------------------------
G = 3.0          # ground height of the whole site (the mid DEM is a flat 2.8-3.4 m here)
ox0, oy0 = A.xy(32.706264, -117.161938); TH = math.radians(123.0); CC, SS = math.sin(TH), math.cos(TH)
M.xf = lambda p: (ox0 + p[0] * CC - p[1] * SS, oy0 + p[0] * SS + p[1] * CC, G + p[2])

ZT = 5.5         # concourse terrace (the bayfront plinth top)
ZV = 11.4        # vault crown
ZC = 12.6        # concourse roof / fascia top
ZN, ZS = 20.5, 16.0   # north hall roof, expansion hall parapet
PODIUM = [(-245, 109), (3, 104), (50, 101.3), (50, -38), (49, -55), (-17, -47), (-32, -44), (-71, -78), (-101, -78), (-114, -71), (-155, -71), (-199.5, -66.3), (-309, 44), (-281, 72), (-250, 86), (-245, 86)]
HALL_N = [(-245, 109), (3, 104), (50, 101.3), (50, -30), (-17, -26), (-17, 86), (-127, 86), (-127, -28), (-185, -52), (-288, 60), (-262, 78), (-245, 86)]
HALL_S = [(50, 101.3), (246, 90), (260, 71), (310, -4), (310, -21), (279, -63), (50, -38)]
BAYLINE = [(-306, 41), (-199.5, -66.3), (-155, -71), (-114, -71), (-101, -78), (-71, -78), (-32, -44), (-17, -47), (49, -55)]
TERR = 8.5       # terrace depth in front of the glass line

class Run:
    """A straight stretch of the bay front, travelled NW -> SE; u along it, d outward (toward the water); z up."""
    def __init__(s, p0, p1):
        s.p0 = p0; dx, dy = p1[0] - p0[0], p1[1] - p0[1]; s.L = math.hypot(dx, dy); s.t = (dx / s.L, dy / s.L); s.n = (s.t[1], -s.t[0])
    def xy(s, u, d): return (s.p0[0] + s.t[0] * u + s.n[0] * d, s.p0[1] + s.t[1] * u + s.n[1] * d)
    def pt(s, u, d, z): q = s.xy(u, d); return (q[0], q[1], z)
    def out(s, f=0.0, z=0.0): return (s.n[0] * f, s.n[1] * f, z)

def rsolid(key, r, u0, u1, d0, d1, z0, z1, tile=4.0, bottom=False, top=None):
    """Box in run coordinates."""
    bot = [r.pt(u0, d0, z0), r.pt(u1, d0, z0), r.pt(u1, d1, z0), r.pt(u0, d1, z0)]; tp = [r.pt(u0, d0, z1), r.pt(u1, d0, z1), r.pt(u1, d1, z1), r.pt(u0, d1, z1)]
    solid(key, bot, tp, tile, bottom, top)

# ---- 1. site: plinth, terrace, parapets -----------------------------------------------------------------------------------------------------
def site():
    prism("concrete", PODIUM, -3.5, ZC, 4.0, True, "gravel")
    band("concrete", PODIUM, ZC - 1.0, ZC + 0.55, 0.4)
    # parapet + roof-deck coping seen from below: handled by the band; terrace strip along the bay line
    inner = BAYLINE; outer = offset_open(BAYLINE, TERR)
    S = [0.0]
    for i in range(len(inner) - 1): S.append(S[-1] + math.hypot(inner[i + 1][0] - inner[i][0], inner[i + 1][1] - inner[i][1]))
    for i in range(len(inner) - 1):
        a, b, A_, B_ = inner[i], inner[i + 1], outer[i], outer[i + 1]; nn = (b[1] - a[1], a[0] - b[0], 0.0); nn = (nn[1] * 0 + (b[1] - a[1]), -(b[0] - a[0]), 0.0)
        # precast base wall (panelled), coping, paver deck
        P("concrete", [(A_[0], A_[1], -3.5), (B_[0], B_[1], -3.5), (B_[0], B_[1], ZT - 0.2), (A_[0], A_[1], ZT - 0.2)], nn, 4.0)
        # horizontal reveal bands in the wall
        for zz in (1.5, 3.2):
            P("concrete", [(A_[0], A_[1], zz), (B_[0], B_[1], zz), (B_[0], B_[1], zz + 0.14), (A_[0], A_[1], zz + 0.14)], nn, 4.0) if False else None
        C0 = offset_open(BAYLINE, TERR + 0.3)
        P("white", [(C0[i][0], C0[i][1], ZT - 0.2), (C0[i + 1][0], C0[i + 1][1], ZT - 0.2), (C0[i + 1][0], C0[i + 1][1], ZT + 0.28), (C0[i][0], C0[i][1], ZT + 0.28)], nn, 4.0)
        P("white", [(C0[i][0], C0[i][1], ZT + 0.28), (C0[i + 1][0], C0[i + 1][1], ZT + 0.28), (B_[0], B_[1], ZT + 0.28), (A_[0], A_[1], ZT + 0.28)], (0, 0, 1), 4.0)
        P("white", [(A_[0], A_[1], ZT - 0.2), (B_[0], B_[1], ZT - 0.2), (C0[i + 1][0], C0[i + 1][1], ZT - 0.2), (C0[i][0], C0[i][1], ZT - 0.2)], (0, 0, -1), 4.0)
        P("paver", [(a[0], a[1], ZT), (b[0], b[1], ZT), (B_[0], B_[1], ZT), (A_[0], A_[1], ZT)], (0, 0, 1), 3.0)
    # relief: a projecting seat ledge at the foot and a belt course, plus hanging ivy sheets on the wall
    for (zl, zh, dd) in ((-0.2, 1.0, 0.8), (3.1, 3.45, 0.3)):
        Cc = offset_open(BAYLINE, TERR + dd)
        for i in range(len(inner) - 1):
            a_, b_ = outer[i], outer[i + 1]; C_, D_ = Cc[i], Cc[i + 1]; nn = (b_[1] - a_[1], -(b_[0] - a_[0]), 0.0)
            P("white", [(C_[0], C_[1], zl), (D_[0], D_[1], zl), (D_[0], D_[1], zh), (C_[0], C_[1], zh)], nn, 4.0)
            P("white", [(C_[0], C_[1], zh), (D_[0], D_[1], zh), (b_[0], b_[1], zh), (a_[0], a_[1], zh)], (0, 0, 1), 4.0)
            P("white", [(a_[0], a_[1], zl), (b_[0], b_[1], zl), (D_[0], D_[1], zl), (C_[0], C_[1], zl)], (0, 0, -1), 4.0)
    rr = random.Random(7)
    Ci = offset_open(BAYLINE, TERR + 0.18)
    for i in range(len(inner) - 1):
        a_, b_ = Ci[i], Ci[i + 1]; L = math.hypot(b_[0] - a_[0], b_[1] - a_[1]); t = ((b_[0] - a_[0]) / L, (b_[1] - a_[1]) / L); nn = (t[1], -t[0], 0.0); u = rr.uniform(2, 8)
        while u + 4 < L - 1:
            wv = rr.uniform(5, 12); wv = min(wv, L - 1 - u)
            if (-140 < a_[0] + t[0] * u < -112) and a_[1] < -70 and a_[1] > -90: u += wv + 6; continue
            q0 = (a_[0] + t[0] * u, a_[1] + t[1] * u); q1 = (a_[0] + t[0] * (u + wv), a_[1] + t[1] * (u + wv)); zt = ZT - 0.3 - rr.uniform(0, 0.4); zb = zt - rr.uniform(1.4, 2.4)
            ns = max(2, int(wv / 1.4))
            for k in range(ns):      # ragged bottom edge: strips of random length
                s0, s1 = u + wv * k / ns, u + wv * (k + 1) / ns; ze = zt - rr.uniform(0.8, 2.6)
                r0 = (a_[0] + t[0] * s0, a_[1] + t[1] * s0); r1 = (a_[0] + t[0] * s1, a_[1] + t[1] * s1)
                P("ivy", [(r0[0], r0[1], ze), (r1[0], r1[1], ze), (r1[0], r1[1], zt), (r0[0], r0[1], zt)], nn, 2.0)
            u += wv + rr.uniform(8, 20)
    # end caps
    for k, sgn in ((0, -1), (len(inner) - 1, 1)):
        a, A_ = inner[k], outer[k]; e = (inner[1][0] - inner[0][0], inner[1][1] - inner[0][1]) if k == 0 else (inner[-1][0] - inner[-2][0], inner[-1][1] - inner[-2][1])
        l = math.hypot(*e); e = (e[0] / l * sgn, e[1] / l * sgn)
        P("concrete", [(a[0], a[1], -3.5), (A_[0], A_[1], -3.5), (A_[0], A_[1], ZT), (a[0], a[1], ZT)], (e[0], e[1], 0), 4.0)
    return inner, outer

def guard_rails(outer, gaps):
    """Glass guard on the terrace edge: posts every 2.4 m, glass panel, handrail."""
    for i in range(len(outer) - 1):
        a, b = outer[i], outer[i + 1]; L = math.hypot(b[0] - a[0], b[1] - a[1]); t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); nn = (t[1], -t[0], 0.0)
        m = max(1, int(round(L / 2.4)))
        for k in range(m):
            u0, u1 = L * k / m, L * (k + 1) / m; q0 = (a[0] + t[0] * u0, a[1] + t[1] * u0); q1 = (a[0] + t[0] * u1, a[1] + t[1] * u1)
            if any(g0 < q0[0] < g1 and g0 < q1[0] < g1 for g0, g1 in gaps) and a[1] > -85 and a[1] < -75 and abs(b[0] - a[0]) > 20: continue
            o = -0.35
            P("rail", [(q0[0] + nn[0] * o, q0[1] + nn[1] * o, ZT + 0.28), (q1[0] + nn[0] * o, q1[1] + nn[1] * o, ZT + 0.28), (q1[0] + nn[0] * o, q1[1] + nn[1] * o, ZT + 1.25), (q0[0] + nn[0] * o, q0[1] + nn[1] * o, ZT + 1.25)], nn, 1.0, uv=[(0, 0), (1, 0), (1, 1), (0, 1)])
            P("rail", [(q0[0] + nn[0] * o, q0[1] + nn[1] * o, ZT + 0.28), (q1[0] + nn[0] * o, q1[1] + nn[1] * o, ZT + 0.28), (q1[0] + nn[0] * o, q1[1] + nn[1] * o, ZT + 1.25), (q0[0] + nn[0] * o, q0[1] + nn[1] * o, ZT + 1.25)], (-nn[0], -nn[1], 0), 1.0, uv=[(0, 0), (1, 0), (1, 1), (0, 1)])
            obox("metal", q0[0] + nn[0] * o, q0[1] + nn[1] * o, math.atan2(t[1], t[0]), 0.045, 0.045, ZT + 0.28, ZT + 1.3, 1.0)
            ang = math.atan2(t[1], t[0]); cx, cy = (q0[0] + q1[0]) / 2 + nn[0] * o, (q0[1] + q1[1]) / 2 + nn[1] * o
            obox("metal", cx, cy, ang, (u1 - u0) / 2, 0.06, ZT + 1.25, ZT + 1.34, 1.0)

# ---- 2. the vaulted concourse + pylons on the bay front --------------------------------------------------------------------------------------
HZ = ZV - (ZT + 0.45)
def vprofile(N=8):
    """Quarter-ellipse (outward d, z): from the foot (d 4.5, z ZT+0.45) up to the crown (d 0, z ZV)."""
    return [(4.5 * math.cos(math.pi / 2 * k / N), ZT + 0.45 + HZ * math.sin(math.pi / 2 * k / N)) for k in range(N + 1)]

def vnormal(da, za, db, zb):
    l = math.hypot(db - da, zb - za); return (-(zb - za) / l, (db - da) / l)    # (d, z) outward normal of a segment going foot -> crown (d decreasing, z increasing)

def vaults(r, bays, vaultkey="vault", pylon=True):
    prof = vprofile(); w = r.L / bays; bounds = [w * k for k in range(bays + 1)]
    for b in range(bays):
        u0, u1 = bounds[b] + 0.45, bounds[b + 1] - 0.45
        # glazing: one strip per profile segment, planar metre UVs
        for (da, za), (db, zb) in zip(prof, prof[1:]):
            nd, nz = vnormal(da, za, db, zb); sl = math.hypot(db - da, zb - za)
            sa = sum(math.hypot(prof[i + 1][0] - prof[i][0], prof[i + 1][1] - prof[i][1]) for i in range(prof.index((da, za))))
            MK(vaultkey).face([r.pt(u0, da, za), r.pt(u1, da, za), r.pt(u1, db, zb), r.pt(u0, db, zb)] if False else [r.pt(u0, da, za), r.pt(u1, da, za), r.pt(u1, db, zb), r.pt(u0, db, zb)], [(0, 0)] * 4) if False else None
            pts = [r.pt(u0, da, za), r.pt(u1, da, za), r.pt(u1, db, zb), r.pt(u0, db, zb)]
            out = (r.n[0] * nd, r.n[1] * nd, nz)
            P(vaultkey, pts, out, uv=[((u0) / 5.0, sa / 5.0), (u1 / 5.0, sa / 5.0), (u1 / 5.0, (sa + sl) / 5.0), (u0 / 5.0, (sa + sl) / 5.0)])
        # glazing bars: ribs every ~2.6 m following the profile, standing 0.12 proud
        nr = max(3, int(round((u1 - u0) / 2.6)))
        for k in range(nr + 1):
            uc = u0 + (u1 - u0) * k / nr
            if k in (0, nr): continue
            for (da, za), (db, zb) in zip(prof, prof[1:]):
                nd, nz = vnormal(da, za, db, zb); h = 0.13; w2 = 0.07
                A0, B0 = (da + nd * h, za + nz * h), (db + nd * h, zb + nz * h)
                out = (r.n[0] * nd, r.n[1] * nd, nz)
                P("white", [r.pt(uc - w2, *A0[::1][:1], A0[1]), r.pt(uc + w2, A0[0], A0[1]), r.pt(uc + w2, B0[0], B0[1]), r.pt(uc - w2, B0[0], B0[1])], out, 2.0)
                for sg in (-1, 1):
                    P("white", [r.pt(uc + sg * w2, da, za), r.pt(uc + sg * w2, db, zb), r.pt(uc + sg * w2, B0[0], B0[1]), r.pt(uc + sg * w2, A0[0], A0[1])], (r.t[0] * sg, r.t[1] * sg, 0), 2.0)
        # horizontal bars at every other profile joint
        for j in range(1, len(prof) - 1, 2):
            d_, z_ = prof[j]; ndp = vnormal(*prof[j - 1], *prof[j]); h = 0.12
            seg0 = vnormal(*prof[j - 1], *prof[j]); seg1 = vnormal(*prof[j], *prof[j + 1]); nd = (seg0[0] + seg1[0]) / 2; nz = (seg0[1] + seg1[1]) / 2
            q = r.pt(u0, d_ + nd * h, z_ + nz * h); q2 = r.pt(u1, d_ + nd * h, z_ + nz * h)
            rod("white", q, q2, 0.06, 4)
        # curb at the foot, dark interior floor line
        rsolid("white", r, u0, u1, 4.35, 4.7, ZT, ZT + 0.5, 2.0)
    # bay dividers: solid fins (profile-shaped) between the bays, with a pale cap that follows the vault
    for b, u in enumerate(bounds):
        for sg in (-1, 1):
            uu = u + sg * 0.45
            if (b == 0 and sg == -1) or (b == bays and sg == 1): continue
            pts = [r.pt(uu, 4.7, ZT)] + [r.pt(uu, d_, z_) for d_, z_ in prof] + [r.pt(uu, 0.0, ZT)]
            P("white", pts, (r.t[0] * sg, r.t[1] * sg, 0), 4.0)
        if 0 < b < bays or True:
            for (da, za), (db, zb) in zip(prof, prof[1:]):
                nd, nz = vnormal(da, za, db, zb); out = (r.n[0] * nd, r.n[1] * nd, nz); h = 0.14
                P("white", [r.pt(u - 0.45, da + nd * h, za + nz * h), r.pt(u + 0.45, da + nd * h, za + nz * h), r.pt(u + 0.45, db + nd * h, zb + nz * h), r.pt(u - 0.45, db + nd * h, zb + nz * h)], out, 2.0)
    # fascia beam above the vault with a projecting cornice, and a soffit line under it
    rsolid("white", r, 0, r.L, -0.3, 1.1, ZV - 0.6, ZC + 0.2, 4.0, True)
    rsolid("white", r, 0, r.L, -0.3, 1.6, ZC - 0.35, ZC + 0.5, 4.0, True)
    return bounds

# pylon: a leaning blade (the signature pylons), lean toward the NW end of the building
def pylon(r, u, d, z0, z1, lean=24.0, w=3.7, th=1.55, taper=0.66):
    tn = math.tan(math.radians(lean)); sh = (z1 - z0) * tn
    def ring(z, s, k):
        return [r.pt(u + s + a * w * k / 2, d + b * th * k / 2, z) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    solid("white", ring(z0 + 0.8, 0.0, 1.0), ring(z1, -sh, taper))
    # inset panel down the bay-facing face and a knee at the top
    zm = z0 + 0.8
    for (za_, zb_) in ((z0 + 3.0, z1 - 2.0),):
        sa, sb = -(za_ - zm) * tn, -(zb_ - zm) * tn; ka, kb = 1.0 - (1 - taper) * (za_ - zm) / (z1 - zm), 1.0 - (1 - taper) * (zb_ - zm) / (z1 - zm)
        w_a, w_b = w * ka * 0.28, w * kb * 0.28; dd_a, dd_b = d + th * ka / 2 + 0.07, d + th * kb / 2 + 0.07
        P("concrete", [r.pt(u + sa - w_a, dd_a, za_), r.pt(u + sa + w_a, dd_a, za_), r.pt(u + sb + w_b, dd_b, zb_), r.pt(u + sb - w_b, dd_b, zb_)], r.out(1.0), 2.0)
    obox("concrete", *r.xy(u, d), math.atan2(r.t[1], r.t[0]), w * 0.62, th * 0.9, z0, z0 + 0.8)

# ---- 3. clerestory band + hall wall above the concourse roof -----------------------------------------------------------------------------------
def clerestory(rng):
    for a, b in (((-127, -28), (-185, -52)), ((-185, -52), (-288, 60)), ((50, -30), (-17, -26))):
        dx, dy = b[0] - a[0], b[1] - a[1]; L = math.hypot(dx, dy); tx, ty = dx / L, dy / L; nx, ny = ty, -tx
        if ny > 0.3 or (abs(ny) <= 0.3 and nx > 0): nx, ny = -nx, -ny
        m = max(2, int(round(L / 3.2))); z0, z1 = ZC + 0.9, ZC + 3.5
        for i in range(m):
            pa = (a[0] + tx * L * i / m, a[1] + ty * L * i / m); pb = (a[0] + tx * L * (i + 1) / m, a[1] + ty * L * (i + 1) / m)
            r = rng.random(); key = "blue" if r < 0.30 else ("dark" if r < 0.85 else "white")
            o = 0.05
            P(key, [(pa[0] + nx * o, pa[1] + ny * o, z0), (pb[0] + nx * o, pb[1] + ny * o, z0), (pb[0] + nx * o, pb[1] + ny * o, z1), (pa[0] + nx * o, pa[1] + ny * o, z1)], (nx, ny, 0), 3.2)
            # mullion fin
            obox("white", pa[0] + nx * 0.12, pa[1] + ny * 0.12, math.atan2(ty, tx), 0.07, 0.12, z0 - 0.1, z1 + 0.1, 1.0)
        for z, h in ((ZC + 0.5, 0.45), (z1, 0.7)):     # sill and head beams
            C0 = (a[0] + nx * 0.4, a[1] + ny * 0.4); C1 = (b[0] + nx * 0.4, b[1] + ny * 0.4)
            solid("white", [(a[0], a[1], z), (b[0], b[1], z), (C1[0], C1[1], z), (C0[0], C0[1], z)], [(a[0], a[1], z + h), (b[0], b[1], z + h), (C1[0], C1[1], z + h), (C0[0], C0[1], z + h)], 4.0, True)

# ---- 4. the Sails Pavilion -------------------------------------------------------------------------------------------------------------------
def sails():
    x0, x1, y0, y1 = -127.0, -17.0, -52.0, 64.0
    nc, nr = 5, 4; dx, dy = (x1 - x0) / nc, (y1 - y0) / nr
    eave = [ZC + 1.6, ZC + 3.6, ZC + 5.6, ZC + 7.6]; apex = [30.5, 33.0, 35.5, 37.5]
    K = 14
    for j in range(nr):
        for i in range(nc):
            xa, ya = x0 + dx * i, y0 + dy * j; cx, cy = xa + dx / 2, ya + dy / 2; ze, za = eave[j], apex[j]; zc = ze + 2.4
            def Z(s, t):
                u, v = abs(s), abs(t); base = (1 - max(u, v)) ** 1.2; lift = ((min(u, v) * max(u, v)) ** 1.1) * 3.4 * (1 - 0.35 * (1 - max(u, v)))
                tip = max(0.0, 1 - math.hypot(s, t) * 5.5) ** 2 * 0.0
                return ze + (za - ze) * base + (zc - ze) * lift * 0.9 + tip
            grid = [[None] * (K + 1) for _ in range(K + 1)]
            for p in range(K + 1):
                for q in range(K + 1):
                    s = -1 + 2 * p / K; t = -1 + 2 * q / K; grid[p][q] = (cx + s * dx / 2, cy + t * dy / 2, Z(s, t))
            for p in range(K):
                for q in range(K):
                    quad = [grid[p][q], grid[p + 1][q], grid[p + 1][q + 1], grid[p][q + 1]]
                    P("fabric", quad, (0, 0, 1), 3.0)
            # ridge cables, mast and cap
            for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                a_ = (cx, cy, za + 0.2); b_ = (cx + sx * dx / 2, cy + sy * dy / 2, Z(sx, sy))
                rod("white", a_, b_, 0.07, 4)
            rod("metal", (cx, cy, za - 0.5), (cx, cy, za + 3.4), 0.12, 6)
            obox("white", cx, cy, 0, 0.5, 0.5, za - 0.3, za + 0.15, 1.0)
            # steel edge plate at the low edge mid-points
            for sx, sy in ((0, -1), (1, 0), (0, 1), (-1, 0)):
                q = (cx + sx * dx / 2, cy + sy * dy / 2, Z(sx, sy)); obox("metal", q[0], q[1], 0, 0.25, 0.25, q[2] - 0.35, q[2] + 0.05, 1.0)
        if j + 1 < nr:      # clerestory where the next row steps up: dark glass with mullions
            za_ = eave[j] + 0.3; zb_ = eave[j + 1] + 1.0
            P("dark", [(x0, y0 + dy * (j + 1), za_), (x1, y0 + dy * (j + 1), za_), (x1, y0 + dy * (j + 1), zb_), (x0, y0 + dy * (j + 1), zb_)], (0, -1, 0), 4.0)
    # front enclosure: dark curtain wall under the front-row eave, mullioned, with a pale sill
    zf = eave[0] + 0.4
    P("dark", [(x0, y0, ZC), (x1, y0, ZC), (x1, y0, zf), (x0, y0, zf)], (0, -1, 0), 4.0)
    for i in range(0, 38):
        xx = x0 + (x1 - x0) * i / 37.0; obox("metal", xx, y0 - 0.1, 0, 0.07, 0.1, ZC, zf, 1.0)
    obox("white", (x0 + x1) / 2, y0, 0, (x1 - x0) / 2, 0.5, ZC, ZC + 0.6, 4.0, True)
    for xx in (x0, x1):
        P("dark", [(xx, y0, ZC), (xx, y1, ZC), (xx, y1, ZC + 1.2), (xx, y0, ZC + 1.2)], (xx - (x0 + x1) / 2, 0, 0), 4.0)

# ---- 5. stair, planters, trees ------------------------------------------------------------------------------------------------------------------
def stair(xa, xb, ytop, n=27, rise=None, run=0.9):
    rise = rise or ZT / n
    for k in range(n):
        y_top, y_bot = ytop - run * k, ytop - run * (k + 1); z = ZT - rise * k
        # tread: a block from the ground up to the tread height (front riser visible)
        solid("concrete", [(xa, y_bot, 0.0), (xb, y_bot, 0.0), (xb, y_top, 0.0), (xa, y_top, 0.0)], [(xa, y_bot, z - rise), (xb, y_bot, z - rise), (xb, y_top, z - rise), (xa, y_top, z - rise)], 4.0)
        P("white", [(xa, y_bot, z - rise), (xb, y_bot, z - rise), (xb, y_bot, z - rise + rise), (xa, y_bot, z)], (0, -1, 0), 4.0) if False else None
        # nosing line + tread
        P("white", [(xa, y_bot + 0.02, z - rise), (xb, y_bot + 0.02, z - rise), (xb, y_top, z - rise), (xa, y_top, z - rise)], (0, 0, 1), 4.0)
    # sidewalls following the slope, ivy planters on top, handrail
    for xs, sg in ((xa - 2.0, -1), (xb, 1)):
        for k in range(n):
            y_top, y_bot = ytop - run * k, ytop - run * (k + 1); z = ZT - rise * k
            obox_ = [(xs, y_bot), (xs + 2.0, y_bot), (xs + 2.0, y_top), (xs, y_top)]
            solid("concrete", [(p[0], p[1], 0.0) for p in obox_], [(p[0], p[1], z + 0.9) for p in obox_], 4.0)
            solid("ivy", [(p[0] + sg * 0.0 + (0.2 if sg < 0 else -0.2) * 0, p[1], z + 0.9) for p in obox_], [(p[0], p[1], z + 1.35) for p in obox_], 2.0, False, "ivy") if False else None
            P("ivy", [(xs + 0.25, y_bot, z + 0.9), (xs + 1.75, y_bot, z + 0.9), (xs + 1.75, y_top, z + 0.9), (xs + 0.25, y_top, z + 0.9)], (0, 0, 1), 2.0)
    # landing apron
    solid("paver", [(xa - 2.0, ytop - run * n - 5.0, 0.0), (xb + 2.0, ytop - run * n - 5.0, 0.0), (xb + 2.0, ytop - run * n, 0.0), (xa - 2.0, ytop - run * n, 0.0)],
          [(xa - 2.0, ytop - run * n - 5.0, 0.06), (xb + 2.0, ytop - run * n - 5.0, 0.06), (xb + 2.0, ytop - run * n, 0.06), (xa - 2.0, ytop - run * n, 0.06)], 3.0)
    # mid rail posts
    for xx in (xa + (xb - xa) / 3, xa + 2 * (xb - xa) / 3):
        rod("metal", (xx, ytop - run * n, 0.0 + 1.0), (xx, ytop, ZT + 1.0), 0.04, 4)

def blob(key, c, rx, ry, rz, rng, nseg=9, nring=4):
    pts = []
    for q in range(nring + 1):
        la = -math.pi / 2 + math.pi * q / nring; row = []
        for p in range(nseg):
            lo = 2 * math.pi * p / nseg; k = 1.0 + (rng.random() - 0.5) * 0.35 if 0 < q < nring else (1.0 if q == nring else 0.6)
            row.append((c[0] + rx * math.cos(la) * math.cos(lo) * k, c[1] + ry * math.cos(la) * math.sin(lo) * k, c[2] + rz * math.sin(la)))
        pts.append(row)
    for q in range(nring):
        for p in range(nseg):
            quad = [pts[q][p], pts[q][(p + 1) % nseg], pts[q + 1][(p + 1) % nseg], pts[q + 1][p]]
            ctr = [sum(v[i] for v in quad) / 4 - c[i] for i in range(3)]
            P(key, quad, ctr, 3.0, uv=[(p / nseg * 2, q / nring), ((p + 1) / nseg * 2, q / nring), ((p + 1) / nseg * 2, (q + 1) / nring), (p / nseg * 2, (q + 1) / nring)])

def tree(x, y, z, h, rng, crown=None):
    crown = crown or h * 0.34
    rod("bark", (x, y, z), (x + (rng.random() - 0.5) * 0.4, y + (rng.random() - 0.5) * 0.4, z + h * 0.65), h * 0.03 + 0.05, 5)
    for k in range(3):
        a = rng.random() * 6.28; rr = crown * 0.45 * (1 if k else 0)
        blob("foliage", (x + math.cos(a) * rr, y + math.sin(a) * rr, z + h * (0.62 + 0.12 * k)), crown * (0.75 + 0.25 * rng.random()), crown * (0.75 + 0.25 * rng.random()), crown * 0.7, rng)

def planters(inner, outer, rng, gaps):
    """Concrete planter boxes with ivy / shrub mounds along the terrace, on the paver deck."""
    for i in range(len(inner) - 1):
        a, b = inner[i], inner[i + 1]; L = math.hypot(b[0] - a[0], b[1] - a[1]); t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0]); ang = math.atan2(t[1], t[0])
        k = 0; u = 3.0
        while u + 5 < L - 3:
            cx, cy = a[0] + t[0] * (u + 2.5) + n[0] * 6.6, a[1] + t[1] * (u + 2.5) + n[1] * 6.6
            if not any(g0 - 1 < cx < g1 + 1 for g0, g1 in gaps) or not (-90 < cy < -70):
                obox("concrete", cx, cy, ang, 2.5, 0.65, ZT, ZT + 0.65, 3.0, True, False, "concrete")
                blob("ivy", (cx, cy, ZT + 0.65), 2.4, 0.6, 0.55, rng, 8, 3)
                if rng.random() < 0.6: blob("foliage", (cx + rng.uniform(-1, 1), cy, ZT + 0.9), 1.1, 0.8, 1.1, rng, 8, 3)
            u += 11.0 + rng.random() * 8

# ---- 6. expansion hall (SE half) ---------------------------------------------------------------------------------------------------------------
def expansion(rng):
    prism("concrete", HALL_S, -3.5, ZS, 4.0, True, "gravel")
    band("concrete", HALL_S, ZS - 1.0, ZS + 0.6, 0.4)
    band("white", HALL_S, 0.0, 0.4, 0.3)
    r = Run((50.0, -38.0), (279.0, -63.0)); bays = 10; w = r.L / bays
    ZB, ZH = 4.4, 10.0       # vault foot, crown
    # low base: pilastered wall with a dark lobby ribbon, entrances broken
    for b in range(bays + 1):
        u = w * b; rsolid("white", r, u - 0.7, u + 0.7, -0.1, 0.9, 0.0, ZB + 5.8, 3.0, True)
    for b in range(bays):
        u0, u1 = w * b + 0.7, w * (b + 1) - 0.7
        P("dark", [r.pt(u0, 0.0, 0.9), r.pt(u1, 0.0, 0.9), r.pt(u1, 0.0, 3.6), r.pt(u0, 0.0, 3.6)], r.out(1.0), 4.0)
        for m in range(1, 5): obox("metal", *r.xy(u0 + (u1 - u0) * m / 5, 0.1), math.atan2(r.t[1], r.t[0]), 0.05, 0.08, 0.9, 3.6, 1.0)
        P("concrete", [r.pt(u0, 0.0, 3.6), r.pt(u1, 0.0, 3.6), r.pt(u1, 0.0, ZB), r.pt(u0, 0.0, ZB)], r.out(1.0), 4.0)
        # barrel vault glazing (low): outward 3.6
        prof = [(3.6 * math.cos(math.pi / 2 * k / 8), ZB + (ZH - ZB) * math.sin(math.pi / 2 * k / 8)) for k in range(9)]
        sa = 0.0
        for (da, za), (db, zb) in zip(prof, prof[1:]):
            nd, nz = vnormal(da, za, db, zb); sl = math.hypot(db - da, zb - za)
            P("vault", [r.pt(u0, da, za), r.pt(u1, da, za), r.pt(u1, db, zb), r.pt(u0, db, zb)], (r.n[0] * nd, r.n[1] * nd, nz), uv=[(u0 / 5, sa / 5), (u1 / 5, sa / 5), (u1 / 5, (sa + sl) / 5), (u0 / 5, (sa + sl) / 5)])
            sa += sl
        nr = max(3, int(round((u1 - u0) / 2.6)))
        for k in range(1, nr):
            uc = u0 + (u1 - u0) * k / nr
            for (da, za), (db, zb) in zip(prof, prof[1:]):
                nd, nz = vnormal(da, za, db, zb); h = 0.12; P("white", [r.pt(uc - 0.06, da + nd * h, za + nz * h), r.pt(uc + 0.06, da + nd * h, za + nz * h), r.pt(uc + 0.06, db + nd * h, zb + nz * h), r.pt(uc - 0.06, db + nd * h, zb + nz * h)], (r.n[0] * nd, r.n[1] * nd, nz), 2.0)
    rsolid("white", r, 0, r.L, -0.2, 1.4, ZH - 0.2, ZH + 1.4, 4.0, True)
    # barrel roof (silver, standing seam): rectangle in run coordinates, shrunk until it sits inside the hall plan
    u0, u1, d0, d1 = 14.0, r.L - 26.0, -6.0, -118.0
    def ok(): return all(inside(r.xy(u, d), HALL_S) for u in (u0, u1) for d in (d0, d1))
    while not ok() and d1 < -60: d1 += 4
    while not ok() and u1 > u0 + 120: u1 -= 4; u0 += 2
    print("barrel roof", u0, u1, d0, d1, ok())
    nu, nd_ = 24, 16; D = abs(d1 - d0); zr = lambda s: ZS + 0.9 + 9.6 * math.sin(math.pi * s) ** 0.6
    def pt(i, j): s = j / nd_; return r.pt(u0 + (u1 - u0) * i / nu, d0 - D * s, zr(s))
    for i in range(nu):
        for j in range(nd_):
            quad = [pt(i, j), pt(i + 1, j), pt(i + 1, j + 1), pt(i, j + 1)]
            s0, s1 = j / nd_, (j + 1) / nd_; arc0 = D * s0 * 1.05; arc1 = D * s1 * 1.05
            P("silver", quad, (0, 0, 1), uv=[((u0 + (u1 - u0) * i / nu) / 4, arc0 / 4), ((u0 + (u1 - u0) * (i + 1) / nu) / 4, arc0 / 4), ((u0 + (u1 - u0) * (i + 1) / nu) / 4, arc1 / 4), ((u0 + (u1 - u0) * i / nu) / 4, arc1 / 4)])
    for i in (0, nu):      # end gables of the barrel
        for j in range(nd_):
            a_, b_ = pt(i, j), pt(i, j + 1); a0, b0 = (a_[0], a_[1], ZS), (b_[0], b_[1], ZS)
            P("silver", [a0, b0, b_, a_], (r.t[0] * (1 if i else -1), r.t[1] * (1 if i else -1), 0), 4.0)
    # chunky roof plant on the flat parts
    for k in range(9):
        u = rng.uniform(10, r.L - 10); d = -rng.uniform(4, 10)
        if inside(r.xy(u, d), HALL_S): obox("concrete" if k % 2 else "metal", *r.xy(u, d), math.atan2(r.t[1], r.t[0]), rng.uniform(2, 4), rng.uniform(1.5, 2.5), ZS, ZS + rng.uniform(1.6, 3.0), 3.0)
    # SE end wall (the diagonal) glazing ribbon and the bay-end closing wall at x = 50
    P("concrete", [(50, -38, 0), (49, -55, 0), (49, -55, ZC), (50, -38, ZC)], (1, 0, 0), 4.0) if False else None

# ---- build -------------------------------------------------------------------------------------------------------------------------------------
rng = random.Random(1989)
inner, outer = site()
GAPS = [(-137.5, -113.5)]
guard_rails(outer, GAPS)
# vault runs
runs = []
pts_ = BAYLINE
for i in range(len(pts_) - 1): runs.append(Run(pts_[i], pts_[i + 1]))
nbay = [max(1, round(r.L / 21.4)) for r in runs]
for k, (r, nb) in enumerate(zip(runs, nbay)):
    bounds = vaults(r, nb)
    if k < 3:        # NW diagonal, straight run: pylon at every bay boundary
        for u in bounds[(0 if k == 0 else 1):]: pylon(r, u, 2.4, ZT + 0.6, 25.5)
print("runs", [round(r.L, 1) for r in runs], "bays", nbay)
# pylon row in front of the Sails (on the terrace deck, in front of the front glass wall)
for k in range(6):
    xx = -127 + 22 * k
    pr = Run((-130.0, -57.0), (-14.0, -57.0)); pylon(pr, 3.0 + 22 * k, -0.2, ZC, 27.0, w=3.6, th=1.5)
clerestory(rng)
prism("concrete", HALL_N, ZC, ZN, 4.0, True, "gravel")
band("white", HALL_N, ZN - 1.1, ZN + 0.6, 0.35)
band("concrete", HALL_N, ZC + 7.0, ZC + 7.5, 0.18)
sails()
expansion(rng)
stair(-136.0, -115.0, -79.2 - 0.0)
planters(inner, outer, rng, GAPS)
# street trees at the foot of the terrace (a loose row of crape-myrtle sized trees), plus a few on the NW end
for i in range(len(BAYLINE) - 1):
    a, b = BAYLINE[i], BAYLINE[i + 1]; L = math.hypot(b[0] - a[0], b[1] - a[1]); t = ((b[0] - a[0]) / L, (b[1] - a[1]) / L); n = (t[1], -t[0]); u = 6.0
    while u < L - 4:
        x = a[0] + t[0] * u + n[0] * (TERR + 4.0 + rng.uniform(0, 2)); y = a[1] + t[1] * u + n[1] * (TERR + 4.0 + rng.uniform(0, 2))
        if not (-140 < x < -112 and -125 < y < -70): tree(x, y, 0.0, rng.uniform(6.5, 9.0), rng)
        u += rng.uniform(9, 14)

objs = []
for key, m in _meshes.items():
    bm = m.bm
    for f in bm.faces: f.smooth = True
    for e in bm.edges: e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(34))
    me = bpy.data.meshes.new("cc_" + key); bm.to_mesh(me); bm.free(); me.materials.append(MATS[key]())
    ob = bpy.data.objects.new("cc_" + key, me); bpy.context.scene.collection.objects.link(ob); objs.append(ob)
    if key in ("concrete", "white", "metal", "darkmetal"):
        bv = ob.modifiers.new("bevel", "BEVEL"); bv.width = 0.04; bv.segments = 2; bv.limit_method = "ANGLE"; bv.angle_limit = math.radians(35)
    print("MESH", key, len(me.polygons), "faces")

blend = os.path.join(HERE, "convention_center_master.blend")
export(ID, A, REPLACES, objs, blend)

if "nopreview" not in sys.argv:
    os.makedirs(SCR, exist_ok=True)
    def pv(name, cam, look, lh, lens): preview(A, A.latlon(*cam), A.latlon(*look), os.path.join(SCR, "prev_%s.png" % name), cam_h=3.0, look_h=lh, lens=lens)
    def L2(x, y): return (ox0 + x * CC - y * SS, oy0 + x * SS + y * CC)
    pv("front100", L2(-110, -175), L2(-110, -70), 15.0, 26)     # ~100 m off the stair frontage
    pv("wide300", L2(-60, -400), L2(-80, -40), 14.0, 26)
    pv("nw", L2(-330, -130), L2(-200, -20), 12.0, 30)
    pv("se", L2(180, -170), L2(120, -40), 10.0, 30)
