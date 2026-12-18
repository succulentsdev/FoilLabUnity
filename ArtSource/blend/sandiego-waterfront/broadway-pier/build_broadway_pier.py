"""Embarcadero Broadway Pier (Port Pavilion cruise terminal) + Navy Broadway seawall + Tuna Harbor / G Street Mole shore + The Fish Market. Run:
D:/Blender/blender.exe -b --factory-startup --python-exit-code 1 -P build_broadway_pier.py [-- nopreview | view=<name>] [--retex]
Real-metre model, origin = anchor (32.7135, -117.1740), Z = 0 the bay water line. Shore traced from the game's DEM land mask, swept with wall / riprap."""
import sys, os, math, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE)); sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(os.path.dirname(HERE), "_shared"))
from sd_common import *
import bpy, bmesh, numpy as np
from mathutils import Vector
import bp_kit
from bp_kit import *
import make_textures as MT, palms

ID = "broadway-pier"
SCR = r"C:\Users\Grant\AppData\Local\Temp\claude\s\039730148563\scratchpad\blendassets\broadway-pier"
A = Anchor(32.7135, -117.1740)
REPLACES = ["Broadway Pier", "The Fish Market (Tuna Harbor)", "HL 497461861", "Shoreline riprap 315", "Shoreline riprap 316", "Shoreline riprap 317"]
if not os.path.exists(os.path.join(MT.TEX, "bp_deck.png")) or "--retex" in sys.argv: MT.make_all()
for o in list(bpy.data.objects): bpy.data.objects.remove(o, do_unlink=True)
rnd = random.Random(7)

MATS = {
    "deck":   lambda: mat("bp_deck", "bp_deck", rough=0.9),
    "wall":   lambda: mat("bp_wallface", "mps_wallface", rough=0.9),
    "cap":    lambda: mat("bp_cap", "mps_cap", rough=0.85),
    "paver":  lambda: mat("bp_paver", "mps_paver", rough=0.9),
    "pile":   lambda: mat("bp_pile", "mps_pile", rough=0.9),
    "timber": lambda: mat("bp_timber", "mps_timber", rough=0.9),
    "white":  lambda: mat("bp_white", "bp_white", rough=0.5),
    "roofw":  lambda: mat("bp_roof", "bp_roof", rough=0.45),
    "clad":   lambda: mat("bp_clad", "bp_clad", rough=0.7),
    "glass":  lambda: mat("bp_glass", "bp_glass", rough=0.08, metal=0.6),
    "fglass": lambda: mat("bp_fglass", rgb=(120, 150, 176), rough=0.1, metal=0.45),
    "fstucco": lambda: mat("bp_fstucco", rgb=(225, 222, 215), rough=0.9),
    "teal":   lambda: mat("bp_teal", "bp_teal", rough=0.08, metal=0.5),
    "stucco": lambda: mat("bp_stucco", "bp_stucco", rough=0.9),
    "awning": lambda: mat("bp_awning", "bp_awning", rough=0.85),
    "sign":   lambda: mat("bp_sign", "bp_sign", rough=0.6),
    "dark":   lambda: mat("bp_dark", rgb=(44, 46, 50), rough=0.7),
    "metal":  lambda: mat("bp_metal", rgb=(84, 86, 88), rough=0.45, metal=0.6),
    "fender": lambda: mat("bp_fender", rgb=(40, 40, 42), rough=0.85),
    "lamp":   lambda: mat("bp_lamp", rgb=(240, 236, 224), rough=0.4, emit=((255, 240, 205), 0.5)),
    "roofg":  lambda: mat("bp_roofg", rgb=(118, 134, 128), rough=0.5, metal=0.3),
    "rockbase": lambda: mat("bp_rockbase", rgb=(124, 126, 124), rough=0.95),
    "bwrock": lambda: BW_MAT,
}

def QA(key, pts, up=None, tile=4.0, swap=False):
    """Quad/poly with automatic real-metre UVs (vertical faces: along-wall / z; horizontal: x / y)."""
    n = Vector((0, 0, 0))
    for i in range(len(pts)):
        a, b = pts[i], pts[(i + 1) % len(pts)]
        n += Vector(((a[1] - b[1]) * (a[2] + b[2]), (a[2] - b[2]) * (a[0] + b[0]), (a[0] - b[0]) * (a[1] + b[1])))
    if n.length < 1e-9: return
    n.normalize()
    if abs(n.z) > 0.6: uv = [(p[0] / tile, p[1] / tile) for p in pts]
    else:
        tx, ty = -n.y, n.x; tl = math.hypot(tx, ty) or 1.0; tx, ty = tx / tl, ty / tl
        uv = [((p[0] * tx + p[1] * ty) / tile, p[2] / tile) for p in pts]
    if swap: uv = [(v, u) for u, v in uv]
    MK(key).face(pts, uv, up)

def plate(key, P, t, tile=4.0, swap=False):
    P = [Vector(p) for p in P]; n = (P[1] - P[0]).cross(P[3] - P[0]).normalized()
    if n.z < 0: n = -n
    Pb = [p - n * t for p in P]; c = sum(P, Vector()) / len(P)
    QA(key, [tuple(p) for p in P], tuple(n), tile, swap); QA(key, [tuple(p) for p in Pb], tuple(-n), tile, swap)
    for i in range(len(P)):
        j = (i + 1) % len(P); m = (P[i] + P[j]) / 2 - c
        QA(key, [tuple(P[i]), tuple(P[j]), tuple(Pb[j]), tuple(Pb[i])], (m.x, m.y, 0), tile)

def vwall(key, a, b, z0, z1, out, tile=4.0, v0=0.0):
    L = math.hypot(b[0] - a[0], b[1] - a[1])
    Q(key, [(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], [(0, (z0 - v0) / tile), (L / tile, (z0 - v0) / tile), (L / tile, (z1 - v0) / tile), (0, (z1 - v0) / tile)], (out[0], out[1], 0))

def facade(a, b, z0, z1, out, nb, nz, gkey="glass", fkey="white", recess=0.28, fw=0.12, bays_key=None):
    """Curtain wall on the plane a->b: recessed glass cells, protruding mullions + transoms (real depth). `out` = unit outward normal."""
    a = np.array(a, float); b = np.array(b, float); o = np.array(out, float); L = float(np.hypot(*(b - a))); d = (b - a) / L; yaw = math.atan2(d[1], d[0])
    for i in range(nb):
        for j in range(nz):
            s0, s1 = L * i / nb, L * (i + 1) / nb; zz0, zz1 = z0 + (z1 - z0) * j / nz, z0 + (z1 - z0) * (j + 1) / nz
            p = lambda s, z: (a[0] + d[0] * s - o[0] * recess, a[1] + d[1] * s - o[1] * recess, z)
            k = gkey if bays_key is None else bays_key(i, j)
            Q(k, [p(s0, zz0), p(s1, zz0), p(s1, zz1), p(s0, zz1)], [(0, 0), (1, 0), (1, 1), (0, 1)], (o[0], o[1], 0))
    off = (0.08 - recess) / 2; hy = (0.08 + recess) / 2
    for i in range(nb + 1):
        s = L * i / nb; box(fkey, a[0] + d[0] * s + o[0] * off, a[1] + d[1] * s + o[1] * off, yaw, fw / 2, hy, z0, z1, 2.0)
    for j in range(nz + 1):
        z = z0 + (z1 - z0) * j / nz; mc = a + d * L / 2 + o * off
        box(fkey, mc[0], mc[1], yaw, L / 2, hy, z - fw / 2, z + fw / 2, 2.0)

def pole(x, y, z, h, r0=0.16, r1=0.08, key="metal"):
    prism_n(key, x, y, r0, r1, z, z + h, 8, 2.0, cap=False)

def street_lamp(x, y, z, yaw, h=9.0):
    pole(x, y, z, h); ax, ay = math.cos(yaw), math.sin(yaw)
    rodq("metal", (x, y, z + h - 0.2), (x + ax * 1.6, y + ay * 1.6, z + h - 0.2), 0.05, 0.05)
    box("lamp", x + ax * 1.7, y + ay * 1.7, yaw, 0.35, 0.18, z + h - 0.5, z + h - 0.2, 1.0, top=False); box("metal", x + ax * 1.7, y + ay * 1.7, yaw, 0.4, 0.22, z + h - 0.2, z + h - 0.12, 1.0)

def lamp(x, y, z, yaw):
    prism_n("metal", x, y, 0.16, 0.13, z, z + 0.35, 8, 1.0); prism_n("metal", x, y, 0.075, 0.05, z + 0.35, z + 4.6, 8, 1.0, cap=False)
    ax, ay = math.cos(yaw), math.sin(yaw)
    rodq("metal", (x, y, z + 4.5), (x + ax * 0.9, y + ay * 0.9, z + 4.5), 0.03, 0.03)
    box("lamp", x + ax * 0.95, y + ay * 0.95, yaw, 0.2, 0.2, z + 4.2, z + 4.5, 1.0, top=False); box("metal", x + ax * 0.95, y + ay * 0.95, yaw, 0.26, 0.26, z + 4.5, z + 4.58, 1.0)
    hip_roof("metal", x + ax * 0.95, y + ay * 0.95, yaw, 0.2, 0.2, z + 4.58, z + 4.8, 0.08, 1.0)

def bench(x, y, z, yaw):
    c, s_ = math.cos(yaw), math.sin(yaw); f = lambda u, v: (x + c * u - s_ * v, y + s_ * u + c * v)
    for k in range(5): px, py = f(-0.3 + 0.09 * k, 0.0); box("timber", px, py, yaw, 0.05, 0.9, z + 0.44, z + 0.48, 1.0)
    for k in range(3): px, py = f(-0.28 - 0.04 * k, 0.0); box("timber", px, py, yaw, 0.02, 0.9, z + 0.62 + 0.12 * k, z + 0.72 + 0.12 * k, 1.0)
    for v in (-0.8, 0.8):
        px, py = f(-0.1, v); box("metal", px, py, yaw, 0.2, 0.03, z, z + 0.44, 1.0); px, py = f(-0.28, v); box("metal", px, py, yaw, 0.03, 0.03, z + 0.44, z + 0.95, 1.0)

# ============================== DEM / land mask ==========================================================================================
GX = np.arange(-330, 261, 2.0); GY = np.arange(-400, 421, 2.0); bp_kit.GX, bp_kit.GY = GX, GY
os.makedirs(SCR, exist_ok=True); _cache = os.path.join(SCR, "dem_bp.npz")
if os.path.exists(_cache): d = np.load(_cache); GH, GW = d["H"], d["W"]
else:
    GH = np.zeros((len(GY), len(GX)), np.float32); GW = np.zeros_like(GH)
    for j, y in enumerate(GY):
        for i, x in enumerate(GX): w, h = dem(*A.latlon(x, y)); GH[j, i] = h; GW[j, i] = 1 if w else 0
    np.savez(_cache, H=GH, W=GW)
LAND = 1.0 - GW
def blur(a, k, passes):
    for _ in range(passes):
        for ax in (0, 1): a = sum(np.roll(a, s, axis=ax) for s in range(-k, k + 1)) / (2 * k + 1)
    return a
LS = blur(LAND, 1, 2); HS = blur(GH * LAND, 2, 3) / np.maximum(blur(LAND, 2, 3), 1e-3)
def hbil(F, x, y):
    fx = (x - GX[0]) / 2.0; fy = (y - GY[0]) / 2.0
    i = np.clip(np.floor(fx).astype(int), 0, len(GX) - 2); j = np.clip(np.floor(fy).astype(int), 0, len(GY) - 2); tx, ty = fx - i, fy - j
    return (F[j, i] * (1 - tx) * (1 - ty) + F[j, i + 1] * tx * (1 - ty) + F[j + 1, i] * (1 - tx) * ty + F[j + 1, i + 1] * tx * ty)
def landq(x, y): return hbil(LS, x, y) > 0.5

# regions (x0, x1, y0, y1, style): A = Embarcadero north of Navy Pier (either side of the Broadway Pier root), B = cove east shore (Midway's berth), C = G Street Mole / Tuna Harbor Park, D = south shore to Seaport
ROIS = [(20, 80, 154, 222, "wall"), (20, 80, 268, 340, "wall"), (30, 80, -88, 64, "wall"), (-200, 48, -250, -20, "rip"), (40, 200, -382, -140, "mix")]
def roi_of(p):
    for k, r in enumerate(ROIS):
        if r[0] <= p[0] <= r[2 - 1] and r[2] <= p[1] <= r[3]: return k
    return -1
FISH_C = (-135.0, -183.0)
EXC = [(-165, -116, -208, -158)]      # fish market box: no promenade / lamps / palms
def excluded(x, y): return any(e[0] <= x <= e[1] and e[2] <= y <= e[3] for e in EXC)

runs = []
for P, closed in contour(LS, 0.5):
    if len(P) < 30: continue
    P, tot = resample(P, 1.0, closed)
    if tot < 40: continue
    P = smooth_pts(P, closed, 6)
    T = np.roll(P, -1, 0) - P; m = len(P) // 2; nrm = np.array([T[m][1], -T[m][0]]) / (np.hypot(*T[m]) + 1e-9)
    if hbil(LS, *(P[m] - nrm * 2.0)) < 0.5: P = P[::-1]
    ks = np.array([roi_of(p) for p in P])
    if (ks < 0).all(): continue
    if closed and not (ks >= 0).all():
        st = int(np.argmax(ks < 0)); P = np.roll(P, -st, 0); ks = np.roll(ks, -st)
    cur = []; ck = None
    for p, k in zip(P, ks):
        if k >= 0 and (ck is None or k == ck): cur.append(p); ck = k
        else:
            if len(cur) > 12: runs.append((np.array(cur), ck))
            cur = [p] if k >= 0 else []; ck = k if k >= 0 else None
    if len(cur) > 12: runs.append((np.array(cur), ck))
OFS = 1.6          # push the wall seaward of the DEM contour so the game's terrain skirt does not poke through
RUNS = []
for P, k in runs:
    P = smooth_pts(P, False, 4); T = np.gradient(P, axis=0); T /= np.hypot(T[:, 0], T[:, 1])[:, None] + 1e-9; N = np.stack([T[:, 1], -T[:, 0]], 1)
    inland = P - N * 3.5; h = hbil(HS, inland[:, 0], inland[:, 1]); kk = 12; hp = np.pad(h, kk, mode="edge"); hs = np.convolve(hp, np.ones(2 * kk + 1) / (2 * kk + 1), mode="valid")
    hc = np.clip(hs, 2.5, 3.9) + 0.05
    P2 = P + N * OFS
    s = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(P2, axis=0).T))])
    RUNS.append(dict(P=P2, P0=P, T=T, N=N, s=s, hc=hc, roi=k))
print("coast runs", len(RUNS), [(r["roi"], round(r["s"][-1])) for r in RUNS])
CP = np.vstack([r["P"] for r in RUNS]); CH = np.concatenate([r["hc"] for r in RUNS])
def gz(x, y):
    x = np.atleast_1d(np.asarray(x, float)); y = np.atleast_1d(np.asarray(y, float)); out = np.zeros(len(x))
    for a in range(0, len(x), 400):
        sl = slice(a, a + 400); d2 = (x[sl, None] - CP[None, :, 0]) ** 2 + (y[sl, None] - CP[None, :, 1]) ** 2
        idx = d2.argmin(1); dist = np.sqrt(d2[np.arange(len(idx)), idx]); w = np.exp(-np.maximum(dist - 0.9, 0) / 3.5); dm = hbil(HS, x[sl], y[sl])
        out[sl] = dm * (1 - w) + CH[idx] * w + 0.05
    return out
def G(x, y): return float(gz(x, y)[0])

# ============================== shoreline sweep =========================================================================================
for ri, r in enumerate(RUNS):
    P, N, s, hc = r["P"], r["N"], r["s"], r["hc"]; n = len(P)
    base = ROIS[r["roi"]][4]
    def sty(i):
        if math.hypot(P[i][0] - FISH_C[0], P[i][1] - FISH_C[1]) < 38: return "wall"
        if base == "mix": return "wall" if hashf(int(s[i] // 70), ri) < 0.7 else "rip"
        if base == "rip": return "wall" if hashf(int(s[i] // 60), ri) < 0.22 else "rip"
        return "wall"
    r["style"] = style = [sty(i) for i in range(n)]
    for i in range(n - 1):
        a, b = P[i], P[i + 1]; na, nb = N[i], N[i + 1]; ha, hb = hc[i], hc[i + 1]; sa, sb = s[i], s[i + 1]
        def at(p, nn, d, z): return (p[0] + nn[0] * d, p[1] + nn[1] * d, z)
        capA = [(-0.9, ha), (0.0, ha), (0.10, ha - 0.07), (0.10, ha - 0.40), (0.0, ha - 0.40)]
        capB = [(-0.9, hb), (0.0, hb), (0.10, hb - 0.07), (0.10, hb - 0.40), (0.0, hb - 0.40)]
        for j in range(4):
            ca0, ca1, cb0, cb1 = capA[j], capA[j + 1], capB[j], capB[j + 1]
            dd, dz = ca1[0] - ca0[0], ca1[1] - ca0[1]; hint = (N[i][0] * (-dz), N[i][1] * (-dz), dd)
            uv0 = (sa / 4.0, (ca0[0] + 1) / 4.0 + j * 0.3); uv1 = (sb / 4.0, uv0[1]); uv2 = (sb / 4.0, (ca1[0] + 1) / 4.0 + (j + 1) * 0.3); uv3 = (sa / 4.0, uv2[1])
            Q("cap", [at(a, na, *ca0), at(b, nb, *cb0), at(b, nb, *cb1), at(a, na, *ca1)], [uv0, uv1, uv2, uv3], hint)
        if style[i] == "wall":
            za, zb = ha - 0.40, hb - 0.40
            Q("wall", [at(a, na, 0.0, za), at(b, nb, 0.0, zb), at(b, nb, 0.03, -1.4), at(a, na, 0.03, -1.4)], [(sa / 6.0, (za + 1.4) / 4.8), (sb / 6.0, (zb + 1.4) / 4.8), (sb / 6.0, 0.0), (sa / 6.0, 0.0)], (N[i][0], N[i][1], 0))
        else:
            wa = ha * 1.5 + 1.6; wb = hb * 1.5 + 1.6
            Q("rockbase", [at(a, na, 0.0, ha - 0.90), at(b, nb, 0.0, hb - 0.90), at(b, nb, wb, -1.0), at(a, na, wa, -1.0)], [(sa / 3.0, 0), (sb / 3.0, 0), (sb / 3.0, (wb + hb) / 3.0), (sa / 3.0, (wa + ha) / 3.0)], (N[i][0] * 0.6, N[i][1] * 0.6, 1.0))

BW_MAT, BW_CHUNKS = load_bw_chunks()
STEP = 4.0 * BW_SC
for ri, r in enumerate(RUNS):
    P, N, T, s, hc, style = r["P"], r["N"], r["T"], r["s"], r["hc"], r["style"]; pos = 1.0
    while pos < s[-1] - 1.0:
        i = min(int(np.searchsorted(s, pos)), len(P) - 1)
        if style[i] == "rip":
            ch = BW_CHUNKS[int(hashf(int(pos * 10), ri + 11) * len(BW_CHUNKS)) % len(BW_CHUNKS)]; sc = BW_SC * (0.92 + 0.16 * hashf(int(pos * 7), ri))
            t_, n_ = T[i], N[i]; base_ = P[i]; z0 = hc[i] - 0.2
            for ps, uv in ch:
                pts = [(base_[0] + t_[0] * x * sc + n_[0] * (-0.2 + sc * (10.5 - y)), base_[1] + t_[1] * x * sc + n_[1] * (-0.2 + sc * (10.5 - y)), z0 + sc * (z - 3.4)) for (x, y, z) in ps]
                MK("bwrock").face(pts, uv, None)
        pos += STEP * 1.25

# rails / promenade / lamps / benches / palm sites along the shore
lamps, benches, palm_items = [], [], []
for ri, r in enumerate(RUNS):
    P, N, T, s, hc, style = r["P"], r["N"], r["T"], r["s"], r["hc"], r["style"]; n = len(P); wallrun = r["roi"] in (0, 1, 2)
    for i in range(0, n - 2, 2):
        if style[i] != "wall" or style[min(i + 2, n - 1)] != "wall" or excluded(*P[i]) or not wallrun: continue
        a = P[i] - N[i] * 0.15; b = P[i + 2] - N[i + 2] * 0.15; za, zb = hc[i], hc[i + 2]
        for hh, w_ in ((1.05, 0.03), (0.55, 0.015)): rodq("metal", (a[0], a[1], za + hh), (b[0], b[1], zb + hh), w_, w_)
        rodq("metal", (a[0], a[1], za), (a[0], a[1], za + 1.05), 0.025, 0.025)
    off = 5.4; pw = 1.5
    for i in range(n - 1):
        pa = P[i] - N[i] * off; pb = P[i + 1] - N[i + 1] * off
        if not (landq(*pa) and landq(*pb)) or excluded(*pa) or not wallrun: continue
        za, zb = G(*pa) + 0.03, G(*pb) + 0.03; a0, a1 = pa - N[i] * pw, pa + N[i] * pw; b0, b1 = pb - N[i + 1] * pw, pb + N[i + 1] * pw
        Q("paver", [(a0[0], a0[1], za), (b0[0], b0[1], zb), (b1[0], b1[1], zb), (a1[0], a1[1], za)], [(s[i] / 4, 0), (s[i + 1] / 4, 0), (s[i + 1] / 4, 0.75), (s[i] / 4, 0.75)], (0, 0, 1))
    for i in range(10, n - 10, 26):
        p = P[i] - N[i] * (off + pw + 0.6)
        if landq(*p) and not excluded(*p) and (wallrun or r["roi"] == 4): lamps.append((p[0], p[1], G(*p), math.atan2(N[i][1], N[i][0])))
    for i in range(24, n - 10, 48):
        p = P[i] - N[i] * (off - pw - 0.35)
        if landq(*p) and style[i] == "wall" and wallrun and not excluded(*p): benches.append((p[0], p[1], G(*p), math.atan2(N[i][1], N[i][0])))
    for i in range(6, n - 6, 17):
        p = P[i] - N[i] * (off + pw + 4.0 + 3 * rnd.random())
        if landq(*p) and not excluded(*p) and (wallrun or r["roi"] in (3, 4)): palm_items.append((p[0], p[1], G(*p) - 0.05))
for l in lamps: lamp(*l)
for b_ in benches: bench(*b_)
print("lamps", len(lamps), "benches", len(benches), "palm sites", len(palm_items))

# ============================== Broadway Pier + Port Pavilion ==========================================================================
ZD = 3.7; XW, XE, Y0, Y1 = -275.0, 52.0, 222.0, 268.0
def pier():
    Q("deck", [(XW, Y0, ZD), (XE, Y0, ZD), (XE, Y1, ZD), (XW, Y1, ZD)], [(XW / 4, Y0 / 4), (XE / 4, Y0 / 4), (XE / 4, Y1 / 4), (XW / 4, Y1 / 4)], (0, 0, 1))
    for (a, b, o) in (((XW, Y0), (XE, Y0), (0, -1)), ((XE, Y1), (XW, Y1), (0, 1)), ((XW, Y1), (XW, Y0), (-1, 0))):
        vwall("wall", a, b, 0.2, ZD, o, 6.0, -1.2)
        c = ((a[0] + b[0]) / 2 - o[0] * 0.18, (a[1] + b[1]) / 2 - o[1] * 0.18); L = math.hypot(b[0] - a[0], b[1] - a[1]); yaw = math.atan2(b[1] - a[1], b[0] - a[0])
        box("cap", c[0], c[1], yaw, L / 2, 0.18, ZD, ZD + 0.22, 4.0)
        sc_ = ((a[0] + b[0]) / 2 - o[0] * 1.4, (a[1] + b[1]) / 2 - o[1] * 1.4)
        box("white", sc_[0], sc_[1], yaw, L / 2, 0.12, ZD, ZD + 0.015, 2.0)
        a2 = (a[0] - o[0] * 3.0, a[1] - o[1] * 3.0); b2 = (b[0] - o[0] * 3.0, b[1] - o[1] * 3.0)
        Q("dark", [(a2[0], a2[1], -1.0), (b2[0], b2[1], -1.0), (b2[0], b2[1], 1.6), (a2[0], a2[1], 1.6)], [(0, 0), (1, 0), (1, 1), (0, 1)], (o[0], o[1], 0))
        n_ = int(L / 3.6); tx, ty = (b[0] - a[0]) / L, (b[1] - a[1]) / L
        for k in range(n_ + 1):
            px = a[0] + tx * L * k / n_ + o[0] * 0.35; py = a[1] + ty * L * k / n_ + o[1] * 0.35
            prism_n("pile", px, py, 0.25, 0.25, -3.6, 2.4, 8, 1.0, cap=False)
            if k % 2 == 0: prism_n("pile", px + o[0] * 0.5, py + o[1] * 0.5, 0.3, 0.3, -3.6, ZD - 0.5, 8, 1.0)
        wc = ((a[0] + b[0]) / 2 + o[0] * 0.7, (a[1] + b[1]) / 2 + o[1] * 0.7); box("timber", wc[0], wc[1], yaw, L / 2, 0.12, 0.55, 1.05, 2.0)
        wc = ((a[0] + b[0]) / 2 + o[0] * 0.55, (a[1] + b[1]) / 2 + o[1] * 0.55); box("timber", wc[0], wc[1], yaw, L / 2, 0.1, 1.95, 2.3, 2.0)
        for k in range(1, int(L / 24)):
            px = a[0] + tx * 24 * k + o[0] * 1.5; py = a[1] + ty * 24 * k + o[1] * 1.5
            prism_n("fender", px, py, 0.55, 0.55, 0.3, 2.3, 12, 1.0)
    for x in np.arange(XW + 8, XE - 6, 14.0):
        for y in (Y0 + 1.0, Y1 - 1.0): prism_n("metal", x, y, 0.3, 0.26, ZD + 0.22, ZD + 0.8, 10, 1.0)
    for x in np.arange(XW + 20, XE - 10, 30.0):
        street_lamp(x, Y0 + 2.2, ZD + 0.22, math.pi / 2); street_lamp(x + 15, Y1 - 2.2, ZD + 0.22, -math.pi / 2)
    for y in np.arange(Y0 + 6, Y1 - 5, 14.0): prism_n("metal", XW + 3.0, y, 0.3, 0.26, ZD + 0.22, ZD + 0.8, 10, 1.0)

    # ---- terminal head building (west end of the shed): glazed teal + white frame, projecting white canopy, fin tower
    hx0, hx1, hy0, hy1 = -215.0, -186.0, 231.0, 259.0; z1, z2 = ZD, ZD + 4.4; z3 = ZD + 10.2
    for (a, b, o) in (((hx0, hy0), (hx1, hy0), (0, -1)), ((hx0, hy1), (hx0, hy0), (-1, 0)), ((hx1, hy1), (hx0, hy1), (0, 1))):
        L = math.hypot(b[0] - a[0], b[1] - a[1]); nb = max(2, int(L / 2.4)); yaw = math.atan2(b[1] - a[1], b[0] - a[0])
        facade(a, b, z1, z2, o, nb, 1, "glass", "white", 0.35, 0.16)
        box("white", (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, yaw, L / 2, 0.25, z2, z2 + 0.45, 2.0)
        facade(a, b, z2 + 0.45, z3, o, nb, 2, "teal", "white", 0.25, 0.1, bays_key=lambda i, j: "teal" if (i % 3 != 1) else "glass")
    Q("dark", [(hx1, hy0, z1), (hx1, hy1, z1), (hx1, hy1, z3), (hx1, hy0, z3)], [(0, 0), (1, 0), (1, 1), (0, 1)], (-1, 0, 0))
    plate("white", [(hx0 - 2.8, hy0 - 2.6, z3 + 0.2), (hx1 + 0.5, hy0 - 2.6, z3 + 0.2), (hx1 + 0.5, hy1 + 2.6, z3 + 0.2), (hx0 - 2.8, hy1 + 2.6, z3 + 0.2)], 0.45)
    for yy in (hy0 - 2.6, hy1 + 2.6): box("white", (hx0 - 2.8 + hx1 + 0.5) / 2, yy, 0, (hx1 - hx0 + 3.3) / 2, 0.12, z3 + 0.2, z3 + 0.95, 2.0)
    box("white", hx0 - 2.8, (hy0 + hy1) / 2, 0, 0.12, (hy1 - hy0 + 5.2) / 2, z3 + 0.2, z3 + 0.95, 2.0)
    for yy in np.arange(hy0 + 2, hy1 - 1, 7.0): box("white", hx0 - 2.2, yy, 0, 0.3, 0.3, z1, z2 + 0.4, 2.0)
    Q("sign", [(hx0 - 0.02, 238.0, z2 + 0.6), (hx0 - 0.02, 252.0, z2 + 0.6), (hx0 - 0.02, 252.0, z2 + 2.2), (hx0 - 0.02, 238.0, z2 + 2.2)], [(0, 0), (1, 0), (1, 1), (0, 1)], (-1, 0, 0))
    fx0, fx1, fy0, fy1 = -190.0, -185.2, 241.5, 250.5
    box("white", (fx0 + fx1) / 2, (fy0 + fy1) / 2, 0, (fx1 - fx0) / 2, (fy1 - fy0) / 2, ZD, ZD + 17.0, 3.0, top=False)
    plate("white", [(fx0, fy0, ZD + 17.0), (fx1, fy0, ZD + 17.0), (fx1, fy1, ZD + 19.5), (fx0, fy1, ZD + 19.5)], 0.35)

    # ---- the long shed: ribbed clad walls, window band, white columns, sawtooth roof with sloped canopies, passenger gangways
    xs = np.linspace(-186.0, -75.0, 12); sy0, sy1 = 232.0, 258.0; zt = ZD + 6.2
    for (a, b, o) in (((-186.0, sy0), (-75.0, sy0), (0, -1)), ((-75.0, sy1), (-186.0, sy1), (0, 1))):
        L = abs(b[0] - a[0])
        vwall("clad", a, b, ZD, ZD + 2.0, o, 4.0, ZD); vwall("clad", a, b, ZD + 4.6, zt, o, 4.0, ZD + 4.6)
        facade(a, b, ZD + 2.0, ZD + 4.6, o, 33, 1, "glass", "white", 0.3, 0.1)
        for xc in xs: box("white", xc, a[1] + o[1] * 0.12, 0, 0.28, 0.28, ZD, zt + 0.2, 2.0)
        for k in range(11):
            xc = xs[k] + (xs[k + 1] - xs[k]) / 2
            box("dark", xc, a[1] + o[1] * 0.04, 0, 1.6, 0.04, ZD, ZD + 2.0, 2.0, top=False); box("white", xc, a[1] + o[1] * 0.1, 0, 1.8, 0.1, ZD + 2.0, ZD + 2.15, 2.0)
        box("white", (a[0] + b[0]) / 2, a[1] + o[1] * 0.15, 0, L / 2, 0.15, zt - 0.1, zt + 0.25, 2.0)
    vwall("clad", (-75.0, sy0), (-75.0, sy1), ZD, zt, (1, 0), 4.0, ZD)
    for i in range(11):
        x0, x1 = xs[i], xs[i + 1]; hi, lo = ZD + 10.8, ZD + 6.6
        plate("roofw", [(x0, sy0 - 2.6, hi), (x1, sy0 - 2.6, lo), (x1, sy1 + 2.6, lo), (x0, sy1 + 2.6, hi)], 0.4, 4.0, True)
        Q("glass", [(x0 - 0.01, sy0, zt), (x0 - 0.01, sy1, zt), (x0 - 0.01, sy1, hi - 0.4), (x0 - 0.01, sy0, hi - 0.4)], [(0, 0), (6, 0), (6, 1), (0, 1)], (-1, 0, 0))
        for yy in np.linspace(sy0, sy1, 7): box("white", x0 - 0.05, yy, 0, 0.06, 0.07, zt, hi - 0.4, 2.0)
    for gx in (-152.0, -108.0):
        for dx in (-2.6, 2.6):
            for dy in (225.0, 230.0): box("white", gx + dx, dy, 0, 0.28, 0.28, ZD, ZD + 14.0, 2.0)
        for z in (ZD + 4.0, ZD + 9.0, ZD + 14.0):
            for dy in (225.0, 230.0): box("white", gx, dy, 0, 2.6, 0.13, z - 0.13, z + 0.13, 2.0)
            for dx in (-2.6, 2.6): box("white", gx + dx, 227.5, 0, 0.13, 2.5, z - 0.13, z + 0.13, 2.0)
        for z0_, z1_ in ((ZD, ZD + 4.0), (ZD + 4.0, ZD + 9.0), (ZD + 9.0, ZD + 14.0)):
            for dy in (225.0, 230.0): rodq("white", (gx - 2.6, dy, z0_), (gx + 2.6, dy, z1_), 0.07, 0.07); rodq("white", (gx + 2.6, dy, z0_), (gx - 2.6, dy, z1_), 0.07, 0.07)
        box("white", gx, 227.5, 0, 3.2, 3.0, ZD + 14.0, ZD + 14.3, 2.0)
        bz0, bz1 = ZD + 10.6, ZD + 13.4; box("white", gx, 214.0, 0, 1.7, 13.6, bz0, bz1, 2.0)
        for sx in (-1.72, 1.72): box("teal", gx + sx, 214.0, 0, 0.02, 12.0, bz0 + 0.8, bz1 - 0.5, 2.0, top=False)
        box("white", gx, 200.0, 0, 2.2, 1.6, bz0 - 0.4, bz1 + 0.4, 2.0)
        for yy in (219.0, 208.0): rodq("white", (gx, 227.5, ZD + 13.9), (gx, yy, bz0), 0.1, 0.1)
pier()

# ============================== The Fish Market (west edge of the G Street Mole) =========================================================
def fish_market():
    cx, cy = FISH_C; bx0, bx1, by0, by1 = cx - 8.0, cx + 8.0, cy - 12.0, cy + 12.0
    zf = G(bx0 - 3, cy) + 0.15; z1 = zf + 4.2; z2 = zf + 8.4
    dx0 = bx0 - 11.0
    Q("deck", [(dx0, by0 - 1, zf), (bx0 + 2, by0 - 1, zf), (bx0 + 2, by1 + 1, zf), (dx0, by1 + 1, zf)], [(dx0 / 4, by0 / 4), ((bx0 + 2) / 4, by0 / 4), ((bx0 + 2) / 4, by1 / 4), (dx0 / 4, by1 / 4)], (0, 0, 1))
    for (a, b, o) in (((dx0, by0 - 1), (bx0 + 2, by0 - 1), (0, -1)), ((dx0, by1 + 1), (dx0, by0 - 1), (-1, 0)), ((bx0 + 2, by1 + 1), (dx0, by1 + 1), (0, 1))):
        vwall("wall", a, b, 0.4, zf, o, 6.0, -1.0)
        L = math.hypot(b[0] - a[0], b[1] - a[1]); tx, ty = (b[0] - a[0]) / L, (b[1] - a[1]) / L; yaw = math.atan2(ty, tx)
        for k in range(int(L / 3.0) + 1):
            px, py = a[0] + tx * 3.0 * k + o[0] * 0.3, a[1] + ty * 3.0 * k + o[1] * 0.3; prism_n("pile", px, py, 0.24, 0.24, -3.5, zf - 0.3, 8, 1.0, cap=False)
        box("timber", (a[0] + b[0]) / 2 + o[0] * 0.5, (a[1] + b[1]) / 2 + o[1] * 0.5, yaw, L / 2, 0.1, 0.6, 1.0, 2.0)
        for k in range(0, int(L / 1.6) + 1):
            px, py = a[0] + tx * 1.6 * k - o[0] * 0.2, a[1] + ty * 1.6 * k - o[1] * 0.2
            rodq("white", (px, py, zf), (px, py, zf + 1.05), 0.03, 0.03)
        rodq("white", (a[0] - o[0] * 0.2, a[1] - o[1] * 0.2, zf + 1.05), (b[0] - o[0] * 0.2, b[1] - o[1] * 0.2, zf + 1.05), 0.04, 0.04)
        rodq("white", (a[0] - o[0] * 0.2, a[1] - o[1] * 0.2, zf + 0.55), (b[0] - o[0] * 0.2, b[1] - o[1] * 0.2, zf + 0.55), 0.02, 0.02)
    for (a, b, o) in (((bx0, by0), (bx1, by0), (0, -1)), ((bx1, by1), (bx0, by1), (0, 1)), ((bx1, by0), (bx1, by1), (1, 0))):
        for zz0, zz1 in ((zf, zf + 0.9), (z1 - 0.5, z1 + 0.6), (z2 - 0.9, z2)): vwall("fstucco", a, b, zz0, zz1, o, 4.0, zf)
        nbf = max(2, int(math.hypot(b[0] - a[0], b[1] - a[1]) / 2.6))
        facade(a, b, zf + 0.9, z1 - 0.5, o, nbf, 1, "fglass", "white", 0.12, 0.1)
        facade(a, b, z1 + 0.6, z2 - 0.9, o, nbf, 1, "fglass", "white", 0.12, 0.1)
    a, b, o = (bx0, by1), (bx0, by0), (-1, 0)
    for zz0, zz1 in ((zf, zf + 0.4), (z1 - 0.3, z1 + 0.7), (z2 - 1.0, z2)): vwall("fstucco", a, b, zz0, zz1, o, 4.0, zf)
    facade(a, b, zf + 0.4, z1 - 0.3, o, 9, 1, "fglass", "white", 0.14, 0.12)
    facade(a, b, z1 + 0.7, z2 - 1.0, o, 9, 1, "fglass", "white", 0.14, 0.12)
    for yy in np.linspace(by0, by1, 5): box("fstucco", bx0 - 0.15, yy, 0, 0.25, 0.4, zf, z2, 2.0)
    plate("white", [(bx0 - 3.2, by0 - 0.5, z1 + 0.35), (bx0 + 0.1, by0 - 0.5, z1 + 0.35), (bx0 + 0.1, by1 + 0.5, z1 + 0.35), (bx0 - 3.2, by1 + 0.5, z1 + 0.35)], 0.3)
    for k in range(0, int((by1 - by0 + 1) / 1.6) + 1):
        yy = by0 - 0.5 + k * 1.6
        if yy <= by1 + 0.5: rodq("white", (bx0 - 3.1, yy, z1 + 0.35), (bx0 - 3.1, yy, z1 + 1.4), 0.03, 0.03)
    rodq("white", (bx0 - 3.1, by0 - 0.5, z1 + 1.4), (bx0 - 3.1, by1 + 0.5, z1 + 1.4), 0.045, 0.045)
    for dy in (by0 - 0.5, by1 + 0.5): rodq("white", (bx0 - 3.1, dy, z1 + 1.4), (bx0 + 0.1, dy, z1 + 1.4), 0.04, 0.04)
    for yy in np.linspace(by0 + 2.0, by1 - 2.0, 4):
        QA("awning", [(bx0 - 0.1, yy - 1.6, zf + 3.7), (bx0 - 0.1, yy + 1.6, zf + 3.7), (bx0 - 1.0, yy + 1.6, zf + 3.2), (bx0 - 1.0, yy - 1.6, zf + 3.2)], (-1, 0, 1), 2.0)
    hip_roof("roofg", cx, cy, math.pi / 2, 12.9, 8.9, z2 + 0.05, z2 + 3.4, 0.9, 3.0)
    Q("white", [(bx0 - 0.5, cy - 8.0, z2 + 0.4), (bx0 - 0.5, cy + 8.0, z2 + 0.4), (bx0 - 0.5, cy + 8.0, z2 + 2.4), (bx0 - 0.5, cy - 8.0, z2 + 2.4)], [(0, 0), (1, 0), (1, 1), (0, 1)], (-1, 0, 0))
    for yy in (cy - 7.5, cy + 7.5): rodq("metal", (bx0 - 0.4, yy, z2), (bx0 - 0.4, yy, z2 + 2.5), 0.06, 0.06)
    box("white", cx + 4.0, cy, math.pi / 2, 5.5, 3.5, z2 + 0.05, z2 + 4.4, 3.0)
    return zf

def hl_building():
    """HL 497461861: the dark glazed two-storey box next to the Fish Market (old hero: darkglass + stone, 20 m). Rebuilt as a light two-storey harbour building."""
    cx, cy = -92.0, -189.0; yaw = math.radians(90 - 55); hx, hy = 6.1, 4.7; zg = G(cx, cy) + 0.15; ztop = zg + 9.0
    c, s_ = math.cos(yaw), math.sin(yaw); f = lambda u, v: (cx + c * u - s_ * v, cy + s_ * u + c * v)
    box("fstucco", cx, cy, yaw, hx - 0.25, hy - 0.25, zg, ztop, 3.0)
    for (a, b, o) in (((-hx, -hy), (hx, -hy), (0, -1)), ((hx, -hy), (hx, hy), (1, 0)), ((hx, hy), (-hx, hy), (0, 1)), ((-hx, hy), (-hx, -hy), (-1, 0))):
        A_, B_ = f(*a), f(*b); on = (c * o[0] - s_ * o[1], s_ * o[0] + c * o[1]); L = math.hypot(b[0] - a[0], b[1] - a[1]); nb = max(2, int(L / 2.4))
        facade(A_, B_, zg + 0.8, zg + 4.0, on, nb, 1, "fglass", "white", 0.12, 0.1); facade(A_, B_, zg + 4.9, zg + 8.2, on, nb, 1, "fglass", "white", 0.12, 0.1)
    box("white", cx, cy, yaw, hx + 0.1, hy + 0.1, zg + 4.0, zg + 4.9, 3.0); box("white", cx, cy, yaw, hx + 0.3, hy + 0.3, ztop - 0.8, ztop + 0.3, 3.0)
    box("roofg", cx, cy, yaw, hx - 0.3, hy - 0.3, ztop + 0.3, ztop + 0.45, 3.0)
hl_building()
ZF = fish_market()

# ============================== palms (shared linked duplicates) =========================================================================
palms.make_templates()
placed = []
sites = list(palm_items)
for x in np.arange(-70, 44, 19.0):
    for y in (Y0 + 4.5, Y1 - 4.5): sites.append((float(x), float(y), ZD))
dups = []
for i, (x, y, z) in enumerate(sites):
    if any(math.hypot(x - q[0], y - q[1]) < 14.0 for q in placed): continue
    placed.append((x, y)); kind = "date" if hashf(i, 5) < 0.2 else ("fan" if hashf(i, 6) < 0.65 else "fan2")
    dups.append(palms.place(kind, x, y, z, scale=0.8 + 0.4 * hashf(i, 7), yaw=hashf(i, 8) * 360, name="bp_palm", tilt=(rnd.uniform(-2, 2), rnd.uniform(-2, 2))))
print("palms", len(dups))

# ============================== build objects + export ===================================================================================
objs = []; BEVEL = {"cap", "metal", "timber", "white", "roofw", "lamp", "clad", "stucco", "roofg"}
for key, m in bp_kit._meshes.items():
    bm = m.bm
    for f in bm.faces: f.smooth = True
    if key != "bwrock": bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.002)
    for e in bm.edges: e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(32))
    if key == "bwrock":
        for e in bm.edges: e.smooth = False
    me = bpy.data.meshes.new("bp_" + key); bm.to_mesh(me); bm.free(); me.materials.append(MATS[key]())
    ob = bpy.data.objects.new("bp_" + key, me); bpy.context.scene.collection.objects.link(ob); objs.append(ob)
    if key in BEVEL:
        bv = ob.modifiers.new("bevel", "BEVEL"); bv.width = 0.03; bv.segments = 2; bv.limit_method = "ANGLE"; bv.angle_limit = math.radians(35)
    print("MESH", key, len(me.polygons), "faces")
objs += dups
blend = os.path.join(HERE, "broadway_pier_master.blend")
export(ID, A, REPLACES, objs, blend)

# ============================== previews =================================================================================================
def terrain_proxy():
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
if "nopreview" not in sys.argv:
    terrain_proxy()
    V = {"pierS": ((-120, 190), (-140, 235), 8.0), "pierW": ((-400, 250), (-190, 245), 8.0), "pierNW": ((-330, 330), (-170, 245), 8.0), "shoreN": ((-40, 330), (45, 300), 6.0),
         "shoreE": ((-60, 215), (45, 190), 6.0), "cove": ((-60, 0), (48, 0), 6.0), "tunaN": ((-60, -20), (-60, -90), 6.0), "fishW": ((-300, -170), (-140, -182), 8.0),
         "tunaS": ((-60, -320), (-60, -190), 6.0), "wide": ((-330, 60), (-140, 235), 12.0), "shoreS": ((-80, -260), (120, -330), 6.0)}
    only = [a for a in sys.argv if a.startswith("view=")]
    for name, (cam, look, lh) in V.items():
        if only and "view=" + name not in only: continue
        preview(A, A.latlon(*cam), A.latlon(*look), os.path.join(SCR, "prev_%s.png" % name), cam_h=3.0, look_h=lh)
