# Photo overlay gate: compares the Hull's side silhouette against hand-traced reference photos.
#   python -I profile_gate.py <profile.json from profile_dump.py> <out_dir> <trace.json> [<trace.json> ...]
# Each trace (refs/profile_trace_*.json) holds photo pixels for the deck edge (sheer) and keel line plus four anchors.
# The photo is mapped to hull metres: horizontal from transom_foot -> keel_ref (flat aft bottom), scale from the
# hull length (transom top, the aft-most point of the raked transom -> bow deck tip), x measured back from the bow tip,
# height from the model's keel at keel_ref. Every traced point is
# then compared to the model's silhouette at the same x. Fails (exit 1) if any point is off by more than the trace's
# tolerance_m. Writes <out_dir>/<trace>_overlay.png: the model profile drawn over the photo (if the photo is on disk)
# and over a plain plot, with each traced point coloured by its error.
import json, math, os, sys

import numpy as np
from PIL import Image, ImageDraw

prof_path, out_dir, traces = sys.argv[1], sys.argv[2], sys.argv[3:]
os.makedirs(out_dir, exist_ok=True)
P = json.load(open(prof_path))
px, ptop, pbot = (np.array(P[k]) for k in ("x", "top", "bottom"))
root = os.getcwd()


def frame(T):
    A = {k: np.array(v, float) for k, v in T["anchors"].items()}
    if T.get("horizontal_from") == "sheer":
        # Transom foot not visible: horizontal is the transom-top -> bow-tip deck line turned down by the model's sheer
        # rise (the pitch fit below then corrects it within +-max_pitch_deg). Height datum: the model deck at the bow tip.
        u = A["bow_tip"] - A["transom_top"]; u /= np.linalg.norm(u)
        r = math.atan2(float(ptop[-1] - ptop[0]), float(px[-1] - px[0]))
        u = np.array([u[0] * math.cos(r) - u[1] * math.sin(r), u[0] * math.sin(r) + u[1] * math.cos(r)])
        ref, line = A["bow_tip"], ptop
    else:
        u = A["keel_ref"] - A["transom_foot"]; u /= np.linalg.norm(u)
        ref, line = A["keel_ref"], pbot                  # model keel at keel_ref sets the height datum
    if u[0] < 0: u = -u
    n = np.array([u[1], -u[0]])                       # image y grows down: n points up in the photo
    if n[1] > 0: n = -n
    loa_px = float((A["bow_tip"] - A["transom_top"]) @ u)  # raked transom: its top is the aft-most point
    s = T["loa"] / loa_px
    xr = min(P["x1"] - s * float((A["bow_tip"] - ref) @ u), px[-1])
    zr = float(np.interp(xr, px, line))
    def to_m(p):
        d = np.array(p, float) - ref
        return xr + s * float(d @ u), zr + s * float(d @ n)
    def to_px(x, z):
        return ref + ((x - xr) / s) * u + ((z - zr) / s) * n
    return to_m, to_px, s


fails = []
report = {}
for tp in traces:
    T = json.load(open(tp)); name = os.path.splitext(os.path.basename(tp))[0]
    tol = float(T.get("tolerance_m", 0.06))
    to_m, to_px, s = frame(T)
    unc = {k: [list(p) for p in v] for k, v in T.get("uncertain", {}).items() if k in ("sheer", "keel")}
    pts = []
    for kind, model in (("sheer", ptop), ("keel", pbot)):
        for p in T[kind]:
            x, z = to_m(p)
            pts.append((kind, p, x, z, float(np.interp(x, px, model)), list(p) in unc.get(kind, [])))
    # The photo's pitch and height are unknown (the boat is sailing): fit z_photo' = z_photo + a + b*x to the model
    # over the certain points, so only the shape difference is judged. b is reported as the photo's pitch and is held
    # within +-max_pitch_deg of the trace's own horizontal (3 deg by default).
    X = np.array([[1.0, q[2]] for q in pts if not q[5]]); Y = np.array([q[4] - q[3] for q in pts if not q[5]])
    a, b = np.linalg.lstsq(X, Y, rcond=None)[0]
    bmax = math.tan(math.radians(float(T.get("max_pitch_deg", 3.0))))   # a free pitch would hide rocker errors
    if abs(b) > bmax: b = math.copysign(bmax, b); a = float(np.mean(Y - b * X[:, 1]))
    rows = []
    for kind, p, x, z, zm, u in pts:
        z = z + a + b * x; t = tol * (2 if u else 1)
        rows.append({"line": kind, "px": p, "x": round(x, 3), "photo_z": round(z, 3), "model_z": round(zm, 3),
                     "err": round(zm - z, 3), "tol": t, "uncertain": bool(u), "ok": bool(abs(zm - z) <= t)})
    fit = {"offset_m": round(float(a), 3), "pitch_deg": round(math.degrees(math.atan(b)), 2)}
    def to_px_fit(x, z): return to_px(x, z - a - b * x)
    bad = [r for r in rows if not r["ok"]]
    worst = max(rows, key=lambda r: abs(r["err"]))
    report[name] = {"tolerance_m": tol, "m_per_px": round(s, 5), "photo_fit": fit, "worst": worst, "points": rows}
    for r in bad:
        fails.append(f"{name}: {r['line']} at x={r['x']:+.2f} m: model {r['model_z']:+.3f} vs photo {r['photo_z']:+.3f} "
                     f"({'too high' if r['err'] > 0 else 'too low'} by {abs(r['err']):.3f} m)")

    # Overlay 1: model silhouette projected onto the photo.
    photo = os.path.join(root, T["photo"])
    panels = []
    if os.path.isfile(photo):
        im = Image.open(photo).convert("RGB"); d = ImageDraw.Draw(im)
        for line in (ptop, pbot):
            d.line([tuple(to_px_fit(x, z)) for x, z in zip(px, line)], fill=(255, 0, 255), width=2)
        for r in rows:
            c = (0, 255, 0) if r["ok"] else (255, 40, 40); q = r["px"]
            d.ellipse([q[0] - 4, q[1] - 4, q[0] + 4, q[1] + 4], outline=c, width=2)
        box = np.array([to_px_fit(x, z) for x, z in zip(px, ptop)] + [to_px_fit(x, z) for x, z in zip(px, pbot)])
        lo, hi = box.min(0) - 60, box.max(0) + 60
        crop = im.crop((int(max(lo[0], 0)), int(max(lo[1], 0)), int(min(hi[0], im.width)), int(min(hi[1], im.height))))
        panels.append(crop.resize((1400, int(crop.height * 1400 / crop.width))))
    # Overlay 2: plain side plot in metres (vertical x2 so differences show).
    W, H, k, vz = 1400, 420, 1400 / 6.2, 2.0
    pl = Image.new("RGB", (W, H), (30, 32, 38)); d = ImageDraw.Draw(pl)
    X = lambda x: (x + 3.1) * k; Z = lambda z: H - 60 - (z + 0.2) * k * vz
    for line in (ptop, pbot):
        d.line([(X(x), Z(z)) for x, z in zip(px, line)], fill=(200, 200, 210), width=2)
    for kind in ("sheer", "keel"):
        q = [r for r in rows if r["line"] == kind]
        d.line([(X(r["x"]), Z(r["photo_z"])) for r in q], fill=(255, 0, 255), width=1)
        for r in q:
            c = (0, 255, 0) if r["ok"] else (255, 40, 40)
            d.ellipse([X(r["x"]) - 4, Z(r["photo_z"]) - 4, X(r["x"]) + 4, Z(r["photo_z"]) + 4], outline=c, width=2)
    d.text((10, 8), f"{name}: grey = model silhouette, magenta = photo trace (green ok, red > {tol:.2f} m). Vertical x{vz:g}.", fill=(255, 255, 255))
    d.text((10, 40), f"photo fit: pitch {fit['pitch_deg']:+.2f} deg, offset {fit['offset_m']:+.3f} m (uncertain points: double tolerance, not fitted)", fill=(255, 255, 255))
    d.text((10, 24), f"worst {worst['line']} x={worst['x']:+.2f}: {worst['err']:+.3f} m", fill=(255, 255, 255))
    panels.append(pl)
    sheet = Image.new("RGB", (W, sum(p.height for p in panels)), (0, 0, 0)); y = 0
    for p in panels: sheet.paste(p, (0, y)); y += p.height
    sheet.save(os.path.join(out_dir, f"{name}_overlay.png"))

json.dump(report, open(os.path.join(out_dir, "profile_gate.json"), "w"), indent=1)
for n, r in report.items():
    w = r["worst"]; print(f"@@PROFILE {n}: photo pitch {r['photo_fit']['pitch_deg']:+.2f} deg; worst {w['line']} x={w['x']:+.2f} err {w['err']:+.3f} m (tol {r['tolerance_m']})")
for f in fails: print("@@PROFILE FAIL", f)
print("@@PROFILE", "FAIL" if fails else "PASS", len(fails))
sys.exit(1 if fails else 0)
