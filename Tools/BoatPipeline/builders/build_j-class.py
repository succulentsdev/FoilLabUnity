"""Procedural J-Class blockout: 2012 Rainbow JKZ1 (Dykstra) (bpy).

Blockout generator only (master contract, ArtSource/blend/README.md): seeds
ArtSource/blend/j-class/JClass_master.blend once; never regenerates over
hand-finished master geometry.

1 unit = 1 m, +X bow, -X stern, +Y port, +Z up, Z = 0 static waterline.
Origin X keeps the legacy catalog mast datum (Pivot_Mast x = +2.4) so the
class-bake alignment does not move; hull spans x -21.59 (counter tip) to
+18.30 (stem), LOA 39.89 m.

Identity/dimensions (refs-library.md, 02-master-plan.md, D9 default):
  2012 Rainbow JKZ1: LOA 39.89 (JCA), LWL 26.87 (JCA), beam 6.42 (JCA),
  draft 4.90 (Dykstra/HJB), air draft 53.64 m (176 ft reported).
  Mast spar 51.7 m is DERIVED (air draft minus step height) and flagged
  unverified: published "mast 55.5 m" conflicts with the 176 ft air draft.
Hull form: station table traced from Dykstra GA side/plan
(drawing_ga_side_plan.jpg) for sheer/counter/spoon bow and plan, section
fullness from 1934 lines body plan (form only, scaled to 2012 dims).
Keel/rudder form: classmate haul-outs (Velsheda/Endeavour), labeled
substitution; no Rainbow underwater reference exists.
Waterline: keel bottom z = -4.90, so waterlineOffsetY = 4.90. The Unity
catalog waterlineY = 1.30 disagrees by 3.60 m and is the stale value;
registration must accept that drift deliberately (not done here).

Run: blender -b --python build_j-class.py -- [out.blend]
 or: python3 Tools/BoatPipeline/boat_pipeline.py build j-class
"""
from __future__ import annotations

import math
import os
import sys
from pathlib import Path

import bpy
import numpy as np

_HERE = str(Path(__file__).resolve().parent)
BOAT_BLENDER_DIR = os.environ.get("BOAT_BLENDER_DIR") or str(Path(__file__).resolve().parents[1] / "blender")
for _d in (BOAT_BLENDER_DIR, _HERE):
    if _d not in sys.path:
        sys.path.insert(0, _d)

import boat_cad  # noqa: E402

LOA = 39.89
BEAM = 6.42
DRAFT = 4.90
X_BOW = 18.30
X_STERN = X_BOW - LOA  # -21.59
MAST_X = 2.40
STEP_Z = 1.95
AIR_DRAFT = 53.64
MAST_SPAR = 51.70  # derived, unverified (see header)
BOOM_Z = 3.15
BOOM_LEN = 19.6

SPEC_PIVOTS_GLTF = {
    "Pivot_Mast": [MAST_X, STEP_Z, 0.0],
    "Pivot_Boom": [MAST_X, BOOM_Z, 0.0],
    "Pivot_Rudder": [-11.20, -0.55, 0.0],
}

# Station table, stern -> bow. x (m, mast datum), halfBreadth, sheer z.
# Round-2 (review P0-1): centreline profile is a separate piecewise-linear
# table so the waterline crossings land exactly at x -15.37 / +11.50
# (LWL 26.87) instead of the round-1 pchip profile that immersed 31.80 m.
STATIONS = [
    # x,      halfBreadth, sheer
    (-21.59, 0.04, 2.06),
    (-20.80, 0.85, 1.98),
    (-19.50, 1.55, 1.90),
    (-18.00, 2.15, 1.84),
    (-16.50, 2.60, 1.80),
    (-15.00, 2.88, 1.77),
    (-13.50, 3.04, 1.75),
    (-12.00, 3.13, 1.74),
    (-10.00, 3.19, 1.73),
    (-7.50, 3.21, 1.72),
    (-5.00, 3.21, 1.72),
    (-2.50, 3.19, 1.72),
    (0.00, 3.15, 1.73),
    (2.50, 3.06, 1.74),
    (5.00, 2.90, 1.77),
    (7.50, 2.65, 1.82),
    (9.50, 2.34, 1.88),
    (11.00, 2.02, 1.94),
    (12.50, 1.66, 2.00),
    (14.00, 1.28, 2.07),
    (15.50, 0.90, 2.15),
    (16.80, 0.55, 2.24),
    (17.80, 0.24, 2.33),
    (18.30, 0.03, 2.39),
]

# Centreline profile (x, keel z): counter underside -> waterline stern
# (-15.37, 0) -> counter/rudder-top underside -> steep keel trailing-edge
# hinge face at x ~-11.1 -> ballast keel bottom -> cutaway forefoot ->
# waterline bow (+11.50, 0) -> spoon stem. Aft of the hinge face the hull
# loft only occupies the counter above the rudder, so the blade (which
# forms the keel trailing edge) is exposed, per GA/classmate haul-outs.
PROFILE = [
    (-21.59, 1.80), (-20.80, 1.45), (-19.50, 1.02), (-18.00, 0.58),
    (-16.50, 0.16), (-15.37, 0.00), (-14.50, -0.28), (-13.50, -0.18),
    (-12.50, 0.25), (-11.60, 0.85), (-11.25, 1.05), (-11.05, -4.55),
    (-10.00, -4.72), (-7.50, -4.82), (-5.00, -4.90), (-2.50, -4.90),
    (0.00, -4.90), (2.50, -4.85), (5.00, -4.62), (7.00, -4.15),
    (8.50, -3.45), (9.50, -2.65), (10.50, -1.65), (11.50, 0.00),
    (12.50, 0.55), (14.00, 1.05), (15.50, 1.45), (16.80, 1.78),
    (17.80, 2.05), (18.30, 2.28),
]


def _interp(col: int, x: float) -> float:
    xs = [s[0] for s in STATIONS]
    ys = [s[col] for s in STATIONS]
    return boat_cad.pchip_interp(list(zip(xs, ys)), x)


def half_breadth(x: float) -> float:
    # Trim so the HULL (not the cove stripe) measures the 6.42 m beam.
    return max(0.02, _interp(1, x)) * 1.031


def sheer_z(x: float) -> float:
    return _interp(2, x)


def keel_z(x: float) -> float:
    xs = [p[0] for p in PROFILE]
    zs = [p[1] for p in PROFILE]
    return float(np.interp(x, xs, zs))


def tube(pts, radii, n_rad=10):
    """Tapered tube along a polyline; returns (verts, faces, uvs)."""
    P = [np.asarray(p, dtype=float) for p in pts]
    if isinstance(radii, (int, float)):
        r_arr = [float(radii)] * len(P)
    else:
        r_arr = [float(v) for v in np.interp(np.linspace(0, 1, len(P)),
                                             np.linspace(0, 1, len(radii)), radii)]
    rings = []
    for i, p in enumerate(P):
        tan = (P[1] - P[0]) if i == 0 else (P[-1] - P[-2]) if i == len(P) - 1 else (P[i + 1] - P[i - 1])
        tan = tan / max(float(np.linalg.norm(tan)), 1e-9)
        up = np.array([0.0, 0.0, 1.0]) if abs(tan[2]) < 0.9 else np.array([1.0, 0.0, 0.0])
        side = np.cross(up, tan)
        side = side / max(float(np.linalg.norm(side)), 1e-9)
        ortho = np.cross(tan, side)
        rings.append([tuple(p + side * (r_arr[i] * math.cos(2 * math.pi * k / n_rad))
                            + ortho * (r_arr[i] * math.sin(2 * math.pi * k / n_rad)))
                      for k in range(n_rad)])
    verts, faces, uvs, _ = boat_cad.loft_rings(rings, close_ring=True)
    return verts, faces, uvs


def merge(parts):
    """parts: (verts, faces, uvs, mat_idx) -> merged with per-face mat idx."""
    verts, faces, uvs, mat_idx = [], [], [], []
    for pv, pf, puv, mi in parts:
        off = len(verts)
        verts.extend(pv)
        uvs.extend(puv)
        for f in pf:
            faces.append(tuple(i + off for i in f))
            mat_idx.append(mi)
    return verts, faces, uvs, mat_idx


def box(name, center, size, mat, collection="EXPORT_HULL", parent=None, bevel=0.0):
    bpy.ops.mesh.primitive_cube_add(location=center)
    ob = bpy.context.active_object
    ob.name = name
    ob.dimensions = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel > 0:
        mod = ob.modifiers.new("Bevel", "BEVEL")
        mod.width = bevel
        mod.segments = 3
        bpy.context.view_layer.objects.active = ob
        bpy.ops.object.modifier_apply(modifier=mod.name)
    if not ob.data.uv_layers:
        ob.data.uv_layers.new(name="UVMap")
    if mat is not None:
        ob.data.materials.append(mat)
    for col in list(ob.users_collection):
        col.objects.unlink(ob)
    boat_cad.link_to_collection(ob, collection)
    if parent is not None:
        ob.parent = parent
    return ob


def cylinder(name, center, radius, depth, mat, collection="EXPORT_HULL",
             parent=None, vertices=20, rotation=(0.0, 0.0, 0.0)):
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices, radius=radius, depth=depth,
                                        location=center, rotation=rotation)
    ob = bpy.context.active_object
    ob.name = name
    if not ob.data.uv_layers:
        ob.data.uv_layers.new(name="UVMap")
    if mat is not None:
        ob.data.materials.append(mat)
    for col in list(ob.users_collection):
        col.objects.unlink(ob)
    boat_cad.link_to_collection(ob, collection)
    if parent is not None:
        ob.parent = parent
    return ob


# ---------------------------------------------------------------- hull loft

def build_hull(mats, parent):
    """Wineglass-section loft: dark topsides/bottom, teak deck by segment."""
    n_x = 220
    n_side = 24          # keel -> sheer, per side
    n_deck = 20          # sheer -> sheer across the crowned deck
    xs = np.linspace(X_STERN, X_BOW, n_x)
    rings = []
    for x in xs:
        hb = half_breadth(float(x))
        zs = sheer_z(float(x))
        zk = keel_z(float(x))
        # Section fullness: fuller amidships, finer V at the ends.
        u = (x - X_STERN) / LOA
        full = 0.42 + 0.30 * math.sin(math.pi * min(max(u, 0.0), 1.0)) ** 0.7
        port = []
        for k in range(n_side):
            s = k / (n_side - 1)              # 0 keel .. 1 sheer
            # Wineglass: narrow garboard, hollow bilge, max beam near sheer,
            # slight tumblehome in the last strake.
            y = hb * (math.sin(0.5 * math.pi * s ** 1.15) ** (1.75 - full))
            y *= 1.0 - 0.035 * max(0.0, s - 0.82) / 0.18
            z = zk + (zs - zk) * (s ** 1.28)
            if z < 0.0:
                # Wineglass: hollow bilge tapering to a narrow keel/ballast
                # (round-1 factor left a broad U: 1.48 m half-breadth at
                # z=-4.0; this gives ~0.35 m there, GA/classmate form).
                y *= 0.30 + 0.70 * math.exp(z / 1.90)
            port.append((float(x), float(y), float(z)))
        deck = []
        crown = 0.16 * min(1.0, hb / 3.0)
        for k in range(1, n_deck):
            t = k / n_deck
            y = hb * 0.965 * (1.0 - 2.0 * t)
            z = zs + crown * math.sin(math.pi * t)
            deck.append((float(x), float(y), float(z)))
        stbd = [(float(x), -y, z) for (_, y, z) in reversed(port)][:-1]
        rings.append(port + deck + stbd)

    verts, faces, uvs, seg = boat_cad.loft_rings(
        rings, close_ring=True,
        u_vals=[(float(x) - X_STERN) / LOA for x in xs])
    # Deck segments are the ring indices between the two sheer points.
    deck_lo = n_side - 1
    deck_hi = n_side + n_deck - 2
    mat_idx = [1 if deck_lo <= s <= deck_hi else 0 for s in seg]
    hull = boat_cad.new_mesh_obj(
        "Hull", verts, faces, uvs=uvs, mats=[mats["hull"], mats["deck"]],
        mat_idx=mat_idx, collection="EXPORT_HULL", parent=parent, sharp_deg=30.0)
    hull.parent = parent

    # Gold cove stripe + cap rail following the sheer, both sides.
    for side, sgn in (("Port", 1.0), ("Stbd", -1.0)):
        pts = [(float(x), sgn * (half_breadth(float(x)) * 0.952),
                sheer_z(float(x)) - 0.16) for x in np.linspace(-20.6, 17.9, 60)]
        v, f, uv = tube(pts, 0.030, n_rad=8)
        stripe = boat_cad.new_mesh_obj(f"CoveStripe_{side}", v, f, uvs=uv,
                                       mats=[mats["gold"]], collection="EXPORT_HULL",
                                       parent=parent)
        stripe.parent = parent
        pts = [(float(x), sgn * (half_breadth(float(x)) * 0.968),
                sheer_z(float(x)) + 0.035) for x in np.linspace(-20.9, 18.1, 60)]
        v, f, uv = tube(pts, 0.055, n_rad=8)
        rail = boat_cad.new_mesh_obj(f"CapRail_{side}", v, f, uvs=uv,
                                     mats=[mats["mahogany"]], collection="EXPORT_HULL",
                                     parent=parent)
        rail.parent = parent
    return hull


def join_group(name, objects):
    """Join objects into one mesh (materials preserved), rename, return it."""
    objects = [o for o in objects if o is not None]
    if len(objects) == 1:
        objects[0].name = name
        return objects[0]
    bpy.ops.object.select_all(action="DESELECT")
    for ob in objects:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.object.join()
    joined = bpy.context.active_object
    joined.name = name
    return joined


def build_rudder(mats, pivots):
    """Keel-hung rudder forming the keel trailing edge (classmate form).

    Round-2: blade sits aft of the hull hinge face (profile x ~-11.1), so
    it is exposed below the counter instead of buried in the loft.
    Pivot-local coords; pivot world (-11.20, 0, -0.55).
    """
    piv = pivots["Pivot_Rudder"]
    profile = [  # (x, z) local, clockwise from top-front; world x = local-11.2
        (0.15, 2.20), (0.08, 1.20), (0.02, 0.00), (-0.05, -1.60),
        (-0.12, -3.20), (-0.25, -4.10), (-0.80, -4.35), (-1.75, -4.28),
        (-2.15, -3.40), (-2.30, -1.80), (-2.25, -0.20), (-2.00, 0.55),
        (-1.40, 1.35), (-0.50, 2.05),
    ]
    rings = []
    for y, shrink in ((-0.11, 0.82), (-0.055, 1.0), (0.055, 1.0), (0.11, 0.82)):
        cx = sum(p[0] for p in profile) / len(profile)
        rings.append([(cx + (px - cx) * shrink, y, pz) for (px, pz) in profile])
    verts, faces, uvs, _ = boat_cad.loft_rings(rings, close_ring=True)
    blade = boat_cad.new_mesh_obj("Rudder", verts, faces, uvs=uvs,
                                  mats=[mats["hull"]], collection="EXPORT_HULL",
                                  parent=piv, sharp_deg=35.0)
    blade.parent = piv
    # Hinge pintle straps bridging blade leading edge to the keel face.
    straps = []
    for i, lz in enumerate((0.60, -1.10, -2.80)):
        v, f, uv = tube([(0.30, 0.0, lz), (0.0, 0.0, lz)], 0.055, n_rad=8)
        strap = boat_cad.new_mesh_obj(f"Rudder_Pintle_{i}", v, f, uvs=uv,
                                      mats=[mats["metal"]], collection="EXPORT_HULL",
                                      parent=piv)
        strap.parent = piv
        straps.append(strap)
    # Rudder stock up through the counter to the quadrant.
    v, f, uv = tube([(0.12, 0.0, 1.60), (0.20, 0.0, 3.30)], [0.11, 0.09], n_rad=14)
    stock = boat_cad.new_mesh_obj("RudderStock", v, f, uvs=uv, mats=[mats["metal"]],
                                  collection="EXPORT_HULL", parent=piv)
    stock.parent = piv
    join_group("Rudder", [blade, stock] + straps)


# ---------------------------------------------------------------- deck gear

def build_deck(mats, parent):
    # Low mahogany deckhouse aft of the mast (GA: spans x -10.2..-5.9).
    house = [box("Deckhouse", (-8.0, 0.0, 2.20), (4.6, 2.5, 1.05), mats["mahogany"],
                 parent=parent, bevel=0.16),
             box("Deckhouse_Roof", (-8.0, 0.0, 2.79), (4.9, 2.75, 0.14),
                 mats["deck_light"], parent=parent, bevel=0.06)]
    for i, wx in enumerate((-9.6, -8.5, -7.4, -6.4)):
        for side, sgn in (("Port", 1.0), ("Stbd", -1.0)):
            house.append(box(f"Deckhouse_Window_{side}_{i}", (wx, sgn * 1.26, 2.38),
                             (0.78, 0.04, 0.42), mats["glass"], parent=parent))
    join_group("Deckhouse", house)
    # Forward skylights / hatches on the flush deck.
    sky = []
    for i, hx in enumerate((6.5, 10.5, 14.0)):
        sky.append(box(f"Deck_Skylight_{i}", (hx, 0.0, sheer_z(hx) + 0.18),
                       (1.7, 1.15, 0.42), mats["mahogany"], parent=parent, bevel=0.08))
    sky.append(box("Deck_ForeHatch", (16.2, 0.0, sheer_z(16.2) + 0.12),
                   (1.15, 0.95, 0.30), mats["deck_light"], parent=parent, bevel=0.05))
    join_group("Deck_Skylights", sky)

    # Aft helm cockpit (GA inset: cockpit aft of deckhouse): sole, coaming,
    # wheel + pedestal, joined as one deck object.
    cockpit = [box("Cockpit_Sole", (-14.0, 0.0, 1.80), (5.4, 2.7, 0.22),
                   mats["deck_light"], parent=parent)]
    for side, sgn in (("Port", 1.0), ("Stbd", -1.0)):
        cockpit.append(box(f"Cockpit_Coaming_{side}", (-14.0, sgn * 1.48, 2.02),
                           (5.7, 0.28, 0.52), mats["mahogany"], parent=parent, bevel=0.07))
    cockpit.append(box("Cockpit_Coaming_Fwd", (-11.25, 0.0, 2.02), (0.28, 3.2, 0.52),
                       mats["mahogany"], parent=parent, bevel=0.07))
    cockpit.append(box("Deck_Helm_Pedestal", (-15.3, 0.0, 2.30), (0.55, 0.70, 1.05),
                       mats["mahogany"], parent=parent, bevel=0.08))
    bpy.ops.mesh.primitive_torus_add(major_radius=0.78, minor_radius=0.045,
                                     major_segments=36, minor_segments=10,
                                     location=(-15.65, 0.0, 2.90),
                                     rotation=(0.0, math.radians(90), 0.0))
    wheel = bpy.context.active_object
    wheel.name = "Deck_Helm_Wheel"
    if not wheel.data.uv_layers:
        wheel.data.uv_layers.new(name="UVMap")
    wheel.data.materials.append(mats["mahogany"])
    for col in list(wheel.users_collection):
        col.objects.unlink(wheel)
    boat_cad.link_to_collection(wheel, "EXPORT_HULL")
    wheel.parent = parent
    bpy.context.view_layer.objects.active = wheel
    wheel.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    wheel.select_set(False)
    cockpit.append(wheel)
    for k in range(6):
        a = k * math.pi / 3.0
        v, f, uv = tube([(-15.65, 0.0, 2.90),
                         (-15.65, 0.78 * math.cos(a), 2.90 + 0.78 * math.sin(a))],
                        0.028, n_rad=8)
        spoke = boat_cad.new_mesh_obj(f"Deck_Helm_Spoke_{k}", v, f, uvs=uv,
                                      mats=[mats["metal"]], collection="EXPORT_HULL",
                                      parent=parent)
        spoke.parent = parent
        cockpit.append(spoke)
    join_group("Deck_Cockpit_Helm", cockpit)

    # Winch farm: representative pairs (refs thin; layout flagged in NOTES).
    winches = []
    winch_x = (-11.8, -10.9, -1.2, 0.6, 4.6)
    for i, wx in enumerate(winch_x):
        for side, sgn in (("Port", 1.0), ("Stbd", -1.0)):
            wy = sgn * min(2.55, half_breadth(wx) - 0.55)
            wz = sheer_z(wx) - 0.06
            winches.append(cylinder(f"Deck_Winch_Plinth_{side}_{i}",
                                    (wx, wy, sheer_z(wx) + 0.10), 0.27, 0.08,
                                    mats["black"], parent=parent))
            winches.append(cylinder(f"Deck_Winch_{side}_{i}", (wx, wy, wz + 0.20),
                                    0.21, 0.72, mats["metal"], parent=parent))
            winches.append(cylinder(f"Deck_Winch_Top_{side}_{i}", (wx, wy, wz + 0.52),
                                    0.24, 0.09, mats["black"], parent=parent))
    join_group("Deck_Winches", winches)
    # Sheet tracks + cars, both side decks. Name avoids rig-classifier
    # substrings (genoa/jib/sail) so hull-only export keeps them.
    for side, sgn in (("Port", 1.0), ("Stbd", -1.0)):
        pts = [(float(x), sgn * (half_breadth(float(x)) - 0.42), sheer_z(float(x)) + 0.07)
               for x in np.linspace(-6.0, 8.0, 24)]
        v, f, uv = tube(pts, 0.035, n_rad=8)
        track = boat_cad.new_mesh_obj(f"SheetTrack_{side}", v, f, uvs=uv,
                                      mats=[mats["metal"]], collection="EXPORT_HULL",
                                      parent=parent)
        track.parent = parent
        car = box(f"SheetTrack_Car_{side}",
                  (1.0, sgn * (half_breadth(1.0) - 0.42), sheer_z(1.0) + 0.13),
                  (0.55, 0.22, 0.16), mats["black"], parent=parent, bevel=0.03)
        join_group(f"SheetTrack_{side}", [track, car])
    # Guardrail stanchions + top wire.
    for side, sgn in (("Port", 1.0), ("Stbd", -1.0)):
        parts = []
        rail_pts = []
        for x in np.linspace(-19.5, 17.2, 22):
            y = sgn * (half_breadth(float(x)) * 0.94)
            z = sheer_z(float(x))
            rail_pts.append((float(x), y, z + 0.78))
            v, f, uv = tube([(float(x), y, z), (float(x), y, z + 0.78)], 0.022, n_rad=6)
            parts.append((v, f, uv, 0))
        v, f, uv = tube(rail_pts, 0.014, n_rad=6)
        parts.append((v, f, uv, 0))
        v, f, uv, mi = merge(parts)
        rail = boat_cad.new_mesh_obj(f"Guardrail_{side}", v, f, uvs=uv,
                                     mats=[mats["metal"]], mat_idx=mi,
                                     collection="EXPORT_HULL", parent=parent)
        rail.parent = parent
    # Step casting at the mast (hardware; name avoids rig classifier words).
    cylinder("Step_Casting", (MAST_X, 0.0, STEP_Z - 0.12), 0.42, 0.34,
             mats["black"], parent=parent)
    # Driven furler drum at the forestay tack (decision recorded in NOTES:
    # Unity GlbHardwareDriver spins exact-name Furler_Drum with JibFurl).
    furler_piv = bpy.data.objects.new("Furler_Drum", None)
    furler_piv.location = (X_BOW - 0.55, 0.0, sheer_z(X_BOW - 0.55) + 0.22)
    boat_cad.link_to_collection(furler_piv, "EXPORT_HULL")
    furler_piv.parent = parent
    cylinder("Deck_FurlerDrumMesh", (0.0, 0.0, 0.0), 0.16, 0.34,
             mats["black"], parent=furler_piv)


# ---------------------------------------------------------------- rig (ref)

def build_rig(mats, pivots, parent):
    piv_mast = pivots["Pivot_Mast"]
    rake = math.radians(1.4)
    mast = boat_cad.build_mast("Mast", (0.0, 0.0, 0.0), MAST_SPAR,
                               chord_base=0.62, chord_top=0.30,
                               thickness_ratio=0.55, rake_deg=1.4,
                               mat=mats["spar"], collection="RIG_REFERENCE")
    mast.parent = piv_mast
    top_x = MAST_X - math.sin(rake) * MAST_SPAR
    top_z = STEP_Z + math.cos(rake) * MAST_SPAR

    piv_boom = pivots["Pivot_Boom"]
    v, f, uv = tube([(0.0, 0.0, 0.0), (-BOOM_LEN, 0.0, 0.55)], [0.21, 0.13], n_rad=16)
    boom = boat_cad.new_mesh_obj("Boom", v, f, uvs=uv, mats=[mats["spar"]],
                                 collection="RIG_REFERENCE", parent=piv_boom)
    boom.parent = piv_boom

    # Sails from the Dykstra sailplan proportions (reference only).
    main_sail = boat_cad.build_sail("MainSail",
                        (MAST_X - 0.25, 0.0, BOOM_Z + 0.25),
                        (top_x - 0.15, 0.0, top_z - 1.2),
                        (MAST_X - BOOM_LEN + 0.3, 0.0, BOOM_Z + 0.75),
                        camber=0.055, mat=mats["sail"], collection="RIG_REFERENCE")
    genoa = boat_cad.build_sail("Genoa",
                        (X_BOW - 0.55, 0.0, sheer_z(X_BOW - 0.55) + 0.15),
                        (MAST_X - math.sin(rake) * 44.0, 0.0, STEP_Z + 44.0),
                        (-3.4, 0.0, 3.6),
                        camber=0.07, mat=mats["sail"], collection="RIG_REFERENCE")
    main_sail.parent = parent
    genoa.parent = parent

    # Standing rigging: forestay, backstay, shrouds + 3 spreader levels.
    parts = []
    def stay(a, b, r=0.028):
        v, f, uv = tube([a, b], r, n_rad=6)
        parts.append((v, f, uv, 0))
    stay((top_x, 0.0, top_z - 0.6), (X_BOW - 0.45, 0.0, sheer_z(X_BOW - 0.45) + 0.1), 0.035)
    stay((top_x, 0.0, top_z - 0.6), (X_STERN + 0.7, 0.0, sheer_z(X_STERN + 0.7) + 0.15), 0.035)
    for frac, spread in ((0.30, 2.55), (0.55, 2.15), (0.78, 1.55)):
        hz = STEP_Z + frac * MAST_SPAR
        hx = MAST_X - math.sin(rake) * frac * MAST_SPAR
        for sgn in (1.0, -1.0):
            stay((hx, 0.0, hz), (hx - 0.35, sgn * spread, hz + 0.25), 0.045)  # spreader
            stay((hx - 0.35, sgn * spread, hz + 0.25),
                 (MAST_X - 1.15, sgn * (half_breadth(MAST_X - 1.15) - 0.18),
                  sheer_z(MAST_X - 1.15) + 0.05), 0.030)
    for sgn in (1.0, -1.0):  # cap shrouds
        stay((top_x, 0.0, top_z - 1.0),
             (MAST_X - 1.35, sgn * (half_breadth(MAST_X - 1.35) - 0.18),
              sheer_z(MAST_X - 1.35) + 0.05), 0.032)
    v, f, uv, mi = merge(parts)
    rig = boat_cad.new_mesh_obj("Rig_Wires", v, f, uvs=uv, mats=[mats["black"]],
                                mat_idx=mi, collection="RIG_REFERENCE", parent=parent)
    rig.parent = parent


# ---------------------------------------------------------------- main

def main() -> None:
    out_blend = None
    if "--" in sys.argv:
        tail = sys.argv[sys.argv.index("--") + 1:]
        if tail:
            out_blend = os.path.abspath(tail[0])
    if out_blend is None:
        out_blend = str(Path(__file__).resolve().parents[3]
                        / "ArtSource" / "blend" / "j-class" / "JClass_master.blend")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scn = bpy.context.scene
    scn.unit_settings.system = "METRIC"
    scn["identity"] = "J-Class Rainbow JKZ1 (2012, Dykstra) blockout seed"
    scn["waterline_note"] = "keel z=-4.90; catalog waterlineY 1.30 is stale, drift on register"

    mats = {
        # Rainbow livery from refs: near-black navy topsides, teak deck,
        # mahogany deckhouse, gold cove stripe.
        "hull": boat_cad.mat_gelcoat("Mat_Hull_Navy", (0.012, 0.020, 0.045), rough=0.22, coat=0.7),
        "deck": boat_cad.mat_nonskid_deck("Mat_Deck_Teak", (0.52, 0.36, 0.20), rough=0.72),
        "deck_light": boat_cad.mat_nonskid_deck("Mat_Deck_Light", (0.72, 0.60, 0.42), rough=0.7),
        "mahogany": boat_cad.mat_gelcoat("Mat_Mahogany", (0.30, 0.13, 0.06), rough=0.35, coat=0.6),
        "gold": boat_cad.mat_metal("Mat_Cove_Gold", (0.72, 0.55, 0.20), rough=0.35, metallic=0.85),
        "metal": boat_cad.mat_metal("Mat_Stainless", (0.78, 0.80, 0.83), rough=0.24),
        "black": boat_cad.mat_nonskid_deck("Mat_Black_Hardware", (0.03, 0.03, 0.035), rough=0.6),
        "glass": boat_cad.mat_gelcoat("Mat_Glass", (0.05, 0.09, 0.13), rough=0.08, coat=0.9),
        "spar": boat_cad.mat_metal("Mat_Spar", (0.55, 0.57, 0.60), rough=0.32, metallic=0.85),
        "sail": boat_cad.mat_sailcloth("Mat_Sail_Cream", (0.92, 0.90, 0.82), rough=0.55),
    }

    for cname in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH"):
        boat_cad.ensure_collection(cname)
    root = bpy.data.objects.new("JClass_Rainbow", None)
    boat_cad.link_to_collection(root, "SCRATCH")  # inside contract, never exported

    piv_list = boat_cad.place_pivots(SPEC_PIVOTS_GLTF, parent=root, loa=LOA,
                                     collection="PIVOTS")
    pivots = {p.name: p for p in piv_list}

    build_hull(mats, root)
    build_rudder(mats, pivots)
    build_deck(mats, root)
    build_rig(mats, pivots, root)

    # Waterline guide in REFS (never exported).
    v, f, uv = tube([(X_STERN, 0.0, 0.0), (X_BOW, 0.0, 0.0)], 0.02, n_rad=6)
    wl = boat_cad.new_mesh_obj("Waterline_Guide", v, f, uvs=uv, mats=[mats["gold"]],
                               collection="REFS", parent=root)
    wl.parent = root

    os.makedirs(os.path.dirname(out_blend), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out_blend, compress=True)
    tris = sum(len(ob.data.polygons) for ob in bpy.data.objects if ob.type == "MESH")
    print(f"built j-class (Rainbow JKZ1 blockout) -> {out_blend} polys={tris}", flush=True)


main()
