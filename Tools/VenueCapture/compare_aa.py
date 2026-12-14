#!/usr/bin/env python3
"""Compare matched Unity A/A image folders and their ShotTool sidecars."""
import argparse
import json
import math
from pathlib import Path

import numpy as np
from PIL import Image


MATCH_FIELDS = ("venue", "requestedSun", "requestedTimes", "requestedSky", "width", "height", "warmRenders", "fieldOfView", "cameraPosition", "cameraRotation", "worldToCamera", "projection", "skyPreset", "profile", "climate", "actualSunElevation", "waterClarity", "waterSss")


def numeric_values(value):
    if isinstance(value, dict):
        return np.asarray([value[k] for k in sorted(value)], dtype=float)
    return np.asarray(value, dtype=float)


def load_pair(a_dir, b_dir, stem):
    image_a, image_b = a_dir / f"{stem}.png", b_dir / f"{stem}.png"
    meta_a, meta_b = a_dir / f"{stem}.json", b_dir / f"{stem}.json"
    for p in (image_a, image_b, meta_a, meta_b):
        if not p.is_file():
            raise ValueError(f"missing matched capture file: {p}")
    a, b = json.loads(meta_a.read_text()), json.loads(meta_b.read_text())
    mismatches = []
    for key in MATCH_FIELDS:
        va, vb = a.get(key), b.get(key)
        if key in ("cameraPosition", "cameraRotation", "worldToCamera", "projection", "actualSunElevation", "waterClarity", "waterSss") and va is not None and vb is not None:
            na, nb = numeric_values(va), numeric_values(vb)
            if na.shape != nb.shape or not np.allclose(na, nb, atol=1e-4, rtol=0):
                mismatches.append(key)
        elif isinstance(va, (int, float)) and isinstance(vb, (int, float)):
            if not math.isclose(float(va), float(vb), abs_tol=1e-4, rel_tol=0):
                mismatches.append(key)
        elif va != vb:
            mismatches.append(key)
    if mismatches:
        raise ValueError(f"capture metadata mismatch for {stem}: {', '.join(mismatches)}")
    ia = np.asarray(Image.open(image_a).convert("RGB"), dtype=np.int16)
    ib = np.asarray(Image.open(image_b).convert("RGB"), dtype=np.int16)
    if ia.shape != ib.shape:
        raise ValueError(f"image dimension mismatch for {stem}: {ia.shape} vs {ib.shape}")
    d = np.abs(ia - ib)
    # Rec. 709 luma on display-encoded pixel values, used only as an A/A drift indicator.
    weights = np.array([0.2126, 0.7152, 0.0722], dtype=np.float64)
    ya, yb = np.mean(ia * weights, axis=2), np.mean(ib * weights, axis=2)
    mean_a, mean_b = float(ya.mean()), float(yb.mean())
    return {"view": stem, "width": int(ia.shape[1]), "height": int(ia.shape[0]),
            "mean_absolute_rgb_error": float(d.mean()), "p95_absolute_rgb_error": float(np.percentile(d, 95)),
            "pixels_any_channel_over_8_fraction": float(np.mean(np.max(d, axis=2) > 8)),
            "mean_luma_a": mean_a, "mean_luma_b": mean_b,
            "mean_luma_delta": mean_b - mean_a,
            "luma_exposure_delta_stops": float(math.log2(mean_b / mean_a)) if mean_a > 0 and mean_b > 0 else None,
            "profile": a.get("profile"), "sky_preset": a.get("skyPreset"), "sun_elevation_deg": a.get("actualSunElevation"),
            "fov_deg": a.get("fieldOfView"), "matched_metadata_fields": list(MATCH_FIELDS)}


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("run_a", type=Path)
    ap.add_argument("run_b", type=Path)
    ap.add_argument("--output", type=Path, required=True)
    ap.add_argument("--views", default="look0,look1,look2")
    args = ap.parse_args()
    results = [load_pair(args.run_a, args.run_b, n.strip()) for n in args.views.split(",") if n.strip()]
    report = {"comparison": "A/A", "run_a": str(args.run_a.resolve()), "run_b": str(args.run_b.resolve()),
              "interpretation": "Pixel differences are reported as measured; thresholds are not treated as a visual acceptance criterion.",
              "views": results}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(f"Matched A/A metadata for {len(results)} views.")
    for r in results:
        print(f"{r['view']}: MAE={r['mean_absolute_rgb_error']:.3f} RGB; p95={r['p95_absolute_rgb_error']:.1f}; "
              f">8 RGB pixels={100*r['pixels_any_channel_over_8_fraction']:.2f}%; "
              f"luma drift={r['mean_luma_delta']:+.3f} ({r['luma_exposure_delta_stops']:+.4f} EV); "
              f"sun={r['sun_elevation_deg']:.2f}°, sky={r['sky_preset']}, profile={r['profile']}")
    print(f"Report: {args.output}")


if __name__ == "__main__":
    main()
