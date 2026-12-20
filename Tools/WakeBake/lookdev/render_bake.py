# render_bake.py - offline look-dev render of a baked wake cache (Assets/StreamingAssets/wake/*.bytes).
# Replays the cache like WakeBakePlayback.cs + the CSBake kernel (numpy), instances low-poly spheres per grain with
# Geometry Nodes, and renders one camera view per clip with EEVEE. See README.md for the commands.
import bpy, bmesh, sys, os, math, struct, subprocess, shutil, time
import numpy as np

def argv():
    return sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
def arg(name, default, cast=float):
    a = argv()
    return cast(a[a.index(name) + 1]) if name in a else default
def flag(name): return name in argv()

CACHE   = arg("--cache", "C:/Users/Grant/Desktop/FoilLabUnity/FoilLab-hdrp/Assets/StreamingAssets/wake/hobie16_u45.bytes", str)
VIEW    = arg("--view", "bow", str)
SECONDS = arg("--seconds", 4.0)
TURN    = arg("--turn", 0.0)               # deg/s, constant-rate turn (positive = to port)
SUN_EL  = arg("--sun-elev", 25.0)
NAME    = arg("--name", "", str)
ROOT    = arg("--out", "D:/FoilLabWakeBake/lookdev", str)
RES_PCT = arg("--res-pct", 100, int)       # <100 for quick tests
SAMPLES = arg("--samples", 32, int)
SUB     = arg("--ico-sub", 2, int)         # ico sphere subdivisions of one grain
MAXPTS  = arg("--max-grains", 400000, int)
ONLY    = arg("--only-frame", -1, int)     # render just frames ONLY..ONLY+COUNT-1 (1-based; tests)
COUNT   = arg("--count", 1, int)
GSCALE  = arg("--grain-scale", 1.0)
EXPO    = arg("--exposure", -0.6)
FPS     = 30
HULL_L, HALF_BEAM, DECK, DRAFT, ROCKER = 5.04, 0.15, 0.33, 0.24, 0.18
RADIUS  = (0.006, 0.011)
FADE, WIDEN, MEANDER, ENDSHARE = 3.5, 0.30, 0.035, 0.22
SURF_LIFT = 0.002
BOULD   = arg("--boulders", "", str)       # A | B | C : layered sunk-sphere foam experiment
KNEAR   = arg("--k-near", 1.0)             # boulder mode: share of small cards kept at the transom ...
KFAR    = arg("--k-far", 1.0)
BSCALE  = arg("--boulder-scale", 1.0)
BTHR    = arg("--boulder-thr", 0.12)              # ... and 1.2 s (5 m) astern
COVER   = flag("--coverage")               # overhead alpha render + coverage numbers (use with --only-frame)
VARS = {   # Rsite range, sites per cell (K) / cell stride, medium sphere radius range
    "A": dict(rs=(0.04, 0.07), K=2, stride=1, med=(0.01, 0.02), kfar=0.25, bs=2.2),
    "B": dict(rs=(0.07, 0.14), K=1, stride=1, med=(0.02, 0.04), kfar=0.20, bs=1.4),
    "C": dict(rs=(0.12, 0.25), K=1, stride=2, med=(0.03, 0.06), kfar=0.12, bs=0.8),
}

# ------------------------------------------------------------------ cache
class Cache:
    def __init__(self, path):
        with open(path, "rb") as f:
            h = f.read(48)
        assert h[:4] == b"FLWK", "not a wake cache"
        (self.version, self.speed, self.cell, self.dt, self.tau_min, self.yhalf, self.zmin, self.zrange,
         self.nx, self.nage, self.count) = struct.unpack("<I7f3I", h[4:48])
        tl = self.nx * self.nage + 1
        self.table = np.fromfile(path, dtype="<u4", count=tl, offset=48).astype(np.int64)
        self.pts = np.fromfile(path, dtype="<u2", count=self.count * 4, offset=48 + tl * 4).reshape(-1, 4)
        self.max_age = self.tau_min + self.nage * self.dt

# ------------------------------------------------------------------ playback port
def hash32(x):
    x = x.astype(np.uint32)
    x ^= x >> np.uint32(16); x *= np.uint32(0x7feb352d); x ^= x >> np.uint32(15); x *= np.uint32(0x846ca68b); x ^= x >> np.uint32(16)
    return x

def _corner(ix, iy):
    h = hash32((ix.astype(np.int64) * 374761393 + iy.astype(np.int64) * 668265263 & 0xffffffff).astype(np.uint32))
    return h.astype(np.float64) * (2.0 / 4294967295.0) - 1.0

def noise(px, py):
    """Smooth 2D value noise in [-1,1], quintic fade, lattice scale 1 (same character as FL_FoamNoiseD)."""
    ix, iy = np.floor(px), np.floor(py)
    fx, fy = px - ix, py - iy
    ux = fx * fx * fx * (fx * (fx * 6 - 15) + 10); uy = fy * fy * fy * (fy * (fy * 6 - 15) + 10)
    a, b = _corner(ix, iy), _corner(ix + 1, iy)
    c, d = _corner(ix, iy + 1), _corner(ix + 1, iy + 1)
    return a + (b - a) * ux + (c - a) * uy + (a - b - c + d) * ux * uy

def smooth(a, b, x):
    x = np.clip((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x)
def lerp(a, b, t): return a + (b - a) * t

class Track:
    """Stern path at constant speed U, optional constant-rate turn; arc-length parametrised."""
    def __init__(self, U, turn_deg):
        self.U, self.w = U, math.radians(turn_deg)
    def pos(self, s):
        s = np.asarray(s, dtype=np.float64)
        if abs(self.w) < 1e-9: return s.copy(), np.zeros_like(s)
        psi = self.w * s / self.U
        r = self.U / self.w
        return r * np.sin(psi), r * (1 - np.cos(psi))
    def heading(self, s): return self.w * np.asarray(s, dtype=np.float64) / self.U

def build_cells(C, trk, T, strength):
    """Cells for time T: returns arrays origin(x,y), fwd(x,y), g, age, scale, mirror, newest first (ahead cells first)."""
    U, cell = C.speed, C.cell
    s_now = U * T
    n_laid = int(math.floor(s_now / cell))
    sx, sy = trk.pos(s_now)
    psi_now = float(trk.heading(s_now))
    fwd = np.array([math.cos(psi_now), math.sin(psi_now)])
    lx, ly = trk.pos(n_laid * cell)
    last = np.array([float(lx), float(ly)])
    acc = float(np.dot(np.array([float(sx), float(sy)]) - last, fwd))
    org, fw, G, AGE, SC = [], [], [], [], []
    wet = HULL_L
    for i in range(96):
        ahead = (i + 0.5) * cell - acc
        if ahead >= wet: break
        age = -ahead * HULL_L / (max(wet, cell) * U)
        if age < C.tau_min: break
        stem = float(smooth(0, 0.30, wet - ahead)); entry = float(smooth(0.45, 0.92, ahead / max(cell, wet)))
        org.append(last + fwd * (i * cell)); fw.append(fwd); G.append(n_laid + i); AGE.append(age); SC.append(strength * stem * lerp(1.0, 1.0, entry))
    g_lo = max(0, int(math.floor((s_now - (C.max_age + FADE) * U) / cell)) - 1)
    for g in range(n_laid - 1, g_lo - 1, -1):
        age = T - (g + 0.5) * cell / U
        if age > C.max_age + FADE or age < -1: continue
        x0, y0 = trk.pos(g * cell); x1, y1 = trk.pos((g + 1) * cell)
        d = np.array([float(x1 - x0), float(y1 - y0)]); d /= max(np.linalg.norm(d), 1e-9)
        org.append(np.array([float(x0), float(y0)])); fw.append(d); G.append(g); AGE.append(age)
        SC.append(strength * (1 - float(smooth(C.max_age, C.max_age + FADE, age))))
    return (np.array(org), np.array(fw), np.array(G, dtype=np.int64), np.array(AGE), np.array(SC))

LAST = {}
def grains(C, trk, T, strength):
    """-> dict kind -> (xyz float32 [n,3], radius float32 [n], depth float32 [n]) for kind in foam/bubble/spray"""
    org, fw, G, AGE, SC = build_cells(C, trk, T, strength)
    ok = SC >= 0.05
    k = np.clip(np.floor((AGE - C.tau_min) / C.dt).astype(np.int64), 0, C.nage - 1)
    j = G % C.nx
    idx = k * C.nx + j
    start, end = C.table[idx], C.table[idx + 1]
    cnt = (end - start) * ok
    # budget: newest cells first, drop the oldest once over
    cum = np.cumsum(cnt)
    ok &= cum <= MAXPTS
    cnt = (end - start) * ok
    sel = np.nonzero(cnt > 0)[0]
    if not len(sel):
        LAST.update(foam_xy=np.zeros((0, 2))); return {}
    parts = [C.pts[start[i]:end[i]] for i in sel]
    P = np.concatenate(parts)
    cid = np.repeat(sel, cnt[sel])
    c_org, c_fwd, c_age, c_sc = org[cid], fw[cid], AGE[cid], SC[cid]
    c_g = G[cid]
    c_seed = (c_g * 7919).astype(np.int64) & 0xffffffff
    mirror = np.where((c_g // C.nx) & 1 == 0, 1.0, -1.0)
    a_lo = P[:, 0].astype(np.uint32); a_hi = P[:, 1].astype(np.uint32)
    x = a_lo / 65535.0 * C.cell
    y = (a_hi * (2.0 / 65535.0) - 1.0) * C.yhalf * mirror
    z = C.zmin + P[:, 2] / 65535.0 * C.zrange
    tag = P[:, 3].astype(np.uint32)
    if C.version >= 2:
        kind = (tag >> 14) & 3; clump = ((tag & 0x3fff) + 0.5) / 16384.0
    else:
        kind = ((tag >> 15) & 1) * 2; clump = ((tag & 0x7fff) + 0.5) / 32768.0
    hs = hash32(((a_lo >> 10) ^ ((a_hi >> 6) << 7) ^ (c_seed * 0x9e3779b9 & 0xffffffff).astype(np.uint32)))
    seed = ((hs >> 8) + 0.5) / 16777216.0
    ageS = np.maximum(c_age, 0.0)
    ageN = np.clip(ageS / max(C.max_age, 0.1), 0, 1)
    keep_ = lerp(1.0, ENDSHARE, smooth(0.08, 1.0, ageN))
    alive = (clump * 61.803 % 1.0) <= keep_
    yN = np.clip(np.abs(y) / max(C.yhalf, 1e-3), 0, 1)
    y = y * (1 + WIDEN * ageS + 0.55 * np.sqrt(ageS))
    fx, fy = c_fwd[:, 0], c_fwd[:, 1]
    lx_, ly_ = -fy, fx                               # left of travel (bake +y)
    px = c_org[:, 0] + fx * x + lx_ * y
    py = c_org[:, 1] + fy * x + ly_ * y
    n1 = noise(px * 0.9 + 3.7, py * 0.9 + 3.7)
    px = px + lx_ * (n1 * MEANDER * ageS) ; py = py + ly_ * (n1 * MEANDER * ageS)
    n2 = noise(px * 1.3 + 41.0, py * 1.3 + 41.0)
    px = px + fx * (n2 * 0.5 * MEANDER * ageS); py = py + fy * (n2 * 0.5 * MEANDER * ageS)
    holes = 0.65 * noise(px * 1.6 + 11.0, py * 1.6 + 11.0) + 0.35 * noise(px * 4.3 - 7.0, py * 4.3 - 7.0)
    hole_cut = lerp(-0.55, 0.15, smooth(0.0, 0.7, ageN))
    grain = (seed * 13.17) % 1.0
    alive &= holes >= hole_cut + 0.25 * (grain - 0.5)
    edge_keep = lerp(0.85, 0.35, smooth(0.35, 1.0, yN)) * lerp(1.0, 0.7, ageN)
    alive &= ((seed * 29.41) % 1.0) <= edge_keep
    if C.version < 2:
        alive &= ~((kind == 0) & (z <= -0.06)) if False else alive          # v1 cache already dropped sub-surface foam
    sizeU = (seed * 3.77 + clump * 17.3) % 1.0
    sizeV = (seed * 11.9) % 1.0
    rM = 0.0085 * GSCALE
    if C.version >= 2:
        rad_small = rM * lerp(0.41, 0.82, sizeV); rad_med = rM * lerp(1.06, 1.88, sizeV); rad_big = rM * lerp(2.4, 4.1, sizeV)
    else:
        rad_small = rad_med = rad_big = lerp(RADIUS[0], RADIUS[1], (seed * 7.31) % 1.0) * GSCALE
    out = {}
    LAST.update(foam_xy=np.stack([px[alive & (kind == 0)], py[alive & (kind == 0)]], 1))
    def put(name, m, h, r):
        if not m.any(): return
        xyz = np.stack([px[m], py[m], h[m]], 1).astype(np.float32)
        out[name] = (xyz, (r[m] * c_sc[m]).astype(np.float32), h[m].astype(np.float32), (seed[m] * 6.2831853).astype(np.float32))
    for name, kid in (("foam", 0), ("bubble", 1), ("spray", 2)):
        m = alive & (kind == kid)
        if C.version >= 2:
            h = {0: np.clip(z, -0.035, 0.15), 1: z, 2: np.maximum(z, 0)}[kid]
        else:
            h = 0.35 * np.clip(z, 0, 0.08) if kid == 0 else np.maximum(z, 0)
        h = h + (SURF_LIFT if kid != 1 else 0)
        if C.version < 2:
            put(name, m, h, rad_small * {0: 1.0, 1: 0.6, 2: 0.8}[kid]); continue
        if kid == 2:
            put("spray", m, h, rad_small * 0.8)
        else:
            big = m & (sizeU < 0.04) if kid == 0 else np.zeros_like(m)
            med = m & ~big & (sizeU < 0.20)
            sml = m & ~big & ~med
            if BOULD and kid == 0:
                v = VARS[BOULD]
                kk = lerp(KNEAR, KFAR, smooth(0.1, 1.2, ageS))
                msp = (big | med) & (((seed * 17.13) % 1.0) <= kk)
                R = lerp(v["med"][0], v["med"][1], sizeV)
                df = lerp(0.3, 0.7, (seed * 5.31) % 1.0)
                if msp.any():
                    out["mediumsph"] = (np.stack([px[msp], py[msp], -(R * df)[msp]], 1).astype(np.float32),
                                        (R * c_sc)[msp].astype(np.float32), np.zeros(msp.sum(), np.float32),
                                        (seed[msp] * 6.2831853).astype(np.float32), (R * (1 - df) * c_sc)[msp].astype(np.float32))
                # small cards: decimated so dark water shows through (share by age, stable per grain)
                put("foam", sml, h, rad_small)
            else:
                if kid == 0: put("foam_flat", big, np.full_like(h, 0.002), rad_big)
                put(name, med | sml, h, np.where(med, rad_med, rad_small))
    return out


if BOULD:
    KFAR = arg("--k-far", VARS[BOULD]["kfar"]); BSCALE = arg("--boulder-scale", VARS[BOULD]["bs"])
MAXD = [0.0, 0.0]   # largest per-frame change of a site's size (share of its full size) and of its radius in mm
def hf(a, salt):
    a = np.asarray(a, dtype=np.int64)
    return hash32(((a * 2654435761 + salt * 40503) & 0xffffffff).astype(np.uint32)).astype(np.float64) / 4294967296.0

SITE_STATE = {}
SITE_D0 = [None]
def boulder_sites(C, trk, T, strength, v, dt=1.0 / FPS):
    """Water-fixed boulder sites: stable positions per (cell G, k); size from local baked foam density, smoothed per site."""
    org, fw, G, AGE, SC = build_cells(C, trk, T, strength)
    lay = (AGE >= 0) & (SC > 0.02)
    org, fw, G, AGE, SC = org[lay], fw[lay], G[lay], AGE[lay], SC[lay]
    keys, X, Y, RS, DF = [], [], [], [], []
    fade = np.clip(SC / max(strength, 1e-6), 0, 1)
    sel = (G % v["stride"]) == 0
    FADE_ = []
    for k in range(v["K"]):
        gk = G[sel] * 4 + k
        h1, h2, h3, h4 = hf(gk, 1), hf(gk, 2), hf(gk, 3), hf(gk, 4)
        ag = AGE[sel]; f = fw[sel]; og = org[sel]
        xa = h1 * C.cell
        spread = 1 + WIDEN * ag + 0.55 * np.sqrt(ag)
        yy = (h2 * 2 - 1) * 0.30 * spread
        lx_, ly_ = -f[:, 1], f[:, 0]
        px = og[:, 0] + f[:, 0] * xa + lx_ * yy; py = og[:, 1] + f[:, 1] * xa + ly_ * yy
        n1 = noise(px * 0.9 + 3.7, py * 0.9 + 3.7)
        px = px + lx_ * (n1 * MEANDER * ag); py = py + ly_ * (n1 * MEANDER * ag)
        n2 = noise(px * 1.3 + 41.0, py * 1.3 + 41.0)
        px = px + f[:, 0] * (n2 * 0.5 * MEANDER * ag); py = py + f[:, 1] * (n2 * 0.5 * MEANDER * ag)
        keys.append(gk); X.append(px); Y.append(py)
        RS.append(lerp(v["rs"][0], v["rs"][1], h3)); DF.append(lerp(0.55, 0.9, h4)); FADE_.append(fade[sel])
    keys = np.concatenate(keys); X = np.concatenate(X); Y = np.concatenate(Y); RS = np.concatenate(RS); DF = np.concatenate(DF); FD = np.concatenate(FADE_)
    if not len(keys): return None
    # density of baked foam grains around each site (3x3 box of cells of size Rg)
    Rg = v["rs"][1] * 1.2
    fxy = LAST["foam_xy"]
    fk = np.floor(fxy[:, 0] / Rg).astype(np.int64) * 100003 + np.floor(fxy[:, 1] / Rg).astype(np.int64)
    u, cnt = np.unique(fk, return_counts=True)
    ix, iy = np.floor(X / Rg).astype(np.int64), np.floor(Y / Rg).astype(np.int64)
    dens = np.zeros(len(X))
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            q = (ix + dx) * 100003 + (iy + dy)
            pos = np.clip(np.searchsorted(u, q), 0, max(len(u) - 1, 0))
            if len(u): dens += np.where(u[pos] == q, cnt[pos], 0)
    dens /= (9 * Rg * Rg)
    if SITE_D0[0] is None:
        pos_d = dens[dens > 0]
        SITE_D0[0] = float(np.percentile(pos_d, 85)) if len(pos_d) else 1.0
    nd_ = dens / SITE_D0[0]
    thr = BTHR
    target = np.where(nd_ < thr, 0.0, lerp(0.5, 1.0, np.clip((nd_ - thr) / (1 - thr), 0, 1))) * FD
    a = 1 - math.exp(-dt / 0.25)
    first = len(SITE_STATE) == 0
    size = np.empty(len(keys))
    live = set()
    for i, kk in enumerate(keys.tolist()):
        prev = SITE_STATE.get(kk, target[i] if first else 0.0)
        cur = prev + (target[i] - prev) * a
        if kk in SITE_STATE:
            MAXD[0] = max(MAXD[0], abs(cur - prev)); MAXD[1] = max(MAXD[1], abs(cur - prev) * RS[i] * BSCALE * 1000)
        SITE_STATE[kk] = cur; size[i] = cur; live.add(kk)
    for kk in [k for k in SITE_STATE if k not in live]: del SITE_STATE[kk]
    m = size > 0.03
    R = RS * size * BSCALE
    xyz = np.stack([X, Y, -(R * DF)], 1)[m].astype(np.float32)
    return (xyz, R[m].astype(np.float32), np.zeros(m.sum(), np.float32), (hf(keys, 9)[m] * 6.28).astype(np.float32),
            (R * (1 - DF))[m].astype(np.float32))

# ------------------------------------------------------------------ scene
def hull_mesh():
    bm = bmesh.new()
    ns, nr = 41, 14
    rings = []
    for i in range(ns):
        s = i / (ns - 1); x = s * HULL_L; xi = 2 * s - 1
        keel = -DRAFT + ROCKER * xi * xi
        if s < 0.45: b = HALF_BEAM * (0.55 + 0.45 * math.sin(0.5 * math.pi * s / 0.45))
        else:        b = HALF_BEAM * max(0.0, 1 - ((s - 0.45) / 0.55) ** 2.2) ** 0.8
        b = max(b, 0.012)
        ring = []
        for k in range(nr):
            a = k / (nr - 1) * 2 - 1
            y = b * math.copysign(abs(a) ** 0.55, a)
            z = keel + (DECK - keel) * abs(a) ** 1.0
            ring.append(bm.verts.new((x, y, z)))
        rings.append(ring)
    for i in range(ns - 1):
        for k in range(nr - 1):
            bm.faces.new((rings[i][k], rings[i + 1][k], rings[i + 1][k + 1], rings[i][k + 1]))
        bm.faces.new((rings[i][nr - 1], rings[i + 1][nr - 1], rings[i + 1][0], rings[i][0]))
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("Hull"); bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = True
    return me

def S(obj, name, val):
    try: setattr(obj, name, val)
    except Exception as e: print("[warn] cannot set", name, e)

def mat_nodes(name):
    m = bpy.data.materials.new(name)
    try: m.use_nodes = True
    except Exception: pass
    return m, m.node_tree.nodes, m.node_tree.links

def principled(nodes):
    for n in nodes:
        if n.type == "BSDF_PRINCIPLED": return n
    return nodes.new("ShaderNodeBsdfPrincipled")

def setin(node, name, val):
    if name in node.inputs:
        try: node.inputs[name].default_value = val
        except Exception as e: print("[warn] input", name, e)

def lin(r, g, b): return tuple((c / 255.0) ** 2.2 for c in (r, g, b)) + (1.0,)

def make_grain_material(name, kind, flat=False):
    """Camera-facing disc card shading: roundness-0.35 normal, wrapped (translucent) diffuse, fuzzy irregular rim, alpha-hashed."""
    m, nd, lk = mat_nodes(name)
    for n in list(nd): nd.remove(n)
    out = nd.new("ShaderNodeOutputMaterial")
    def N(t, **kw):
        n = nd.new(t)
        for k, v in kw.items(): setattr(n, k, v)
        return n
    def L(a, b): lk.new(a, b)
    def math(op, a=None, b=None, clamp=False):
        n = N("ShaderNodeMath", operation=op); n.use_clamp = clamp
        for i, v in enumerate((a, b)):
            if v is None: continue
            if isinstance(v, (int, float)): n.inputs[i].default_value = v
            else: L(v, n.inputs[i])
        return n.outputs[0]
    uv = N("ShaderNodeAttribute", attribute_type="GEOMETRY", attribute_name="uv")
    sep = N("ShaderNodeSeparateXYZ"); L(uv.outputs["Vector"], sep.inputs[0])
    ux, uy = sep.outputs[0], sep.outputs[1]
    rn2 = math("ADD", math("MULTIPLY", ux, ux), math("MULTIPLY", uy, uy))
    rn = math("SQRT", rn2)
    ang = math("ARCTAN2", uy, ux)
    sd = N("ShaderNodeAttribute", attribute_type="INSTANCER", attribute_name="seed").outputs["Fac"]
    zh = N("ShaderNodeAttribute", attribute_type="INSTANCER", attribute_name="zh").outputs["Fac"]
    w1 = math("MULTIPLY", math("SINE", math("ADD", math("MULTIPLY", ang, 3.0), sd)), 0.10)
    w2 = math("MULTIPLY", math("SINE", math("SUBTRACT", math("MULTIPLY", ang, 7.0), sd)), 0.06)
    rne = math("DIVIDE", rn, math("ADD", 1.0, math("ADD", w1, w2)))
    mr = N("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP", clamp=True)
    mr.inputs["From Min"].default_value = 0.84 * 0.65; mr.inputs["From Max"].default_value = 0.84
    mr.inputs["To Min"].default_value = 1.0; mr.inputs["To Max"].default_value = 0.0
    L(rne, mr.inputs["Value"])
    cov = mr.outputs["Result"]
    if kind == "bubble":
        cov = math("MULTIPLY", cov, math("MULTIPLY", 1.1, math("EXPONENT", math("DIVIDE", zh, 0.09))), clamp=True)
        t = math("EXPONENT", math("DIVIDE", zh, 0.06))
        cm = N("ShaderNodeMix", data_type="RGBA", clamp_factor=True)
        cm.inputs[6].default_value = lin(0, 0, 0)
        cm.inputs[6].default_value = (0.03, 0.20, 0.22, 1); cm.inputs[7].default_value = (0.45, 0.80, 0.82, 1)
        L(t, cm.inputs[0]); col = cm.outputs[2]
    else:
        t = math("DIVIDE", math("ADD", zh, 0.03), 0.08, clamp=True)
        cm = N("ShaderNodeMix", data_type="RGBA", clamp_factor=True)
        cm.inputs[6].default_value = (0.55, 0.62, 0.66, 1)
        cm.inputs[7].default_value = (1, 1, 1, 1) if kind == "foam" else (1.0, 1.0, 1.0, 1)
        L(t, cm.inputs[0]); col = cm.outputs[2]
    # normal: 0.35 spherical, in camera space (cards are parallel to the camera), then to world
    nz = math("SQRT", math("SUBTRACT", 1.0, math("MINIMUM", rn2, 1.0)))
    comb = N("ShaderNodeCombineXYZ"); L(ux, comb.inputs[0]); L(uy, comb.inputs[1]); L(nz, comb.inputs[2])
    nm = N("ShaderNodeMix", data_type="VECTOR", factor_mode="UNIFORM")
    nm.inputs[0].default_value = 0.35
    nm.inputs[4].default_value = (0, 0, 1); L(comb.outputs[0], nm.inputs[5])
    if flat:   # low dome in world space (up = +z), horizontal disc
        nm.inputs[0].default_value = 0.35
        vt = N("ShaderNodeVectorMath", operation="NORMALIZE"); L(nm.outputs[1], vt.inputs[0])
    else:
        vt = N("ShaderNodeVectorTransform", vector_type="NORMAL", convert_from="CAMERA", convert_to="WORLD")
        L(nm.outputs[1], vt.inputs[0])
    nn = N("ShaderNodeVectorMath", operation="NORMALIZE"); L(vt.outputs[0], nn.inputs[0])
    dif = N("ShaderNodeBsdfDiffuse"); L(col, dif.inputs["Color"]); L(nn.outputs[0], dif.inputs["Normal"])
    tr = N("ShaderNodeBsdfTranslucent"); L(col, tr.inputs["Color"]); L(nn.outputs[0], tr.inputs["Normal"])
    lit = N("ShaderNodeMixShader"); lit.inputs[0].default_value = 0.45
    L(dif.outputs[0], lit.inputs[1]); L(tr.outputs[0], lit.inputs[2])
    clear = N("ShaderNodeBsdfTransparent")
    fin = N("ShaderNodeMixShader"); L(cov, fin.inputs[0]); L(clear.outputs[0], fin.inputs[1]); L(lit.outputs[0], fin.inputs[2])
    L(fin.outputs[0], out.inputs[0])
    S(m, "surface_render_method", "DITHERED")
    return m

def make_gn(name, mat, cam, flat=False):
    ng = bpy.data.node_groups.new(name, "GeometryNodeTree")
    ng.interface.new_socket("Geometry", in_out="INPUT", socket_type="NodeSocketGeometry")
    ng.interface.new_socket("Geometry", in_out="OUTPUT", socket_type="NodeSocketGeometry")
    nd, lk = ng.nodes, ng.links
    gi = nd.new("NodeGroupInput"); go = nd.new("NodeGroupOutput")
    grid = nd.new("GeometryNodeMeshGrid")
    for k, v in (("Size X", 2.0), ("Size Y", 2.0), ("Vertices X", 2), ("Vertices Y", 2)): grid.inputs[k].default_value = v
    pos = nd.new("GeometryNodeInputPosition")
    st = nd.new("GeometryNodeStoreNamedAttribute"); st.data_type = "FLOAT_VECTOR"; st.domain = "POINT"
    st.inputs["Name"].default_value = "uv"
    sm = nd.new("GeometryNodeSetMaterial"); sm.inputs["Material"].default_value = mat
    iop = nd.new("GeometryNodeInstanceOnPoints")
    na = nd.new("GeometryNodeInputNamedAttribute"); na.data_type = "FLOAT"; na.inputs["Name"].default_value = "radius"
    oi = nd.new("GeometryNodeObjectInfo"); oi.inputs["Object"].default_value = cam
    try: oi.transform_space = "ORIGINAL"
    except Exception: pass
    lk.new(grid.outputs["Mesh"], st.inputs["Geometry"]); lk.new(pos.outputs["Position"], st.inputs["Value"])
    lk.new(st.outputs["Geometry"], sm.inputs["Geometry"])
    lk.new(sm.outputs["Geometry"], iop.inputs["Instance"])
    lk.new(gi.outputs[0], iop.inputs["Points"])
    lk.new(na.outputs["Attribute"], iop.inputs["Scale"])
    if not flat: lk.new(oi.outputs["Rotation"], iop.inputs["Rotation"])
    lk.new(iop.outputs["Instances"], go.inputs[0])
    return ng

def make_sphere_material(name):
    m, nd, lk = mat_nodes(name)
    for n in list(nd): nd.remove(n)
    out = nd.new("ShaderNodeOutputMaterial")
    def N(t, **kw):
        n = nd.new(t)
        for k, v in kw.items(): setattr(n, k, v)
        return n
    geo = N("ShaderNodeNewGeometry")
    sepz = N("ShaderNodeSeparateXYZ"); lk.new(geo.outputs["Position"], sepz.inputs[0])
    cap = N("ShaderNodeAttribute", attribute_type="INSTANCER", attribute_name="cap").outputs["Fac"]
    dv = N("ShaderNodeMath", operation="DIVIDE", use_clamp=True); lk.new(sepz.outputs[2], dv.inputs[0]); lk.new(cap, dv.inputs[1])
    sq = N("ShaderNodeMath", operation="SQRT"); lk.new(dv.outputs[0], sq.inputs[0])
    cm = N("ShaderNodeMix", data_type="RGBA", clamp_factor=True)
    cm.inputs[6].default_value = (0.52, 0.60, 0.65, 1); cm.inputs[7].default_value = (1, 1, 1, 1)
    lk.new(sq.outputs[0], cm.inputs[0])
    vor = N("ShaderNodeTexVoronoi", voronoi_dimensions="3D", feature="SMOOTH_F1"); vor.inputs["Scale"].default_value = 330.0
    lk.new(geo.outputs["Position"], vor.inputs["Vector"])
    bump = N("ShaderNodeBump"); bump.inputs["Strength"].default_value = 0.6; bump.inputs["Distance"].default_value = 0.003
    lk.new(vor.outputs["Distance"], bump.inputs["Height"])
    dif = N("ShaderNodeBsdfDiffuse"); lk.new(cm.outputs[2], dif.inputs["Color"]); lk.new(bump.outputs["Normal"], dif.inputs["Normal"])
    tr = N("ShaderNodeBsdfTranslucent"); lk.new(cm.outputs[2], tr.inputs["Color"]); lk.new(bump.outputs["Normal"], tr.inputs["Normal"])
    mx = N("ShaderNodeMixShader"); mx.inputs[0].default_value = 0.45
    lk.new(dif.outputs[0], mx.inputs[1]); lk.new(tr.outputs[0], mx.inputs[2]); lk.new(mx.outputs[0], out.inputs[0])
    return m

def make_gn_sphere(name, mat, sub):
    ng = bpy.data.node_groups.new(name, "GeometryNodeTree")
    ng.interface.new_socket("Geometry", in_out="INPUT", socket_type="NodeSocketGeometry")
    ng.interface.new_socket("Geometry", in_out="OUTPUT", socket_type="NodeSocketGeometry")
    nd, lk = ng.nodes, ng.links
    gi = nd.new("NodeGroupInput"); go = nd.new("NodeGroupOutput")
    ico = nd.new("GeometryNodeMeshIcoSphere"); ico.inputs["Radius"].default_value = 1.0; ico.inputs["Subdivisions"].default_value = sub
    ss = nd.new("GeometryNodeSetShadeSmooth")
    sm = nd.new("GeometryNodeSetMaterial"); sm.inputs["Material"].default_value = mat
    iop = nd.new("GeometryNodeInstanceOnPoints")
    na = nd.new("GeometryNodeInputNamedAttribute"); na.data_type = "FLOAT"; na.inputs["Name"].default_value = "radius"
    lk.new(ico.outputs["Mesh"], ss.inputs["Mesh"]); lk.new(ss.outputs["Mesh"], sm.inputs["Geometry"])
    lk.new(sm.outputs["Geometry"], iop.inputs["Instance"]); lk.new(gi.outputs[0], iop.inputs["Points"])
    lk.new(na.outputs["Attribute"], iop.inputs["Scale"]); lk.new(iop.outputs["Instances"], go.inputs[0])
    return ng

def set_points(obj, data):
    old = obj.data
    me = bpy.data.meshes.new(obj.name + "_m")
    if data is None:
        data = (np.zeros((0, 3), np.float32), np.zeros(0, np.float32), np.zeros(0, np.float32), np.zeros(0, np.float32))
    xyz, r, d, sdv = data[:4]
    cap = data[4] if len(data) > 4 else np.zeros(len(xyz), np.float32)
    n = len(xyz)
    me.vertices.add(n)
    if n:
        me.vertices.foreach_set("co", xyz.ravel())
    for nm, arr in (("radius", r), ("zh", d), ("seed", sdv), ("cap", cap)):
        at = me.attributes.new(nm, "FLOAT", "POINT")
        if n: at.data.foreach_set("value", arr)
    obj.data = me
    bpy.data.meshes.remove(old)

def look_at(obj, target, up=(0, 0, 1)):
    from mathutils import Vector
    d = Vector(target) - obj.location
    obj.rotation_euler = d.to_track_quat("-Z", "Y").to_euler() if up == (0, 0, 1) else d.to_track_quat("-Z", "Y").to_euler()

def camera_for(view, P, psi):
    """P = stern xy (np), psi heading. Returns (cam_pos, target, lens, up_vec)."""
    f = np.array([math.cos(psi), math.sin(psi), 0.0]); l = np.array([-math.sin(psi), math.cos(psi), 0.0])
    p3 = np.array([P[0], P[1], 0.0])
    if view == "chase":
        return p3 - 6.0 * f + np.array([0, 0, 1.2]), p3 + 2.2 * f + np.array([0, 0, 0.0]), 32.0, None
    if view == "bow":
        return p3 + (HULL_L + 0.3) * f + 1.6 * l + np.array([0, 0, 0.7]), p3 + 0.6 * f - 0.25 * l, 32.0, None
    if view == "overhead":
        return p3 + np.array([0, 0, 8.0]) + (-0.5) * f, p3 + (-0.5) * f, 28.0, f
    raise SystemExit("unknown view " + view)

def build_scene(C, hz_w, hz_h):
    from mathutils import Vector
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.fps = FPS
    sc.render.resolution_x, sc.render.resolution_y = hz_w, hz_h
    sc.render.resolution_percentage = RES_PCT
    sc.render.engine = "BLENDER_EEVEE"
    ee = sc.eevee
    S(ee, "taa_render_samples", SAMPLES)
    S(ee, "use_raytracing", True)
    S(ee, "ray_tracing_method", "SCREEN")
    try: ee.ray_tracing_options.resolution_scale = "1"
    except Exception as e: print("[warn] rt res", e)
    S(ee, "use_shadows", True)
    sc.view_settings.view_transform = "AgX"
    sc.view_settings.exposure = EXPO
    try: sc.view_settings.look = "AgX - Medium High Contrast"
    except Exception as e:
        try: sc.view_settings.look = "Medium High Contrast"
        except Exception as e2: print("[warn] look", e2)
    sc.render.image_settings.file_format = "PNG"; sc.render.image_settings.color_mode = "RGB"
    S(sc.render, "film_transparent", False)
    sc.render.filter_size = 1.2

    # world sky
    w = bpy.data.worlds.new("W"); sc.world = w
    try: w.use_nodes = True
    except Exception: pass
    wn, wl = w.node_tree.nodes, w.node_tree.links
    bg = [n for n in wn if n.type == "BACKGROUND"][0]
    sky = wn.new("ShaderNodeTexSky"); sky.sky_type = "MULTIPLE_SCATTERING"
    sky.sun_elevation = math.radians(SUN_EL); sky.sun_disc = False; sky.air_density = 0.7; sky.aerosol_density = 0.4
    wl.new(sky.outputs["Color"], bg.inputs["Color"]); bg.inputs["Strength"].default_value = 0.55

    # sun light
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN")); sc.collection.objects.link(sun)
    sun.data.energy = 4.0; sun.data.angle = math.radians(0.6)
    sun.data.color = (1.0, 0.93, 0.82)

    # water
    water = bpy.data.objects.new("Water", bpy.data.meshes.new("Water")); sc.collection.objects.link(water)
    bm = bmesh.new(); bmesh.ops.create_grid(bm, x_segments=2, y_segments=2, size=300.0); bm.to_mesh(water.data); bm.free()
    wm, wnd, wlk = mat_nodes("Water")
    wb = principled(wnd)
    setin(wb, "Base Color", (0.55, 0.85, 0.9, 1)); setin(wb, "Roughness", 0.04); setin(wb, "IOR", 1.333)
    setin(wb, "Transmission Weight", 1.0)
    tc = wnd.new("ShaderNodeTexCoord")
    mp = wnd.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (1, 1, 1)
    n1 = wnd.new("ShaderNodeTexNoise"); n1.noise_dimensions = "4D"; n1.inputs["Scale"].default_value = 2.2; n1.inputs["Detail"].default_value = 3
    n2 = wnd.new("ShaderNodeTexNoise"); n2.noise_dimensions = "4D"; n2.inputs["Scale"].default_value = 9.0; n2.inputs["Detail"].default_value = 2
    add = wnd.new("ShaderNodeMath"); add.operation = "ADD"
    bump = wnd.new("ShaderNodeBump"); bump.inputs["Strength"].default_value = 0.25; bump.inputs["Distance"].default_value = 0.03
    wlk.new(tc.outputs["Object"], mp.inputs["Vector"])
    wlk.new(mp.outputs["Vector"], n1.inputs["Vector"]); wlk.new(mp.outputs["Vector"], n2.inputs["Vector"])
    wlk.new(n1.outputs["Fac"], add.inputs[0]); wlk.new(n2.outputs["Fac"], add.inputs[1])
    wlk.new(add.outputs[0], bump.inputs["Height"]); wlk.new(bump.outputs["Normal"], wb.inputs["Normal"])
    for a in ("use_raytrace_refraction",):
        S(wm, a, True)
    S(wm, "blend_method", "BLEND") if False else None
    water.data.materials.append(wm)
    water["n1"] = 0
    S(water, "visible_shadow", False)

    # deep-water backdrop under the surface (stands in for the absorption volume)
    floor = bpy.data.objects.new("Deep", bpy.data.meshes.new("Deep")); sc.collection.objects.link(floor)
    bm = bmesh.new(); bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=300.0); bm.to_mesh(floor.data); bm.free()
    floor.location.z = -2.5
    fm, fnd, flk = mat_nodes("Deep")
    for n in list(fnd): fnd.remove(n)
    em = fnd.new("ShaderNodeEmission"); em.inputs["Color"].default_value = lin(20, 70, 80); em.inputs["Strength"].default_value = 1.0
    out = fnd.new("ShaderNodeOutputMaterial"); flk.new(em.outputs[0], out.inputs[0])
    floor.data.materials.append(fm)
    S(floor, "visible_shadow", False)

    # hull
    hull = bpy.data.objects.new("Hull", hull_mesh()); sc.collection.objects.link(hull)
    hm, hnd, hlk = mat_nodes("Gelcoat")
    hb = principled(hnd); setin(hb, "Base Color", (0.82, 0.83, 0.82, 1)); setin(hb, "Roughness", 0.22)
    setin(hb, "Roughness", 0.38); setin(hb, "Transmission Weight", 0.0); setin(hb, "Alpha", 1.0); setin(hb, "Coat Weight", 0.0); setin(hb, "Specular IOR Level", 0.35)
    S(hm, "use_raytrace_refraction", False)
    hull.data.materials.append(hm)

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.sensor_width = 36.0
    cam.data.clip_start, cam.data.clip_end = 0.05, 400.0
    # grains
    objs = {}
    for k in ("foam", "foam_flat", "spray", "bubble"):
        fl = k == "foam_flat"
        m = make_grain_material("G_" + k, "foam" if fl else k, fl)
        o = bpy.data.objects.new("G_" + k, bpy.data.meshes.new("G_" + k + "_init")); sc.collection.objects.link(o)
        mod = o.modifiers.new("GN", "NODES"); mod.node_group = make_gn("GN_" + k, m, cam, fl)
        S(o, "visible_shadow", False)
        objs[k] = o
    for k, sub in (("boulder", 3), ("mediumsph", 2)):
        o = bpy.data.objects.new("G_" + k, bpy.data.meshes.new("G_" + k + "_init")); sc.collection.objects.link(o)
        mod = o.modifiers.new("GN", "NODES"); mod.node_group = make_gn_sphere("GN_" + k, make_sphere_material("S_" + k), sub)
        S(o, "visible_shadow", False)
        objs[k] = o

    return sc, dict(sun=sun, water=water, hull=hull, cam=cam, grains=objs, n1=n1, n2=n2)

def sun_dir_for(cam_fwd_h):
    """sun from behind-left of the camera at SUN_EL"""
    f = np.array([cam_fwd_h[0], cam_fwd_h[1]]); f /= np.linalg.norm(f)
    left = np.array([-f[1], f[0]])
    h = math.cos(math.radians(40)) * (-f) + math.sin(math.radians(40)) * left
    e = math.radians(SUN_EL)
    return np.array([h[0] * math.cos(e), h[1] * math.cos(e), math.sin(e)])

def assemble(frames_dir, out_mp4, n, w, h):
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = w, h, 100
    sc.render.fps = FPS
    sc.view_settings.view_transform = "Standard"
    se = sc.sequence_editor_create()
    coll = se.strips if hasattr(se, "strips") else se.sequences
    first = os.path.join(frames_dir, "f0001.png")
    st = coll.new_image("seq", first, 1, 1)
    for i in range(2, n + 1): st.elements.append("f%04d.png" % i)
    sc.frame_start, sc.frame_end = 1, n
    im = sc.render.image_settings
    try: im.media_type = "VIDEO"
    except Exception: pass
    im.file_format = "FFMPEG"
    ff = sc.render.ffmpeg
    ff.format = "MPEG4"; ff.codec = "H264"; ff.constant_rate_factor = "HIGH"; ff.ffmpeg_preset = "GOOD"
    sc.render.filepath = out_mp4
    bpy.ops.render.render(animation=True)

def main():
    if "--assemble" in argv():
        a = argv(); i = a.index("--assemble")
        assemble(a[i + 1], a[i + 2], int(a[i + 3]), int(a[i + 4]), int(a[i + 5])); return
    C = Cache(CACHE)
    tag = os.path.splitext(os.path.basename(CACHE))[0].replace("hobie16_", "")
    name = NAME or "%s_%s_v%d" % (tag, VIEW, C.version)
    fdir = os.path.join(ROOT, name); os.makedirs(fdir, exist_ok=True)
    W, H = 1920, 1080
    print("[lookdev] cache v%d speed %.2f nx %d nage %d pts %d maxAge %.2f" % (C.version, C.speed, C.nx, C.nage, C.count, C.max_age))
    sc, o = build_scene(C, W, H)
    U = C.speed
    trk = Track(U, TURN)
    # grain strength like WakeBakePlayback.Build (hull strength 1)
    strength = lerp(0.6, 1.0, 1.0) * float(smooth(1.0, 2.2, U)) * lerp(0.5, 1.0, float(smooth(2.2, 4.5, U)))
    t0 = C.max_age + FADE + 0.3                       # warm-up: the trail already has its full age at frame 1
    n = int(round(SECONDS * FPS))
    frames = list(range(ONLY, ONLY + COUNT)) if ONLY > 0 else list(range(1, n + 1))
    times = []
    if BOULD and ONLY > 1 and flag("--prime"):      # replay earlier frames' site smoothing without rendering (resume after a crash)
        for fr in range(1, ONLY):
            T = t0 + (fr - 1) / FPS
            grains(C, trk, T, strength); boulder_sites(C, trk, T, strength, VARS[BOULD])
    for fr in frames:
        tt = time.time()
        T = t0 + (fr - 1) / FPS
        sx, sy = trk.pos(U * T); psi = float(trk.heading(U * T))
        P = (float(sx), float(sy))
        G = grains(C, trk, T, strength)
        if BOULD:
            bs = boulder_sites(C, trk, T, strength, VARS[BOULD])
            if bs is not None: G["boulder"] = bs
        for k, ob in o["grains"].items(): set_points(ob, G.get(k))
        o["hull"].location = (P[0], P[1], 0.0); o["hull"].rotation_euler = (0, 0, psi)
        cp, tg, lens, upv = camera_for(VIEW, P, psi)
        if COVER:
            f_ = np.array([math.cos(psi), math.sin(psi), 0.0])
            tg = np.array([P[0], P[1], 0.0]) - 3.5 * f_; cp = tg + np.array([0, 0, 8.0]); upv = f_
        cam = o["cam"]; cam.location = tuple(cp); cam.data.lens = lens
        if COVER:
            cam.data.type = "ORTHO"; cam.data.ortho_scale = 12.0
            sc.render.film_transparent = True
            for nm in ("water", "hull"): o[nm].hide_render = True
            bpy.data.objects["Deep"].hide_render = True
            sc.render.image_settings.color_mode = "RGBA"
        from mathutils import Vector
        d = Vector(tuple(tg - cp))
        q = d.to_track_quat("-Z", "Y")
        if upv is not None:   # overhead: boat points up in frame
            from mathutils import Matrix
            z = -d.normalized(); xax = Vector((upv[1], -upv[0], 0)).normalized() * -1 if False else Vector((-upv[1], upv[0], 0)).normalized() * -1
            xax = Vector((upv[1], -upv[0], 0)); yax = Vector((upv[0], upv[1], 0))
            M = Matrix((xax, yax, z)).transposed(); cam.rotation_euler = M.to_euler()
        else:
            cam.rotation_euler = q.to_euler()
        fdir_cam = np.array([d.x, d.y]) if upv is None else np.array(upv[:2])
        sd = sun_dir_for(fdir_cam)
        o["sun"].rotation_euler = Vector((float(sd[0]), float(sd[1]), float(sd[2]))).to_track_quat("-Z", "Y").to_euler()
        # ripple phase
        wv = (fr - 1) / FPS * 0.35
        for nn in (o["n1"], o["n2"]):
            nn.inputs["W"].default_value = wv * (1.0 if nn is o["n1"] else 1.7)
        sc.render.filepath = os.path.join(fdir, "f%04d.png" % fr)
        bpy.ops.render.render(write_still=True)
        times.append(time.time() - tt)
        if COVER:
            img = bpy.data.images.load(sc.render.filepath); w_, h_ = img.size
            al = np.array(img.pixels[:], dtype=np.float32).reshape(h_, w_, 4)[::-1, :, 3]   # row 0 = top (forward)
            ppm = w_ / 12.0
            for d0, d1 in ((0.0, 1.0), (1.0, 2.0), (2.5, 3.5), (4.5, 5.5)):
                rows = slice(int(round(h_ / 2 + (-3.5 + 0 - -d1 + 0) * 0)), None)
                r0 = int(round(h_ / 2 - (-d0 + 3.5) * ppm)); r1 = int(round(h_ / 2 - (-d1 + 3.5) * ppm))
                ag = 0.5 * (d0 + d1) / U; hw = 0.30 * (1 + WIDEN * ag + 0.55 * math.sqrt(ag))
                c0 = int(round(w_ / 2 - hw * ppm)); c1 = int(round(w_ / 2 + hw * ppm))
                reg = al[max(0, min(r0, r1)):max(r0, r1), c0:c1]
                print("[coverage] %.1f-%.1f m astern, |lateral| <= %.2f m: white coverage %.1f%%" % (d0, d1, hw, 100 * reg.mean()))
            continue
        print("[lookdev] frame %d/%d  %.1fs  grains %s" % (fr, frames[-1], times[-1], {k: len(v[1]) for k, v in G.items()}), flush=True)
    print("[lookdev] mean %.2fs/frame (first excluded %.2f)" % (np.mean(times), np.mean(times[1:]) if len(times) > 1 else times[0]))
    if BOULD: print("[lookdev] boulder size: max change per frame %.3f of full size, %.1f mm radius" % tuple(MAXD))
    if ONLY > 0 and not flag("--finish"): return
    mp4 = os.path.join(ROOT, name + ".mp4")
    still = os.path.join(ROOT, name + "_still.png")
    shutil.copyfile(os.path.join(fdir, "f%04d.png" % (n // 2 + 1)), still)
    for fr in (44, 45, 46):
        if fr <= n: shutil.copyfile(os.path.join(fdir, "f%04d.png" % fr), os.path.join(ROOT, "%s_f%04d.png" % (name, fr)))
    exe = bpy.app.binary_path
    subprocess.run([exe, "-b", "--factory-startup", "--python", os.path.abspath(__file__), "--", "--assemble",
                    fdir, mp4, str(n), str(int(W * RES_PCT / 100)), str(int(H * RES_PCT / 100))], check=True)
    print("[lookdev] wrote", mp4, still)

main()
