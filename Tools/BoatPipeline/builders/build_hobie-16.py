"""
Procedural Hobie 16 beach catamaran blockout generator (FoilLabUnity conventions:
+X bow, +Y port, +Z up, Z=0 static waterline, 1 unit = 1 m).

Architecture (Grant, 2026-12-15): this builder is the blockout generator. The
hand-finished master lives at ArtSource/blend/hobie-16/H16_master.blend and the
shipped GLB is baked hull/platform/appendages only, because the Unity class
bake owns the animated mast/boom/sails. Collections follow the master
contract (ArtSource/blend/README.md): EXPORT_HULL ships, RIG_REFERENCE
(mast/boom/sails/rigging) is present for reference and overlay work and never
ships, PIVOTS holds pivot empties, REFS/SCRATCH stay empty in the seed.

Dimension set: class/US standard rig (IHCA/Hobie US), not the EU listing.
Hull 5.04 m, beam 2.41 m, mast spar 8.08 m (spec mastHeight = spar length,
mastHeightBasis="spar"), step 0.655 m above waterline, rake 4 deg.
Livery follows Grant's own boat: white hulls, blue/navy/magenta triple stripe
stepped at the bow, HOBIE 16 aft, black trampoline/frame/spars/rudder blades.
No towing straps, trailer, or storage gear.

CLI: blender --background --python build_hobie-16.py -- <out_blend>
"""

import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector

_HERE = os.path.dirname(os.path.abspath(__file__))
_PIPE_BLENDER = os.path.abspath(os.path.join(_HERE, "..", "blender"))
for _d in (_PIPE_BLENDER, _HERE):
    if _d not in sys.path:
        sys.path.insert(0, _d)

import boat_cad as cad


# ---------------------------------------------------------------------------
# Principal dimensions (specs/hobie-16.json; builder is the geometry truth,
# spec pivots are regenerated from these constants)
# ---------------------------------------------------------------------------

LOA = 5.04
X_STERN, X_BOW = -LOA / 2, LOA / 2
BEAM_OA = 2.41
HALF_W_OUT = 0.200
HULL_Y = BEAM_OA / 2 - HALF_W_OUT     # 1.005 -> max outer beam 2.410 m exact
N_STATIONS = 56
N_RING = 56

# Banana-rocker asymmetric hull. Keel min -0.245 (waterlineOffsetY 0.245,
# published rudder-up draft 0.25). Sheer raised/flattened per audit 03:
# local depth amidships ~0.56 at the sheer edge, ~0.58 at deck centre.
KEEL = [
    (-2.52, -0.055), (-2.15, -0.112), (-1.60, -0.180), (-0.90, -0.228), (-0.25, -0.245),
    (0.40, -0.235), (1.00, -0.210), (1.45, -0.165),
    (1.75, -0.112), (2.00, -0.018), (2.22, 0.088), (2.36, 0.182), (2.46, 0.268), (2.52, 0.338),
]
SHEER = [
    (-2.52, 0.360), (-2.00, 0.345), (-1.00, 0.328), (0.00, 0.322), (0.80, 0.326),
    (1.40, 0.340), (1.90, 0.362), (2.22, 0.378), (2.42, 0.386), (2.52, 0.388),
]
W_OUT = [
    (-2.52, 0.153), (-2.10, 0.172), (-1.30, 0.191), (-0.40, 0.200), (0.40, 0.197),
    (1.10, 0.183), (1.60, 0.160), (2.00, 0.120), (2.30, 0.070), (2.46, 0.042),
]
W_IN = [
    (-2.52, 0.144), (-2.10, 0.160), (-1.30, 0.177), (-0.40, 0.184), (0.40, 0.182),
    (1.10, 0.175), (1.60, 0.158), (2.00, 0.128), (2.30, 0.088), (2.46, 0.050),
]
NOSE_R = 0.06
CROWN = 0.015

FRONT_BEAM_X = 0.49
REAR_BEAM_X = -1.52
FRAME_Z = 0.455            # sidebar / rear-beam centreline (tramp edge ~0.465)
FRONT_ARCH = 0.075         # front crossbar centre rise above its ends
STEP_Z = 0.655             # mast step ball, above waterline (sim/spec datum)
MAST_LEN = 8.08            # spar length, class/US 26'6"
MAST_RAKE = math.radians(4.0)
GOOSENECK = 0.50           # above step, along mast
COMPTIP_JOINT = 5.65       # above step; fiberglass tip section above this
TANG_H = 5.35              # above step; shroud/forestay/trapeze attachment
PYLON_Y_FRONT = 0.997      # stock pylon centres 1.994 m c-c forward
PYLON_Y_REAR = 0.981       # 1.962 m c-c aft; sidebars converge aft
RUDDER_X = X_STERN - 0.07  # -2.59 stock axis
RUDDER_Z = 0.29            # stock pivot height above waterline
RUDDER_TIP_Z = -0.735      # rudder-tip depth (spec rudderTipDepth)
BRIDLE_TANG_X = 1.86
BRIDLE_APEX = (2.35, 0.0, 0.58)   # forestay adjuster / jib tack point


def interp(table, x):
    return cad.pchip_interp(table, float(x))


def mast_axis(h):
    """World point on the raked mast axis, h metres above the step."""
    return (FRONT_BEAM_X - math.sin(MAST_RAKE) * h, 0.0, STEP_Z + math.cos(MAST_RAKE) * h)


# ---------------------------------------------------------------------------
# Topology & material helpers
# ---------------------------------------------------------------------------

def _ensure_outward_normals(ob):
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    visited, islands = set(), []
    for f in bm.faces:
        if f.index in visited:
            continue
        stack, comp = [f], []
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


def new_obj(name, verts, faces, uvs=None, mats=None, mat_idx=None, smooth=True,
            parent=None, collection=None):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.validate()
    if uvs is not None:
        uvl = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li in poly.loop_indices:
                uvl.data[li].uv = uvs[me.loops[li].vertex_index]
    if mats:
        for m in mats:
            me.materials.append(m)
        if mat_idx is not None:
            for p, mi in zip(me.polygons, mat_idx):
                p.material_index = mi
    cad.set_auto_smooth(me, 36.0 if smooth else 1.0)
    ob = bpy.data.objects.new(name, me)
    (collection or bpy.context.scene.collection).objects.link(ob)
    _ensure_outward_normals(ob)
    if parent:
        ob.parent = parent
    return ob


def loft(rings, close_ring=True, cap_start=True, cap_end=True, u_vals=None):
    """Loft rings; returns verts, faces, uvs, seg_idx (around), ring_idx (along)."""
    nr, n = len(rings), len(rings[0])
    verts, uvs, faces, fv, fi = [], [], [], [], []
    for i, r in enumerate(rings):
        u = u_vals[i] if u_vals is not None else i / (nr - 1)
        for j, p in enumerate(r):
            verts.append(tuple(p))
            uvs.append((u, j / n))
    seg = n if close_ring else n - 1
    for i in range(nr - 1):
        for j in range(seg):
            a, b = i * n + j, i * n + (j + 1) % n
            faces.append((a, b, b + n, a + n))
            fv.append(j)
            fi.append(i)
    for cap, i, flip in ((cap_start, 0, True), (cap_end, nr - 1, False)):
        if cap:
            c = len(verts)
            ring = np.array(rings[i])
            verts.append(tuple(ring.mean(axis=0)))
            uvs.append((0.0 if i == 0 else 1.0, 0.5))
            for j in range(n):
                a, b = i * n + j, i * n + (j + 1) % n
                faces.append((c, b, a) if flip else (c, a, b))
                fv.append(-1)
                fi.append(i)
    return verts, faces, uvs, fv, fi


def merge_parts(parts):
    v, f, uv = [], [], []
    for pv, pf, puv, *_ in parts:
        off = len(v)
        v += pv
        uv += puv
        f += [tuple(i + off for i in face) for face in pf]
    return v, f, uv


def rounded_rect(w, h, n=24, exponent=6.0):
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        c, s = math.cos(a), math.sin(a)
        e = 2 / exponent
        pts.append((w / 2 * math.copysign(abs(c) ** e, c),
                    h / 2 * math.copysign(abs(s) ** e, s)))
    return pts


def circle(r, n=16):
    return [(r * math.cos(a), r * math.sin(a))
            for a in np.linspace(0, 2 * math.pi, n, endpoint=False)]


def beam_along(p0, p1, section, stations=4):
    p0, p1 = np.array(p0, float), np.array(p1, float)
    d = p1 - p0
    length = np.linalg.norm(d)
    d /= length
    up = np.array([0, 0, 1.0])
    if abs(np.dot(up, d)) > 0.9:
        up = np.array([1.0, 0, 0])
    side = np.cross(up, d)
    side /= np.linalg.norm(side)
    up = np.cross(d, side)
    rings = []
    for t in np.linspace(0, 1, stations):
        c = p0 + d * length * t
        rings.append([tuple(c + side * a + up * b) for a, b in section])
    return loft(rings)


def line(p0, p1, r=0.003):
    return beam_along(p0, p1, circle(r, 8), stations=2)


def ball(centre, r, n=14, n_ring=7):
    rings = []
    for k in range(n_ring):
        phi = -math.pi / 2 + math.pi * k / (n_ring - 1)
        rr = max(r * math.cos(phi), 0.001)
        rings.append([(centre[0] + rr * math.cos(a), centre[1] + rr * math.sin(a),
                       centre[2] + r * math.sin(phi))
                      for a in np.linspace(0, 2 * math.pi, n, endpoint=False)])
    return loft(rings)


def _pick_font(size):
    from PIL import ImageFont
    for path in ("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
                 "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf"):
        if os.path.exists(path):
            return ImageFont.truetype(path, size)
    return ImageFont.load_default()


def make_textures(tex_dir):
    """Grant's boat livery. UV: u = stern->bow, v sheer-relative (1 = sheer).
    Separate port/starboard textures so HOBIE 16 reads correctly both sides."""
    from PIL import Image, ImageDraw
    os.makedirs(tex_dir, exist_ok=True)
    w, h = 2048, 512
    # v bands (image y = (1-v)*h): bold triple stripe well below the sheer
    # flange, as on Grant's boat (photos 01/05). v is sheer-relative over
    # 0.42 m, so the stripe top sits ~65 mm below the sheer, ~59 mm tall.
    bands = [(0.800, 0.845, (14, 52, 124)),    # navy
             (0.745, 0.800, (24, 102, 188)),   # blue
             (0.705, 0.745, (190, 36, 114))]   # magenta
    paths = {}
    for side_name, flip in (("port", False), ("stbd", True)):
        img = Image.new("RGB", (w, h), (242, 243, 245))
        dr = ImageDraw.Draw(img)
        # Starboard UV u runs bow->stern, so its texture is the mirror layout:
        # bow step at u=0.20 and aft text at u=0.63, pre-flipped to read right.
        step_u = 0.22 if flip else 0.78
        for v0, v1, col in bands:
            y0, y1 = int((1 - v1) * h), int((1 - v0) * h)
            dy = int(0.090 * h)
            if flip:
                dr.rectangle([0, y0 + dy, int(step_u * w), y1 + dy], fill=col)
                dr.rectangle([int(step_u * w), y0, w, y1], fill=col)
                dr.rectangle([int(step_u * w) - 42, y0, int(step_u * w), y1 + dy], fill=col)
            else:
                dr.rectangle([0, y0, int(step_u * w), y1], fill=col)
                dr.rectangle([int(step_u * w), y0 + dy, w, y1 + dy], fill=col)
                dr.rectangle([int(step_u * w), y0, int(step_u * w) + 42, y1 + dy], fill=col)
        font = _pick_font(96)
        tx, ty = int((0.60 if flip else 0.08) * w), int((1 - 0.68) * h)
        if flip:
            tmp = Image.new("RGBA", (760, 130), (0, 0, 0, 0))
            ImageDraw.Draw(tmp).text((0, 0), "HOBIE 16", fill=(16, 64, 140, 255), font=font)
            img.paste(tmp.transpose(Image.FLIP_LEFT_RIGHT), (tx, ty), tmp.transpose(Image.FLIP_LEFT_RIGHT))
        else:
            dr.text((tx, ty), "HOBIE 16", fill=(16, 64, 140), font=font)
        p = os.path.join(tex_dir, f"tex_hobie-16_hull_{side_name}_basecolor.png")
        img.save(p)
        paths[side_name] = p

    # Coarse trampoline mesh: dark holes, readable strands at render distance.
    net = Image.new("RGB", (256, 256), (8, 9, 11))
    ndr = ImageDraw.Draw(net)
    for yy in range(0, 256, 32):
        for xx in range(0, 256, 32):
            ndr.rectangle([xx + 3, yy + 3, xx + 29, yy + 29], fill=(52, 56, 62))
            ndr.rectangle([xx + 9, yy + 9, xx + 23, yy + 23], fill=(10, 11, 13))
    net_png = os.path.join(tex_dir, "tex_hobie-16_trampoline_basecolor.png")
    net.save(net_png)

    # Reference sails: white cloth, horizontal seams, Hobie-style insignia
    # block. RIG_REFERENCE only; never ships in the hull-only GLB.
    sail_paths = {}
    for sail_name, label in (("main", "16"), ("jib", "")):
        img = Image.new("RGB", (1024, 1024), (238, 240, 242))
        dr = ImageDraw.Draw(img)
        for k in range(1, 8):
            y = int(1024 * k / 8)
            dr.line([(0, y), (1024, y)], fill=(196, 200, 204), width=5)
        if label:
            dr.text((560, 300), label, fill=(24, 28, 34), font=_pick_font(150))
        p = os.path.join(tex_dir, f"tex_hobie-16_sail_{sail_name}_basecolor.png")
        img.save(p)
        sail_paths[sail_name] = p
    return paths, net_png, sail_paths


def material(name, rgb, rough=0.45, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*rgb, 1.0)
    return m


def image_material(name, path, rough=0.25, metal=0.0, scale=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    tex = nt.nodes.new("ShaderNodeTexImage")
    im = bpy.data.images.load(path, check_existing=True)
    # Source textures live in ArtSource/blend/hobie-16/textures/ and are
    # referenced by relative path (master contract); do not pack.
    tex.image = im
    uvn = nt.nodes.new("ShaderNodeUVMap")
    uvn.uv_map = "UVMap"
    if scale:
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (scale[0], scale[1], 1.0)
        nt.links.new(uvn.outputs["UV"], mp.inputs["Vector"])
        nt.links.new(mp.outputs["Vector"], tex.inputs["Vector"])
    else:
        nt.links.new(uvn.outputs["UV"], tex.inputs["Vector"])
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    return m


# ---------------------------------------------------------------------------
# Twin banana-rocker asymmetric hulls (no daggerboards, ever)
# ---------------------------------------------------------------------------

def hull_section(x, side):
    zk, zs = interp(KEEL, x), interp(SHEER, x)
    wo, wi = interp(W_OUT, x), interp(W_IN, x)
    depth = max(zs - zk, 0.004)
    crown = CROWN * min(1.0, (wo + wi) / 0.30)
    yc = HULL_Y * side
    pts, deck = [], []
    n_side, n_fil = 17, 4
    r = min(0.024, depth * 0.25, min(wo, wi) * 0.4)  # visible flange edge band

    def half(u, w, a, flare):
        # u: 0 at sheer -> 1 at keel. Explicit deck-flange shelf: full width
        # at the lip, a step inboard under it (shadow line in Grant photo
        # 05), then the hull side, soft chine at u~0.72, keel apex.
        f = 0.995 * (1.0 - u ** a) ** 0.55
        shelf = 1.0 - 0.085 * math.exp(-(((u - 0.13) / 0.075) ** 2))
        chine = 1.0 - 0.16 * max(0.0, (u - 0.72) / 0.28) ** 1.5
        return w * f * (1.0 - flare * u) * shelf * chine

    tf = (x - X_STERN) / LOA
    a_out = 7.0 + (4.0 - 7.0) * tf ** 1.3   # outboard: flat/vertical
    a_in = 1.8 + (1.15 - 1.8) * tf ** 1.3   # inboard: strongly curved
    zt = zs - r
    hd = max(zt - zk, 0.002)

    for k in range(n_side):
        u = 0.5 - 0.5 * math.cos(math.pi * k / n_side)
        pts.append((x, yc + side * half(u, wo, a_out, 0.02), zt - hd * u))
        deck.append(False)
    # Keel apex offset outboard (asymmetric V), tapering at the ends
    apex = side * 0.042 * min(1.0, (wo + wi) / 0.36)
    pts.append((x, yc + apex, zk))
    deck.append(False)
    for k in range(n_side - 1, -1, -1):
        u = 0.5 - 0.5 * math.cos(math.pi * k / n_side)
        pts.append((x, yc - side * half(u, wi, a_in, 0.12), zt - hd * u))
        deck.append(False)
    for k in range(1, n_fil + 1):
        th = 0.5 * math.pi * k / n_fil
        pts.append((x, yc - side * (wi - r + r * math.cos(th)), zt + r * math.sin(th)))
        deck.append(k == n_fil)
    nd = N_RING - len(pts) - n_fil
    for k in range(1, nd + 1):
        t = k / (nd + 1)
        y = -(wi - r) + (wi + wo - 2 * r) * t
        tt = 2 * t - 1
        # Crown peaks slightly inboard; outboard strip stays flat for nonskid
        pts.append((x, yc + side * y, zs + crown * (1 - (tt + 0.18) ** 2) ** 0.8
                    if abs(tt + 0.18) < 1 else zs))
        deck.append(True)
    for k in range(n_fil, 0, -1):
        th = 0.5 * math.pi * k / n_fil
        pts.append((x, yc + side * (wo - r + r * math.cos(th)), zt + r * math.sin(th)))
        deck.append(k == n_fil)
    if side < 0:
        pts, deck = pts[::-1], deck[::-1]
    return pts, deck


def station_xs():
    t = np.linspace(0, 1, N_STATIONS)
    s = 1 - (1 - t) ** 1.35
    return X_STERN + (LOA - NOSE_R) * s


def build_hull(mats, parent, collection):
    all_v, all_f, all_uv, all_mi = [], [], [], []
    for side in (1, -1):
        rings, deckflags = [], None
        xs = station_xs()
        for x in xs:
            p, d = hull_section(float(x), side)
            rings.append(p)
            deckflags = d
        # Stem termination: narrow the section and lift the forefoot into a
        # near-vertical stem edge instead of a torpedo point cap.
        last = np.array(rings[-1])
        c = last.mean(axis=0)
        z_top = float(last[:, 2].max())
        for th in np.linspace(0.35, 1.5, 5):
            dx = NOSE_R * math.sin(th)
            shrink = math.cos(th)
            rings.append([
                (c[0] + dx,
                 c[1] + (q[1] - c[1]) * max(shrink, 0.16),
                 q[2] + (1 - shrink) * max(0.0, z_top - q[2]) * 0.62)
                for q in last
            ])
        v, f, _uv, fv, _fi = loft(rings, cap_start=True, cap_end=True)
        off = len(all_v)
        all_v += v
        for vx, vy, vz in v:
            uu = max(0.0, min(1.0, (vx - X_STERN) / LOA))
            if side < 0:
                uu = 1.0 - uu  # starboard texture is pre-flipped to match
            # Sheer-relative v: stripe follows the sheer instead of diving
            vv = max(0.0, min(1.0, (vz - (interp(SHEER, min(vx, X_BOW)) - 0.42)) / 0.42))
            all_uv.append((uu, vv))
        all_f += [tuple(i + off for i in face) for face in f]
        livery_idx = 0 if side > 0 else 1
        for j in fv:
            is_deck = j >= 0 and (deckflags[j] or deckflags[(j + 1) % N_RING])
            all_mi.append(2 if is_deck else livery_idx)
    return new_obj("Hull", all_v, all_f, all_uv,
                   [mats["livery_port"], mats["livery_stbd"], mats["deck"]],
                   all_mi, parent=parent, collection=collection)


# ---------------------------------------------------------------------------
# Platform: pylons, castings, arched front beam, sidebars, trampoline
# ---------------------------------------------------------------------------

def pylon(bx, py, side):
    zd = interp(SHEER, bx) + CROWN * 0.7
    rings, n = [], 20
    for t in np.linspace(0, 1, 8):
        z = (zd - 0.04) + (FRAME_Z - zd + 0.04) * t
        flare = 0.014 * (1 - t) ** 4
        rx = 0.095 - 0.018 * t + flare   # fore-aft
        ry = 0.042 - 0.004 * t + flare   # transverse: narrow extrusion
        rings.append([(bx + rx * math.cos(a), side * py + ry * math.sin(a), z)
                      for a in np.linspace(0, 2 * math.pi, n, endpoint=False)])
    return loft(rings)


def front_beam():
    """Round arched front crossbar: ends at FRAME_Z, centre raised FRONT_ARCH."""
    sec = [(0.0375 * math.cos(a), 0.045 * math.sin(a))
           for a in np.linspace(0, 2 * math.pi, 28, endpoint=False)]
    rings = []
    for y in np.linspace(-PYLON_Y_FRONT - 0.01, PYLON_Y_FRONT + 0.01, 17):
        zc = FRAME_Z + FRONT_ARCH * (1 - (y / PYLON_Y_FRONT) ** 2)
        rings.append([(FRONT_BEAM_X + a, y, zc + b) for a, b in sec])
    return loft(rings)


def build_frame(mats, parent, collection):
    parts = [front_beam()]
    # Rear crossbar + integrated traveller track + car
    parts.append(beam_along((REAR_BEAM_X, -PYLON_Y_REAR - 0.01, FRAME_Z),
                            (REAR_BEAM_X, PYLON_Y_REAR + 0.01, FRAME_Z),
                            rounded_rect(0.060, 0.070)))
    parts.append(beam_along((REAR_BEAM_X, -0.93, FRAME_Z + 0.041),
                            (REAR_BEAM_X, 0.93, FRAME_Z + 0.041),
                            rounded_rect(0.022, 0.012)))
    parts.append(beam_along((REAR_BEAM_X - 0.045, 0, FRAME_Z + 0.058),
                            (REAR_BEAM_X + 0.045, 0, FRAME_Z + 0.058),
                            rounded_rect(0.055, 0.030), stations=2))  # traveller car
    # Jib traveller tracks on the front beam
    for s in (1, -1):
        for y0, y1 in ((0.30, 0.78),):
            z0 = FRAME_Z + FRONT_ARCH * (1 - (y0 / PYLON_Y_FRONT) ** 2) + 0.049
            z1 = FRAME_Z + FRONT_ARCH * (1 - (y1 / PYLON_Y_FRONT) ** 2) + 0.049
            parts.append(beam_along((FRONT_BEAM_X, s * y0, z0), (FRONT_BEAM_X, s * y1, z1),
                                    rounded_rect(0.030, 0.010), stations=3))
            parts.append(ball((FRONT_BEAM_X, s * 0.55,
                               FRAME_Z + FRONT_ARCH * (1 - (0.55 / PYLON_Y_FRONT) ** 2) + 0.062),
                              0.021))  # jib traveller car/block
    for s in (1, -1):
        # Converging sidebar, front casting to rear casting
        parts.append(beam_along((REAR_BEAM_X, s * PYLON_Y_REAR, FRAME_Z),
                                (FRONT_BEAM_X, s * PYLON_Y_FRONT, FRAME_Z),
                                rounded_rect(0.050, 0.060), stations=6))
        for bx, py in ((FRONT_BEAM_X, PYLON_Y_FRONT), (REAR_BEAM_X, PYLON_Y_REAR)):
            # Corner casting envelope + pylon + through-bolt
            # long axis transverse (along the crossbeam), 0.135 fore-aft x 0.110 tall section
            parts.append(beam_along((bx, s * py - 0.09, FRAME_Z), (bx, s * py + 0.09, FRAME_Z),
                                    rounded_rect(0.135, 0.110), stations=2))
            parts.append(pylon(bx, py, s))
            parts.append(beam_along((bx, s * (py - 0.085), FRAME_Z - 0.01),
                                    (bx, s * (py + 0.075), FRAME_Z - 0.01),
                                    circle(0.011, 10), stations=2))
        # Bridle tang plate on the foredeck
        tz = interp(SHEER, BRIDLE_TANG_X) + 0.03
        parts.append(beam_along((BRIDLE_TANG_X - 0.04, s * 0.99, tz),
                                (BRIDLE_TANG_X + 0.04, s * 0.99, tz),
                                rounded_rect(0.008, 0.070), stations=2))
        # Shroud anchor plate on the sidebar
        parts.append(beam_along((0.30, s * 1.005, FRAME_Z + 0.02),
                                (0.42, s * 1.005, FRAME_Z + 0.02),
                                rounded_rect(0.008, 0.060), stations=2))
        # Transom gudgeon straps + rudder pin + drain plug
        for gz in (0.20, 0.38):
            parts.append(beam_along((X_STERN + 0.01, s * HULL_Y, gz),
                                    (RUDDER_X - 0.01, s * HULL_Y, gz),
                                    rounded_rect(0.050, 0.028), stations=2))
        parts.append(beam_along((RUDDER_X, s * HULL_Y, 0.15), (RUDDER_X, s * HULL_Y, 0.45),
                                circle(0.006, 10), stations=2))
        parts.append(beam_along((X_STERN - 0.012, s * (HULL_Y - 0.07), 0.04),
                                (X_STERN + 0.01, s * (HULL_Y - 0.07), 0.04),
                                circle(0.020, 12), stations=2))
    # Mast step: post + cup on the arched front beam (ball is on the mast)
    arch_top = FRAME_Z + FRONT_ARCH + 0.045
    parts.append(beam_along((FRONT_BEAM_X, 0, arch_top - 0.03), (FRONT_BEAM_X, 0, STEP_Z - 0.035),
                            rounded_rect(0.070, 0.070), stations=2))
    parts.append(beam_along((FRONT_BEAM_X, 0, STEP_Z - 0.045), (FRONT_BEAM_X, 0, STEP_Z - 0.012),
                            circle(0.055, 18), stations=2))
    # Dolphin striker: compression post + tension rod to the corner castings
    post_bot = (FRONT_BEAM_X, 0, FRAME_Z - 0.155)
    parts.append(beam_along((FRONT_BEAM_X, 0, FRAME_Z + FRONT_ARCH - 0.04), post_bot,
                            circle(0.012, 12)))
    for s in (1, -1):
        parts.append(line(post_bot, (FRONT_BEAM_X, s * (PYLON_Y_FRONT - 0.02), FRAME_Z - 0.055),
                          r=0.004))
    v, f, uv = merge_parts(parts)
    return new_obj("Frame", v, f, uv, [mats["hardware"]], parent=parent, collection=collection)


def _tramp_slab(x0, x1, y_lo, y_hi, z_edge, sag=0.016, thick=0.004, nx=14, ny=12):
    """Closed cloth slab; y_lo/y_hi may be callables of x (converging edges)."""
    rings = []
    for i in range(nx + 1):
        u = i / nx
        xx = x0 + (x1 - x0) * u
        lo = y_lo(xx) if callable(y_lo) else y_lo
        hi = y_hi(xx) if callable(y_hi) else y_hi
        ring = []
        for j in range(ny + 1):
            vv = j / ny
            ring.append((xx, lo + (hi - lo) * vv,
                         z_edge - sag * math.sin(math.pi * u) * math.sin(math.pi * vv)))
        for j in range(ny, -1, -1):
            vv = j / ny
            ring.append((xx, lo + (hi - lo) * vv,
                         z_edge - sag * math.sin(math.pi * u) * math.sin(math.pi * vv) - thick))
        rings.append(ring)
    return loft(rings)


def build_trampoline(mats, parent, collection):
    z_edge = FRAME_Z + 0.012
    def edge_y(x):  # inside the converging sidebar tracks
        t = (x - REAR_BEAM_X) / (FRONT_BEAM_X - REAR_BEAM_X)
        return 0.950 + (0.965 - 0.950) * t
    parts = [
        _tramp_slab(-1.40, FRONT_BEAM_X - 0.04, 0.032, edge_y, z_edge),          # port half
        _tramp_slab(-1.40, FRONT_BEAM_X - 0.04, lambda x: -edge_y(x), -0.032, z_edge),
        _tramp_slab(REAR_BEAM_X + 0.03, REAR_BEAM_X + 0.08,
                    lambda x: -edge_y(x), edge_y, z_edge, sag=0.004),            # rear strip
    ]
    v, f, uv = merge_parts(parts)
    uv = [((vx - REAR_BEAM_X) / (FRONT_BEAM_X - REAR_BEAM_X), (vy + 0.97) / 1.94)
          for vx, vy, _ in v]
    tramp = new_obj("Trampoline", v, f, uv, [mats["tramp"]], parent=parent,
                    collection=collection)

    # Centre + rear lacing (thick enough to read), grommets, hiking straps
    lace = []
    x = -1.36
    while x < FRONT_BEAM_X - 0.08:
        z = z_edge - 0.008
        lace.append(line((x, -0.032, z), (x + 0.055, 0.032, z), r=0.0042))
        lace.append(line((x, 0.032, z), (x + 0.055, -0.032, z), r=0.0042))
        lace.append(ball((x, -0.034, z), 0.007, n=8, n_ring=4))
        lace.append(ball((x, 0.034, z), 0.007, n=8, n_ring=4))
        x += 0.11
    y = -0.88
    while y < 0.9:
        lace.append(line((-1.44, y, z_edge - 0.004), (-1.40, y + 0.06, z_edge - 0.006), r=0.0042))
        lace.append(ball((-1.40, y + 0.06, z_edge - 0.006), 0.007, n=8, n_ring=4))
        y += 0.12
    for s in (1, -1):
        lace.append(_tramp_slab(-1.32, 0.32, s * 0.34, s * 0.415, z_edge + 0.012,
                                sag=0.010, thick=0.004, nx=10, ny=2))
    v, f, uv = merge_parts(lace)
    new_obj("Trampoline_Lacing_Straps", v, f, uv, [mats["strap"]], parent=parent,
            collection=collection)
    return tramp


# ---------------------------------------------------------------------------
# Rig (reference collection, excluded from baked GLB) + appendages
# ---------------------------------------------------------------------------

def teardrop(chord, width, n=24):
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        c, s = math.cos(a), math.sin(a)
        if c >= 0:
            x, y = 0.30 * chord * c, width / 2 * s
        else:
            x, y = 0.70 * chord * c, width / 2 * s * (1 + c * 0.55)
        pts.append((x, y))
    return pts


def new_empty(name, parent, collection, location=(0, 0, 0), rotation=(0, 0, 0)):
    ob = bpy.data.objects.new(name, None)
    collection.objects.link(ob)
    ob.empty_display_type = "PLAIN_AXES"
    ob.empty_display_size = 0.15
    ob.parent = parent
    ob.location = location
    ob.rotation_euler = rotation
    return ob


def build_mast(mats, parent, rig_collection, pivot_collection):
    rings, n_st = [], 44
    for k in range(n_st):
        h = MAST_LEN * k / (n_st - 1)
        # Constant alloy extrusion, slightly smaller Comptip above the joint,
        # gentle taper only in the top metre.
        sc = 1.0 if h < COMPTIP_JOINT else 0.94
        if h > MAST_LEN - 1.0:
            sc *= 1.0 - 0.18 * (h - (MAST_LEN - 1.0))
        rings.append([(a, b, h) for a, b in teardrop(0.115 * sc, 0.070 * sc)])
    v, f, uv, _fv, fi = loft(rings)
    # Ball foot + rotation arm + tang, merged into the mast mesh
    extra = [ball((0, 0, -0.005), 0.032),
             beam_along((-0.02, 0, 0.16), (-0.30, 0, 0.10), rounded_rect(0.030, 0.016),
                        stations=2),
             beam_along((-0.055, 0, TANG_H - 0.05), (-0.055, 0, TANG_H + 0.05),
                        rounded_rect(0.012, 0.050), stations=2)]
    ev, ef, euv = merge_parts(extra)
    off = len(v)
    v += ev
    uv += euv
    f += [tuple(i + off for i in face) for face in ef]
    ring_h = [MAST_LEN * k / (n_st - 1) for k in range(n_st)]
    mi = [1 if (i < len(ring_h) and ring_h[min(i, n_st - 1)] >= COMPTIP_JOINT) else 0
          for i in fi] + [0] * len(ef)
    piv = new_empty("Pivot_Mast", parent, pivot_collection,
                    location=(FRONT_BEAM_X, 0, STEP_Z), rotation=(0, -MAST_RAKE, 0))
    new_obj("Mast", v, f, uv, [mats["aluminum"], mats["comptip"]], mi,
            parent=piv, collection=rig_collection)

    # Boom: 2.82 m reach from mast axis, slim oval section
    sec = rounded_rect(0.040, 0.060)
    b_rings = []
    for k in range(24):
        t = k / 23
        sc = 1.0 - 0.10 * t ** 2
        b_rings.append([(-0.04 - 2.78 * t, a * sc, b * sc) for a, b in sec])
    bv, bf, buv, _fv, _fi = loft(b_rings)
    extra = [ball((-0.02, 0, 0), 0.035),  # gooseneck
             beam_along((-2.62, 0, -0.045), (-2.62, 0, -0.10), rounded_rect(0.02, 0.02),
                        stations=2)]     # mainsheet hanger
    ev, ef, euv = merge_parts(extra)
    off = len(bv)
    bv += ev
    buv += euv
    bf += [tuple(i + off for i in face) for face in ef]
    boom_piv = new_empty("Pivot_Boom", piv, pivot_collection,
                         location=(0, 0, GOOSENECK), rotation=(0, MAST_RAKE, 0))
    new_obj("Boom", bv, bf, buv, [mats["aluminum"]], parent=boom_piv,
            collection=rig_collection)
    return piv


def _sail_surface(name, tack, head, clew, camber, mat, batten_mat, parent,
                  collection, n_battens=0, head_aft=0.0):
    """Cambered thin-volume sail: luff tack->head, leech head->clew with
    roach, foot clew->tack. Closed solid so normals/manifold checks pass."""
    tack, head, clew = (np.array(p, float) for p in (tack, head, clew))
    head = head + np.array([-head_aft, 0, 0])
    nu, nv = 18, 22
    grids = []
    for side_off in (0.004, -0.004):
        grid = []
        for j in range(nv + 1):
            v = j / nv
            luff = tack + (head - tack) * v
            # Leech with roach bulging aft, max near 65% height
            leech = clew + (head - clew) * v
            leech = leech + np.array([-0.16 * math.sin(math.pi * min(v * 1.15, 1.0)) ** 1.5
                                      * (1 - v * 0.35), 0, 0])
            row = []
            for i in range(nu + 1):
                u = i / nu
                p = luff + (leech - luff) * u
                draft = camber * math.sin(math.pi * u ** 0.8) * math.sin(math.pi * (0.15 + 0.85 * v)) ** 0.7
                row.append(tuple(p + np.array([0, draft + side_off, 0])))
            grid.append(row)
        grids.append(grid)
    verts, uvs, faces, mat_idx = [], [], [], []
    for g, grid in enumerate(grids):
        base = len(verts)
        for j, row in enumerate(grid):
            for i, p in enumerate(row):
                verts.append(p)
                uvs.append((i / nu, j / nv))
        for j in range(nv):
            for i in range(nu):
                a = base + j * (nu + 1) + i
                b, c, d = a + 1, a + nu + 1, a + nu + 2
                faces.append((a, b, d, c) if g == 0 else (a, c, d, b))
                mat_idx.append(0)
    # Boundary stitch between the two skins
    off = (nu + 1) * (nv + 1)
    rim = ([(0, i) for i in range(nu + 1)] + [(j, nu) for j in range(1, nv + 1)]
           + [(nv, i) for i in range(nu - 1, -1, -1)] + [(j, 0) for j in range(nv - 1, 0, -1)])
    for (j0, i0), (j1, i1) in zip(rim, rim[1:] + rim[:1]):
        a = j0 * (nu + 1) + i0
        b = j1 * (nu + 1) + i1
        faces.append((a, b, b + off, a + off))
        mat_idx.append(0)
    if n_battens:
        parts = []
        for k in range(1, n_battens + 1):
            v = k / (n_battens + 1)
            row = grids[0][round(v * nv)]
            for i in range(0, nu, 3):
                p0 = np.array(row[i]) + np.array([0, 0.006, 0])
                p1 = np.array(row[min(i + 3, nu)]) + np.array([0, 0.006, 0])
                parts.append(line(tuple(p0), tuple(p1), r=0.006))
        bv, bf, buv = merge_parts(parts)
        base = len(verts)
        verts += bv
        uvs += buv
        faces += [tuple(i + base for i in f) for f in bf]
        mat_idx += [1] * len(bf)
    mats = [mat, batten_mat] if n_battens else [mat]
    return new_obj(name, verts, faces, uvs, mats, mat_idx if n_battens else None,
                   parent=parent, collection=collection)


def build_sails(mats, parent, collection):
    gooseneck = mast_axis(GOOSENECK)
    head = mast_axis(MAST_LEN - 0.06)
    clew = (gooseneck[0] - 2.74, 0.0, gooseneck[2] + 0.04)
    _sail_surface("MainSail", gooseneck, head, clew, 0.20,
                  mats["sail_main"], mats["batten"], parent, collection,
                  n_battens=7, head_aft=0.30)
    jib_head = mast_axis(TANG_H + 0.55)
    _sail_surface("JibSail", BRIDLE_APEX, jib_head, (0.30, 0.0, 0.98), 0.13,
                  mats["sail_jib"], mats["batten"], parent, collection)


def build_rigging(mats, parent, collection):
    tang = mast_axis(TANG_H)
    head = mast_axis(MAST_LEN - 0.05)
    parts = []
    for s in (1, -1):
        parts.append(line(tang, (0.36, s * 1.005, FRAME_Z + 0.05), r=0.003))       # shroud
        parts.append(line(BRIDLE_APEX, (BRIDLE_TANG_X, s * 0.99,
                                        interp(SHEER, BRIDLE_TANG_X) + 0.06), r=0.003))  # bridle
        for hx in (0.08, -0.20):                                                    # double trapeze
            handle = (hx, s * 0.97, 1.72)
            parts.append(line(tang, handle, r=0.0025))
            parts.append(beam_along((hx - 0.07, s * 0.97, 1.72), (hx + 0.07, s * 0.97, 1.72),
                                    circle(0.011, 10), stations=2))
            parts.append(line(handle, (hx, s * 0.95, FRAME_Z + 0.03), r=0.002))     # shock cord
        # Jib sheet: clew plate to front-beam traveller
        parts.append(line((0.30, 0, 0.95), (FRONT_BEAM_X, s * 0.55, 0.60), r=0.0025))
    # Forestay with slight slack sag
    mid = tuple((np.array(tang) + np.array(BRIDLE_APEX)) / 2 + np.array([0.05, 0, -0.06]))
    parts.append(line(tang, mid, r=0.003))
    parts.append(line(mid, BRIDLE_APEX, r=0.003))
    parts.append(ball(BRIDLE_APEX, 0.028))  # adjuster plate/furler point
    # Main halyard down the aft face
    parts.append(line((head[0] - 0.05, 0, head[2]), (FRONT_BEAM_X - 0.10, 0, STEP_Z + 0.35),
                      r=0.002))
    # Mainsheet: boom-end block to traveller car, three visible parts
    for dy in (-0.035, 0.0, 0.035):
        parts.append(line((-2.24, dy, STEP_Z + GOOSENECK - 0.12),
                          (REAR_BEAM_X, dy * 0.4, FRAME_Z + 0.10), r=0.0025))
    parts.append(ball((-2.24, 0, STEP_Z + GOOSENECK - 0.14), 0.045))  # upper block
    parts.append(ball((REAR_BEAM_X, 0, FRAME_Z + 0.11), 0.040))       # lower block
    v, f, uv = merge_parts(parts)
    return new_obj("Rigging", v, f, uv, [mats["wire"]], parent=parent, collection=collection)


def foil_section(chord, thick_ratio, n=28):
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        xc = 0.5 * (1 + math.cos(a))
        yt = 5 * thick_ratio * (0.2969 * math.sqrt(xc) - 0.126 * xc - 0.3516 * xc ** 2
                                + 0.2843 * xc ** 3 - 0.1036 * xc ** 4)
        pts.append((xc * chord, math.copysign(yt * chord, math.sin(a))))
    return pts


def build_rudder(side, mats, parent, export_collection, pivot_collection):
    """Steering pivot empty + casting + separate kick-up pivot + blade.
    Returns the steering pivot. Tiller arm geometry lives in TillerBar so
    the linkage is one connected object."""
    label = "Port" if side > 0 else "Stbd"
    piv = new_empty(f"Pivot_Rudder_{label}", parent, pivot_collection,
                    location=(RUDDER_X, HULL_Y * side, RUDDER_Z))
    parts = []
    for dy in (-0.021, 0.021):  # casting cheeks either side of the blade head
        parts.append(beam_along((-0.10, dy, -0.12), (0.10, dy, -0.12),
                                rounded_rect(0.010, 0.30), stations=2))
    parts.append(beam_along((-0.10, 0, 0.145), (0.12, 0, 0.145),
                            rounded_rect(0.055, 0.035), stations=2))   # cam/top plate
    parts.append(ball((0.0, 0, 0.16), 0.045))                          # cam hump
    parts.append(beam_along((0.0, -0.035, -0.02), (0.0, 0.035, -0.02),
                            circle(0.009, 10), stations=2))            # kick-up pin
    v, f, uv = merge_parts(parts)
    new_obj(f"RudderCasting_{label}", v, f, uv, [mats["hardware"]],
            parent=piv, collection=export_collection)

    kick = new_empty(f"Pivot_Rudder_Kickup_{label}", piv, pivot_collection,
                     location=(0, 0, 0.02))
    # Blade: tapered, curved tip. Class thickness <=25.8 mm root tapering
    # to <=12.7 mm near the tip; leading edge sweeps aft toward the tip.
    rings, n_st = [], 34
    tip_local = RUDDER_TIP_Z - RUDDER_Z - 0.02
    for k in range(n_st):
        t = k / (n_st - 1)
        chord = 0.260 + (0.115 - 0.260) * t ** 1.25
        if t > 0.90:  # rounded tip closure
            chord *= max(0.25, math.cos((t - 0.90) / 0.10 * math.pi / 2) ** 0.6)
        thick = 0.098 + (0.095 - 0.098) * t
        z = 0.14 + (tip_local - 0.14) * t
        xr = -0.005 + 0.055 * t ** 1.6  # LE sweeps aft; tip chord centre aft
        rings.append([(xr - a, b, z) for a, b in foil_section(chord, thick)])
    bv, bf, buv, _fv, _fi = loft(rings)
    new_obj(f"RudderBlade_{label}", bv, bf, buv, [mats["foil"]],
            parent=kick, collection=export_collection)
    return piv


def build_tiller(mats, port_pivot, export_collection):
    """TillerBar = crossbar + both tiller arms + root bosses as ONE connected
    linkage object, parented under the port rudder pivot. Tiller (driven
    node, exact name) is its child, origin on the crossbar centreline.
    Geometry is authored in port-pivot local space."""
    px, py, pz = RUDDER_X, HULL_Y, RUDDER_Z

    def L(x, y, z):
        return (x - px, y - py, z - pz)

    bar_x, bar_z = -1.98, 0.49
    parts = [beam_along(L(bar_x, -0.83, bar_z), L(bar_x, 0.83, bar_z),
                        circle(0.014, 14), stations=6)]
    for s in (1, -1):
        parts.append(ball(L(bar_x, s * 0.83, bar_z), 0.023))  # ball-and-socket
        # Tiller arm: crossbar end forward/inboard to the casting head
        parts.append(beam_along(L(bar_x, s * 0.83, bar_z),
                                L(RUDDER_X + 0.03, s * HULL_Y, bar_z),
                                circle(0.013, 12)))
        # Root boss dropping onto the casting top plate (overlap = connected)
        parts.append(beam_along(L(RUDDER_X + 0.03, s * HULL_Y, bar_z + 0.01),
                                L(RUDDER_X + 0.03, s * HULL_Y, 0.40),
                                circle(0.026, 14), stations=2))
    v, f, uv = merge_parts(parts)
    bar = new_obj("TillerBar", v, f, uv, [mats["hardware"]],
                  parent=port_pivot, collection=export_collection)
    # Telescoping extension, driven node exact name Tiller
    parts = [beam_along((0, 0, 0), (1.38, 0, 0.10), circle(0.011, 12)),
             beam_along((1.10, 0, 0.080), (1.38, 0, 0.10), circle(0.014, 12), stations=2),
             ball((0, 0, 0), 0.024)]
    v, f, uv = merge_parts(parts)
    tiller = new_obj("Tiller", v, f, uv, [mats["hardware"]],
                     parent=bar, collection=export_collection)
    tiller.location = L(bar_x, 0, bar_z)
    return tiller


# ---------------------------------------------------------------------------
# Assembly & CLI
# ---------------------------------------------------------------------------

def build_hobie_16(out_blend):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scn = bpy.context.scene
    scn.unit_settings.system = "METRIC"

    tex_dir = os.path.join(os.path.dirname(out_blend), "textures")
    hull_pngs, net_png, sail_pngs = make_textures(tex_dir)
    mats = {
        "livery_port": image_material("Mat_Hull_Livery_Port", hull_pngs["port"], rough=0.22),
        "livery_stbd": image_material("Mat_Hull_Livery_Stbd", hull_pngs["stbd"], rough=0.22),
        "deck": material("Mat_Deck_NonSkid", (0.82, 0.83, 0.84), rough=0.75),
        "hardware": material("Mat_Hardware_Anodized", (0.05, 0.05, 0.055), rough=0.42, metal=0.6),
        "aluminum": material("Mat_Spar_Anodized", (0.07, 0.075, 0.085), rough=0.34, metal=0.7),
        "comptip": material("Mat_Spar_Comptip", (0.10, 0.10, 0.105), rough=0.55, metal=0.0),
        "tramp": image_material("Mat_Trampoline", net_png, rough=0.85, scale=(6.0, 6.0)),
        "strap": material("Mat_Trampoline_Lacing", (0.16, 0.17, 0.18), rough=0.9),
        "wire": material("Mat_Rigging_Wire", (0.35, 0.36, 0.38), rough=0.4, metal=0.8),
        "foil": material("Mat_Rudder_Blade", (0.06, 0.06, 0.065), rough=0.32, metal=0.1),
        "sail_main": image_material("Mat_Sail_Main", sail_pngs["main"], rough=0.65),
        "sail_jib": image_material("Mat_Sail_Jib", sail_pngs["jib"], rough=0.65),
        "batten": material("Mat_Sail_Batten", (0.75, 0.76, 0.78), rough=0.6),
    }

    # Master contract collections, exact names and order.
    cols = {}
    for cname in ("EXPORT_HULL", "RIG_REFERENCE", "PIVOTS", "REFS", "SCRATCH"):
        col = bpy.data.collections.new(cname)
        scn.collection.children.link(col)
        cols[cname] = col
    cols["RIG_REFERENCE"]["exclude_from_export"] = True
    cols["RIG_REFERENCE"]["note"] = (
        "Unity class bake owns animated spars/sails; rig kept in master for "
        "reference/overlay, excluded from baked GLB.")

    root = bpy.data.objects.new("Hobie16", None)
    cols["EXPORT_HULL"].objects.link(root)
    root["slug"] = "hobie-16"
    root["source"] = "build_hobie-16.py blockout seed; master in ArtSource/blend/hobie-16"

    build_hull(mats, root, cols["EXPORT_HULL"])
    build_frame(mats, root, cols["EXPORT_HULL"])
    build_trampoline(mats, root, cols["EXPORT_HULL"])
    build_mast(mats, root, cols["RIG_REFERENCE"], cols["PIVOTS"])
    build_sails(mats, root, cols["RIG_REFERENCE"])
    build_rigging(mats, root, cols["RIG_REFERENCE"])
    port_piv = build_rudder(1, mats, root, cols["EXPORT_HULL"], cols["PIVOTS"])
    build_rudder(-1, mats, root, cols["EXPORT_HULL"], cols["PIVOTS"])
    build_tiller(mats, port_piv, cols["EXPORT_HULL"])

    bpy.context.view_layer.update()
    os.makedirs(os.path.dirname(out_blend), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    try:
        bpy.ops.file.make_paths_relative()
        bpy.ops.wm.save_as_mainfile(filepath=out_blend)
    except Exception as exc:
        print(f"make_paths_relative skipped: {exc}")
    print(f"Built Hobie 16 model saved to: {out_blend}")


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not args:
        raise SystemExit("Usage: blender --background --python build_hobie-16.py -- <out_blend>")
    build_hobie_16(os.path.abspath(args[0]))


if __name__ == "__main__":
    main()
