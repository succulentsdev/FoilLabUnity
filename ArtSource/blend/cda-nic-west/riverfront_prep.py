"""system python: Spokane River riverfront (Education Corridor / Cheamkwet Park / wastewater plant, local E -1000..-250, N 450..1250) -> data/riverfront.json
for build_west.py's "riverfront" group. Sources: data/osm_riverfront.json (Overpass, fetched 2026-12-18), the 1 m lidar ground (lake = 647.075 m) and
the core water mask. Writes: buildings not in buildings_west.json (local pts, ground), footway / trail polylines, clarifier rings, and the seawall line
(the river edge traced from the Centennial Trail toward the water, where the bank is a wall: ground drops > 1.4 m within 3 m)."""
import json, sys, math
from pathlib import Path
import numpy as np
from scipy import ndimage as ndi
H = Path(__file__).parent
sys.path.insert(0, r"C:\Users\Grant\Desktop\CDABlenderProject\pipeline")
from geo import Geo, load_config
P = Path(r"C:\Users\Grant\Desktop\CDABlenderProject")
geo = Geo(load_config(P / "config.json"))
L = np.load(P / "data/processed/core_lidar.npz"); G = L["ground"] - 647.075
meta = json.loads((P / "data/processed/core_meta.json").read_text()); wm = np.load(P / "data/processed/core_water.npz")["mask"]
E0, E1, N0, N1 = -1000, -250, 450, 1250


def gz(e, n): return float(G[int(np.clip(2000 - n, 0, 3999)), int(np.clip(e + 2000, 0, 3999))])
def water(e, n):
    r = int(np.clip(round((2000 - n) / meta["cy"]), 0, meta["ny"] - 1)); c = int(np.clip(round((e + 2000) / meta["cx"]), 0, meta["nx"] - 1)); return bool(wm[r, c])


d = json.load(open(H / "data/osm_riverfront.json"))
known = {b["id"] for b in json.load(open(H / "buildings_west.json"))}
out = dict(buildings=[], paths=[], trail=[], clarifiers=[], parks=[], seawall=[])
for el in d["elements"]:
    if el["type"] != "way" or "geometry" not in el: continue
    t = el.get("tags", {})
    pts = [list(map(lambda v: round(v, 2), geo.lonlat_to_local(p["lon"], p["lat"]))) for p in el["geometry"]]
    c = np.mean(pts, 0)
    if not (E0 < c[0] < E1 and N0 < c[1] < N1): continue
    if "building" in t and el["id"] not in known:
        p = pts[:-1] if pts[0] == pts[-1] else pts
        gs = [gz(*q) for q in p]
        out["buildings"].append(dict(id=el["id"], tags=t, pts=p, g0=round(min(gs), 2), g1=round(float(np.mean(gs)), 2)))
    elif t.get("man_made") == "clarifier":
        out["clarifiers"].append(dict(id=el["id"], pts=pts[:-1], g=round(float(np.mean([gz(*q) for q in pts])), 2)))
    elif t.get("leisure") in ("park", "garden"):
        out["parks"].append(dict(name=t.get("name", ""), pts=pts))
    elif t.get("highway") == "cycleway" and "Centennial" in t.get("name", ""):
        out["trail"].append(pts)
    elif t.get("highway") in ("footway", "path", "cycleway"):
        out["paths"].append(pts)

# seawall: walk the trail every 2 m; look perpendicular both ways for the water edge within 14 m; keep spans where the bank is steep (a wall, not a beach)
wall = []
for line in out["trail"]:
    for (a, b) in zip(line[:-1], line[1:]):
        L2 = math.dist(a, b)
        if L2 < 0.5: continue
        dx, dy = (b[0] - a[0]) / L2, (b[1] - a[1]) / L2
        for s in np.arange(0, L2, 2.0):
            x, y = a[0] + dx * s, a[1] + dy * s
            if not (E0 < x < E1 and N0 < y < N1): continue
            best = None
            for side in (1, -1):   # the river side is the one whose ground reaches the lake within 30 m
                nx, ny = -dy * side, dx * side
                prof = [gz(x + nx * k, y + ny * k) for k in np.arange(0.0, 30.0, 0.5)]
                if min(prof) > 0.6: continue
                gr = [prof[i] - prof[i + 4] for i in range(len(prof) - 4)]   # drop over 2 m
                i = int(np.argmax(gr))
                if best is None or prof[-1] < best[3]: best = (i * 0.5 + 1.0, nx, ny, prof[-1], gr[i], prof)
            if not best: continue
            k, nx, ny, _, drop, prof = best
            top = gz(x + nx * (k - 2.5), y + ny * (k - 2.5))
            if drop > 1.2 and top > 1.6: wall.append([round(x + nx * k, 2), round(y + ny * k, 2), round(top, 2), round(nx, 3), round(ny, 3)])
# chain the samples (the trail walk is ordered) into runs, bridging gaps < 45 m (the ortho shows one continuous wall), then resample at 1.5 m
runs, cur = [], []
for w in wall:
    if cur and math.dist(cur[-1][:2], w[:2]) > 45: runs.append(cur); cur = []
    if cur and math.dist(cur[-1][:2], w[:2]) < 0.8: continue
    cur.append(w)
if cur: runs.append(cur)
res = []
for r in runs:
    if len(r) < 10: continue
    A = np.array(r); seg = np.r_[0, np.cumsum(np.hypot(*np.diff(A[:, :2], axis=0).T))]
    tops = ndi.uniform_filter1d(ndi.median_filter(A[:, 2], size=21, mode="nearest"), 9, mode="nearest")
    ss = np.arange(0, seg[-1], 1.5)
    xs = np.interp(ss, seg, A[:, 0]); ys = np.interp(ss, seg, A[:, 1]); ts = np.interp(ss, seg, tops)
    nx = np.interp(ss, seg, A[:, 3]); ny = np.interp(ss, seg, A[:, 4])
    # the sheet-pile wall is straight in the photos: smooth the trace (45 m window), simplify to straight runs (RDP, 1.2 m), resample. The one concrete
    # overlook bastion (ortho: local E -653, N 717) keeps its traced shape and is flagged 1
    BAS, BR = (-653.0, 717.0), 16.0
    k = 31; sx = ndi.uniform_filter1d(xs, k, mode="nearest"); sy = ndi.uniform_filter1d(ys, k, mode="nearest")
    def rdp(P, eps):
        if len(P) < 3: return P
        A_, B_ = P[0], P[-1]; D_ = B_ - A_; Q_ = P - A_; d = np.abs(D_[0] * Q_[:, 1] - D_[1] * Q_[:, 0]) / (np.linalg.norm(B_ - A_) + 1e-9); i = int(np.argmax(d))
        return np.vstack([rdp(P[:i + 1], eps)[:-1], rdp(P[i:], eps)]) if d[i] > eps else np.vstack([A_, B_])
    V = rdp(np.c_[sx, sy], 1.2); vs = np.r_[0, np.cumsum(np.hypot(*np.diff(V, axis=0).T))]
    # project each sample's arc position onto the simplified polyline
    t = np.interp(ss, [0, ss[-1]], [0, vs[-1]]); fx = np.interp(t, vs, V[:, 0]); fy = np.interp(t, vs, V[:, 1])
    bas = np.hypot(xs - BAS[0], ys - BAS[1]) < BR
    fx = np.where(bas, xs, fx); fy = np.where(bas, ys, fy)
    tx_, ty_ = np.gradient(ndi.uniform_filter1d(fx, 3, mode="nearest")), np.gradient(ndi.uniform_filter1d(fy, 3, mode="nearest")); tl = np.hypot(tx_, ty_) + 1e-9; tx_, ty_ = tx_ / tl, ty_ / tl
    sgn = np.sign((-ty_) * nx + tx_ * ny); sgn[sgn == 0] = 1           # keep the river-facing normal of the trace
    nnx, nny = -ty_ * sgn, tx_ * sgn
    res.append([[round(float(a), 2) for a in v] + [int(b)] for *v, b in zip(fx, fy, ts, nnx, nny, bas)])
out["seawall"] = res
json.dump(out, open(H / "data/riverfront.json", "w"))
print({k: len(v) for k, v in out.items()}, "wall samples", sum(len(r) for r in out["seawall"]), "tops", [round(np.median([w[2] for w in r]), 1) for r in out["seawall"]])
