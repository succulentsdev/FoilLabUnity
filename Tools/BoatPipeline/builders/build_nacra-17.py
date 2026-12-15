"""
Nacra 17 (post-2017 Z-foil) blockout generator -> .blend master seed.

Grant adopted .blend master -> baked GLB (2026-12-15). This builder only
seeds ArtSource/blend/nacra-17/Nacra17_master.blend once; hand finishing
owns the master afterwards and must not be regenerated over.

Hull-centre resolution (2026-12-15): pixel measurement of the plan view in
refs/drawing_3view.jpg gives hull band 24 px of 157 px overall beam
(0.40 m at 2.59 m) and centre spacing 133 px (2.19 m), matching class
tuning bow-to-bow 2.178 / transom-to-transom 2.191 m. Adopted:
hullBeam 0.40 m, centres y = +/-1.095 m, overall beam 2.59 m exact.
The old spec pair (0.36 m / +/-1.115 m) is superseded; rudder and
daggerboard pivot z move inboard to the hull centrelines accordingly.
Catalog pivots/replace will drift at register time -- intentional, named
in NOTES.md, no registration in this task.

Conventions: +X bow, +Y port, +Z up, Z=0 static waterline, metres.
Origin at mast datum (spec Pivot_Mast x=0.03), hull x -2.625..+2.625.
EXPORT_HULL + PIVOTS ship (hull-only); RIG_REFERENCE never ships because
the Unity class bake owns animated spars/sails (double-rig contract).

CLI: blender --background --python build_nacra-17.py -- <out_blend>
"""

import math
import os
import sys

import bpy
import numpy as np

_HERE = os.path.dirname(os.path.abspath(__file__))
_PIPE_BLENDER = os.path.abspath(os.path.join(_HERE, "..", "blender"))
for _d in (_PIPE_BLENDER, _HERE):
    if _d not in sys.path:
        sys.path.insert(0, _d)

import boat_cad as cad

# --- Principal dimensions (specs/nacra-17.json) ------------------------------
LOA = 5.25
X_STERN, X_BOW = -LOA / 2, LOA / 2
BEAM_OA = 2.59
HULL_BEAM = 0.40
HULL_Y = 1.095                      # centre spacing 2.19 (see header)
assert abs(2 * (HULL_Y + HULL_BEAM / 2) - BEAM_OA) < 1e-9
WATERLINE_OFFSET = 0.12             # keel min z (provisional)
MAST_STEP = (0.03, 0.0, 0.4832)
MAST_SPAR = 9.15                    # Nacra official mast length
BOOM_PIVOT = (0.0147, 0.0, 0.7026)
FRONT_BEAM_X = 0.03
REAR_BEAM_X = -1.85
BEAM_Z = 0.46
BOARD_PIVOT_X, BOARD_PIVOT_Z = -0.62, 0.412
BOARD_TIP_Z = -1.05                 # draft, boards down
BOARD_TIP_Y = 0.43                  # tip-to-tip 0.86 m
RUDDER_PIVOT = (-2.685, 0.20)       # x, z; y = +/-HULL_Y
RUDDER_TIP_Z = -0.85

EXPORT_COL = "EXPORT_HULL"
RIG_COL = "RIG_REFERENCE"


# --- Small helpers -------------------------------------------------------------
def material(name, rgb, rough=0.45, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*rgb, 1.0)
    return m


def tube(name, points, radius, mat, collection, radial=10, taper_end=1.0):
    """Swept circular tube along a polyline (beams, wires, tiller)."""
    pts = [np.array(p, float) for p in points]
    # Densify long straight runs so bends/joins read cleanly.
    dense = [pts[0]]
    for a, b in zip(pts, pts[1:]):
        n = max(1, int(np.linalg.norm(b - a) / 0.35))
        for k in range(1, n + 1):
            dense.append(a + (b - a) * k / n)
    rings = []
    for i, c in enumerate(dense):
        if i == 0:
            d = dense[1] - dense[0]
        elif i == len(dense) - 1:
            d = dense[-1] - dense[-2]
        else:
            d = dense[i + 1] - dense[i - 1]
        d = d / np.linalg.norm(d)
        ref = np.array([0, 0, 1.0]) if abs(d[2]) < 0.9 else np.array([1.0, 0, 0])
        side = np.cross(ref, d); side /= np.linalg.norm(side)
        up = np.cross(d, side)
        r = radius * (1.0 + (taper_end - 1.0) * i / max(len(dense) - 1, 1))
        rings.append([tuple(c + side * (r * math.cos(a)) + up * (r * math.sin(a)))
                      for a in np.linspace(0, 2 * math.pi, radial, endpoint=False)])
    verts, faces, uvs, _ = cad.loft_rings(rings, close_ring=True,
                                          cap_start=True, cap_end=True)
    return cad.new_mesh_obj(name, verts, faces, uvs=uvs, mats=[mat],
                            collection=collection, sharp_deg=40.0)


def box(name, center, size, mat, collection):
    cx, cy, cz = center
    sx, sy, sz = (s / 2 for s in size)
    verts = [(cx + dx, cy + dy, cz + dz)
             for dz in (-sz, sz) for dy in (-sy, sy) for dx in (-sx, sx)]
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1),
             (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    uvs = [(0, 0), (1, 0), (1, 1), (0, 1)] * 2
    return cad.new_mesh_obj(name, verts, faces, uvs=uvs, mats=[mat],
                            collection=collection, sharp_deg=20.0)


def reorigin(ob, point):
    """Move mesh origin to point (world), geometry unchanged."""
    from mathutils import Matrix
    ob.data.transform(Matrix.Translation((-point[0], -point[1], -point[2])))
    ob.location = point


def parent_keep_world(ob, parent):
    bpy.context.view_layer.update()
    ob.parent = parent
    ob.matrix_parent_inverse = parent.matrix_world.inverted()


# --- Hulls ---------------------------------------------------------------------
def build_hulls(mats, hull_col, deck_col):
    # u: -1 stern .. +1 bow. Wave-piercing plumb bow, low rocker,
    # keel min -0.12 amidships, sheer ~0.35 + 0.016 crown, bow sheer 0.405
    # + 0.003 crown = max depth 0.528 (spec hullDepth 0.53, round-2).
    stations = {
        "u":           [-1.0, -0.85, -0.6, -0.3, 0.0, 0.3, 0.55, 0.75, 0.9, 1.0],
        "halfBreadth": [0.160, 0.185, 0.198, 0.200, 0.200, 0.196, 0.176, 0.132, 0.068, 0.008],
        "keel":        [-0.020, -0.075, -0.110, -0.120, -0.120, -0.114, -0.096, -0.058, -0.010, 0.160],
        "sheer":       [0.368, 0.360, 0.352, 0.348, 0.350, 0.356, 0.368, 0.384, 0.398, 0.405],
        "chineBreadthFrac": [0.88, 0.90, 0.92, 0.93, 0.93, 0.92, 0.90, 0.86, 0.80, 0.70],
        "crown":       [0.012, 0.015, 0.016, 0.016, 0.016, 0.015, 0.013, 0.010, 0.006, 0.003],
        "fullness":    [0.62, 0.60, 0.58, 0.58, 0.58, 0.60, 0.64, 0.70, 0.80, 0.90],
    }
    for label, side in (("Hull_Port", 1), ("Hull_Stbd", -1)):
        ob = cad.build_lofted_hull(label, LOA, stations, n_u=64, n_side=18,
                                   n_deck=12, mat=mats["gelcoat"],
                                   collection=hull_col)
        ob.location.y = side * HULL_Y
        # Deck progrip pad aft (refs: black diamond deck aft).
        box(f"DeckPad_{label.split('_')[1]}",
            (-1.95, side * HULL_Y, 0.372), (1.15, 0.30, 0.020),
            mats["pad"], deck_col)


# --- Platform ------------------------------------------------------------------
def build_platform(mats, deck_col, hw_col):
    alu, carbon, black = mats["aluminum"], mats["carbon"], mats["black"]
    for label, xb in (("FrontBeam", FRONT_BEAM_X), ("RearBeam", REAR_BEAM_X)):
        pts = [(xb, y, BEAM_Z + 0.02 * (1 - (y / HULL_Y) ** 2))
               for y in np.linspace(-HULL_Y - 0.05, HULL_Y + 0.05, 13)]
        tube(label, pts, 0.045, alu, deck_col, radial=14)
    # Mesh trampoline between beams, slight sag; fine repeat via UV scale.
    nu, nv = 20, 16
    verts, uvs, faces = [], [], []
    for j in range(nv):
        v = j / (nv - 1)
        x = REAR_BEAM_X + 0.06 + (FRONT_BEAM_X - REAR_BEAM_X - 0.12) * v
        for i in range(nu):
            u = i / (nu - 1)
            y = -HULL_Y * 0.96 + 2 * HULL_Y * 0.96 * u
            sag = -0.030 * math.sin(math.pi * u) * math.sin(math.pi * v)
            verts.append((x, y, BEAM_Z - 0.015 + sag))
            uvs.append((u * 60, v * 45))     # fine mesh, not cargo net
    for j in range(nv - 1):
        for i in range(nu - 1):
            a = j * nu + i
            faces.append((a, a + 1, a + nu + 1, a + nu))
    tramp = cad.new_mesh_obj("Trampoline", verts, faces, uvs=uvs,
                             mats=[mats["tramp"]], collection=deck_col,
                             sharp_deg=60.0)
    sol = tramp.modifiers.new("Solidify", "SOLIDIFY")
    sol.thickness = 0.004
    bpy.context.view_layer.objects.active = tramp
    bpy.ops.object.modifier_apply(modifier=sol.name)
    # Outkickers: angled tubes from rear beam ends out/aft to hulls.
    for label, s in (("Port", 1), ("Stbd", -1)):
        tube(f"Outkicker_{label}",
             [(REAR_BEAM_X, s * 0.55, BEAM_Z), (-2.30, s * HULL_Y, 0.375)],
             0.018, alu, hw_col)
        # Beam-to-hull castings.
        for bx in (FRONT_BEAM_X, REAR_BEAM_X):
            box(f"BeamCasting_{label}_{'F' if bx > -1 else 'R'}",
                (bx, s * HULL_Y, BEAM_Z - 0.05), (0.16, 0.20, 0.20),
                black, hw_col)
    # Spi pole + compression pole + bridle wires + snuffer bag (hardware).
    pole_tip = (2.95, 0.0, 0.58)
    tube("Bowsprit_SpiPole", [(FRONT_BEAM_X, 0, BEAM_Z + 0.02), (1.6, 0, 0.52), pole_tip],
         0.026, carbon, hw_col, radial=12, taper_end=0.7)
    tube("CompressionPole", [(FRONT_BEAM_X, 0, BEAM_Z), (1.55, 0, 0.30)],
         0.016, carbon, hw_col)
    for label, s in (("Port", 1), ("Stbd", -1)):
        tube(f"BridleWire_{label}", [pole_tip, (2.45, s * HULL_Y, 0.395)],
             0.004, mats["wire"], hw_col, radial=6)
    tube("SnufferBag", [(0.05, 0.0, BEAM_Z + 0.02), (0.60, 0.0, BEAM_Z + 0.03),
                        (1.08, 0.0, BEAM_Z + 0.05)],
         0.085, black, hw_col, radial=12, taper_end=0.55)
    # Mast step casting on front beam (hardware, not rig).
    box("Step_Casting", (MAST_STEP[0], 0, BEAM_Z + 0.02), (0.12, 0.12, 0.07),
        black, hw_col)


# --- Appendages ----------------------------------------------------------------
def build_appendages(mats, app_col, pivots):
    carbon, black, alu = mats["carbon"], mats["black"], mats["aluminum"]
    for label, s in (("Port", 1), ("Stbd", -1)):
        y = s * HULL_Y
        # Z-foil daggerboard: vertical upper, inward cant, horizontal tip.
        path = [(BOARD_PIVOT_X, y, 0.50),
                (BOARD_PIVOT_X, y, 0.10),
                (BOARD_PIVOT_X - 0.02, y, -0.38),
                (BOARD_PIVOT_X - 0.05, s * 0.72, -0.88),
                (BOARD_PIVOT_X - 0.06, s * BOARD_TIP_Y, BOARD_TIP_Z)]
        board = cad.build_swept_foil(
            f"Daggerboard_{label}_Blade", path,
            chords=[0.30, 0.29, 0.27, 0.22, 0.17], thickness=0.11,
            le_fraction=0.38, mat=carbon, collection=app_col)
        parent_keep_world(board, pivots[f"Daggerboard_{label}"])
        # Case top / head fitting.
        head = box(f"Daggerboard_{label}_Head", (BOARD_PIVOT_X, y, 0.46),
                   (0.34, 0.07, 0.12), black, app_col)
        parent_keep_world(head, pivots[f"Daggerboard_{label}"])
        case = box(f"Daggerboard_{label}_Case", (BOARD_PIVOT_X, y, 0.38),
                   (0.38, 0.10, 0.20), mats["gelcoat"], app_col)
        parent_keep_world(case, pivots[f"Daggerboard_{label}"])

        # T-rudder: blade + elevator + casting, parented to rudder pivot.
        rx, rz = RUDDER_PIVOT
        blade = cad.build_swept_foil(
            f"Rudder_{label}_Blade",
            [(rx + 0.02, y, 0.34), (rx, y, 0.0), (rx - 0.04, y, -0.45),
             (rx - 0.07, y, RUDDER_TIP_Z)],
            chords=[0.26, 0.25, 0.22, 0.17], thickness=0.10,
            le_fraction=0.38, mat=carbon, collection=app_col)
        parent_keep_world(blade, pivots[f"Pivot_Rudder_{label}"])
        elev = cad.build_swept_foil(
            f"Rudder_{label}_Elevator",
            [(rx - 0.07, y - 0.25, -0.80), (rx - 0.07, y, -0.82),
             (rx - 0.07, y + 0.25, -0.80)],
            chords=[0.13, 0.16, 0.13], thickness=0.09,
            le_fraction=0.35, mat=carbon, collection=app_col)
        parent_keep_world(elev, pivots[f"Pivot_Rudder_{label}"])
        casting = box(f"Rudder_{label}_Casting", (rx, y, 0.30),
                      (0.16, 0.09, 0.26), black, app_col)
        parent_keep_world(casting, pivots[f"Pivot_Rudder_{label}"])
        # Tiller arm to tie bar.
        arm = tube(f"TillerArm_{label}",
                   [(rx, y, 0.46), (-2.18, s * 0.55, 0.50)],
                   0.016, alu, app_col)
        parent_keep_world(arm, pivots[f"Pivot_Rudder_{label}"])
    # Tie bar + extension named exactly Tiller (Unity driven). Twin-rudder
    # scheme (round-2, review P0-3): both parented under Pivot_Rudder_Port
    # with origin on the port stock axis, so the driver yaws them about the
    # stock instead of orbiting the boat origin. Option C drives both
    # rudder pivots by the same angle; the tie bar rotating about the port
    # stock is the standard approximation (real bar translates slightly).
    stock = (RUDDER_PIVOT[0], HULL_Y, RUDDER_PIVOT[1])
    tie = tube("TillerTieBar", [(-2.18, -0.55, 0.50), (-2.18, 0.55, 0.50)],
               0.014, alu, app_col)
    reorigin(tie, stock)
    parent_keep_world(tie, pivots["Pivot_Rudder_Port"])
    tiller = tube("Tiller", [(-2.18, 0, 0.51), (-1.80, 0, 0.55),
                             (-1.42, 0, 0.54)], 0.013, black, app_col)
    reorigin(tiller, stock)
    parent_keep_world(tiller, pivots["Pivot_Rudder_Port"])


# --- Rig reference (never ships) -----------------------------------------------
def build_rig(mats, rig_col):
    carbon, wire = mats["carbon"], mats["wire"]
    rake = math.radians(3.0)
    top = (MAST_STEP[0] - math.sin(rake) * MAST_SPAR, 0,
           MAST_STEP[2] + math.cos(rake) * MAST_SPAR)
    cad.build_mast("Mast", MAST_STEP, MAST_SPAR, chord_base=0.16,
                   chord_top=0.09, thickness_ratio=0.55, rake_deg=3.0,
                   mat=carbon, collection=rig_col)
    boom_end = (-2.62, 0, 0.80)
    tube("Boom", [(BOOM_PIVOT[0], 0, 0.78), boom_end], 0.035, carbon, rig_col)
    # Square-top main (~16 m2), jib (~4.05), gennaker (~17.8) reference shapes.
    # Areas measured after build (round-2): main 16, jib 4.05, spi 17.83.
    cad.build_sail("MainSail", (0.0, 0, 0.82), top, boom_end,
                   head_aft=(top[0] - 1.05, 0, top[2] - 0.45),
                   camber=0.10, mat=mats["sail"], collection=rig_col)
    cad.build_sail("Jib", (2.42, 0, 0.55), (-0.08, 0, 5.20), (0.60, 0, 0.95),
                   camber=0.07, mat=mats["sail"], collection=rig_col)
    cad.build_sail("Spinnaker", (2.95, 0, 0.62), (-0.32, 0, 7.70),
                   (-1.90, 0, 1.05), camber=0.12, mat=mats["spi"],
                   collection=rig_col)
    # Spreaders/diamonds (weak refs: simple, flagged in NOTES), stays, traps.
    for label, s in (("Port", 1), ("Stbd", -1)):
        tube(f"Spreader_{label}", [(-0.12, 0, 4.6), (-0.30, s * 0.55, 4.75)],
             0.012, carbon, rig_col)
        tube(f"DiamondStay_{label}",
             [(-0.05, 0, 3.2), (-0.30, s * 0.55, 4.75), (-0.32, 0, 6.4)],
             0.004, wire, rig_col, radial=6)
        tube(f"Shroud_{label}",
             [(-0.30, 0, 6.6), (FRONT_BEAM_X, s * HULL_Y, BEAM_Z)],
             0.005, wire, rig_col, radial=6)
        tube(f"TrapezeStay_{label}",
             [(-0.28, 0, 6.9), (-0.85, s * (HULL_Y + 0.25), 1.15)],
             0.004, wire, rig_col, radial=6)
    tube("Forestay", [(-0.08, 0, 5.20), (2.42, 0, 0.55)], 0.005, wire,
         rig_col, radial=6)


# --- Assembly ------------------------------------------------------------------
def build_nacra_17(out_blend):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scn = bpy.context.scene
    scn.unit_settings.system = "METRIC"
    scn["boat_slug"] = "nacra-17"
    scn["variant"] = "Post-2017 Z-foil + T-rudders"
    scn["hull_centre_spacing_m"] = 2 * HULL_Y
    scn["source"] = ("Blockout seed from build_nacra-17.py; hand-finish in "
                     "master, do not regenerate over hand work.")

    export_col = cad.ensure_collection(EXPORT_COL)
    hull_col = cad.ensure_collection("Hull", parent=export_col)
    deck_col = cad.ensure_collection("Deck", parent=export_col)
    app_col = cad.ensure_collection("Appendages", parent=export_col)
    hw_col = cad.ensure_collection("DeckHardware", parent=export_col)
    rig_col = cad.ensure_collection(RIG_COL)
    cad.ensure_collection("PIVOTS")
    cad.ensure_collection("REFS")
    cad.ensure_collection("SCRATCH")

    mats = {
        "gelcoat": material("Mat_Hull_Gelcoat", (0.93, 0.94, 0.95), rough=0.18),
        "pad": material("Mat_DeckPad", (0.08, 0.085, 0.09), rough=0.85),
        "aluminum": material("Mat_Beam_Aluminum", (0.55, 0.57, 0.60),
                             rough=0.35, metal=0.85),
        "carbon": material("Mat_Carbon", (0.045, 0.048, 0.055),
                           rough=0.32, metal=0.25),
        "black": material("Mat_Hardware_Black", (0.05, 0.055, 0.06),
                          rough=0.42, metal=0.5),
        "tramp": material("Mat_Trampoline", (0.035, 0.04, 0.05), rough=0.9),
        "wire": material("Mat_Wire", (0.30, 0.31, 0.33), rough=0.4, metal=0.85),
        "sail": material("Mat_Sail_Main", (0.92, 0.93, 0.94), rough=0.55),
        "spi": material("Mat_Sail_Spi", (0.85, 0.20, 0.25), rough=0.55),
    }

    # Pivot empties first (spec glTF [x, y_up, z_stbd] -> Blender).
    pivots_gltf = {
        "Pivot_Mast": [0.03, 0.4832, 0.0],
        "Pivot_Boom": [0.0147, 0.7026, 0.0],
        "Pivot_Rudder_Port": [-2.685, 0.2, -HULL_Y],
        "Pivot_Rudder_Stbd": [-2.685, 0.2, HULL_Y],
        "Daggerboard_Port": [-0.62, 0.412, -HULL_Y],
        "Daggerboard_Stbd": [-0.62, 0.412, HULL_Y],
    }
    placed = cad.place_pivots(pivots_gltf, loa=LOA, collection="PIVOTS")
    pivots = {ob.name: ob for ob in placed}

    build_hulls(mats, hull_col, deck_col)
    build_platform(mats, deck_col, hw_col)
    build_appendages(mats, app_col, pivots)
    build_rig(mats, rig_col)

    for ob in bpy.data.objects:
        cols = {c.name for c in ob.users_collection}
        ob["export"] = bool(cols & {EXPORT_COL, "Hull", "Deck",
                                    "Appendages", "DeckHardware", "PIVOTS"})
        if RIG_COL in cols:
            ob["export"] = False

    bpy.context.view_layer.update()
    for nm in ("MainSail", "Jib", "Spinnaker"):
        ob = bpy.data.objects[nm]
        area = sum(p.area for p in ob.data.polygons)
        print(f"SAIL {nm} area={area:.2f} m2")
    pts = []
    for ob in bpy.data.objects:
        if ob.type == "MESH" and ob.get("export"):
            pts += [ob.matrix_world @ v.co for v in ob.data.vertices]
    xs = [p.x for p in pts]; ys = [p.y for p in pts]; zs = [p.z for p in pts]
    print(f"EXPORT bounds x[{min(xs):.3f},{max(xs):.3f}] "
          f"y[{min(ys):.3f},{max(ys):.3f}] z[{min(zs):.3f},{max(zs):.3f}] "
          f"hullLOA={LOA:.3f} beam={max(ys)-min(ys):.3f} draft={-min(zs):.3f}")
    os.makedirs(os.path.dirname(out_blend), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    print(f"Built Nacra 17 blockout saved to: {out_blend}")


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not args:
        raise SystemExit("Usage: blender --background --python "
                         "build_nacra-17.py -- <out_blend>")
    build_nacra_17(os.path.abspath(args[0]))


if __name__ == "__main__":
    main()
