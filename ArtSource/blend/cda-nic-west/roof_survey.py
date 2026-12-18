"""system python: real lidar DSM (CDABlenderProject core_lidar.npz, 1 m) + 0.49 m ortho -> data/roofs.json: per OSM building, real eave/ridge
height above ground, roof form (flat / pitched / mixed) and roof + wall-ish colour. Also writes data/nic_ortho.png (NIC area crop) for reference."""
import json, numpy as np
from pathlib import Path
from matplotlib.path import Path as MP
from PIL import Image
Image.MAX_IMAGE_PIXELS = None
H = Path(__file__).parent; P = Path(r"C:\Users\Grant\Desktop\CDABlenderProject\data\processed")
L = np.load(P / "core_lidar.npz"); G = L["ground"]; D = L["dsm"]; N = D - G
ORT = np.asarray(Image.open(P / "core_texture.png").convert("RGB")); OS = ORT.shape[0] / 4000.0
B = json.load(open(H / "buildings_west.json")) + (json.load(open(H / "data" / "riverfront.json"))["buildings"] if (H / "data" / "riverfront.json").exists() else [])
def rc(e, n): return (2000 - n), (e + 2000)
out = {}
for b in B:
    p = np.array(b["pts"]); lo = p.min(0); hi = p.max(0)
    e = np.arange(np.floor(lo[0]), np.ceil(hi[0]) + 1) + 0.5; n = np.arange(np.floor(lo[1]), np.ceil(hi[1]) + 1) + 0.5
    EE, NN = np.meshgrid(e, n); pts = np.c_[EE.ravel(), NN.ravel()]
    ins = MP(p).contains_points(pts, radius=-1.2)      # eroded 1.2 m: skip walls / eaves
    if ins.sum() < 6: ins = MP(p).contains_points(pts)
    q = pts[ins]
    if len(q) < 3: continue
    r = (2000 - q[:, 1]).astype(int); c = (q[:, 0] + 2000).astype(int)
    ok = (r >= 0) & (r < 4000) & (c >= 0) & (c < 4000); r, c = r[ok], c[ok]
    if len(r) < 3: continue
    h = N[r, c]; h = h[h > 1.5]
    if len(h) < 3: continue
    p10, p50, p90, p98 = np.percentile(h, [10, 50, 90, 98])
    # plane fit residual over roof cells
    sel = N[r, c] > 1.5; A = np.c_[q[ok][sel], np.ones(sel.sum())]; z = D[r, c][sel]
    co = np.linalg.lstsq(A, z, rcond=None)[0]; rms = float(np.sqrt(np.mean((A @ co - z) ** 2))); slope = float(np.degrees(np.arctan(np.hypot(co[0], co[1]))))
    spread = p90 - p10
    form = "flat" if spread < 1.0 and rms < 0.6 else ("shed" if rms < 0.6 and slope > 5 else ("pitched" if spread > 1.5 else "mixed"))
    orr = (r * OS).astype(int).clip(0, ORT.shape[0] - 1); occ = (c * OS).astype(int).clip(0, ORT.shape[1] - 1)
    col = np.median(ORT[orr, occ], axis=0) / 255.0
    out[str(b["id"])] = dict(name=b["tags"].get("name"), eave=round(float(p10), 2), mid=round(float(p50), 2), ridge=round(float(p98), 2),
                             spread=round(float(spread), 2), rms=round(rms, 2), slope=round(slope, 1), form=form, roof_rgb=[round(float(x), 3) for x in col], cells=int(len(h)))
json.dump(out, open(H / "data" / "roofs.json", "w"), indent=0)
import collections; print(len(out), collections.Counter(v["form"] for v in out.values()))
for v in sorted(out.values(), key=lambda v: v["name"] or "~"):
    if v["name"]: print(f'{v["name"][:40]:40s} {v["form"]:7s} eave{v["eave"]:5.1f} ridge{v["ridge"]:5.1f} spread{v["spread"]:4.1f} rms{v["rms"]:4.1f} rgb{v["roof_rgb"]}')
# ortho crop of the NIC point (local E -650..650, N -500..450)
e0, e1, n0, n1 = -650, 650, -500, 450
crop = ORT[int((2000 - n1) * OS):int((2000 - n0) * OS), int((e0 + 2000) * OS):int((e1 + 2000) * OS)]
Image.fromarray(crop).save(H / "data" / "nic_ortho.png")
hs = N[2000 - n1:2000 - n0, e0 + 2000:e1 + 2000]; Image.fromarray((np.clip(hs / 30, 0, 1) * 255).astype(np.uint8)).save(H / "data" / "nic_ndsm.png")
