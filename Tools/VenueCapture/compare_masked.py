#!/usr/bin/env python3
"""Static-region (water-masked) A/A noise floor and candidate evaluator.

compare_aa.py counts animated sea pixels as drift. This tool builds a per-view
static mask from an A/A pair (stable pixels, not water, water judged by a
horizon + colour heuristic and by temporal difference), measures the A/A noise
floor on that region only, and judges a candidate run against that floor.

  noise     A1 A2 --output DIR   -> DIR/noise_floor.json, <view>_mask.png, <view>_heatmap.png
  evaluate  REF CAND --aa DIR --output DIR2 -> DIR2/evaluation.json, <view>_heatmap.png

numpy + Pillow only. Thresholds in DEFAULT_ACCEPT are PROPOSALS (see
Docs/Environment/SanDiego/aa-acceptance.md), not agreed acceptance criteria.
"""
import argparse
import json
import math
import re
import sys
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
import compare_aa  # noqa: E402  (sidecar matching logic is reused, not copied)

LUMA = np.array([0.2126, 0.7152, 0.0722])
NUMERIC_FIELDS = ("cameraPosition", "cameraRotation", "worldToCamera", "projection",
                  "actualSunElevation", "waterClarity", "waterSss")
# Extra sidecar fields the master plan section 11 requires to match (sky shown, exposure).
EXTRA_FIELDS = ("skyShown", "exposureMode", "requestedFixedEv100", "presetEv100")

DEFAULT_MASK = dict(tol=8, dilate=3, horizon_margin_px=4, water_blue_minus_red=6, min_coverage=0.02)
# PROPOSED A/A acceptance on the static region (an A/A pair passes if all hold).
DEFAULT_ACCEPT = dict(min_coverage=0.40, max_mae=0.5, max_p95=3.0, min_ssim=0.99,
                      max_abs_ev=0.005, max_edge_offset_px=0.10)
# Candidate is "significant" only above k * floor, and never below these absolute guards.
DEFAULT_EVAL = dict(k=2.0, min_mae=0.25, min_p95=2.0, min_one_minus_ssim=0.002,
                    min_abs_ev=0.01, min_edge_offset_px=0.25, min_frac_over=0.005)


# ---------------------------------------------------------------- sidecars
def sidecar_mismatches(a, b):
    """Field names that differ between two sidecars (compare_aa tolerances and field list)."""
    out = []
    for key in compare_aa.MATCH_FIELDS + EXTRA_FIELDS:
        va, vb = a.get(key), b.get(key)
        if key in NUMERIC_FIELDS and va is not None and vb is not None:
            na, nb = compare_aa.numeric_values(va), compare_aa.numeric_values(vb)
            if na.shape != nb.shape or not np.allclose(na, nb, atol=1e-4, rtol=0):
                out.append(key)
        elif isinstance(va, (int, float)) and isinstance(vb, (int, float)):
            if not math.isclose(float(va), float(vb), abs_tol=1e-4, rel_tol=0):
                out.append(key)
        elif va != vb:
            out.append(key)
    return out


def load_view(folder, stem):
    img, meta = Path(folder) / f"{stem}.png", Path(folder) / f"{stem}.json"
    for p in (img, meta):
        if not p.is_file():
            raise ValueError(f"missing capture file: {p}")
    return (np.asarray(Image.open(img).convert("RGB"), dtype=np.float64),
            json.loads(meta.read_text(encoding="utf-8")))


def natural_key(s):
    return [int(t) if t.isdigit() else t for t in re.split(r"(\d+)", s)]


def common_views(a_dir, b_dir):
    stems = lambda d: {p.stem for p in Path(d).glob("*.png") if p.with_suffix(".json").is_file()}
    return sorted(stems(a_dir) & stems(b_dir), key=natural_key)


# ---------------------------------------------------------------- geometry
def horizon_rows(meta, width, height):
    """Image row (float, per column) of the world-horizontal horizon, or None.

    Unity camera space looks down -z. A ray (cx,cy,cz) is on the horizon when
    its world-y is 0, i.e. dot(up_cam, ray) = 0 with up_cam = column 1 of the
    world-to-camera rotation. With a=cx/-cz, b=cy/-cz: b = (uz - ux*a)/uy.
    """
    w2c, proj = meta.get("worldToCamera"), meta.get("projection")
    if w2c is None or proj is None or len(w2c) != 16 or len(proj) != 16:
        return None
    ux, uy, uz = w2c[1], w2c[5], w2c[9]
    p11 = proj[5]
    p00 = p11 * height / width  # sidecar projection aspect has been inconsistent with the image; use image aspect
    if abs(uy) < 1e-3 or p00 == 0 or p11 == 0:
        return None
    xs = (np.arange(width) + 0.5) / width * 2 - 1
    b = (uz - ux * (xs / p00)) / uy
    ndc_y = p11 * b
    return (1 - ndc_y) / 2 * height


def dilate(mask, r):
    """Binary dilation with a (2r+1) square, numpy only."""
    if r <= 0:
        return mask.copy()
    h, w = mask.shape
    p = np.pad(mask, r)
    out = np.zeros_like(mask)
    for dy in range(2 * r + 1):
        for dx in range(2 * r + 1):
            out |= p[dy:dy + h, dx:dx + w]
    return out


def erode(mask, r):
    return ~dilate(~mask, r) if r > 0 else mask.copy()


def build_static_mask(ia, ib, meta, cfg=None):
    """Return (mask, parts). mask True = static land/sky pixel usable for the noise floor."""
    cfg = {**DEFAULT_MASK, **(cfg or {})}
    h, w = ia.shape[:2]
    unstable = np.max(np.abs(ia - ib), axis=2) > cfg["tol"]
    rows = horizon_rows(meta, w, h)
    if rows is None:
        below = np.zeros((h, w), bool)
    else:
        below = (np.arange(h)[:, None] + 0.5) > (rows[None, :] - cfg["horizon_margin_px"])
    m = (ia + ib) / 2
    water_colour = below & ((m[..., 2] - m[..., 0]) >= cfg["water_blue_minus_red"]) & (m[..., 2] >= m[..., 1])
    excluded = dilate(unstable | water_colour, cfg["dilate"])
    mask = ~excluded
    parts = dict(unstable=unstable, water_colour=water_colour, below_horizon=below, horizon_rows=rows)
    return mask, parts


# ---------------------------------------------------------------- metrics
def luma(img):
    return img @ LUMA


def box_mean(x, r):
    """Mean over a (2r+1)^2 window, valid region only (output shrinks by r each side, padded back with edge)."""
    k = 2 * r + 1
    c = np.cumsum(np.cumsum(np.pad(x, ((1, 0), (1, 0))), 0), 1)
    s = c[k:, k:] - c[:-k, k:] - c[k:, :-k] + c[:-k, :-k]
    return np.pad(s / (k * k), r, mode="edge")


def ssim_like(ya, yb, mask, r=3):
    """Mean SSIM (uniform 7x7 window) over pixels whose whole window lies in the mask."""
    c1, c2 = (0.01 * 255) ** 2, (0.03 * 255) ** 2
    ma, mb = box_mean(ya, r), box_mean(yb, r)
    va, vb = box_mean(ya * ya, r) - ma * ma, box_mean(yb * yb, r) - mb * mb
    cov = box_mean(ya * yb, r) - ma * mb
    s = ((2 * ma * mb + c1) * (2 * cov + c2)) / ((ma * ma + mb * mb + c1) * (va + vb + c2))
    inner = erode(mask, r)
    inner[:r], inner[-r:], inner[:, :r], inner[:, -r:] = False, False, False, False
    return float(s[inner].mean()) if inner.any() else None


def sobel_mag(y):
    p = np.pad(y, 1, mode="edge")
    gx = (p[:-2, 2:] + 2 * p[1:-1, 2:] + p[2:, 2:]) - (p[:-2, :-2] + 2 * p[1:-1, :-2] + p[2:, :-2])
    gy = (p[2:, :-2] + 2 * p[2:, 1:-1] + p[2:, 2:]) - (p[:-2, :-2] + 2 * p[:-2, 1:-1] + p[:-2, 2:])
    return np.hypot(gx, gy)


def edge_offset(ya, yb, mask, radius=4, min_edge_px=200):
    """Edge-overlay offset: shift of B's edge map that best matches A's, inside the mask.

    Returns dict(dx, dy, magnitude_px, edge_pixels); values None if too few edges.
    Sub-pixel by a parabola through the three scores on each axis.
    """
    ea, eb = sobel_mag(ya), sobel_mag(yb)
    inner = erode(mask, radius + 1)
    inner[:radius + 1], inner[-radius - 1:], inner[:, :radius + 1], inner[:, -radius - 1:] = False, False, False, False
    thr = max(20.0, np.percentile(ea[inner], 90)) if inner.any() else 1e9
    n = int((inner & (ea > thr)).sum())
    if n < min_edge_px:
        return dict(dx=None, dy=None, magnitude_px=None, edge_pixels=n)
    wgt = (inner & ((ea > thr) | (eb > thr))).astype(float)
    ys, xs = np.nonzero(wgt)
    n_r = radius
    y0, y1 = max(ys.min() - n_r, 0), min(ys.max() + n_r + 1, wgt.shape[0])  # crop: shifts only matter near edges
    x0, x1 = max(xs.min() - n_r, 0), min(xs.max() + n_r + 1, wgt.shape[1])
    ea, eb, wgt = ea[y0:y1, x0:x1], eb[y0:y1, x0:x1], wgt[y0:y1, x0:x1]
    ref = ea * wgt
    score = np.full((2 * n_r + 1, 2 * n_r + 1), -np.inf)
    for dy in range(-n_r, n_r + 1):
        for dx in range(-n_r, n_r + 1):
            sh = np.roll(np.roll(eb, dy, 0), dx, 1) * wgt  # B moved by (dx,dy)
            score[dy + n_r, dx + n_r] = -np.sum((ref - sh) ** 2)
    iy, ix = np.unravel_index(np.argmax(score), score.shape)

    def sub(sm, s0, sp):
        den = sm - 2 * s0 + sp
        return 0.0 if den == 0 or not np.isfinite(den) else float(np.clip(0.5 * (sm - sp) / den, -0.5, 0.5))

    ox = sub(score[iy, ix - 1], score[iy, ix], score[iy, ix + 1]) if 0 < ix < 2 * n_r else 0.0
    oy = sub(score[iy - 1, ix], score[iy, ix], score[iy + 1, ix]) if 0 < iy < 2 * n_r else 0.0
    # B must move by +shift to match A, so the offset of B relative to A is -(shift).
    dx, dy = -(ix - n_r + ox), -(iy - n_r + oy)
    return dict(dx=float(dx), dy=float(dy), magnitude_px=float(math.hypot(dx, dy)), edge_pixels=n)


def static_metrics(ia, ib, mask, tol=8):
    """All noise metrics of image B relative to image A over mask only."""
    cov = float(mask.mean())
    if not mask.any():
        return dict(coverage=cov, mae_rgb=None, p95_abs_rgb=None, p99_abs_rgb=None, frac_over_tol=None,
                    psnr_db=None, ssim=None, luma_a=None, luma_b=None, ev_drift=None, edge_offset=None)
    d = np.abs(ia - ib)[mask]
    mse = float(np.mean((ia - ib)[mask] ** 2))
    ya, yb = luma(ia), luma(ib)
    la, lb = float(ya[mask].mean()), float(yb[mask].mean())
    return dict(coverage=cov, mae_rgb=float(d.mean()), p95_abs_rgb=float(np.percentile(d, 95)),
                p99_abs_rgb=float(np.percentile(d, 99)),
                frac_over_tol=float(np.mean(np.max(np.abs(ia - ib), axis=2)[mask] > tol)),
                psnr_db=float(10 * math.log10(255 ** 2 / mse)) if mse > 0 else None,  # None = identical
                ssim=ssim_like(ya, yb, mask), luma_a=la, luma_b=lb,
                ev_drift=float(math.log2(lb / la)) if la > 0 and lb > 0 else None,
                edge_offset=edge_offset(ya, yb, mask))


# ---------------------------------------------------------------- heatmap
def heat_colour(t):
    """0..1 -> RGB (black, blue, cyan, yellow, red) piecewise ramp."""
    stops = np.array([[0, 0, 0], [30, 30, 200], [0, 200, 220], [250, 220, 0], [255, 40, 0]], float)
    x = np.clip(t, 0, 1) * (len(stops) - 1)
    i = np.minimum(x.astype(int), len(stops) - 2)
    f = (x - i)[..., None]
    return stops[i] * (1 - f) + stops[i + 1] * f


def write_heatmap(path, ia, ib, mask, full_scale=32.0):
    """Static region: |diff| heat (0..full_scale levels). Excluded region: dim grey of A. Stored 8-bit."""
    d = np.max(np.abs(ia - ib), axis=2)
    out = heat_colour(d / full_scale)
    grey = luma(ia)[..., None] * 0.35 + 20
    out = np.where(mask[..., None], out, np.repeat(grey, 3, axis=2))
    Image.fromarray(out.astype(np.uint8)).save(path)


# ---------------------------------------------------------------- noise run
def accept_check(m, cfg):
    """List of failed A/A acceptance checks for one view's metrics (empty = pass)."""
    fails = []
    if m["coverage"] < cfg["min_coverage"] or m["mae_rgb"] is None:
        return [f"coverage {m['coverage']:.3f} < {cfg['min_coverage']}"]
    if m["mae_rgb"] > cfg["max_mae"]: fails.append("mae")
    if m["p95_abs_rgb"] > cfg["max_p95"]: fails.append("p95")
    if m["ssim"] is not None and m["ssim"] < cfg["min_ssim"]: fails.append("ssim")
    if m["ev_drift"] is not None and abs(m["ev_drift"]) > cfg["max_abs_ev"]: fails.append("ev")
    eo = m["edge_offset"]["magnitude_px"]
    if eo is not None and eo > cfg["max_edge_offset_px"]: fails.append("edge_offset")
    return fails


def run_noise(run_a, run_b, out_dir, views=None, mask_cfg=None, accept_cfg=None, write_images=True):
    out_dir = Path(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    accept_cfg = {**DEFAULT_ACCEPT, **(accept_cfg or {})}
    mcfg = {**DEFAULT_MASK, **(mask_cfg or {})}
    results, excluded = [], []
    for stem in (views or common_views(run_a, run_b)):
        ia, ma = load_view(run_a, stem)
        ib, mb = load_view(run_b, stem)
        mism = sidecar_mismatches(ma, mb)
        if mism or ia.shape != ib.shape:
            excluded.append(dict(view=stem, reason="sidecar mismatch: " + ", ".join(mism) if mism else "image dimension mismatch"))
            continue
        mask, parts = build_static_mask(ia, ib, ma, mcfg)
        m = static_metrics(ia, ib, mask, mcfg["tol"])
        fails = accept_check(m, accept_cfg)
        results.append(dict(view=stem, **m, horizon_row_centre=None if parts["horizon_rows"] is None else float(parts["horizon_rows"][ia.shape[1] // 2]),
                            unstable_fraction=float(parts["unstable"].mean()),
                            water_colour_fraction=float(parts["water_colour"].mean()),
                            accept_pass=not fails, accept_fails=fails))
        if write_images:
            Image.fromarray((mask * 255).astype(np.uint8)).save(out_dir / f"{stem}_mask.png")
            write_heatmap(out_dir / f"{stem}_heatmap.png", ia, ib, mask)
    rep = dict(comparison="A/A static-region noise floor", run_a=str(Path(run_a).resolve()), run_b=str(Path(run_b).resolve()),
               excluded_views=excluded, mask_config=mcfg, accept_config_PROPOSED=accept_cfg, summary=summarise(results), views=results,
               notes=["Floor is measured on pixels selected as stable in this same pair, so it is an optimistic floor (selection bias); "
                      "the candidate is compared on the identical mask, which is the intended like-for-like."])
    (out_dir / "noise_floor.json").write_text(json.dumps(rep, indent=2) + "\n", encoding="utf-8")
    return rep


def summarise(results):
    def stat(key, f=lambda v: v):
        v = [f(r[key]) for r in results if r.get(key) is not None]
        return None if not v else dict(min=float(min(v)), median=float(np.median(v)), max=float(max(v)))
    return dict(views=len(results), views_pass=sum(r["accept_pass"] for r in results),
                coverage=stat("coverage"), mae_rgb=stat("mae_rgb"), p95_abs_rgb=stat("p95_abs_rgb"),
                ssim=stat("ssim"), abs_ev_drift=stat("ev_drift", abs),
                edge_offset_px=stat("edge_offset", lambda e: e["magnitude_px"]) if all(r["edge_offset"] for r in results) else None)


# ---------------------------------------------------------------- evaluation
def thresholds(floor, cfg):
    k = cfg["k"]
    eo = (floor["edge_offset"] or {}).get("magnitude_px") or 0.0
    return dict(mae_rgb=max(k * (floor["mae_rgb"] or 0), cfg["min_mae"]),
                p95_abs_rgb=max(k * (floor["p95_abs_rgb"] or 0), cfg["min_p95"]),
                one_minus_ssim=max(k * (1 - (floor["ssim"] if floor["ssim"] is not None else 1)), cfg["min_one_minus_ssim"]),
                abs_ev_drift=max(k * abs(floor["ev_drift"] or 0), cfg["min_abs_ev"]),
                edge_offset_px=max(k * eo, cfg["min_edge_offset_px"]),
                frac_over_tol=max(k * (floor["frac_over_tol"] or 0), cfg["min_frac_over"]))


def judge(m, thr):
    """Metrics of a candidate vs thresholds -> list of exceeded metrics."""
    ex = []
    if m["mae_rgb"] > thr["mae_rgb"]: ex.append("mae_rgb")
    if m["p95_abs_rgb"] > thr["p95_abs_rgb"]: ex.append("p95_abs_rgb")
    if m["ssim"] is not None and 1 - m["ssim"] > thr["one_minus_ssim"]: ex.append("ssim")
    if m["ev_drift"] is not None and abs(m["ev_drift"]) > thr["abs_ev_drift"]: ex.append("ev_drift")
    eo = m["edge_offset"]["magnitude_px"]
    if eo is not None and eo > thr["edge_offset_px"]: ex.append("edge_offset")
    if m["frac_over_tol"] > thr["frac_over_tol"]: ex.append("frac_over_tol")
    return ex


def run_evaluate(reference, candidate, aa_dir, out_dir, views=None, eval_cfg=None, expect="unchanged", write_images=True):
    """Compare candidate to reference on the A/A static mask.

    verdict per view: within_noise | significant_change | invalid (sidecar/size/mask problem).
    Differences below k * noise floor are never reported as changes (or wins).
    expect='unchanged' -> overall pass needs no significant_change; 'any' -> only validity is enforced.
    """
    aa_dir, out_dir = Path(aa_dir), Path(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    cfg = {**DEFAULT_EVAL, **(eval_cfg or {})}
    floor = json.loads((aa_dir / "noise_floor.json").read_text(encoding="utf-8"))
    floors = {v["view"]: v for v in floor["views"]}
    results = []
    for stem in (views or [s for s in common_views(reference, candidate) if s in floors]):
        entry = dict(view=stem)
        try:
            if stem not in floors:
                raise ValueError("no A/A noise floor for this view")
            ia, ma = load_view(reference, stem)
            ic, mc = load_view(candidate, stem)
            mism = sidecar_mismatches(ma, mc)
            if mism:
                raise ValueError("sidecar mismatch: " + ", ".join(mism))
            if ia.shape != ic.shape:
                raise ValueError("image dimension mismatch")
            mp = aa_dir / f"{stem}_mask.png"
            mask = np.asarray(Image.open(mp)) > 127
            if mask.shape != ia.shape[:2]:
                raise ValueError("mask size differs from image")
            fl = floors[stem]
            m = static_metrics(ia, ic, mask, floor["mask_config"]["tol"])
            if m["mae_rgb"] is None or m["coverage"] < floor["mask_config"]["min_coverage"]:
                raise ValueError(f"insufficient static region ({m['coverage']:.3f})")
            thr = thresholds(fl, cfg)
            ex = judge(m, thr)
            entry.update(verdict="significant_change" if ex else "within_noise", exceeded=ex, metrics=m, floor=dict(
                mae_rgb=fl["mae_rgb"], p95_abs_rgb=fl["p95_abs_rgb"], ssim=fl["ssim"], ev_drift=fl["ev_drift"],
                frac_over_tol=fl["frac_over_tol"], edge_offset_px=(fl["edge_offset"] or {}).get("magnitude_px")), thresholds=thr)
            if write_images:
                write_heatmap(out_dir / f"{stem}_heatmap.png", ia, ic, mask)
        except ValueError as e:
            entry.update(verdict="invalid", reason=str(e))
        results.append(entry)
    n_sig = sum(r["verdict"] == "significant_change" for r in results)
    n_inv = sum(r["verdict"] == "invalid" for r in results)
    ok = n_inv == 0 and bool(results) and (expect == "any" or n_sig == 0)
    rep = dict(comparison="candidate vs reference on A/A static mask", reference=str(Path(reference).resolve()),
               candidate=str(Path(candidate).resolve()), aa_dir=str(aa_dir.resolve()), expect=expect, eval_config=cfg,
               pass_=ok, counts=dict(views=len(results), within_noise=sum(r["verdict"] == "within_noise" for r in results),
                                     significant_change=n_sig, invalid=n_inv),
               note="within_noise views must not be claimed as improvements; significant_change shows a change beyond the A/A floor, "
                    "not whether it is better. Water and other unstable regions are outside the mask and are not assessed.",
               views=results)
    (out_dir / "evaluation.json").write_text(json.dumps(rep, indent=2) + "\n", encoding="utf-8")
    return rep


# ---------------------------------------------------------------- CLI
def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    n = sub.add_parser("noise", help="measure the A/A static-region noise floor")
    n.add_argument("run_a", type=Path); n.add_argument("run_b", type=Path)
    n.add_argument("--output", type=Path, required=True)
    n.add_argument("--views", default="", help="comma list of stems; default all common")
    n.add_argument("--tol", type=int, default=DEFAULT_MASK["tol"])
    n.add_argument("--dilate", type=int, default=DEFAULT_MASK["dilate"])
    e = sub.add_parser("evaluate", help="judge a candidate run against the A/A noise floor")
    e.add_argument("reference", type=Path, help="the A run used as reference (e.g. A-ranges-3)")
    e.add_argument("candidate", type=Path)
    e.add_argument("--aa", type=Path, required=True, help="output folder of the noise command")
    e.add_argument("--output", type=Path, required=True)
    e.add_argument("--views", default="")
    e.add_argument("--expect", choices=("unchanged", "any"), default="unchanged")
    e.add_argument("--k", type=float, default=DEFAULT_EVAL["k"])
    a = ap.parse_args(argv)
    views = [v.strip() for v in a.views.split(",") if v.strip()] or None
    if a.cmd == "noise":
        rep = run_noise(a.run_a, a.run_b, a.output, views, dict(tol=a.tol, dilate=a.dilate))
        s = rep["summary"]
        for r in rep["views"]:
            eo = r["edge_offset"]["magnitude_px"]
            print(f"{r['view']}: cov={100*r['coverage']:.1f}% MAE={r['mae_rgb']:.3f} p95={r['p95_abs_rgb']:.1f} "
                  f"SSIM={r['ssim'] if r['ssim'] is None else round(r['ssim'], 4)} EV={r['ev_drift']:+.4f} "
                  f"edge={'n/a' if eo is None else f'{eo:.2f}px'} {'PASS' if r['accept_pass'] else 'FAIL ' + ','.join(r['accept_fails'])}")
        for x in rep["excluded_views"]:
            print(f"{x['view']}: EXCLUDED ({x['reason']})")
        print(f"summary: {s['views_pass']}/{s['views']} pass (proposed thresholds); report {a.output / 'noise_floor.json'}")
        return 0
    rep = run_evaluate(a.reference, a.candidate, a.aa, a.output, views, dict(k=a.k), a.expect)
    for r in rep["views"]:
        print(f"{r['view']}: {r['verdict']}" + (f" ({','.join(r['exceeded'])})" if r.get("exceeded") else "") + (f" [{r['reason']}]" if r.get("reason") else ""))
    print(f"{'PASS' if rep['pass_'] else 'FAIL'}: {rep['counts']}; report {a.output / 'evaluation.json'}")
    return 0 if rep["pass_"] else 1


if __name__ == "__main__":
    sys.exit(main())
