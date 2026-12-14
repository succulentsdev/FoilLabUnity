#!/usr/bin/env python3
"""Geographic registration (plan section 6.2): robust 7-parameter similarity from reconstruction space to local ENU metres.

Fit: Umeyama (scale + rotation + translation) inside a RANSAC loop over 3-point samples, refit on the inliers. Held-out control
points never take part in the fit; they are reported separately and gate the result. Residuals are reported in metres and in
pixels at 1080p for a given range and FOV (1 m at 100 m ~ 9 px for a 60 deg vertical FOV).

Conventions
  * ENU = east, north, up, right-handed, metres, origin = venue origin (venues.json lat/lon). Reconstruction stays physically
    scaled offline; the venue frame is applied only at export via enu_to_venue.
  * Camera: x_cam = R X + t, centre C = -R^T t (camera_to_enu keeps this form in ENU, with metric camera coordinates).
  * ENU -> venue (Unity): GeoFrame.ToWeb on (east, north) incl. the 0.7 scale S, then SimToUnity z -> -z; up passes through
    unscaled (camera_manifest.py does the same: Unity y = height in world m). Net 3x3 matrix has det < 0, so it flips handedness
    ONCE; triangle winding must be reversed with triangle_to_venue and normals use the inverse transpose (normal_to_venue).

Control file (--control): {"units": "m", "crs": "...", "height_datum": "...", "water_level_m": 0.0,
  "points": [{"id": "a", "recon": [x,y,z], "enu": [e,n,u], "holdout": false}, ...]}   8-15 points, >= 3 with holdout true.

Usage: python Tools/VenueCapture/register.py --control control.json --out registration.json [--range 100 --fov 60]
Requires numpy.
"""
import argparse, itertools, json, math, random, sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import camera_manifest as cm

S = cm.S
UNIT_TO_M = {"m": 1.0, "meter": 1.0, "meters": 1.0, "metre": 1.0, "metres": 1.0, "km": 1000.0, "ft": 0.3048, "feet": 0.3048}
MIN_POINTS, MAX_POINTS, MIN_HOLDOUT = 8, 15, 3


class RegistrationError(ValueError):
    pass


# ------------------------------------------------------------------ similarity
def umeyama(src, dst):
    """Least-squares similarity dst ~ s R src + t (proper rotation, det R = +1). src, dst: (n,3). -> s, R, t."""
    src, dst = np.asarray(src, float), np.asarray(dst, float)
    n = len(src)
    mu_s, mu_d = src.mean(0), dst.mean(0)
    xs, xd = src - mu_s, dst - mu_d
    var_s = (xs ** 2).sum() / n
    if var_s <= 0: raise RegistrationError("degenerate source points")
    u, d, vt = np.linalg.svd(xd.T @ xs / n)
    flip = np.eye(3)
    if np.linalg.det(u) * np.linalg.det(vt) < 0: flip[2, 2] = -1
    r = u @ flip @ vt
    s = float(np.trace(np.diag(d) @ flip) / var_s)
    return s, r, mu_d - s * r @ mu_s


def apply_sim(s, r, t, pts):
    return s * (np.asarray(pts, float) @ r.T) + t


def noncollinear(pts, tol=1e-6):
    """True when the points span at least a plane (second singular value not ~0 relative to the first)."""
    p = np.asarray(pts, float)
    if len(p) < 3: return False
    sv = np.linalg.svd(p - p.mean(0), compute_uv=False)
    return bool(sv[0] > 0 and sv[1] > tol * sv[0])


def check_similarity(s, r, t):
    """Reject singular / non-finite / non-rigid transforms."""
    if not (np.isfinite(s) and np.all(np.isfinite(r)) and np.all(np.isfinite(t))): raise RegistrationError("non-finite transform")
    if s <= 1e-12: raise RegistrationError(f"singular transform: scale {s:g}")
    if not np.allclose(r @ r.T, np.eye(3), atol=1e-6) or abs(np.linalg.det(r) - 1) > 1e-6:
        raise RegistrationError("rotation is not a proper orthonormal matrix")


def robust_fit(src, dst, thr_m, iters=500, seed=0, min_inliers=None):
    """RANSAC over 3-point samples scored on all points, then iterative refit on inliers. -> s, R, t, inlier mask."""
    n = len(src)
    min_inliers = min_inliers or max(3, math.ceil(n / 2))
    combos = list(itertools.combinations(range(n), 3))
    if len(combos) > iters: combos = random.Random(seed).sample(combos, iters)
    best = None
    for c in combos:
        if not (noncollinear(src[list(c)]) and noncollinear(dst[list(c)])): continue
        try:
            s, r, t = umeyama(src[list(c)], dst[list(c)]); check_similarity(s, r, t)
        except RegistrationError:
            continue
        e = np.linalg.norm(apply_sim(s, r, t, src) - dst, axis=1)
        score = (int((e <= thr_m).sum()), -float(np.minimum(e, thr_m).sum()))
        if best is None or score > best[0]: best = (score, e <= thr_m)
    if best is None or best[0][0] < min_inliers:
        raise RegistrationError(f"no consensus: best {0 if best is None else best[0][0]} inliers of {n} within {thr_m} m (need {min_inliers})")
    mask = best[1]
    for _ in range(5):  # refit on inliers, re-gate on all points
        if not noncollinear(src[mask]): raise RegistrationError("inlier set is collinear")
        s, r, t = umeyama(src[mask], dst[mask]); check_similarity(s, r, t)
        new = np.linalg.norm(apply_sim(s, r, t, src) - dst, axis=1) <= thr_m
        if new.sum() < min_inliers or (new == mask).all(): break
        mask = new
    if not noncollinear(src[mask]): raise RegistrationError("inlier set is collinear")
    s, r, t = umeyama(src[mask], dst[mask]); check_similarity(s, r, t)
    return s, r, t, mask


# ------------------------------------------------------------------ pixels
def px_per_m(range_m, fov_deg=60.0, height_px=1080, width_px=1920, fov_axis="vertical"):
    """Screen pixels subtended by 1 m perpendicular to the view at `range_m` (pinhole)."""
    if range_m <= 0 or not 1 <= fov_deg < 180: raise RegistrationError("range must be > 0 and fov in [1, 180) degrees")
    if fov_axis not in ("vertical", "horizontal"): raise RegistrationError("fov_axis must be vertical or horizontal")
    size = height_px if fov_axis == "vertical" else width_px
    return (size / 2) / math.tan(math.radians(fov_deg) / 2) / range_m


# ------------------------------------------------------------------ registration
def _units_to_m(units):
    key = str(units).strip().lower()
    if key not in UNIT_TO_M: raise RegistrationError(f"unknown units {units!r}; allowed: {sorted(UNIT_TO_M)}")
    return UNIT_TO_M[key]


def register(points, units="m", crs=None, height_datum=None, water_level_m=None, range_m=100.0, fov_deg=60.0,
             threshold_m=2.0, gate_px=3.0, seed=0, fov_axis="vertical"):
    """points: list of dict(id, recon[3], enu[3], holdout bool). Returns the registration dict (JSON-serialisable)."""
    k = _units_to_m(units)
    if not crs or not height_datum: raise RegistrationError("declare crs and height_datum")
    if not MIN_POINTS <= len(points) <= MAX_POINTS: raise RegistrationError(f"need {MIN_POINTS}-{MAX_POINTS} control points, got {len(points)}")
    ids = [p["id"] for p in points]
    if len(set(ids)) != len(ids): raise RegistrationError("duplicate control point ids")
    rec = np.array([p["recon"] for p in points], float)
    enu = np.array([p["enu"] for p in points], float) * k
    if rec.shape != (len(points), 3) or enu.shape != (len(points), 3) or not (np.isfinite(rec).all() and np.isfinite(enu).all()):
        raise RegistrationError("control points must be finite 3-vectors")
    hold = np.array([bool(p.get("holdout")) for p in points])
    if hold.sum() < MIN_HOLDOUT: raise RegistrationError(f"need at least {MIN_HOLDOUT} held-out control points, got {int(hold.sum())}")
    fit_idx = np.flatnonzero(~hold)
    if len(fit_idx) < 4: raise RegistrationError("need at least 4 points left to fit after holding out")
    if not (noncollinear(rec[fit_idx]) and noncollinear(enu[fit_idx])): raise RegistrationError("fit points are collinear (need >= 3 non-collinear)")
    s, r, t, inl = robust_fit(rec[fit_idx], enu[fit_idx], threshold_m, seed=seed)
    check_similarity(s, r, t)
    pxm = px_per_m(range_m, fov_deg, fov_axis=fov_axis)
    pred = apply_sim(s, r, t, rec)
    d = pred - enu
    per = []
    for i, p in enumerate(points):
        role = "holdout" if hold[i] else ("inlier" if inl[list(fit_idx).index(i)] else "outlier")
        e = float(np.linalg.norm(d[i]))
        per.append({"id": p["id"], "role": role, "residual_m": e, "horizontal_m": float(np.hypot(d[i, 0], d[i, 1])),
                    "vertical_m": float(d[i, 2]), "residual_px_1080p": e * pxm, "enu_error": d[i].tolist()})
    def stats(role):
        v = [q["residual_m"] for q in per if q["role"] == role]
        return {"n": len(v), "rms_m": float(np.sqrt(np.mean(np.square(v)))) if v else None, "max_m": max(v) if v else None,
                "rms_px": float(np.sqrt(np.mean(np.square(v))) * pxm) if v else None, "max_px": max(v) * pxm if v else None}
    ho = stats("holdout")
    fwd = {"scale": s, "rotation": r.tolist(), "translation": t.tolist()}
    inv = inverse_similarity(s, r, t)
    return {
        "convention": "enu = scale * rotation @ recon + translation; camera x = R X + t, centre = -R^T t",
        "units": {"input": units, "to_metres": k, "recon": "arbitrary (scale is fitted)"},
        "crs": crs, "height_datum": height_datum, "water_level_m": water_level_m, "enu_origin": "venue origin (venues.json lat/lon)",
        "forward": fwd, "forward_matrix4": matrix4(s, r, t).tolist(), "inverse": inv, "inverse_matrix4": matrix4(*_inv_tuple(s, r, t)).tolist(),
        "scale": s, "rotation": r.tolist(), "translation": t.tolist(),
        "outliers": [q["id"] for q in per if q["role"] == "outlier"],
        "residuals": per, "fit": stats("inlier"), "holdout": ho,
        "pixels": {"range_m": range_m, "fov_deg": fov_deg, "fov_axis": fov_axis, "px_per_m": pxm, "image": "1920x1080", "gate_px": gate_px},
        "holdout_pass": bool(ho["max_px"] <= gate_px),
        "params": {"threshold_m": threshold_m, "seed": seed},
    }


def _inv_tuple(s, r, t):
    return 1.0 / s, r.T, -(r.T @ t) / s


def inverse_similarity(s, r, t):
    si, ri, ti = _inv_tuple(s, r, t)
    return {"scale": si, "rotation": ri.tolist(), "translation": ti.tolist()}


def matrix4(s, r, t):
    m = np.eye(4); m[:3, :3] = s * r; m[:3, 3] = t
    return m


def load_registration(d):
    f = d["forward"]
    s, r, t = float(f["scale"]), np.array(f["rotation"], float), np.array(f["translation"], float)
    check_similarity(s, r, t)
    return s, r, t


def save_registration(reg, path):
    Path(path).write_text(json.dumps(reg, indent=2) + "\n")


# ------------------------------------------------------------------ cameras
def camera_to_enu(R, t, s, r_sim, t_sim):
    """Camera pose x_cam = R X + t in reconstruction space -> same convention in ENU with metric camera coordinates.
    Returns (R', t', centre_enu); centre_enu = -R'^T t' = s R_sim C + T."""
    R, t = np.asarray(R, float), np.asarray(t, float)
    Rp = R @ r_sim.T
    tp = s * t - Rp @ t_sim
    return Rp, tp, -Rp.T @ tp


# ------------------------------------------------------------------ ENU -> venue frame
def venue_matrix(bearing_deg, scale=S, vertical_scale=1.0):
    """3x3 ENU -> Unity venue matrix: GeoFrame.ToWeb (x, z incl. scale) then SimToUnity (z -> -z). det < 0 (handedness flip)."""
    b = math.radians(bearing_deg)
    sb, cb = math.sin(b), math.cos(b)
    return np.array([[sb * scale, cb * scale, 0.0], [0.0, 0.0, vertical_scale], [-cb * scale, sb * scale, 0.0]])


def enu_to_venue(enu, bearing_deg, scale=S, vertical_scale=1.0):
    return np.asarray(enu, float) @ venue_matrix(bearing_deg, scale, vertical_scale).T


def venue_to_enu(unity, bearing_deg, scale=S, vertical_scale=1.0):
    return np.asarray(unity, float) @ np.linalg.inv(venue_matrix(bearing_deg, scale, vertical_scale)).T


def triangle_to_venue(tri_enu, bearing_deg, scale=S, vertical_scale=1.0):
    """Map an ENU triangle (CCW seen from above = +up normal) to the venue frame, reversing vertex order because the basis is
    reflected, so Unity's clockwise front face keeps pointing up. Returns (3,3)."""
    v = enu_to_venue(tri_enu, bearing_deg, scale, vertical_scale)
    return v[[0, 2, 1]]


def normal_to_venue(n_enu, bearing_deg, scale=S, vertical_scale=1.0):
    """Normals transform by the inverse transpose of the vertex matrix (then renormalise). Not reversed again: the mapped
    normal already follows the mapped (reflected) surface."""
    m = venue_matrix(bearing_deg, scale, vertical_scale)
    n = np.linalg.inv(m).T @ np.asarray(n_enu, float)
    return n / np.linalg.norm(n)


def recon_to_venue_matrix4(s, r, t, bearing_deg, scale=S, vertical_scale=1.0):
    """Composite 4x4 recon -> Unity venue. Scale S and the handedness flip enter here once and only here."""
    m = np.eye(4); m[:3, :3] = venue_matrix(bearing_deg, scale, vertical_scale) @ (s * r); m[:3, 3] = venue_matrix(bearing_deg, scale, vertical_scale) @ t
    return m


# ------------------------------------------------------------------ CLI
def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--control", required=True); ap.add_argument("--out", required=True)
    ap.add_argument("--range", type=float, default=100.0); ap.add_argument("--fov", type=float, default=60.0)
    ap.add_argument("--threshold-m", type=float, default=2.0); ap.add_argument("--venue", default="sandiego")
    a = ap.parse_args(argv)
    c = json.loads(Path(a.control).read_text())
    reg = register(c["points"], c.get("units", "m"), c.get("crs"), c.get("height_datum"), c.get("water_level_m"), a.range, a.fov, a.threshold_m)
    frame, _ = cm.load_frame(a.venue)
    s, r, t = load_registration(reg)
    reg["venue"] = {"id": a.venue, "bearing_deg": frame.bearing, "scale_S": S, "enu_to_venue": venue_matrix(frame.bearing).tolist(),
                    "recon_to_venue_matrix4": recon_to_venue_matrix4(s, r, t, frame.bearing).tolist(),
                    "note": "Unity = (webX, up, -webZ); det<0: reverse triangle winding, inverse-transpose normals"}
    save_registration(reg, a.out)
    print(f"scale {reg['scale']:.6f}  outliers {reg['outliers']}  fit rms {reg['fit']['rms_m']:.3f} m  holdout max {reg['holdout']['max_m']:.3f} m "
          f"= {reg['holdout']['max_px']:.2f} px @ {a.range:g} m  pass={reg['holdout_pass']}")
    return 0 if reg["holdout_pass"] else 2


if __name__ == "__main__":
    sys.exit(main())
