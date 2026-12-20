# build_compass.py - the HUD wind compass, five art styles, baked from real 3D geometry in Cycles.
#
# The instrument is boat-fixed (bow up). It is rendered as stacked, pixel-aligned layers so Unity can rotate only the parts
# that follow the wind, while every static highlight and shadow stays baked:
#   base.png     bezel, relative-angle ticks and numbers, bow lubber, channel floor, face, the boat, drop shadow   (static)
#   zones.png    the point-of-sail ring, apparent wind at the top: no-go red, close-hauled yellow, reaching green,
#                dead-downwind yellow, blended into each other                                                     (rotates by -AWA)
#   needle.png   the apparent-wind arrow over the ring, at the top, pointing at the boat, with its contact shadow (rotates by -AWA)
#   marker.png   a small true-wind chevron on the ring's outer edge                                                  (rotates by -TWA)
#   overlay.png  glass dome reflections plus the bezel's shadow falling into the ring channel                         (static)
# Layer order in Unity: base, zones, needle, marker, overlay. All layers share one orthographic top-down camera.
#
# Run (never call blender.exe directly, see CLAUDE.md):
#   powershell -File Tools/BlenderThrottle/blender-throttled.ps1 -b --factory-startup -P ArtSource/blend/hud-compass/build_compass.py -- --style broadcast
# Options: --style broadcast|brass|titanium|night|ceramic   --res 1024   --samples 256   --out <dir>   --blend (also save the .blend)
import bpy, bmesh, math, os, sys
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
def arg(name, default):
    return ARGS[ARGS.index(name) + 1] if name in ARGS else default
STYLE = arg("--style", "broadcast")
RES = int(arg("--res", "1024"))
SAMPLES = int(arg("--samples", "256"))
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = arg("--out", os.path.join(ROOT, "Assets", "FoilLab", "Resources", "HUD", "Compass", STYLE))
SAVE_BLEND = "--blend" in ARGS
FONTS = "C:/Windows/Fonts/"

# ---------------------------------------------------------------- dimensions (instrument radius 1.0, metres are arbitrary)
R_OUT, R_BEZ_IN = 1.0, 0.76          # bezel
R_CH_OUT, R_CH_IN = 0.745, 0.565     # ring channel
R_FACE = 0.545                       # inner face
Z_FLOOR, Z_RING, Z_FACE, Z_LIP, Z_BEZ = 0.02, 0.032, 0.05, 0.072, 0.10
ORTHO = 2.16                          # frame covers +-1.08 (room for the drop shadow)

def hexcol(h, a=1.0):
    h = h.lstrip("#")
    srgb = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    lin = [c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in srgb]
    return (*lin, a)

# ---------------------------------------------------------------- styles
# zones: (position 0..1 = 0..180 deg off the apparent wind, hex)   the blend widths are the gradient Grant asked for
ZONES_VIVID = [(0.00, "#C8141E"), (0.115, "#FF2E2E"), (0.150, "#FF8A1A"), (0.175, "#FFC61A"), (0.215, "#FFD21A"),
               (0.270, "#9BE22E"), (0.310, "#22D46A"), (0.520, "#2EF07A"), (0.740, "#22D46A"), (0.800, "#B9E02A"),
               (0.840, "#FFC61A"), (1.00, "#FFB01A")]
ZONES_WARM = [(0.00, "#A8131B"), (0.115, "#E2382C"), (0.150, "#E8822A"), (0.175, "#EDB33A"), (0.215, "#F0BE3E"),
              (0.270, "#9CC94A"), (0.310, "#3DB56A"), (0.520, "#4CC97C"), (0.740, "#3DB56A"), (0.800, "#B2C24A"),
              (0.840, "#EDB33A"), (1.00, "#E9A23A")]
ZONES_SOFT = [(0.00, "#D6262F"), (0.115, "#F2484A"), (0.150, "#F79A3C"), (0.175, "#F9C443"), (0.215, "#FACB4A"),
              (0.270, "#A6DB5A"), (0.310, "#3FCB7A"), (0.520, "#4DDB8A"), (0.740, "#3FCB7A"), (0.800, "#B9D650"),
              (0.840, "#F9C443"), (1.00, "#F5B03E")]

STYLES = {
    "broadcast": dict(
        font="bahnschrift.ttf", label="#F2F4F7", tick="#E9ECF0", tick_major="#FFD21A", lubber="#FFD21A",
        bezel="carbon", bezel_col="#0C0E11", face="grooved", face_col="#0A0B0D", floor="#050506", lip="metal", lip_col="#2A2E35",
        hull="#F4F5F7", tramp="#16181C", needle="#FFD21A", needle_metal=0.35, marker="#FFFFFF", zones=ZONES_VIVID, zone_gain=1.0),
    "brass": dict(
        font="georgiab.ttf", label="#1A140C", tick="#1A140C", tick_major="#1A140C", lubber="#B3261E",
        bezel="metal", bezel_col="#C9A862", bezel_rough=0.22, face="enamel", face_col="#040B17", floor="#050C16", lip="metal", lip_col="#B8954E",
        hull="#8A5426", hull_rough=0.12, tramp="#E8DFC8", needle="#B3261E", needle_metal=0.0, marker="#F3EAD3", zones=ZONES_WARM, zone_gain=0.92),
    "titanium": dict(
        font="bahnschrift.ttf", label="#15171A", tick="#15171A", tick_major="#FF6A13", lubber="#FF6A13",
        bezel="brushed", bezel_col="#A4A8AE", bezel_rough=0.26, face="matte", face_col="#0C0D0F", floor="#060607", lip="brushed", lip_col="#7E838A",
        hull="#E9ECEF", hull_rough=0.2, tramp="#1B1D21", hull_stripe="#FF6A13", needle="#FF6A13", needle_metal=0.7, marker="#F2F4F7",
        zones=ZONES_VIVID, zone_gain=1.0),
    "night": dict(
        font="bahnschrift.ttf", label="#CFE9FF", label_emit=2.2, tick="#9FD8FF", tick_emit=2.0, tick_major="#5FE3F5", lubber="#5FE3F5", lubber_emit=4.0,
        bezel="piano", bezel_col="#040506", face="piano", face_col="#020304", floor="#010102", lip="chrome", lip_col="#D9DEE5",
        hull="#E8EEF4", tramp="#1A2530", needle="#F2F7FF", needle_metal=0.0, needle_emit_edge=True, marker="#5FE3F5",
        zones=ZONES_VIVID, zone_gain=1.25),
    "ceramic": dict(
        font="bahnschrift.ttf", label="#0E1014", tick="#2A2E35", tick_major="#0E1014", lubber="#E63946",
        bezel="ceramic", bezel_col="#F1F0EC", face="matte", face_col="#D9D7D1", floor="#9EA2A8", lip="ceramic", lip_col="#FAFAF8",
        hull="#16191E", hull_rough=0.08, tramp="#4A4F57", needle="#14213D", needle_metal=0.0, marker="#E63946",
        zones=ZONES_SOFT, zone_gain=1.0),
}
S = STYLES[STYLE]

# ---------------------------------------------------------------- scene
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for dev_type in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = dev_type
            prefs.get_devices()
            if any(d.type == dev_type for d in prefs.devices):
                for d in prefs.devices: d.use = d.type == dev_type
                sc.cycles.device = "GPU"
                break
        except Exception:
            pass
    sc.cycles.samples = SAMPLES
    sc.cycles.use_denoising = True
    try: sc.cycles.denoiser = "OPENIMAGEDENOISE"
    except Exception: pass
    sc.cycles.max_bounces = 8
    sc.render.resolution_x = sc.render.resolution_y = RES
    sc.render.film_transparent = True
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.render.image_settings.color_depth = "8"
    sc.view_settings.view_transform = "Standard"
    sc.view_settings.look = "None"
    sc.render.filter_size = 1.2
    return sc

def nodes_of(idblock):
    try: idblock.use_nodes = True
    except Exception: pass
    return idblock.node_tree

def link(nt, a, b): nt.links.new(a, b)

def principled(name, col, metal=0.0, rough=0.4, coat=0.0, coat_rough=0.05, aniso=0.0, radial=False, emit=None, emit_k=0.0):
    m = bpy.data.materials.new(name)
    nt = nodes_of(m); p = nt.nodes["Principled BSDF"]
    p.inputs["Base Color"].default_value = hexcol(col) if isinstance(col, str) else col
    p.inputs["Metallic"].default_value = metal
    p.inputs["Roughness"].default_value = rough
    p.inputs["Coat Weight"].default_value = coat
    p.inputs["Coat Roughness"].default_value = coat_rough
    if aniso > 0:
        p.inputs["Anisotropic"].default_value = aniso
        if radial:
            t = nt.nodes.new("ShaderNodeTangent"); t.direction_type = "RADIAL"; t.axis = "Z"
            link(nt, t.outputs["Tangent"], p.inputs["Tangent"])
    if emit:
        p.inputs["Emission Color"].default_value = hexcol(emit)
        p.inputs["Emission Strength"].default_value = emit_k
    return m, nt, p

def obj_coords(nt):
    tc = nt.nodes.new("ShaderNodeTexCoord"); return tc.outputs["Object"]

def mat_bezel(kind, col):
    if kind == "carbon":
        m, nt, p = principled("Bezel", col, 0.0, 0.32, coat=1.0, coat_rough=0.04)
        mp = nt.nodes.new("ShaderNodeMapping"); mp.inputs["Rotation"].default_value[2] = math.radians(45)
        link(nt, obj_coords(nt), mp.inputs["Vector"])
        ck = nt.nodes.new("ShaderNodeTexChecker"); ck.inputs["Scale"].default_value = 110
        ck.inputs["Color1"].default_value = hexcol("#08090B"); ck.inputs["Color2"].default_value = hexcol("#1A1D22")
        link(nt, mp.outputs["Vector"], ck.inputs["Vector"]); link(nt, ck.outputs["Color"], p.inputs["Base Color"])
        rr = nt.nodes.new("ShaderNodeMapRange"); rr.inputs["To Min"].default_value = 0.42; rr.inputs["To Max"].default_value = 0.22
        link(nt, ck.outputs["Fac"], rr.inputs["Value"]); link(nt, rr.outputs["Result"], p.inputs["Roughness"])
        return m
    if kind == "metal":
        return principled("Bezel", col, 1.0, S.get("bezel_rough", 0.18))[0]
    if kind == "brushed":
        return principled("Bezel", col, 1.0, S.get("bezel_rough", 0.26), aniso=0.85, radial=True)[0]
    if kind == "piano":
        return principled("Bezel", col, 0.0, 0.08, coat=1.0, coat_rough=0.02)[0]
    if kind == "chrome":
        return principled("Bezel", col, 1.0, 0.05)[0]
    if kind == "ceramic":
        return principled("Bezel", col, 0.0, 0.22, coat=1.0, coat_rough=0.03)[0]
    raise ValueError(kind)

def mat_face(kind, col):
    if kind == "grooved":
        m, nt, p = principled("Face", col, 0.25, 0.42, aniso=0.6, radial=True)
        wv = nt.nodes.new("ShaderNodeTexWave"); wv.wave_type = "RINGS"; wv.rings_direction = "SPHERICAL"
        wv.inputs["Scale"].default_value = 26
        link(nt, obj_coords(nt), wv.inputs["Vector"])
        bp = nt.nodes.new("ShaderNodeBump"); bp.inputs["Strength"].default_value = 0.08
        link(nt, wv.outputs["Fac"], bp.inputs["Height"]); link(nt, bp.outputs["Normal"], p.inputs["Normal"])
        return m
    if kind == "enamel":
        return principled("Face", col, 0.0, 0.45, coat=0.15, coat_rough=0.1)[0]
    if kind == "piano":
        return principled("Face", col, 0.0, 0.1, coat=1.0, coat_rough=0.02)[0]
    m, nt, p = principled("Face", col, 0.0, 0.62)
    nz = nt.nodes.new("ShaderNodeTexNoise"); nz.inputs["Scale"].default_value = 180
    link(nt, obj_coords(nt), nz.inputs["Vector"])
    bp = nt.nodes.new("ShaderNodeBump"); bp.inputs["Strength"].default_value = 0.05
    link(nt, nz.outputs["Fac"], bp.inputs["Height"]); link(nt, bp.outputs["Normal"], p.inputs["Normal"])
    return m

def mat_zones():
    m = bpy.data.materials.new("Zones"); nt = nodes_of(m)
    for n in list(nt.nodes):
        if n.type != "OUTPUT_MATERIAL": nt.nodes.remove(n)
    out = [n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"][0]
    sep = nt.nodes.new("ShaderNodeSeparateXYZ"); link(nt, obj_coords(nt), sep.inputs["Vector"])
    at = nt.nodes.new("ShaderNodeMath"); at.operation = "ARCTAN2"
    link(nt, sep.outputs["X"], at.inputs[0]); link(nt, sep.outputs["Y"], at.inputs[1])   # atan2(x, y): 0 at +Y (the wind)
    ab = nt.nodes.new("ShaderNodeMath"); ab.operation = "ABSOLUTE"; link(nt, at.outputs[0], ab.inputs[0])
    dv = nt.nodes.new("ShaderNodeMath"); dv.operation = "DIVIDE"; dv.inputs[1].default_value = math.pi; link(nt, ab.outputs[0], dv.inputs[0])
    cr = nt.nodes.new("ShaderNodeValToRGB"); cr.color_ramp.interpolation = "EASE"
    stops = S["zones"]; els = cr.color_ramp.elements
    els[0].position, els[0].color = stops[0][0], hexcol(stops[0][1])
    els[1].position, els[1].color = stops[-1][0], hexcol(stops[-1][1])
    for pos, h in stops[1:-1]:
        e = els.new(pos); e.color = hexcol(h)
    link(nt, dv.outputs[0], cr.inputs["Fac"])
    # radial brightness: a lit gel band, brightest along its centre line (rotation invariant)
    cx = nt.nodes.new("ShaderNodeCombineXYZ"); link(nt, sep.outputs["X"], cx.inputs["X"]); link(nt, sep.outputs["Y"], cx.inputs["Y"])
    ln = nt.nodes.new("ShaderNodeVectorMath"); ln.operation = "LENGTH"; link(nt, cx.outputs[0], ln.inputs[0])
    mr = nt.nodes.new("ShaderNodeMapRange"); mr.inputs["From Min"].default_value = R_CH_IN; mr.inputs["From Max"].default_value = R_CH_OUT
    mr.inputs["To Min"].default_value = -1; mr.inputs["To Max"].default_value = 1; link(nt, ln.outputs["Value"], mr.inputs["Value"])
    sq = nt.nodes.new("ShaderNodeMath"); sq.operation = "POWER"; sq.inputs[1].default_value = 2; link(nt, mr.outputs["Result"], sq.inputs[0])
    k = nt.nodes.new("ShaderNodeMath"); k.operation = "MULTIPLY_ADD"; k.inputs[1].default_value = -0.38; k.inputs[2].default_value = S["zone_gain"]
    link(nt, sq.outputs[0], k.inputs[0])
    em = nt.nodes.new("ShaderNodeEmission"); link(nt, cr.outputs["Color"], em.inputs["Color"]); link(nt, k.outputs[0], em.inputs["Strength"])
    link(nt, em.outputs[0], out.inputs["Surface"])
    return m

def mat_glass():
    m = bpy.data.materials.new("Glass"); nt = nodes_of(m)
    for n in list(nt.nodes):
        if n.type != "OUTPUT_MATERIAL": nt.nodes.remove(n)
    out = [n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"][0]
    tr = nt.nodes.new("ShaderNodeBsdfTransparent")
    gl = nt.nodes.new("ShaderNodeBsdfGlossy"); gl.inputs["Roughness"].default_value = 0.02
    lw = nt.nodes.new("ShaderNodeLayerWeight"); lw.inputs["Blend"].default_value = 0.22
    mx = nt.nodes.new("ShaderNodeMath"); mx.operation = "MULTIPLY_ADD"; mx.inputs[1].default_value = 0.7; mx.inputs[2].default_value = 0.025
    link(nt, lw.outputs["Fresnel"], mx.inputs[0])
    mix = nt.nodes.new("ShaderNodeMixShader")
    link(nt, mx.outputs[0], mix.inputs["Fac"]); link(nt, tr.outputs[0], mix.inputs[1]); link(nt, gl.outputs[0], mix.inputs[2])
    link(nt, mix.outputs[0], out.inputs["Surface"])
    return m

# ---------------------------------------------------------------- geometry helpers
def new_obj(name, me, mat=None):
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    if mat: me.materials.append(mat)
    return ob

def smooth(ob, angle=35):
    for p in ob.data.polygons: p.use_smooth = True
    try:
        bpy.context.view_layer.objects.active = ob; ob.select_set(True)
        bpy.ops.object.shade_auto_smooth(angle=math.radians(angle))
        ob.select_set(False)
    except Exception:
        pass

def rounded(points, radius, n=6):
    """A closed (r, z) polyline with every corner rounded by `radius` (scalar or per-corner list)."""
    out = []; N = len(points)
    for i in range(N):
        p0, p1, p2 = Vector(points[i - 1]), Vector(points[i]), Vector(points[(i + 1) % N])
        rad = radius[i] if isinstance(radius, (list, tuple)) else radius
        if rad <= 0: out.append(tuple(p1)); continue
        a, b = (p0 - p1).normalized(), (p2 - p1).normalized()
        ang = a.angle(b)
        if ang < 1e-3 or abs(ang - math.pi) < 1e-3: out.append(tuple(p1)); continue
        d = min(rad / math.tan(ang / 2), (p0 - p1).length * 0.49, (p2 - p1).length * 0.49)
        s, e = p1 + a * d, p1 + b * d
        for k in range(n + 1):   # quadratic bezier through the corner: close to a circular fillet
            t = k / n
            out.append(tuple((1 - t) ** 2 * s + 2 * (1 - t) * t * p1 + t * t * e))
    return out

def lathe(name, prof, mat, segs=256, closed=True):
    bm = bmesh.new(); rings = []
    for i in range(segs):
        th = 2 * math.pi * i / segs; c, s = math.cos(th), math.sin(th)
        rings.append([bm.verts.new((r * c, r * s, z)) for r, z in prof])
    P = len(prof)
    for i in range(segs):
        A, B = rings[i], rings[(i + 1) % segs]
        for j in range(P if closed else P - 1):
            k = (j + 1) % P
            try: bm.faces.new((A[j], B[j], B[k], A[k]))
            except ValueError: pass
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = new_obj(name, me, mat); smooth(ob); return ob

def disc(name, r_in, r_out, z, mat, segs=256):
    prof = [(r_in, z), (r_out, z)] if r_in > 0 else [(1e-5, z), (r_out, z)]
    bm = bmesh.new(); rings = []
    for i in range(segs):
        th = 2 * math.pi * i / segs
        rings.append([bm.verts.new((r * math.cos(th), r * math.sin(th), zz)) for r, zz in prof])
    for i in range(segs):
        A, B = rings[i], rings[(i + 1) % segs]
        bm.faces.new((A[0], A[1], B[1], B[0]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for f in me.polygons: f.use_smooth = True
    return new_obj(name, me, mat)

def prism(name, pts, z0, h, mat, bevel=0.0, seg=3):
    bm = bmesh.new()
    vs = [bm.verts.new((x, y, z0)) for x, y in pts]
    f = bm.faces.new(vs)
    if f.normal.z < 0: f.normal_flip()
    ext = bmesh.ops.extrude_face_region(bm, geom=[f])
    top = [v for v in ext["geom"] if isinstance(v, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, verts=top, vec=(0, 0, h))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = new_obj(name, me, mat)
    if bevel > 0:
        md = ob.modifiers.new("Bevel", "BEVEL"); md.width = bevel; md.segments = seg; md.limit_method = "ANGLE"
        md.harden_normals = False
    smooth(ob, 40)
    return ob

def box(name, cx, cy, w, l, z0, h, mat, rot=0.0, bevel=0.0):
    c, s = math.cos(rot), math.sin(rot)
    pts = [(-w / 2, -l / 2), (w / 2, -l / 2), (w / 2, l / 2), (-w / 2, l / 2)]
    pts = [(cx + x * c - y * s, cy + x * s + y * c) for x, y in pts]
    return prism(name, pts, z0, h, mat, bevel, 2)

def text(name, body, x, y, z, size, mat, depth=0.004):
    cu = bpy.data.curves.new(name, "FONT"); cu.body = body
    cu.font = bpy.data.fonts.load(FONTS + S["font"], check_existing=True)
    cu.align_x = "CENTER"; cu.align_y = "CENTER"; cu.size = size; cu.extrude = depth
    cu.bevel_depth = depth * 0.25; cu.bevel_resolution = 2
    ob = bpy.data.objects.new(name, cu); bpy.context.scene.collection.objects.link(ob)
    ob.location = (x, y, z + depth); cu.materials.append(mat)
    return ob

def hull_mesh(name, cx, length, width, height, mat, z0):
    """A slender demi-hull as a lofted body: sharp bow (+Y), rounded transom."""
    bm = bmesh.new(); N, M = 40, 24; rings = []
    for i in range(N + 1):
        t = i / N                                   # 0 transom .. 1 bow
        y = -length / 2 + t * length
        w = width * (min(1.0, (t / 0.1)) ** 0.35 if t < 0.1 else 1.0) * (1 - max(0.0, (t - 0.45) / 0.55) ** 1.7)
        w = max(w, 1e-4)
        hh = height * (0.75 + 0.25 * math.sin(math.pi * t))
        ring = []
        for j in range(M):
            a = 2 * math.pi * j / M
            ring.append(bm.verts.new((cx + w * math.cos(a), y, z0 + hh * 0.5 + hh * 0.5 * math.sin(a))))
        rings.append(ring)
    for i in range(N):
        for j in range(M):
            k = (j + 1) % M
            bm.faces.new((rings[i][j], rings[i][k], rings[i + 1][k], rings[i + 1][j]))
    bm.faces.new(list(reversed(rings[0])))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = new_obj(name, me, mat); smooth(ob, 60); return ob

# ---------------------------------------------------------------- build
sc = reset()
G = {}   # role -> list of objects

def add(role, ob): G.setdefault(role, []).append(ob); return ob

# bezel: a rounded annulus, slightly crowned top
bez = rounded([(R_BEZ_IN, 0.0), (R_BEZ_IN, Z_BEZ - 0.012), (R_BEZ_IN + 0.03, Z_BEZ), (R_OUT - 0.03, Z_BEZ + 0.004),
               (R_OUT, Z_BEZ - 0.03), (R_OUT, 0.0)], [0, 0.012, 0.03, 0.03, 0.02, 0], 8)
add("base", lathe("Bezel", bez, mat_bezel(S["bezel"], S["bezel_col"])))

# ticks every 10 deg (majors every 30), on the bezel's inner shoulder; numbers 30..150 each side, upright
emit_t = S.get("tick_emit", 0.0)
m_tick = principled("Tick", S["tick"], 0.0, 0.45, emit=S["tick"] if emit_t else None, emit_k=emit_t)[0]
m_tmaj = principled("TickMajor", S["tick_major"], 0.0, 0.35, emit=S["tick_major"] if emit_t else None, emit_k=emit_t * 1.3)[0]
m_lab = principled("Label", S["label"], 0.0, 0.4, emit=S["label"] if S.get("label_emit") else None, emit_k=S.get("label_emit", 0.0))[0]
for deg in range(0, 360, 10):
    if deg == 0: continue
    major = deg % 30 == 0
    a = math.radians(deg)
    r0, r1 = R_BEZ_IN + 0.035, R_BEZ_IN + (0.085 if major else 0.06)
    rm = (r0 + r1) / 2
    add("base", box("Tick%03d" % deg, rm * math.sin(a), rm * math.cos(a), 0.011 if major else 0.006, r1 - r0, Z_BEZ - 0.004, 0.006,
                    m_tmaj if major else m_tick, rot=-a))
for deg in (30, 60, 90, 120, 150):
    for sgn in (1, -1):
        a = math.radians(deg * sgn); r = 0.905
        add("base", text("N%d_%d" % (deg, sgn), str(deg), r * math.sin(a), r * math.cos(a), Z_BEZ, 0.088, m_lab))
# 180: a short bar at the stern
add("base", box("Tick180", 0, -(R_BEZ_IN + 0.11), 0.05, 0.012, Z_BEZ - 0.004, 0.006, m_tmaj))

# bow lubber: an accent wedge on the bezel at 0 deg pointing in, and a hairline over the channel's outer wall
lub_emit = S.get("lubber_emit", 0.25)
m_lub = principled("Lubber", S["lubber"], 0.2, 0.3, coat=0.6, emit=S["lubber"], emit_k=lub_emit)[0]
add("base", prism("Lubber", [(0, R_BEZ_IN - 0.005), (0.05, R_BEZ_IN + 0.11), (-0.05, R_BEZ_IN + 0.11)], Z_BEZ - 0.004, 0.012, m_lub, 0.004))

# channel floor, the lip between channel and face, the face
add("base", disc("ChannelFloor", R_CH_IN - 0.02, R_BEZ_IN + 0.01, Z_FLOOR, principled("Floor", S["floor"], 0.0, 0.7)[0]))
lip = rounded([(R_FACE, 0.0), (R_FACE, Z_LIP - 0.008), (R_FACE + 0.01, Z_LIP), (R_CH_IN - 0.002, Z_LIP - 0.004), (R_CH_IN, 0.0)],
              [0, 0.006, 0.01, 0.008, 0], 6)
lip_mat = mat_bezel(S["lip"], S["lip_col"]) if S["lip"] in ("metal", "brushed", "chrome", "ceramic", "piano") else mat_bezel("metal", S["lip_col"])
add("base", lathe("Lip", lip, lip_mat))
face_prof = [(0.0, Z_FACE + 0.006), (R_FACE * 0.6, Z_FACE + 0.004), (R_FACE, Z_FACE), (R_FACE, 0.0), (0.0, 0.0)]
add("base", lathe("Face", face_prof, mat_face(S["face"], S["face_col"]), closed=False))

# the boat: a beach cat, bow up (+Y), on the face
m_hull = principled("Hull", S["hull"], 0.0, S.get("hull_rough", 0.15), coat=1.0, coat_rough=0.03)[0]
m_tramp = principled("Tramp", S["tramp"], 0.0, 0.7)[0]
m_spar = principled("Spar", "#B9BEC6", 1.0, 0.25)[0]
L, HX = 0.52, 0.112
for sx in (-1, 1):
    add("base", hull_mesh("Hull%+d" % sx, sx * HX, L, 0.03, 0.05, m_hull, Z_FACE + 0.006))
    if "hull_stripe" in S:
        add("base", box("Stripe%+d" % sx, sx * HX, 0.02, 0.012, L * 0.62, Z_FACE + 0.055, 0.004,
                        principled("Stripe", S["hull_stripe"], 0.0, 0.3)[0]))
add("base", box("Tramp", 0, -0.055, 2 * HX - 0.03, 0.22, Z_FACE + 0.035, 0.006, m_tramp, bevel=0.002))
for yb in (-0.165, 0.055):
    add("base", box("Beam%.2f" % yb, 0, yb, 2 * HX + 0.02, 0.022, Z_FACE + 0.04, 0.014, m_spar, bevel=0.004))
mast = lathe("Mast", rounded([(0.0, Z_FACE + 0.04), (0.016, Z_FACE + 0.04), (0.016, Z_FACE + 0.085), (0.0, Z_FACE + 0.085)],
                             [0, 0, 0.006, 0], 4), m_spar, 48)
mast.location.y = 0.055; add("base", mast)
add("base", box("Boom", 0, -0.04, 0.012, 0.19, Z_FACE + 0.062, 0.01, m_spar, bevel=0.003))

# zone ring (emissive gel band in the channel), wind at +Y
add("zones", disc("ZoneRing", R_CH_IN, R_CH_OUT, Z_RING, mat_zones()))

# apparent wind needle: a bevelled arrow over the ring at the top, pointing at the boat
# two facets, a lit one and a shaded one (like a watch hand), so its look does not change as it turns
def shade(h, k):
    r, g, b, _ = hexcol(h); return (r * k, g * k, b * k, 1)
m_need = principled("Needle", S["needle"], S["needle_metal"], 0.34, coat=0.25, coat_rough=0.12)[0]
m_need2 = principled("NeedleShade", shade(S["needle"], 0.55), S["needle_metal"], 0.38, coat=0.25, coat_rough=0.12)[0]
m_dark = principled("NeedleEdge", "#0A0B0D", 0.0, 0.5)[0]
need_l = [(0.0, 0.44), (0.0, 0.82), (-0.036, 0.82), (-0.036, 0.66), (-0.10, 0.675)]
need_r = [(x * -1, y) for x, y in reversed(need_l)]
outline = [(0.0, 0.415), (0.122, 0.69), (0.05, 0.676), (0.05, 0.835), (-0.05, 0.835), (-0.05, 0.676), (-0.122, 0.69)]
add("needle", prism("NeedleEdge", outline, Z_BEZ + 0.008, 0.026, m_dark, 0.008, 3))
add("needle", prism("NeedleL", need_l, Z_BEZ + 0.02, 0.03, m_need, 0.006, 3))
add("needle", prism("NeedleR", need_r, Z_BEZ + 0.02, 0.03, m_need2, 0.006, 3))
if S.get("needle_emit_edge"):
    add("needle", prism("NeedleCore", [(0.0, 0.50), (0.05, 0.62), (-0.05, 0.62)], Z_BEZ + 0.043, 0.002,
                        principled("NeedleGlow", "#5FE3F5", 0.0, 0.4, emit="#5FE3F5", emit_k=6.0)[0]))

# true wind marker: a small chevron on the ring's outer edge
m_mark = principled("Marker", S["marker"], 0.0, 0.3, coat=0.5)[0]
add("marker", prism("Marker", [(0.0, R_CH_OUT - 0.07), (0.05, R_CH_OUT + 0.02), (0.0, R_CH_OUT - 0.01), (-0.05, R_CH_OUT + 0.02)],
                    Z_LIP + 0.01, 0.014, m_mark, 0.004))

# glass dome over channel and face
# a spherical cap (sagitta 0.11): its rim tilts enough to catch the glint strip as a crescent
RS = (R_BEZ_IN ** 2 + 0.11 ** 2) / (2 * 0.11)
cap = [(R_BEZ_IN * i / 48, 0.125 + 0.11 - (RS - math.sqrt(RS * RS - (R_BEZ_IN * i / 48) ** 2))) for i in range(49)]
glass = cap + [(r, z - 0.008) for r, z in reversed(cap)]
add("glass", lathe("Glass", glass, mat_glass(), closed=True))

# shadow catchers
def catcher(name, r_in, r_out, z):
    ob = disc(name, r_in, r_out, z, principled(name + "M", "#808080", 0, 0.5)[0]); ob.is_shadow_catcher = True; return ob
add("drop", catcher("DropCatcher", 0.0, 1.08, -0.002))
add("chan", catcher("ChannelCatcher", R_CH_IN - 0.01, R_BEZ_IN + 0.005, Z_RING + 0.003))
add("needlecatch", catcher("NeedleCatcher", 0.0, 1.06, Z_FACE + 0.012))

# ---------------------------------------------------------------- lights and camera
cam_d = bpy.data.cameras.new("Cam"); cam_d.type = "ORTHO"; cam_d.ortho_scale = ORTHO
cam = bpy.data.objects.new("Cam", cam_d); sc.collection.objects.link(cam); cam.location = (0, 0, 6); sc.camera = cam

def area(name, loc, size, power, col=(1, 1, 1), shape="DISK"):
    ld = bpy.data.lights.new(name, "AREA"); ld.size = size; ld.energy = power; ld.color = col
    try: ld.shape = shape
    except Exception: pass
    ob = bpy.data.objects.new(name, ld); sc.collection.objects.link(ob); ob.location = loc
    d = Vector((0, 0, 0)) - Vector(loc); ob.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    return ob

key = area("Key", (-2.6, 3.2, 4.2), 2.6, 900)                 # top-left, UI convention
fill = area("Fill", (3.4, -2.2, 3.0), 4.0, 180, (0.85, 0.9, 1.0))
rim = area("Rim", (2.8, 3.4, 1.6), 1.5, 220)
top = area("Top", (0, 0, 5.0), 3.0, 260)

# glossy-only softbox overhead: flat polished tops read as a top-left to bottom-right sheen
def softbox(name, gradient=True):
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=4.0); bm.to_mesh(me); bm.free()
    ob = new_obj(name, me); ob.location = (0, 0, 3.6)
    m = bpy.data.materials.new(name); nt = nodes_of(m)
    for n in list(nt.nodes):
        if n.type != "OUTPUT_MATERIAL": nt.nodes.remove(n)
    out = [n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"][0]
    em = nt.nodes.new("ShaderNodeEmission")
    if gradient:
        gr = nt.nodes.new("ShaderNodeTexGradient"); mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Rotation"].default_value[2] = math.radians(-45); mp.inputs["Scale"].default_value = (0.18, 0.18, 1)
        mp.inputs["Location"].default_value = (0.5, 0.5, 0)
        link(nt, obj_coords(nt), mp.inputs["Vector"]); link(nt, mp.outputs["Vector"], gr.inputs["Vector"])
        cr = nt.nodes.new("ShaderNodeValToRGB"); cr.color_ramp.elements[0].color = (0.05, 0.05, 0.06, 1); cr.color_ramp.elements[1].color = (1.1, 1.1, 1.14, 1)
        cr.color_ramp.elements[0].position = 0.35; cr.color_ramp.elements[1].position = 0.8
        link(nt, gr.outputs["Fac"], cr.inputs["Fac"]); link(nt, cr.outputs["Color"], em.inputs["Color"])
    else:
        em.inputs["Color"].default_value = (0.32, 0.32, 0.34, 1)
    link(nt, em.outputs[0], out.inputs["Surface"]); me.materials.append(m)
    for attr in ("visible_camera", "visible_diffuse", "visible_shadow", "visible_transmission", "visible_volume_scatter"):
        setattr(ob, attr, False)
    return ob
sbox = softbox("Softbox", True)
sbox_flat = softbox("SoftboxFlat", False)

# glint: a bright strip off to the top-left, seen only in reflections (the glass crescent, sparks on bevels)
gme = bpy.data.meshes.new("Glint"); gbm = bmesh.new()
bmesh.ops.create_grid(gbm, x_segments=1, y_segments=1, size=1.0); gbm.to_mesh(gme); gbm.free()
glint = new_obj("Glint", gme); glint.location = (-1.25, 1.25, 3.3); glint.scale = (0.12, 1.1, 1); glint.rotation_euler = (0, 0, math.radians(-45))
gm = bpy.data.materials.new("GlintM"); gnt = nodes_of(gm)
gp = gnt.nodes["Principled BSDF"]; gp.inputs["Base Color"].default_value = (0, 0, 0, 1)
gp.inputs["Emission Color"].default_value = (1, 1, 1, 1); gp.inputs["Emission Strength"].default_value = 9.0
gme.materials.append(gm)
for attr in ("visible_camera", "visible_diffuse", "visible_shadow", "visible_transmission", "visible_volume_scatter"):
    setattr(glint, attr, False)

world = bpy.data.worlds.new("World"); sc.world = world
wnt = nodes_of(world); bg = wnt.nodes["Background"]; bg.inputs["Color"].default_value = (0.16, 0.17, 0.19, 1); bg.inputs["Strength"].default_value = 0.6

# ---------------------------------------------------------------- passes
ALL_ROLES = list(G.keys())

def show(cam_roles, shadow_roles=(), lights=(key, fill, rim, top), box_=sbox):
    for role, obs in G.items():
        for ob in obs:
            vis = role in cam_roles; sh = role in shadow_roles
            ob.hide_render = not (vis or sh)
            ob.visible_camera = vis
            ob.visible_diffuse = vis or sh; ob.visible_glossy = vis or sh; ob.visible_transmission = vis or sh
            ob.visible_shadow = (vis or sh) and role not in ("glass",)
    for L_ in (key, fill, rim, top): L_.hide_render = L_ not in lights
    sbox.hide_render = box_ is not sbox; sbox_flat.hide_render = box_ is not sbox_flat
    glint.hide_render = box_ is not sbox

def render(name, samples):
    sc.cycles.samples = samples
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("[compass] wrote", sc.render.filepath)

os.makedirs(OUT, exist_ok=True)
if SAVE_BLEND:
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "compass_%s.blend" % STYLE))

ONLY = arg("--only", "base,zones,needle,marker,overlay").split(",")
if "base" in ONLY: show(("base", "drop")); render("base", SAMPLES)
if "zones" in ONLY: show(("zones",)); render("zones", 16)
# rotating layers: lit from straight above so their shading does not depend on the rotation
if "needle" in ONLY: show(("needle", "needlecatch"), lights=(top,), box_=sbox_flat); render("needle", SAMPLES)
if "marker" in ONLY: show(("marker", "needlecatch"), lights=(top,), box_=sbox_flat); render("marker", SAMPLES // 2)
if "overlay" in ONLY: show(("glass", "chan"), shadow_roles=("base",)); render("overlay", SAMPLES)
print("[compass] done", STYLE)
