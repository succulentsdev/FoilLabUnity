"""Stage 1 (hull roll): steady foam roll against a hull -> one marching-cubes mesh per frame + thickness map.
System python (numpy, scipy, scikit-image):  python sim_mesh.py [first last] [--tag X]
Aeration (aer 0..1; 0 clear water, 1 white foam) is carried per particle, splatted as a weight-averaged attribute and sampled onto the
marching-cubes vertices -> mesh_ncm/fNN.npz (v, f, aer; v/f identical to mesh/, thick is not rewritten unless WRITE_THICK=1).
Frame is periodic by construction (period P = NFR*DTF): every emitter pattern repeats with period P, so frame 64 == frame 0.
Axes: Y is the view axis (camera at -Y looking +Y, screen right = +X, up = +Z). The hull is the plane y = YH
(behind the foam, +Y); the hull runs along X; the water (aft) flow is +X. z=0 is the still-water plane, ZW in cell coords.
"""
import sys, os, time
import numpy as np
from scipy import ndimage
from skimage import measure

OUT = r"D:\FoilLabHullRollBake"
NFR = 64
L = 0.40; N = 256; DX = L / N
P = 1.28                       # loop duration (s)
DTF = P / NFR                  # 0.02 s per frame
DTE = 0.005                    # sheet row emission interval == trajectory table step
NPER = int(round(P / DTE))     # 256 emission patterns per period
OFF = 400                      # time index offset (keeps indices positive)
G = 9.8
YH = 0.17                      # hull plane
ZW = -L / 2 + 0.12 * L         # water plane in cell coordinates (12 % above the cell bottom)
ZCUT = ZW - 0.02
FLOW = 0.30                    # aft surface flow relative to the hull (+X)
NU = 48
XJ = np.linspace(-0.165, 0.0, NU)
DRAG = 5.5
R0 = 0.0046
NA = 91                        # ballistic table length (0.45 s)
sm = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))

# ------------------------------------------------------------------ sheet trajectory table (steady emitter)
r_ = np.random.default_rng(11)
uu = np.arange(NU)[:, None]; kp = np.arange(NPER)[None, :]
def hnoise(seed):
    r = np.random.default_rng(seed); n = 0
    for fu, m, a in [(0.30, 3, .6), (0.7, 7, .35), (1.2, 13, .15)]:
        p1, p2 = r.uniform(0, 6.28, 2)
        n = n + a * np.sin(fu * uu + 2 * np.pi * m * kp / NPER + p1) * np.sin(0.7 * fu * uu - 2 * np.pi * (m + 2) * kp / NPER + p2)
    return n
n1, n2, n3, n4 = hnoise(1), hnoise(2), hnoise(3), hnoise(4)
jit = r_.normal(0, 1, (NU, NPER))
prof = (0.22 + 0.78 * np.exp(-(XJ + 0.165) / 0.10))[:, None]        # taller / faster at the forward end
Vm = np.clip((1.75 + 0.95 * prof) * (1 + 0.32 * n1 + 0.07 * jit), 1.5, 3.0)
el = np.radians(np.clip(40 + 14 * n2 + 4 * jit + 6 * prof, 22, 62))
az = 0.35 + 0.40 * n3
V0 = np.stack([Vm * np.cos(el) * np.sin(az) + FLOW * 0.6, -Vm * np.cos(el) * np.cos(az), Vm * np.sin(el)], -1)
P0 = np.stack([np.repeat(XJ[:, None], NPER, 1), np.full((NU, NPER), YH - 0.012), np.full((NU, NPER), 0.004)], -1)
R0A = R0 * np.exp(0.25 * n4 + 0.18 * r_.normal(0, 1, (NU, NPER)))

POS = np.zeros((NU, NPER, NA, 3), np.float32)
TL = np.full((NU, NPER), 9.0, np.float32)              # landing age
PL = P0.copy(); VL = V0.copy()
p = P0.copy(); v = V0.copy(); landed = np.zeros((NU, NPER), bool)
h = DTE / 2
for ia in range(NA):
    POS[:, :, ia] = p
    for _ in range(2):
        v = v.copy(); v[..., 2] -= G * h; v *= np.exp(-DRAG * h)
        pn = p + v * h
        hit = (~landed) & (pn[..., 2] < 0) & (ia > 0)
        TL[hit] = ia * DTE; PL[hit] = pn[hit]; PL[hit, 2] = 0; VL[hit] = v[hit]
        landed |= hit
        pn[landed, 2] = np.maximum(pn[landed, 2], 0)
        p = np.where(landed[..., None], p, pn)
TL = np.minimum(TL, NA * DTE)

# ------------------------------------------------------------------ lump table (landed foam lumps; one per 8 sheet particles)
rl = np.random.default_rng(23)
jj = np.arange(NU)[:, None]
LUMP = ((jj % 2 == 0) & (((kp + jj // 2) % 4) == 0))
lj, lk = np.nonzero(LUMP)
NL = len(lj)
lump = dict(
    ts=lk * DTE + TL[lj, lk], pl=PL[lj, lk], vl=VL[lj, lk],
    rf=rl.uniform(0.8, 1.45, NL), life=rl.uniform(0.45, 0.95, NL), om=rl.uniform(3, 7, NL), ph=rl.uniform(0, 6.28, NL),
    sg=rl.uniform(0.3, 1.3, NL), lift=rl.uniform(0, 0.055, NL) * rl.uniform(0.2, 1, NL) ** 0.5,
    amp=rl.uniform(0.25, 0.8, NL), r0=R0A[lj, lk])
# only lumps that actually landed
ok = TL[lj, lk] < NA * DTE - 1e-6
for k_ in list(lump): lump[k_] = lump[k_][ok]
NL = int(ok.sum())

# ------------------------------------------------------------------ froth and droplet tables
rf_ = np.random.default_rng(31)
NF = 220
fr = dict(
    u=rf_.random(NF), v=rf_.random(NF), w=rf_.random(NF), o=rf_.random(NF), mult=np.where(rf_.random(NF) < 0.6, 1, 2),
    r=rf_.uniform(0.014, 0.034, NF) * np.where(rf_.random(NF) < 0.2, 1.35, 1.0), om=rf_.uniform(2, 6, NF), ph=rf_.uniform(0, 6.28, NF), el=rf_.uniform(1.0, 1.6, NF))
ND = 240
rd = np.random.default_rng(41)
dr = dict(
    t0=(np.arange(ND) + rd.uniform(-0.5, 0.5, ND)) / ND * P % P,
    p0=np.stack([rd.uniform(-0.15, 0.10, ND), rd.uniform(-0.04, 0.15, ND), rd.uniform(0.02, 0.07, ND)], -1),
    v0=np.stack([rd.normal(FLOW * 0.8, 0.30, ND), rd.normal(-0.20, 0.35, ND), rd.uniform(0.9, 2.1, ND) ** 1.0], -1),
    r=np.clip(rd.lognormal(np.log(0.0026), 0.35, ND), 0.0016, 0.0058), lig=rd.random(ND) < 0.22,
    life=rd.uniform(0.35, 0.6, ND))

def ballistic(p0, v0, tau, D):
    tau = np.maximum(tau, 0)[:, None]
    e = np.exp(-D * tau)
    p = p0 + v0 * (1 - e) / D
    p[:, 2:3] = p0[:, 2:3] + (v0[:, 2:3] + G / D) * (1 - e) / D - G * tau / D
    return p

def rotY(th):
    c, s = np.cos(th), np.sin(th); o, z = np.ones_like(th), np.zeros_like(th)
    return np.stack([np.stack([c, z, s], -1), np.stack([z, o, z], -1), np.stack([-s, z, c], -1)], 1)  # rows = axes

# ------------------------------------------------------------------ one frame of particles
def make_particles(f):
    tidx = f * int(round(DTF / DTE)) + OFF
    t = tidx * DTE
    C, A, R, AE = [], [], [], []
    # --- sheet: grid of rows still in the air, area-stretch thinning
    kabs = np.arange(tidx - NA + 1, tidx)
    ia = tidx - kabs; kpa = kabs % NPER
    pos = POS[:, kpa, ia].astype(np.float64)
    dPu = np.gradient(pos, axis=0); dPv = np.gradient(pos, axis=1)
    du = np.linalg.norm(dPu, axis=-1) + 1e-6; dv = np.linalg.norm(dPv, axis=-1) + 1e-6
    nrm = np.cross(dPu, dPv); nl = np.linalg.norm(nrm, axis=-1, keepdims=True)
    fall = np.array([0, -1.0, 0])
    nrm = np.where(nl > 1e-12, nrm / np.maximum(nl, 1e-12), fall)
    eu = dPu - nrm * (dPu * nrm).sum(-1, keepdims=True); el_ = np.linalg.norm(eu, axis=-1, keepdims=True)
    eu = np.where(el_ > 1e-9, eu / np.maximum(el_, 1e-12), np.array([1.0, 0, 0]))
    eu /= (np.linalg.norm(eu, axis=-1, keepdims=True) + 1e-12)
    ev = np.cross(nrm, eu); ev /= (np.linalg.norm(ev, axis=-1, keepdims=True) + 1e-12)
    au = np.clip(0.55 * du, 0.0065, 0.014); av = np.clip(0.55 * dv, 0.0065, 0.018)
    r0 = R0A[:, kpa]
    braw = r0 ** 3 / (au * av)
    BMIN = 0.0024
    tt = sm(1.25, 0.5, braw / BMIN)
    stretch = sm(3.0, 0.6, braw / BMIN)
    bsh = np.maximum(braw, BMIN)
    sph = r0 * 1.1
    Aa = au * (1 - tt) + sph * 0.9 * tt; Bb = av * (1 - tt) + sph * 1.35 * tt; Cc = np.minimum(bsh, 0.0075) * (1 - tt) + sph * 0.8 * tt
    tl = TL[:, kpa]; age = ia[None, :] * DTE
    w = (1 - sm(tl - 0.025, tl + 0.02, age)) * sm(0.004, 0.02, age)
    # aeration: young sheet clear, stretch and flight time whiten it, fully white by the time it lands
    aer_s = 1 - (1 - 0.85 * stretch) * (1 - 0.75 * sm(0.03, 0.30, age)) * (1 - sm(tl - 0.12, tl, age))
    sel = w > 0.08
    cen = pos[sel]
    ax = np.stack([Aa[sel], Bb[sel], Cc[sel]], -1) * w[sel][:, None]
    rot = np.stack([eu[sel], ev[sel], nrm[sel]], 1)
    C.append(cen); A.append(ax); R.append(rot); AE.append(aer_s[sel])
    # --- landed lumps
    a = np.mod(t - lump["ts"], P)
    act = a < lump["life"]
    if act.any():
        a = a[act]; s = a / lump["life"][act]
        g = lambda k_: lump[k_][act]
        lam = 3.5; e = (1 - np.exp(-lam * a)) / lam
        vf = np.array([FLOW, 0.05])
        x = g("pl")[:, 0] + vf[0] * a + (g("vl")[:, 0] - vf[0]) * e
        y = g("pl")[:, 1] + vf[1] * a + (g("vl")[:, 1] - vf[1]) * e
        r = 2.0 * g("r0") * g("rf") * sm(0, 0.07, a) * (1 - sm(0.62, 1.0, s))
        sx = 1 + 1.5 * g("sg") * sm(0.3, 1.0, s); sy = sx ** -0.5
        axl = np.stack([r * 1.15 * sx, r * sy, r * 0.8 * sy], -1)
        z = -0.012 + axl[:, 2] + g("lift") * sm(0, 0.15, a) * (1 - sm(0.35, 0.9, s))
        th = g("amp") * np.sin(g("om") * a + g("ph"))
        C.append(np.stack([x, y, z], -1)); A.append(axl); R.append(rotY(th)); AE.append(np.ones(len(x)))   # landed -> aerated
    # --- hull froth: periodic billowing blobs
    s = np.mod(t / (P / fr["mult"]) + fr["o"], 1.0)
    life = P / fr["mult"]
    x0 = -0.17 + 0.30 * fr["u"] ** 1.35
    d = np.minimum(-0.055 * np.log(1 - fr["v"] * 0.97), 0.20)
    x = x0 + FLOW * 0.55 * s * life
    y = YH - 0.012 - d
    prof_x = 0.28 + 0.72 * np.exp(-(x0 + 0.17) / 0.13)
    lum = 0.5 + 0.6 * np.sin(x0 * 30 + 1.3) * np.sin(d * 19 + 0.4) + 0.35 * np.sin(x0 * 61 + d * 33)
    H = 0.13 * prof_x * np.exp(-d / 0.10) * np.clip(lum, 0.15, 1.35)
    rr = fr["r"] * (0.55 + 0.45 * prof_x) * np.sin(np.pi * s) ** 0.55 * (0.8 + 0.2 * np.sin(2 * np.pi * (t / P * 2 + fr["ph"])))
    axf = np.stack([rr * 1.3, rr, rr * 0.78], -1)
    z = -0.012 + axf[:, 2] + np.maximum(H - 2 * rr, 0) * (0.15 + 0.85 * fr["w"] ** 0.8) * (0.8 + 0.2 * np.sin(2 * np.pi * (t / P + fr["ph"])))
    th = 0.5 * np.sin(fr["om"] * s * life + fr["ph"])
    C.append(np.stack([x, y, z], -1)); A.append(axf); R.append(rotY(th)); AE.append(np.ones(len(x)))      # froth blobs
    # --- droplets / ligaments
    ad = np.mod(t - dr["t0"], P)
    live = ad < dr["life"]
    if live.any():
        a = ad[live]
        pd = ballistic(dr["p0"][live], dr["v0"][live], a, 1.2)
        vd = dr["v0"][live] * np.exp(-1.2 * a)[:, None]; vd[:, 2] -= G * a * 0.8
        rad = dr["r"][live] * sm(0, 0.03, a) * sm(-0.002, 0.02, pd[:, 2])
        lig = dr["lig"][live]
        e1 = vd / (np.linalg.norm(vd, axis=1, keepdims=True) + 1e-9)
        tmp = np.where(np.abs(e1[:, 2:3]) < 0.9, np.array([[0, 0, 1.0]]), np.array([[1.0, 0, 0]]))
        e2 = np.cross(e1, tmp); e2 /= np.linalg.norm(e2, axis=1, keepdims=True) + 1e-9
        e3 = np.cross(e1, e2)
        stretch = np.where(lig, 2.6, 1.0)
        axd = np.stack([rad * stretch, rad / np.sqrt(stretch), rad / np.sqrt(stretch)], -1)
        C.append(pd); A.append(axd); R.append(np.stack([e1, e2, e3], 1))
        AE.append(np.where(lig, 0.10, 0.05) + 0.30 * sm(0.02, dr["life"][live], a))   # fresh droplets / ligaments clear
    cen = np.concatenate(C); ax = np.concatenate(A); rot = np.concatenate(R); aer = np.concatenate(AE)
    cen = cen.copy(); cen[:, 2] += ZW                                     # into cell coordinates
    m = np.clip((L / 2 - 0.012 - np.abs(cen[:, [0, 2]])) / 0.02, 0, 1).min(1)   # soft mask keeps the gutter empty (x, z)
    m = np.minimum(m, np.clip((cen[:, 1] + L / 2 - 0.012) / 0.02, 0, 1))        # near camera side too
    m = np.minimum(m, np.clip((0.15 - np.abs(cen[:, 0])) / 0.05 + 1, 0, 1)) if False else m
    xm = np.clip((0.178 - np.abs(cen[:, 0])) / 0.035, 0, 1)              # tail / start of the roll dissolves before the box edge
    ax = ax * (m * xm)[:, None]
    keep = ax.max(1) > 0.0009
    return t, cen[keep], ax[keep], rot[keep], aer[keep]

def worley_load():
    w = np.load(os.path.join(OUT, "worley.npz")); return w["a"], w["b"]

def splat(field, cen, ax, rot, aer=None, num=None):
    idx0 = (cen + L / 2) / DX
    Rv = ax * 2.2
    rmax = Rv.max(1)
    for i in range(len(cen)):
        r = int(np.ceil(rmax[i] / DX)) + 1
        c = idx0[i]
        lo = np.maximum(np.floor(c - r).astype(int), 0); hi = np.minimum(np.ceil(c + r).astype(int) + 1, N)
        if np.any(hi <= lo): continue
        gx = (np.arange(lo[0], hi[0]) + 0.5) * DX - L / 2 - cen[i, 0]
        gy = (np.arange(lo[1], hi[1]) + 0.5) * DX - L / 2 - cen[i, 1]
        gz = (np.arange(lo[2], hi[2]) + 0.5) * DX - L / 2 - cen[i, 2]
        X, Y, Z = np.meshgrid(gx, gy, gz, indexing="ij")
        loc = np.stack([X, Y, Z], -1) @ rot[i].T
        q = ((loc / Rv[i]) ** 2).sum(-1)
        kern = (np.clip(1 - q, 0, None) ** 3).astype(np.float32)
        field[lo[0]:hi[0], lo[1]:hi[1], lo[2]:hi[2]] += kern
        if num is not None: num[lo[0]:hi[0], lo[1]:hi[1], lo[2]:hi[2]] += kern * np.float32(aer[i])

def frame_field(f, W1, W2):
    t, cen, ax, rot, aer = make_particles(f)
    field = np.zeros((N, N, N), np.float32)
    num = np.zeros((N, N, N), np.float32)
    splat(field, cen, ax, rot, aer, num)
    den = field.copy()                                 # raw weight sum (before the bubble perturbation)
    for x0 in range(0, N, 32):
        sl = slice(x0, x0 + 32); fs = field[sl]
        near = sm(0.08, 0.38, fs) * (1 - sm(0.75, 1.3, fs))
        fs += near * ((0.40 - W1[sl].astype(np.float32)) * 0.45 + (0.40 - W2[sl].astype(np.float32)) * 0.22)
    field = ndimage.gaussian_filter(field, 0.6, mode="constant")
    num = ndimage.gaussian_filter(num, 0.6, mode="constant"); den = ndimage.gaussian_filter(den, 0.6, mode="constant")
    field[:, int((YH + L / 2) / DX):, :] = 0          # hull plane
    field[:, :, :int((ZCUT + L / 2) / DX)] = 0         # flat base where the foam meets the water
    return t, len(cen), field, num, den

def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    f0, f1 = (int(args[0]), int(args[1])) if len(args) > 1 else (0, NFR - 1)
    MD = os.environ.get("MESHDIR", "mesh_ncm")
    for d in (MD, "thick"): os.makedirs(os.path.join(OUT, d), exist_ok=True)
    W1, W2 = worley_load()
    frames = [int(x) for x in os.environ['FRAMES'].split(',')] if os.environ.get('FRAMES') else range(f0, f1 + 1)
    for f in frames:
        t0 = time.time()
        t, npart, field, num, den = frame_field(f, W1, W2)
        occ = np.clip((field - 0.5) / 0.12 + 0.5, 0, 1)
        thick = occ.sum(1) * DX
        if os.environ.get("WRITE_THICK"): np.save(os.path.join(OUT, "thick", f"f{f:02d}.npy"), thick.astype(np.float32))
        nv = 0
        if field.max() > 0.5:
            v, fc, _, _ = measure.marching_cubes(field, 0.5, spacing=(DX, DX, DX), allow_degenerate=False)
            idx = (v / DX).T                       # marching-cubes coords are in voxel index units
            nv_ = ndimage.map_coordinates(num, idx, order=1, mode="nearest"); dv_ = ndimage.map_coordinates(den, idx, order=1, mode="nearest")
            aer_v = np.where(dv_ > 2e-3, nv_ / np.maximum(dv_, 2e-3), 1.0).clip(0, 1)
            v -= L / 2
            np.savez(os.path.join(OUT, MD, f"f{f:02d}.npz"), v=v.astype(np.float32), f=fc.astype(np.int32), aer=aer_v.astype(np.float16))
            nv = len(fc)
        print(f"frame {f} t={t:.3f} parts={npart} tris={nv} aer_mean={(float(aer_v.mean()) if nv else 0):.3f} {time.time()-t0:.1f}s", flush=True)

if __name__ == "__main__":
    main()
