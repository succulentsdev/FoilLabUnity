"""
International Moth (Mach2 archetype) blockout generator -> .blend master seed.

Grant adopted .blend master -> baked GLB (2026-12-15). This builder only
generates the parametric blockout seed; hand finishing happens in the master
blend (ArtSource/blend/international-moth/InternationalMoth_master.blend)
and must not be regenerated over.

Conventions: +X bow, +Y port, +Z up, Z=0 static waterline, metres.
Origin at hull mid-length; hull bow x=+1.678, transom x=-1.678 (loaIncludes
hull; gantry/wand extend past it). Export set = EXPORT_HULL + PIVOTS per
ArtSource/blend/README.md. Rig is RIG_REFERENCE only (hull-only export
default; class bake owns animated sail once a moth class exists).

Dimensions: audit-notes/02-model-audit.md station table + measurements.
Class box: hull 3.355, beam over racks 2.25, spar 6.25, rig area 8.25.
Generic livery (white hull, black tramp/carbon), no Mach2 branding.

CLI: blender --background --python build_international-moth.py -- <out_blend>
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

# --- Principal dimensions (specs/international-moth.json) ------------------
LOA_HULL = 3.355
X_BOW, X_STERN = LOA_HULL / 2, -LOA_HULL / 2      # +1.678 / -1.678
BEAM_RACKS = 2.25
WING_TIP_Y = 1.1025                                # outer tube centreline
WING_TUBE_R = 0.0225                               # tips land at +/-1.125 (2.25 box)
MAST_STEP = (0.45, 0.0, 0.27)
MAST_HEAD = (0.123, 0.0, 6.511)                    # 6.25 spar, ~3 deg rake
BOOM_A, BOOM_B = (0.42, 0.0, 0.40), (-1.85, 0.0, 0.36)  # deck-sweeper
BOARD_X = 0.10
MAIN_FOIL_Z = -1.05
MAIN_FOIL_SPAN = 0.95                              # assumed, unverified
RUDDER_X = -2.02                                   # gantry steering axis
RUDDER_FOIL_Z = -0.98
RUDDER_FOIL_SPAN = 0.70
WAND_PIVOT = (2.02, 0.0, 0.38)

# Hull stations from audit: (x, half-breadth, deck z, keel z)
# Round-2: dreadnought needle bow (half-breadth stays <50 mm for the
# forward 0.45 m), max beam aft of the board case.
STATIONS = [
    (1.678, 0.006, 0.31, 0.24), (1.55, 0.038, 0.30, 0.10),
    (1.25, 0.085, 0.285, -0.02), (0.80, 0.140, 0.27, -0.075),
    (0.20, 0.172, 0.265, -0.08), (-0.50, 0.175, 0.26, -0.075),
    (-1.10, 0.145, 0.26, -0.05), (-1.50, 0.100, 0.27, 0.00),
    (-1.678, 0.078, 0.28, 0.05),
]

EXPORT_COL = "EXPORT_HULL"
RIG_COL = "RIG_REFERENCE"
PIVOT_COL = "PIVOTS"
REFS_COL = "REFS"
SCRATCH_COL = "SCRATCH"


def material(name, rgb, rough=0.45, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*rgb, 1.0)
    return m


def tube(name, points, radius, mat, collection=EXPORT_COL, radial=10,
         taper_end=1.0, parent=None):
    """Swept circular tube along a polyline."""
    pts = [np.array(p, float) for p in points]
    rings = []
    for i, c in enumerate(pts):
        if i == 0:
            d = pts[1] - pts[0]
        elif i == len(pts) - 1:
            d = pts[-1] - pts[-2]
        else:
            d = pts[i + 1] - pts[i - 1]
        d = d / np.linalg.norm(d)
        ref = np.array([0, 0, 1.0]) if abs(d[2]) < 0.9 else np.array([1.0, 0, 0])
        side = np.cross(ref, d)
        side /= np.linalg.norm(side)
        up = np.cross(d, side)
        r = radius * (1.0 + (taper_end - 1.0) * i / max(len(pts) - 1, 1))
        rings.append([tuple(c + side * (r * math.cos(a)) + up * (r * math.sin(a)))
                      for a in np.linspace(0, 2 * math.pi, radial, endpoint=False)])
    verts, faces, uvs, _ = cad.loft_rings(rings)
    return cad.new_mesh_obj(name, verts, faces, uvs=uvs, mats=[mat],
                            collection=collection, parent=parent)


def ellipsoid(name, center, radii, mat, collection=EXPORT_COL, parent=None):
    nu, nv = 20, 12
    verts = [(center[0], center[1], center[2] + radii[2]),
             (center[0], center[1], center[2] - radii[2])]
    uvs = [(0.5, 1.0), (0.5, 0.0)]
    faces = []
    for j in range(1, nv):
        phi = math.pi * j / nv
        for i in range(nu):
            th = 2 * math.pi * i / nu
            verts.append((center[0] + radii[0] * math.sin(phi) * math.cos(th),
                          center[1] + radii[1] * math.sin(phi) * math.sin(th),
                          center[2] + radii[2] * math.cos(phi)))
            uvs.append((i / nu, 1 - j / nv))
    for i in range(nu):
        faces.append((0, 2 + (i + 1) % nu, 2 + i))
        base = 2 + (nv - 2) * nu
        faces.append((1, base + i, base + (i + 1) % nu))
    for j in range(nv - 2):
        for i in range(nu):
            a = 2 + j * nu + i
            b = 2 + j * nu + (i + 1) % nu
            faces.append((a, b, b + nu, a + nu))
    return cad.new_mesh_obj(name, verts, faces, uvs=uvs, mats=[mat],
                            collection=collection, parent=parent)


def set_origin(ob, world_point):
    """Move mesh origin onto its rotation axis, geometry unchanged in world.

    Round-1 meshes all had origin (0,0,0); rotating the exported Tiller /
    Wand / flap node would orbit it around the boat origin (review P0-4).
    """
    bpy.context.view_layer.update()
    parent = ob.parent
    mw = ob.matrix_world.copy()
    ob.parent = None
    ob.matrix_world = mw
    p = np.array(world_point, float)
    for v in ob.data.vertices:
        v.co = tuple(np.array(v.co) - p)
    ob.location = tuple(p)
    ob.rotation_euler = (0, 0, 0)
    ob.scale = (1, 1, 1)
    if parent is not None:
        parent_keep_world(ob, parent)


def parent_keep_world(ob, parent):
    bpy.context.view_layer.update()
    ob.parent = parent
    ob.matrix_parent_inverse = parent.matrix_world.inverted()


# --- Hull --------------------------------------------------------------------
def hull_ring(x, hb, deck_z, keel_z):
    depth = max(deck_z - keel_z, 0.01)
    # (y fraction of hb, z) starboard deck centre -> keel, then mirror port.
    half = [
        (0.0, deck_z + 0.016), (0.55, deck_z + 0.009), (0.92, deck_z - 0.008),
        (1.0, deck_z - 0.055), (0.94, deck_z - 0.42 * depth),
        (0.72, keel_z + 0.34 * depth), (0.40, keel_z + 0.09 * depth),
        (0.0, keel_z),
    ]
    pts = [(x, -f * hb, z) for f, z in half]
    pts += [(x, f * hb, z) for f, z in reversed(half[1:-1])]
    return pts


def build_hull(mats, parent):
    xs = np.linspace(X_STERN, X_BOW, 49)
    tables = {k: [(s[0], s[i]) for s in STATIONS]
              for k, i in (("hb", 1), ("deck", 2), ("keel", 3))}
    rings = []
    for x in xs:
        hb = cad.pchip_interp(tables["hb"], float(x))
        deck = cad.pchip_interp(tables["deck"], float(x))
        keel = cad.pchip_interp(tables["keel"], float(x))
        rings.append(hull_ring(float(x), max(hb, 0.006), deck, keel))
    verts, faces, uvs, _ = cad.loft_rings(
        rings, u_vals=[(x - X_STERN) / LOA_HULL for x in xs])
    cad.new_mesh_obj("Hull", verts, faces, uvs=uvs, mats=[mats["hull"]],
                     collection=EXPORT_COL, parent=parent)
    # Mach2 bow pod (wand gearing bonnet) + foredeck spine to mast step.
    # Faired bonnet: sunk into the foredeck so it intersects the hull
    # (round-1 pod floated 5.4 mm clear as a separate lozenge).
    ellipsoid("Bow_Pod", (1.38, 0.0, 0.27), (0.30, 0.045, 0.042),
              mats["hull"], parent=parent)
    ellipsoid("Deck_Step_Casting", (0.45, 0.0, 0.285), (0.09, 0.055, 0.035),
              mats["carbon"], parent=parent)
    # Daggerboard case trunk on deck centreline.
    tube("Deck_Board_Case", [(0.24, 0, 0.27), (0.10, 0, 0.30), (-0.04, 0, 0.27)],
         0.035, mats["carbon"], parent=parent)
    # Cockpit detail: mainsheet bridle, control lines to the case,
    # cleat blocks on the aft deck.
    tube("Deck_Mainsheet_Bridle", [(-1.55, -0.55, wing_z(0.55)), (-1.62, 0, 0.34),
                              (-1.55, 0.55, wing_z(0.55))],
         0.006, mats["wire"], parent=parent, radial=6)
    for s, label in ((1, "Port"), (-1, "Stbd")):
        tube(f"Deck_Control_Line_{label}",
             [(0.16, s * 0.05, 0.32), (-0.45, s * 0.13, 0.30),
              (-1.05, s * 0.14, 0.30)],
             0.005, mats["wire"], parent=parent, radial=6)
        ellipsoid(f"Deck_Cleat_Block_{label}", (-1.12, s * 0.14, 0.285),
                  (0.055, 0.030, 0.022), mats["carbon"], parent=parent)


# --- Wings + trampolines -----------------------------------------------------
def wing_z(y_abs):
    """Dihedral: root z 0.30 rising to outer tube z 0.44 (Mach2 upsweep)."""
    t = min(max((y_abs - 0.16) / (WING_TIP_Y - 0.16), 0.0), 1.0)
    return 0.30 + 0.14 * t ** 1.15


def build_wings(mats, parent):
    # Cross structure bent along the frame diagonals so it physically
    # joins both rack frames and passes through the hull (round-1 stubs
    # ended at y=+/-0.30 floating beside the hull).
    tube("Rack_Cross_Front",
         [(0.35, -WING_TIP_Y, wing_z(WING_TIP_Y)), (0.62, -0.16, wing_z(0.16)),
          (0.62, 0.16, wing_z(0.16)), (0.35, WING_TIP_Y, wing_z(WING_TIP_Y))],
         0.024, mats["carbon"], parent=parent)
    tube("Rack_Cross_Rear",
         [(-1.05, -WING_TIP_Y, wing_z(WING_TIP_Y)), (-1.38, -0.16, wing_z(0.16)),
          (-1.38, 0.16, wing_z(0.16)), (-1.05, WING_TIP_Y, wing_z(WING_TIP_Y))],
         0.024, mats["carbon"], parent=parent)
    for s, label in ((1, "Port"), (-1, "Stbd")):
        frame = [(0.62, s * 0.16, wing_z(0.16)), (0.35, s * WING_TIP_Y, wing_z(WING_TIP_Y)),
                 (-1.05, s * WING_TIP_Y, wing_z(WING_TIP_Y)),
                 (-1.38, s * 0.16, wing_z(0.16))]
        tube(f"Rack_Frame_{label}", frame, WING_TUBE_R, mats["carbon"],
             parent=parent, radial=12)
        # Trampoline: cambered solid mesh sheet root -> outer tube.
        nu, nv = 10, 14
        verts, uvs, faces = [], [], []
        for j in range(nv):
            v = j / (nv - 1)                      # 0 rear .. 1 front
            for i in range(nu):
                u = i / (nu - 1)                  # 0 root .. 1 tip
                y_abs = 0.17 + (1.08 - 0.17) * u
                x_front = 0.60 + (0.37 - 0.60) * u
                x_rear = -1.36 + (-1.07 + 1.36) * u
                x = x_rear + (x_front - x_rear) * v
                # Round the plan corners (Mach2 overhead: rectangular
                # wings, radiused corners) by pulling corner verts inboard.
                corner = (max(0.0, abs(v - 0.5) * 2 - 0.72) / 0.28) ** 2
                x += (0.5 - v) * 0.05 * corner * u ** 2
                # Camber: crowned mid-panel, sagging to the laced edges.
                z = (wing_z(y_abs) - 0.014
                     + 0.045 * math.sin(math.pi * u) ** 1.3 * math.sin(math.pi * v))
                verts.append((x, s * y_abs, z))
                uvs.append((u, v))
        for j in range(nv - 1):
            for i in range(nu - 1):
                a = j * nu + i
                faces.append((a, a + 1, a + nu + 1, a + nu) if s > 0
                             else (a, a + nu, a + nu + 1, a + 1))
        # Solidify sheet (6 mm) so tramp is a closed mesh, not open boundary.
        off = len(verts)
        verts = verts + [(x, y, z - 0.006) for x, y, z in verts]
        uvs = uvs + uvs
        faces = faces + [tuple(i + off for i in reversed(f)) for f in faces]
        edge = ([j * nu for j in range(nv)] + [(nv - 1) * nu + i for i in range(nu)]
                + [j * nu + nu - 1 for j in reversed(range(nv))]
                + [i for i in reversed(range(nu))])
        for a, b in zip(edge, edge[1:] + edge[:1]):
            if a != b:
                faces.append((a, b, b + off, a + off))
        cad.new_mesh_obj(f"Trampoline_{label}", verts, faces, uvs=uvs,
                         mats=[mats["tramp"]], collection=EXPORT_COL,
                         parent=parent, sharp_deg=60.0)
        # Hiking strap: hull-attached ends (rule 10.2), lying on the
        # tramp surface (round-1 chevrons hovered above it).
        tube(f"Deck_Hiking_Strap_{label}",
             [(-0.92, s * 0.15, 0.30), (-0.62, s * 0.58, wing_z(0.58) + 0.012),
              (-0.30, s * 0.74, wing_z(0.74) + 0.012),
              (0.05, s * 0.58, wing_z(0.58) + 0.012), (0.28, s * 0.15, 0.30)],
             0.013, mats["strap"], parent=parent, radial=8)
        # Tramp lacing lines + control-line runs for cockpit read.
        for k, xv in enumerate((-0.95, -0.45, 0.05)):
            tube(f"Tramp_Lacing_{label}_{k}",
                 [(xv, s * 0.20, wing_z(0.20) + 0.004),
                  (xv - 0.06, s * 0.62, wing_z(0.62) + 0.020),
                  (xv - 0.12, s * 1.04, wing_z(1.04) + 0.004)],
                 0.005, mats["strap"], parent=parent, radial=6)


# --- Appendages ---------------------------------------------------------------
def foil_with_flap(name, cx, z, span, chord, mats, parent):
    """Horizontal T-foil: forward 75% fixed, aft flap separate object."""
    ys = [-span / 2, -span / 4, 0.0, span / 4, span / 2]
    taper = [0.58, 0.85, 1.0, 0.85, 0.58]
    main = cad.build_swept_foil(
        name, [(cx, y, z) for y in ys],
        [chord * 0.75 * t for t in taper], thickness=0.10, le_fraction=0.47,
        camber=0.04, mat=mats["foil"], collection=EXPORT_COL)
    flap = cad.build_swept_foil(
        f"Foil_Flap_{name.split('_')[-1]}",
        [(cx - chord * 0.42, y, z - 0.002) for y in ys],
        [chord * 0.27 * t for t in taper], thickness=0.07, le_fraction=0.25,
        camber=0.03, mat=mats["foil"], collection=EXPORT_COL)
    return main, flap


def build_appendages(mats, parent):
    # Daggerboard vertical + main foil/flap.
    board = cad.build_swept_foil(
        "Daggerboard", [(BOARD_X, 0, 0.30), (0.13, 0, -0.40), (0.16, 0, MAIN_FOIL_Z)],
        [0.12, 0.12, 0.115], thickness=0.12, le_fraction=0.35,
        mat=mats["foil"], collection=EXPORT_COL)
    main_foil, main_flap = foil_with_flap(
        "Foil_Main", 0.16, MAIN_FOIL_Z, MAIN_FOIL_SPAN, 0.12, mats, parent)
    # Gantry A-frame (>=30 mm clear of hull profile, rule 6.1.3).
    gantry = []
    for s in (1, -1):
        gantry.append(tube(f"Gantry_Frame_{'Port' if s > 0 else 'Stbd'}",
                           [(-1.66, s * 0.09, 0.24), (-1.86, s * 0.05, 0.22),
                            (RUDDER_X, 0.0, 0.20)],
                           0.018, mats["carbon"], parent=parent))
        gantry.append(tube(f"Gantry_Frame_Lower_{'Port' if s > 0 else 'Stbd'}",
                           [(-1.66, s * 0.07, 0.03), (-1.88, s * 0.03, 0.0),
                            (RUDDER_X, 0.0, -0.02)],
                           0.014, mats["carbon"], parent=parent))
    # Rudder vertical + foil/flap + stock.
    rudder = cad.build_swept_foil(
        "Rudder", [(RUDDER_X, 0, 0.20), (-2.03, 0, -0.40), (-2.04, 0, RUDDER_FOIL_Z)],
        [0.12, 0.12, 0.11], thickness=0.11, le_fraction=0.35,
        mat=mats["foil"], collection=EXPORT_COL)
    rud_foil, rud_flap = foil_with_flap(
        "Foil_Rudder", -2.04, RUDDER_FOIL_Z, RUDDER_FOIL_SPAN, 0.11, mats, parent)
    # Tiller: exact driven name, from rudder head forward over rear tramp.
    tiller = tube("Tiller", [(RUDDER_X, 0, 0.24), (-1.45, 0, 0.33),
                             (-0.80, 0, 0.38)],
                  0.016, mats["carbon"], parent=None, radial=10)
    return {"board": board, "main_foil": main_foil, "main_flap": main_flap,
            "rudder": rudder, "rud_foil": rud_foil, "rud_flap": rud_flap,
            "tiller": tiller, "gantry": gantry}


# --- Wand ---------------------------------------------------------------------
def build_wand(mats, parent):
    tube("Bowsprit", [(1.58, 0, 0.33), (1.85, 0, 0.37), (2.06, 0, 0.40)],
         0.015, mats["carbon"], parent=parent)
    arm = tube("Wand", [WAND_PIVOT, (2.28, 0, 0.20), (2.47, 0, 0.03)],
               0.011, mats["carbon"], parent=None, taper_end=0.7)
    paddle = ellipsoid("Wand_Paddle", (2.50, 0, 0.015), (0.085, 0.028, 0.008),
                       mats["carbon"], parent=None)
    tube("Deck_Wand_Linkage", [(1.95, 0, 0.37), (1.20, 0, 0.36), (0.18, 0, 0.34)],
         0.006, mats["metal"], parent=parent, radial=6)
    return arm, paddle


# --- Rig reference --------------------------------------------------------------
def build_rig(mats, parent):
    tube("Mast_Reference", [MAST_STEP, (0.29, 0, 3.4), MAST_HEAD], 0.026,
         mats["carbon"], collection=RIG_COL, parent=parent, radial=12,
         taper_end=0.55)
    tube("Boom_Reference", [BOOM_A, BOOM_B], 0.024, mats["carbon"],
         collection=RIG_COL, parent=parent, radial=12)
    cad.build_sail("Mainsail_Reference", (0.44, 0, 0.36), MAST_HEAD,
                   (-1.83, 0, 0.40), head_aft=(-0.25, 0, 6.35), camber=0.09,
                   mat=mats["sail"], collection=RIG_COL, twin_skin=True)
    lines = [[(0.20, 0, 5.90), (2.04, 0, 0.40)]]          # forestay
    for s in (1, -1):
        lines.append([(0.22, 0, 5.75), (0.40, s * 1.05, wing_z(1.05))])
    for i, pts in enumerate(lines):
        tube(f"Stay_Reference_{i}", pts, 0.004, mats["wire"],
             collection=RIG_COL, parent=parent, radial=6)


# --- Assembly -------------------------------------------------------------------
def build_international_moth(out_blend):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scn = bpy.context.scene
    scn.unit_settings.system = "METRIC"
    scn["boat_slug"] = "international-moth"
    scn["archetype"] = "Mach2 (2.4/2.5-era), generic livery"
    scn["export_collections"] = EXPORT_COL + "," + PIVOT_COL
    scn["excluded_collections"] = RIG_COL
    scn["source"] = ("Blockout seed from build_international-moth.py; "
                     "hand-finish in master, do not regenerate over hand work.")

    export_col = cad.ensure_collection(EXPORT_COL)
    cad.ensure_collection(RIG_COL)
    cad.ensure_collection(PIVOT_COL)
    refs_col = cad.ensure_collection(REFS_COL)
    cad.ensure_collection(SCRATCH_COL)
    for gname, gloc in (("Guide_Waterline_Centre", (0, 0, 0)),
                        ("Guide_Bow_Tip", (X_BOW, 0, 0.30)),
                        ("Guide_Transom", (X_STERN, 0, 0.28))):
        guide = bpy.data.objects.new(gname, None)
        guide.location = gloc
        guide.empty_display_type = "PLAIN_AXES"
        guide.empty_display_size = 0.2
        cad.link_to_collection(guide, refs_col)

    mats = {
        "hull": material("Mat_Hull_Gelcoat", (0.94, 0.95, 0.96), rough=0.20),
        "carbon": material("Mat_Carbon", (0.05, 0.055, 0.06), rough=0.38, metal=0.35),
        "foil": material("Mat_Foil_Carbon", (0.07, 0.075, 0.085), rough=0.30, metal=0.30),
        "tramp": material("Mat_Trampoline", (0.04, 0.045, 0.055), rough=0.88),
        "strap": material("Mat_Hiking_Strap", (0.10, 0.10, 0.11), rough=0.80),
        "sail": material("Mat_Sail_Main", (0.82, 0.84, 0.86), rough=0.55),
        "wire": material("Mat_Rigging_Wire", (0.25, 0.26, 0.28), rough=0.40, metal=0.8),
        "metal": material("Mat_Metal", (0.72, 0.74, 0.76), rough=0.35, metal=0.85),
    }

    root = bpy.data.objects.new("InternationalMoth", None)
    cad.link_to_collection(root, export_col)

    build_hull(mats, root)
    build_wings(mats, root)
    parts = build_appendages(mats, root)
    wand_arm, wand_paddle = build_wand(mats, root)
    build_rig(mats, root)
    for ob in bpy.data.objects:
        if ob.type == "MESH" and ob.parent is None and ob is not root:
            parent_keep_world(ob, root)

    pivots_gltf = {
        "Pivot_Mast": [0.45, 0.27, 0.0],
        "Pivot_Boom": [0.42, 0.42, 0.0],
        "Pivot_Centerboard": [0.10, 0.27, 0.0],
        "Pivot_Rudder": [-2.02, 0.18, 0.0],
        "Pivot_Wand": [2.02, 0.38, 0.0],
        "Pivot_Flap_Main": [0.105, -1.05, 0.0],
        "Pivot_Flap_Rudder": [-2.085, -0.98, 0.0],
    }
    cad.place_pivots(pivots_gltf, parent=root, loa=LOA_HULL, collection=PIVOT_COL)
    piv = {n: bpy.data.objects[n] for n in pivots_gltf}
    # Appendage subtrees under their pivots (drivable when Unity support lands).
    for ob in (parts["board"], parts["main_foil"]):
        parent_keep_world(ob, piv["Pivot_Centerboard"])
    parent_keep_world(parts["main_flap"], piv["Pivot_Flap_Main"])
    parent_keep_world(piv["Pivot_Flap_Main"], piv["Pivot_Centerboard"])
    for ob in (parts["rudder"], parts["rud_foil"], parts["tiller"]):
        parent_keep_world(ob, piv["Pivot_Rudder"])
    parent_keep_world(parts["rud_flap"], piv["Pivot_Flap_Rudder"])
    parent_keep_world(piv["Pivot_Flap_Rudder"], piv["Pivot_Rudder"])
    for ob in (wand_arm, wand_paddle):
        parent_keep_world(ob, piv["Pivot_Wand"])

    # Driven-node origins on their stock/hinge axes (review P0-4).
    for name, axis in (("Tiller", (RUDDER_X, 0, 0.18)),
                       ("Rudder", (RUDDER_X, 0, 0.18)),
                       ("Foil_Rudder", (RUDDER_X, 0, RUDDER_FOIL_Z)),
                       ("Foil_Flap_Rudder", (-2.085, 0, RUDDER_FOIL_Z)),
                       ("Daggerboard", (BOARD_X, 0, 0.27)),
                       ("Foil_Main", (BOARD_X, 0, MAIN_FOIL_Z)),
                       ("Foil_Flap_Main", (0.105, 0, MAIN_FOIL_Z)),
                       ("Wand", WAND_PIVOT), ("Wand_Paddle", WAND_PIVOT)):
        set_origin(bpy.data.objects[name], axis)

    for ob in bpy.data.objects:
        cols = {c.name for c in ob.users_collection}
        ob["export"] = bool(cols & {EXPORT_COL, PIVOT_COL})
        if RIG_COL in cols:
            ob["export"] = False

    bpy.context.view_layer.update()
    pts = []
    for ob in bpy.data.objects:
        if ob.type == "MESH" and ob.get("export"):
            pts += [ob.matrix_world @ v.co for v in ob.data.vertices]
    if pts:
        xs = [p.x for p in pts]; ys = [p.y for p in pts]; zs = [p.z for p in pts]
        print(f"EXPORT bounds x[{min(xs):.3f},{max(xs):.3f}] "
              f"y[{min(ys):.3f},{max(ys):.3f}] z[{min(zs):.3f},{max(zs):.3f}] "
              f"span_x={max(xs)-min(xs):.3f} beam={max(ys)-min(ys):.3f}")
    os.makedirs(os.path.dirname(out_blend), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    print(f"Built International Moth blockout saved to: {out_blend}")


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not args:
        raise SystemExit("Usage: blender --background --python "
                         "build_international-moth.py -- <out_blend>")
    build_international_moth(os.path.abspath(args[0]))


if __name__ == "__main__":
    main()
