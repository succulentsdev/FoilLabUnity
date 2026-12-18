"""Tenth Avenue Marine Terminal + Barrio Logan waterfront. Run:
D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P build_tenth_ave_terminal.py [-- nopreview | view=<name>] [--retex]
Real-metre model (X east, Y north, Z up), origin = anchor (32.6985, -117.1535), Z = 0 the bay water line.
The wharf edge is traced from the game's DEM land mask (mid DEM, 15.6 m px: smoothed hard, pushed 5 m seaward so the deck overhangs the coarse terrain edge) and swept with a
concrete wharf face (cap beam, recessed face, algae band), fender piles, hung rubber fenders, bollards, ladders, crane rails, light masts; riprap (authored breakwater rocks) at both ends.
Then transit sheds, the silo battery, harbour cranes, container stacks and a small park + pier near the bridge end."""
import sys, os, math, random, struct
MYDIR = HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE)); sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(os.path.dirname(HERE), "_shared"))
from sd_common import *
import bpy, bmesh, numpy as np
from mathutils import Vector
import make_textures, palms

ID = "tenth-ave-terminal"
SCR = r"C:\Users\Grant\AppData\Local\Temp\claude\s\039730148563\scratchpad\blendassets\tenth-ave-terminal"
A = Anchor(32.6985, -117.1535)
X0, X1 = -575.0, 505.0                                  # wharf coverage in x
WHARF_X = (-400.0, 335.0)                               # concrete wharf between these x; riprap outside
if not os.path.exists(os.path.join(make_textures.TEX, "tw_fascia.jpg")) or "--retex" in sys.argv: make_textures.make_all()
for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
rnd = random.Random(7)
def hashf(a, b=0): x = (a * 73856093) ^ (b * 19349663); x = (x ^ (x >> 13)) * 1274126177 & 0xffffffff; return ((x ^ (x >> 16)) & 0xffff) / 65536.0

# ---- materials ----------------------------------------------------------------------------------------------------------------------------
_mats = {}
def mat(name, tex=None, rgb=None, rough=0.8, metal=0.0, emit=None):
    if name in _mats: return _mats[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    if tex:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(os.path.join(make_textures.TEX, tex + ".jpg"), check_existing=True)
        t.image.colorspace_settings.name = "sRGB"; t.interpolation = "Linear"
        nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    else:
        b.inputs["Base Color"].default_value = tuple((c / 255.0) ** 2.2 for c in rgb) + (1,)
    b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if emit:
        b.inputs["Emission Color"].default_value = tuple((c / 255.0) ** 2.2 for c in emit[0]) + (1,); b.inputs["Emission Strength"].default_value = emit[1]
    _mats[name] = m; return m

MATS = {
    "fascia": lambda: mat("tw_fascia", "tw_fascia", rough=0.92),
    "asphalt": lambda: mat("tw_asphalt", "tw_asphalt", rough=0.95),
    "conc": lambda: mat("tw_concrete", "tw_concrete", rough=0.9),
    "swall": lambda: mat("tw_shedwall", "tw_shedwall", rough=0.6, metal=0.15),
    "swall2": lambda: mat("tw_shedwall2", "tw_shedwall2", rough=0.6, metal=0.15),
    "roof": lambda: mat("tw_roof", "tw_roof", rough=0.55, metal=0.2),
    "door": lambda: mat("tw_door", "tw_door", rough=0.5, metal=0.4),
    "doorb": lambda: mat("tw_door_b", "tw_door_b", rough=0.5, metal=0.4),
    "doorg": lambda: mat("tw_door_g", "tw_door_g", rough=0.5, metal=0.4),
    "doorr": lambda: mat("tw_door_r", "tw_door_r", rough=0.5, metal=0.4),
    "sign": lambda: mat("tw_sign", rgb=(52, 84, 124), rough=0.6),
    "silo": lambda: mat("tw_silo", "tw_silo", rough=0.85),
    "pile": lambda: mat("tw_pile", "tw_pile", rough=0.9),
    "timber": lambda: mat("tw_timber", "tw_timber", rough=0.9),
    "grass": lambda: mat("tw_grass", "tw_grass", rough=0.95),
    "cwhite": lambda: mat("tw_cont_white", "tw_cont_white", rough=0.5, metal=0.2),
    "cblue": lambda: mat("tw_cont_blue", "tw_cont_blue", rough=0.5, metal=0.2),
    "cgrey": lambda: mat("tw_cont_grey", "tw_cont_grey", rough=0.5, metal=0.2),
    "rubber": lambda: mat("tw_rubber", rgb=(34, 34, 36), rough=0.9),
    "bollard": lambda: mat("tw_bollard", rgb=(66, 62, 58), rough=0.6, metal=0.6),
    "metal": lambda: mat("tw_metal", rgb=(176, 180, 184), rough=0.45, metal=0.6),
    "dmetal": lambda: mat("tw_darkmetal", rgb=(58, 60, 64), rough=0.5, metal=0.6),
    "glass": lambda: mat("tw_glass", rgb=(92, 116, 138), rough=0.08, metal=0.6),
    "crane": lambda: mat("tw_crane", rgb=(112, 140, 168), rough=0.55, metal=0.3),
    "cranegrey": lambda: mat("tw_cranegrey", rgb=(150, 154, 158), rough=0.5, metal=0.4),
    "yellow": lambda: mat("tw_yellow", rgb=(214, 188, 70), rough=0.6),
    "louver": lambda: mat("tw_louver", rgb=(96, 100, 104), rough=0.6, metal=0.5),
    "rail": lambda: mat("tw_rail", rgb=(120, 120, 122), rough=0.5, metal=0.7),
    "blueline": lambda: mat("tw_blueline", rgb=(74, 112, 170), rough=0.8),
    "yline": lambda: mat("tw_yline", rgb=(214, 196, 90), rough=0.8),
    "lamp": lambda: mat("tw_lamp", rgb=(236, 232, 220), rough=0.4, emit=((255, 240, 200), 0.4)),
    "rockbase": lambda: mat("tw_rockbase", rgb=(132, 128, 120), rough=0.95),
    "bwrock": lambda: BW_MAT,
    "leaf": lambda: mat("tw_leaf", rgb=(70, 104, 50), rough=0.8),
}

# ---- mesh accumulator + primitives -------------------------------------------------------------------------------------------------------------
class M:
    def __init__(s, key): s.key = key; s.bm = bmesh.new(); s.uvl = s.bm.loops.layers.uv.new("UVMap")
    def face(s, pts, uvs, up=None):
        vs = [s.bm.verts.new(p) for p in pts]
        try: f = s.bm.faces.new(vs)
        except ValueError:
            for v in vs: s.bm.verts.remove(v)
            return
        if up is not None:
            f.normal_update(); n = f.normal
            if n[0] * up[0] + n[1] * up[1] + n[2] * up[2] < 0: f.normal_flip()
        for l in f.loops: l[s.uvl].uv = uvs[vs.index(l.vert)]      # after a flip the loop order differs: map UVs by vertex
_meshes = {}
def MK(k):
    if k not in _meshes: _meshes[k] = M(k)
    return _meshes[k]
def Q(key, pts, uvs, up=None): MK(key).face(pts, uvs, up)

def wallq(key, p, q, z0, z1, n, tile=4.0, u0=0.0, vt=None):
    """Vertical quad between 2-D points p, q (z0..z1), outward normal n (xy). UV in real metres / tile."""
    L = math.hypot(q[0] - p[0], q[1] - p[1]); vt = vt or tile
    Q(key, [(p[0], p[1], z0), (q[0], q[1], z0), (q[0], q[1], z1), (p[0], p[1], z1)], [(u0 / tile, z0 / vt), ((u0 + L) / tile, z0 / vt), ((u0 + L) / tile, z1 / vt), (u0 / tile, z1 / vt)], (n[0], n[1], 0))

def box(key, cx, cy, yaw, hx, hy, z0, z1, tile=4.0, top=True, bottom=False):
    c, s_ = math.cos(yaw), math.sin(yaw)
    P = [(cx + c * x - s_ * y, cy + s_ * x + c * y) for x, y in ((-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy))]
    for i in range(4):
        a, b = P[i], P[(i + 1) % 4]; L = math.hypot(b[0] - a[0], b[1] - a[1]); nx, ny = (b[1] - a[1]) / L, -(b[0] - a[0]) / L
        Q(key, [(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], [(0, z0 / tile), (L / tile, z0 / tile), (L / tile, z1 / tile), (0, z1 / tile)], (nx, ny, 0))
    if top: Q(key, [(p[0], p[1], z1) for p in P], [(p[0] / tile, p[1] / tile) for p in P], (0, 0, 1))
    if bottom: Q(key, [(p[0], p[1], z0) for p in P], [(p[0] / tile, p[1] / tile) for p in P], (0, 0, -1))

def cyl(key, cx, cy, r0, r1, z0, z1, n=8, tile=1.0, cap=True, reps=None, vt=None):
    reps = reps or n; vt = vt or tile
    for k in range(n):
        a0, a1 = 2 * math.pi * k / n, 2 * math.pi * (k + 1) / n; am = (a0 + a1) / 2
        Q(key, [(cx + r0 * math.cos(a0), cy + r0 * math.sin(a0), z0), (cx + r0 * math.cos(a1), cy + r0 * math.sin(a1), z0), (cx + r1 * math.cos(a1), cy + r1 * math.sin(a1), z1), (cx + r1 * math.cos(a0), cy + r1 * math.sin(a0), z1)],
          [(reps * k / n, z0 / vt), (reps * (k + 1) / n, z0 / vt), (reps * (k + 1) / n, z1 / vt), (reps * k / n, z1 / vt)], (math.cos(am), math.sin(am), 0))
    if cap: Q(key, [(cx + r1 * math.cos(2 * math.pi * k / n), cy + r1 * math.sin(2 * math.pi * k / n), z1) for k in range(n)], [(0.5 + 0.5 * math.cos(2 * math.pi * k / n), 0.5 + 0.5 * math.sin(2 * math.pi * k / n)) for k in range(n)], (0, 0, 1))

def rodq(key, a, b, hw, hh=None, up=(0, 0, 1)):
    hh = hh or hw
    d = Vector(b) - Vector(a); L = d.length
    if L < 1e-6: return
    d.normalize(); w = d.cross(Vector(up)); w = w.normalized() if w.length > 1e-6 else Vector((1, 0, 0)); h = w.cross(d).normalized()
    c4 = [(-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh)]
    ra = [Vector(a) + w * x + h * y for x, y in c4]; rb = [Vector(b) + w * x + h * y for x, y in c4]
    for i in range(4):
        j = (i + 1) % 4; mid = (ra[i] + ra[j]) / 2 - Vector(a)
        Q(key, [tuple(ra[i]), tuple(ra[j]), tuple(rb[j]), tuple(rb[i])], [(0, 0), (0.1, 0), (0.1, L), (0, L)], tuple(mid))
    Q(key, [tuple(ra[k]) for k in range(4)], [(0, 0), (0.1, 0), (0.1, 0.1), (0, 0.1)], tuple(-d)); Q(key, [tuple(rb[k]) for k in range(4)], [(0, 0), (0.1, 0), (0.1, 0.1), (0, 0.1)], tuple(d))

def tube(key, a, b, r, n=10, tile=1.0, caps=True):
    """Round bar a -> b, radius r."""
    d = Vector(b) - Vector(a); L = d.length
    if L < 1e-6: return
    d.normalize(); ref = Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((1, 0, 0))
    w = d.cross(ref).normalized(); h = d.cross(w).normalized()
    ring = lambda base, k: base + (w * math.cos(2 * math.pi * k / n) + h * math.sin(2 * math.pi * k / n)) * r
    for k in range(n):
        p0, p1 = ring(Vector(a), k), ring(Vector(a), k + 1); q0, q1 = ring(Vector(b), k), ring(Vector(b), k + 1)
        mid = (p0 + p1) / 2 - Vector(a)
        Q(key, [tuple(p0), tuple(p1), tuple(q1), tuple(q0)], [(k / n * 2, 0), ((k + 1) / n * 2, 0), ((k + 1) / n * 2, L / tile), (k / n * 2, L / tile)], tuple(mid))
    if caps:
        Q(key, [tuple(ring(Vector(a), k)) for k in range(n)], [(0.5 + 0.5 * math.cos(2 * math.pi * k / n), 0.5 + 0.5 * math.sin(2 * math.pi * k / n)) for k in range(n)], tuple(-d))
        Q(key, [tuple(ring(Vector(b), k)) for k in range(n)], [(0.5 + 0.5 * math.cos(2 * math.pi * k / n), 0.5 + 0.5 * math.sin(2 * math.pi * k / n)) for k in range(n)], tuple(d))

# ---- DEM grid + land mask ---------------------------------------------------------------------------------------------------------------------
GX = np.arange(-700, 521, 2.0); GY = np.arange(-580, 201, 2.0)
os.makedirs(SCR, exist_ok=True); _cache = os.path.join(SCR, "dem2.npz")
if os.path.exists(_cache):
    d_ = np.load(_cache); GH, GW = d_["H"], d_["W"]
else:
    GH = np.zeros((len(GY), len(GX)), np.float32); GW = np.zeros_like(GH)
    for j, y in enumerate(GY):
        for i, x in enumerate(GX):
            w, h = dem(*A.latlon(x, y)); GH[j, i] = h; GW[j, i] = 1 if w else 0
    np.savez(_cache, H=GH, W=GW, GX=GX, GY=GY)
LAND = 1.0 - GW
def blur(a, k, passes):
    for _ in range(passes):
        for ax in (0, 1): a = sum(np.roll(a, s, axis=ax) for s in range(-k, k + 1)) / (2 * k + 1)
    return a
LS = blur(LAND, 2, 3)
HS = blur(GH * LAND, 3, 3) / np.maximum(blur(LAND, 3, 3), 1e-3)
def hbil(F, x, y):
    fx = (np.asarray(x, float) - GX[0]) / 2.0; fy = (np.asarray(y, float) - GY[0]) / 2.0
    i = np.clip(np.floor(fx).astype(int), 0, len(GX) - 2); j = np.clip(np.floor(fy).astype(int), 0, len(GY) - 2); tx, ty = fx - i, fy - j
    return (F[j, i] * (1 - tx) * (1 - ty) + F[j, i + 1] * tx * (1 - ty) + F[j + 1, i] * (1 - tx) * ty + F[j + 1, i + 1] * tx * ty)
def landq(x, y): return float(hbil(LS, x, y)) > 0.5
def Gz(x, y):
    if GX[0] < x < GX[-1] and GY[0] < y < GY[-1]: return float(hbil(HS, x, y))
    return dem(*A.latlon(x, y))[1]

def contour(F, lv):
    H_, W_ = F.shape; pts = {}; adj = {}
    def cross(k, a, b, pa, pb):
        if (a - lv) * (b - lv) < 0:
            t = (lv - a) / (b - a); pts[k] = (pa[0] + (pb[0] - pa[0]) * t, pa[1] + (pb[1] - pa[1]) * t); return True
        return False
    for j in range(H_ - 1):
        for i in range(W_ - 1):
            c = [F[j, i], F[j, i + 1], F[j + 1, i + 1], F[j + 1, i]]
            if all(v > lv for v in c) or all(v < lv for v in c): continue
            xy = [(GX[i], GY[j]), (GX[i + 1], GY[j]), (GX[i + 1], GY[j + 1]), (GX[i], GY[j + 1])]
            ks = [("h", i, j), ("v", i + 1, j), ("h", i, j + 1), ("v", i, j)]
            ed = []
            for e in range(4):
                a, b = e, (e + 1) % 4
                if ks[e] in pts or cross(ks[e], c[a], c[b], xy[a], xy[b]): ed.append(ks[e])
            if len(ed) == 2: segs = [(ed[0], ed[1])]
            elif len(ed) == 4: segs = [(ed[0], ed[1]), (ed[2], ed[3])]
            else: continue
            for p, q in segs: adj.setdefault(p, []).append(q); adj.setdefault(q, []).append(p)
    loops = []; seen = set()
    for k0 in adj:
        if k0 in seen: continue
        loop = [k0]; seen.add(k0); prev = None; cur = k0
        while True:
            nx = [n for n in adj[cur] if n != prev and n not in seen]
            if not nx: break
            prev, cur = cur, nx[0]; seen.add(cur); loop.append(cur)
        loops.append(np.array([pts[k] for k in loop]))
    return loops

def resample(P, step):
    d = np.hypot(*np.diff(P, axis=0).T); s = np.concatenate([[0], np.cumsum(d)]); n = max(2, int(s[-1] / step))
    t = np.linspace(0, s[-1], n + 1)
    return np.stack([np.interp(t, s, P[:, 0]), np.interp(t, s, P[:, 1])], 1)
def smooth_pts(P, passes):
    for _ in range(passes): P = np.vstack([P[:1], (P[:-2] + 2 * P[1:-1] + P[2:]) / 4, P[-1:]])
    return P

# the shore run: longest contour piece inside the coverage box, travelling so that land is on the left (water on the right = SW)
best = None
for L_ in contour(LS, 0.5):
    if len(L_) < 40: continue
    ok = (L_[:, 0] > X0 - 40) & (L_[:, 0] < X1 + 40) & (L_[:, 1] > -570) & (L_[:, 1] < 190)
    if ok.sum() < 40: continue
    seg = L_[ok]
    if best is None or len(seg) > len(best): best = seg
P0 = resample(best, 2.0)
T0 = P0[-1] - P0[0]
if T0[0] < 0: P0 = P0[::-1]                                                 # travel toward +x (SE)
P0 = smooth_pts(P0, 34)
P0 = P0[(P0[:, 0] >= X0) & (P0[:, 0] <= X1)]
T = np.gradient(P0, axis=0); T /= np.hypot(T[:, 0], T[:, 1])[:, None] + 1e-9
N = np.stack([T[:, 1], -T[:, 0]], 1)                                         # right of travel = water (SW)
OUT_OFF = 8.0
P = P0 + N * OUT_OFF
T = np.gradient(P, axis=0); T /= np.hypot(T[:, 0], T[:, 1])[:, None] + 1e-9
N = np.stack([T[:, 1], -T[:, 0]], 1)
s = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(P, axis=0).T))]); NP = len(P)
inl = P0 - N * 10.0
hraw = np.array([float(hbil(HS, q[0], q[1])) for q in inl]); k_ = 15
hc = np.convolve(np.pad(np.clip(hraw, 2.6, 3.3), k_, mode="edge"), np.ones(2 * k_ + 1) / (2 * k_ + 1), mode="valid") + 0.05
print("shore run", NP, "pts", round(s[-1]), "m  x", P[0, 0], P[-1, 0], " hc", hc.min(), hc.max())
STYLE = ["wharf" if WHARF_X[0] <= P[i, 0] <= WHARF_X[1] else "rip" for i in range(NP)]
def at(i, d): return (P[i, 0] + N[i, 0] * d, P[i, 1] + N[i, 1] * d)
def idx_x(x): return int(np.argmin(np.abs(P[:, 0] - x)))
def idx_s(sv): return int(min(NP - 1, np.searchsorted(s, sv)))

# ---- wharf / revetment sweep ------------------------------------------------------------------------------------------------------------------
def strip(key, i, d0, z0, d1, z1, hint, tile=8.0, v0=None, v1=None, vt=None):
    """One profile segment (d0,z0)->(d1,z1) swept between samples i, i+1. UV u = arc/tile; v = d or z in metres / vt."""
    a, b = at(i, d0), at(i + 1, d0); c, e = at(i + 1, d1), at(i, d1)
    za0, zb0 = (z0(i), z0(i + 1)) if callable(z0) else (z0, z0)
    za1, zb1 = (z1(i), z1(i + 1)) if callable(z1) else (z1, z1)
    vt = vt or tile
    if v0 is None: va, vb = (d0 if hint[2] > 0.5 else za0) / vt, (d1 if hint[2] > 0.5 else za1) / vt
    else: va, vb = v0, v1
    Q(key, [(a[0], a[1], za0), (b[0], b[1], zb0), (c[0], c[1], zb1), (e[0], e[1], za1)], [(s[i] / tile, va), (s[i + 1] / tile, va), (s[i + 1] / tile, vb), (s[i] / tile, vb)], hint)

def sweep(i):
    h0, h1 = hc[i], hc[i + 1]; H = lambda k: (lambda j: hc[j] + k)
    ni = (N[i, 0], N[i, 1])
    if STYLE[i] == "wharf":
        strip("asphalt", i, -34.0, lambda j: hc[j] - 0.4, -32.0, lambda j: hc[j] + 0.02, (0, 0, 1), 8.0)
        strip("asphalt", i, -32.0, lambda j: hc[j] + 0.02, -1.5, lambda j: hc[j] + 0.02, (0, 0, 1), 8.0)
        strip("conc", i, -1.5, lambda j: hc[j] + 0.02, -1.5, lambda j: hc[j] + 0.20, (-ni[0], -ni[1], 0), 4.0, 0, 0.18)
        strip("conc", i, -1.5, lambda j: hc[j] + 0.20, 0.0, lambda j: hc[j] + 0.20, (0, 0, 1), 4.0)
        for (da, za, db, zb) in ((0.0, lambda j: hc[j] + 0.20, 0.0, lambda j: hc[j] - 0.85), (0.0, lambda j: hc[j] - 0.85, -0.3, lambda j: hc[j] - 0.85), (-0.3, lambda j: hc[j] - 0.85, -0.3, lambda j: -1.4)):
            a, b = at(i, da), at(i + 1, da); c, e = at(i + 1, db), at(i, db)
            zA = (za(i), za(i + 1)); zB = (zb(i), zb(i + 1)) if callable(zb) else (zb, zb)
            hint = (ni[0], ni[1], 0) if da == db else (0, 0, -1)
            vz = lambda z: (z + 1.4) / 5.2
            Q("fascia", [(a[0], a[1], zA[0]), (b[0], b[1], zA[1]), (c[0], c[1], zB[1]), (e[0], e[1], zB[0])],
              [(s[i] / 8.0, vz(zA[0])), (s[i + 1] / 8.0, vz(zA[1])), (s[i + 1] / 8.0, vz(zB[1])), (s[i] / 8.0, vz(zB[0]))], hint)
        # crane rails, blue and yellow painted lines
        for dd, w_, key, rz in ((-3.0, 0.14, "rail", 0.07), (-13.0, 0.14, "rail", 0.07), (-5.4, 0.12, "blueline", 0.012), (-2.1, 0.10, "yline", 0.012)):
            strip(key, i, dd - w_, lambda j, rz=rz: hc[j] + 0.02 + rz, dd + w_, lambda j, rz=rz: hc[j] + 0.02 + rz, (0, 0, 1), 4.0)
    else:
        # revetment: concrete cap path + riprap wedge
        strip("conc", i, -7.0, lambda j: hc[j] - 0.3, -5.0, lambda j: hc[j] + 0.02, (0, 0, 1), 4.0)
        strip("conc", i, -5.0, lambda j: hc[j] + 0.02, 0.1, lambda j: hc[j] + 0.02, (0, 0, 1), 4.0)
        strip("conc", i, 0.1, lambda j: hc[j] + 0.02, 0.1, lambda j: hc[j] - 0.4, (ni[0], ni[1], 0), 4.0, 0, 0.4)
        w0 = h0 * 1.5 + 1.6; w1 = h1 * 1.5 + 1.6
        a, b = at(i, 0.0), at(i + 1, 0.0); c, e = at(i + 1, w1), at(i, w0)
        Q("rockbase", [(a[0], a[1], h0 - 0.9), (b[0], b[1], h1 - 0.9), (c[0], c[1], -1.0), (e[0], e[1], -1.0)], [(s[i] / 3, 0), (s[i + 1] / 3, 0), (s[i + 1] / 3, 1), (s[i] / 3, 1)], (ni[0] * 0.6, ni[1] * 0.6, 1.0))

for i in range(NP - 1): sweep(i)

# ---- riprap: breakwater_coast.glb rock band, cut into chunks (as marina-park-south) -----------------------------------------------------------
BW_FILE = r"C:\Users\Grant\Desktop\FoilLabUnity\ArtSource\VenueProps\breakwater_coast.glb"
BW_SC = 0.64
def load_bw_chunks():
    before = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=BW_FILE)
    new = [o for o in bpy.data.objects if o not in before]; ob = [o for o in new if o.type == "MESH"][0]
    mat_ = ob.data.materials[0]; mat_.name = "bw_rock"
    for im in bpy.data.images:
        if im.size[0] > 512 and im.name.startswith("Image_"): im.scale(512, 512)           # the rock set's ORM / normal maps: PNG-heavy, 512 is plenty at 100 m
        elif im.size[0] > 1024: im.scale(1024, 1024)
    me = ob.data; me.calc_loop_triangles(); uvd = me.uv_layers.active.data; mw = ob.matrix_world
    bins = {}
    for t in me.loop_triangles:
        ps = [mw @ me.vertices[v].co for v in t.vertices]; c = sum((p for p in ps), Vector()) / 3
        if c.y < 1.6: continue
        k = int((c.x + 48.2) // 4.0)
        if k < 2 or k > 20: continue
        bins.setdefault(k, []).append((ps, [tuple(uvd[l].uv) for l in t.loops]))
    chunks = []
    for k in sorted(bins)[::2]:
        xc = -48.2 + k * 4.0 + 2.0; vs = {}; vl = []; fs = []; uvs = []
        for ps, uv in bins[k]:
            f = []
            for p in ps:
                key = (round(p.x, 3), round(p.y, 3), round(p.z, 3))
                if key not in vs: vs[key] = len(vl); vl.append((p.x - xc, p.y, p.z))
                f.append(vs[key])
            fs.append(f); uvs.append(uv)
        m = bpy.data.meshes.new("bwchunk"); m.from_pydata(vl, [], fs); u = m.uv_layers.new(name="UVMap")
        for pi, poly in enumerate(m.polygons):
            for li, l in enumerate(poly.loop_indices): u.data[l].uv = uvs[pi][li]
        o2 = bpy.data.objects.new("bwchunk", m); bpy.context.scene.collection.objects.link(o2)
        d = o2.modifiers.new("dec", "DECIMATE"); d.ratio = 0.16; d.use_collapse_triangulate = True
        bpy.context.view_layer.update(); ev = o2.evaluated_get(bpy.context.evaluated_depsgraph_get()); me2 = ev.to_mesh()
        uu = me2.uv_layers[0].data
        chunks.append([([tuple(me2.vertices[v].co) for v in p.vertices], [tuple(uu[l].uv) for l in p.loop_indices]) for p in me2.polygons])
        ev.to_mesh_clear(); bpy.data.objects.remove(o2, do_unlink=True); bpy.data.meshes.remove(m)
    for o in new: bpy.data.objects.remove(o, do_unlink=True)
    print("bw chunks", len(chunks), "tris/chunk", [len(c) for c in chunks])
    return mat_, chunks
BW_MAT, BW_CHUNKS = load_bw_chunks()
STEP = 4.0 * BW_SC
pos = 1.0
while pos < s[-1] - 1.0:
    i = idx_s(pos)
    if STYLE[i] == "rip":
        ch = BW_CHUNKS[int(hashf(int(pos * 10), 11) * len(BW_CHUNKS)) % len(BW_CHUNKS)]; sc = BW_SC * (0.92 + 0.16 * hashf(int(pos * 7), 3))
        t_, n_ = T[i], N[i]; base = P[i]; z0 = hc[i] - 0.2
        for ps, uv in ch:
            pts = []
            for (x, y, z) in ps:
                d_ = -0.2 + sc * (10.5 - y)
                pts.append((base[0] + t_[0] * x * sc + n_[0] * d_, base[1] + t_[1] * x * sc + n_[1] * d_, z0 + sc * (z - 3.4)))
            MK("bwrock").face(pts, uv, None)
    pos += STEP * 0.92

# ---- wharf furniture --------------------------------------------------------------------------------------------------------------------------
def lamp_mast(x, y, z, yaw, H=16.0):
    cyl("dmetal", x, y, 0.30, 0.18, z, z + H, 10, 1.0, cap=False)
    cyl("conc", x, y, 0.5, 0.5, z, z + 0.5, 8, 1.0)
    ax, ay = math.cos(yaw), math.sin(yaw)
    rodq("dmetal", (x - ax * 1.6, y - ay * 1.6, z + H), (x + ax * 1.6, y + ay * 1.6, z + H), 0.06, 0.06)
    for u in (-1.5, -0.5, 0.5, 1.5):
        box("lamp", x + ax * u, y + ay * u, yaw, 0.35, 0.25, z + H - 0.35, z + H - 0.05, 1.0, top=True)
        box("dmetal", x + ax * u, y + ay * u, yaw, 0.38, 0.28, z + H - 0.05, z + H + 0.08, 1.0)

def bollard(x, y, z, yaw):
    box("conc", x, y, yaw, 0.7, 0.5, z, z + 0.14, 1.0)
    ax, ay = math.cos(yaw), math.sin(yaw)
    for u in (-0.32, 0.32):
        cyl("bollard", x + ax * u, y + ay * u, 0.24, 0.2, z + 0.14, z + 0.86, 10, 1.0, cap=False)
        cyl("bollard", x + ax * u, y + ay * u, 0.3, 0.3, z + 0.86, z + 0.96, 10, 1.0)

def ladder(i, sv):
    j = i; tpt = T[j]; hh = hc[j]
    for sg in (-0.28, 0.28):
        p = np.array(at(j, -0.34)) + tpt * sg
        rodq("dmetal", (p[0], p[1], -1.3), (p[0], p[1], hh + 0.95), 0.03, 0.03)
    z = -1.1
    while z < hh + 0.3:
        a = np.array(at(j, -0.34)) - tpt * 0.28; b = np.array(at(j, -0.34)) + tpt * 0.28
        rodq("dmetal", (a[0], a[1], z), (b[0], b[1], z), 0.02, 0.02); z += 0.3

def safety_post(x, y, z):
    cyl("yellow", x, y, 0.09, 0.09, z, z + 0.95, 8, 1.0)
    cyl("dmetal", x, y, 0.095, 0.095, z + 0.25, z + 0.45, 8, 1.0, cap=False); cyl("dmetal", x, y, 0.095, 0.095, z + 0.6, z + 0.8, 8, 1.0, cap=False)

n_piles = n_fend = n_boll = n_lad = n_mast = 0
sv = 2.0
while sv < s[-1] - 2.0:
    i = idx_s(sv)
    if STYLE[i] == "wharf":
        px, py = at(i, 0.2)
        cyl("pile", px, py, 0.17, 0.17, -1.4, hc[i] + 0.55, 8, 1.0, cap=True); n_piles += 1
        if abs(sv % 12.0 - 2.0) < 2.0 and int(sv / 4) % 3 == 0:
            pass
    sv += 4.0
sv = 2.0 + 6.0
while sv < s[-1] - 4.0:                                                       # hung cylindrical rubber fenders, between piles, every 12 m
    i = idx_s(sv)
    if STYLE[i] == "wharf" and abs(sv % 12.0 - 8.0) < 0.5 or (STYLE[i] == "wharf" and True):
        c0 = np.array(at(i, 0.62)); tt = T[i]
        a = (c0[0] - tt[0] * 1.1, c0[1] - tt[1] * 1.1, 0.35); b = (c0[0] + tt[0] * 1.1, c0[1] + tt[1] * 1.1, 0.35)
        tube("rubber", a, b, 0.48, 12, 1.0, True); n_fend += 1
        for sg in (-0.8, 0.8):                                                 # chains from the curb
            top = np.array(at(i, -0.3)) + tt * sg; low = np.array(at(i, 0.5)) + tt * sg
            rodq("dmetal", (top[0], top[1], hc[i] + 0.05), (low[0], low[1], 0.9), 0.025, 0.025)
    sv += 12.0
sv = 11.0
while sv < s[-1] - 4.0:
    i = idx_s(sv)
    if STYLE[i] == "wharf":
        px, py = at(i, -0.95); bollard(px, py, hc[i] + 0.02, math.atan2(T[i][1], T[i][0])); n_boll += 1
    sv += 18.0
sv = 60.0
while sv < s[-1] - 4.0:
    i = idx_s(sv)
    if STYLE[i] == "wharf": ladder(i, sv); n_lad += 1
    sv += 100.0
sv = 20.0
while sv < s[-1] - 4.0:
    i = idx_s(sv)
    if STYLE[i] == "wharf":
        px, py = at(i, -3.9); safety_post(px, py, hc[i] + 0.02)
    sv += 24.0
sv = 30.0
while sv < s[-1] - 4.0:
    i = idx_s(sv)
    if STYLE[i] == "wharf":
        px, py = at(i, -21.0); lamp_mast(px, py, hc[i] + 0.02, math.atan2(T[i][1], T[i][0]) + 0.0); n_mast += 1
    sv += 70.0
print("piles", n_piles, "fenders", n_fend, "bollards", n_boll, "ladders", n_lad, "masts", n_mast)

# ---- container stacks ------------------------------------------------------------------------------------------------------------------------
def container_stack(i, dd, nx, ny, nzs):
    t_, n_ = T[i], N[i]; yaw = math.atan2(t_[1], t_[0]); keys = ("cwhite", "cwhite", "cblue", "cgrey", "cwhite")
    for ix in range(nx):
        for iy in range(ny):
            nz = nzs[(ix * 7 + iy * 3) % len(nzs)]
            c = np.array(at(i, dd - iy * 2.9)) + t_ * (ix - (nx - 1) / 2) * 12.5
            k = keys[(ix * 5 + iy * 3 + i) % len(keys)]
            for lv in range(nz):
                box(k, c[0], c[1], yaw, 6.1, 1.22, hc[i] + 0.04 + lv * 2.6, hc[i] + 0.04 + (lv + 1) * 2.6, tile=2.4, top=(lv == nz - 1))
for sv_, dd_, nx_, ny_, nz_ in ((120, -36, 3, 4, (3, 4, 2)), (300, -40, 4, 3, (2, 3, 3)), (470, -34, 3, 4, (4, 3, 2)), (590, -38, 3, 3, (2, 3))):
    ii = idx_s(sv_)
    if STYLE[ii] == "wharf": container_stack(ii, dd_, nx_, ny_, nz_)

# ---- sheds -----------------------------------------------------------------------------------------------------------------------------------
def shed(name, lat, lon, ang, hu, hv, eave, ridge=None, wall="swall", mono=False):
    cx, cy = A.xy(lat, lon); z0 = max(Gz(cx, cy), 2.6) + 0.05
    th = math.radians(ang)
    if hv > hu: th += math.pi / 2; hu, hv = hv, hu
    a = (math.cos(th), math.sin(th)); b = (-math.sin(th), math.cos(th))
    sg = 1.0 if (b[0] * -0.55 + b[1] * -0.83) > 0 else -1.0
    b = (b[0] * sg, b[1] * sg)                                           # b points to the bay (water face)
    F = lambda u, v, z: (cx + a[0] * u + b[0] * v, cy + a[1] * u + b[1] * v, z)
    F2 = lambda u, v: (cx + a[0] * u + b[0] * v, cy + a[1] * u + b[1] * v)
    yaw = math.atan2(a[1], a[0])
    ridge_h = ridge if ridge is not None else eave + hv * 0.085
    zb, zt = z0 - 2.2, z0 + eave
    PL = 1.15                                                            # plinth height
    ncol = max(1, int((2 * hu - 12) // 24)); bay = (2 * hu - 12) / max(ncol, 1)
    # --- water-facing long wall (v = +hv) with door openings
    DW, DH = 6.2, min(6.8, eave - 2.5)
    door_u = [-hu + 6 + bay * (k + 0.5) for k in range(ncol)]
    wallq("conc", F2(-hu, hv), F2(hu, hv), zb, z0 + PL, b, 4.0, 0)
    segs = []; cur = -hu
    for du in door_u: segs.append((cur, du - DW / 2)); cur = du + DW / 2
    segs.append((cur, hu))
    for (u0, u1) in segs:
        if u1 - u0 > 0.05: wallq(wall, F2(u0, hv), F2(u1, hv), z0 + PL, zt, b, 4.0, u0 + hu)
    for kd, du in enumerate(door_u):
        dk_ = ('door', 'doorb', 'door', 'doorg', 'doorr')[kd % 5]
        wallq(wall, F2(du - DW / 2, hv), F2(du + DW / 2, hv), z0 + PL + DH, zt, b, 4.0, du + hu - DW / 2)                    # above the door
        # recessed opening: jambs, header, door leaf set back 0.45 m
        rec = 0.45
        for sgn in (-1, 1):
            u = du + sgn * DW / 2
            Q("dmetal", [F(u, hv, z0 + PL), F(u, hv - rec, z0 + PL), F(u, hv - rec, z0 + PL + DH), F(u, hv, z0 + PL + DH)], [(0, 0), (0.45, 0), (0.45, DH), (0, DH)], (a[0] * sgn, a[1] * sgn, 0))
        Q("dmetal", [F(du - DW / 2, hv, z0 + PL + DH), F(du + DW / 2, hv, z0 + PL + DH), F(du + DW / 2, hv - rec, z0 + PL + DH), F(du - DW / 2, hv - rec, z0 + PL + DH)], [(0, 0), (1, 0), (1, 1), (0, 1)], (0, 0, -1))
        Q(dk_, [F(du - DW / 2, hv - rec, z0 + PL), F(du + DW / 2, hv - rec, z0 + PL), F(du + DW / 2, hv - rec, z0 + PL + DH), F(du - DW / 2, hv - rec, z0 + PL + DH)], [(0, 0), (DW, 0), (DW, DH), (0, DH)], (b[0], b[1], 0))
        Q("yellow", [F(du - DW / 2 - 0.25, hv + 0.02, z0 + PL), F(du - DW / 2 - 0.05, hv + 0.02, z0 + PL), F(du - DW / 2 - 0.05, hv + 0.02, z0 + PL + 1.6), F(du - DW / 2 - 0.25, hv + 0.02, z0 + PL + 1.6)], [(0, 0), (1, 0), (1, 1), (0, 1)], (b[0], b[1], 0))
    # pilasters (steel columns, proud 0.18) every 12 m
    for k in range(int(2 * hu // 12) + 1):
        u = -hu + 3.0 + k * 12.0
        if u > hu - 1: break
        if any(abs(u - du) < DW / 2 + 0.7 for du in door_u): continue
        box("swall2", cx + a[0] * u + b[0] * (hv + 0.09), cy + a[1] * u + b[1] * (hv + 0.09), yaw, 0.28, 0.09, z0 + PL, zt - 0.2, 4.0, top=False)
    # loading dock (platform + bumper) and canopy on posts
    dk = 2.6
    Q("conc", [F(-hu + 2, hv + dk, z0 + 1.15), F(hu - 2, hv + dk, z0 + 1.15), F(hu - 2, hv + dk, z0 + 0.0), F(-hu + 2, hv + dk, z0 + 0.0)], [(0, 0), (2 * hu / 4, 0), (2 * hu / 4, 0.3), (0, 0.3)], (b[0], b[1], 0))
    Q("conc", [F(-hu + 2, hv, z0 + 1.15), F(hu - 2, hv, z0 + 1.15), F(hu - 2, hv + dk, z0 + 1.15), F(-hu + 2, hv + dk, z0 + 1.15)], [(0, 0), (2 * hu / 4, 0), (2 * hu / 4, dk / 4), (0, dk / 4)], (0, 0, 1))
    Q("rubber", [F(-hu + 2, hv + dk + 0.02, z0 + 0.95), F(hu - 2, hv + dk + 0.02, z0 + 0.95), F(hu - 2, hv + dk + 0.02, z0 + 1.15), F(-hu + 2, hv + dk + 0.02, z0 + 1.15)], [(0, 0), (1, 0), (1, 1), (0, 1)], (b[0], b[1], 0))
    cz = z0 + min(8.4, eave - 1.2); cd = 5.0
    Q("roof", [F(-hu + 1, hv - 0.2, cz + 0.45), F(hu - 1, hv - 0.2, cz + 0.45), F(hu - 1, hv + cd, cz), F(-hu + 1, hv + cd, cz)], [(0, 0), (2 * hu / 4, 0), (2 * hu / 4, 1.2), (0, 1.2)], (0, 0, 1))
    Q("metal", [F(-hu + 1, hv + cd, cz), F(hu - 1, hv + cd, cz), F(hu - 1, hv + cd, cz - 0.45), F(-hu + 1, hv + cd, cz - 0.45)], [(0, 0), (2 * hu / 4, 0), (2 * hu / 4, 0.2), (0, 0.2)], (b[0], b[1], 0))
    Q("dmetal", [F(-hu + 1, hv - 0.2, cz - 0.05), F(hu - 1, hv - 0.2, cz - 0.05), F(hu - 1, hv + cd, cz - 0.45), F(-hu + 1, hv + cd, cz - 0.45)], [(0, 0), (1, 0), (1, 1), (0, 1)], (0, 0, -1))
    npost = int(2 * hu // 12) + 1
    for k in range(npost):
        u = -hu + 2.0 + k * (2 * hu - 4) / max(npost - 1, 1)
        box("metal", cx + a[0] * u + b[0] * (hv + cd - 0.5), cy + a[1] * u + b[1] * (hv + cd - 0.5), yaw, 0.14, 0.14, z0 + 1.15, cz - 0.45, 2.0, top=False)
    if hu > 40:                                                                  # signage band: blue strip with white panels
        su = hu * 0.55; sz0 = z0 + eave - 4.2
        Q("sign", [F(-su, hv + 0.06, sz0), F(su, hv + 0.06, sz0), F(su, hv + 0.06, sz0 + 2.4), F(-su, hv + 0.06, sz0 + 2.4)], [(0, 0), (1, 0), (1, 1), (0, 1)], (b[0], b[1], 0))
        for k in range(5):
            uu = -su + (k + 0.5) * 2 * su / 5; wallq("cwhite", F2(uu - 5, hv + 0.08), F2(uu + 5, hv + 0.08), sz0 + 0.5, sz0 + 1.9, b, 4.0, 0)
    # downspouts + gutter
    for k in range(int(2 * hu // 14) + 1):
        u = -hu + 4.0 + k * 14.0
        if u > hu - 1: break
        box("dmetal", cx + a[0] * u + b[0] * (hv + 0.12), cy + a[1] * u + b[1] * (hv + 0.12), yaw, 0.12, 0.12, z0 + PL, zt, 1.0, top=False)
    # --- landward wall + both ends (plain corrugated on a plinth), one personnel door per end
    wallq("conc", F2(hu, -hv), F2(-hu, -hv), zb, z0 + PL, (-b[0], -b[1]), 4.0, 0)
    wallq(wall, F2(hu, -hv), F2(-hu, -hv), z0 + PL, zt, (-b[0], -b[1]), 4.0, 0)
    for sgn in (1, -1):
        e0, e1 = F2(sgn * hu, hv), F2(sgn * hu, -hv); nrm = (a[0] * sgn, a[1] * sgn)
        wallq("conc", e0, e1, zb, z0 + PL, nrm, 4.0, 0)
        # gable end: wall up to eave, triangle to the ridge
        wallq(wall, e0, e1, z0 + PL, zt, nrm, 4.0, 0)
        Q(wall, [F(sgn * hu, hv, zt), F(sgn * hu, -hv, zt), F(sgn * hu, 0, z0 + ridge_h)], [(0, zt / 4), (2 * hv / 4, zt / 4), (hv / 4, (z0 + ridge_h) / 4)], (nrm[0], nrm[1], 0))
        for k in range(max(1, int(hv // 22))):                                          # roll-up doors on the end wall
            v = -hv + (k + 0.5) * 2 * hv / max(1, int(hv // 22)) if hv > 22 else 0.0
            Q("door", [F(sgn * (hu + 0.04), v - 3.0, z0 + PL), F(sgn * (hu + 0.04), v + 3.0, z0 + PL), F(sgn * (hu + 0.04), v + 3.0, z0 + PL + 5.0), F(sgn * (hu + 0.04), v - 3.0, z0 + PL + 5.0)], [(0, 0), (6, 0), (6, 5), (0, 5)], (nrm[0], nrm[1], 0))
    # --- roof: low gable, 0.6 m overhang, gutters
    ov = 0.6
    for side in (1, -1):
        vo = side * (hv + ov)
        Q("roof", [F(-hu - ov, vo, zt - 0.1), F(hu + ov, vo, zt - 0.1), F(hu + ov, 0, z0 + ridge_h), F(-hu - ov, 0, z0 + ridge_h)], [(0, 0), ((2 * hu + 2 * ov) / 4, 0), ((2 * hu + 2 * ov) / 4, (hv / 4) * 1.02), (0, (hv / 4) * 1.02)], (b[0] * side * 0.2, b[1] * side * 0.2, 1))
        Q("swall", [F(-hu - ov, vo, zt - 0.1), F(hu + ov, vo, zt - 0.1), F(hu + ov, vo, zt - 0.6), F(-hu - ov, vo, zt - 0.6)], [(0, 0), (2 * hu / 4, 0), (2 * hu / 4, 0.15), (0, 0.15)], (b[0] * side, b[1] * side, 0))
        Q("dmetal", [F(-hu - ov, vo, zt - 0.1), F(hu + ov, vo, zt - 0.1), F(hu + ov, hv, zt - 0.35), F(-hu - ov, hv, zt - 0.35)], [(0, 0), (1, 0), (1, 1), (0, 1)], (0, 0, -1))
    # ridge monitor (raised strip with louvered sides) + roof vents
    if hu > 30:
        m_hu = hu * 0.8; mh = 3.0; mw = 4.6
        for side in (1, -1):
            Q("louver", [F(-m_hu, side * mw, z0 + ridge_h - 0.25 + 0.0), F(m_hu, side * mw, z0 + ridge_h - 0.25), F(m_hu, side * mw, z0 + ridge_h + mh), F(-m_hu, side * mw, z0 + ridge_h + mh)], [(0, 0), (m_hu / 1.0, 0), (m_hu / 1.0, 1), (0, 1)], (b[0] * side, b[1] * side, 0))
        Q("roof", [F(-m_hu - 0.4, -mw - 0.4, z0 + ridge_h + mh), F(m_hu + 0.4, -mw - 0.4, z0 + ridge_h + mh), F(m_hu + 0.4, mw + 0.4, z0 + ridge_h + mh), F(-m_hu - 0.4, mw + 0.4, z0 + ridge_h + mh)], [(0, 0), (4, 0), (4, 1), (0, 1)], (0, 0, 1))
        for sgn in (1, -1): Q("louver", [F(sgn * m_hu, -mw, z0 + ridge_h - 0.25), F(sgn * m_hu, mw, z0 + ridge_h - 0.25), F(sgn * m_hu, mw, z0 + ridge_h + mh), F(sgn * m_hu, -mw, z0 + ridge_h + mh)], [(0, 0), (1, 0), (1, 1), (0, 1)], (a[0] * sgn, a[1] * sgn, 0))
    if hu > 40:                                                                  # transverse clerestory blocks break the roofline
        for k in range(int(hu // 38)):
            u = -hu + 24 + k * 76.0 / (1 if hu > 100 else 2)
            if u > hu - 12: break
            box("swall2", cx + a[0] * u, cy + a[1] * u, yaw, 7.0, hv * 0.5, z0 + eave - 1.0, z0 + ridge_h + 4.2, 4.0, top=True)
            for sgn in (1, -1): box("louver", cx + a[0] * u + b[0] * sgn * hv * 0.5, cy + a[1] * u + b[1] * sgn * hv * 0.5, yaw, 6.0, 0.1, z0 + eave + 1.5, z0 + ridge_h + 3.8, 2.0, top=False)
    for k in range(max(1, int(hu // 28))):
        u = -hu + 14 + k * 28.0
        if u > hu - 6: break
        for v in (-hv * 0.45, hv * 0.45):
            hz = z0 + ridge_h * 0.0 + eave + (ridge_h - eave) * (1 - abs(v) / hv) + 0.0
            x_, y_, _z = F(u, v, 0); cyl("metal", x_, y_, 0.55, 0.45, hz - 0.2, hz + 0.9, 10, 1.0)
    print("shed", name, "hu", round(hu), "hv", round(hv), "z0", round(z0, 2), "doors", ncol)
    return cx, cy

SHEDS = [("TAMT Transit Shed", 32.698594, -117.154405, 141, 149.0, 62.0, 13.0, None, "swall"),
         ("TAMT Shed 2", 32.701579, -117.150956, 141, 77.1, 27.7, 11.0, None, "swall2"),
         ("TAMT Shed 3", 32.703533, -117.151910, 141, 73.6, 31.9, 14.0, None, "swall"),
         ("Barrio Logan Shed", 32.700678, -117.149642, 49, 25.7, 46.1, 12.0, None, "swall2"),
         ("Tenth Ave Marine Terminal Shed", 32.700466, -117.157143, 141, 110.5, 63.0, 22.0, 28.0, "swall")]
for sd in SHEDS: shed(*sd)

# ---- conveyor gallery from the transit shed to a blue shiploader on the wharf -------------------------------------------------------------------
def conveyor(cx, cy, hvs):
    k = int(np.argmin(np.hypot(P[:, 0] - cx, P[:, 1] - cy))); q = np.array(P[k]); c = np.array([cx, cy]); dv = (q - c) / np.linalg.norm(q - c)
    p0 = c + dv * (hvs + 4.0); p1 = q - dv * 12.0; zs, ze = Gz(*p0) + 12.5, hc[k] + 8.5; L = np.linalg.norm(p1 - p0); n = int(L // 10)
    for m in range(n):
        ta, tb = m / n, (m + 1) / n; a_ = p0 + (p1 - p0) * ta; b_ = p0 + (p1 - p0) * tb; za, zb = zs + (ze - zs) * ta, zs + (ze - zs) * tb
        rodq("swall2", (a_[0], a_[1], za), (b_[0], b_[1], zb), 1.3, 1.1)
        rodq("rail", (a_[0], a_[1], za + 1.2), (b_[0], b_[1], zb + 1.2), 1.5, 0.12)
        if m % 2 == 0:
            g = Gz(*a_); box("dmetal", a_[0], a_[1], math.atan2(dv[1], dv[0]), 0.4, 1.6, g, za - 1.1, 2.0, top=False)
    yw = math.atan2(dv[1], dv[0]); e = p1
    for sgn in (-1, 1):
        for su_ in (-3.0, 3.0):
            box("crane", e[0] + dv[0] * su_ - dv[1] * sgn * 4.0, e[1] + dv[1] * su_ + dv[0] * sgn * 4.0, yw, 0.6, 0.6, hc[k], hc[k] + 14.0, 4.0)
    box("crane", e[0], e[1], yw, 5.0, 5.5, hc[k] + 14.0, hc[k] + 18.0, 4.0)
    rodq("crane", (e[0], e[1], hc[k] + 17.0), (e[0] + dv[0] * 30, e[1] + dv[1] * 30, hc[k] + 21.0), 0.9, 0.7)
    rodq("cranegrey", (e[0] + dv[0] * 30, e[1] + dv[1] * 30, hc[k] + 21.0), (e[0] + dv[0] * 30, e[1] + dv[1] * 30, hc[k] + 15.0), 0.35, 0.35)
SHP = A.xy(32.698594, -117.154405)
conveyor(SHP[0], SHP[1], 62.0)

# ---- silo battery -----------------------------------------------------------------------------------------------------------------------------
def silos():
    S = [(32.700189, -117.153819, 10.9), (32.699995, -117.153658, 11.0), (32.700170, -117.154069, 4.9), (32.700113, -117.154164, 4.9), (32.700034, -117.154098, 4.9), (32.700092, -117.154003, 4.9),
         (32.699955, -117.154037, 4.9), (32.700012, -117.153942, 4.9), (32.699874, -117.153971, 4.9), (32.699931, -117.153877, 4.9), (32.699798, -117.153905, 4.9), (32.699856, -117.153810, 4.9),
         (32.699717, -117.153840, 4.9)]
    pts = [(A.xy(la, lo), r) for la, lo, r in S]
    zg = max(Gz(*pts[0][0]), 2.6) + 0.05
    tops = []
    for (x, y), r in pts:
        big = r > 8; H = 42.0 if big else 48.0; n = 32 if big else 24; reps = max(2, int(round(2 * math.pi * r / 6.0)))
        cyl("conc", x, y, r + 0.3, r + 0.3, zg - 1.5, zg + 1.4, n, 4.0, cap=True, reps=reps)
        cyl("silo", x, y, r, r, zg + 1.4, zg + H, n, 8.0, cap=False, reps=reps, vt=8.0)
        cyl("conc", x, y, r + 0.25, r + 0.25, zg + H - 1.0, zg + H + 0.9, n, 4.0, cap=False, reps=reps)           # roof ring beam / parapet
        cyl("roof", x, y, r + 0.2, r * 0.25, zg + H + 0.9, zg + H + 0.9 + r * 0.30, n, 4.0, cap=True, reps=reps)  # shallow steel cone
        cyl("metal", x, y, 0.5, 0.45, zg + H + 0.9 + r * 0.30, zg + H + 2.3 + r * 0.30, 10, 1.0)
        for k in range(8):                                                                                           # discharge / aeration piping ladders on the shell (water face is SW)
            pass
        tops.append((x, y, zg + H + 0.9))
    smalls = [t for t, (_, r) in zip(tops, pts) if r < 8]
    x0_, y0_ = smalls[0][0], smalls[0][1]; x1_, y1_ = smalls[-1][0], smalls[-1][1]
    ang = math.atan2(y1_ - y0_, x1_ - x0_); Lg = math.hypot(x1_ - x0_, y1_ - y0_)
    box("swall2", (x0_ + x1_) / 2, (y0_ + y1_) / 2, ang, Lg / 2 + 2.0, 1.7, zg + 49.5, zg + 52.5, 4.0)             # top gallery over the bin row
    box("conc", pts[1][0][0], pts[1][0][1] + 14.0, 0.0, 4.0, 3.5, zg + 44.0, zg + 60.0, 4.0)                          # elevator head house
    box("roof", pts[1][0][0], pts[1][0][1] + 14.0, 0.0, 4.4, 3.9, zg + 60.0, zg + 60.4, 4.0)
    box("metal", pts[1][0][0], pts[1][0][1] + 14.0, 0.0, 0.4, 3.0, zg + 60.4, zg + 63.4, 2.0)
    # conveyor to the wharf side is hidden behind sheds; elevator leg
    rodq("metal", (pts[1][0][0], pts[1][0][1] + 10.5, zg + 44.0), (pts[1][0][0], pts[1][0][1] + 10.5, zg + 58.0), 0.3, 0.3)
    print("silos", len(pts))
silos()

# ---- harbour cranes (blue / grey) -----------------------------------------------------------------------------------------------------------
def crane(i, dd=-8.0, boom_deg=52.0):
    ux, uy = float(N[i, 0]), float(N[i, 1]); vx, vy = -uy, ux
    cx, cy = at(i, dd); zb = hc[i] + 0.1; yaw = math.atan2(uy, ux)
    F = lambda u, v, z: (cx + ux * u + vx * v, cy + uy * u + vy * v, zb + z)
    def bx(key, u, v, z0, z1, hu, hv, top=True): box(key, cx + ux * u + vx * v, cy + uy * u + vy * v, yaw, hu, hv, zb + z0, zb + z1, 4.0, top=top)
    for su in (-1, 1):                                    # portal legs + rail bogies
        for sv_ in (-1, 1):
            bx("crane", su * 5.0, sv_ * 4.2, 0.9, 6.0, 0.55, 0.55)
            bx("dmetal", su * 5.0, sv_ * 4.2, 0.0, 0.9, 0.9, 1.5)
    bx("crane", 0, 0, 6.0, 7.4, 6.2, 5.0)
    cyl("dmetal", cx, cy, 2.6, 2.6, zb + 7.4, zb + 8.4, 14, 1.0)
    bx("crane", -2.6, 0, 8.4, 12.2, 4.6, 2.7)                                                   # machinery house
    bx("dmetal", -7.4, 0, 8.4, 11.0, 2.0, 2.4)                                                  # counterweight
    bx("crane", 2.6, -2.6, 9.8, 12.6, 1.4, 1.1); bx("glass", 2.6 + 1.42, -2.6, 10.1, 12.4, 0.04, 0.9)   # cab + windscreen
    ap = (-3.6, 0, 26.0)                                                                        # A-frame apex
    for sv_ in (-1, 1):
        rodq("crane", F(-2.0, sv_ * 2.2, 12.2), F(ap[0], sv_ * 0.6, ap[2]), 0.28, 0.28)
    bx("cranegrey", ap[0], 0, ap[2] - 0.4, ap[2] + 0.5, 0.6, 1.0)
    piv = (2.4, 0, 9.6); ang = math.radians(boom_deg); BL = 40.0
    du, dz = math.cos(ang), math.sin(ang)
    tip = (piv[0] + du * BL, 0, piv[2] + dz * BL)
    nseg = 14
    for sg in (-1, 1):
        rodq("crane", F(piv[0], sg * 1.0, piv[2]), F(tip[0], sg * 0.55, tip[2]), 0.2, 0.2)
        rodq("crane", F(piv[0], sg * 1.0, piv[2] - 1.0), F(tip[0], sg * 0.35, tip[2] - 0.6), 0.14, 0.14) if False else None
    for k in range(nseg):                                                                       # lattice: cross struts + diagonals along the boom
        t0, t1 = k / nseg, (k + 1) / nseg
        p0 = (piv[0] + du * BL * t0, piv[2] + dz * BL * t0); p1 = (piv[0] + du * BL * t1, piv[2] + dz * BL * t1)
        w0 = 1.0 - 0.45 * t0; w1 = 1.0 - 0.45 * t1
        rodq("cranegrey", F(p0[0], -w0, p0[1]), F(p0[0], w0, p0[1]), 0.09, 0.09)
        for sg in (-1, 1):
            a_, b_ = ((p0, w0), (p1, w1)) if k % 2 == 0 else ((p1, w1), (p0, w0))
            rodq("cranegrey", F(a_[0][0], sg * a_[1], a_[0][1]), F(b_[0][0], sg * b_[1], b_[0][1]), 0.07, 0.07)
    bx("crane", tip[0], 0, tip[2] - 0.5, tip[2] + 0.7, 0.9, 1.3)
    for sg in (-1, 1):                                                                          # luffing stays: apex -> boom, hoist ropes
        rodq("dmetal", F(ap[0], sg * 0.5, ap[2] + 0.5), F(piv[0] + du * BL * 0.78, sg * 0.75, piv[2] + dz * BL * 0.78), 0.04, 0.04)
        rodq("dmetal", F(tip[0], sg * 0.4, tip[2] - 0.5), F(tip[0] + 0.2, sg * 0.4, tip[2] - 18.0), 0.03, 0.03)
    bx("cwhite", tip[0] + 0.2, 0, tip[2] - 21.0, tip[2] - 18.4, 1.22, 6.1)                      # a hung container
    bx("dmetal", tip[0] + 0.2, 0, tip[2] - 18.4, tip[2] - 18.0, 1.3, 6.1)
    print("crane at x", round(cx), "tip height", round(tip[2] + zb, 1))
for xc in (-300.0, -175.0, 10.0):
    crane(idx_x(xc))

# ---- park + pier near the bridge end (x > 335, riprap shore) ------------------------------------------------------------------------------
lamps_, palm_items = [], []
def lamp(x, y, z, yaw):
    cyl("dmetal", x, y, 0.16, 0.13, z, z + 0.35, 8, 1.0)
    cyl("dmetal", x, y, 0.075, 0.05, z + 0.35, z + 4.6, 8, 1.0, cap=False)
    ax, ay = math.cos(yaw), math.sin(yaw)
    rodq("dmetal", (x, y, z + 4.5), (x + ax * 0.9, y + ay * 0.9, z + 4.5), 0.03, 0.03)
    box("lamp", x + ax * 0.95, y + ay * 0.95, yaw, 0.2, 0.2, z + 4.2, z + 4.5, 1.0, top=False)
    box("dmetal", x + ax * 0.95, y + ay * 0.95, yaw, 0.26, 0.26, z + 4.5, z + 4.6, 1.0)
def bench(x, y, z, yaw):
    c, s_ = math.cos(yaw), math.sin(yaw)
    f = lambda u, v: (x + c * u - s_ * v, y + s_ * u + c * v)
    for k in range(5):
        px, py = f(-0.1 + 0.09 * k - 0.2, 0.0); box("timber", px, py, yaw, 0.05, 0.9, z + 0.44, z + 0.48, 1.0)
    for k in range(3):
        px, py = f(-0.28 - 0.04 * k, 0.0); box("timber", px, py, yaw, 0.02, 0.9, z + 0.62 + 0.12 * k, z + 0.72 + 0.12 * k, 1.0)
    for v in (-0.8, 0.8):
        px, py = f(-0.1, v); box("dmetal", px, py, yaw, 0.2, 0.03, z, z + 0.44, 1.0)
PARK = (idx_x(355.0), idx_x(500.0))
for i in range(PARK[0], PARK[1] - 1):
    if STYLE[i] != "rip": continue
    def ground(d, ii): q = at(ii, d); return max(float(hbil(HS, q[0], q[1])), hc[ii]) + 0.05
    for (d0, d1, key) in ((-8.0, -48.0, "grass"),):
        a, b = at(i, d0), at(i + 1, d0); c, e = at(i + 1, d1), at(i, d1)
        Q(key, [(a[0], a[1], hc[i] + 0.03), (b[0], b[1], hc[i + 1] + 0.03), (c[0], c[1], ground(d1, i + 1)), (e[0], e[1], ground(d1, i))], [(a[0] / 8, a[1] / 8), (b[0] / 8, b[1] / 8), (c[0] / 8, c[1] / 8), (e[0] / 8, e[1] / 8)], (0, 0, 1))
    pa0, pa1 = at(i, -11.0), at(i, -14.0); pb0, pb1 = at(i + 1, -11.0), at(i + 1, -14.0)
    Q("conc", [(pa0[0], pa0[1], hc[i] + 0.06), (pb0[0], pb0[1], hc[i + 1] + 0.06), (pb1[0], pb1[1], hc[i + 1] + 0.06), (pa1[0], pa1[1], hc[i] + 0.06)], [(s[i] / 4, 0), (s[i + 1] / 4, 0), (s[i + 1] / 4, 0.75), (s[i] / 4, 0.75)], (0, 0, 1))
for i in range(PARK[0] + 8, PARK[1] - 8, 20):
    p = at(i, -8.5); lamps_.append((p[0], p[1], hc[i] + 0.05, math.atan2(N[i][1], N[i][0])))
for i in range(PARK[0] + 20, PARK[1] - 20, 33):
    p = at(i, -8.5); bench(p[0], p[1], hc[i] + 0.05, math.atan2(N[i][1], N[i][0]))
for i in range(PARK[0] + 4, PARK[1] - 4, 9):
    d = -17.0 - 8 * hashf(i, 2); p = at(i, d)
    palm_items.append((p[0], p[1], max(float(hbil(HS, p[0], p[1])), hc[i]) + 0.0))
for l in lamps_: lamp(*l)
# timber fishing pier, T-head
ip = idx_x(425.0); p0 = np.array(P[ip]); nn = N[ip]; tt = T[ip]; PLN = 46.0; PW = 4.2; zD = hc[ip] + 0.05
yawp = math.atan2(nn[1], nn[0])
box("timber", p0[0] + nn[0] * (PLN / 2 - 1), p0[1] + nn[1] * (PLN / 2 - 1), yawp, PLN / 2 + 1, PW / 2, zD - 0.35, zD, 4.0)
box("timber", p0[0] + nn[0] * PLN, p0[1] + nn[1] * PLN, yawp, 4.0, 7.0, zD - 0.35, zD, 4.0)
for k in range(int(PLN // 4) + 1):
    for sg in (-1, 1):
        c = p0 + nn * (k * 4.0 - 0.5) + tt * sg * (PW / 2 - 0.3)
        cyl("pile", c[0], c[1], 0.2, 0.2, -2.2, zD + 1.0, 8, 1.0)
for sg in (-7.0, 7.0):
    for k in range(3):
        c = p0 + nn * (PLN - 3 + k * 3.0) + tt * sg; cyl("pile", c[0], c[1], 0.2, 0.2, -2.2, zD + 1.0, 8, 1.0)
for sg in (-1, 1):
    a = p0 + tt * sg * (PW / 2 - 0.1); b = p0 + nn * PLN + tt * sg * (PW / 2 - 0.1)
    rodq("metal", (a[0], a[1], zD + 1.0), (b[0], b[1], zD + 1.0), 0.04, 0.03); rodq("metal", (a[0], a[1], zD + 0.55), (b[0], b[1], zD + 0.55), 0.025, 0.02)
    for k in range(int(PLN // 2.0) + 1):
        c = p0 + nn * (k * 2.0) + tt * sg * (PW / 2 - 0.1); rodq("metal", (c[0], c[1], zD), (c[0], c[1], zD + 1.0), 0.025, 0.025)
for k in (0.25, 0.6, 0.95):
    c = p0 + nn * (PLN * k) + tt * (PW / 2 - 0.1); lamps_.append((c[0], c[1], zD, yawp + math.pi / 2)); lamp(c[0], c[1], zD, yawp - math.pi / 2)
bench(*(p0 + nn * (PLN * 0.45) - tt * (PW / 2 - 0.6)).tolist(), zD, yawp + math.pi / 2)
bench(*(p0 + nn * (PLN * 0.8) + tt * (PW / 2 - 0.6)).tolist(), zD, yawp - math.pi / 2)

# ---- build objects ---------------------------------------------------------------------------------------------------------------------
objs = []; BEVEL = {"conc", "metal", "dmetal", "timber", "bollard", "roof", "rail", "crane", "cranegrey", "yellow", "louver"}
for key, m in _meshes.items():
    bm = m.bm
    for f in bm.faces: f.smooth = True
    if key not in ("bwrock",): bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.002)
    for e in bm.edges: e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(32))
    if key == "bwrock":
        for e in bm.edges: e.smooth = False
    me = bpy.data.meshes.new("tw_" + key); bm.to_mesh(me); bm.free()
    me.materials.append(MATS[key]())
    ob = bpy.data.objects.new("tw_" + key, me); bpy.context.scene.collection.objects.link(ob); objs.append(ob)
    if key in BEVEL:
        bv = ob.modifiers.new("bevel", "BEVEL"); bv.width = 0.03; bv.segments = 2; bv.limit_method = "ANGLE"; bv.angle_limit = math.radians(35)
    print("MESH", key, len(me.polygons), "faces")

palms.make_templates()
placed = []
dups = []
for i, (x, y, z) in enumerate(palm_items):
    if any(math.hypot(x - q[0], y - q[1]) < 11.0 for q in placed): continue
    placed.append((x, y))
    kind = "date" if hashf(i, 5) < 0.2 else ("fan" if hashf(i, 6) < 0.65 else "fan2")
    dups.append(palms.place(kind, x, y, z - 0.1, scale=0.8 + 0.4 * hashf(i, 7), yaw=hashf(i, 8) * 360, name="tw_palm", tilt=(rnd.uniform(-2, 2), rnd.uniform(-2, 2))))
print("palms", len(dups)); objs += dups

# ---- replaced heroes ---------------------------------------------------------------------------------------------------------------------
def hero_list():
    d = open(os.path.join(ROOT, "Assets", "StreamingAssets", "baked", "landmarks", "sandiego-heroes.bytes"), "rb").read()
    p = 8; n = struct.unpack_from("<H", d, p)[0]; p += 2; out = []
    for _ in range(n):
        l = struct.unpack_from("<H", d, p)[0]; p += 2; name = d[p:p + l].decode(); p += l
        lat, lon, hd, kx, ky, w, g = struct.unpack_from("<ddfffBB", d, p); p += 8 + 8 + 12 + 2
        for _g in range(g):
            l = struct.unpack_from("<H", d, p)[0]; p += 2 + l
            nv = struct.unpack_from("<I", d, p)[0]; p += 4 + nv * 24
            ni = struct.unpack_from("<I", d, p)[0]; p += 4 + ni * 4
        out.append((name, lat, lon))
    return out
REPLACES = ["TAMT Transit Shed", "TAMT Shed 2", "TAMT Shed 3", "Barrio Logan Shed", "TAMT Wharf Crane", "Tenth Ave Marine Terminal Shed", "Tenth Ave silo battery"]
for name, lat, lon in hero_list():
    if not name.startswith("Shoreline "): continue
    x, y = A.xy(lat, lon)
    if not (X0 + 10 <= x <= X1 - 10): continue
    dmin = float(np.min(np.hypot(P[:, 0] - x, P[:, 1] - y)))
    if dmin < 45.0: REPLACES.append(name)
print("REPLACES", len(REPLACES), REPLACES)

blend = os.path.join(MYDIR, "tenth_ave_terminal_master.blend")
export(ID, A, REPLACES, objs, blend)

# ---- previews ------------------------------------------------------------------------------------------------------------------------------
def terrain_proxy():
    bm = bmesh.new()
    for j in range(0, len(GY) - 2, 2):
        for i in range(0, len(GX) - 2, 2):
            if LS[j, i] < 0.5: continue
            z = [float(HS[j + dj, i + di]) - 0.15 for dj, di in ((0, 0), (0, 2), (2, 2), (2, 0))]
            vs = [bm.verts.new((GX[i + di], GY[j + dj], z[k])) for k, (dj, di) in enumerate(((0, 0), (0, 2), (2, 2), (2, 0)))]
            try: bm.faces.new(vs)
            except ValueError: pass
    me = bpy.data.meshes.new("proxy"); bm.to_mesh(me); bm.free()
    m = bpy.data.materials.new("proxy"); m.use_nodes = True; m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.2, 0.17, 0.12, 1)
    me.materials.append(m); o = bpy.data.objects.new("proxy", me); bpy.context.scene.collection.objects.link(o)

if "nopreview" not in sys.argv:
    terrain_proxy()
    def off(xv, dist): i = idx_x(xv); p = P[i] + N[i] * dist; return (float(p[0]), float(p[1]))
    ll = lambda xy: A.latlon(*xy)
    sil = A.xy(32.69995, -117.15391)
    V = {"mid": (off(-80, 100), (-60.0, 60.0), 14.0, 3.0), "nw": (off(-430, 100), off(-150, -1), 6.0, 3.0), "se": (off(420, 100), off(100, -1), 6.0, 3.0),
         "crane": (off(-300, 55), off(-300, -8), 18.0, 3.0), "park": (off(425, 70), off(440, -20), 5.0, 3.0), "far": (off(-90, 300), (-80.0, 40.0), 12.0, 3.0),
         "sheds": (off(-200, 100), (-120.0, 20.0), 8.0, 3.0), "edge": (off(-80, 22), off(-30, -1), 3.0, 3.0), "silo": ((60.0, 95.0), (-35.0, 165.0), 18.0, 6.0), "face": (off(-60, 14), off(-54, -1), 1.5, 1.6), "bollard": (off(-60, 7), off(-54, -3), 2.0, 2.6)}
    only = [a for a in sys.argv if a.startswith("view=")]
    sun = [a for a in sys.argv if a.startswith("sun=")]; sun_az, sun_el = (float(v) for v in sun[0][4:].split(",")) if sun else (250.0, 10.0)
    tag = "_s" + sun[0][4:].replace(",", "_") if sun else ""
    for name, (cam, look, lh, ch) in V.items():
        if only and "view=" + name not in only: continue
        preview(A, ll(cam), ll(look), os.path.join(SCR, "prev_%s%s.png" % (name, tag)), cam_h=ch, look_h=lh, lens=30, res=(1600, 900), sun_az=sun_az, sun_elev=sun_el)
