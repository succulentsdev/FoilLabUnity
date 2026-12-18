"""Embarcadero Marina Park South + The Rady Shell. Run:
D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P build_marina_park_south.py [-- nopreview] [--retex]
Real-metre model (X east, Y north, Z up), origin = anchor (32.7045, -117.1650), Z = 0 the bay water line. Shoreline is traced from the game's DEM land mask
(smoothed marching squares), then swept with a seawall cap + face or a riprap revetment, a promenade, lamps, benches, rails, lawn, trees and palms."""
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE)); sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(os.path.dirname(HERE), "_shared"))
from sd_common import *
import bpy, bmesh, numpy as np
from mathutils import Vector, geometry
import make_textures, palms

ID = "marina-park-south"
SCR = r"C:\Users\Grant\AppData\Local\Temp\claude\s\039730148563\scratchpad\blendassets\marina-park-south"
A = Anchor(32.7045, -117.1650)
REPLACES = (["The Rady Shell", "Marina Park Pier Restaurant", "HL 1075932500", "HL 1075932499", "HL 617118426"] +
            ["Shoreline wall %d" % n for n in (325, 330, 333, 335, 337, 338, 339, 340, 341, 352)] + ["Shoreline timber %d" % n for n in (331, 336, 342)] +
            ["Shoreline riprap %d" % n for n in (324, 344, 345, 347, 349)] + ["Shoreline beach %d" % n for n in (350, 351, 353)])
if not os.path.exists(os.path.join(make_textures.TEX, "mps_grass.png")) or "--retex" in sys.argv: make_textures.make_all()
for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)      # factory-startup cube
rnd = random.Random(42)

# ---- materials ----------------------------------------------------------------------------------------------------------------------------
_mats = {}
def mat(name, tex=None, rgb=None, rough=0.8, metal=0.0, emit=None):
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
    "grass":  lambda: mat("mps_grass", "mps_grass", rough=0.95),
    "cap":    lambda: mat("mps_cap", "mps_cap", rough=0.85),
    "wall":   lambda: mat("mps_wallface", "mps_wallface", rough=0.9),
    "paver":  lambda: mat("mps_paver", "mps_paver", rough=0.9),
    "rockbase": lambda: mat("mps_rockbase", rgb=(138, 128, 112), rough=0.95),
    "rocks":  lambda: mat("mps_rocks", "mps_rock", rough=0.9),
    "bwrock": lambda: BW_MAT,
    "shell":  lambda: mat("mps_shell", "mps_shell", rough=0.5, metal=0.0, emit=((236, 236, 232), 0.12)),
    "timber": lambda: mat("mps_timber", "mps_timber", rough=0.9),
    "pile":   lambda: mat("mps_pile", "mps_pile", rough=0.9),
    "leaf":   lambda: mat("mps_leaf", "mps_leaf", rough=0.8),
    "bark":   lambda: mat("mps_bark", "mps_bark", rough=0.95),
    "metal":  lambda: mat("mps_darkmetal", rgb=(46, 46, 44), rough=0.45, metal=0.7),
    "steel":  lambda: mat("mps_steel", rgb=(170, 174, 178), rough=0.35, metal=0.8),
    "glass":  lambda: mat("mps_glass", rgb=(40, 62, 80), rough=0.08, metal=0.5),
    "lamp":   lambda: mat("mps_lamp", rgb=(240, 232, 205), rough=0.4, emit=((255, 236, 190), 0.5)),
    "stage":  lambda: mat("mps_stagedeck", rgb=(54, 52, 52), rough=0.7),
    "dark":   lambda: mat("mps_dark", rgb=(26, 26, 30), rough=0.5),
    "screen": lambda: mat("mps_screen", rgb=(14, 20, 30), rough=0.12, metal=0.3),
    "roof":   lambda: mat("mps_roof", rgb=(120, 70, 52), rough=0.8),
    "stucco": lambda: mat("mps_stucco", rgb=(214, 198, 170), rough=0.9),
}

# ---- mesh accumulator ----------------------------------------------------------------------------------------------------------------------
class M:
    def __init__(s, key): s.key = key; s.bm = bmesh.new(); s.uvl = s.bm.loops.layers.uv.new("UVMap")
    def face(s, pts, uvs, up=None):
        if up is not None:      # wind so the Newell normal points toward `up` (points and UVs reversed together)
            nx = ny = nz = 0.0
            for i in range(len(pts)):
                a, b = pts[i], pts[(i + 1) % len(pts)]
                nx += (a[1] - b[1]) * (a[2] + b[2]); ny += (a[2] - b[2]) * (a[0] + b[0]); nz += (a[0] - b[0]) * (a[1] + b[1])
            if nx * up[0] + ny * up[1] + nz * up[2] < 0: pts = pts[::-1]; uvs = uvs[::-1]
        vs = [s.bm.verts.new(p) for p in pts]
        try: f = s.bm.faces.new(vs)
        except ValueError:
            for v in vs: s.bm.verts.remove(v)
            return
        for l, uv in zip(f.loops, uvs): l[s.uvl].uv = uv
_meshes = {}
def MK(k):
    if k not in _meshes: _meshes[k] = M(k)
    return _meshes[k]
def Q(key, pts, uvs, up=None): MK(key).face(pts, uvs, up)

def box(key, cx, cy, yaw, hx, hy, z0, z1, tile=4.0, top=True, bottom=False):
    """Axis box rotated by yaw (radians), real-metre UVs."""
    c, s_ = math.cos(yaw), math.sin(yaw)
    P = [(cx + c * x - s_ * y, cy + s_ * x + c * y) for x, y in ((-hx, -hy), (hx, -hy), (hx, hy), (-hx, hy))]
    for i in range(4):
        a, b = P[i], P[(i + 1) % 4]; L = math.hypot(b[0] - a[0], b[1] - a[1]); nx, ny = (b[1] - a[1]) / L, -(b[0] - a[0]) / L
        Q(key, [(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], [(0, z0 / tile), (L / tile, z0 / tile), (L / tile, z1 / tile), (0, z1 / tile)], (nx, ny, 0))
    if top: Q(key, [(p[0], p[1], z1) for p in P], [(p[0] / tile, p[1] / tile) for p in P], (0, 0, 1))
    if bottom: Q(key, [(p[0], p[1], z0) for p in P], [(p[0] / tile, p[1] / tile) for p in P], (0, 0, -1))

def prism_n(key, cx, cy, r0, r1, z0, z1, n=8, tile=1.0, cap=True):
    for k in range(n):
        a0, a1 = 2 * math.pi * k / n, 2 * math.pi * (k + 1) / n; am = (a0 + a1) / 2
        Q(key, [(cx + r0 * math.cos(a0), cy + r0 * math.sin(a0), z0), (cx + r0 * math.cos(a1), cy + r0 * math.sin(a1), z0), (cx + r1 * math.cos(a1), cy + r1 * math.sin(a1), z1), (cx + r1 * math.cos(a0), cy + r1 * math.sin(a0), z1)],
          [(k / n, z0 / tile), ((k + 1) / n, z0 / tile), ((k + 1) / n, z1 / tile), (k / n, z1 / tile)], (math.cos(am), math.sin(am), 0))
    if cap: Q(key, [(cx + r1 * math.cos(2 * math.pi * k / n), cy + r1 * math.sin(2 * math.pi * k / n), z1) for k in range(n)], [(0.5 + 0.5 * math.cos(2 * math.pi * k / n), 0.5 + 0.5 * math.sin(2 * math.pi * k / n)) for k in range(n)], (0, 0, 1))

def hip_roof(key, cx, cy, yaw, hx, hy, z0, z1, over=0.4, tile=3.0):
    c, s_ = math.cos(yaw), math.sin(yaw)
    f = lambda x, y, z: (cx + c * x - s_ * y, cy + s_ * x + c * y, z)
    ex, ey = hx + over, hy + over; rx = max(hx - hy, 0.0)
    ring = [f(-ex, -ey, z0), f(ex, -ey, z0), f(ex, ey, z0), f(-ex, ey, z0)]; r0, r1 = f(-rx, 0, z1), f(rx, 0, z1)
    Q(key, [ring[0], ring[1], r1, r0], [(0, 0), (ex / tile, 0), (ex / tile, 1), (0, 1)], (0, 0, 1))
    Q(key, [ring[2], ring[3], r0, r1], [(0, 0), (ex / tile, 0), (ex / tile, 1), (0, 1)], (0, 0, 1))
    Q(key, [ring[1], ring[2], r1], [(0, 0), (1, 0), (0.5, 1)], (0, 0, 1)); Q(key, [ring[3], ring[0], r0], [(0, 0), (1, 0), (0.5, 1)], (0, 0, 1))

def rodq(key, a, b, hw, hh, up=(0, 0, 1)):
    """Square-section bar a->b (half width hw across horizontally, hh along `up`)."""
    d = Vector(b) - Vector(a); L = d.length
    if L < 1e-6: return
    d.normalize(); w = d.cross(Vector(up)); w = w.normalized() if w.length > 1e-6 else Vector((1, 0, 0)); h = w.cross(d).normalized()
    c4 = [(-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh)]
    ra = [Vector(a) + w * x + h * y for x, y in c4]; rb = [Vector(b) + w * x + h * y for x, y in c4]
    for i in range(4):
        j = (i + 1) % 4; mid = (ra[i] + ra[j]) / 2 - Vector(a)
        Q(key, [tuple(ra[i]), tuple(ra[j]), tuple(rb[j]), tuple(rb[i])], [(0, 0), (0.1, 0), (0.1, L), (0, L)], tuple(mid))

# ---- DEM / land mask ---------------------------------------------------------------------------------------------------------------------
GX = np.arange(-360, 331, 2.0); GY = np.arange(-280, 261, 2.0)
_cache = os.path.join(SCR, "dem2.npz")
os.makedirs(SCR, exist_ok=True)
if os.path.exists(_cache):
    d = np.load(_cache); GH, GW = d["H"], d["W"]
else:
    GH = np.zeros((len(GY), len(GX)), np.float32); GW = np.zeros_like(GH)
    for j, y in enumerate(GY):
        for i, x in enumerate(GX):
            w, h = dem(*A.latlon(x, y)); GH[j, i] = h; GW[j, i] = 1 if w else 0
    np.savez(_cache, H=GH, W=GW)
LAND = 1.0 - GW
def blur(a, k, passes):
    for _ in range(passes):
        for ax in (0, 1): a = sum(np.roll(a, s, axis=ax) for s in range(-k, k + 1)) / (2 * k + 1)
    return a
LS = blur(LAND, 1, 2)
HS = blur(GH * LAND, 2, 3) / np.maximum(blur(LAND, 2, 3), 1e-3)       # land-only smoothed height
def hbil(F, x, y):
    fx = (x - GX[0]) / 2.0; fy = (y - GY[0]) / 2.0
    i = np.clip(np.floor(fx).astype(int), 0, len(GX) - 2); j = np.clip(np.floor(fy).astype(int), 0, len(GY) - 2); tx, ty = fx - i, fy - j
    return (F[j, i] * (1 - tx) * (1 - ty) + F[j, i + 1] * tx * (1 - ty) + F[j + 1, i] * (1 - tx) * ty + F[j + 1, i + 1] * tx * ty)

def contour(F, lv):
    """Marching squares loops (arrays of xy) at level lv over grid F (rows = GY, cols = GX)."""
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
        closed = len(loop) > 3 and k0 in adj[loop[-1]]
        loops.append((np.array([pts[k] for k in loop]), closed))
    return loops

def resample(P, step, closed):
    Q_ = np.vstack([P, P[:1]]) if closed else P
    d = np.hypot(*np.diff(Q_, axis=0).T); s = np.concatenate([[0], np.cumsum(d)]); n = max(2, int(s[-1] / step))
    t = np.linspace(0, s[-1], n + (0 if closed else 1), endpoint=not closed)
    return np.stack([np.interp(t, s, Q_[:, 0]), np.interp(t, s, Q_[:, 1])], 1), s[-1]

def smooth_pts(P, closed, passes=3):
    for _ in range(passes):
        if closed: P = (np.roll(P, 1, 0) + 2 * P + np.roll(P, -1, 0)) / 4
        else: P = np.vstack([P[:1], (P[:-2] + 2 * P[1:-1] + P[2:]) / 4, P[-1:]])
    return P

ROIS = [(-135, 215, -200, 118), (-300, -112, 82, 205)]
def in_roi(p): return any(r[0] <= p[0] <= r[1] and r[2] <= p[1] <= r[3] for r in ROIS)

runs = []      # dict(P, N (outward = water), closed)
for P, closed in contour(LS, 0.5):
    if len(P) < 30: continue
    P, tot = resample(P, 1.0, closed)
    if tot < 60: continue
    P = smooth_pts(P, closed, 6)
    # orient with land on the left: outward normal = right of travel = (dy, -dx)
    T = np.roll(P, -1, 0) - P; m = len(P) // 2; nrm = np.array([T[m][1], -T[m][0]]) / (np.hypot(*T[m]) + 1e-9)
    probe = P[m] - nrm * 2.0
    if hbil(LS, probe[0], probe[1]) < 0.5: P = P[::-1]
    ins = np.array([in_roi(p) for p in P])
    if not ins.any(): continue
    # split into runs inside the roi
    start = 0
    if closed and not ins.all():
        start = int(np.argmax(~ins)); P = np.roll(P, -start, 0); ins = np.roll(ins, -start)
    cur = []
    for p, k in zip(P, ins):
        if k: cur.append(p)
        elif cur:
            if len(cur) > 12: runs.append(np.array(cur))
            cur = []
    if cur and len(cur) > 12: runs.append(np.array(cur))
RUNS = []
for P in runs:
    P = smooth_pts(P, False, 4)
    T = np.gradient(P, axis=0); T /= np.hypot(T[:, 0], T[:, 1])[:, None] + 1e-9
    N = np.stack([T[:, 1], -T[:, 0]], 1)
    s = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(P, axis=0).T))])
    RUNS.append(dict(P=P, T=T, N=N, s=s))
print("coast runs", len(RUNS), [round(r["s"][-1]) for r in RUNS])

# nearest-coast lookup (cap height and lawn blend)
CP = np.vstack([r["P"] for r in RUNS])
def hc_run(r):
    inland = r["P"] - r["N"] * 3.5
    h = hbil(HS, inland[:, 0], inland[:, 1]); k = 12
    hp = np.pad(h, k, mode="edge"); hs = np.convolve(hp, np.ones(2 * k + 1) / (2 * k + 1), mode="valid")
    return np.clip(hs, 1.4, 2.5) + 0.05
for r in RUNS: r["hc"] = hc_run(r)
CH = np.concatenate([r["hc"] for r in RUNS])
def gz(x, y):
    """Lawn height: smoothed DEM blended down to the seawall cap level near the shore."""
    x = np.atleast_1d(np.asarray(x, float)); y = np.atleast_1d(np.asarray(y, float)); out = np.zeros(len(x))
    for a in range(0, len(x), 400):
        sl = slice(a, a + 400); d2 = (x[sl, None] - CP[None, :, 0]) ** 2 + (y[sl, None] - CP[None, :, 1]) ** 2
        idx = d2.argmin(1); dist = np.sqrt(d2[np.arange(len(idx)), idx])
        w = np.exp(-np.maximum(dist - 0.9, 0) / 3.5); dm = hbil(HS, x[sl], y[sl])
        out[sl] = dm * (1 - w) + CH[idx] * w + 0.05
    return out
def G(x, y): return float(gz(x, y)[0])
def landq(x, y): return hbil(LS, x, y) > 0.5

# ---- shoreline: seawall or riprap -------------------------------------------------------------------------------------------------------
SHELL_C = A.xy(32.704741, -117.165815)
SH_B = math.radians(130.0); FW = (math.sin(SH_B), math.cos(SH_B)); LF = (-FW[1], FW[0])      # facing (compass 130 = SE), left
SH_O = (SHELL_C[0] - FW[0] * 13.0, SHELL_C[1] - FW[1] * 13.0)                              # back centre of the bowl
def SP(u, v, z): return (SH_O[0] + FW[0] * u + LF[0] * v, SH_O[1] + FW[1] * u + LF[1] * v, z)
def hashf(a, b=0): x = (a * 73856093) ^ (b * 19349663); x = (x ^ (x >> 13)) * 1274126177 & 0xffffffff; return ((x ^ (x >> 16)) & 0xffff) / 65536.0

rock_specs = []     # (x, y, z, size, seed)
for ri, r in enumerate(RUNS):
    P, N, s, hc = r["P"], r["N"], r["s"], r["hc"]; n = len(P)
    near = np.hypot(P[:, 0] - SHELL_C[0], P[:, 1] - SHELL_C[1]) < 130
    style = ["wall" if (near[i] or hashf(int(s[i] // 80), ri) < 0.28) else "rip" for i in range(n)]
    r["style"] = style
    for i in range(n - 1):
        a, b = P[i], P[i + 1]; na, nb = N[i], N[i + 1]; ha, hb = hc[i], hc[i + 1]; sa, sb = s[i], s[i + 1]
        def at(p, nn, d, z): return (p[0] + nn[0] * d, p[1] + nn[1] * d, z)
        def strip(key, prof_a, prof_b, uvf, hint):
            Q(key, [prof_a[0], prof_b[0], prof_b[1], prof_a[1]], uvf, hint)
        # cap: inner edge (-0.9) -> outer lip (0.10), then underside, then the face
        capA = [(-0.9, ha), (0.0, ha), (0.10, ha - 0.07), (0.10, ha - 0.40), (0.0, ha - 0.40)]
        capB = [(-0.9, hb), (0.0, hb), (0.10, hb - 0.07), (0.10, hb - 0.40), (0.0, hb - 0.40)]
        def P3(p, nn, c): return at(p, nn, c[0], c[1])
        for j in range(4):
            ca0, ca1, cb0, cb1 = capA[j], capA[j + 1], capB[j], capB[j + 1]
            dd, dz = ca1[0] - ca0[0], ca1[1] - ca0[1]; hint = (N[i][0] * (-dz) , N[i][1] * (-dz), dd)
            uv0 = (sa / 4.0, (ca0[0] + 1) / 4.0 + j * 0.3); uv1 = (sb / 4.0, uv0[1]); uv2 = (sb / 4.0, (ca1[0] + 1) / 4.0 + (j + 1) * 0.3); uv3 = (sa / 4.0, uv2[1])
            Q("cap", [P3(a, na, ca0), P3(b, nb, cb0), P3(b, nb, cb1), P3(a, na, ca1)], [uv0, uv1, uv2, uv3], hint)
        if style[i] == "wall":
            za, zb = ha - 0.40, hb - 0.40
            Q("wall", [at(a, na, 0.0, za), at(b, nb, 0.0, zb), at(b, nb, 0.03, -1.4), at(a, na, 0.03, -1.4)], [(sa / 6.0, (za + 1.4) / 4.8), (sb / 6.0, (zb + 1.4) / 4.8), (sb / 6.0, 0.0), (sa / 6.0, 0.0)], (N[i][0], N[i][1], 0))
        else:
            wa = ha * 1.5 + 1.6; wb = hb * 1.5 + 1.6
            Q("rockbase", [at(a, na, 0.0, ha - 0.90), at(b, nb, 0.0, hb - 0.90), at(b, nb, wb, -1.0), at(a, na, wa, -1.0)], [(sa / 3.0, 0), (sb / 3.0, 0), (sb / 3.0, (wb + hb) / 3.0), (sa / 3.0, (wa + ha) / 3.0)], (N[i][0] * 0.6, N[i][1] * 0.6, 1.0))


# rock mesh: random convex hulls
def add_rock(x, y, z, size, seed):
    rr = random.Random(seed); bm = bmesh.new()
    pts = []
    for _ in range(9):
        v = Vector((rr.gauss(0, 1), rr.gauss(0, 1), rr.gauss(0, 1))); v.normalize(); pts.append(Vector((v.x * 1.0 * size, v.y * 0.8 * size, v.z * 0.6 * size)) * rr.uniform(0.75, 1.0))
    for p in pts: bm.verts.new(p)
    res = bmesh.ops.convex_hull(bm, input=bm.verts[:]); rot = rr.uniform(0, 6.28); c, s_ = math.cos(rot), math.sin(rot)
    for f in bm.faces:
        ps = [(x + c * v.co.x - s_ * v.co.y, y + s_ * v.co.x + c * v.co.y, z + v.co.z) for v in f.verts]
        MK("rocks").face(ps, [((p[0] * 0.5) % 1.0 if False else p[0] / 3.0, p[1] / 3.0 + p[2] / 3.0) for p in ps], (sum(p[0] for p in ps) / len(ps) - x, sum(p[1] for p in ps) / len(ps) - y, sum(p[2] for p in ps) / len(ps) - z))
    bm.free()


# ---- riprap: the library breakwater_coast.glb rock band, cut into chunks and laid along the shore -------------------------------------------
BW_FILE = r"C:\Users\Grant\Desktop\FoilLabUnity\ArtSource\VenueProps\breakwater_coast.glb"
BW_SC = 0.64            # game places it at 0.45 world scale = 0.64 of real metres (my asset is scaled 0.7)
def load_bw_chunks():
    before = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=BW_FILE)
    new = [o for o in bpy.data.objects if o not in before]; ob = [o for o in new if o.type == "MESH"][0]
    mat_ = ob.data.materials[0]; mat_.name = "bw_rock"
    for im in bpy.data.images:
        if im.size[0] > 1024: im.scale(1024, 1024)
    me = ob.data; me.calc_loop_triangles(); uvd = me.uv_layers.active.data; mw = ob.matrix_world
    bins = {}
    for t in me.loop_triangles:
        ps = [mw @ me.vertices[v].co for v in t.vertices]; c = sum((p for p in ps), Vector()) / 3
        if c.y < 1.6: continue
        k = int((c.x + 48.2) // 4.0)
        if k < 2 or k > 20: continue
        bins.setdefault(k, []).append((ps, [tuple(uvd[l].uv) for l in t.loops]))
    chunks = []; dg = bpy.context.evaluated_depsgraph_get()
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
        d = o2.modifiers.new("dec", "DECIMATE"); d.ratio = 0.3; d.use_collapse_triangulate = True
        bpy.context.view_layer.update(); ev = o2.evaluated_get(bpy.context.evaluated_depsgraph_get()); me2 = ev.to_mesh()
        uu = me2.uv_layers[0].data
        tris = [([tuple(me2.vertices[v].co) for v in p.vertices], [tuple(uu[l].uv) for l in p.loop_indices]) for p in me2.polygons]
        ev.to_mesh_clear(); bpy.data.objects.remove(o2, do_unlink=True); bpy.data.meshes.remove(m)
        chunks.append(tris)
    for o in new: bpy.data.objects.remove(o, do_unlink=True)
    print("bw chunks", len(chunks), "tris/chunk", [len(c) for c in chunks])
    return mat_, chunks
BW_MAT, BW_CHUNKS = load_bw_chunks()
STEP = 4.0 * BW_SC
for ri, r in enumerate(RUNS):
    P, N, T, s, hc, style = r["P"], r["N"], r["T"], r["s"], r["hc"], r["style"]
    pos = 1.0
    while pos < s[-1] - 1.0:
        i = int(np.searchsorted(s, pos)); i = min(i, len(P) - 1)
        if style[i] == "rip":
            ch = BW_CHUNKS[int(hashf(int(pos * 10), ri + 11) * len(BW_CHUNKS)) % len(BW_CHUNKS)]; sc = BW_SC * (0.92 + 0.16 * hashf(int(pos * 7), ri))
            t_, n_ = T[i], N[i]; base = P[i]; z0 = hc[i] - 0.2
            for ps, uv in ch:
                pts = []
                for (x, y, z) in ps:
                    d_ = -0.2 + sc * (10.5 - y)
                    pts.append((base[0] + t_[0] * x * sc + n_[0] * d_, base[1] + t_[1] * x * sc + n_[1] * d_, z0 + sc * (z - 3.4)))
                cen = [sum(p[k] for p in pts) / 3 for k in range(3)]
                MK("bwrock").face(pts, uv, None)
        pos += STEP * 0.92

# ---- rails, lamps, benches, path, palms: along the shore runs ---------------------------------------------------------------------------------
def lamp(x, y, z, yaw):
    prism_n("metal", x, y, 0.16, 0.13, z, z + 0.35, 8, 1.0)
    prism_n("metal", x, y, 0.075, 0.05, z + 0.35, z + 4.6, 8, 1.0, cap=False)
    ax, ay = math.cos(yaw), math.sin(yaw)
    rodq("metal", (x, y, z + 4.5), (x + ax * 0.9, y + ay * 0.9, z + 4.5), 0.03, 0.03)
    box("lamp", x + ax * 0.95, y + ay * 0.95, yaw, 0.2, 0.2, z + 4.2, z + 4.5, 1.0, top=False)
    box("metal", x + ax * 0.95, y + ay * 0.95, yaw, 0.26, 0.26, z + 4.5, z + 4.58, 1.0)
    hip_roof("metal", x + ax * 0.95, y + ay * 0.95, yaw, 0.2, 0.2, z + 4.58, z + 4.8, 0.08, 1.0)

def bench(x, y, z, yaw):
    c, s_ = math.cos(yaw), math.sin(yaw)       # yaw = direction the sitter faces (toward the water)
    def at_(u, v): return (x - c * u - s_ * v * 0, y - s_ * u + c * v * 0)
    f = lambda u, v: (x + c * u - s_ * v, y + s_ * u + c * v)       # u forward, v left
    for k in range(5):      # seat slats
        px, py = f(-0.1 + 0.09 * k - 0.2, 0.0); box("timber", px, py, yaw, 0.05, 0.9, z + 0.44, z + 0.48, 1.0)
    for k in range(3):      # back slats
        px, py = f(-0.28 - 0.04 * k, 0.0); box("timber", px, py, yaw, 0.02, 0.9, z + 0.62 + 0.12 * k, z + 0.72 + 0.12 * k, 1.0)
    for v in (-0.8, 0.8):
        px, py = f(-0.1, v); box("metal", px, py, yaw, 0.2, 0.03, z, z + 0.44, 1.0); px, py = f(-0.28, v); box("metal", px, py, yaw, 0.03, 0.03, z + 0.44, z + 0.95, 1.0)

lamps, benches, palm_items = [], [], []
for ri, r in enumerate(RUNS):
    P, N, T, s, hc, style = r["P"], r["N"], r["T"], r["s"], r["hc"], r["style"]; n = len(P)
    # guard rail on the wall stretches: posts every 2 m + two rails
    last = None; rail_pts = []
    for i in range(0, n - 2, 2):
        if style[i] != "wall" or style[min(i + 2, n - 1)] != "wall": last = None; continue
        a = P[i] - N[i] * 0.15; b = P[i + 2] - N[i + 2] * 0.15; za, zb = hc[i], hc[i + 2]
        for pz in (0.0,):
            Q  # noqa
        pa, pb = (a[0], a[1], za), (b[0], b[1], zb)
        rodq("metal", (pa[0], pa[1], za + 1.05), (pb[0], pb[1], zb + 1.05), 0.03, 0.03)
        rodq("metal", (pa[0], pa[1], za + 0.55), (pb[0], pb[1], zb + 0.55), 0.015, 0.015)
        rodq("metal", (pa[0], pa[1], za), (pa[0], pa[1], za + 1.05), 0.025, 0.025)
        rodq("metal", (pb[0], pb[1], zb), (pb[0], pb[1], zb + 1.05), 0.025, 0.025)
        for t in (0.33, 0.66): rodq("metal", (pa[0] + (pb[0] - pa[0]) * t, pa[1] + (pb[1] - pa[1]) * t, za + (zb - za) * t + 0.55), (pa[0] + (pb[0] - pa[0]) * t, pa[1] + (pb[1] - pa[1]) * t, za + (zb - za) * t + 1.05), 0.008, 0.008)
    # promenade, 3 m wide, 5.4 m inland of the shore
    off = 5.4; pw = 1.5
    for i in range(n - 1):
        pa = P[i] - N[i] * off; pb = P[i + 1] - N[i + 1] * off
        if not (landq(*pa) and landq(*pb)): continue
        za, zb = G(*pa) + 0.03, G(*pb) + 0.03
        a0, a1 = pa - N[i] * pw, pa + N[i] * pw; b0, b1 = pb - N[i + 1] * pw, pb + N[i + 1] * pw
        Q("paver", [(a0[0], a0[1], za), (b0[0], b0[1], zb), (b1[0], b1[1], zb), (a1[0], a1[1], za)], [(s[i] / 4, 0), (s[i + 1] / 4, 0), (s[i + 1] / 4, 0.75), (s[i] / 4, 0.75)], (0, 0, 1))
    for i in range(10, n - 10, 24):
        p = P[i] - N[i] * (off + pw + 0.6)
        if landq(*p): lamps.append((p[0], p[1], G(*p), math.atan2(N[i][1], N[i][0])))
    for i in range(24, n - 10, 44):
        p = P[i] - N[i] * (off - pw - 0.35)
        if landq(*p) and style[i] == "wall": benches.append((p[0], p[1], G(*p) + 0.0, math.atan2(N[i][1], N[i][0])))
    for i in range(6, n - 6, 15):
        p = P[i] - N[i] * (off + pw + 4.0 + 3 * rnd.random()); q = P[i] - N[i] * (off + pw + 1.8)
        if landq(*p):
            ang = float(np.hypot(p[0] - SHELL_C[0], p[1] - SHELL_C[1]))
            if ang > 28: palm_items.append((rnd.choice(("fan", "fan", "fan2", "date")), p[0], p[1], G(*p) - 0.05))
for l in lamps: lamp(*l)
for b_ in benches: bench(*b_)
print("lamps", len(lamps), "benches", len(benches), "palm sites", len(palm_items))

# ---- lawn: constrained Delaunay over the land polygon(s) -----------------------------------------------------------------------------------
def lawn():
    # boundary: shore points pulled inland 0.9 m; interior: 4 m grid; loops of the roi runs, closed by the roi edge are skipped: build lawn per land cell instead
    pts = []
    for x in np.arange(-135, 215, 3.0):
        for y in np.arange(-200, 118, 3.0):
            pts.append((x, y))
    for x in np.arange(-300, -112, 3.0):
        for y in np.arange(82, 205, 3.0): pts.append((x, y))
    pts = np.array(pts)
    d2 = np.min((pts[:, None, 0] - CP[None, :, 0]) ** 2 + (pts[:, None, 1] - CP[None, :, 1]) ** 2, axis=1) if len(pts) < 3000 else None
    # nearest distance in chunks
    dist = np.zeros(len(pts))
    for a in range(0, len(pts), 500):
        sl = slice(a, a + 500); dist[sl] = np.sqrt(((pts[sl, None, 0] - CP[None, :, 0]) ** 2 + (pts[sl, None, 1] - CP[None, :, 1]) ** 2).min(1))
    inside = np.array([landq(x, y) for x, y in pts]) & (dist > 3.0)
    # shore ring at 0.9 m inland (every 2 m) so the lawn meets the cap
    ring = []
    for r in RUNS:
        for i in range(0, len(r["P"]), 2): ring.append(r["P"][i] - r["N"][i] * 0.9)
    ring = np.array(ring)
    inl = np.array([landq(*p) for p in ring]); ring = ring[inl]
    allp = np.vstack([pts[inside], ring])
    z = gz(allp[:, 0], allp[:, 1]) + 0.01
    # delaunay on all points, keep triangles whose centroid is land and not much beyond the ring
    res = geometry.delaunay_2d_cdt([Vector((p[0], p[1])) for p in allp], [], [], 0, 1e-4)
    verts, faces = res[0], res[2]
    keep = 0
    for f in faces:
        vv = [verts[i] for i in f]; cx = sum(v.x for v in vv) / 3; cy = sum(v.y for v in vv) / 3
        e = max((vv[0] - vv[1]).length, (vv[1] - vv[2]).length, (vv[2] - vv[0]).length)
        if not landq(cx, cy) or e > 9.5: continue
        dd = np.sqrt(((CP[:, 0] - cx) ** 2 + (CP[:, 1] - cy) ** 2).min())
        if dd < 1.0: continue
        pts3 = [(v.x, v.y, 0) for v in vv]; zz = gz([p[0] for p in pts3], [p[1] for p in pts3]) + 0.01
        Q("grass", [(pts3[k][0], pts3[k][1], zz[k]) for k in range(3)], [(pts3[k][0] / 8.0, pts3[k][1] / 8.0) for k in range(3)], (0, 0, 1)); keep += 1
    print("lawn tris", keep)
lawn()

# ---- The Rady Shell ---------------------------------------------------------------------------------------------------------------------
ZS = G(*SP(14, 0, 0)[:2]) + 1.0       # stage floor
def Wd(s): return 6.0 + 17.0 * s ** 0.62
def Hh(s): return 4.0 + 8.5 * s ** 0.72
def OFF(s): return 0.6 + 3.2 * s ** 8
def Us(s, th): return 21.0 * s ** 1.15 + 10.0 * s ** 1.6 * math.sin(th)
def shell_pt(s, th, off):
    W, H = Wd(s) + off, Hh(s) + off * 1.1
    return SP(Us(s, th) - off * 0.2, -W * math.cos(th), ZS + H * math.sin(th))
def shell():
    NS, NT = 30, 44
    def grid(off, key, inward):
        for i in range(NS):
            for j in range(NT):
                s0, s1 = 0.02 + 0.98 * i / NS, 0.02 + 0.98 * (i + 1) / NS; t0, t1 = math.pi * j / NT, math.pi * (j + 1) / NT
                o0, o1 = (off(s0), off(s1)); ps = [shell_pt(s0, t0, o0), shell_pt(s0, t1, o0), shell_pt(s1, t1, o1), shell_pt(s1, t0, o1)]
                c = SP(Us(s0, 1.5) + 4, 0, ZS + 5.0 + 3 * s0)
                mid = [sum(p[k] for p in ps) / 4 for k in range(3)]; hint = tuple((c[k] - mid[k]) * (1 if inward else -1) for k in range(3))
                u = [j / 2.5, (j + 1) / 2.5]; Q(key, ps, [(u[0], s0 * 6), (u[1], s0 * 6), (u[1], s1 * 6), (u[0], s1 * 6)], hint)
    grid(lambda s_: -0.5 * sum(math.exp(-((s_ - c) / 0.022) ** 2) for c in (0.3, 0.52, 0.74, 0.92)), "shell", True); grid(OFF, "shell", False)
    # rolled lip at s = 1: five-point round profile joining inner and outer arch
    prof = [(0.0, 0.0), (0.18, 0.2), (0.45, 0.32), (0.62, 0.22), (0.6, 0.0)]
    for j in range(NT):
        t0, t1 = math.pi * j / NT, math.pi * (j + 1) / NT
        def rp(t, k):
            a = shell_pt(1.0, t, 0.0); b = shell_pt(1.0, t, OFF(1.0)); f = k / 4.0
            lip = 1.5 * math.sin(math.pi * f) ** 0.7
            p = [a[c] + (b[c] - a[c]) * f for c in range(3)]
            return (p[0] + FW[0] * lip, p[1] + FW[1] * lip, p[2] + 0.1 * lip)
        for k in range(4):
            ps = [rp(t0, k), rp(t1, k), rp(t1, k + 1), rp(t0, k + 1)]; mid = [sum(p[c] for p in ps) / 4 for c in range(3)]
            cen = SP(Us(1.0, 1.5) - 1, 0, ZS + 6.0)
            Q("shell", ps, [(j / 2.5, 6 + k * 0.2), ((j + 1) / 2.5, 6 + k * 0.2), ((j + 1) / 2.5, 6.2 + k * 0.2), (j / 2.5, 6.2 + k * 0.2)], (mid[0] - cen[0], mid[1] - cen[1], mid[2] - cen[2]))
    # back cap closing the outer shell at s = 0.02 and a dark stage opening inside
    s = 0.02; back = [shell_pt(s, math.pi * j / NT, OFF(s)) for j in range(NT + 1)]
    for j in range(NT):
        Q("shell", [back[j], back[j + 1], SP(Us(s, 0) - 0.12, 0, ZS)], [(j / 8, 1), ((j + 1) / 8, 1), (0.5, 0)], (-FW[0], -FW[1], 0))
    inner = [shell_pt(s, math.pi * j / NT, 0.0) for j in range(NT + 1)]
    for j in range(NT):
        Q("dark", [inner[j], inner[j + 1], SP(Us(s, 0) + 0.4, 0, ZS)], [(0, 0), (1, 0), (0.5, 1)], (FW[0], FW[1], 0))
    # stage deck: outline = bowl foot arches, front bows out to u = 28
    outl = [SP(Us(0.02, 0), -Wd(0.02), 0)]
    for k in range(1, 9): s_ = 0.02 + 0.98 * k / 8; outl.append(SP(Us(s_, 0), -Wd(s_), 0))
    for k in range(1, 12):
        a = math.pi * k / 12; outl.append(SP(22.0 + 6.5 * math.sin(a), -21.0 * math.cos(a), 0))
    for k in range(8, -1, -1): s_ = 0.02 + 0.98 * k / 8; outl.append(SP(Us(s_, 0), Wd(s_), 0))
    outl = [(p[0], p[1]) for p in outl]
    cx_, cy_ = SP(11, 0, 0)[:2]
    for i in range(len(outl)):
        a, b = outl[i], outl[(i + 1) % len(outl)]; L = math.hypot(b[0] - a[0], b[1] - a[1])
        if L < 1e-6: continue
        za, zb = ZS - 6.0, ZS
        Q("cap", [(a[0], a[1], za), (b[0], b[1], za), (b[0], b[1], zb), (a[0], a[1], zb)], [(0, za / 4), (L / 4, za / 4), (L / 4, zb / 4), (0, zb / 4)], (b[1] - a[1], -(b[0] - a[0]), 0))
        Q("stage", [(a[0], a[1], ZS), (b[0], b[1], ZS), (cx_, cy_, ZS)], [(0, 0), (1, 0), (0.5, 1)], (0, 0, 1))
        ma = (a[0] * 1.0, a[1] * 1.0)
    # stage house behind the bowl: white block with a dark glazed band, flat roof, rooftop plant
    hc_ = SP(-8.5, 0, 0); yaw = math.atan2(FW[1], FW[0])
    box("shell", hc_[0], hc_[1], yaw, 8.0, 15.0, ZS - 6.0, ZS + 9.0, 4.0)
    for sd in (-1, 1):
        pass
    bx = SP(-16.4, 0, 0)
    box("glass", bx[0], bx[1], yaw, 0.15, 12.0, ZS + 1.6, ZS + 4.6, 4.0, top=False)
    box("steel", hc_[0], hc_[1], yaw, 8.4, 15.4, ZS + 9.0, ZS + 9.5, 4.0)
    box("dark", hc_[0], hc_[1], yaw, 8.1, 15.1, ZS + 5.6, ZS + 6.9, 4.0, top=False)      # darker band
    for k in range(-5, 6):                                                              # vertical panel fins on the back and sides
        pb_ = SP(-16.6, k * 2.7, 0); box("steel", pb_[0], pb_[1], yaw, 0.12, 0.08, ZS - 0.5, ZS + 9.0, 1.0, top=False)
    for k in range(-2, 3):
        for sd in (-1, 1):
            ps_ = SP(-8.5 + k * 3.2, sd * 15.1, 0); box("steel", ps_[0], ps_[1], yaw, 0.08, 0.12, ZS - 0.5, ZS + 9.0, 1.0, top=False)
    for zr in (ZS + 3.0, ZS + 7.8):
        box("steel", hc_[0], hc_[1], yaw, 8.06, 15.06, zr, zr + 0.1, 4.0, top=False)
    for (u, v, hx, hy, h) in ((-9, -7, 2.5, 2.0, 2.2), (-6, 5, 3.0, 2.0, 1.6), (-11, 9, 1.8, 1.4, 2.6)):
        p = SP(u, v, 0); box("steel", p[0], p[1], yaw, hx, hy, ZS + 9.5, ZS + 9.5 + h, 2.0)
    # video screen pylons and delay towers either side of the lawn
    for sd in (-1, 1):
        p = SP(24.0, sd * 32.0, 0); yw = yaw + sd * 0.25
        box("shell", p[0], p[1], yw, 0.5, 0.35, ZS - 1.0, ZS + 9.4, 4.0)
        p2 = SP(24.4, sd * 32.0, 0); box("screen", p2[0], p2[1], yw, 0.35, 4.4, ZS + 4.2, ZS + 9.0, 2.0)
        box("metal", p2[0], p2[1], yw, 0.4, 4.6, ZS + 4.0, ZS + 4.2, 2.0)
shell()

# audience-side: low retaining wall + lawn steps are DEM; paved plaza strip in front of the stage
def plaza():
    pts = [SP(23 + 8.5 * math.sin(math.pi * k / 16), -22 + 44 * k / 16 * 0 + (-22.0 * math.cos(math.pi * k / 16)) * 0 - 20.0 * math.cos(math.pi * k / 16), 0) for k in range(17)]
    return pts
for k in range(16):       # curved apron wall, 0.5 m paver band around the stage front
    a0, a1 = math.pi * k / 16, math.pi * (k + 1) / 16
    pa = SP(22.0 + 6.5 * math.sin(a0) + 1.2, -20.0 * math.cos(a0) * 1.0, 0); pb = SP(22.0 + 6.5 * math.sin(a1) + 1.2, -20.0 * math.cos(a1), 0)
    pc = SP(22.0 + 6.5 * math.sin(a1) + 5.5, -20.0 * math.cos(a1) * 1.12, 0); pd = SP(22.0 + 6.5 * math.sin(a0) + 5.5, -20.0 * math.cos(a0) * 1.12, 0)
    Q("paver", [(pa[0], pa[1], G(pa[0], pa[1]) + 0.04), (pb[0], pb[1], G(pb[0], pb[1]) + 0.04), (pc[0], pc[1], G(pc[0], pc[1]) + 0.04), (pd[0], pd[1], G(pd[0], pd[1]) + 0.04)],
      [(pa[0] / 4, pa[1] / 4), (pb[0] / 4, pb[1] / 4), (pc[0] / 4, pc[1] / 4), (pd[0] / 4, pd[1] / 4)], (0, 0, 1))

# ---- axial promenade + park buildings ---------------------------------------------------------------------------------------------------
def path_poly(pts, w, key="paver", lift=0.03):
    pts = [np.array(p, float) for p in pts]; Pp = [];
    for a, b in zip(pts, pts[1:]):
        L = np.hypot(*(b - a)); m = max(1, int(L / 3.0))
        for k in range(m): Pp.append(a + (b - a) * k / m)
    Pp.append(pts[-1]); Pp = np.array(Pp); T = np.gradient(Pp, axis=0); T /= np.hypot(T[:, 0], T[:, 1])[:, None] + 1e-9; Nn = np.stack([-T[:, 1], T[:, 0]], 1)
    sc = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(Pp, axis=0).T))])
    for i in range(len(Pp) - 1):
        a0, a1 = Pp[i] - Nn[i] * w, Pp[i] + Nn[i] * w; b0, b1 = Pp[i + 1] - Nn[i + 1] * w, Pp[i + 1] + Nn[i + 1] * w
        if not (landq(*Pp[i]) and landq(*Pp[i + 1])): continue
        z = [G(*q) + lift for q in (a0, b0, b1, a1)]
        Q(key, [(a0[0], a0[1], z[0]), (b0[0], b0[1], z[1]), (b1[0], b1[1], z[2]), (a1[0], a1[1], z[3])], [(sc[i] / 4, 0), (sc[i + 1] / 4, 0), (sc[i + 1] / 4, w * 2 / 4), (sc[i] / 4, w * 2 / 4)], (0, 0, 1))
    return Pp
axis_end = (SH_O[0] + FW[0] * 190, SH_O[1] + FW[1] * 190)
spine = path_poly([SP(34, 0, 0)[:2], SP(70, -6, 0)[:2], axis_end], 2.2)
for i in range(4, len(spine) - 2, 6):            # lamps along the spine
    a = spine[i]; nn = np.array([-FW[1], FW[0]])
    for sd in (-1, 1):
        p = a + nn * sd * 3.2
        if landq(*p) and gz([p[0]], [p[1]])[0] > 1.5: lamps.append((p[0], p[1], G(*p), math.atan2(-sd * nn[1], -sd * nn[0]))); lamp(p[0], p[1], G(*p), math.atan2(-sd * nn[1], -sd * nn[0]))
    if i % 18 == 4:
        p = a + np.array([-FW[1], FW[0]]) * 3.0
        if landq(*p): palm_items.append(("date", p[0], p[1], G(*p) - 0.05))
for i in range(10, len(spine) - 2, 10):          # fan palm rows along the spine
    a = spine[i]; nn = np.array([-FW[1], FW[0]])
    for sd in (-1, 1):
        p = a + nn * sd * 8.0
        if landq(*p) and G(*p) > 1.8: palm_items.append(("fan", p[0], p[1], G(*p) - 0.05))

def park_house(ll, yawdeg, hx, hy):
    x, y = A.xy(*ll); yaw = math.radians(90 - yawdeg); z = G(x, y)
    box("stucco", x, y, yaw, hx, hy, z - 0.5, z + 3.4, 3.0)
    hip_roof("roof", x, y, yaw, hx, hy, z + 3.4, z + 4.6, 0.5, 3.0)
    box("dark", x, y, yaw, hx + 0.02, 0.02, z + 0.1, z + 2.5, 1.0, top=False)
    for u in (-hx * 0.5, hx * 0.5):
        c, s_ = math.cos(yaw), math.sin(yaw); px, py = x + c * u - s_ * (hy + 0.03), y + s_ * u + c * (hy + 0.03)
        box("dark", px, py, yaw, 0.5, 0.02, z + 0.1, z + 2.3, 1.0, top=False)
park_house((32.70450, -117.16450), 38, 4.8, 2.6)
park_house((32.70424, -117.16428), 39, 5.6, 2.8)

# ---- fishing pier (replaces "Marina Park Pier Restaurant") ---------------------------------------------------------------------------------
PIER_T = A.xy(32.70457, -117.16332)
bi = int(np.argmin(np.hypot(CP[:, 0] - PIER_T[0], CP[:, 1] - PIER_T[1])))
rr = [r for r in RUNS]; best = None
for r in RUNS:
    d_ = np.hypot(r["P"][:, 0] - PIER_T[0], r["P"][:, 1] - PIER_T[1]); k = int(d_.argmin())
    if best is None or d_[k] < best[0]: best = (d_[k], r, k)
_, pr, pk = best; pp = pr["P"][pk]; pn = pr["N"][pk]; ph = pr["hc"][pk]
PL = 52.0; pyaw = math.atan2(pn[1], pn[0])
def pier():
    c, s_ = pn[0], pn[1]; f = lambda u, v: (pp[0] + c * u - s_ * v, pp[1] + s_ * u + c * v)
    zt = ph + 0.15
    for k in range(int(PL / 3.0) + 1):                                   # deck planks as 3 m panels, beams, piles
        u0, u1 = -1.0 + 3.0 * k, min(PL, 2.0 + 3.0 * k)
        if u0 >= PL: break
        pts = [f(u0, -2.0), f(u1, -2.0), f(u1, 2.0), f(u0, 2.0)]
        Q("timber", [(p[0], p[1], zt) for p in pts], [((u0) / 4, 0), (u1 / 4, 0), (u1 / 4, 1), (u0 / 4, 1)], (0, 0, 1))
        for v in (-2.0, 2.0):
            a, b = f(u0, v), f(u1, v); Q("timber", [(a[0], a[1], zt - 0.45), (b[0], b[1], zt - 0.45), (b[0], b[1], zt), (a[0], a[1], zt)], [(0, 0), (1, 0), (1, 0.2), (0, 0.2)], (s_ * (1 if v > 0 else -1) * -1, c * (1 if v > 0 else -1), 0) if False else (-s_ * (1 if v > 0 else -1), c * (1 if v > 0 else -1), 0))
    for k in range(0, int(PL / 4.5) + 1):
        u = 1.5 + 4.5 * k
        if u > PL: break
        for v in (-1.8, 0.0, 1.8):
            x, y = f(u, v); prism_n("pile", x, y, 0.19, 0.17, -2.5, zt - 0.4, 8, 3.0, cap=False)
        a, b = f(u, -2.2), f(u, 2.2); rodq("timber", (a[0], a[1], zt - 0.5), (b[0], b[1], zt - 0.5), 0.12, 0.15)
    # T-head
    for k in range(3):
        pts = [f(PL - 0.5, -8.0 + k * 5.34), f(PL + 5.0, -8.0 + k * 5.34), f(PL + 5.0, -8.0 + (k + 1) * 5.34), f(PL - 0.5, -8.0 + (k + 1) * 5.34)]
        Q("timber", [(p[0], p[1], zt) for p in pts], [(0, 0), (1, 0), (1, 1), (0, 1)], (0, 0, 1))
    for u in (PL, PL + 4.0):
        for v in (-7.0, -3.5, 0.0, 3.5, 7.0):
            x, y = f(u, v); prism_n("pile", x, y, 0.19, 0.17, -2.5, zt - 0.4, 8, 3.0, cap=False)
    # rails along both sides + around the head, lamps, a shade shelter
    def railrun(pa, pb):
        a, b = f(*pa), f(*pb)
        rodq("steel", (a[0], a[1], zt + 1.05), (b[0], b[1], zt + 1.05), 0.035, 0.035); rodq("steel", (a[0], a[1], zt + 0.55), (b[0], b[1], zt + 0.55), 0.02, 0.02)
        L = math.hypot(b[0] - a[0], b[1] - a[1])
        for k in range(int(L / 2.0) + 1):
            t = min(1.0, k * 2.0 / L); x, y = a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t; rodq("steel", (x, y, zt), (x, y, zt + 1.05), 0.03, 0.03)
    railrun((0.5, -2.0), (PL + 5.0, -2.0)); railrun((0.5, 2.0), (PL + 5.0, 2.0)); railrun((PL + 5.0, -8.0), (PL + 5.0, 8.0)); railrun((PL - 0.5, -8.0), (PL - 0.5, -2.0)); railrun((PL - 0.5, 2.0), (PL - 0.5, 8.0))
    railrun((PL - 0.5, -8.0), (PL + 5.0, -8.0)); railrun((PL - 0.5, 8.0), (PL + 5.0, 8.0))
    for u in range(6, int(PL), 14):
        for v in (-1.7, 1.7): x, y = f(u, v); lamp(x, y, zt, pyaw + (math.pi / 2 if v > 0 else -math.pi / 2))
    sx, sy = f(PL + 1.5, 0.0)
    for dx, dy in ((-2, -2.5), (2, -2.5), (-2, 2.5), (2, 2.5)):
        x, y = f(PL + 1.5 + dx, dy); rodq("timber", (x, y, zt), (x, y, zt + 3.0), 0.1, 0.1)
    hip_roof("roof", sx, sy, pyaw, 2.6, 3.1, zt + 3.0, zt + 4.1, 0.5, 3.0)
    for u in (PL + 0.5, PL + 2.5):
        x, y = f(u, 7.4); bench(x, y, zt, pyaw + math.pi / 2)
    for u in (12, 30):
        x, y = f(u, 1.6); bench(x, y, zt, pyaw - math.pi / 2)
pier()

# ---- trees (coral / ficus / eucalyptus park trees) ------------------------------------------------------------------------------------------
def tree(x, y, z, h, seed):
    rr = random.Random(seed); lean = rr.uniform(0, 6.28)
    for t in range(rr.choice((2, 3))):
        a = rr.uniform(0, 6.28); sp = rr.uniform(0.2, 0.5)
        path = [(x + math.cos(a) * sp * k * 0.5 + math.cos(lean) * 0.2 * k, y + math.sin(a) * sp * k * 0.5, z + h * 0.55 * k / 4) for k in range(5)]
        for k in range(4):
            r0, r1 = 0.26 - 0.04 * k - t * 0.03, 0.26 - 0.04 * (k + 1) - t * 0.03
            for q in range(5):
                a0, a1 = 2 * math.pi * q / 5, 2 * math.pi * (q + 1) / 5
                p0 = [(path[k][0] + r0 * math.cos(a0), path[k][1] + r0 * math.sin(a0), path[k][2]), (path[k][0] + r0 * math.cos(a1), path[k][1] + r0 * math.sin(a1), path[k][2])]
                p1 = [(path[k + 1][0] + r1 * math.cos(a1), path[k + 1][1] + r1 * math.sin(a1), path[k + 1][2]), (path[k + 1][0] + r1 * math.cos(a0), path[k + 1][1] + r1 * math.sin(a0), path[k + 1][2])]
                Q("bark", p0 + p1, [(q / 5, path[k][2] / 2), ((q + 1) / 5, path[k][2] / 2), ((q + 1) / 5, path[k + 1][2] / 2), (q / 5, path[k + 1][2] / 2)], (math.cos((a0 + a1) / 2), math.sin((a0 + a1) / 2), 0))
    for lump in range(rr.choice((3, 4))):
        cx = x + rr.uniform(-1.6, 1.6); cy = y + rr.uniform(-1.6, 1.6); cz = z + h * rr.uniform(0.72, 0.95); R = h * rr.uniform(0.28, 0.40)
        bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
        for v in bm.verts:
            k = 1.0 + 0.22 * math.sin(v.co.x * 3.1 + seed) * math.cos(v.co.y * 2.7) + 0.12 * rr.random(); v.co = Vector((v.co.x * R * k * 1.2, v.co.y * R * k * 1.2, v.co.z * R * k * 0.8))
        for f_ in bm.faces:
            ps = [(cx + v.co.x, cy + v.co.y, cz + v.co.z) for v in f_.verts]
            Q("leaf", ps, [(p[0] / 3 + 0.2 * p[2], p[1] / 3 + 0.2 * p[2]) for p in ps], (sum(p[0] for p in ps) / 3 - cx, sum(p[1] for p in ps) / 3 - cy, sum(p[2] for p in ps) / 3 - cz))
        bm.free()
trees = 0
for _ in range(400):
    x = rnd.uniform(-135, 215); y = rnd.uniform(-200, 118)
    if not landq(x, y): continue
    dsh = math.hypot(x - SHELL_C[0], y - SHELL_C[1])
    if dsh < 36: continue
    u = (x - SH_O[0]) * FW[0] + (y - SH_O[1]) * FW[1]; v = -(x - SH_O[0]) * FW[1] + (y - SH_O[1]) * FW[0]
    if 10 < u < 130 and abs(v) < 17: continue          # keep the audience lawn open
    if np.sqrt(((CP[:, 0] - x) ** 2 + (CP[:, 1] - y) ** 2).min()) < 12: continue
    if any(math.hypot(x - tx, y - ty) < 9 for tx, ty in [(q[1], q[2]) for q in palm_items]): continue
    tree(x, y, G(x, y) - 0.05, rnd.uniform(6.5, 10.0), rnd.randint(0, 9999)); trees += 1
    if trees >= 26: break
print("trees", trees)

# ---- build objects -----------------------------------------------------------------------------------------------------------------------------
objs = []; BEVEL = {"cap", "metal", "steel", "timber", "stucco", "stage", "screen", "roof", "lamp"}
for key, m in _meshes.items():
    bm = m.bm
    for f in bm.faces: f.smooth = True
    if key not in ('rocks',): bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.002)
    for e in bm.edges: e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(32))
    if key in ("rocks", "rockbase"):
        for e in bm.edges: e.smooth = False if key == "rocks" else e.smooth
    me = bpy.data.meshes.new("mps_" + key); bm.to_mesh(me); bm.free()
    me.materials.append(MATS[key]())
    ob = bpy.data.objects.new("mps_" + key, me); bpy.context.scene.collection.objects.link(ob); objs.append(ob)
    if key in BEVEL:
        bv = ob.modifiers.new("bevel", "BEVEL"); bv.width = 0.03; bv.segments = 2; bv.limit_method = "ANGLE"; bv.angle_limit = math.radians(35)
    print("MESH", key, len(me.polygons), "faces")

# palms (linked duplicates of the shared templates)
palms.make_templates()
dups = []
placed = []
for kind, x, y, z in palm_items:
    if any(math.hypot(x - q[0], y - q[1]) < 13.0 for q in placed): continue
    placed.append((x, y))
# shell-side date palm clusters
for (u, v) in ((30, -34), (34, -30), (30, 34), (-14, -24), (-18, -22), (-20, 24), (45, 20), (50, -22)):
    p = SP(u, v, 0)
    if landq(p[0], p[1]): placed.append((p[0], p[1]))
kinds = ("fan", "fan2", "date")
for i, (x, y) in enumerate(placed):
    if not landq(x, y): continue
    kind = "date" if hashf(i, 5) < 0.22 else ("fan" if hashf(i, 6) < 0.65 else "fan2")
    dups.append(palms.place(kind, x, y, G(x, y) - 0.1, scale=0.8 + 0.4 * hashf(i, 7), yaw=hashf(i, 8) * 360, name="mps_palm", tilt=(rnd.uniform(-2, 2), rnd.uniform(-2, 2))))
print("palms", len(dups))
objs += dups

blend = os.path.join(os.path.dirname(os.path.abspath(__file__)), "marina_park_south_master.blend")
export(ID, A, REPLACES, objs, blend)

# ---- previews ------------------------------------------------------------------------------------------------------------------------------
def terrain_proxy():
    """Preview only (not exported): the game's DEM ground as a dark-earth mesh so the lawn / wall have something to sit on."""
    bm = bmesh.new()
    for j in range(0, len(GY) - 2, 2):
        for i in range(0, len(GX) - 2, 2):
            if LS[j, i] < 0.5: continue
            z = [float(HS[j + dj, i + di]) - 0.12 for dj, di in ((0, 0), (0, 2), (2, 2), (2, 0))]
            vs = [bm.verts.new((GX[i + di], GY[j + dj], z[k])) for k, (dj, di) in enumerate(((0, 0), (0, 2), (2, 2), (2, 0)))]
            try: bm.faces.new(vs)
            except ValueError: pass
    me = bpy.data.meshes.new("proxy"); bm.to_mesh(me); bm.free()
    m = bpy.data.materials.new("proxy"); m.use_nodes = True; m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.18, 0.15, 0.1, 1)
    me.materials.append(m); o = bpy.data.objects.new("proxy", me); bpy.context.scene.collection.objects.link(o)

PIERCAM = None
if "nopreview" not in sys.argv:
    terrain_proxy()
    head = pp + pn * (PL + 4); pc = head
    for ang in range(0, 360, 15):
        for dist in (90, 70, 50):
            q = head + np.array([math.cos(math.radians(ang)), math.sin(math.radians(ang))]) * dist
            if not landq(*q) and not landq(*(q + (head - q) * 0.5)) and ang in (90, 105, 120, 135, 150, 165, 180, 195, 210, 225, 240, 255, 270, 285, 300, 315, 330, 345, 0, 15, 30, 45, 60, 75): pc = q; break
        else: continue
        break
    print("PIER", pp, pn, "cam", pc, "water", not landq(*pc))
    PIERCAM = ((float(pc[0]), float(pc[1])), (float(pp[0] + pn[0] * (PL * 0.6)), float(pp[1] + pn[1] * PL * 0.6)), 5.0)
    V = {"shellW": ((-190, -20), (-70, 25), 12.0), "shellW2": ((-250, 40), (-70, 25), 12.0), "westshore": ((-95, -150), (0, -45), 6.0), "south": ((120, -330), (100, -150), 6.0),
         "pier": PIERCAM, "wide": ((-330, -170), (-20, -20), 10.0), "inlet": ((-10, 100), (50, 20), 8.0)}
    only = [a for a in sys.argv if a.startswith("view=")]
    sf = SP(75, 15, 0); sl = SP(10, 0, 0)
    V["shellF"] = ((sf[0], sf[1]), (sl[0], sl[1]), 11.0); VH = {"shellF": 9.0}
    for name, (cam, look, lh) in V.items():
        if only and "view=" + name not in only: continue
        c = A.latlon(*cam); l = A.latlon(*look); ch = VH.get(name, 3.0) if "VH" in dir() else 3.0
        preview(A, c, l, os.path.join(SCR, "prev_%s.png" % name), cam_h=ch, look_h=lh, lens=30 if name != "shellF" else 24, res=(1600, 900))
