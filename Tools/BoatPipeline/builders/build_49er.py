"""Procedural Olympic 49er Skiff (bpy).
1 unit = 1 m, +X bow, -X stern, +Y port, +Z up, Z = 0 static waterline.

Integrator seed for ArtSource/blend/49er/49er_master.blend (blockout generator
only; master is source of truth once hand-finished).
Dimensions (specs/49er.json, 2026-12-15 correction):
  Hull LOA = 4.99 m, hullBeam = 1.752 m, beam over racks = 2.90 m overall
  (tube centreline +-1.425 m + radius), draft = 1.447 m,
  mast spar = 8.40 m (Ovington mast length; air draft ~8.73 m from step z=0.33).
Collections: EXPORT_HULL ships, RIG_REFERENCE never ships, PIVOTS empties.

Run standalone or via BoatPipeline:
  python3 Tools/BoatPipeline/boat_pipeline.py build 49er
"""
from __future__ import annotations

import math
import os
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector

_HERE = str(Path(__file__).resolve().parent)
BOAT_BLENDER_DIR = os.environ.get("BOAT_BLENDER_DIR") or str(Path(__file__).resolve().parents[1] / "blender")
for _d in (BOAT_BLENDER_DIR, _HERE):
    if _d not in sys.path:
        sys.path.insert(0, _d)

import boat_cad  # noqa: E402


LOA = 4.99
X_STERN = -LOA / 2.0  # -2.495
X_BOW = LOA / 2.0     # +2.495
WING_HALF = 1.450     # solid wing outer edge; 2.90 m overall beam
HULL_HALF = 0.876     # 1.752 m hull beam

# PCHIP control tables over u in [-1 (stern), +1 (bow)]
U_TBL = [-1.00, -0.80, -0.50, -0.20, 0.10, 0.40, 0.65, 0.85, 0.96, 1.00]
HB_TBL = list(zip(U_TBL, [0.70, 0.815, 0.868, 0.876, 0.845, 0.72, 0.50, 0.24, 0.055, 0.003]))
KEEL_TBL = list(zip(U_TBL, [-0.03, -0.09, -0.13, -0.14, -0.14, -0.13, -0.10, -0.03, 0.08, 0.26]))
SHEER_TBL = list(zip(U_TBL, [0.235, 0.25, 0.265, 0.28, 0.29, 0.30, 0.31, 0.32, 0.33, 0.335]))
CHINE_FRAC_TBL = list(zip(U_TBL, [0.88, 0.89, 0.90, 0.91, 0.91, 0.89, 0.85, 0.78, 0.68, 0.55]))
CROWN_TBL = list(zip(U_TBL, [0.00, 0.00, 0.00, 0.00, 0.00, 0.00, 0.012, 0.018, 0.012, 0.00]))

SPEC_PIVOTS_GLTF = {
    "Pivot_Mast": [0.5988, 0.33, 0.0],
    "Pivot_Rudder": [-2.495, 0.16, 0.0],
    "Pivot_Centerboard": [0.3493, 0.0, 0.0],
    "Pivot_Boom": [0.55, 0.86, 0.0],
}


def tube_along(
    pts: list[tuple[float, float, float]] | list[np.ndarray],
    radii: float | list[float],
    n_rad: int = 12,
    cap_start: bool = True,
    cap_end: bool = True,
) -> tuple[list[tuple[float, float, float]], list[tuple[int, ...]], list[tuple[float, float]]]:
    P = [np.asarray(p, dtype=float) for p in pts]
    if isinstance(radii, (int, float)):
        r_arr = [float(radii)] * len(P)
    elif len(radii) == len(P):
        r_arr = [float(r) for r in radii]
    else:
        r_arr = [float(v) for v in np.interp(np.linspace(0.0, 1.0, len(P)), np.linspace(0.0, 1.0, len(radii)), radii)]
    rings = []
    for i, p in enumerate(P):
        if i == 0:
            tan = P[1] - P[0]
        elif i == len(P) - 1:
            tan = P[-1] - P[-2]
        else:
            tan = P[i + 1] - P[i - 1]
        tan = tan / max(float(np.linalg.norm(tan)), 1e-9)
        up = np.array([0.0, 0.0, 1.0]) if abs(tan[2]) < 0.9 else np.array([1.0, 0.0, 0.0])
        side = np.cross(up, tan)
        side = side / max(float(np.linalg.norm(side)), 1e-9)
        ortho = np.cross(tan, side)
        r = r_arr[i]
        ring = []
        for k in range(n_rad):
            a = 2.0 * math.pi * k / n_rad
            pt = p + side * (r * math.cos(a)) + ortho * (r * math.sin(a))
            ring.append((float(pt[0]), float(pt[1]), float(pt[2])))
        rings.append(ring)
    verts, faces, uvs, _ = boat_cad.loft_rings(rings, close_ring=True, cap_start=cap_start, cap_end=cap_end)
    return verts, faces, uvs


def merge_parts(
    parts: list[tuple[list[tuple[float, float, float]], list[tuple[int, ...]], list[tuple[float, float]], int]],
) -> tuple[list[tuple[float, float, float]], list[tuple[int, ...]], list[tuple[float, float]], list[int]]:
    verts: list[tuple[float, float, float]] = []
    faces: list[tuple[int, ...]] = []
    uvs: list[tuple[float, float]] = []
    mat_idx: list[int] = []
    for pv, pf, puv, mi in parts:
        off = len(verts)
        verts.extend(pv)
        uvs.extend(puv)
        for f in pf:
            faces.append(tuple(idx + off for idx in f))
            mat_idx.append(mi)
    return verts, faces, uvs, mat_idx

def join_into(target, other):
    """Join other mesh into target (keeps target name/parent/collection)."""
    bpy.ops.object.select_all(action="DESELECT")
    target.select_set(True); other.select_set(True)
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.join()
    return target


def build_49er_hull(mats: dict[str, bpy.types.Material], parent: bpy.types.Object) -> bpy.types.Object:
    """Loft a watertight open-cockpit double-chined 49er hull with centerboard trunk & foredeck chute."""
    n_u = 148
    n_out = 18  # 0 (keel) .. 17 (outer gunwale)
    n_in = 18   # 18 .. 35 (centerline deck/cockpit sole)
    # Half section indices: 0..35 (36 points); full ring has 70 points:
    # 0..35 (port keel -> gunwale -> deck CL), 36..69 (stbd deck CL-1 -> gunwale -> keel+1)
    h_cnt = n_out + n_in  # 36
    ring_len = 2 * h_cnt - 2  # 70

    us = np.linspace(-1.0, 1.0, n_u)
    rings: list[list[tuple[float, float, float]]] = []
    u_uvs: list[float] = []

    for u in us:
        x = float(u * 0.5 * LOA)
        hb = max(0.005, boat_cad.pchip_interp(HB_TBL, float(u)))
        zk = boat_cad.pchip_interp(KEEL_TBL, float(u))
        zs = max(zk + 0.025, boat_cad.pchip_interp(SHEER_TBL, float(u)))
        cf = float(np.clip(boat_cad.pchip_interp(CHINE_FRAC_TBL, float(u)), 0.50, 0.96))
        cr = max(0.0, boat_cad.pchip_interp(CROWN_TBL, float(u)))
        zc = zk + 0.36 * (zs - zk)

        # Outer hull half-profile: keel (0, zk) -> chine (hb*cf, zc) -> gunwale (hb, zs)
        port_out: list[tuple[float, float]] = []
        for k in range(n_out):
            s = k / (n_out - 1)
            if s <= 0.56:
                t = s / 0.56
                # Smooth skiff V-to-flat-planing bottom run with gentle bilge curve
                y = (hb * cf) * (t ** 0.85)
                z = zk + (zc - zk) * (t ** 1.75)
            else:
                t = (s - 0.56) / 0.44
                y = (hb * cf) + (hb - hb * cf) * (t ** 0.85)
                z = zc + (zs - zc) * (t ** 1.15)
            port_out.append((y, z))

        # Deck & open cockpit profile: from outer gunwale back to CL (y=0)
        # Open cockpit aft of x = 0.95 m (u <= 0.38); transitions smoothly into crowned foredeck forward
        cockpit_blend = float(np.clip((0.96 - x) / 0.24, 0.0, 1.0)) if x < 0.96 else 0.0
        wall_t = 0.14  # side tank inward lip width
        sole_z = max(zk + 0.13, 0.045)  # self-draining cockpit sole above static WL
        trunk_h = 0.0
        if -0.10 <= x <= 0.85:
            # Molded fiberglass centerboard trunk
            trunk_t = math.sin(math.pi * (x + 0.10) / 0.95) ** 0.55
            trunk_h = 0.15 * trunk_t

        port_in: list[tuple[float, float]] = []
        for k in range(1, n_in + 1):
            t = k / n_in  # 0 (at gunwale) -> 1 (at CL y=0)
            y = hb * (1.0 - t)
            # Crowned foredeck base height
            z_foredeck = zs + cr * math.sin(math.pi * 0.5 * t)
            # Asymmetric bow spinnaker chute scoop near u in [0.74, 0.90]
            if 0.72 < float(u) < 0.92 and y < 0.14:
                scoop_x = math.sin(math.pi * (float(u) - 0.72) / 0.20)
                scoop_y = 0.5 * (1.0 + math.cos(math.pi * y / 0.14))
                z_foredeck -= 0.055 * scoop_x * scoop_y

            if cockpit_blend > 0.0:
                gunwale_lip_t = min(0.24, wall_t / max(hb, 0.15))
                if t <= gunwale_lip_t:
                    lt = t / max(gunwale_lip_t, 1e-6)
                    z_cockpit = zs + 0.015 * math.sin(math.pi * lt)
                elif t <= gunwale_lip_t + 0.10:
                    wt = (t - gunwale_lip_t) / 0.10
                    z_cockpit = (zs + 0.005) * (1.0 - wt) + sole_z * wt
                else:
                    # Flat non-skid sole with raised centerboard trunk near CL
                    st = (t - (gunwale_lip_t + 0.10)) / max(1.0 - (gunwale_lip_t + 0.10), 1e-6)
                    if st > 0.84 and trunk_h > 0.0:
                        tr_u = (st - 0.84) / 0.16
                        z_cockpit = sole_z + trunk_h * (tr_u ** 0.6)
                    else:
                        z_cockpit = sole_z + 0.008 * (1.0 - st)
                z = z_foredeck * (1.0 - cockpit_blend) + z_cockpit * cockpit_blend
            else:
                z = z_foredeck

            # Ensure deck stays safely above keel at extreme bow tip
            z = max(z, zk + 0.012 if u > 0.97 else zk + 0.025)
            port_in.append((y, z))

        # Clamp centerline point y=0 exact
        port_out[0] = (0.0, port_out[0][1])
        port_in[-1] = (0.0, port_in[-1][1])

        port_half = port_out + port_in  # 36 points: 0..17 outer, 18..35 deck/cockpit
        stbd_half = [(-y, z) for (y, z) in reversed(port_half)][1:-1]  # 34 points: 36..69
        sec = port_half + stbd_half
        rings.append([(x, y, z) for (y, z) in sec])
        u_uvs.append(0.5 * (float(u) + 1.0))

    # Build mesh manually so we can cap stern (U-shaped open transom wall) and bow cleanly via quad pairs
    verts: list[tuple[float, float, float]] = []
    uvs: list[tuple[float, float]] = []
    faces: list[tuple[int, ...]] = []
    mat_idx: list[int] = []  # 0=Hull_Gelcoat, 1=Hull_Stripe, 2=Deck_Nonskid

    for i, ring in enumerate(rings):
        u_uv = u_uvs[i]
        for j, p in enumerate(ring):
            verts.append(p)
            uvs.append((u_uv, j / ring_len))

    for i in range(n_u - 1):
        u_val = float(us[i])
        for j in range(ring_len):
            a = i * ring_len + j
            b = i * ring_len + (j + 1) % ring_len
            faces.append((a, b, b + ring_len, a + ring_len))
            # Assign material: stripe along chine-topside band, non-skid inside cockpit
            p_j = j if j < h_cnt else (ring_len - j)
            if p_j in (10, 11, 12, 13):
                mat_idx.append(1)  # Navy/cyan racing sheer/chine stripe
            elif p_j >= 21 and u_val < 0.36:
                mat_idx.append(2)  # Cockpit non-skid floor & inner tank
            elif p_j >= 18:
                mat_idx.append(0 if p_j <= 20 else 0)
            else:
                mat_idx.append(0)

    # Cap ends without spanning across the open cockpit U-trough (connects bottom index k to opposite top index 35-k)
    def _cap_ring_strips(ring_start: int, reverse: bool) -> None:
        # Port side: k=0..15 pairs with top=35..20; corner quad (16, 17, 18, 19)
        for k in range(16):
            q = (ring_start + k, ring_start + 35 - k, ring_start + 34 - k, ring_start + k + 1)
            faces.append(tuple(reversed(q)) if reverse else q)
            mat_idx.append(0)
        q_pc = (ring_start + 16, ring_start + 19, ring_start + 18, ring_start + 17)
        faces.append(tuple(reversed(q_pc)) if reverse else q_pc)
        mat_idx.append(0)

        # Starboard side mirror: top CL=35, top indices 36..51 pair with outer 0,69..55; outer indices 54..52 corner
        # Map local indices explicitly for clarity:
        # inner CL=35, inner descending 36..51 (16 steps down to outer wall), outer corner 52,53,54, outer CL=0, outer descending 69..55
        stbd_top = [35] + list(range(36, 52))     # len 17 (indices: 35, 36..51)
        stbd_bot = [0] + list(range(69, 53, -1))  # len 17 (indices: 0, 69..54)
        for k in range(16):
            q = (ring_start + stbd_bot[k], ring_start + stbd_bot[k + 1], ring_start + stbd_top[k + 1], ring_start + stbd_top[k])
            faces.append(tuple(reversed(q)) if reverse else q)
            mat_idx.append(0)
        q_sc = (ring_start + 54, ring_start + 53, ring_start + 52, ring_start + 51)
        faces.append(tuple(reversed(q_sc)) if reverse else q_sc)
        mat_idx.append(0)

    _cap_ring_strips(0, reverse=False)
    _cap_ring_strips((n_u - 1) * ring_len, reverse=True)

    ob = boat_cad.new_mesh_obj(
        "Hull",
        verts,
        faces,
        uvs=uvs,
        mats=[mats["hull"], mats["stripe"], mats["nonskid"]],
        mat_idx=mat_idx,
        parent=parent,
        sharp_deg=34.0,
    )
    ob.data.polygons.foreach_set("use_smooth", [True] * len(ob.data.polygons))
    ob.data.update()
    boat_cad.fix_normals_and_volume(ob)
    return ob


def _wing_stations(sy: float):
    """Solid composite wing stations (x, y_inner, y_outer, z_inner, z_outer).

    Planform from Ovington top studio ref: straight outer edge at y=+-1.45
    (2.90 m overall), diagonal front edge, concave aft cutout, aft tips
    extending past the transom (x=-2.495) to x=-2.62.
    """
    rows = [
        (0.68, 0.62, 0.86, 0.300, 0.335),
        (0.45, 0.70, 1.24, 0.295, 0.350),
        (0.25, 0.76, 1.45, 0.290, 0.360),
        (-0.60, 0.80, 1.45, 0.285, 0.368),
        (-1.50, 0.78, 1.45, 0.280, 0.372),
        (-2.20, 0.72, 1.45, 0.270, 0.370),
        (-2.55, 0.86, 1.45, 0.275, 0.365),
        (-2.62, 1.18, 1.45, 0.300, 0.360),
    ]
    return [(x, sy * yi, sy * yo, zi, zo) for x, yi, yo, zi, zo in rows]


def build_wings_and_tramps(mats: dict[str, bpy.types.Material], parent: bpy.types.Object) -> None:
    """Modern solid composite wings (not tubes+tramp): continuous white
    surface with slight dihedral/camber, black grip on outer and front
    edges, dark underside, aft tips past the transom corners."""
    parts = []
    for sy in (1.0, -1.0):
        rows = _wing_stations(sy)
        nu, nv, thick = len(rows), 9, 0.038
        verts, faces, uvs, mat_idx = [], [], [], []
        for layer in (0, 1):
            for i, (x, yi, yo, zi, zo) in enumerate(rows):
                for j in range(nv):
                    w = j / (nv - 1)
                    y = yi * (1 - w) + yo * w
                    z = zi * (1 - w) + zo * w + 0.012 * math.sin(math.pi * w) - layer * thick
                    verts.append((x, y, z))
                    uvs.append((i / (nu - 1), w))
        n_plane = nu * nv
        for i in range(nu - 1):
            for j in range(nv - 1):
                a = i * nv + j; b = a + 1; c = a + nv + 1; d = a + nv
                w = j / (nv - 1)
                # grip: outer band everywhere + front diagonal band
                grip = w > 0.86 or (i < 2 and w > 0.45)
                faces.append((a, b, c, d) if sy > 0 else (a, d, c, b))
                mat_idx.append(1 if grip else 0)
                ab, bb, cb, db = n_plane + a, n_plane + b, n_plane + c, n_plane + d
                faces.append((ab, db, cb, bb) if sy > 0 else (ab, bb, cb, db))
                mat_idx.append(2)
        for i in range(nu - 1):
            for j_edge in (0, nv - 1):
                a = i * nv + j_edge; b = (i + 1) * nv + j_edge
                faces.append((a, b, n_plane + b, n_plane + a))
                mat_idx.append(1 if j_edge else 0)
        for j in range(nv - 1):
            for i_edge in (0, nu - 1):
                a = i_edge * nv + j; b = i_edge * nv + j + 1
                faces.append((a, b, n_plane + b, n_plane + a))
                mat_idx.append(1 if i_edge == 0 else 0)
        parts.append((verts, faces, uvs, 0))
        # store per-face materials via a second pass object below
        parts[-1] = (verts, faces, uvs, mat_idx)
    # merge with per-face material indices (0 white, 1 grip, 2 underside)
    verts, faces, uvs, mat_idx = [], [], [], []
    for pv, pf, puv, pmi in parts:
        off = len(verts)
        verts.extend(pv); uvs.extend(puv)
        for f, mi in zip(pf, pmi):
            faces.append(tuple(idx + off for idx in f)); mat_idx.append(mi)
    boat_cad.new_mesh_obj("Wings", verts, faces, uvs=uvs,
                          mats=[mats["wing"], mats["grip"], mats["carbon"]],
                          mat_idx=mat_idx, parent=parent)


def build_deck_fittings(mats: dict[str, bpy.types.Material], parent: bpy.types.Object) -> None:
    """Bowsprit, chainplates, cockpit turret, hiking straps, and spinnaker hoop."""
    # Retractable carbon bowsprit (separate object 'Bowsprit' so hull LOA stays 4.99 m)
    boat_cad.build_bowsprit("Bowsprit", 1.65, 0.295, 0.034, 3.45, 0.37, 0.023, mat=mats["carbon"], collection="EXPORT_HULL")
    sprit = bpy.data.objects.get("Bowsprit")
    if sprit:
        sprit.parent = parent

    parts = []
    # Mainsheet swivel pedestal near centerboard aft end (-0.25, 0)
    pv, pf, puv = tube_along([(-0.25, 0.0, 0.05), (-0.25, 0.0, 0.24)], [0.045, 0.035], n_rad=12)
    parts.append((pv, pf, puv, 1))
    # Boom/Vang cleat bridge & thwart fwd of cockpit (-0.22..0.95)
    tv, tf, tuv = tube_along([(0.95, -0.70, 0.28), (0.95, 0.0, 0.30), (0.95, 0.70, 0.28)], 0.026, n_rad=10)
    parts.append((tv, tf, tuv, 0))
    # Hiking footstraps (4 longitudinal padded straps port/stbd on cockpit sole)
    for sx in (-1.65, -0.70):
        for sy in (-0.34, 0.34):
            hv, hf, huv = tube_along(
                [(sx - 0.35, sy, 0.055), (sx, sy, 0.095), (sx + 0.35, sy, 0.055)],
                0.018,
                n_rad=8,
            )
            parts.append((hv, hf, huv, 2))
    # Aft mainsheet bridle wire across transom hull corners
    bv, bf, buv = tube_along([(-2.44, -0.68, 0.23), (-2.46, 0.0, 0.33), (-2.44, 0.68, 0.23)], 0.008, n_rad=6)
    parts.append((bv, bf, buv, 1))
    # Jib tracks + cars on foredeck
    for sy in (-0.36, 0.36):
        jv, jf, juv = tube_along([(0.95, sy, 0.31), (1.42, sy * 0.85, 0.32)], 0.012, n_rad=6)
        parts.append((jv, jf, juv, 1))
    # Shroud chainplate tangs at outer wing roots
    for sy in (-0.83, 0.83):
        cv, cf, cuv = tube_along([(0.12, sy, 0.24), (0.12, sy, 0.34)], 0.016, n_rad=6)
        parts.append((cv, cf, cuv, 1))

    # Gennaker launcher: hi-vis sock along foredeck + white hoop at bow
    lv, lf, luv = tube_along(
        [(2.38, 0.0, 0.34), (1.85, 0.03, 0.36), (1.25, 0.05, 0.37), (0.72, 0.02, 0.36)],
        [0.055, 0.085, 0.095, 0.070], n_rad=14)
    parts.append((lv, lf, luv, 3))
    hoop = [(2.30, -0.20, 0.30), (2.36, -0.12, 0.46), (2.38, 0.0, 0.52),
            (2.36, 0.12, 0.46), (2.30, 0.20, 0.30)]
    hv2, hf2, huv2 = tube_along(boat_cad.catmull_rom(hoop, per_seg=4), 0.028, n_rad=12)
    parts.append((hv2, hf2, huv2, 4))
    # Centre spine / traveller structure in cockpit
    sv2, sf2, suv2 = tube_along([(-2.35, 0.0, 0.16), (-1.2, 0.0, 0.15), (-0.15, 0.0, 0.18)], 0.030, n_rad=10)
    parts.append((sv2, sf2, suv2, 0))

    fv, ff, fuv, fmi = merge_parts(parts)
    boat_cad.new_mesh_obj(
        "CockpitFittings",
        fv,
        ff,
        uvs=fuv,
        mats=[mats["carbon"], mats["metal"], mats["grip"], mats["launcher"], mats["wing"]],
        mat_idx=fmi,
        parent=parent,
    )


def build_appendages(
    mats: dict[str, bpy.types.Material],
    pivots: dict[str, bpy.types.Object],
    parent: bpy.types.Object,
) -> None:
    """High-aspect centerboard (draft = 1.50 m) and transom-mounted rudder + tiller."""
    # Centerboard parented under Pivot_Centerboard at (0.3493, 0.0, 0.0)
    piv_cb = pivots["Pivot_Centerboard"]
    cb = boat_cad.build_swept_foil(
        "Centerboard",
        [(0.02, 0.0, 0.42), (-0.01, 0.0, -0.50), (-0.06, 0.0, -1.20), (-0.10, 0.0, -1.437)],
        [0.36, 0.33, 0.27, 0.19],
        [0.11, 0.105, 0.10, 0.09],
        le_fraction=0.35,
        n_chord=24,
        mat=mats["carbon"],
        collection="EXPORT_HULL",
    )
    cb.parent = piv_cb
    # Board-case collar merged as its own mesh bridging board to hull trunk
    # (closes the detached hull-gap; board passes through its case slot).
    cv, cf, cuv = tube_along([(0.3493, 0.0, 0.02), (0.3493, 0.0, 0.12), (0.3493, 0.0, 0.20), (0.34, 0.0, 0.34)],
                             [0.17, 0.16, 0.14, 0.12], n_rad=14)
    collar = boat_cad.new_mesh_obj("Centerboard_Collar", cv, cf, uvs=cuv, mats=[mats["wing"]], parent=parent)
    collar.scale = (1.6, 0.45, 1.0)
    bpy.context.view_layer.update()
    join_into(cb, collar)

    # Transom-hung rudder assembly parented under Pivot_Rudder at (-2.495, 0.0, 0.16)
    piv_rud = pivots["Pivot_Rudder"]
    rud = boat_cad.build_swept_foil(
        "Rudder_Blade",
        [(-0.07, 0.0, 0.24), (-0.10, 0.0, -0.45), (-0.14, 0.0, -0.92)],
        [0.27, 0.22, 0.16],
        [0.11, 0.105, 0.10],
        le_fraction=0.35,
        n_chord=24,
        mat=mats["carbon"],
        collection="EXPORT_HULL",
    )
    rud.parent = piv_rud
    # Rudder head arm reaching the transom (blade-to-hull bridge)
    av, af, auv = tube_along([(0.0, 0.0, -0.06), (-0.03, 0.0, 0.04), (-0.06, 0.0, 0.18), (-0.08, 0.0, 0.22)],
                             0.032, n_rad=12)
    head = boat_cad.new_mesh_obj("Rudder_Head", av, af, uvs=auv, mats=[mats["carbon"]], parent=piv_rud)
    join_into(rud, head)

    # Rudder stock/cassette + curved carbon tiller + twin hinged extensions
    rparts = []
    sv, sf, suv = tube_along([(-0.06, 0.0, 0.02), (-0.06, 0.0, 0.26)], 0.036, n_rad=14)
    rparts.append((sv, sf, suv, 0))
    # Pintle brackets connecting to transom x=0 in Pivot_Rudder frame
    for pz in (-0.06, 0.22):
        pv, pf, puv = tube_along([(0.02, 0.0, pz), (-0.02, 0.0, pz), (-0.08, 0.0, pz)], 0.026, n_rad=10)
        rparts.append((pv, pf, puv, 1))
    rv, rf, ruv, rmi = merge_parts(rparts)
    rh = boat_cad.new_mesh_obj("Rudder_Hardware", rv, rf, uvs=ruv, mats=[mats["carbon"], mats["metal"]], mat_idx=rmi, parent=piv_rud)
    rh.parent = piv_rud
    # Driven node per contract/driver: Tiller EMPTY in PIVOTS, child of
    # Pivot_Rudder on the stock axis; bar + extensions are its mesh children
    # so driven yaw carries them (GlbHardwareDriver finds exact "Tiller").
    tiller = bpy.data.objects.new("Tiller", None)
    boat_cad.link_to_collection(tiller, "PIVOTS")
    tiller.parent = piv_rud
    tiller.location = (0.0, 0.0, 0.0)
    til_pts = [(-0.06, 0.0, 0.26), (0.20, 0.0, 0.29), (0.95, 0.0, 0.27)]
    tv, tf, tuv = tube_along(boat_cad.catmull_rom(til_pts, per_seg=4), [0.020, 0.018, 0.016], n_rad=12)
    # stock link down to the gudgeon line so the bar seats on the hardware
    kv, kf, kuv = tube_along([(-0.06, 0.0, 0.26), (-0.06, 0.0, 0.10), (-0.03, 0.0, -0.02), (0.0, 0.0, -0.06)], 0.020, n_rad=10)
    bv2, bf2, buv2, bmi2 = merge_parts([(tv, tf, tuv, 0), (kv, kf, kuv, 0)])
    tiller_bar = boat_cad.new_mesh_obj("Tiller_Bar", bv2, bf2, uvs=buv2, mats=[mats["carbon"]], mat_idx=bmi2, parent=tiller)
    ext_parts = []
    for sy in (1.0, -1.0):
        ev, ef, euv = tube_along([(0.95, 0.0, 0.27), (0.62, sy * 0.92, 0.29)], 0.010, n_rad=10)
        ext_parts.append((ev, ef, euv, 0))
    ev, ef, euv, emi = merge_parts(ext_parts)
    ext_ob = boat_cad.new_mesh_obj("Tiller_Extensions", ev, ef, uvs=euv, mats=[mats["carbon"]], mat_idx=emi, parent=tiller)
    join_into(tiller_bar, ext_ob)  # extensions follow Tiller yaw as one mesh


def build_rig(
    mats: dict[str, bpy.types.Material],
    pivots: dict[str, bpy.types.Object],
    parent: bpy.types.Object,
) -> None:
    """8.40 m spar (~8.73 m air draft) tapered carbon mast + double swept spreaders + boom w/ gnav + wire shrouds/forestay."""
    piv_mast = pivots["Pivot_Mast"]
    # Mast base at (0.5988, 0.0, 0.33) in world -> (0,0,0) under piv_mast
    mast_h = 8.40
    rake_rad = math.radians(2.5)
    n_m = 24
    m_pts = []
    m_chords = []
    m_tcs = []
    for i in range(n_m):
        t = i / (n_m - 1)
        dz = t * mast_h
        dx = -math.sin(rake_rad) * dz
        m_pts.append((dx, 0.0, dz))
        m_chords.append(0.115 * (1.0 - 0.45 * t))
        m_tcs.append(0.55)
    mast = boat_cad.build_swept_foil("Mast", m_pts, m_chords, m_tcs, le_fraction=0.45, n_chord=24, mat=mats["carbon"], collection="RIG_REFERENCE")
    mast.parent = piv_mast

    # Boom under Pivot_Boom at (0.55, 0.0, 0.86)
    piv_boom = pivots["Pivot_Boom"]
    # Boom tube sits 100 mm below Pivot_Boom (catalog pivot kept); gooseneck ~0.76 m above WL, slight rise aft
    bv, bf, buv = tube_along([(0.0, 0.0, -0.10), (-2.72, 0.0, -0.02)], [0.042, 0.031], n_rad=16)
    boom_ob = boat_cad.new_mesh_obj("Boom", bv, bf, uvs=buv, mats=[mats["carbon"]], parent=piv_boom)
    boom_ob.parent = piv_boom

    # Spreaders & gnav strut + standing rigging wires
    spreader_parts = []
    for z_frac, span_y, sweep_x in ((0.42, 0.56, -0.22), (0.72, 0.42, -0.18)):
        zd = z_frac * mast_h
        xd = -math.sin(rake_rad) * zd
        for sy in (1.0, -1.0):
            sv, sf, suv = tube_along([(xd, 0.0, zd), (xd + sweep_x, sy * span_y, zd + 0.04)], [0.018, 0.011], n_rad=8)
            spreader_parts.append((sv, sf, suv, 0))
    # Gnav (reverse compression strut above boom to mast)
    sv_g, sf_g, suv_g = tube_along([(-1.00, 0.0, 0.40), (0.0, 0.0, 1.15)], [0.020, 0.020], n_rad=8)
    spreader_parts.append((sv_g, sf_g, suv_g, 1))

    spv, spf, spuv, spmi = merge_parts(spreader_parts)
    boat_cad.new_mesh_obj("Mast_Spreaders", spv, spf, uvs=spuv, mats=[mats["carbon"], mats["metal"]], mat_idx=spmi, parent=piv_mast)

    # Wire rigging (in world/hull space)
    mx, mz = 0.5988, 0.33
    hounds_z = mz + 0.80 * mast_h
    hounds_x = mx - math.sin(rake_rad) * (0.80 * mast_h)
    top_z = mz + 0.98 * mast_h
    top_x = mx - math.sin(rake_rad) * (0.98 * mast_h)
    sp1_z = mz + 0.42 * mast_h
    sp1_x = mx - math.sin(rake_rad) * (0.42 * mast_h) - 0.22
    sp2_z = mz + 0.72 * mast_h
    sp2_x = mx - math.sin(rake_rad) * (0.72 * mast_h) - 0.18

    wires = [
        ((hounds_x, 0.0, hounds_z), (2.46, 0.0, 0.33)),             # Forestay
        ((top_x, 0.0, top_z), (3.43, 0.0, 0.37)),                   # Topmast headstay to sprit
        ((2.46, 0.0, 0.16), (3.43, 0.0, 0.37)),                     # Bowsprit bobstay
    ]
    for sy in (1.0, -1.0):
        # Cap shroud: hounds -> upper spreader -> lower spreader -> hull chainplate
        wires.append(((top_x, 0.0, top_z), (sp2_x, sy * 0.42, sp2_z + 0.04)))
        wires.append(((sp2_x, sy * 0.42, sp2_z + 0.04), (sp1_x, sy * 0.56, sp1_z + 0.04)))
        wires.append(((sp1_x, sy * 0.56, sp1_z + 0.04), (0.12, sy * 0.83, 0.33)))
        # Lower shroud: lower spreader root -> chainplate
        wires.append(((mx - math.sin(rake_rad) * 0.42 * mast_h, 0.0, sp1_z), (0.12, sy * 0.83, 0.33)))
        # Aft trapeze wire hanging to gunwale
        wires.append(((hounds_x, 0.0, hounds_z), (-0.75, sy * 0.88, 0.32)))

    wire_parts = []
    for p0, p1 in wires:
        wv, wf, wuv = tube_along([p0, p1], 0.0045, n_rad=6)
        wire_parts.append((wv, wf, wuv, 0))
    mv, mf, muv, mmi = merge_parts(wire_parts)
    boat_cad.new_mesh_obj("Rig_Stays", mv, mf, uvs=muv, mats=[mats["metal"]], mat_idx=mmi, parent=parent)

    # Sails in RIG_REFERENCE only (bake owns animated sails in Unity):
    # square-top main, jib, gennaker as cambered thin solids.
    def sail(name, luff, leech, camber, mat):
        nu_s, nv_s = 14, 10
        verts, faces, uvs = [], [], []
        for layer, dy in ((0, 0.004), (1, -0.004)):
            for i in range(nu_s):
                t = i / (nu_s - 1)
                a = [luff[0] + (luff[2] - luff[0]) * t, 0.0, luff[1] + (luff[3] - luff[1]) * t]
                b = [leech[0] + (leech[2] - leech[0]) * t, 0.0, leech[1] + (leech[3] - leech[1]) * t]
                for j in range(nv_s):
                    w = j / (nv_s - 1)
                    x = a[0] * (1 - w) + b[0] * w
                    z = a[2] * (1 - w) + b[2] * w
                    y = camber * math.sin(math.pi * w) * (1 - 0.35 * t) + dy
                    verts.append((x, y, z)); uvs.append((w, t))
        n_plane = nu_s * nv_s
        for i in range(nu_s - 1):
            for j in range(nv_s - 1):
                a = i * nv_s + j; b = a + 1; c = a + nv_s + 1; d = a + nv_s
                faces.append((a, b, c, d))
                ab, bb, cb, db = n_plane + a, n_plane + b, n_plane + c, n_plane + d
                faces.append((ab, db, cb, bb))
        for i in range(nu_s - 1):
            for j_edge in (0, nv_s - 1):
                a = i * nv_s + j_edge; b = (i + 1) * nv_s + j_edge
                faces.append((a, b, n_plane + b, n_plane + a))
        for j in range(nv_s - 1):
            for i_edge in (0, nu_s - 1):
                a = i_edge * nv_s + j; b = i_edge * nv_s + j + 1
                faces.append((a, b, n_plane + b, n_plane + a))
        ob = boat_cad.new_mesh_obj(name, verts, faces, uvs=uvs, mats=[mat], parent=parent)
        boat_cad.link_to_collection(ob, "RIG_REFERENCE")
        return ob

    # main: tack/gooseneck -> head (square top), clew -> head aft corner
    sail("MainSail", (0.52, 0.80, 0.24, 8.58), (-2.17, 0.86, -0.62, 8.50), 0.16, mats["sail_main"])
    sail("JibSail", (2.42, 0.38, 0.34, 7.05), (0.78, 0.98, 0.10, 6.95), 0.10, mats["sail_jib"])
    sail("GennakerSail", (3.43, 0.40, 0.26, 8.45), (-0.95, 1.25, -0.05, 8.30), 0.55, mats["sail_gennaker"])



def main() -> None:
    out_blend = None
    if "--" in sys.argv:
        tail = sys.argv[sys.argv.index("--") + 1:]
        if tail:
            out_blend = os.path.abspath(tail[0])
    if out_blend is None:
        out_blend = str(Path(__file__).resolve().parents[1] / "workspace" / "49er" / "master.blend")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scn = bpy.context.scene
    scn.unit_settings.system = "METRIC"

    mats = {
        "hull": boat_cad.mat_gelcoat("Mat_Hull_Gelcoat", (0.95, 0.96, 0.98), rough=0.14, coat=0.85),
        "stripe": boat_cad.mat_gelcoat("Mat_Hull_Stripe", (0.45, 0.55, 0.65), rough=0.16, coat=0.90),
        "nonskid": boat_cad.mat_nonskid_deck("Mat_Deck_Nonskid", (0.78, 0.80, 0.83), rough=0.82),
        "carbon": boat_cad.mat_carbon_fiber("Mat_Carbon", (0.025, 0.028, 0.032), rough=0.25),
        "grip": boat_cad.mat_nonskid_deck("Mat_Grip", (0.05, 0.05, 0.055), rough=0.90),
        "tramp": boat_cad.mat_nonskid_deck("Mat_Trampoline", (0.10, 0.11, 0.12), rough=0.88),
        "wing": boat_cad.mat_gelcoat("Mat_Wing_Composite", (0.93, 0.94, 0.96), rough=0.30, coat=0.4),
        "launcher": boat_cad.mat_gelcoat("Mat_Launcher_Sock", (0.72, 0.95, 0.10), rough=0.55, coat=0.0),
        "sail_main": boat_cad.mat_gelcoat("Mat_Sail_Main", (0.92, 0.93, 0.95), rough=0.60, coat=0.0),
        "sail_jib": boat_cad.mat_gelcoat("Mat_Sail_Jib", (0.88, 0.90, 0.93), rough=0.60, coat=0.0),
        "sail_gennaker": boat_cad.mat_gelcoat("Mat_Sail_Gennaker", (0.85, 0.16, 0.14), rough=0.60, coat=0.0),
        "metal": boat_cad.mat_metal("Mat_Stainless", (0.78, 0.80, 0.84), rough=0.22),
    }

    # Reviewer found Mat_Carbon/Mat_Trampoline reading light grey: pin the
    # Principled base colors explicitly dark regardless of node defaults.
    for _name, _rgb in (("Mat_Carbon", (0.025, 0.028, 0.032)), ("Mat_Trampoline", (0.10, 0.11, 0.12))):
        _m = bpy.data.materials.get(_name)
        if _m:
            _m.diffuse_color = (*_rgb, 1.0)
            for _n in _m.node_tree.nodes:
                if _n.type == "BSDF_PRINCIPLED" and not _n.inputs["Base Color"].links:
                    _n.inputs["Base Color"].default_value = (*_rgb, 1.0)

    root = bpy.data.objects.new("49er", None)
    scn.collection.objects.link(root)

    for _c in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH"):
        boat_cad.ensure_collection(_c)
    piv_list = boat_cad.place_pivots(SPEC_PIVOTS_GLTF, parent=root, loa=LOA, collection="PIVOTS")
    pivots = {p.name: p for p in piv_list}

    build_49er_hull(mats, root)
    build_wings_and_tramps(mats, root)
    build_deck_fittings(mats, root)
    build_appendages(mats, pivots, root)
    build_rig(mats, pivots, root)

    # Master contract collections: membership decides hull-only export.
    export_names = {"Hull", "Wings", "Bowsprit", "CockpitFittings",
                    "Centerboard", "Rudder_Blade",
                    "Rudder_Hardware", "Tiller_Bar"}
    rig_names = {"Mast", "Boom", "Mast_Spreaders", "Rig_Stays",
                 "MainSail", "JibSail", "GennakerSail"}
    for ob in list(bpy.data.objects):
        if ob.name in export_names:
            boat_cad.link_to_collection(ob, "EXPORT_HULL")
        elif ob.name in rig_names:
            boat_cad.link_to_collection(ob, "RIG_REFERENCE")
        elif ob.name in SPEC_PIVOTS_GLTF or ob.name == "Tiller":
            boat_cad.link_to_collection(ob, "PIVOTS")

    os.makedirs(os.path.dirname(out_blend), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out_blend, compress=True)
    print(f"built 49er -> {out_blend}", flush=True)


main()
