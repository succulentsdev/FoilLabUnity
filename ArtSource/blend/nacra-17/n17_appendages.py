"""Nacra 17 appendages: curved daggerboards, transom-hung T-foil rudders, tiller bar.
Public: build_daggerboard(name, side, mats, parent), build_rudder(name, side, mats, parent), build_tillerbar(mats, parent), fillet_path().
build_rudder returns (pivot_empty, blade_mesh): the blade (blade + gudgeon casting + T elevator) is the child of the Pivot_Rudder_* empty.
"""
import math
import numpy as np
import n17_common as C
from n17_common import *

def fillet_path(pts, radii, step=0.03):
    """2D polyline with rounded corners (quadratic blends of radius ~r). Returns dense points and unit tangents."""
    P = [np.array(p, float) for p in pts]
    out = [P[0]]
    for i in range(1, len(P) - 1):
        a, b, c = P[i - 1], P[i], P[i + 1]
        u1 = (b - a) / np.linalg.norm(b - a); u2 = (c - b) / np.linalg.norm(c - b)
        th = math.acos(max(-1.0, min(1.0, float(np.dot(u1, u2)))))
        d = min(radii[i - 1] * math.tan(th / 2), 0.45 * np.linalg.norm(b - a), 0.45 * np.linalg.norm(c - b))
        s, e = b - u1 * d, b + u2 * d
        n = max(2, int(np.linalg.norm(s - out[-1]) / step))
        out += [out[-1] + (s - out[-1]) * k / n for k in range(1, n + 1)]
        for k in range(1, 9):
            t = k / 8
            out.append((1 - t) ** 2 * s + 2 * (1 - t) * t * b + t * t * e)
    n = max(2, int(np.linalg.norm(P[-1] - out[-1]) / step))
    out += [out[-1] + (P[-1] - out[-1]) * k / n for k in range(1, n + 1)]
    tang = []
    for i in range(len(out)):
        d = out[min(i + 1, len(out) - 1)] - out[max(i - 1, 0)]
        tang.append(d / np.linalg.norm(d))
    return out, tang


def _join(parts, loft_idx=()):
    """merge parts [(v,f,uv,matidx)] -> v,f,uv,mi and loft records [(vertex_offset, n_rings, ring_verts)] for parts in loft_idx
    given as {part_index: (n_rings, ring_verts)}."""
    v, f, uv, mi, recs = [], [], [], [], []
    for k, (pv, pf, puv, m) in enumerate(parts):
        off = len(v)
        if k in loft_idx:
            recs.append((off,) + tuple(loft_idx[k]))
        v += pv; uv += puv; f += [tuple(i + off for i in face) for face in pf]; mi += [m] * len(pf)
    return v, f, uv, mi, recs


def build_daggerboard(name, side, mats, parent):
    """Nacra 17 MkII Z/L board (~1.7 m along the foil, 0.20 chord on the shaft tapering to ~0.065 at the tip): a near-vertical shaft
    below the hull, a smooth bend inboard into a straight ~50 deg lower arm, curling further inboard at the tip.
    Origin on the deck case head, local Z = the case axis. The top always sits at the deck (deck_z at the case)."""
    off = abs(C.BOARD_Y - C.HULL_Y)                          # case sits slightly outboard of the hull centreline
    bx = C.BOARD_X
    z_deck = C.deck_z(bx, off) + 0.012
    z_bend = -0.45 - z_deck                                  # bend starts ~0.45 m below the waterline
    bend = (side * 0.03, z_bend)
    a1, a2 = math.radians(50), math.radians(64)
    arm_end = (bend[0] - side * 0.55 * math.sin(a1), z_bend - 0.55 * math.cos(a1))
    tip = (arm_end[0] - side * 0.235 * math.sin(a2), arm_end[1] - 0.235 * math.cos(a2))
    path, tang = fillet_path([(0.0, 0.05), bend, arm_end, tip], [0.38, 0.30])
    seg = [0.0]
    for a, b in zip(path[:-1], path[1:]):
        seg.append(seg[-1] + float(np.linalg.norm(b - a)))
    Ltot, s_bend = seg[-1], 0.05 - z_bend
    rings, n_tip = [], 5
    for k, (p, tv, s) in enumerate(zip(path, tang, seg)):
        chord = 0.20 if s < s_bend else 0.20 - 0.135 * ((s - s_bend) / (Ltot - s_bend)) ** 1.1
        if k >= len(path) - n_tip:
            q = (k - (len(path) - n_tip) + 1) / n_tip
            chord *= math.sqrt(max(1 - q ** 2, 0.04))
        ny, nz = tv[1], -tv[0]
        rings.append([(chord * 0.5 - a, p[0] - b * ny, p[1] - b * nz) for a, b in foil_section(chord, 0.12)])   # nose +X
    bv, bf, buv, _ = loft(rings)
    hv, hf, huv, _ = beam_along((0, 0, 0.04), (0, 0, 0.08), rounded_rect(0.17, 0.035), 2)
    v, f, uv, mi, recs = _join([(bv, bf, buv, 0), (hv, hf, huv, 1)], {0: (len(rings), len(rings[0]))})
    ob = new_obj(name, v, f, uv, [mats["foil"], mats["hardware"]], mi, parent=parent)
    ob.location = (bx, (C.HULL_Y + off) * side, z_deck)
    ob["appendage"] = True
    ob["foil_lofts"] = [list(r) for r in recs]
    print(name, "board length along the foil %.2f m, bottom z %.2f, tip chord %.3f" %
          (Ltot + 0.03, ob.location.z + tip[1], 0.065))
    return ob


# ---------------------------------------------------------------- rudder (MkII T-foil)
RUDDER_AXIS_OFF = 0.03        # pintle axis this far aft of the transom face
TILLER_FWD = 0.40             # tiller arm length forward of the pintle axis
TILLER_IN = 0.20              # ... and inboard
TILLER_UP = 0.31              # arm height above the pivot (cassette head)


def rudder_pivot_world(side):
    """World location of Pivot_Rudder_* (stock axis at the pintles)."""
    z0 = interp(SHEER, C.X_STERN) - 0.10
    return (C.X_STERN - RUDDER_AXIS_OFF, C.HULL_Y * side, z0)


def tiller_arm_end_world(side):
    px, py, pz = rudder_pivot_world(side)
    return (px + TILLER_FWD, py - side * TILLER_IN, pz + TILLER_UP)


def _ellipsoid_x(x0, x1, r, cy=0.0, cz=0.0, n=16, m=14):
    """Torpedo fairing along X, nose at x1 (+X), tail at x0."""
    rings = []
    for k in range(m + 1):
        t = k / m
        x = x1 - (x1 - x0) * t
        rr = r * max(math.sqrt(max(1 - (2 * t - 1) ** 2, 0.0)) * (1.0 if t < 0.4 else (1 - 0.25 * (t - 0.4) / 0.6)), 0.05) if 0 < k < m else r * 0.05
        rings.append([(x, cy + rr * math.cos(2 * math.pi * j / n), cz + rr * math.sin(2 * math.pi * j / n)) for j in range(n)])
    return loft(rings)


def build_rudder(name, side, mats, parent):
    """Nacra 17 MkII transom-hung T-foil rudder. Pivot empty on the vertical pintle axis at the transom (steers about local Z);
    child mesh Rudder_<Port|Stbd> = black cassette + pintle/gudgeon lugs + blade (NACA 0012, 0.18 -> 0.15 chord, raked) +
    torpedo bulb + T elevator (0.65 x 0.115, elliptical) + tiller arm. Returns (pivot, blade)."""
    pxw, pyw, pzw = rudder_pivot_world(side)
    keel_z = min(interp(KEEL, C.X_STERN + d) for d in (0.15, 0.3, 0.45, 0.6))   # real hull bottom under the rudder (z=0 is the waterline; keel runs -0.03 aft)
    z_tip = keel_z - 0.97 - pzw                              # elevator centreline, 0.97 m below the hull bottom (local)
    x_nose = -0.05                                           # leading edge just aft of the pintle axis
    z_top, rake = -0.08, math.radians(4.0)                 # blade root sits inside the cassette (cassette bottom z=-0.22): no gap
    # --- blade
    N = 30
    rings = []
    for k in range(N + 1):
        t = k / N
        z = z_top + (z_tip - z_top) * t
        c = 0.18 - 0.03 * t
        xn = x_nose - math.tan(rake) * (z_top - z)
        rings.append([(xn - a, -b, z) for a, b in foil_section(c, 0.12)])    # nose +X
    bl = loft(rings)
    xn_tip = x_nose - math.tan(rake) * (z_top - z_tip)
    # --- elevator: level, NACA 0010, 0.65 span, 0.115 chord, elliptical planform, centred on the blade
    E = 41
    erings = []
    for k in range(E):
        t = -1 + 2 * k / (E - 1)
        c = max(0.115 * math.sqrt(max(1 - t * t, 0.0)), 0.012)
        xl = xn_tip - 0.03                                   # leading edge of the elevator at the root
        erings.append([(xl - a, 0.325 * t, z_tip - b) for a, b in foil_section(c, 0.10)])
    el = loft(erings)
    # --- bulb (torpedo): 0.30 long, 0.045 dia, nose +X, centred on the elevator
    bu = _ellipsoid_x(xn_tip - 0.26, xn_tip + 0.04, 0.0225, 0.0, z_tip)
    # --- cassette (black carbon box) + head block
    cx0, cx1 = -0.035, -0.235   # slightly proud of the blade chord
    cas = beam_along((0.5 * (cx0 + cx1), 0, -0.22), (0.5 * (cx0 + cx1), 0, 0.33), rounded_rect(abs(cx1 - cx0), 0.05), 7,
                     taper=lambda t: min(1.0, 0.86 + 0.14 * t / 0.15) * (1.0 - 0.16 * max(0.0, t - 0.8) / 0.2))
    head = beam_along((-0.10, 0, 0.27), (-0.10, 0, 0.35), rounded_rect(0.09, 0.07), 2)
    # --- gudgeon lugs + pintle rod on the axis (rod reaches up through the transom)
    lug1 = beam_along((0.012, 0, -0.10), (0.012, 0, -0.04), rounded_rect(0.07, 0.03), 2)
    lug2 = beam_along((0.012, 0, 0.12), (0.012, 0, 0.18), rounded_rect(0.07, 0.03), 2)
    rod = beam_along((0, 0, -0.14), (0, 0, 0.22), rounded_rect(0.018, 0.018), 2)
    # --- tiller arm (carbon tube) from the head forward-inboard
    ae = tiller_arm_end_world(side)
    a_end = (ae[0] - pxw, ae[1] - pyw, ae[2] - pzw)
    arm = beam_along((-0.10, 0, TILLER_UP), a_end, rounded_rect(0.024, 0.024), 6)
    parts = [(*bl[:3], 1), (*el[:3], 1), (*bu[:3], 1), (*cas[:3], 0), (*head[:3], 0), (*lug1[:3], 0), (*lug2[:3], 0),
             (*rod[:3], 0), (*arm[:3], 0)]
    v, f, uv, mi, recs = _join(parts, {0: (len(rings), len(rings[0])), 1: (len(erings), len(erings[0]))})
    piv = new_empty(name, (pxw, pyw, pzw), parent=parent)    # Pivot_Rudder_*: stock axis, Unity yaws it
    blade = new_obj("Rudder_" + name.split("Pivot_Rudder_")[-1], v, f, uv, [mats["hardware"], mats["foil"]], mi, parent=piv)
    blade["appendage"] = True
    blade["foil_lofts"] = [list(r) for r in recs]
    print(name, "rudder tip z %.2f (hull bottom %.2f), blade span %.2f, elevator 0.65 x 0.115, tiller end %s" %
          (pzw + z_tip, keel_z, z_top - z_tip, [round(a, 3) for a in ae]))
    return piv, blade


def build_tillerbar(mats, parent):
    """Crossbar through both tiller-arm ends (zero helm), aft of the rear beam."""
    pa, ps = tiller_arm_end_world(1), tiller_arm_end_world(-1)
    v, f, uv, _ = beam_along((pa[0], pa[1] + 0.02, pa[2]), (ps[0], ps[1] - 0.02, ps[2]), rounded_rect(0.028, 0.028), 4)
    return new_obj("TillerBar", v, f, uv, [mats["hardware"]], parent=parent)
