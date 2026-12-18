"""Stage 1: procedural bow-spray burst -> one marching-cubes mesh per frame + thickness map.
System python (numpy, scipy, scikit-image):  python sim_mesh.py [first last]
Outputs under D:/FoilLabSprayBake (mesh/fNN.npz, thick/fNN.npy).
Y is the view axis (camera at -Y looking +Y, screen right = +X, up = +Z). Needs ~1 GB RAM per process.
"""
import sys, os, time
import numpy as np
from scipy import ndimage
from skimage import measure

OUT = r"D:\FoilLabSprayBake"
NFR = 64
L = 0.40            # box edge (m) == one atlas cell
N = 256             # voxels per edge
DX = L / N
T0, T1 = 0.03, 0.80 # sim time of first/last frame (s)
G = 9.8
DRAG = 0.9
rng = np.random.default_rng(7)

NU, NR = 40, 70
PHI = 1.30          # half fan angle (rad)
RHO0 = 0.075
Z0 = -0.15
AZ = 0.55           # fan axis azimuth: leans toward +X
EMIT = 0.30
te = np.linspace(0, EMIT, NR)
u = np.linspace(-1, 1, NU)
U, K = np.meshgrid(u, np.arange(NR), indexing="ij")
TE = te[K]
phi = U * PHI
ph = rng.uniform(0, 6.28, (4, 3))
def smooth_noise(uu, kk):
    n = 0
    for i, (fu, fk, a) in enumerate([(5.5, 0.35, .5), (11, 0.9, .3), (19, 1.6, .2)]):
        n = n + a * np.sin(fu * uu + fk * kk + ph[i, 0]) * np.sin(0.7 * fu * uu - 0.5 * fk * kk + ph[i, 1])
    return n
nz = smooth_noise(U, K)
jit = rng.normal(0, 1, U.shape)
dirh = np.stack([np.sin(phi + AZ), -np.cos(phi + AZ), np.zeros_like(phi)], -1)
P0 = dirh * RHO0 + np.array([0, 0.07, Z0])
spd = 1.0 + 0.55 * nz + 0.12 * jit + 0.18 * (K / NR)      # later rows faster -> catch up -> rim clumps
vr = 0.55 * (0.40 + 0.85 * np.sin(phi) ** 2 + 0.3 * np.cos(phi)) * spd
vz = 2.1 * (0.50 + 0.50 * np.cos(phi * 1.0)) * (0.88 + 0.12 * spd)
V0 = dirh * vr[..., None]
V0[..., 2] = vz
R0 = 0.0052 * np.exp(0.38 * smooth_noise(U * 1.3, K * 0.7) * 2 + 0.25 * rng.normal(0, 1, U.shape))

def traj(p0, v0, tau):
    tau = np.maximum(tau, 0)[..., None]
    e = np.exp(-DRAG * tau)
    p = p0 + v0 * (1 - e) / DRAG
    p[..., 2:3] = p0[..., 2:3] + (v0[..., 2:3] + G / DRAG) * (1 - e) / DRAG - G * tau / DRAG
    return p

def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)

ND = 1500
dj = rng.integers(0, NU, ND); dk = rng.integers(0, NR, ND)
dt_spawn = te[dk] + rng.uniform(0.05, 0.45, ND) * (0.4 + 0.6 * rng.random(ND))
dp = []
for i in range(ND):
    j, k = dj[i], dk[i]
    p = traj(P0[j, k], V0[j, k], dt_spawn[i] - te[k])
    v = V0[j, k] * np.exp(-DRAG * (dt_spawn[i] - te[k]))
    v = v * 0.9 + rng.normal(0, 0.28, 3) + dirh[j, k] * 0.2
    v[2] -= G * (dt_spawn[i] - te[k]) * 0.4
    dp.append((p + rng.normal(0, 0.003, 3), v))
DP0 = np.array([a for a, b in dp]); DV0 = np.array([b for a, b in dp])
DR = np.clip(rng.lognormal(np.log(0.0024), 0.35, ND), 0.0016, 0.0055)

def make_particles(t):
    """centres, surface semi-axes, rotation of oblate ellipsoids (sheet) that tear into blobs"""
    tau = t - TE
    pos = traj(P0, V0, tau)
    dPu = np.gradient(pos, axis=0); dPv = np.gradient(pos, axis=1)
    du = np.linalg.norm(dPu, axis=-1) + 1e-6; dv = np.linalg.norm(dPv, axis=-1) + 1e-6
    nrm = np.cross(dPu, dPv); nl = np.linalg.norm(nrm, axis=-1, keepdims=True)
    nrm = np.where(nl > 1e-9, nrm / np.maximum(nl, 1e-12), dirh)
    eu = dPu - nrm * (dPu * nrm).sum(-1, keepdims=True); el = np.linalg.norm(eu, axis=-1, keepdims=True)
    eu = np.where(el > 1e-9, eu / np.maximum(el, 1e-12), np.array([0, 0, 1.0]) - nrm * nrm[..., 2:3])
    eu /= (np.linalg.norm(eu, axis=-1, keepdims=True) + 1e-12)
    ev = np.cross(nrm, eu); ev /= (np.linalg.norm(ev, axis=-1, keepdims=True) + 1e-12)
    au = 0.40 * du; av = 0.40 * dv
    au = np.clip(au, 0.004, 0.012); av = np.clip(av, 0.004, 0.014)
    braw = R0 ** 3 / (au * av)
    BMIN = 0.0024
    ratio = braw / BMIN
    tt = smoothstep(1.25, 0.5, ratio)            # 0 intact sheet, 1 torn into blob
    bsh = np.maximum(braw, BMIN)
    sph = R0 * 1.1
    A = au * (1 - tt) + sph * 0.9 * tt; B = av * (1 - tt) + sph * 1.35 * tt; C = bsh * (1 - tt) + sph * 0.8 * tt
    sel = tau > 0
    cen = pos[sel]
    ax = np.stack([A[sel], B[sel], C[sel]], -1)
    rot = np.stack([eu[sel], ev[sel], nrm[sel]], 1)
    live = t > dt_spawn
    dpos = traj(DP0[live], DV0[live], t - dt_spawn[live])
    dax = np.repeat(DR[live][:, None], 3, 1)
    drot = np.tile(np.eye(3), (dax.shape[0], 1, 1))
    cen = np.concatenate([cen, dpos]); ax = np.concatenate([ax, dax]); rot = np.concatenate([rot, drot])
    m = np.clip((L / 2 - 0.012 - np.abs(cen)) / 0.02, 0, 1).min(1)   # soft box mask keeps the gutter empty
    ax = ax * np.maximum(m, 0.0)[:, None]
    keep = m > 0.12
    return cen[keep], ax[keep], rot[keep]

def worley(cs, seed):
    r = np.random.default_rng(seed)
    n = int(np.ceil(L / cs)) + 3
    pts = r.random((n, n, n, 3))
    out = np.empty((N, N, N), np.float16)
    xs = (np.arange(N) + 0.5) * DX / cs + 1.0
    X, Y = np.meshgrid(xs, xs, indexing="ij")
    for iz in range(N):
        z = xs[iz]
        best = np.full((N, N), 9.0, np.float32)
        cx = np.floor(X).astype(int); cy = np.floor(Y).astype(int); cz = int(np.floor(z))
        for ox in (-1, 0, 1):
            for oy in (-1, 0, 1):
                for oz in (-1, 0, 1):
                    px = np.clip(cx + ox, 0, n - 1); py = np.clip(cy + oy, 0, n - 1); pz = min(max(cz + oz, 0), n - 1)
                    p = pts[px, py, pz]
                    d = np.sqrt((cx + ox + p[..., 0] - X) ** 2 + (cy + oy + p[..., 1] - Y) ** 2 + (pz + p[..., 2] - z) ** 2)
                    best = np.minimum(best, d)
        out[:, :, iz] = best
    return out

def splat(field, cen, ax, rot):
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
        field[lo[0]:hi[0], lo[1]:hi[1], lo[2]:hi[2]] += (np.clip(1 - q, 0, None) ** 3).astype(np.float32)

def main():
    f0, f1 = (int(sys.argv[1]), int(sys.argv[2])) if len(sys.argv) > 2 else (0, NFR - 1)
    for d in ("mesh", "thick"): os.makedirs(os.path.join(OUT, d), exist_ok=True)
    wp = os.path.join(OUT, "worley.npz")
    if os.path.exists(wp):
        w = np.load(wp); W1, W2 = w["a"], w["b"]
    else:
        W1 = worley(0.0095, 1); W2 = worley(0.0042, 2); np.savez(wp, a=W1, b=W2)
    for f in range(f0, f1 + 1):
        t0 = time.time()
        t = T0 + (T1 - T0) * f / (NFR - 1)
        cen, ax, rot = make_particles(t)
        field = np.zeros((N, N, N), np.float32)
        if len(cen): splat(field, cen, ax, rot)
        for x0 in range(0, N, 32):   # bubbly surface: Worley bump near the iso-surface (chunked for RAM)
            sl = slice(x0, x0 + 32); fs = field[sl]
            near = smoothstep(0.08, 0.38, fs) * (1 - smoothstep(0.75, 1.3, fs))
            fs += near * ((0.40 - W1[sl].astype(np.float32)) * 0.30 + (0.40 - W2[sl].astype(np.float32)) * 0.16)
        field = ndimage.gaussian_filter(field, 0.6, mode="constant")
        occ = np.clip((field - 0.5) / 0.12 + 0.5, 0, 1)
        thick = occ.sum(1) * DX                        # [x,z], metres along the view axis
        np.save(os.path.join(OUT, "thick", f"f{f:02d}.npy"), thick.astype(np.float32))
        nv = 0
        if field.max() > 0.5:
            v, fc, _, _ = measure.marching_cubes(field, 0.5, spacing=(DX, DX, DX), allow_degenerate=False)
            v -= L / 2
            np.savez(os.path.join(OUT, "mesh", f"f{f:02d}.npz"), v=v.astype(np.float32), f=fc.astype(np.int32))
            nv = len(fc)
        print(f"frame {f} t={t:.3f} parts={len(cen)} tris={nv} {time.time()-t0:.1f}s", flush=True)

if __name__ == "__main__":
    main()
