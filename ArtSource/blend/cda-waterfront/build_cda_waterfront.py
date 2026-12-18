"""Coeur d'Alene EAST waterfront dressing, built procedurally in Blender (no hand state: re-run to regenerate).

  D:/Blender/blender.exe -b --python ArtSource/blend/cda-waterfront/build_cda_waterfront.py

Writes (relative to the repo root):
  ArtSource/blend/cda-waterfront/cda-waterfront-east_master.blend
  Assets/StreamingAssets/landmarks/cda-waterfront/cda-waterfront-east.glb      vertices in Unity world coordinates (loaded at the origin)
  Assets/StreamingAssets/landmarks/cda-waterfront/cda-waterfront-east.json     footprints (web frame), same schema as cda-astra.json
What is in it (everything Astra's cda-astra set does NOT have, placed ON her geometry by ray cast so nothing floats or sinks):
  - Resort floating boardwalk: black lamp posts with globes, mooring bollards, transient boats on the outer edge (cruisers, runabouts, pontoon, sailboats)
  - City Beach / Independence Point: swim-area buoy line, umbrellas, towels, loungers, volleyball nets, SUP rack, benches, lamps, people
Frame: authored in F = (Unity X, Unity Z, Y) (= web x, -web z, up), rotated 180 deg about Z at write time to the Blender coordinates Astra's export uses
(blender = (-X, -Z, Y); glTF exporter + glTFast turn that into Unity world). Colours are solid PBR materials (no default white).
"""
import bpy, bmesh, json, math, os, random, sys
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "Tools", "VenueBake"))
from cda_terrain import Terrain
TER = Terrain(ROOT)
OUT_DIR = os.path.join(ROOT, "Assets", "StreamingAssets", "landmarks", "cda-waterfront")
ASTRA = os.path.join(ROOT, "Assets", "StreamingAssets", "landmarks", "cda-astra", "cda-astra-structures.glb")
CITY = os.path.join(ROOT, "Assets", "StreamingAssets", "baked", "landmarks", "cda-city.bytes")
os.makedirs(OUT_DIR, exist_ok=True)
RNG = random.Random(4417)
CELL = 100.0

# ------------------------------------------------------------------------------------------------------------------ materials
def lin(h):
    r, g, b = ((h >> 16) & 255) / 255, ((h >> 8) & 255) / 255, (h & 255) / 255
    f = lambda c: c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    return (f(r), f(g), f(b), 1.0)

MATS = {}
def mat(name, hexc, rough=0.6, metal=0.0, emit=None):
    if name in MATS: return MATS[name]
    m = bpy.data.materials.new("CDAW | " + name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = lin(hexc); b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if emit:
        b.inputs["Emission Color"].default_value = lin(emit); b.inputs["Emission Strength"].default_value = 2.0
    MATS[name] = m; return m

# ------------------------------------------------------------------------------------------------------------------ mesh accumulation
class Acc:
    """Per-100 m-cell accumulation: one Blender object per cell with a material slot per material."""
    def __init__(s): s.cells = {}
    def add(s, ux, uz, m, verts, faces):
        key = (math.floor(ux / CELL), math.floor(uz / CELL))
        c = s.cells.setdefault(key, {"mats": {}, "bb": [1e9, 1e9, -1e9, -1e9]})
        d = c["mats"].setdefault(m.name, (m, [], []))
        o = len(d[1]); d[1].extend(verts); d[2].extend([tuple(i + o for i in f) for f in faces])
        for v in verts:
            c["bb"][0] = min(c["bb"][0], v[0]); c["bb"][1] = min(c["bb"][1], v[1]); c["bb"][2] = max(c["bb"][2], v[0]); c["bb"][3] = max(c["bb"][3], v[1])
ACC = Acc()

def box(cx, cy, cz, sx, sy, sz):
    x0, x1, y0, y1, z0, z1 = cx - sx / 2, cx + sx / 2, cy - sy / 2, cy + sy / 2, cz - sz / 2, cz + sz / 2
    v = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
    return v, [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]

def cyl(cx, cy, z0, z1, r0, r1=None, n=8, cap=True):
    r1 = r0 if r1 is None else r1; v = []; f = []
    for i in range(n):
        a = 2 * math.pi * i / n; v.append((cx + r0 * math.cos(a), cy + r0 * math.sin(a), z0))
    for i in range(n):
        a = 2 * math.pi * i / n; v.append((cx + r1 * math.cos(a), cy + r1 * math.sin(a), z1))
    for i in range(n): j = (i + 1) % n; f.append((i, j, n + j, n + i))
    if cap:
        f.append(tuple(reversed(range(n)))); f.append(tuple(range(n, 2 * n)))
    return v, f

def sphere(cx, cy, cz, r, n=8, rings=4, sz=1.0):
    v = [(cx, cy, cz - r * sz)]; f = []
    for k in range(1, rings):
        t = math.pi * k / rings
        for i in range(n):
            a = 2 * math.pi * i / n; v.append((cx + r * math.sin(t) * math.cos(a), cy + r * math.sin(t) * math.sin(a), cz - r * math.cos(t) * sz))
    v.append((cx, cy, cz + r * sz)); top = len(v) - 1
    for i in range(n): f.append((0, 1 + (i + 1) % n, 1 + i))
    for k in range(rings - 2):
        for i in range(n):
            a = 1 + k * n + i; b = 1 + k * n + (i + 1) % n; f.append((a, b, b + n, a + n))
    for i in range(n): f.append((top, top - n + i, top - n + (i + 1) % n))
    return v, f

def cone(cx, cy, z0, z1, r, n=8, mat_alt=None):
    v = [(cx + r * math.cos(2 * math.pi * i / n), cy + r * math.sin(2 * math.pi * i / n), z0) for i in range(n)] + [(cx, cy, z1)]
    f = [(i, (i + 1) % n, n) for i in range(n)]
    return v, f

def merge(*parts):
    v = []; f = []
    for pv, pf in parts:
        o = len(v); v.extend(pv); f.extend([tuple(i + o for i in x) for x in pf])
    return v, f

def xform(v, ux, uz, y, yaw=0.0, sc=1.0):
    c, s = math.cos(yaw), math.sin(yaw)
    return [(ux + (p[0] * c - p[1] * s) * sc, uz + (p[0] * s + p[1] * c) * sc, y + p[2] * sc) for p in v]

BB = {}   # footprint accumulation per group (for the json)
def put(m, parts, ux, uz, y, yaw=0.0, sc=1.0, group=None):
    v, f = merge(*parts) if isinstance(parts, list) else parts
    w = xform(v, ux, uz, y, yaw, sc)
    ACC.add(ux, uz, m, w, f)
    if group is not None:
        b = BB.setdefault(group, [1e9, 1e9, -1e9, -1e9, 1e9, -1e9])
        for p in w:
            b[0] = min(b[0], p[0]); b[1] = min(b[1], p[1]); b[2] = max(b[2], p[0]); b[3] = max(b[3], p[1]); b[4] = min(b[4], p[2]); b[5] = max(b[5], p[2])

# ------------------------------------------------------------------------------------------------------------------ Astra ground ray cast
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=ASTRA)
GROUND_RE = ("city-beach-upper-sand", "independence-point-upper-beach", "Mapped deck 3", "CBD | raw-supported promenade", "City Beach | measured", "independence-point-south", "IP")
def build_bvh(pred):
    dg = bpy.context.evaluated_depsgraph_get(); verts = []; tris = []
    for o in bpy.data.objects:
        if o.type != "MESH" or not pred(o.name): continue
        me = o.data; mw = o.matrix_world; base = len(verts)
        verts.extend([mw @ v.co for v in me.vertices])
        me.calc_loop_triangles()
        for t in me.loop_triangles: tris.append((base + t.vertices[0], base + t.vertices[1], base + t.vertices[2]))
    return BVHTree.FromPolygons(verts, tris) if tris else None
SAND = build_bvh(lambda n: n.startswith("city-beach-upper-sand") or n.startswith("independence-point-upper-beach"))
DECK = build_bvh(lambda n: n.startswith("Mapped deck 3"))
def rayY(bvh, ux, uz):
    if bvh is None: return None
    hit = bvh.ray_cast(Vector((-ux, -uz, 80.0)), Vector((0, 0, -1)))
    return hit[0].z if hit[0] is not None else None
# drop Astra from the scene again: this script writes only its own meshes
for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)

# ------------------------------------------------------------------------------------------------------------------ city bake (boardwalk path)
def read_city(path):
    import struct
    b = open(path, "rb").read(); o = [8]
    def u(fmt):
        n = struct.calcsize("<" + fmt); v = struct.unpack_from("<" + fmt, b, o[0]); o[0] += n; return v if len(v) > 1 else v[0]
    for _ in range(u("I")):
        n = u("H"); u("fff"); u("BBB"); [u("ff") for _ in range(n)]
    piers = []
    for _ in range(u("I")):
        n = u("H"); w = u("f"); k, c = u("BB"); piers.append((k, w, [u("ff") for _ in range(n)]))
    return piers
PIERS = read_city(CITY)

def to_u(p): return (p[0], -p[1])    # web (x, z) -> Unity (X, Z)

def resample(pts, step):
    out = []; carry = 0.0
    for a, b in zip(pts[:-1], pts[1:]):
        d = math.hypot(b[0] - a[0], b[1] - a[1])
        if d < 1e-6: continue
        t = (step - carry) if carry > 0 else 0.0
        t = max(t, 0.0)
        while t <= d:
            out.append(((a[0] + (b[0] - a[0]) * t / d, a[1] + (b[1] - a[1]) * t / d), math.atan2(b[1] - a[1], b[0] - a[0]))); t += step
        carry = d - (t - step)
    return out

# ------------------------------------------------------------------------------------------------------------------ props
M_BLACK = mat("lamp black", 0x16181a, 0.45, 0.6); M_GLOBE = mat("lamp globe", 0xfff2cf, 0.3, 0.0, emit=0xffe2a0); M_IRON = mat("bollard galv", 0x5d6266, 0.5, 0.7)
M_WHITE = mat("hull white", 0xeceeea, 0.28); M_GLASS = mat("glass tint", 0x1d2c36, 0.08, 0.2); M_DECK = mat("teak deck", 0x8a6a45, 0.7); M_BOOT = mat("boot stripe navy", 0x16294a, 0.4)
M_CREAM = mat("hull cream", 0xe0d6bb, 0.35); M_RED = mat("boot red", 0x8d1f1f, 0.4); M_GREY = mat("canvas grey", 0x7d8184, 0.85); M_CHROME = mat("chrome", 0xc8cccf, 0.2, 1.0)
M_PONT = mat("pontoon alum", 0xb4b8ba, 0.4, 0.8); M_CANOPY = mat("canopy tan", 0xc7b48a, 0.85); M_SAIL = mat("sail cover", 0xd9d6cc, 0.9); M_MAST = mat("mast alum", 0xa7acae, 0.35, 0.9)
M_SAND = mat("towel white", 0xf2f2f0, 0.95); M_BENCH = mat("bench wood", 0x6b4a2c, 0.75); M_BUOY_O = mat("buoy orange", 0xe8590c, 0.5); M_BUOY_W = mat("buoy white", 0xf4f4ee, 0.5)
M_ROPE = mat("rope", 0x2f2f2b, 0.9); M_NET = mat("net", 0x222222, 0.9); M_POST = mat("post white", 0xe9e9e4, 0.6); M_BOARD = mat("sup board", 0x2a9fd6, 0.45)
M_SKIN = [mat("skin%d" % i, c, 0.8) for i, c in enumerate((0xe9b48d, 0xc98c64, 0x8d5a3c, 0xf1c9a5))]
UMB = [(0xd7263d, 0xf4f1e8), (0x1b6ca8, 0xf4f1e8), (0xf2b705, 0xf4f1e8), (0x2a9d8f, 0xf4f1e8), (0xe76f51, 0xf4f1e8), (0x7b2cbf, 0xf4f1e8), (0x2d6a4f, 0xf4f1e8), (0xf8f5ea, 0xd7263d)]
CLOTH = [0xc43d3d, 0x2f5f9e, 0xe6c229, 0x39a36b, 0xf0f0f0, 0x222b3a, 0xe3762d, 0x8a4fb3, 0x6fb7c9, 0xd9d2c0]
M_UMB = [(mat("umb%da" % i, a, 0.8), mat("umb%db" % i, b, 0.8)) for i, (a, b) in enumerate(UMB)]
M_CLOTH = [mat("cloth%d" % i, c, 0.9) for i, c in enumerate(CLOTH)]
M_JEAN = mat("shorts", 0x2b3f63, 0.9); M_SHORT = [mat("short%d" % i, c, 0.9) for i, c in enumerate((0x2b3f63, 0x3b3b3b, 0x9a3b3b, 0x3d7a5a, 0xd8d0b8))]
M_HAIR = [mat("hair%d" % i, c, 0.9) for i, c in enumerate((0x2a1d12, 0x6b4a2c, 0xc9a35a, 0x111111, 0x8a8a8a))]

def lamp(ux, uz, y, g):
    put(M_BLACK, [cyl(0, 0, 0, 0.25, 0.22, 0.16), cyl(0, 0, 0.25, 3.3, 0.07, 0.05, 6), box(0, 0, 3.4, 0.3, 0.3, 0.1)], ux, uz, y, group=g)
    put(M_GLOBE, [sphere(0, 0, 3.7, 0.22, 8, 4)], ux, uz, y, group=g)

def bollard(ux, uz, y, g):
    put(M_IRON, [cyl(0, 0, 0, 0.55, 0.11, 0.09, 8), cyl(0, 0, 0.55, 0.62, 0.15, 0.15, 8)], ux, uz, y, group=g)

def loft_hull(L, B, draft, free, bow=0.78, stern_w=0.85, n=9):
    """Powerboat / sail hull loft, stern (x=-L/2) to bow (x=+L/2). Ring per station: keel, stbd chine, stbd waterline, stbd sheer, deck centre, port sheer, port waterline, port chine."""
    v = []; f = []
    for k in range(n):
        t = k / (n - 1); x = -L / 2 + L * t
        prof = stern_w + (1 - stern_w) * min(1.0, t / 0.3) if t < bow else max(0.0, 1 - ((t - bow) / (1 - bow)) ** 1.7) ** 0.7
        w = max(B / 2 * prof, 0.03); sheer = free * (1 + 0.25 * t * t)
        v.extend([(x, 0, -draft), (x, w * 0.8, -draft * 0.55), (x, w, 0), (x, w, sheer), (x, 0, sheer * 0.96), (x, -w, sheer), (x, -w, 0), (x, -w * 0.8, -draft * 0.55)])
    m = 8
    for k in range(n - 1):
        for i in range(m):
            a = k * m + i; b = k * m + (i + 1) % m; f.append((a, b, b + m, a + m))
    f.append(tuple(reversed(range(m))))
    return v, f

def cruiser(g, L=11.0):
    B = L * 0.31
    hull = loft_hull(L, B, L * 0.07, L * 0.12)
    parts = [(hull, M_WHITE)]
    cab = box(-L * 0.08, 0, L * 0.12 + L * 0.075, L * 0.46, B * 0.72, L * 0.15)
    glass = box(-L * 0.08, 0, L * 0.12 + L * 0.085, L * 0.47, B * 0.74, L * 0.05)
    roof = box(-L * 0.10, 0, L * 0.12 + L * 0.16, L * 0.5, B * 0.8, 0.12)
    bridge = box(-L * 0.12, 0, L * 0.12 + L * 0.27, L * 0.28, B * 0.55, L * 0.1)
    return [(hull, M_WHITE), (cab, M_WHITE), (glass, M_GLASS), (roof, M_CREAM), (bridge, M_WHITE),
            (box(0, 0, L * 0.12 * 0.5, L * 0.98, B * 0.98, 0.14), M_BOOT), (box(-L * 0.42, 0, L * 0.12 + 0.02, L * 0.14, B * 0.84, 0.05), M_DECK)]

def runabout(g, L=6.5):
    B = L * 0.38; hull = loft_hull(L, B, L * 0.06, L * 0.15, 0.7)
    return [(hull, M_WHITE), (box(-L * 0.05, 0, L * 0.15 + 0.22, 0.06, B * 0.8, 0.5), M_GLASS), (box(-L * 0.25, 0, L * 0.15 + 0.06, L * 0.3, B * 0.75, 0.12), M_GREY),
            (box(-L * 0.46, 0, 0.2, 0.55, 0.45, 0.6), M_IRON), (box(0, 0, L * 0.1, L * 0.99, B * 0.99, 0.1), M_BOOT)]

def pontoon(g, L=7.5):
    W = 2.5
    return [(box(0, -W / 2 + 0.2, 0.0, L, 0.62, 0.55), M_PONT), (box(0, W / 2 - 0.2, 0.0, L, 0.62, 0.55), M_PONT), (box(0, 0, 0.5, L * 0.92, W, 0.1), M_DECK),
            (box(L * 0.05, 0, 1.45, L * 0.7, W * 0.95, 0.07), M_CANOPY), (cyl(L * 0.36, 1.05, 0.55, 1.45, 0.03), M_CHROME), (cyl(L * 0.36, -1.05, 0.55, 1.45, 0.03), M_CHROME),
            (cyl(-L * 0.32, 1.05, 0.55, 1.45, 0.03), M_CHROME), (cyl(-L * 0.32, -1.05, 0.55, 1.45, 0.03), M_CHROME), (box(-L * 0.46, 0, 0.7, 0.4, 0.5, 0.5), M_IRON),
            (box(L * 0.1, W / 2 - 0.05, 0.85, L * 0.8, 0.04, 0.55), M_WHITE), (box(L * 0.1, -W / 2 + 0.05, 0.85, L * 0.8, 0.04, 0.55), M_WHITE)]

def sailboat(g, L=9.5):
    B = L * 0.3; hull = loft_hull(L, B, L * 0.1, L * 0.1, 0.8)
    mastx = L * 0.08
    return [(hull, M_WHITE), (box(-L * 0.05, 0, L * 0.1 + 0.2, L * 0.35, B * 0.6, 0.4), M_CREAM), (box(-L * 0.05, 0, L * 0.1 + 0.3, L * 0.34, B * 0.62, 0.12), M_GLASS),
            (cyl(mastx, 0, L * 0.1, L * 1.25, 0.06, 0.04, 6), M_MAST), (box(-L * 0.12, 0, L * 0.1 + 0.7, L * 0.45, 0.1, 0.12), M_MAST), (box(-L * 0.15, 0, L * 0.1 + 0.55, L * 0.38, 0.17, 0.22), M_SAIL),
            (box(0, 0, L * 0.06, L * 0.99, B * 0.99, 0.09), M_BOOT), (cyl(-L * 0.46, 0, L * 0.1, L * 0.1 + 0.9, 0.03), M_CHROME)]

BOAT_TYPES = [(cruiser, (9, 14)), (cruiser, (9, 14)), (runabout, (5.5, 7.5)), (pontoon, (7, 9)), (sailboat, (8, 12)), (runabout, (5.5, 7.5))]
def place_boat(ux, uz, yaw, g):
    fn, (lo, hi) = RNG.choice(BOAT_TYPES); L = RNG.uniform(lo, hi); parts = fn(g, L)
    stripe = RNG.choice([M_BOOT, M_RED, M_BOOT, M_BOOT])
    for (pv, m) in parts:
        if m is M_WHITE and RNG.random() < 0.25: m = M_CREAM
        if m is M_BOOT: m = stripe
        put(m, pv, ux, uz, 0.05, yaw, group=g)

def person(ux, uz, y, yaw, g, sit=False):
    sk = RNG.choice(M_SKIN); top = RNG.choice(M_CLOTH); sh = RNG.choice(M_SHORT); hair = RNG.choice(M_HAIR)
    if sit:
        put(sh, box(0.15, 0, 0.18, 0.5, 0.3, 0.18), ux, uz, y, yaw, group=g); put(top, box(-0.05, 0, 0.55, 0.22, 0.34, 0.5), ux, uz, y, yaw, group=g)
        put(sk, sphere(-0.05, 0, 0.93, 0.1, 6, 3), ux, uz, y, yaw, group=g); put(hair, sphere(-0.06, 0, 0.97, 0.105, 6, 3, 0.7), ux, uz, y, yaw, group=g)
    else:
        put(sh, box(0, 0.08, 0.45, 0.16, 0.12, 0.8), ux, uz, y, yaw, group=g); put(sh, box(0, -0.08, 0.45, 0.16, 0.12, 0.8), ux, uz, y, yaw, group=g)
        put(top, box(0, 0, 1.15, 0.2, 0.38, 0.6), ux, uz, y, yaw, group=g); put(sk, sphere(0, 0, 1.6, 0.11, 6, 3), ux, uz, y, yaw, group=g); put(hair, sphere(0, 0, 1.64, 0.115, 6, 3, 0.7), ux, uz, y, yaw, group=g)

def umbrella(ux, uz, y, g):
    a, b = RNG.choice(M_UMB); yaw = RNG.uniform(0, 6.28); tilt = RNG.uniform(-0.12, 0.12)
    n = 8; r = 1.05; top = 2.15
    put(M_POST, cyl(0, 0, 0, top, 0.025, 0.025, 6, False), ux, uz, y, yaw, group=g)
    for i in range(n):   # alternating gore panels
        a0 = 2 * math.pi * i / n; a1 = 2 * math.pi * (i + 1) / n
        v = [(0, 0, top + 0.28), (r * math.cos(a0), r * math.sin(a0), top), (r * math.cos(a1), r * math.sin(a1), top)]
        put(a if i % 2 == 0 else b, (v, [(0, 1, 2)]), ux, uz, y, yaw, group=g)
        put(a if i % 2 == 0 else b, (v, [(0, 2, 1)]), ux, uz, y, yaw, group=g)

def towel(ux, uz, y, g):
    put(RNG.choice(M_CLOTH), box(0, 0, 0.02, 0.8, 1.6, 0.03), ux, uz, y, RNG.uniform(0, 3.14), group=g)

def lounger(ux, uz, y, yaw, g):
    m = RNG.choice(M_CLOTH)
    put(m, [box(0, 0, 0.22, 0.6, 1.0, 0.08), ], ux, uz, y, yaw, group=g)
    v, f = box(-0.55, 0, 0.45, 0.6, 0.6, 0.06); v = [(p[0], p[1], p[2] + (p[0] + 0.55) * 0.9) for p in v]; put(m, (v, f), ux, uz, y, yaw, group=g)

def bench(ux, uz, y, yaw, g):
    put(M_BENCH, [box(0, 0, 0.45, 1.8, 0.5, 0.06), box(-0.0, -0.27, 0.75, 1.8, 0.05, 0.4)], ux, uz, y, yaw, group=g)
    put(M_BLACK, [box(0.8, 0, 0.22, 0.06, 0.4, 0.44), box(-0.8, 0, 0.22, 0.06, 0.4, 0.44)], ux, uz, y, yaw, group=g)

def vnet(ux, uz, y, yaw, g):
    put(M_POST, [cyl(-4.3, 0, 0, 2.5, 0.05, 0.05, 6), cyl(4.3, 0, 0, 2.5, 0.05, 0.05, 6)], ux, uz, y, yaw, group=g)
    put(M_NET, [box(0, 0, 2.0, 8.6, 0.02, 0.9)], ux, uz, y, yaw, group=g)

def sup_rack(ux, uz, y, yaw, g):
    put(M_BENCH, [box(0, 0, 0.5, 4.5, 0.12, 0.12), box(-2.1, 0, 0.25, 0.12, 0.12, 0.5), box(2.1, 0, 0.25, 0.12, 0.12, 0.5)], ux, uz, y, yaw, group=g)
    for i in range(5):
        v, f = box(0, -0.3 + 0.15 * i, 0.9, 3.3, 0.07, 0.7); put(RNG.choice([M_BOARD, M_CLOTH[0], M_CLOTH[2], M_WHITE, M_CLOTH[7]]), (v, f), ux, uz, y, yaw, group=g)

def buoy(ux, uz, g):
    m = M_BUOY_O if RNG.random() < 0.5 else M_BUOY_W
    put(m, [sphere(0, 0, 0.05, 0.32, 8, 4, 0.85)], ux, uz, 0.0, group=g)

# ------------------------------------------------------------------------------------------------------------------ 1) resort floating boardwalk
bw = [p for p in PIERS if p[0] == 3]
g_bw = "boardwalk-furniture"
centre = (1030.0, 40.0)    # marina interior (Unity X, Z): the outer side of the boardwalk faces away from it
nb = nl = 0
for kind, w, pts in bw:
    path = [to_u(p) for p in pts]
    for (p, ang) in resample(path, 14.0):
        nx, nz = -math.sin(ang), math.cos(ang)
        sgn = 1 if ((p[0] + nx - centre[0]) ** 2 + (p[1] + nz - centre[1]) ** 2) > ((p[0] - nx - centre[0]) ** 2 + (p[1] - nz - centre[1]) ** 2) else -1
        off = w * 0.5 - 0.35; ux, uz = p[0] + nx * sgn * off, p[1] + nz * sgn * off
        y = rayY(DECK, ux, uz)
        if y is None: y = rayY(DECK, p[0], p[1])
        if y is None: continue
        lamp(ux, uz, y, g_bw); nl += 1
    for (p, ang) in resample(path, 6.0):
        nx, nz = -math.sin(ang), math.cos(ang)
        sgn = 1 if ((p[0] + nx - centre[0]) ** 2 + (p[1] + nz - centre[1]) ** 2) > ((p[0] - nx - centre[0]) ** 2 + (p[1] - nz - centre[1]) ** 2) else -1
        ux, uz = p[0] + nx * sgn * (w * 0.5 - 0.15), p[1] + nz * sgn * (w * 0.5 - 0.15)
        y = rayY(DECK, ux, uz)
        if y is not None and (int(p[0] * 10) % 3 == 0): bollard(ux, uz, y, g_bw)
    # transient boats on the outer edge, bow/stern parallel to the walk
    for (p, ang) in resample(path, 17.0):
        if RNG.random() > 0.62: continue
        nx, nz = -math.sin(ang), math.cos(ang)
        sgn = 1 if ((p[0] + nx - centre[0]) ** 2 + (p[1] + nz - centre[1]) ** 2) > ((p[0] - nx - centre[0]) ** 2 + (p[1] - nz - centre[1]) ** 2) else -1
        ux, uz = p[0] + nx * sgn * (w * 0.5 + 2.6), p[1] + nz * sgn * (w * 0.5 + 2.6)
        if not TER.water(ux, -uz): continue
        if rayY(DECK, ux, uz) is not None: continue
        place_boat(ux, uz, ang + (0 if RNG.random() < 0.5 else math.pi), "boardwalk-boats"); nb += 1
print("boardwalk: lamps", nl, "boats", nb)

# ------------------------------------------------------------------------------------------------------------------ 2) City Beach / Independence Point
g_cb = "city-beach"
def shore_z(x, zlo=150.0, zhi=300.0):
    """Unity Z of the waterline scanning north from the lake at X = x (web wz = -Z)."""
    z = zlo
    while z < zhi:
        if not TER.water(x, -z): return z
        z += 1.0
    return None
# swim-area buoy line, 45 m offshore from the Independence Point steps (x ~ 815) to North Idaho College (x ~ 690): the designated swimming area
nbuoy = 0
for x in [690 + i * 6.0 for i in range(0, 22)]:
    sz = shore_z(x)
    if sz is None: continue
    buoy(x, sz - 45.0, g_cb); nbuoy += 1
# beach: sand sits on Astra's meshes; every placement is ray cast, so nothing floats
nu = nt = nl2 = npp = 0
for x0, x1 in ((690, 806), (864, 912)):
    x = x0
    while x < x1:
        z = 200.0
        spots = []
        while z < 266:
            y = rayY(SAND, x, z)
            if y is not None and y > 1.2 and y < 3.8: spots.append((z, y))
            z += 1.0
        x += 3.0
        if not spots: continue
        # umbrellas / towels / loungers a few metres up the sand, away from the waterline; people around them
        if RNG.random() < 0.75:
            z, y = spots[min(len(spots) - 1, int(len(spots) * RNG.uniform(0.15, 0.6)))]
            ux = x + RNG.uniform(-1, 1)
            y2 = rayY(SAND, ux, z)
            if y2 is None: continue
            umbrella(ux, z, y2, g_cb); nu += 1
            towel(ux + 1.3, z + RNG.uniform(-0.5, 0.5), rayY(SAND, ux + 1.3, z) or y2, g_cb); nt += 1
            if RNG.random() < 0.5: lounger(ux - 1.2, z, rayY(SAND, ux - 1.2, z) or y2, RNG.uniform(-0.3, 0.3), g_cb)
            for k in range(RNG.choice([1, 2, 2, 3])):
                px, pz = ux + RNG.uniform(-2.2, 2.2), z + RNG.uniform(-1.8, 1.8); py = rayY(SAND, px, pz)
                if py is not None: person(px, pz, py, RNG.uniform(0, 6.28), g_cb, sit=RNG.random() < 0.5); npp += 1
        # a few bathers at the waterline
        if RNG.random() < 0.25:
            z, y = spots[0]; py = rayY(SAND, x, z)
            if py is not None: person(x, z, py, RNG.uniform(0, 6.28), g_cb)
# volleyball courts, SUP racks, benches on the promenade edge
for ux, uz in ((745.0, 240.0), (770.0, 239.0)):
    y = rayY(SAND, ux, uz)
    if y is not None: vnet(ux, uz, y, 0.0, g_cb)
for ux, uz in ((795.0, 247.0), (878.0, 214.0)):
    y = rayY(SAND, ux, uz)
    if y is not None: sup_rack(ux, uz, y, 0.0, g_cb)
for ux in range(700, 806, 14):
    for uz in (256.0, 252.0, 248.0):
        y = rayY(SAND, ux, uz)
        if y is not None and y > 2.4: bench(ux, uz, y, math.pi / 2, g_cb); break
for ux in range(704, 806, 22):
    for uz in (257.0, 254.0, 251.0):
        y = rayY(SAND, ux, uz)
        if y is not None and y > 2.4: lamp(ux + 3, uz, y, g_cb); break
print("city beach: buoys", nbuoy, "umbrellas", nu, "towels", nt, "people", npp)

# ------------------------------------------------------------------------------------------------------------------ write objects
root_objs = []
for key, c in ACC.cells.items():
    me = bpy.data.meshes.new("cdaw_cell_%d_%d" % key); verts = []; faces = []; fm = []; slots = []
    for i, (mn, (m, v, f)) in enumerate(c["mats"].items()):
        o = len(verts); slots.append(m)
        verts.extend([(-p[0], -p[1], p[2]) for p in v])     # F -> Blender: rotate 180 deg about Z (Unity X,Z -> -X,-Z)
        faces.extend([tuple(j + o for j in ff) for ff in f]); fm.extend([i] * len(f))
    me.from_pydata(verts, [], faces)
    for m in slots: me.materials.append(m)
    me.update()
    for p, i in zip(me.polygons, fm): p.material_index = i
    me.polygons.foreach_set("use_smooth", [False] * len(me.polygons))
    ob = bpy.data.objects.new("cdaw_cell_%d_%d" % key, me); bpy.context.scene.collection.objects.link(ob); root_objs.append(ob)
print("objects", len(root_objs), "tris", sum(len(o.data.polygons) for o in root_objs))

hulls = []
for g, b in BB.items():
    pad = 0.5; x0, z0, x1, z1 = b[0] - pad, b[1] - pad, b[2] + pad, b[3] + pad
    # web frame: wz = -Unity Z; polygon CCW in web
    hulls.append({"name": "CDA_WATERFRONT__" + g, "kind": "prop", "hull": [round(x0, 2), round(-z0, 2), round(x1, 2), round(-z0, 2), round(x1, 2), round(-z1, 2), round(x0, 2), round(-z1, 2)],
                  "z0": round(b[4], 2), "z1": round(b[5], 2)})
json.dump({"version": 1, "hulls": hulls, "note": "cda-waterfront-east: props only (kind prop = ground stamp, no OSM removal)"}, open(os.path.join(OUT_DIR, "cda-waterfront-east.json"), "w"), indent=1)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "cda-waterfront-east_master.blend"), copy=True)
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT_DIR, "cda-waterfront-east.glb"), export_format="GLB", export_apply=True, export_materials="EXPORT", export_yup=True)
print("DONE")
