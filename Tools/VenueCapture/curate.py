#!/usr/bin/env python3
"""Image curation scoring (blur, clipping, near-duplicate) with a rejection list, and mask polarity checks.

Plan 6.1 step 1 / section 5: score, then a human inspects the rejection list. Nothing is deleted or moved.
"""
from __future__ import annotations

import argparse
import csv
import json
from pathlib import Path

import numpy as np
from PIL import Image

IMAGE_EXT = {".png", ".jpg", ".jpeg", ".tif", ".tiff", ".bmp"}
DEFAULTS = {"min_laplacian_var": 20.0,      # below => blurry (scale dependent: tune per sequence at solve resolution)
            "max_clip_fraction": 0.02,      # fraction of luma pixels at <=low or >=high
            "clip_low": 2, "clip_high": 253,
            "max_phash_distance": 4}        # Hamming distance (of 64) at or below => near duplicate


def load_gray(path):
    return np.asarray(Image.open(path).convert("L"), dtype=np.float64)


def laplacian_variance(gray):
    """Variance of the 4-neighbour Laplacian on the interior (no border padding)."""
    g = np.asarray(gray, dtype=np.float64)
    if g.shape[0] < 3 or g.shape[1] < 3:
        return 0.0
    lap = g[:-2, 1:-1] + g[2:, 1:-1] + g[1:-1, :-2] + g[1:-1, 2:] - 4.0 * g[1:-1, 1:-1]
    return float(lap.var())


def clip_fraction(gray, low=DEFAULTS["clip_low"], high=DEFAULTS["clip_high"]):
    g = np.asarray(gray)
    return float(((g <= low) | (g >= high)).mean())


def _dct_matrix(n):
    k = np.arange(n)[:, None]
    i = np.arange(n)[None, :]
    m = np.cos(np.pi * (2 * i + 1) * k / (2 * n))
    m[0] *= 1 / np.sqrt(2)
    return m * np.sqrt(2 / n)


_D32 = _dct_matrix(32)


def phash(gray_or_path):
    """64-bit perceptual hash (DCT of a 32x32 resize, low 8x8 coefficients vs their median) as a Python int."""
    if isinstance(gray_or_path, (str, Path)):
        im = Image.open(gray_or_path).convert("L")
    else:
        im = Image.fromarray(np.clip(np.asarray(gray_or_path), 0, 255).astype(np.uint8), "L")
    a = np.asarray(im.resize((32, 32), Image.BILINEAR), dtype=np.float64)
    low = (_D32 @ a @ _D32.T)[:8, :8].ravel()
    bits = low > np.median(low[1:])  # exclude DC from the median
    h = 0
    for b in bits:
        h = (h << 1) | int(b)
    return h


def hamming(a, b):
    return bin(a ^ b).count("1")


def score_image(path):
    g = load_gray(path)
    return {"laplacian_var": laplacian_variance(g), "clip_fraction": clip_fraction(g), "phash": phash(g)}


def curate(paths, thresholds=None):
    """Score images (in the given order) and return {'scores': [...], 'rejected': [...], 'kept': [...]}.

    Near-duplicates: later images within max_phash_distance of an already KEPT image are rejected, so the
    first of a cluster survives. Blurry/clipped images never act as the cluster representative.
    """
    t = dict(DEFAULTS, **(thresholds or {}))
    scores, rejected, kept, kept_hashes = [], [], [], []
    for p in paths:
        p = Path(p)
        s = score_image(p)
        reasons = []
        if s["laplacian_var"] < t["min_laplacian_var"]:
            reasons.append(f"blur:laplacian_var={s['laplacian_var']:.2f}<{t['min_laplacian_var']}")
        if s["clip_fraction"] > t["max_clip_fraction"]:
            reasons.append(f"clipping:fraction={s['clip_fraction']:.4f}>{t['max_clip_fraction']}")
        if not reasons:
            for kp, kh in kept_hashes:
                d = hamming(s["phash"], kh)
                if d <= t["max_phash_distance"]:
                    reasons.append(f"near_duplicate:of={kp.name}:hamming={d}")
                    break
        entry = {"image": p.name, "path": str(p), **s, "phash": f"{s['phash']:016x}"}
        scores.append(entry)
        if reasons:
            rejected.append({"image": p.name, "reasons": reasons})
        else:
            kept.append(p.name)
            kept_hashes.append((p, s["phash"]))
    return {"thresholds": t, "scores": scores, "rejected": rejected, "kept": kept}


def write_rejections(result, out_json, out_csv=None):
    out_json = Path(out_json)
    out_json.parent.mkdir(parents=True, exist_ok=True)
    out_json.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    if out_csv:
        with Path(out_csv).open("w", newline="", encoding="utf-8") as f:
            w = csv.writer(f)
            w.writerow(["image", "reasons"])
            for r in result["rejected"]:
                w.writerow([r["image"], "; ".join(r["reasons"])])


def list_images(folder):
    return sorted(p for p in Path(folder).iterdir() if p.suffix.lower() in IMAGE_EXT)


# ---------------------------------------------------------------- mask polarity
# What each consumer expects. WHITE_VALID means white (255) keeps pixels. Verify against the actual tool
# version before trusting this table; the checker below tests files against a declared convention.
MASK_CONVENTIONS = {
    "pose": "white_valid",            # COLMAP --ImageReader.mask_path: black pixels are ignored by feature extraction
    "training": "white_valid",        # this pipeline's convention for splat-training loss masks
    "bake": "white_valid",            # this pipeline's convention for projection-bake masks
    "fixture_excluded": "white_invalid",  # venue_capture.py *_excluded.png: white = water / excluded
}


def load_mask(path, threshold=128):
    """Return a boolean array, True where the mask is white (>= threshold)."""
    return np.asarray(Image.open(path).convert("L")) >= threshold


def binary_fraction(path):
    a = np.asarray(Image.open(path).convert("L"))
    return float(((a == 0) | (a == 255)).mean())


def check_mask(path, expected, valid_probes=(), invalid_probes=(), min_binary=0.99, size=None):
    """Check one mask against an expected polarity ('white_valid' | 'white_invalid').

    Probes are (x, y) integer pixel indices with known ground truth. At least one probe is required for a
    polarity verdict, because a mask's content alone cannot say which colour means valid. Returns a dict
    with 'ok' and a list of 'problems'.
    """
    if expected not in ("white_valid", "white_invalid"):
        raise ValueError("expected must be white_valid or white_invalid")
    white = load_mask(path)
    problems = []
    if size is not None and (white.shape[1], white.shape[0]) != tuple(size):
        problems.append(f"size {white.shape[1]}x{white.shape[0]} != {size[0]}x{size[1]}")
    bf = binary_fraction(path)
    if bf < min_binary:
        problems.append(f"not binary: only {bf:.3f} of pixels are 0/255 (soft edges or JPEG artefacts)")
    frac = float(white.mean())
    if frac in (0.0, 1.0):
        problems.append("mask is a single value; it excludes nothing or everything")
    if not (valid_probes or invalid_probes):
        problems.append("no probes supplied; polarity unverified")
    valid_white = expected == "white_valid"
    # a probe is "wrong" if its pixel colour contradicts the expected polarity
    bad_v = [p for p in valid_probes if bool(white[p[1], p[0]]) != valid_white]
    bad_i = [p for p in invalid_probes if bool(white[p[1], p[0]]) == valid_white]
    if bad_v or bad_i:
        problems.append(f"polarity inverted vs {expected}: valid probes wrong {bad_v}, invalid probes wrong {bad_i}")
    return {"path": str(path), "expected": expected, "white_fraction": frac, "binary_fraction": bf,
            "ok": not problems, "problems": problems}


def infer_polarity(path, valid_probes=(), invalid_probes=()):
    """'white_valid' | 'white_invalid' | 'ambiguous' from probes with known ground truth."""
    white = load_mask(path)
    votes = [bool(white[y, x]) for x, y in valid_probes] + [not bool(white[y, x]) for x, y in invalid_probes]
    if not votes:
        return "ambiguous"
    if all(votes):
        return "white_valid"
    if not any(votes):
        return "white_invalid"
    return "ambiguous"


def to_valid(path, polarity):
    """Boolean validity array (True = usable pixel) given the mask's polarity."""
    white = load_mask(path)
    return white if polarity == "white_valid" else ~white


def convert_polarity(src, dst, from_polarity, to_polarity):
    """Write a binary 0/255 mask converted between polarities (a no-op copy if they match)."""
    valid = to_valid(src, from_polarity)
    out = valid if to_polarity == "white_valid" else ~valid
    Image.fromarray((out * 255).astype(np.uint8), "L").save(dst)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("folder")
    ap.add_argument("--out", default="rejections.json")
    ap.add_argument("--csv")
    ap.add_argument("--min-laplacian", type=float)
    ap.add_argument("--max-clip", type=float)
    ap.add_argument("--max-hamming", type=int)
    a = ap.parse_args(argv)
    th = {}
    if a.min_laplacian is not None: th["min_laplacian_var"] = a.min_laplacian
    if a.max_clip is not None: th["max_clip_fraction"] = a.max_clip
    if a.max_hamming is not None: th["max_phash_distance"] = a.max_hamming
    res = curate(list_images(a.folder), th)
    write_rejections(res, a.out, a.csv)
    print(f"kept {len(res['kept'])}, rejected {len(res['rejected'])} -> {a.out} (inspect before discarding anything)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
