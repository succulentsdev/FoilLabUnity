"""
Gitana 17 (Maxi Edmond de Rothschild) blockout/master seed builder.
Gitana 18 excluded. Conventions: +X bow, +Y port, +Z up, Z=0 waterline.

Round-2 2026-12-15 (review.md): beam text as top decal ribbons reading
both sides, exact five collections, denser beam/case/housing intersections.
Integrator pass 2026-12-15 (audit 02-model-audit.md): beam 23.0 m,
flat-bottom hard-chine inverted-bow hulls, navy topsides with white
Cleon Peterson-style line art, white decks/beams with GITANA 17 beam-top
text, straight rectangular beams, open lattice nets, low angular white
cuddy, low ama rudder housings, L-foil legs through ama cases, central
board without the invented skate wing, bowsprit + sails in RIG_REFERENCE,
collections EXPORT_HULL/RIG_REFERENCE/PIVOTS/REFS/SCRATCH, UV0 everywhere.
CLI: blender --background --python build_gitana-17.py -- <out_blend>
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

_HERE = os.path.dirname(os.path.abspath(__file__))
_PIPE_BLENDER = os.path.abspath(os.path.join(_HERE, "..", "blender"))
for _d in (_PIPE_BLENDER, _HERE):
    if _d not in sys.path:
        sys.path.insert(0, _d)

import boat_cad as cad


# ---------------------------------------------------------------------------
# Principal Dimensions & Exact Pivots (from specs/gitana-17.json)
# ---------------------------------------------------------------------------

LOA = 32.00             # Main vaka X = -16.00 .. +16.00 m
BEAM = 23.00            # official; FLOAT_Y = +-10.40 m, ama half-width 1.10 m -> 23.00 m exact
FLOAT_Y = 10.40
Z_KEEL_MIN = -0.78      # waterlineOffsetY = 0.78 m
Z_DECK_MAX = 2.42       # hullDepth = 2.42 - (-0.78) = 3.20 m exact
DRAFT_Z = -4.65         # draft = 4.65 m exact

MAST_X = 4.20
MAST_Z = 2.7388
MAST_RAKE = math.radians(2.5)
MAST_LEN = 34.66        # spar ~35 m class; step 2.74 + spar*cos(rake) = air draught 37.4 m

FOIL_X = 2.90
FOIL_Y_ABS = 10.40      # foil leg through ama case, just inboard of ama centreline +-10.40
BOARD_X = 1.60
RUDDER_MAIN_X = -15.20
RUDDER_FLOAT_X = -14.50

SPEC_PIVOTS_GLTF = {
    "Pivot_Mast": [4.2, 2.7388, 0.0],
    "Pivot_Boom": [4.1405, 4.1005, 0.0],
    "Pivot_Centerboard": [1.6, 2.533, 0.0],
    "Pivot_Foil_Port": [2.9, 2.743, -10.4],
    "Pivot_Foil_Stbd": [2.9, 2.743, 10.4],
    "Pivot_Rudder": [-15.2, 0.0834, 0.0],
    "Pivot_Rudder_Port": [-14.5, 0.2417, -10.4],
    "Pivot_Rudder_Stbd": [-14.5, 0.2417, 10.4],
}

# Main hull station table: (x, half_deck_w, sheer_z, crown_z, keel_z, bilge_w)
# Max crown <= 2.42 m, min keel = -0.78 m -> hullDepth = 3.20 m exact
_MAIN_STATIONS = [
    (-16.00, 0.82, 1.92, 2.04,  0.10, 0.62),
    (-14.20, 0.98, 2.02, 2.16, -0.28, 0.76),
    (-11.00, 1.12, 2.12, 2.28, -0.58, 0.90),
    ( -6.50, 1.24, 2.20, 2.38, -0.74, 1.00),
    ( -2.00, 1.28, 2.24, 2.42, -0.78, 1.04),
    (  2.50, 1.22, 2.24, 2.42, -0.78, 0.98),
    (  6.50, 1.04, 2.18, 2.34, -0.72, 0.82),
    ( 10.50, 0.74, 2.06, 2.20, -0.58, 0.56),
    ( 13.60, 0.40, 1.92, 2.02, -0.40, 0.28),
    ( 15.30, 0.15, 1.76, 1.84, -0.22, 0.09),
    ( 16.00, 0.02, 1.62, 1.66, -0.08, 0.012),
]

# Outer ama float station table: (x, half_w, sheer_z, crown_z, keel_z, bilge_w)
# Max FLOAT_Y + 1.050 = 11.400 m -> total beam = 22.80 m exact; Z inside [-0.78 .. +2.42]
_FLOAT_STATIONS = [
    (-15.55, 0.52, 2.14, 2.26, -0.10, 0.40),
    (-13.80, 0.72, 2.18, 2.30, -0.26, 0.56),
    (-10.00, 0.92, 2.22, 2.34, -0.36, 0.74),
    ( -5.00, 1.06, 2.26, 2.38, -0.42, 0.86),
    (  0.50, 1.10, 2.28, 2.40, -0.44, 0.90),
    (  5.50, 0.98, 2.24, 2.36, -0.40, 0.78),
    ( 10.00, 0.68, 2.14, 2.26, -0.28, 0.50),
    ( 13.20, 0.34, 2.00, 2.08, -0.15, 0.24),
    ( 14.80, 0.12, 1.84, 1.90, -0.04, 0.07),
    ( 15.35, 0.02, 1.70, 1.74,  0.02, 0.012),
]


def _interp_table(table, col_idx, x):
    xs = [s[0] for s in table]
    ys = [s[col_idx] for s in table]
    return cad.pchip_interp(list(zip(xs, ys)), x)


def _clamp01(v):
    return max(0.0, min(1.0, float(v)))


# ---------------------------------------------------------------------------
# Topology, Lofting & Pivot Utilities
# ---------------------------------------------------------------------------

def _clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def _smooth(ob, deg=35.0):
    cad.set_auto_smooth(ob.data, deg)


def _ensure_outward_normals(ob):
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


def _cap_ring_strips(bm, ring, flip=False, mat_idx=0):
    n = len(ring)
    if n < 3:
        return
    if n == 3:
        try:
            f = bm.faces.new(list(reversed(ring)) if flip else ring)
            f.material_index = mat_idx
        except ValueError:
            pass
        return
    i, j = 1, n - 1
    first = [ring[0], ring[1], ring[n - 1]]
    try:
        f = bm.faces.new(list(reversed(first)) if flip else first)
        f.material_index = mat_idx
    except ValueError:
        pass
    while i + 1 < j:
        if i + 1 == j - 1:
            tri = [ring[i], ring[i + 1], ring[j]]
            try:
                f = bm.faces.new(list(reversed(tri)) if flip else tri)
                f.material_index = mat_idx
            except ValueError:
                pass
            break
        quad = [ring[i], ring[i + 1], ring[j - 1], ring[j]]
        try:
            f = bm.faces.new(list(reversed(quad)) if flip else quad)
            f.material_index = mat_idx
        except ValueError:
            pass
        i += 1
        j -= 1


def _append_loft(bm, rings, mat_idx=0, cap_start=True, cap_end=True):
    bm_rings = [[bm.verts.new(Vector(p)) for p in r] for r in rings]
    nr = len(bm_rings)
    nv = len(bm_rings[0])
    for i in range(nr - 1):
        r0, r1 = bm_rings[i], bm_rings[i + 1]
        for j in range(nv):
            jn = (j + 1) % nv
            try:
                f = bm.faces.new([r0[j], r0[jn], r1[jn], r1[j]])
                f.material_index = mat_idx
            except ValueError:
                pass
    if cap_start:
        _cap_ring_strips(bm, bm_rings[0], flip=True, mat_idx=mat_idx)
    if cap_end:
        _cap_ring_strips(bm, bm_rings[-1], flip=False, mat_idx=mat_idx)
    return bm_rings


def _new_tube(bm, pts, r_fn, n_circ=16, mat_idx=0, cap_start=True, cap_end=True):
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
            ring.append(p + b * (rx * math.cos(th)) + n * (ry * math.sin(th)))
        rings.append(ring)
    return _append_loft(bm, rings, mat_idx=mat_idx, cap_start=cap_start, cap_end=cap_end)


def _naca_section(chord=1.0, t_ratio=0.12, n_pts=28):
    n_half = max(6, int(n_pts) // 2)
    upper, lower = [], []
    te_half = 0.0018 * chord
    for i in range(n_half + 1):
        beta = math.pi * i / n_half
        u = 0.5 * (1.0 - math.cos(beta))
        yt = 5.0 * t_ratio * chord * (
            0.2969 * math.sqrt(max(0.0, u))
            - 0.1260 * u
            - 0.3516 * u * u
            + 0.2843 * u * u * u
            - 0.1036 * u * u * u * u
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


def _superellipse(rx, ry, exp=0.45, n=24):
    pts = []
    for k in range(n):
        th = 2.0 * math.pi * k / n
        c, s = math.cos(th), math.sin(th)
        pts.append((rx * math.copysign(abs(c) ** exp, c), ry * math.copysign(abs(s) ** exp, s)))
    return pts


def _parent_to_pivot(ob, pivot_ob):
    piv = pivot_ob.matrix_world.translation.copy()
    me = ob.data
    for v in me.vertices:
        v.co -= piv
    me.update()
    ob.parent = pivot_ob
    ob.matrix_parent_inverse = Matrix.Identity(4)
    ob.location = (0.0, 0.0, 0.0)


# ---------------------------------------------------------------------------
# Gitana 17 Textures & Materials (Metallic Navy / Crisp White / Gold-Yellow)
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


def _stamp_text(base_rgba, text, color, cx, cy, target_w, target_h):
    from PIL import Image, ImageDraw
    f = _pick_font(220)
    probe = ImageDraw.Draw(Image.new("L", (16, 16)))
    bb = probe.textbbox((0, 0), text, font=f)
    mask = Image.new("L", (max(1, bb[2] - bb[0] + 20), max(1, bb[3] - bb[1] + 20)), 0)
    ImageDraw.Draw(mask).text((10 - bb[0], 10 - bb[1]), text, font=f, fill=255)
    cr = mask.crop(mask.getbbox()) if mask.getbbox() else mask
    col = Image.new("RGBA", cr.size, (*color, 255))
    col.putalpha(cr)
    col = col.resize((max(1, int(target_w)), max(1, int(target_h))), Image.LANCZOS)
    base_rgba.alpha_composite(col, (int(cx - col.width // 2), int(cy - col.height // 2)))


def make_textures(tex_dir):
    from PIL import Image, ImageDraw
    os.makedirs(tex_dir, exist_ok=True)
    # Navy topsides, white line art + white aft sweep, small yellow accent.
    # Dual row: row0 starboard (stern->bow), row1 port (bow->stern) so text reads both sides.
    w, h = 2048, 512
    navy=(13,32,72,255); white=(240,244,248,255); yellow=(245,197,0,255)
    img = Image.new("RGBA", (w, h * 2), navy)
    dr = ImageDraw.Draw(img)
    for row_idx, is_port in ((0, False), (1, True)):
        y0=row_idx*h; y1=y0+h
        # u along hull stern(0)->bow(1) in boat terms; map to pixel x per row
        def X(u): return int(w*u) if not is_port else int(w*(1-u))
        # white organic sweep low aft/mid (side_full.jpg) + white stern cap top
        pts=[(X(0.02),y0+int(h*0.58)),(X(0.26),y0+int(h*0.62)),(X(0.40),y0+int(h*0.80)),(X(0.34),y0+int(h*0.98)),(X(0.02),y0+int(h*0.98))]
        dr.polygon(pts, fill=white)
        # thin yellow accent under deck edge (v high = top of row? deck at vz~1 -> row bottom in image coords handled by UV; draw near y1)
        dr.rectangle([0,y1-int(h*0.06),w,y1-int(h*0.035)], fill=yellow)
        # white Cleon-style line art: flowing figure curves
        import math as _m
        for k,(cu,cv,amp,ph) in enumerate([(0.62,0.45,0.20,0.0),(0.74,0.55,0.16,1.7),(0.52,0.62,0.13,3.1),(0.86,0.42,0.12,0.8)]):
            curve=[]
            for i in range(61):
                t=i/60.0; u=cu-0.16+0.32*t; v=cv+amp*_m.sin(ph+t*5.2)*(1-t*0.4)
                curve.append((X(u), y0+int(h*v)))
            dr.line(curve, fill=white, width=7)
            # head circle
            cx,cy=X(cu+0.10),y0+int(h*(cv-0.16)); r=int(h*0.075)
            dr.ellipse([cx-r,cy-r,cx+r,cy+r], outline=white, width=7)
        _stamp_text(img, "GITANA 17", white[:3], X(0.24), y0+int(h*0.52), 430, 92)
        _stamp_text(img, "17", white[:3], X(0.66), y0+int(h*0.78), 150, 105)
        _stamp_text(img, "EDMOND DE ROTHSCHILD", white[:3], X(0.60), y0+int(h*0.24), 520, 40)
    hull_png = os.path.join(tex_dir, "tex_gitana-17_hull_basecolor.png")
    img.convert("RGB").save(hull_png)
    # Beam: plain white. GITANA 17 text ships as separate top decal ribbons
    # (round-2): text baked into the beam box texture mirrored on the reverse
    # face; decals are single-sided top ribbons, one per half, rotated so the
    # text reads correctly from each side.
    bw,bh=512,128
    beam=Image.new("RGBA",(bw,bh),(242,245,248,255))
    beam_png=os.path.join(tex_dir,"tex_gitana-17_beam_basecolor.png"); beam.convert("RGB").save(beam_png)
    dw,dh=1600,300
    decal=Image.new("RGBA",(dw,dh),(0,0,0,0))
    _stamp_text(decal,"GITANA 17",(13,32,72),dw//2,dh//2,1400,230)
    decal_png=os.path.join(tex_dir,"tex_gitana-17_beam_decal.png"); decal.save(decal_png)
    # Sail: black with white line art
    sw,sh=1024,1024
    sail=Image.new("RGBA",(sw,sh),(18,18,22,255)); sdr=ImageDraw.Draw(sail)
    import math as _m
    for cu,cv,amp,ph in [(0.45,0.35,0.16,0.0),(0.60,0.60,0.20,2.0),(0.35,0.78,0.13,4.0)]:
        curve=[(int(sw*(cu-0.28+0.56*(i/60))), int(sh*(cv+amp*_m.sin(ph+i/60*5.0)))) for i in range(61)]
        sdr.line(curve,fill=white,width=9)
        cx,cy=int(sw*(cu+0.18)),int(sh*(cv-0.14)); r=70
        sdr.ellipse([cx-r,cy-r,cx+r,cy+r],outline=white,width=9)
    _stamp_text(sail,"GITANA 17",white[:3],sw//2,int(sh*0.90),560,84)
    sail_png=os.path.join(tex_dir,"tex_gitana-17_sail_basecolor.png"); sail.convert("RGB").save(sail_png)
    return hull_png, beam_png, sail_png, decal_png

def _mat_pbr(name, rgba, metallic=0.0, roughness=0.35):
    m = bpy.data.materials.new(name=name)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = rgba
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return m


def _img_mat(name, path, metallic=0.14, roughness=0.22, uv_scale=None):
    m = bpy.data.materials.new(name=name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    tex = nt.nodes.new("ShaderNodeTexImage")
    im = bpy.data.images.load(path, check_existing=True)
    im.pack()
    tex.image = im
    uvn = nt.nodes.new("ShaderNodeUVMap")
    uvn.uv_map = "UVMap"
    if uv_scale:
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (uv_scale[0], uv_scale[1], 1.0)
        nt.links.new(uvn.outputs["UV"], mp.inputs["Vector"])
        nt.links.new(mp.outputs["Vector"], tex.inputs["Vector"])
    else:
        nt.links.new(uvn.outputs["UV"], tex.inputs["Vector"])
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    return m


def _decal_mat(name, path):
    m = _img_mat(name, path, metallic=0.0, roughness=0.35)
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    tex = next(n for n in m.node_tree.nodes if n.type == "TEX_IMAGE")
    m.node_tree.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    if hasattr(m, "surface_render_method"):
        m.surface_render_method = "DITHERED"
    return m


def make_materials(tex_dir):
    hull_png, beam_png, sail_png, decal_png = make_textures(tex_dir)
    return {
        "livery": _img_mat("Mat_Hull_Livery", hull_png, metallic=0.10, roughness=0.24),
        "deck": _mat_pbr("Mat_Deck_White", (0.92, 0.94, 0.96, 1.0), metallic=0.02, roughness=0.42),
        "beams": _img_mat("Mat_Beam_White", beam_png, metallic=0.05, roughness=0.30),
        "accent": _mat_pbr("Mat_Accent_Yellow", (0.96, 0.77, 0.0, 1.0), metallic=0.05, roughness=0.32),
        "glass": _mat_pbr("Mat_Cuddy_Glass", (0.03, 0.05, 0.09, 1.0), metallic=0.25, roughness=0.08),
        "tramp": _mat_pbr("Mat_Net_Charcoal", (0.05, 0.055, 0.065, 1.0), metallic=0.0, roughness=0.9),
        "foil": _mat_pbr("Mat_Foil_Carbon", (0.05, 0.055, 0.07, 1.0), metallic=0.15, roughness=0.22),
        "hardware": _mat_pbr("Mat_Hardware_Carbon", (0.07, 0.075, 0.09, 1.0), metallic=0.2, roughness=0.3),
        "rig_wire": _mat_pbr("Mat_Rig_Wire", (0.12, 0.13, 0.15, 1.0), metallic=0.35, roughness=0.4),
        "sail": _img_mat("Mat_Sail_Main", sail_png, metallic=0.0, roughness=0.65),
        "decal": _decal_mat("Mat_Beam_Decal", decal_png),
    }

# ---------------------------------------------------------------------------
# 1. Pure Main Hull & Pure Outer Amas (Floats) -> hullDepth = 3.20 m exact!
# ---------------------------------------------------------------------------

def _hull_ring(table, yc, x):
    wd = max(0.012, _interp_table(table, 1, x))
    sheer = _interp_table(table, 2, x)
    crown = _interp_table(table, 3, x)
    keel = _interp_table(table, 4, x)
    wb = min(wd * 0.92, max(0.008, _interp_table(table, 5, x)))
    x1 = table[-1][0]
    # Inverted/wave-piercing bow: deck set well aft of forefoot over last 3.2 m
    bow_t = max(0.0, (x - (x1 - 3.2)) / 3.2)
    rake_dx = 1.05 * (bow_t ** 1.5)
    chine_z = keel + 0.30 * (sheer - keel)
    # Half section: flat floor -> hard chine -> near-vertical topside -> flat deck
    half = [
        (0.0, keel, "livery", 0.0),
        (wb * 0.80, keel + 0.015, "livery", 0.04),
        (wb, chine_z, "livery", 0.30),
        (wd * 0.99, sheer - 0.42 * (sheer - keel), "livery", 0.62),
        (wd, sheer - 0.04, "livery", 0.92),
        (wd * 0.94, sheer + 0.25 * (crown - sheer), "deck", 0.97),
        (wd * 0.55, crown - 0.02, "deck", 1.0),
        (0.0, crown, "deck", 1.0),
    ]
    full = [(x - rake_dx * zf, yc + dy, zz, tg) for dy, zz, tg, zf in half]
    full += [(x - rake_dx * zf, yc - dy, zz, tg) for dy, zz, tg, zf in reversed(half[1:-1])]
    return full

def _loft_hull_table(bm, table, yc, n_stations=64, x_range=None):
    x0 = table[0][0] if x_range is None else x_range[0]
    x1 = table[-1][0] if x_range is None else x_range[1]
    xs = [x0 + (x1 - x0) * i / (n_stations - 1) for i in range(n_stations)]

    bm_rings, ring_tags = [], []
    for x in xs:
        ring = _hull_ring(table, yc, x)
        bm_rings.append([bm.verts.new(Vector((px, py, pz))) for (px, py, pz, _) in ring])
        ring_tags.append([tg for (_, _, _, tg) in ring])

    nv = len(bm_rings[0])
    for i in range(len(bm_rings) - 1):
        r0, r1 = bm_rings[i], bm_rings[i + 1]
        tags = ring_tags[i]
        for j in range(nv):
            jn = (j + 1) % nv
            f = bm.faces.new([r0[j], r0[jn], r1[jn], r1[j]])
            f.material_index = 1 if ("deck" in (tags[j], tags[jn])) else 0

    _cap_ring_strips(bm, bm_rings[0], flip=True, mat_idx=0)
    _cap_ring_strips(bm, bm_rings[-1], flip=False, mat_idx=0)


def _apply_dual_hull_uvs(bm, x_min, x_max, z_min, z_max):
    uvl = bm.loops.layers.uv.new("UVMap")
    span_x = max(x_max - x_min, 0.1)
    span_z = max(z_max - z_min, 0.1)
    bm.normal_update()
    for f in bm.faces:
        is_port = f.normal.y >= 0.0
        for lp in f.loops:
            co = lp.vert.co
            u = _clamp01(((x_max - co.x) if is_port else (co.x - x_min)) / span_x)
            vz = _clamp01((co.z - z_min) / span_z)
            v = (0.01 + 0.48 * vz) if is_port else (0.51 + 0.48 * vz)
            lp[uvl].uv = (u, v)


def build_hull_and_floats(mats):
    bm_h = bmesh.new()
    _loft_hull_table(bm_h, _MAIN_STATIONS, 0.0, n_stations=72)
    _apply_dual_hull_uvs(bm_h, -16.00, 16.00, Z_KEEL_MIN, Z_DECK_MAX)
    me_h = bpy.data.meshes.new("Hull_Mesh"); bm_h.to_mesh(me_h); bm_h.free()
    ob_h = bpy.data.objects.new("Hull", me_h); bpy.context.collection.objects.link(ob_h)
    ob_h.data.materials.append(mats["livery"]); ob_h.data.materials.append(mats["deck"])
    _ensure_outward_normals(ob_h); _smooth(ob_h, 28.0)
    amas=[]
    for side_name, side in (("Port",+1.0),("Stbd",-1.0)):
        bm_f = bmesh.new()
        _loft_hull_table(bm_f, _FLOAT_STATIONS, side * FLOAT_Y, n_stations=64)
        _apply_dual_hull_uvs(bm_f, -15.55, 15.35, -0.45, 2.42)
        me_f = bpy.data.meshes.new(f"Ama_{side_name}_Mesh"); bm_f.to_mesh(me_f); bm_f.free()
        ob_f = bpy.data.objects.new(f"Ama_{side_name}", me_f); bpy.context.collection.objects.link(ob_f)
        ob_f.data.materials.append(mats["livery"]); ob_f.data.materials.append(mats["deck"])
        _ensure_outward_normals(ob_f); _smooth(ob_f, 28.0); amas.append(ob_f)
    return ob_h, amas

# ---------------------------------------------------------------------------
# 2. Separated Deck Structures: Deck_Cuddy, Deck_FloatCases, Beams, Trampoline
# ---------------------------------------------------------------------------

def _box_loft(bm, cx, cy, cz, dx, dy, dz, mat_idx=0, taper=1.0):
    # rectangular prism with optional top taper, centred cx,cy, base cz
    rings=[]
    for zz, sc in ((cz,1.0),(cz+dz,taper)):
        hx,hy=dx/2*sc,dy/2*sc
        rings.append([Vector((cx-hx,cy-hy,zz)),Vector((cx+hx,cy-hy,zz)),Vector((cx+hx,cy+hy,zz)),Vector((cx-hx,cy+hy,zz))])
    _append_loft(bm,rings,mat_idx=mat_idx,cap_start=True,cap_end=True)

def build_deck_structures(mats):
    objs=[]
    # A) Low angular white cuddy, embedded in deck (no detached gap), window band, yellow roof rim only
    bm_c=bmesh.new(); rings=[]; x0,x1=-6.40,2.70
    for i in range(25):
        t=i/24.0; xx=x0+(x1-x0)*t
        hw=1.02*min(1.0,0.25+1.6*t)*min(1.0,0.30+1.9*(1-t))+0.05
        hw=min(hw,1.05)
        hgt=1.12*min(1.0,0.35+1.5*t)*min(1.0,0.45+1.6*(1-t))
        zb=_interp_table(_MAIN_STATIONS,3,xx)-0.38
        sec=_superellipse(hw,hgt,exp=0.30,n=24)  # squarer than before
        rings.append([Vector((xx,sy,zb+(sz if sz>=0 else sz*0.05))) for sy,sz in sec])
    _append_loft(bm_c,rings,mat_idx=0,cap_start=True,cap_end=True)
    for f in bm_c.faces:
        cx=sum(v.co.x for v in f.verts)/len(f.verts); cz=sum(v.co.z for v in f.verts)/len(f.verts)
        zb=_interp_table(_MAIN_STATIONS,3,cx)-0.38; rel=(cz-zb)/1.12
        if rel>0.985: f.material_index=2      # thin yellow roof rim only
        elif 0.52<rel<0.86 and -4.6<cx<2.2: f.material_index=1  # window band
        else: f.material_index=0
    me_c=bpy.data.meshes.new("Cuddy_Mesh"); bm_c.to_mesh(me_c); bm_c.free()
    ob_c=bpy.data.objects.new("Cuddy",me_c); bpy.context.collection.objects.link(ob_c)
    for k in ("deck","glass","accent"): ob_c.data.materials.append(mats[k])
    _ensure_outward_normals(ob_c); _smooth(ob_c,30.0); objs.append(ob_c)

    # B) Low ama rudder housings + foil case fairings through amas
    for side_name,side in (("Port",+1.0),("Stbd",-1.0)):
        yc=side*FLOAT_Y
        bm=bmesh.new(); zd=_interp_table(_FLOAT_STATIONS,3,RUDDER_FLOAT_X); rings=[]
        for k in range(17):
            q=k/16.0; zz=(zd-0.85)+q*1.20  # +0.35 above deck max
            rings.append([Vector((RUDDER_FLOAT_X+px,yc+py,zz)) for px,py in _superellipse(0.85-0.25*q,0.30-0.08*q,exp=0.38,n=20)])
        _append_loft(bm,rings,mat_idx=0,cap_start=True,cap_end=True)
        me=bpy.data.meshes.new(f"RudderHousing_{side_name}_Mesh"); bm.to_mesh(me); bm.free()
        ob=bpy.data.objects.new(f"RudderHousing_{side_name}",me); bpy.context.collection.objects.link(ob)
        ob.data.materials.append(mats["deck"]); _ensure_outward_normals(ob); _smooth(ob,30.0); objs.append(ob)
        # Foil case: elongated fairing on inboard ama side + deck slot, intersecting ama
        bm=bmesh.new(); yf=side*(FLOAT_Y-0.72)
        _new_tube(bm,[(FOIL_X,yf,-0.75),(FOIL_X,yf,0.2),(FOIL_X,yf,1.15),(FOIL_X,side*(FLOAT_Y-0.36),1.85),(FOIL_X,side*FOIL_Y_ABS,2.55)],lambda k,n:(0.78,0.42),n_circ=20,mat_idx=0)
        me=bpy.data.meshes.new(f"FoilCase_{side_name}_Mesh"); bm.to_mesh(me); bm.free()
        ob=bpy.data.objects.new(f"FoilCase_{side_name}",me); bpy.context.collection.objects.link(ob)
        ob.data.materials.append(mats["deck"]); _ensure_outward_normals(ob); _smooth(ob,30.0); objs.append(ob)

    # C) Straight rectangular beams, white, GITANA 17 on top (planar UV y->u, x->v)
    for bname,bx,chord,depth in (("FrontBeam",2.45,1.85,0.62),("AftBeam",-12.75,1.70,0.58)):
        bm=bmesh.new(); rings=[]
        for k in range(57):
            t=k/56.0; by=-11.30+22.60*t
            bz=2.00+0.32*(1-(2*t-1)**2)  # slight arch/dihedral, straight in plan
            # rectangular aero section: rounded rect in x-z
            sec=_superellipse(chord/2,depth/2,exp=0.34,n=24)
            rings.append([Vector((bx+px,by,bz+pz)) for px,pz in sec])
        _append_loft(bm,rings,mat_idx=0,cap_start=True,cap_end=True)
        uvl=bm.loops.layers.uv.new("UVMap")
        for f in bm.faces:
            for lp in f.loops:
                lp[uvl].uv=(_clamp01((lp.vert.co.y+11.30)/22.60), _clamp01(1-(lp.vert.co.x-(bx-chord/2))/chord))
        me=bpy.data.meshes.new(f"{bname}_Mesh"); bm.to_mesh(me); bm.free()
        ob=bpy.data.objects.new(bname,me); bpy.context.collection.objects.link(ob)
        ob.data.materials.append(mats["beams"]); _ensure_outward_normals(ob); _smooth(ob,32.0); objs.append(ob)
        # Top decal ribbons following the beam arch, one per half. Port half
        # UV u runs +Y, stbd half u runs -Y (180 deg in-plane rotation) so
        # GITANA 17 reads correctly viewed from either side, never mirrored.
        for half,side in (("Port",1.0),("Stbd",-1.0)):
            bm=bmesh.new(); rows=[]
            for k in range(25):
                t=k/24.0; by=side*(1.55+7.55*t)
                tt=(by+11.30)/22.60; bz=2.00+0.32*(1-(2*tt-1)**2)+depth/2+0.012
                rows.append([Vector((bx-chord*0.34,by,bz)),Vector((bx+chord*0.34,by,bz))])
            vr=[[bm.verts.new(v) for v in row] for row in rows]
            for i in range(len(vr)-1):
                # winding chosen so face normal is +Z (up) for both halves
                quad=[vr[i][0],vr[i][1],vr[i+1][1],vr[i+1][0]] if side>0 else [vr[i][0],vr[i+1][0],vr[i+1][1],vr[i][1]]
                bm.faces.new(quad)
            uvl=bm.loops.layers.uv.new("UVMap")
            for f in bm.faces:
                for lp in f.loops:
                    # u runs outward (+Y port / -Y stbd); v chosen so
                    # u_vec x v_vec = +Z on both halves (not mirrored).
                    uu=(abs(lp.vert.co.y)-1.55)/7.55
                    vv=(1.0 if lp.vert.co.x<bx else 0.0) if side>0 else (1.0 if lp.vert.co.x>bx else 0.0)
                    lp[uvl].uv=(_clamp01(uu),vv)
            me=bpy.data.meshes.new(f"{bname}Decal_{half}_Mesh"); bm.to_mesh(me); bm.free()
            dob=bpy.data.objects.new(f"{bname}Decal_{half}",me); bpy.context.collection.objects.link(dob)
            dob.data.materials.append(mats["decal"]); objs.append(dob)

    # D) Open lattice nets between beams, hull and amas (real gaps)
    for side_name,side in (("Port",+1.0),("Stbd",-1.0)):
        bm=bmesh.new()
        xa,xf=-11.85,1.50; ya,yb=1.05,9.85; zz=2.02
        # longitudinal strips
        y=ya
        while y<=yb+0.01:
            _box_loft(bm,(xa+xf)/2,side*y,zz-0.02,xf-xa,0.055,0.035)
            y+=0.55
        x=xa
        while x<=xf+0.01:
            _box_loft(bm,x,side*(ya+yb)/2,zz-0.015,0.055,yb-ya,0.035)
            x+=0.55
        # border cords thicker, overlapping beams/hull/ama
        _box_loft(bm,(xa+xf)/2,side*ya,zz-0.03,xf-xa+0.4,0.10,0.05)
        _box_loft(bm,(xa+xf)/2,side*yb,zz-0.03,xf-xa+0.4,0.10,0.05)
        me=bpy.data.meshes.new(f"Net_{side_name}_Mesh"); bm.to_mesh(me); bm.free()
        ob=bpy.data.objects.new(f"Net_{side_name}",me); bpy.context.collection.objects.link(ob)
        ob.data.materials.append(mats["tramp"]); _ensure_outward_normals(ob); objs.append(ob)
    return objs

# ---------------------------------------------------------------------------
# 3. Appendages: L-Foils, Centerboard T-Foil, Triple T-Rudders
# ---------------------------------------------------------------------------

def build_appendages(pivots, mats):
    # A) Float L-Foils (Port & Stbd) through Deck_FloatCases at (FOIL_X=2.90, +-10.10, 2.743)
    for side_name, side_sign in (("Port", +1.0), ("Stbd", -1.0)):
        piv = pivots[f"Pivot_Foil_{side_name}"]
        bm = bmesh.new()
        yc = side_sign * FOIL_Y_ABS
        z_top = 2.743
        z_elbow = -2.45
        r_b = 0.55

        path_chords = []
        for k in range(10):
            t = k / 9.0
            zz = z_top + t * (z_elbow + r_b - z_top)
            path_chords.append((FOIL_X, yc, zz, 0.90, Vector((0.0, -side_sign, 0.0))))
        for k in range(1, 9):
            a = 0.5 * math.pi * k / 8.0
            yy = yc - side_sign * r_b * (1.0 - math.cos(a))
            zz = z_elbow + r_b - r_b * math.sin(a)
            nd = Vector((0.0, -side_sign * math.cos(a), math.sin(a))).normalized()
            path_chords.append((FOIL_X, yy, zz, 0.90 - 0.05 * k / 8.0, nd))
        span = 2.55
        dihedral = math.radians(4.5)
        for k in range(1, 12):
            t = k / 11.0
            yy = yc - side_sign * (r_b + span * t)
            zz = z_elbow + span * t * math.sin(dihedral)
            ch = 0.85 - 0.34 * (t ** 1.3)
            nd = Vector((0.0, -0.05 * t, 1.0)).normalized()
            path_chords.append((FOIL_X - 0.14 * (t ** 1.4), yy, zz, ch, nd))

        rings = []
        for (px, py, pz, ch, nd) in path_chords:
            prof = _naca_section(chord=ch, t_ratio=0.12, n_pts=28)
            rings.append([Vector((px + 0.35 * ch - cx, py, pz)) + nd * cz for (cx, cz) in prof])
        _append_loft(bm, rings, mat_idx=0, cap_start=True, cap_end=True)

        me = bpy.data.meshes.new(f"Foil_{side_name}_Mesh")
        bm.to_mesh(me)
        bm.free()
        ob = bpy.data.objects.new(f"Foil_{side_name}", me)
        bpy.context.collection.objects.link(ob)
        ob.data.materials.append(mats["foil"])
        _ensure_outward_normals(ob)
        _smooth(ob, 30.0)
        _parent_to_pivot(ob, piv)

    # B) Central daggerboard, plain tapered tip Z=-4.65 (draft estimate, no invented wing)
    bm_d = bmesh.new()
    s_rings = []
    for k in range(14):
        t = k / 13.0
        zz = 2.533 + t * (-4.65 - 2.533)
        ch = 1.02 - 0.18 * t
        prof = _naca_section(chord=ch, t_ratio=0.12, n_pts=28)
        s_rings.append([Vector((BOARD_X + 0.35 * ch - cx, cz, zz)) for (cx, cz) in prof])
    _append_loft(bm_d, s_rings, mat_idx=0, cap_start=True, cap_end=True)

    # No skate wing: not evidenced in refs (audit P1-10); board tip sets draft estimate.

    me_d = bpy.data.meshes.new("Daggerboard_Mesh")
    bm_d.to_mesh(me_d)
    bm_d.free()
    ob_d = bpy.data.objects.new("Daggerboard", me_d)
    bpy.context.collection.objects.link(ob_d)
    ob_d.data.materials.append(mats["foil"])
    _ensure_outward_normals(ob_d)
    _smooth(ob_d, 30.0)
    _parent_to_pivot(ob_d, pivots["Pivot_Centerboard"])

    # C) Triple Transom T-Rudders (Main CL + Port/Stbd Ama)
    rudder_defs = [
        ("Rudder", pivots["Pivot_Rudder"], RUDDER_MAIN_X, 0.0, 2.05, -2.95, 1.75),
        ("Rudder_Port", pivots["Pivot_Rudder_Port"], RUDDER_FLOAT_X, +FLOAT_Y, 2.25, -2.45, 1.45),
        ("Rudder_Stbd", pivots["Pivot_Rudder_Stbd"], RUDDER_FLOAT_X, -FLOAT_Y, 2.25, -2.45, 1.45),
    ]
    for rname, piv, rx, ry, z_top, z_bot, elev_span in rudder_defs:
        bm_r = bmesh.new()
        r_rings = []
        for k in range(12):
            t = k / 11.0
            zz = z_top + t * (z_bot - z_top)
            ch = 0.80 - 0.18 * t
            prof = _naca_section(chord=ch, t_ratio=0.12, n_pts=28)
            r_rings.append([Vector((rx + 0.30 * ch - cx, ry + cz, zz)) for (cx, cz) in prof])
        _append_loft(bm_r, r_rings, mat_idx=0, cap_start=True, cap_end=True)

        e_rings = []
        for k in range(15):
            s = 2.0 * k / 14.0 - 1.0
            ch = 0.54 - 0.22 * (abs(s) ** 1.5)
            prof = _naca_section(chord=ch, t_ratio=0.11, n_pts=24)
            e_rings.append([Vector((rx + 0.15 * ch - cx, ry + 0.5 * elev_span * s, z_bot + cz)) for (cx, cz) in prof])
        _append_loft(bm_r, e_rings, mat_idx=0, cap_start=True, cap_end=True)

        me_r = bpy.data.meshes.new(f"{rname}_Mesh")
        bm_r.to_mesh(me_r)
        bm_r.free()
        ob_r = bpy.data.objects.new(rname, me_r)
        bpy.context.collection.objects.link(ob_r)
        ob_r.data.materials.append(mats["foil"])
        _ensure_outward_normals(ob_r)
        _smooth(ob_r, 30.0)
        _parent_to_pivot(ob_r, piv)


# ---------------------------------------------------------------------------
# 4. 35m Rotating Carbon Wing Mast, Spreaders, Boom & Standing Rigging
# ---------------------------------------------------------------------------

def build_rig(pivots, mats):
    piv_mast = pivots["Pivot_Mast"]
    piv_mast.rotation_euler = (0.0, -MAST_RAKE, 0.0)
    bpy.context.view_layer.update()

    # Align Pivot_Boom neatly at local (0, 0, 2.0) on tilted Pivot_Mast
    piv_boom = pivots["Pivot_Boom"]
    piv_boom.parent = piv_mast
    piv_boom.matrix_parent_inverse = Matrix.Identity(4)
    piv_boom.location = (0.0, 0.0, 1.363)  # world z ~4.10
    piv_boom.rotation_euler = (0.0, MAST_RAKE, 0.0)
    bpy.context.view_layer.update()

    # 1) Mast + Spreaders in Pivot_Mast local space (sunk 25cm down into beam step -> 0 detachment)
    bm_m = bmesh.new()
    m_rings = []
    for k in range(40):
        t = k / 39.0
        zz = -0.25 + (MAST_LEN + 0.25) * t
        taper = 1.0 if t < 0.72 else 1.0 - 0.52 * ((t - 0.72) / 0.28) ** 1.4
        ch = 1.08 * taper
        tr = 0.38 if t < 0.72 else 0.34
        prof = _naca_section(chord=ch, t_ratio=tr, n_pts=28)
        m_rings.append([Vector((0.32 * ch - cx, cz, zz)) for (cx, cz) in prof])
    _append_loft(bm_m, m_rings, mat_idx=0, cap_start=True, cap_end=True)

    me_m = bpy.data.meshes.new("Mast_Mesh")
    bm_m.to_mesh(me_m)
    bm_m.free()
    ob_m = bpy.data.objects.new("Mast", me_m)
    bpy.context.collection.objects.link(ob_m)
    ob_m.data.materials.append(mats["hardware"])
    _ensure_outward_normals(ob_m)
    _smooth(ob_m, 30.0)
    ob_m.parent = piv_mast
    ob_m.matrix_parent_inverse = Matrix.Identity(4)

    bm_sp = bmesh.new()
    for zf, span in ((0.42, 2.65), (0.68, 1.95)):
        zz = MAST_LEN * zf
        for side in (+1.0, -1.0):
            s_pts = [(-0.08 - 0.36 * span * (k / 5.0), side * (0.15 + span * (k / 5.0)), zz) for k in range(6)]
            _new_tube(bm_sp, s_pts, lambda k, n: (0.11 - 0.04 * (k / (n - 1)), 0.035), n_circ=12, mat_idx=0)
    me_sp = bpy.data.meshes.new("Mast_Spreaders_Mesh")
    bm_sp.to_mesh(me_sp)
    bm_sp.free()
    ob_sp = bpy.data.objects.new("Mast_Spreaders", me_sp)
    bpy.context.collection.objects.link(ob_sp)
    ob_sp.data.materials.append(mats["hardware"])
    _ensure_outward_normals(ob_sp)
    _smooth(ob_sp, 30.0)
    ob_sp.parent = piv_mast
    ob_sp.matrix_parent_inverse = Matrix.Identity(4)

    # 2) Boom in Pivot_Boom local space
    bm_bm = bmesh.new()
    b_rings = []
    for k in range(24):
        t = k / 23.0
        sc = 1.0 - 0.35 * (t ** 2)
        sec = _superellipse(0.17 * sc, 0.31 * sc, exp=0.50, n=20)
        b_rings.append([Vector((-0.25 - 13.4 * t, sy, sz)) for (sy, sz) in sec])
    _append_loft(bm_bm, b_rings, mat_idx=0, cap_start=True, cap_end=True)
    me_bm = bpy.data.meshes.new("Boom_Mesh")
    bm_bm.to_mesh(me_bm)
    bm_bm.free()
    ob_bm = bpy.data.objects.new("Boom", me_bm)
    bpy.context.collection.objects.link(ob_bm)
    ob_bm.data.materials.append(mats["hardware"])
    _ensure_outward_normals(ob_bm)
    _smooth(ob_bm, 30.0)
    ob_bm.parent = piv_boom
    ob_bm.matrix_parent_inverse = Matrix.Identity(4)

    # 3) Standing Rigging Wires (forestay embedded into stem deck + float shrouds on upper spreader tips)
    bm_r = bmesh.new()
    hound_pt = piv_mast.matrix_world @ Vector((0.0, 0.0, MAST_LEN * 0.88))
    top_pt = piv_mast.matrix_world @ Vector((0.0, 0.0, MAST_LEN * 0.99))
    _new_tube(bm_r, [(18.05, 0.0, 2.28), top_pt], lambda k, n: (0.025, 0.025), n_circ=8, mat_idx=0)
    _new_tube(bm_r, [(18.05, 0.0, 2.28), (15.55, 0.0, 0.55)], lambda k, n: (0.020, 0.020), n_circ=8, mat_idx=0)  # bobstay
    for side in (+1.0, -1.0):  # runners to ama sterns
        _new_tube(bm_r, [(-14.9, side * FLOAT_Y, 2.30), hound_pt], lambda k, n: (0.018, 0.018), n_circ=8, mat_idx=0)
    for side in (+1.0, -1.0):
        chain_pt = (1.10, side * FLOAT_Y, 2.34)
        spr_tip = piv_mast.matrix_world @ Vector((-0.78, side * 2.10, MAST_LEN * 0.68))
        _new_tube(bm_r, [chain_pt, spr_tip, hound_pt], lambda k, n: (0.022, 0.022), n_circ=8, mat_idx=0)
    me_r = bpy.data.meshes.new("Rig_Wires_Mesh")
    bm_r.to_mesh(me_r)
    bm_r.free()
    ob_r = bpy.data.objects.new("Rig_Wires", me_r)
    bpy.context.collection.objects.link(ob_r)
    ob_r.data.materials.append(mats["rig_wire"])
    _ensure_outward_normals(ob_r)
    _smooth(ob_r, 35.0)


    # 4) Bowsprit (RIG_REFERENCE) projecting ahead of central bow
    bm_s=bmesh.new()
    _new_tube(bm_s,[(14.55,0.0,1.78),(16.60,0.0,2.08),(18.10,0.0,2.30)],lambda k,n:(0.16-0.05*k,0.16-0.05*k),n_circ=14,mat_idx=0)
    me_s=bpy.data.meshes.new("Bowsprit_Mesh"); bm_s.to_mesh(me_s); bm_s.free()
    ob_s=bpy.data.objects.new("Bowsprit",me_s); bpy.context.collection.objects.link(ob_s)
    ob_s.data.materials.append(mats["hardware"]); _ensure_outward_normals(ob_s); _smooth(ob_s,30.0)

    # 5) Sails (RIG_REFERENCE only): cambered main + jib, black/white art
    def _sail(name, tack, head, clew, camber):
        bm=bmesh.new(); nu,nv=14,16; grid=[]
        for i in range(nv+1):
            v=i/nv; row=[]
            luff=tack.lerp(head,v); leech=clew.lerp(head,v)
            for j in range(nu+1):
                u=j/nu; pt=luff.lerp(leech,u)
                pt.y += camber*math.sin(math.pi*u)*math.sin(math.pi*min(1.0,v*1.15))
                row.append(bm.verts.new(pt))
            grid.append(row)
        uvl=bm.loops.layers.uv.new("UVMap")
        for i in range(nv):
            for j in range(nu):
                f=bm.faces.new([grid[i][j],grid[i][j+1],grid[i+1][j+1],grid[i+1][j]])
                for lp,uv in zip(f.loops,[(1-j/nu,i/nv),(1-(j+1)/nu,i/nv),(1-(j+1)/nu,(i+1)/nv),(1-j/nu,(i+1)/nv)]):
                    lp[uvl].uv=uv
        me=bpy.data.meshes.new(f"{name}_Mesh"); bm.to_mesh(me); bm.free()
        ob=bpy.data.objects.new(name,me); bpy.context.collection.objects.link(ob)
        ob.data.materials.append(mats["sail"])
        bpy.context.view_layer.objects.active=ob; ob.select_set(True)
        mod=ob.modifiers.new("Solidify","SOLIDIFY"); mod.thickness=0.03; mod.offset=0.0
        bpy.ops.object.modifier_apply(modifier=mod.name); ob.select_set(False)
        return ob
    mast_top=piv_mast.matrix_world @ Vector((0.0,0.0,MAST_LEN*0.985))
    mast_base=piv_mast.matrix_world @ Vector((0.0,0.0,1.55))
    boom_end=piv_boom.matrix_world @ Vector((-13.55,0.0,0.0))
    _sail("MainSail", mast_base, mast_top, boom_end, 0.85)
    _sail("Jib", Vector((18.0,0.0,2.35)), piv_mast.matrix_world @ Vector((0.0,0.0,MAST_LEN*0.90)),
          Vector((1.2,0.0,4.35)), 0.65)


# ---------------------------------------------------------------------------
# Assembly & CLI
# ---------------------------------------------------------------------------

def _ensure_uv(ob):
    if ob.type!="MESH" or ob.data.uv_layers:
        return
    me=ob.data; bm=bmesh.new(); bm.from_mesh(me)
    uvl=bm.loops.layers.uv.new("UVMap")
    coords=[v.co for v in bm.verts]
    if coords:
        mn=[min(c[i] for c in coords) for i in range(3)]; mx=[max(c[i] for c in coords) for i in range(3)]
        spans=[max(mx[i]-mn[i],0.01) for i in range(3)]
        axes=sorted(range(3),key=lambda i:-spans[i])[:2]
        for f in bm.faces:
            for lp in f.loops:
                lp[uvl].uv=tuple(_clamp01((lp.vert.co[a]-mn[a])/spans[a]) for a in axes)
    bm.to_mesh(me); bm.free(); me.update()

def build_gitana_17(out_blend):
    _clear_scene()
    bpy.context.scene.unit_settings.system = "METRIC"
    tex_dir = os.path.join(os.path.dirname(out_blend), "textures")
    mats = make_materials(tex_dir)
    build_hull_and_floats(mats)
    build_deck_structures(mats)
    piv_list = cad.place_pivots(SPEC_PIVOTS_GLTF)
    bpy.context.view_layer.update()
    pivots = {o.name: o for o in piv_list}
    build_appendages(pivots, mats)
    build_rig(pivots, mats)
    # UV0 on every mesh (contract)
    for ob in list(bpy.data.objects):
        _ensure_uv(ob)
    # Collections per master contract
    cols={}
    for cname in ("EXPORT_HULL","RIG_REFERENCE","PIVOTS","REFS","SCRATCH"):
        col=bpy.data.collections.new(cname); bpy.context.scene.collection.children.link(col); cols[cname]=col
    rig_names={"Mast","Mast_Spreaders","Boom","Rig_Wires","Bowsprit","MainSail","Jib"}
    for ob in list(bpy.data.objects):
        for c in list(ob.users_collection):
            c.objects.unlink(ob)
        if ob.name.startswith("Pivot_"):
            cols["PIVOTS"].objects.link(ob)
        elif ob.name in rig_names:
            cols["RIG_REFERENCE"].objects.link(ob)
        else:
            cols["EXPORT_HULL"].objects.link(ob)
    # Exact five-collection contract: drop stray collections (e.g. the
    # "Pivots" collection cad.place_pivots creates) once objects are filed.
    for col in list(bpy.data.collections):
        if col.name not in cols:
            bpy.data.collections.remove(col)
    bpy.context.view_layer.update()
    os.makedirs(os.path.dirname(out_blend), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    print(f"Built Gitana 17 master saved to: {out_blend}")

def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not args:
        raise SystemExit("Usage: blender --background --python build_gitana-17.py -- <out_blend>")
    build_gitana_17(os.path.abspath(args[0]))


if __name__ == "__main__":
    main()
