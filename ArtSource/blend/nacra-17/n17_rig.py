"""Nacra 17 rig (reference only, never shipped): wing mast, boom, static wires.
Public: build_mast(mats, parent) -> (pivot_mast_empty, mast_mesh, pivot_boom_empty, boom_mesh); build_rig_wires(mats, parent).
"""
import math
import numpy as np
import n17_common as C
from n17_common import *

def wing_mast_section(chord, width, n=28):
    """Rotating wing mast: round nose (+X), long tapering tail aft."""
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        c, s = math.cos(a), math.sin(a)
        if c >= 0:
            x = 0.28 * chord * c; y = width / 2 * s
        else:
            x = 0.72 * chord * c; y = width / 2 * s * (1 + c * 0.75)
        pts.append((x, y))
    return pts


def build_mast(mats, parent):
    rings, n_st = [], 36
    for k in range(n_st):
        t = k / (n_st - 1)
        taper = 1.0 if t < 0.7 else 1.0 - 0.45 * ((t - 0.7) / 0.3) ** 1.5
        rings.append([(a, b, MAST_LEN * t) for a, b in wing_mast_section(0.14 * taper, 0.068 * taper)])
    parts = [loft(rings)]
    # diamond spreaders and wires (rotate with the mast)
    zs = 3.4
    for s in (1, -1):
        parts.append(beam_along((0, 0, zs), (-0.04, s * 0.42, zs + 0.03), rounded_rect(0.04, 0.012), 2,
                                taper=lambda t: 1.0 - 0.5 * t))
        tip = (-0.04, s * 0.42, zs + 0.03)
        parts.append(beam_along((0, 0, 0.9), tip, rounded_rect(0.005, 0.005, e=1.0), 2))
        parts.append(beam_along(tip, (0, 0, 7.3), rounded_rect(0.005, 0.005, e=1.0), 2))
    v, f, uv = merge(parts)
    # Pivot_Mast empty: origin on the mast-step ball, raked aft; the spar mesh (local coords) is its child.
    piv = new_empty("Pivot_Mast", (FRONT_BEAM_X, 0, C.STEP_Z), (0, -MAST_RAKE, 0), parent)
    mast = new_obj("Mast", v, f, uv, [mats["hardware"]], parent=piv)
    sec = rounded_rect(0.06, 0.09)
    rings, L = [], 2.0                                   # aft end over the rear beam
    for k in range(20):
        t = k / 19
        sc = 1.0 - 0.3 * t ** 2
        rings.append([(-0.07 - L * t, a * sc, b * sc) for a, b in sec])
    v, f, uv, _ = loft(rings)
    # Pivot_Boom empty at the low gooseneck, near level (+1 deg net), child of the mast pivot; boom mesh is its child.
    pboom = new_empty("Pivot_Boom", (0, 0, 0.22), (0, MAST_RAKE + math.radians(1.0), 0), piv)
    boom = new_obj("Boom", v, f, uv, [mats["hardware"]], parent=pboom)
    return piv, mast, pboom, boom


def build_rig_wires(mats, parent):
    """Static shrouds to the outboard chainplates and the forestay to the sprit (named for the rig exclusion)."""
    hound = np.array([FRONT_BEAM_X, 0, C.STEP_Z]) + 7.5 * np.array([-math.sin(MAST_RAKE), 0, math.cos(MAST_RAKE)])
    parts = []
    for s in (1, -1):
        cx = -0.86
        parts.append(beam_along(tuple(hound), (cx, s * (HULL_Y + interp(W_OUT, cx) - 0.03), deck_z(cx) + 0.02),
                                rounded_rect(0.006, 0.006, e=1.0), 2))
    fx = 1.55
    t = (fx - FRONT_BEAM_X) / (C.SPRIT_TIP[0] - FRONT_BEAM_X)
    parts.append(beam_along(tuple(hound), (fx, 0, C.FRAME_Z + (C.SPRIT_TIP[2] - C.FRAME_Z) * t + 0.03),
                            rounded_rect(0.006, 0.006, e=1.0), 2))
    v, f, uv = merge(parts)
    return new_obj("Rig_Wires", v, f, uv, [mats["hardware"]], parent=parent)


