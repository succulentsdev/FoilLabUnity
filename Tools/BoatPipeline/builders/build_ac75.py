"""
Procedural CAD builder for an America's Cup AC75 (AC37 generation) foiling monohull
aligned to FoilLabUnity conventions (+X bow, +Y port, +Z up, Z=0 waterline).

Principal Dimensions (from specs/ac75.json):
    LOA:          20.70 m  (X = -10.50 .. +10.20 m, plus 2.25 m carbon bowsprit)
    Beam:          5.00 m  (Y = -2.50 .. +2.50 m)
    Hull depth:    2.02 m  (keel bustle -0.70 .. aero mast spine +1.32 m)
    Waterline:     0.70 m  (keel min at Z = -0.70 m)
    Draft:         5.21 m  (Class Rule Fig 10.2 reference, cant 7.5 deg)
    Foil half-beam: 3.911 m (Fig 10.2 reference); cant axis y=+/-2.050, z=+0.520
    Single foil:   3.65 m  (diagonal wing span per side, inside Fig 10.1 box)
    Mast spar:    27.80 m, rake 5 deg (Fig 15.1), top Z ~= 29.0 m
    Identity: AC37 ETNZ (red/teal/black), D4 default. Master-first: this
    builder seeds ArtSource/blend/ac75/AC75_master.blend; rig is RIG_REFERENCE.

CLI usage:
    blender --background --python build_ac75.py -- <out_blend>
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

_HERE = os.path.dirname(os.path.abspath(__file__))
_PIPE_BLENDER = os.path.abspath(os.path.join(_HERE, "..", "blender"))
for _d in (_PIPE_BLENDER, _HERE):
    if _d not in sys.path:
        sys.path.insert(0, _d)

import boat_cad as cad


# ---------------------------------------------------------------------------
# Principal Parameters & Exact glTF Pivot Locations (from specs/ac75.json)
# ---------------------------------------------------------------------------

X_STERN = -10.50
X_BOW = 10.20          # LOA = 20.70 m exact
BEAM_MAX = 5.00        # half-beam = 2.50 m exact
Z_KEEL_MIN = -0.70     # waterlineOffsetY = 0.70
Z_SPINE_MAX = 1.32     # hullDepth = 1.32 - (-0.70) = 2.02 m exact

MAST_SPAR = 27.80      # spar length, rake 5 deg; top Z ~= 29.0 m
MAST_RAKE_DEG = 5.0
FOIL_DRAFT_Z = -5.210  # Fig 10.2 draft reference exact (deepest wing tip)
FOIL_HALF_BEAM = 3.911 # Fig 10.2 beam reference exact (outboard wing tip)
CANT_AXIS_Y = 2.050    # Fig 10.2: 2050 mm from LCP
CANT_AXIS_Z = 0.520    # Fig 10.2: 520 mm above MWP
SINGLE_FOIL_SPAN = 3.65
RUDDER_DRAFT_Z = -3.72

SPEC_PIVOTS_GLTF = {
    "Pivot_Mast": [1.8009, 1.32, 0.0],
    "Pivot_Rudder": [-10.5984, -0.15, 0.0],
    # glTF z = starboard, so port (+Y blender) is negative z. Rule datum.
    "Pivot_Foil_Port": [0.4968, CANT_AXIS_Z, -CANT_AXIS_Y],
    "Pivot_Foil_Stbd": [0.4968, CANT_AXIS_Z, CANT_AXIS_Y],
}

# Hull station curves (x, half_beam, sheer_z, spine_z, keel_z, chine_z, trench_depth)
# Carefully tuned to AC37 AC75 silhouette:
# - Swept plumb-to-slightly-raked axe bow entry (+10.20)
# - Pronounced deep central V/U racing bustle (-0.55 max at mid-aft)
# - Hollow/undercut midship & aft topsides above static waterline
# - Twin deep recessed crew/cyclor cockpit trenches flanking central aero spine (-8.5 .. +0.4)
# - Narrow vertical/ducktail stern transom (-10.50) well clear of static waterline
_STATIONS = [
    # x,     hb,    sheer, spine,  keel,  chine,  trench
    (-10.50, 1.95,  0.84,  0.98,   0.02,  0.30,   0.00),
    (-9.60,  2.12,  0.94,  1.06,  -0.18,  0.20,   0.06),
    (-8.40,  2.28,  0.96,  1.08,  -0.38,  0.10,   0.34),
    (-6.80,  2.42,  0.98,  1.12,  -0.54,  0.02,   0.58),
    (-5.00,  2.48,  1.00,  1.16,  -0.63, -0.02,   0.62),
    (-3.20,  2.50,  1.02,  1.22,  -0.68, -0.04,   0.62),
    (-1.40,  2.49,  1.04,  1.28,  -0.70, -0.05,   0.60),
    ( 0.50,  2.44,  1.06,  1.31,  -0.69, -0.05,   0.46),
    ( 1.80,  2.35,  1.08,  1.32,  -0.66, -0.03,   0.18),
    ( 3.20,  2.15,  1.10,  1.28,  -0.62,  0.00,   0.03),
    ( 4.80,  1.84,  1.12,  1.23,  -0.58,  0.02,   0.00),
    ( 6.40,  1.41,  1.15,  1.19,  -0.54,  0.04,   0.00),
    ( 7.90,  0.97,  1.18,  1.17,  -0.49,  0.06,   0.00),
    ( 9.20,  0.50,  1.20,  1.15,  -0.43,  0.09,   0.00),
    ( 9.95,  0.16,  1.24,  1.16,  -0.34,  0.12,   0.00),
    (10.20,  0.015, 1.20,  1.115, -0.25,  0.16,   0.00),
]

_SX = [s[0] for s in _STATIONS]
_HB = [s[1] for s in _STATIONS]
_SHEER = [s[2] for s in _STATIONS]
_SPINE = [s[3] for s in _STATIONS]
_KEEL = [s[4] for s in _STATIONS]
_CHINE = [s[5] for s in _STATIONS]
_TRENCH = [s[6] for s in _STATIONS]


def _interp(arr, x):
    return cad.pchip_interp(list(zip(_SX, arr)), x)


def _clamp01(v):
    return max(0.0, min(1.0, float(v)))


def _smoothstep(a, b, x):
    if abs(b - a) < 1e-9:
        return 0.0 if x < a else 1.0
    t = _clamp01((x - a) / (b - a))
    return t * t * (3.0 - 2.0 * t)


# ---------------------------------------------------------------------------
# Mesh / Topology Utilities
# ---------------------------------------------------------------------------

def _ensure_outward_normals(ob):
    """Ensure every connected component has positive signed volume and coherent outward normals."""
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()

    visited = set()
    islands = []
    for f in bm.faces:
        if f.index in visited:
            continue
        stack = [f]
        comp = []
        visited.add(f.index)
        while stack:
            cur = stack.pop()
            comp.append(cur)
            for e in cur.edges:
                for nf in e.link_faces:
                    if nf.index not in visited:
                        visited.add(nf.index)
                        stack.append(nf)
        islands.append(comp)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for comp in islands:
        vol6 = 0.0
        for f in comp:
            verts = [v.co for v in f.verts]
            for i in range(1, len(verts) - 1):
                vol6 += verts[0].dot(verts[i].cross(verts[i + 1]))
        if vol6 < 0.0:
            bmesh.ops.reverse_faces(bm, faces=comp)

    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    me.update()


def _cap_ring_strips(bm, ring, flip=False):
    """Close a closed vertex loop [v0, v1, ...] using quad strips without T-junctions."""
    n = len(ring)
    if n < 3:
        return
    if n == 3:
        verts = list(reversed(ring)) if flip else ring
        try:
            bm.faces.new(verts)
        except ValueError:
            pass
        return
    i, j = 1, n - 1
    first = [ring[0], ring[1], ring[n - 1]]
    try:
        bm.faces.new(list(reversed(first)) if flip else first)
    except ValueError:
        pass
    while i + 1 < j:
        if i + 1 == j - 1:
            tri = [ring[i], ring[i + 1], ring[j]]
            try:
                bm.faces.new(list(reversed(tri)) if flip else tri)
            except ValueError:
                pass
            break
        quad = [ring[i], ring[i + 1], ring[j - 1], ring[j]]
        try:
            bm.faces.new(list(reversed(quad)) if flip else quad)
        except ValueError:
            pass
        i += 1
        j -= 1


def _append_loft_to_bm(bm, rings, mat_idx=0, cap_start=True, cap_end=True):
    """Append closed-section ring loft to bmesh cleanly."""
    bm_rings = []
    for r in rings:
        bm_rings.append([bm.verts.new(Vector(p)) for p in r])
    nr = len(bm_rings)
    nv = len(bm_rings[0])
    for i in range(nr - 1):
        r0 = bm_rings[i]
        r1 = bm_rings[i + 1]
        for j in range(nv):
            jn = (j + 1) % nv
            try:
                f = bm.faces.new([r0[j], r0[jn], r1[jn], r1[j]])
                f.material_index = mat_idx
            except ValueError:
                pass
    if cap_start:
        _cap_ring_strips(bm, bm_rings[0], flip=True)
    if cap_end:
        _cap_ring_strips(bm, bm_rings[-1], flip=False)
    return bm_rings


def _new_tube_segment(bm, pts, r_fn, n_circ=16, mat_idx=0, cap_start=True, cap_end=True):
    """Build a closed circular/elliptical tube along a 3D polyline inside an existing bmesh."""
    rings = []
    n_pts = len(pts)
    for k, p in enumerate(pts):
        p = Vector(p)
        if k == 0:
            t = (Vector(pts[1]) - p).normalized()
        elif k == n_pts - 1:
            t = (p - Vector(pts[-2])).normalized()
        else:
            t = (Vector(pts[k + 1]) - Vector(pts[k - 1])).normalized()
        up = Vector((0.0, 0.0, 1.0))
        if abs(t.dot(up)) > 0.92:
            up = Vector((1.0, 0.0, 0.0))
        b = t.cross(up).normalized()
        n = b.cross(t).normalized()
        rx, ry = r_fn(k, n_pts)
        ring = []
        for j in range(n_circ):
            th = 2.0 * math.pi * j / n_circ
            pt = p + b * (rx * math.cos(th)) + n * (ry * math.sin(th))
            ring.append(bm.verts.new(pt))
        rings.append(ring)
    for i in range(n_pts - 1):
        r0, r1 = rings[i], rings[i + 1]
        for j in range(n_circ):
            jn = (j + 1) % n_circ
            try:
                f = bm.faces.new([r0[j], r0[jn], r1[jn], r1[j]])
                f.material_index = mat_idx
            except ValueError:
                pass
    if cap_start:
        _cap_ring_strips(bm, rings[0], flip=True)
    if cap_end:
        _cap_ring_strips(bm, rings[-1], flip=False)


# ---------------------------------------------------------------------------
# Textures & Materials (AC37 Navy/Carbon/Silver/Cyan/Red Livery + Deck)
# ---------------------------------------------------------------------------

def _pick_font(size):
    from PIL import ImageFont
    for path in (
        "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf",
    ):
        if os.path.exists(path):
            return ImageFont.truetype(path, size)
    return ImageFont.load_default()


def make_ac75_textures(tex_dir):
    from PIL import Image, ImageDraw
    os.makedirs(tex_dir, exist_ok=True)

    # 1) ETNZ AC37 livery: u along hull (mirrored in UVs for starboard so
    # text reads both sides), v=0 keel, v=1 spine. Red bow/foredeck sides,
    # teal ribbed aft topsides, black bustle bottom.
    w, h = 2048, 512
    img = Image.new("RGB", (w, h), (10, 12, 14))
    dr = ImageDraw.Draw(img)
    for ix in range(w):
        u = ix / (w - 1)
        for iy in range(0, h, 4):
            v = 1.0 - iy / (h - 1)  # v=1 top
            if v < 0.30:
                c = (8, 10, 12)                      # black bustle/bottom
            elif u > 0.62:
                c = (198, 24, 32) if v < 0.86 else (16, 18, 20)   # red bow
            elif u > 0.50:
                t = (u - 0.50) / 0.12
                c = tuple(int(a + (b - a) * t) for a, b in zip((0, 150, 160), (198, 24, 32))) if v < 0.86 else (16, 18, 20)
            else:
                rib = 0.82 + 0.18 * math.sin(u * 620.0)  # teal ribbed graphic
                c = (int(0 * rib), int(158 * rib), int(168 * rib)) if v < 0.86 else (14, 16, 18)
            dr.rectangle([ix, iy, ix, iy + 3], fill=c)
    # Teal sheer sweep + black deck band
    for ix in range(0, w, 8):
        u = ix / w
        yc = int(h * (0.16 + 0.05 * math.sin(u * math.pi)))
        dr.line([(ix, yc), (ix + 8, yc)], fill=(0, 190, 198), width=7)
    font_big = _pick_font(84)
    font_sm = _pick_font(40)
    labels = [(int(w * 0.16), int(h * 0.34), "ETNZ", font_big),
              (int(w * 0.70), int(h * 0.36), "AC75", font_sm)]
    for lx, ly, txt, fnt in labels:
        dr.text((lx, ly), txt, fill=(245, 248, 250), font=fnt)
    livery_path = os.path.join(tex_dir, "tex_ac75_hull_basecolor.png")
    img.save(livery_path)
    # Port: identical colour bands at identical u (symmetric livery, no
    # centreline split); only the glyphs are mirrored in place so text
    # reads correctly viewed from port. UV u is not flipped per side.
    port = img.copy()
    pdr = ImageDraw.Draw(port)
    for lx, ly, txt, fnt in labels:
        bbox = pdr.textbbox((lx, ly), txt, font=fnt)
        # repaint band colours under label by copying from a text-free strip
        strip = img.crop((bbox[0], max(0, bbox[1] - 4), bbox[2], bbox[3] + 4))
        # erase glyphs: sample rows above/below text are band-coloured;
        # simplest robust erase is vertical stretch of top row of strip
        top = strip.crop((0, 0, strip.width, 1)).resize(strip.size)
        port.paste(top, (bbox[0], max(0, bbox[1] - 4)))
        glyph = Image.new("RGBA", (bbox[2] - bbox[0], bbox[3] - bbox[1]), (0, 0, 0, 0))
        ImageDraw.Draw(glyph).text((-bbox[0] + lx, -bbox[1] + ly), txt,
                                   fill=(245, 248, 250, 255), font=fnt)
        port.paste(glyph.transpose(Image.FLIP_LEFT_RIGHT), (bbox[0], bbox[1]),
                   glyph.transpose(Image.FLIP_LEFT_RIGHT))
    port_path = os.path.join(tex_dir, "tex_ac75_hull_port_basecolor.png")
    port.save(port_path)

    # 2) Subtle carbon-weave texture for exposed spar & deck spine
    cw = Image.new("RGB", (512, 512), (24, 27, 32))
    cdr = ImageDraw.Draw(cw)
    for yy in range(0, 512, 4):
        for xx in range(0, 512, 4):
            if ((xx + yy) // 4) % 2 == 0:
                cdr.rectangle([xx, yy, xx + 3, yy + 1], fill=(32, 36, 42))
            else:
                cdr.rectangle([xx, yy, xx + 1, yy + 3], fill=(18, 20, 24))
    carbon_path = os.path.join(tex_dir, "tex_ac75_carbon_basecolor.png")
    cw.save(carbon_path)

    return livery_path, port_path, carbon_path


def _img_material(name, img_path, metallic=0.15, roughness=0.25, uv_name="UVMap"):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness

    tex_node = nt.nodes.new("ShaderNodeTexImage")
    im = bpy.data.images.load(img_path, check_existing=True)
    im.pack()
    tex_node.image = im

    uv_node = nt.nodes.new("ShaderNodeUVMap")
    uv_node.uv_map = uv_name
    nt.links.new(uv_node.outputs["UV"], tex_node.inputs["Vector"])
    nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


def _clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def _mat_pbr(name, rgba, metallic=0.0, roughness=0.35):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = rgba
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def _smooth(ob, angle_deg=35.0):
    cad.set_auto_smooth(ob.data, angle_deg)


def _naca_section(chord=1.0, t_ratio=0.12, n_pts=28, close_te=True):
    n_half = max(6, int(n_pts) // 2)
    upper = []
    lower = []
    c4 = 0.1036 if close_te else 0.1015
    te_half = 0.0018 * chord
    for i in range(n_half + 1):
        beta = math.pi * i / n_half
        u = 0.5 * (1.0 - math.cos(beta))
        yt = 5.0 * t_ratio * chord * (
            0.2969 * math.sqrt(max(0.0, u))
            - 0.1260 * u
            - 0.3516 * u * u
            + 0.2843 * u * u * u
            - c4 * u * u * u * u
        )
        cx = u * chord
        if i == 0:
            upper.append((cx, 0.0))
        elif i == n_half:
            upper.append((cx, te_half))
            lower.append((cx, -te_half))
        else:
            upper.append((cx, max(te_half, yt)))
            lower.append((cx, -max(te_half, yt)))
    return upper + list(reversed(lower))


def make_materials(tex_dir):
    livery_path, port_path, carbon_path = make_ac75_textures(tex_dir)
    return {
        "hull": _img_material("Mat_Hull_ETNZ_Stbd", livery_path, metallic=0.22, roughness=0.20),
        "hull_port": _img_material("Mat_Hull_ETNZ_Port", port_path, metallic=0.22, roughness=0.20),
        "carbon": _img_material("Mat_Carbon", carbon_path, metallic=0.10, roughness=0.28),
        "deck_eva": _mat_pbr("Mat_Deck_Nonskid", (0.07, 0.08, 0.10, 1.0), metallic=0.0, roughness=0.78),
        "glass": _mat_pbr("Mat_Windscreen", (0.04, 0.06, 0.09, 1.0), metallic=0.25, roughness=0.08),
        "titanium": _mat_pbr("Mat_Titanium", (0.62, 0.65, 0.70, 1.0), metallic=0.88, roughness=0.24),
        "foil_carbon": _mat_pbr("Mat_Foil_Carbon", (0.08, 0.09, 0.11, 1.0), metallic=0.18, roughness=0.16),
        "foil_arm": _mat_pbr("Mat_FoilArm_Teal", (0.0, 0.55, 0.58, 1.0), metallic=0.15, roughness=0.22),
        "foil_tip": _mat_pbr("Mat_Foil_Tip_Black", (0.03, 0.03, 0.04, 1.0), metallic=0.10, roughness=0.25),
        "rig_wire": _mat_pbr("Mat_Rigging", (0.14, 0.15, 0.17, 1.0), metallic=0.35, roughness=0.40),
        "sail_main": _mat_pbr("Mat_Sail_Main", (0.10, 0.10, 0.12, 1.0), metallic=0.0, roughness=0.55),
        "sail_red": _mat_pbr("Mat_Sail_Red", (0.72, 0.08, 0.12, 1.0), metallic=0.0, roughness=0.55),
        "sail_jib": _mat_pbr("Mat_Sail_Jib", (0.16, 0.17, 0.20, 1.0), metallic=0.0, roughness=0.55),
    }


# ---------------------------------------------------------------------------
# 1. AC75 Hull + Bustle + Undercut Chines + Twin 4-Pod Crew Trenches
# ---------------------------------------------------------------------------

def _cyclor_bridge_height(x):
    """Internal aero bulkhead bridges inside the cockpit trenches separating 4 pods per side."""
    # Pod partition centers along X in the trench (-8.2 .. +0.3)
    h = 0.0
    for bx in (-3.80,):
        d = abs(x - bx)
        if d < 0.24:
            h = max(h, 0.50 * (1.0 - (d / 0.24) ** 2))
    return h


def _hull_half_ring(x):
    """Return ordered half-section points from bottom centerline (y=0) up starboard side
    (y >= 0? Wait: Blender +Y is PORT, so let's define starboard = -Y, or build PORT +Y half then mirror exact!)
    Returns half points (y >= 0 on PORT side, from keel CL -> sheer -> trench -> spine CL).
    """
    hb = max(0.012, _interp(_HB, x))
    sheer = _interp(_SHEER, x)
    spine = _interp(_SPINE, x)
    keel = _interp(_KEEL, x)
    chine = _interp(_CHINE, x)
    trench = max(0.0, _interp(_TRENCH, x))

    # Fore-aft bustle blend: crisp narrow racing bustle in mid-body, fairing cleanly to bow & stern
    u = (x - X_STERN) / (X_BOW - X_STERN)
    bustle_w = min(hb * 0.26, 0.27 * math.sin(max(0.0, min(1.0, (u - 0.02) / 0.90)) * math.pi) ** 0.55)
    bustle_drop = max(0.0, (chine - keel) * (0.88 if hb > 0.25 else 0.5))

    bridge = _cyclor_bridge_height(x) * _clamp01(trench / 0.18)

    pts = []
    # 0. Bottom Centerline (Keel / Bustle Bottom)
    pts.append((0.0, keel, "hull"))

    # 1-3. Central AC75 Bustle Belly -> Bustle shoulder / undercut hollow inflection
    pts.append((bustle_w * 0.48, keel + bustle_drop * 0.12, "hull"))
    pts.append((bustle_w * 0.92, keel + bustle_drop * 0.72, "hull"))
    undercut_y = max(bustle_w * 1.10, min(hb * 0.54, bustle_w + 0.30 * (hb - bustle_w)))
    undercut_z = chine - 0.04 * (hb / 2.50)
    pts.append((undercut_y, undercut_z, "hull"))

    # 4-6. Swept undercut wing underbody out to wide hard bilge chine & flared topside sheer
    chine_y = max(undercut_y + 0.005, hb * 0.86)
    pts.append((0.5 * (undercut_y + chine_y), 0.5 * (undercut_z + chine) + 0.03, "hull"))
    pts.append((chine_y, chine + 0.16 * (hb / 2.50), "hull"))
    pts.append((hb * 0.97, chine + (sheer - chine) * 0.62, "hull"))
    pts.append((hb, sheer, "hull"))

    # 7-8. Rolled outer gunwale deck lip / inward canted coaming
    pts.append((hb * 0.93, sheer + 0.02, "carbon"))
    # Blend trench -> crowned foredeck over the trench-depth ramp instead of a
    # binary ring switch: the switch stepped the deck shoulder inward at the
    # trench end, reading as indents in the plan outline (Grant 2026-12-15).
    # Real AC75 plan outline is one smooth curve (refs/top_aerial_deck.jpg).
    out_wall_y = hb * 0.78
    in_wall_y = min(out_wall_y - 0.12, 0.54)
    floor_z = sheer - trench + bridge
    trench_pts = [
        (out_wall_y, sheer - 0.18 * trench + 0.3 * bridge, "deck_eva"),
        (out_wall_y * 0.92 + in_wall_y * 0.08, floor_z, "deck_eva"),
        (0.5 * (out_wall_y + in_wall_y), floor_z - 0.015, "deck_eva"),
        (out_wall_y * 0.08 + in_wall_y * 0.92, floor_z, "deck_eva"),
        (in_wall_y * 0.72, max(floor_z + 0.10, spine - 0.10), "carbon"),
        (0.20, spine - 0.015, "carbon"),
    ]
    crown_pts = [
        (hb * 0.80, sheer + 0.30 * (spine - sheer), "carbon"),
        (hb * 0.62, sheer + 0.58 * (spine - sheer), "carbon"),
        (hb * 0.46, sheer + 0.78 * (spine - sheer), "carbon"),
        (hb * 0.30, sheer + 0.90 * (spine - sheer), "carbon"),
        (hb * 0.16, sheer + 0.97 * (spine - sheer), "carbon"),
        (hb * 0.06, sheer + 0.995 * (spine - sheer), "carbon"),
    ]
    t_blend = _smoothstep(0.02, 0.34, trench) if hb > 0.85 else 0.0
    for (ty, tz, ttag), (cy, cz, ctag) in zip(trench_pts, crown_pts):
        pts.append((cy + (ty - cy) * t_blend,
                    cz + (tz - cz) * t_blend,
                    ttag if t_blend > 0.5 else ctag))

    # Last: Centerline Deck Spine / Mast Saddle Crown
    pts.append((0.0, spine, "carbon"))
    return pts


def _parent_to_pivot(ob, pivot_ob):
    """Shift mesh vertices into pivot_ob-local space and attach with Identity parent_inverse."""
    piv = pivot_ob.location.copy()
    me = ob.data
    for v in me.vertices:
        v.co -= piv
    me.update()
    ob.parent = pivot_ob
    ob.matrix_parent_inverse = Matrix.Identity(4)
    ob.location = (0.0, 0.0, 0.0)


def build_hull(mats):
    bm = bmesh.new()
    base_xs = [X_STERN + (X_BOW - X_STERN) * i / 70.0 for i in range(71)]
    key_xs = [-10.50, -8.40, -7.00, -4.20, -3.80, -3.40, -0.60, 1.80, 9.95, 10.12, 10.20]
    xs = []
    for x in sorted(base_xs + key_xs):
        if not xs or abs(x - xs[-1]) > 0.035:
            xs.append(x)
    if abs(xs[-1] - X_BOW) > 1e-4:
        xs[-1] = X_BOW
    mat_map = {"hull": 0, "carbon": 1, "deck_eva": 2, "hull_port": 3}

    # Build full closed symmetric rings:
    # Port (+Y): idx 0 .. N-1 (keel -> deck spine)
    # Starboard (-Y): idx N-2 .. 1 (deck spine -> back to keel)
    bm_rings = []
    ring_tags = []
    for x in xs:
        half = _hull_half_ring(x)
        full_pts = [(x, p[0], p[1], p[2]) for p in half]
        for p in reversed(half[1:-1]):
            full_pts.append((x, -p[0], p[1], p[2]))
        bm_r = [bm.verts.new(Vector((px, py, pz))) for (px, py, pz, _) in full_pts]
        bm_rings.append(bm_r)
        ring_tags.append([tg for (_, _, _, tg) in full_pts])

    nv = len(bm_rings[0])
    for i in range(len(bm_rings) - 1):
        r0, r1 = bm_rings[i], bm_rings[i + 1]
        tags = ring_tags[i]
        for j in range(nv):
            jn = (j + 1) % nv
            f = bm.faces.new([r0[j], r0[jn], r1[jn], r1[j]])
            pair = (tags[j], tags[jn])
            t_mid = "deck_eva" if "deck_eva" in pair else ("carbon" if "carbon" in pair else "hull")
            if t_mid == "hull" and (r0[j].co.y + r0[jn].co.y) > 0.02:
                t_mid = "hull_port"
            f.material_index = mat_map.get(t_mid, 0)

    # Close stern transom (-10.50) & bow stem (+10.20)
    _cap_ring_strips(bm, bm_rings[0], flip=True)
    for f in bm.faces:
        if all(abs(v.co.x - X_STERN) < 0.01 for v in f.verts):
            f.material_index = 1  # Expose carbon transom
    _cap_ring_strips(bm, bm_rings[-1], flip=False)

    # Planar UV projection for livery side graphics
    uv_layer = bm.loops.layers.uv.new("UVMap")
    loa = X_BOW - X_STERN
    for f in bm.faces:
        for lp in f.loops:
            co = lp.vert.co
            u = _clamp01((co.x - X_STERN) / loa)
            v = _clamp01((co.z - Z_KEEL_MIN) / (Z_SPINE_MAX - Z_KEEL_MIN))
            lp[uv_layer].uv = (u, v)

    me = bpy.data.meshes.new("Hull_Mesh")
    bm.to_mesh(me)
    bm.free()

    ob = bpy.data.objects.new("Hull", me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mats["hull"])
    ob.data.materials.append(mats["carbon"])
    ob.data.materials.append(mats["deck_eva"])
    ob.data.materials.append(mats["hull_port"])
    _ensure_outward_normals(ob)
    _smooth(ob, 36.0)
    return ob


# ---------------------------------------------------------------------------
# 2. Foil Pockets Fairings, Smoked Windscreens, Bowsprit & Deck Gear
# ---------------------------------------------------------------------------

def build_foil_pockets(mats):
    """Symmetric composite foil arm pivot blisters fairing the trunnion exits."""
    bm = bmesh.new()
    px, py_abs, pz = 0.4968, 2.10, CANT_AXIS_Z  # blister on hull side; cant axis inside at 2.050
    for side in (1.0, -1.0):
        yc = side * py_abs
        pts = [
            (px - 0.85, yc - side * 0.16, pz - 0.05),
            (px - 0.35, yc + side * 0.06, pz + 0.01),
            (px + 0.05, yc + side * 0.07, pz + 0.02),
            (px + 0.45, yc + side * 0.06, pz + 0.01),
            (px + 0.90, yc - side * 0.16, pz - 0.03),
        ]
        def _rfn(k, n):
            s = math.sin(math.pi * (k + 0.35) / (n - 0.30))
            return (0.16 * s + 0.04, 0.13 * s + 0.03)
        _new_tube_segment(bm, pts, _rfn, n_circ=14, mat_idx=0)
    me = bpy.data.meshes.new("FoilPockets_Mesh")
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("FoilPockets", me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mats["carbon"])
    _ensure_outward_normals(ob)
    _smooth(ob, 32.0)
    return ob


def build_windscreens(mats):
    """Sleek smoked polycarbonate wrap-around aero windscreens seated flush on port & stbd pod coamings."""
    bm = bmesh.new()
    for side in (1.0, -1.0):
        for wx_front, z_off in [(-0.45, 0.16), (-4.05, 0.14)]:  # front of each cyclor pit
            sheer_z = _interp(_SHEER, wx_front)
            spine_z = _interp(_SPINE, wx_front)
            hb = _interp(_HB, wx_front)
            y_in = 0.44
            y_out = min(hb * 0.76, 1.76)
            # Wrap-around visor arch from inner spine wall -> forward peak -> outer coaming shoulder
            pts = [
                (wx_front - 0.55, side * y_in, spine_z - 0.04),
                (wx_front - 0.05, side * (0.72 * y_in + 0.28 * y_out), sheer_z + z_off + 0.05),
                (wx_front + 0.14, side * (0.48 * y_in + 0.52 * y_out), sheer_z + z_off + 0.04),
                (wx_front - 0.08, side * (0.20 * y_in + 0.80 * y_out), sheer_z + z_off),
                (wx_front - 0.65, side * y_out, sheer_z - 0.04),
            ]
            def _rfn(k, n):
                s = math.sin(math.pi * (k + 0.3) / (n - 0.4))
                return (0.055 * s + 0.020, 0.110 * s + 0.035)
            _new_tube_segment(bm, pts, _rfn, n_circ=14, mat_idx=0)
    me = bpy.data.meshes.new("Deck_Windscreens_Mesh")
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("Deck_Windscreens", me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mats["glass"])
    _ensure_outward_normals(ob)
    _smooth(ob, 35.0)
    return ob


def build_bowsprit(mats):
    """Sleek tapered carbon bowsprit + bobstay fairing protruding 2.25m from bow stem."""
    bm = bmesh.new()
    # Main spar from bow socket (9.45 -> 12.45)
    pts = [
        (9.45, 0.0, 1.07),
        (10.20, 0.0, 1.08),
        (11.30, 0.0, 1.09),
        (12.45, 0.0, 1.10),
    ]
    def _sprit_r(k, n):
        t = k / (n - 1)
        return (0.075 * (1.0 - 0.45 * t), 0.055 * (1.0 - 0.45 * t))
    _new_tube_segment(bm, pts, _sprit_r, n_circ=14, mat_idx=0)

    # Diagonal structural bobstay / aero strut from sprit tip under-boss down to stem
    b_pts = [
        (12.20, 0.0, 1.05),
        (11.10, 0.0, 0.80),
        (10.12, 0.0, 0.56),
    ]
    def _bob_r(k, n):
        return (0.024, 0.036)
    _new_tube_segment(bm, b_pts, _bob_r, n_circ=10, mat_idx=1)

    me = bpy.data.meshes.new("Bowsprit_Mesh")
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("Bowsprit", me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mats["carbon"])
    ob.data.materials.append(mats["titanium"])
    _ensure_outward_normals(ob)
    _smooth(ob, 35.0)
    return ob


def build_deck_gear(mats):
    """Symmetrical AC75 deck fittings: helm pedestals, chainplates, shroud tangs, mast collar, boom."""
    bm = bmesh.new()

    # Mast aero deck collar cuff sitting cleanly on spine around (1.8009, 0, 1.25)
    _new_tube_segment(
        bm,
        [(1.8009, 0.0, 1.20), (1.8009, 0.0, 1.40)],
        lambda k, n: (0.28, 0.52),
        n_circ=18,
        mat_idx=0,
    )

    # Symmetric port/stbd helm wheels, cyclor aero cones & gunwale chainplates
    for side in (1.0, -1.0):
        # Outer shroud chainplate aero fins at x=-0.10, y=±2.34
        _new_tube_segment(
            bm,
            [(-0.22, side * 2.34, 0.82), (0.05, side * 2.34, 0.96)],
            lambda k, n: (0.045, 0.095),
            n_circ=10,
            mat_idx=1,
        )
        # Two rectangular cyclor pits per side (aerial ref): recessed dark
        # floor, coaming rim, two seat/backrest blocks per pit. No dot seats.
        for pit_x0, pit_x1 in [(-3.40, -0.60), (-7.00, -4.20)]:
            y_c = side * 1.25
            z_floor = _interp(_SHEER, 0.5 * (pit_x0 + pit_x1)) - 0.60
            z_rim = _interp(_SHEER, 0.5 * (pit_x0 + pit_x1)) + 0.03
            # pit floor plate
            _new_tube_segment(bm, [(pit_x0 + 0.1, y_c, z_floor), (pit_x1 - 0.1, y_c, z_floor)],
                              lambda k, n: (0.52, 0.035), n_circ=12, mat_idx=2)
            # coaming rim: rectangular loop of tubes
            rim = [(pit_x0, y_c - side * 0.55, z_rim), (pit_x1, y_c - side * 0.55, z_rim),
                   (pit_x1, y_c + side * 0.55, z_rim), (pit_x0, y_c + side * 0.55, z_rim),
                   (pit_x0, y_c - side * 0.55, z_rim)]
            _new_tube_segment(bm, rim, lambda k, n: (0.055, 0.075), n_circ=10, mat_idx=0)
            # two cyclor seat/backrest blocks, heads below rim
            for sx in (pit_x0 + 0.75, pit_x1 - 0.75):
                _new_tube_segment(bm, [(sx, y_c, z_floor), (sx, y_c, z_floor + 0.42)],
                                  lambda k, n: (0.30, 0.16), n_circ=12, mat_idx=0)
                _new_tube_segment(bm, [(sx - 0.34, y_c, z_floor + 0.10), (sx - 0.34, y_c, z_floor + 0.52)],
                                  lambda k, n: (0.34, 0.07), n_circ=10, mat_idx=1)
                _new_tube_segment(bm, [(sx + 0.42, y_c - 0.16, z_floor + 0.22),
                                       (sx + 0.42, y_c + 0.16, z_floor + 0.22)],
                                  lambda k, n: (0.16, 0.16), n_circ=14, mat_idx=1)
    for side in (1.0, -1.0):  # helm wheels, aft pits
        y_c = side * 1.25
        zc = _interp(_SHEER, -6.6) - 0.18
        ring = [(-6.75, y_c + 0.26 * math.cos(a), zc + 0.26 * math.sin(a))
                for a in [i * math.pi / 6 for i in range(13)]]
        _new_tube_segment(bm, ring, lambda k, n: (0.028, 0.028), n_circ=8, mat_idx=1)
        _new_tube_segment(bm, [(-6.75, y_c, zc - 0.45), (-6.75, y_c, zc)],
                          lambda k, n: (0.05, 0.05), n_circ=10, mat_idx=0)
    # Flush foredeck jib tack track & aft mainsheet traveler bar (symmetric along Y)
    _new_tube_segment(
        bm,
        [(3.20, 0.0, 1.22), (6.50, 0.0, 1.17)],
        lambda k, n: (0.05, 0.025),
        n_circ=10,
        mat_idx=1,
    )
    _new_tube_segment(
        bm,
        [(-6.00, -0.75, 0.98), (-6.00, 0.0, 1.00), (-6.00, 0.75, 0.98)],  # under boom end
        lambda k, n: (0.032, 0.032),
        n_circ=10,
        mat_idx=1,
    )

    # Stern aero rudder actuator / antenna fairing horn
    _new_tube_segment(
        bm,
        [(-10.42, 0.0, 0.78), (-10.72, 0.0, 0.90)],
        lambda k, n: (0.035 * (1.0 - 0.4 * k), 0.045 * (1.0 - 0.4 * k)),
        n_circ=10,
        mat_idx=0,
    )

    me = bpy.data.meshes.new("DeckGear_Mesh")
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("DeckGear", me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mats["carbon"])
    ob.data.materials.append(mats["titanium"])
    ob.data.materials.append(mats["deck_eva"])
    _ensure_outward_normals(ob)
    _smooth(ob, 35.0)
    return ob


# ---------------------------------------------------------------------------
# 3. Canting AC75 T-Foils (Arched Arm + Bulbs + 4.00m Anhedral Wing)
# ---------------------------------------------------------------------------

def build_foil_assembly(side_name, side_sign, pivot_ob, mats):
    """Canting foil on Class Rule Fig 10.2 datum.

    Cant axis y=+/-2.050, z=+0.520 (pivot). Reference pose (cant 7.5 deg):
    outboard wing tip y=+/-3.911, deepest point z=-5.210. Wing runs
    diagonally in transverse view (inboard tip high, ~33 deg below
    horizontal outboard, Fig 10.2 56 deg from vertical), span 3.65 m
    inside the Fig 10.1 4.500 m box. Arm is thick faired one-design stock.
    Returns (arm_ob, flap_ob); both parented to the cant pivot.
    """
    px = 0.4968
    # Wing axis endpoints (centreline of section), port-positive y magnitudes
    y_in, z_in = 0.85, -3.19
    y_out, z_out = FOIL_HALF_BEAM - 0.017, -5.184  # centre; thickness+droop reach tip/draft
    bulb_s = 0.78
    bulb_y = side_sign * (y_in + bulb_s * (y_out - y_in))
    bulb_z = z_in + bulb_s * (z_out - z_in)
    bulb_x = 0.0

    bm = bmesh.new()
    # 1) Thick arched arm: exits hull side, runs out, curves down to bulb
    arm_pts = [
        (px, side_sign * CANT_AXIS_Y, CANT_AXIS_Z),
        (0.46, side_sign * 2.52, 0.44),
        (0.36, side_sign * 3.02, 0.10),
        (0.24, side_sign * 3.30, -0.85),
        (0.12, side_sign * 3.32, -2.15),
        (0.04, side_sign * 3.26, -3.55),
        (bulb_x, bulb_y, bulb_z),
    ]
    # resample smooth-ish via catmull-rom-ish subdivision
    smooth_pts = []
    for i in range(len(arm_pts) - 1):
        p0 = Vector(arm_pts[max(0, i - 1)]); p1 = Vector(arm_pts[i])
        p2 = Vector(arm_pts[i + 1]); p3 = Vector(arm_pts[min(len(arm_pts) - 1, i + 2)])
        for j in range(6):
            t = j / 6.0
            smooth_pts.append(tuple(0.5 * ((2 * p1) + (-p0 + p2) * t +
                              (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t +
                              (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t)))
    smooth_pts.append(arm_pts[-1])
    arm_rings = []
    n_arm = len(smooth_pts)
    for i, (ax, ay, az) in enumerate(smooth_pts):
        t = i / (n_arm - 1)
        chord = 0.78 - 0.28 * t          # thick faired arm (was 0.44->0.36)
        prof = _naca_section(chord=chord, t_ratio=0.20, n_pts=36, close_te=True)
        if i < n_arm - 1:
            dp = Vector(smooth_pts[i + 1]) - Vector((ax, ay, az))
        else:
            dp = Vector((ax, ay, az)) - Vector(smooth_pts[i - 1])
        n_yz = Vector((0.0, -dp.z, dp.y)).normalized()
        arm_rings.append([Vector((ax + 0.25 * chord - cx, ay, az)) + n_yz * cz
                          for cx, cz in prof])
    _append_loft_to_bm(bm, arm_rings, mat_idx=0, cap_start=True, cap_end=True)
    _new_tube_segment(bm, [(px, side_sign * yy, CANT_AXIS_Z)
                           for yy in (1.80, 2.00, 2.20, 2.40, 2.68)],
                      lambda k, n: (0.24, 0.20), n_circ=18, mat_idx=0)  # trunnion through hull/pocket

    # 2) Torpedo bulb at wing junction
    b_pts = [(bulb_x + d, bulb_y, bulb_z) for d in (0.62, 0.35, 0.02, -0.34, -0.66)]
    b_radii = [0.02, 0.13, 0.155, 0.11, 0.018]
    _new_tube_segment(bm, b_pts, lambda k, n: (b_radii[k], b_radii[k] * 0.85),
                      n_circ=24, mat_idx=0)

    # 3) Diagonal wing, front 68% chord (flap is separate object)
    def wing_section(s_frac, chord_frac, x_shift=0.0, z_shift=0.0):
        wy = side_sign * (y_in + s_frac * (y_out - y_in))
        wz = z_in + s_frac * (z_out - z_in)
        chord = (0.95 - 0.30 * (s_frac ** 1.3)) * chord_frac
        x_le = bulb_x + 0.30 * (0.95 - 0.30 * (s_frac ** 1.3)) - 0.22 * s_frac + x_shift
        prof = _naca_section(chord=chord, t_ratio=0.14, n_pts=36, close_te=True)
        return [Vector((x_le - cx, wy + side_sign * cz * 0.548, wz + cz * 0.837 + z_shift))
                for (cx, cz) in prof]

    n_span = 41
    wing_rings = [wing_section(i / (n_span - 1), 0.68) for i in range(n_span)]
    _append_loft_to_bm(bm, wing_rings, mat_idx=1, cap_start=True, cap_end=True)
    # black tip caps (ETNZ), outer 12%
    for f in bm.faces:
        if f.material_index == 1 and any(abs(v.co.y) > 3.55 for v in f.verts):
            f.material_index = 2

    me = bpy.data.meshes.new(f"FoilArm_{side_name}_Mesh")
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(f"FoilArm_{side_name}", me)
    ob["appendage"] = True
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mats["foil_arm"])     # teal arm (ETNZ)
    ob.data.materials.append(mats["foil_carbon"])  # black wing
    ob.data.materials.append(mats["foil_tip"])
    _ensure_outward_normals(ob); _smooth(ob, 30.0)
    _parent_to_pivot(ob, pivot_ob)

    # 4) Flap: rear 32% chord, hinge gap, slight droop; separate driven part
    bm_f = bmesh.new()
    flap_rings = []
    for i in range(n_span):
        sf = i / (n_span - 1)
        full_chord = 0.95 - 0.30 * (sf ** 1.3)
        ring = wing_section(sf, 0.32, x_shift=-0.68 * full_chord - 0.015, z_shift=-0.012)
        flap_rings.append(ring)
    _append_loft_to_bm(bm_f, flap_rings, mat_idx=0, cap_start=True, cap_end=True)
    for sf in (0.08, 0.30, 0.52, 0.74, 0.94):  # hinge knuckles into wing TE
        wy = side_sign * (y_in + sf * (y_out - y_in))
        wz = z_in + sf * (z_out - z_in)
        fc = 0.95 - 0.30 * (sf ** 1.3)
        x_h = bulb_x + 0.30 * fc - 0.22 * sf - 0.68 * fc
        _new_tube_segment(bm_f, [(x_h + 0.10, wy, wz), (x_h - 0.06, wy, wz - 0.012)],
                          lambda k, n: (0.035, 0.035), n_circ=10, mat_idx=0)
    me_f = bpy.data.meshes.new(f"FoilFlap_{side_name}_Mesh")
    bm_f.to_mesh(me_f); bm_f.free()
    ob_f = bpy.data.objects.new(f"FoilFlap_{side_name}", me_f)
    ob_f["appendage"] = True
    bpy.context.collection.objects.link(ob_f)
    ob_f.data.materials.append(mats["foil_carbon"])
    _ensure_outward_normals(ob_f); _smooth(ob_f, 30.0)
    _parent_to_pivot(ob_f, pivot_ob)
    return ob, ob_f


# ---------------------------------------------------------------------------
# 4. Stern Deep T-Rudder Assembly (Parented to Pivot_Rudder)
# ---------------------------------------------------------------------------

def build_rudder_assembly(pivot_ob, mats):
    rx = -10.5984
    bm = bmesh.new()

    # Strut from above stern transom mount (+0.78 m) down to T-elevator (-3.72 m)
    n_rud = 12
    strut_rings = []
    for k in range(n_rud):
        t = k / (n_rud - 1)
        zz = 0.78 + t * (RUDDER_DRAFT_Z - 0.78)
        chord = 0.44 - 0.14 * t
        prof = _naca_section(chord=chord, t_ratio=0.11, n_pts=36, close_te=True)
        strut_rings.append([Vector((rx + 0.28 * chord - cx, cz, zz)) for (cx, cz) in prof])
    _append_loft_to_bm(bm, strut_rings, mat_idx=0, cap_start=True, cap_end=True)

    # Horizontal T-foil rudder elevator at z = -3.72 m, span = 1.90 m
    n_sp = 25
    elev_rings = []
    for i in range(n_sp):
        u = i / (n_sp - 1)
        s = 2.0 * u - 1.0
        yy = 0.95 * s
        chord = 0.32 * (1.0 - 0.48 * (abs(s) ** 1.6))
        x_le = rx + 0.18 * chord - 0.12 * (abs(s) ** 1.5)
        prof = _naca_section(chord=chord, t_ratio=0.10, n_pts=36, close_te=True)
        elev_rings.append([Vector((x_le - cx, yy, RUDDER_DRAFT_Z + cz)) for (cx, cz) in prof])
    _append_loft_to_bm(bm, elev_rings, mat_idx=0, cap_start=True, cap_end=True)

    # Painted pintle housing connecting transom (-10.50) to upper shaft (-10.5984)
    _new_tube_segment(
        bm,
        [(-10.45, 0.0, 0.56), (-10.62, 0.0, 0.56)],
        lambda k, n: (0.075, 0.095),
        n_circ=14,
        mat_idx=1,
    )

    me = bpy.data.meshes.new("Rudder_Mesh")
    bm.to_mesh(me)
    bm.free()

    ob = bpy.data.objects.new("Rudder", me)
    ob["appendage"] = True
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mats["foil_carbon"])
    ob.data.materials.append(mats["titanium"])
    _ensure_outward_normals(ob)
    _smooth(ob, 30.0)

    _parent_to_pivot(ob, pivot_ob)
    return ob


# ---------------------------------------------------------------------------
# 5. Rotating D-Section AC75 Carbon Mast + Spreaders + Boom + Standing Rigging
# ---------------------------------------------------------------------------

def _sail_sheet(name, rows, mat, flip=False):
    """Grid sheet mesh from rows of Vector rows; double-sided via material."""
    bm = bmesh.new()
    grid = [[bm.verts.new(v) for v in row] for row in rows]
    for i in range(len(grid) - 1):
        for j in range(len(grid[0]) - 1):
            try:
                bm.faces.new([grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]] if flip else [grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]])
            except ValueError:
                pass
    uv = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        for lp in f.loops:
            lp[uv].uv = ((lp.vert.co.x + 10.5) / 23.0, lp.vert.co.z / 30.0)
    me = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.data.materials.append(mat)
    mat.use_backface_culling = False
    _smooth(ob, 40.0)
    return ob


def build_mast_and_rigging(pivot_ob, mats):
    """RIG_REFERENCE: D-mast raked 5 deg, boom 7.800 aft of mast (Fig 15.1),
    twin-skin main (two skins, deck-sweeper foot) + jib, standing rigging.
    Never ships in hull-only GLB; Unity bake owns animated sails."""
    mx, mz0 = 1.8009, 1.32
    rake = math.tan(math.radians(MAST_RAKE_DEG))
    mz1 = mz0 + MAST_SPAR * math.cos(math.radians(MAST_RAKE_DEG))
    head_x = mx - rake * (mz1 - mz0)

    def mast_x(z):
        return mx - rake * (z - mz0)

    # 1) D-section mast
    bm_m = bmesh.new()
    mast_rings = []
    for i in range(44):
        t = i / 43.0
        zz = mz0 + t * (mz1 - mz0)
        chord = 0.68 - 0.34 * (t ** 1.15)
        prof = _naca_section(chord=chord, t_ratio=0.36 if t < 0.75 else 0.32,
                             n_pts=36, close_te=True)
        x_le = mast_x(zz) + 0.25 * chord
        mast_rings.append([Vector((x_le - cx, cz, zz)) for (cx, cz) in prof])
    _append_loft_to_bm(bm_m, mast_rings, mat_idx=0, cap_start=True, cap_end=True)
    _new_tube_segment(bm_m, [(head_x + 0.15, 0.0, mz1 - 0.08), (head_x - 0.58, 0.0, mz1 - 0.02)],
                      lambda k, n: (0.032, 0.025), n_circ=12, mat_idx=1)
    for side in (1.0, -1.0):  # spreader pair, tips carry shrouds
        _new_tube_segment(bm_m, [(mast_x(16.2), 0.0, 16.2), (mast_x(16.45) - 0.28, side * 1.45, 16.45)],
                          lambda k, n: (0.028 * (1.0 - 0.4 * k), 0.048 * (1.0 - 0.4 * k)),
                          n_circ=12, mat_idx=1)
    me_m = bpy.data.meshes.new("Mast_Mesh"); bm_m.to_mesh(me_m); bm_m.free()
    ob_m = bpy.data.objects.new("Mast", me_m)
    bpy.context.collection.objects.link(ob_m)
    ob_m.data.materials.append(mats["carbon"]); ob_m.data.materials.append(mats["titanium"])
    _ensure_outward_normals(ob_m); _smooth(ob_m, 30.0)
    _parent_to_pivot(ob_m, pivot_ob)

    # 2) Boom: 7.800 m aft of mast, deck-sweeper cowl
    bm_b = bmesh.new()
    boom_end_x = mx - 7.800
    boom_pts = [(bx, 0.0, _interp(_SPINE, bx) + 0.10)
                for bx in (1.55, 0.40, -1.50, -3.60, -5.00, boom_end_x)]
    _new_tube_segment(bm_b, boom_pts,
                      lambda k, n: (0.11 - 0.035 * (k / (n - 1)), 0.12 - 0.03 * (k / (n - 1))),
                      n_circ=16, mat_idx=0)
    me_b = bpy.data.meshes.new("Boom_Mesh"); bm_b.to_mesh(me_b); bm_b.free()
    ob_b = bpy.data.objects.new("Boom", me_b)
    bpy.context.collection.objects.link(ob_b)
    ob_b.data.materials.append(mats["carbon"])
    _ensure_outward_normals(ob_b); _smooth(ob_b, 30.0)

    # 3) Twin-skin mainsail: two cambered skins offset from centreline,
    # wide at foot (deck sweeper), converging at head; square top.
    skins = []
    for side, nm in ((1.0, "MainSail_Port"), (-1.0, "MainSail_Stbd")):
        rows = []
        for i in range(17):
            t = i / 16.0                       # foot -> head
            z = 1.55 + t * (mz1 - 0.55 - 1.55)
            luff_x = mast_x(z) - 0.18
            chord = 7.55 * (1.0 - 0.62 * (t ** 1.25)) + 0.9 * math.sin(math.pi * t)
            row = []
            for j in range(13):
                u = j / 12.0                   # luff -> leech
                camber = side * (0.44 * (1.0 - t) + 0.05) * math.sin(math.pi * min(1.0, u * 1.15))
                row.append(Vector((luff_x - u * chord, camber, z - 0.25 * u * (1.0 - t))))
            rows.append(row)
        skins.append(_sail_sheet(nm, rows, mats["sail_main"], flip=(side < 0)))

    # 4) Jib on forestay (tack x 9.90, JG 8.10 fwd of mast), cambered
    rows = []
    for i in range(15):
        t = i / 14.0                           # foot -> head
        z = 1.45 + t * (26.6 - 1.45)
        luff_x = 9.90 + (mast_x(26.9) - 9.90) * t
        chord = 6.9 * (1.0 - t) ** 0.92
        row = []
        for j in range(11):
            u = j / 10.0
            row.append(Vector((luff_x - u * chord,
                               0.22 * (1.0 - t) * math.sin(math.pi * u), z)))
        rows.append(row)
    jib = _sail_sheet("Jib", rows, mats["sail_jib"])

    # 5) Standing rigging
    bm_r = bmesh.new()
    shroud_r = lambda k, n: (0.013, 0.013)
    for side in (1.0, -1.0):
        _new_tube_segment(bm_r, [(-0.08, side * 2.34, 1.00),
                                 (mast_x(16.45) - 0.28, side * 1.45, 16.45),
                                 (mast_x(26.8), side * 0.10, 26.80)], shroud_r, n_circ=8, mat_idx=0)
        _new_tube_segment(bm_r, [(-0.08, side * 2.34, 1.00), (mast_x(16.25), side * 0.12, 16.25)],
                          shroud_r, n_circ=8, mat_idx=0)
    _new_tube_segment(bm_r, [(9.90, 0.0, 1.18), (mast_x(26.9), 0.0, 26.90)],
                      lambda k, n: (0.015, 0.015), n_circ=8, mat_idx=0)
    _new_tube_segment(bm_r, [(12.38, 0.0, 1.20), (mast_x(28.6), 0.0, 28.60)],
                      lambda k, n: (0.014, 0.014), n_circ=8, mat_idx=0)
    me_r = bpy.data.meshes.new("Rig_Wires_Mesh"); bm_r.to_mesh(me_r); bm_r.free()
    ob_r = bpy.data.objects.new("Rig_Wires", me_r)
    bpy.context.collection.objects.link(ob_r)
    ob_r.data.materials.append(mats["rig_wire"])
    _ensure_outward_normals(ob_r); _smooth(ob_r, 35.0)
    return ob_m, ob_b, ob_r, skins, jib


# ---------------------------------------------------------------------------
# Assembly
# ---------------------------------------------------------------------------

def _ensure_uvs(ob):
    if ob.type != "MESH" or ob.data.uv_layers:
        return
    uv = ob.data.uv_layers.new(name="UVMap")
    for loop in ob.data.loops:
        co = ob.data.vertices[loop.vertex_index].co
        uv.data[loop.index].uv = ((co.x + 10.5) / 23.0, (co.z + 5.3) / 8.0)


def _organize_collections(export_objs, rig_objs, pivot_objs):
    scene_col = bpy.context.scene.collection
    cols = {}
    for name in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH"):
        col = bpy.data.collections.new(name)
        scene_col.children.link(col)
        cols[name] = col
    def move(ob, col):
        for c in list(ob.users_collection):
            c.objects.unlink(ob)
        col.objects.link(ob)
    for ob in export_objs:
        move(ob, cols["EXPORT_HULL"]); _ensure_uvs(ob)
    for ob in rig_objs:
        move(ob, cols["RIG_REFERENCE"])
    for ob in pivot_objs:
        move(ob, cols["PIVOTS"])
    # REFS intentionally empty: Ref_* empties leaked into GLB (round-1 P0).
    return cols


def build_ac75(out_blend):
    _clear_scene()
    tex_dir = os.path.join(os.path.dirname(out_blend), "textures")
    mats = make_materials(tex_dir)

    hull = build_hull(mats)
    pockets = build_foil_pockets(mats)
    screens = build_windscreens(mats)
    sprit = build_bowsprit(mats)
    gear = build_deck_gear(mats)

    piv_list = cad.place_pivots(SPEC_PIVOTS_GLTF, collection="Pivots")
    bpy.context.view_layer.update()
    pivots = {o.name: o for o in piv_list}
    arm_p, flap_p = build_foil_assembly("Port", +1.0, pivots["Pivot_Foil_Port"], mats)
    arm_s, flap_s = build_foil_assembly("Stbd", -1.0, pivots["Pivot_Foil_Stbd"], mats)
    rudder = build_rudder_assembly(pivots["Pivot_Rudder"], mats)
    mast, boom, wires, skins, jib = build_mast_and_rigging(pivots["Pivot_Mast"], mats)

    # Cant animation range on pivots: frame 1 = Fig 10.2 reference pose
    # (both down, audit pose), frame 61 = raised 68 deg. Master only.
    scene = bpy.context.scene
    scene.frame_start, scene.frame_end, scene.frame_current = 1, 61, 1
    for nm, sign in (("Pivot_Foil_Port", 1.0), ("Pivot_Foil_Stbd", -1.0)):
        piv = pivots[nm]
        piv.rotation_euler = (0.0, 0.0, 0.0)
        piv.keyframe_insert("rotation_euler", frame=1)
        piv.rotation_euler = (sign * math.radians(68.0), 0.0, 0.0)
        piv.keyframe_insert("rotation_euler", frame=61)
        piv.rotation_euler = (0.0, 0.0, 0.0)
    scene["ac75_identity"] = "AC37 ETNZ (D4)"
    scene["ac75_foil_datum"] = "Fig10.2 cant axis y2.050 z0.520, tip y3.911 z-5.210 @cant7.5"

    _organize_collections(
        [hull, pockets, screens, sprit, gear, arm_p, flap_p, arm_s, flap_s, rudder],
        [mast, boom, wires, jib] + skins,
        piv_list)
    # drop legacy empty Pivots collection from place_pivots
    legacy = bpy.data.collections.get("Pivots")
    if legacy is not None and not legacy.objects and not legacy.children:
        bpy.data.collections.remove(legacy)

    bpy.context.view_layer.update()
    os.makedirs(os.path.dirname(out_blend), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    print(f"Built AC75 model saved to: {out_blend}")


def main():
    if "--" in sys.argv:
        args = sys.argv[sys.argv.index("--") + 1:]
    else:
        args = []
    if not args:
        raise SystemExit("Usage: blender --background --python build_ac75.py -- <out_blend>")
    build_ac75(os.path.abspath(args[0]))


if __name__ == "__main__":
    main()
