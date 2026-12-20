# build_forms.py - more wind compass designs, on build_compass.py's helpers, materials, lights and passes (that file is exec'd up to its
# "build" marker, then its lights/camera block; its own five styles are untouched). Same five-layer contract for the dials:
#   halo      no bezel: a neon core in a clear glass torus, the zone colours alone, boat floating in the middle
#   blades    no bezel: 60 chamfered tiles lit in the zone colours (broadcast graphics), yellow needle
#   pearls    new: two rings of glass beads lit from inside, a glowing comet for the apparent wind
#   lens      new: a smoked, frosted acrylic puck; the zone colours glow inside it like light in a lens
# and the horizontal compass:
#   tape      a 3D drum behind a carbon window. tape/band.png is the drum's skin, 360 deg wide, wrapping (angle off the
#             apparent wind: wind glyph at 0, numbers to 180, zone band); tape/housing.png is the static frame, glass and lubber.
#             Unity curves the skin onto the drum (DrumTapeGraphic) and slides it with the apparent wind.
# Run:  powershell -File Tools/BlenderThrottle/blender-throttled.ps1 -b --factory-startup -P ArtSource/blend/hud-compass/build_forms.py -- --form halo
# Options: --form halo|blades|pearls|lens|tape   --res 1024   --samples 128   --out <dir>   --only <layers>   --blend
import os, sys, math
HERE = os.path.dirname(os.path.abspath(__file__))
_src = open(os.path.join(HERE, "build_compass.py"), encoding="utf-8").read()
_A = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FORM = _A[_A.index("--form") + 1] if "--form" in _A else "halo"
if "--style" not in _A: sys.argv += ["--style", FORM]
_head = _src[:_src.index("# ---------------------------------------------------------------- build")]
_head = _head.replace('S = STYLES[STYLE]', 'S = STYLES.get(STYLE, STYLES["broadcast"])')
exec(compile(_head, "build_compass.py(head)", "exec"))
_lights = _src[_src.index("# ---------------------------------------------------------------- lights and camera"):_src.index("# ---------------------------------------------------------------- passes")]

sc = reset()
G = {}
def add(role, ob): G.setdefault(role, []).append(ob); return ob

def ring_pts(R, r, zc, n=24, a0=0.0, a1=2 * math.pi):
    return [(R + r * math.cos(a0 + (a1 - a0) * i / n), zc + r * math.sin(a0 + (a1 - a0) * i / n)) for i in range(n)]

def zone_ramp(nt, stops, coord_out=None):
    """angle off +Y (the wind) of the object coords -> zone colour (ColorRamp output)."""
    sep = nt.nodes.new("ShaderNodeSeparateXYZ"); link(nt, coord_out or obj_coords(nt), sep.inputs["Vector"])
    at = nt.nodes.new("ShaderNodeMath"); at.operation = "ARCTAN2"; link(nt, sep.outputs["X"], at.inputs[0]); link(nt, sep.outputs["Y"], at.inputs[1])
    ab = nt.nodes.new("ShaderNodeMath"); ab.operation = "ABSOLUTE"; link(nt, at.outputs[0], ab.inputs[0])
    dv = nt.nodes.new("ShaderNodeMath"); dv.operation = "DIVIDE"; dv.inputs[1].default_value = math.pi; link(nt, ab.outputs[0], dv.inputs[0])
    cr = nt.nodes.new("ShaderNodeValToRGB"); cr.color_ramp.interpolation = "EASE"; els = cr.color_ramp.elements
    els[0].position, els[0].color = stops[0][0], hexcol(stops[0][1]); els[1].position, els[1].color = stops[-1][0], hexcol(stops[-1][1])
    for pos, h in stops[1:-1]: e = els.new(pos); e.color = hexcol(h)
    link(nt, dv.outputs[0], cr.inputs["Fac"])
    return cr.outputs["Color"], sep

def bare(name):
    m = bpy.data.materials.new(name); nt = nodes_of(m)
    for n in list(nt.nodes):
        if n.type != "OUTPUT_MATERIAL": nt.nodes.remove(n)
    return m, nt, [n for n in nt.nodes if n.type == "OUTPUT_MATERIAL"][0]

def mat_neon(name, gain=1.0, haze=False):
    """emission in the zone colour, brightest where the surface faces the camera (rotation invariant on round shapes)."""
    m, nt, out = bare(name)
    col, _ = zone_ramp(nt, ZONES_VIVID)
    lw = nt.nodes.new("ShaderNodeLayerWeight"); lw.inputs["Blend"].default_value = 0.5
    inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0; link(nt, lw.outputs["Facing"], inv.inputs[1])
    pw = nt.nodes.new("ShaderNodeMath"); pw.operation = "POWER"; pw.inputs[1].default_value = 3.0 if haze else 1.4; link(nt, inv.outputs[0], pw.inputs[0])
    em = nt.nodes.new("ShaderNodeEmission"); link(nt, col, em.inputs["Color"])
    k = nt.nodes.new("ShaderNodeMath"); k.operation = "MULTIPLY_ADD"; k.inputs[1].default_value = gain; k.inputs[2].default_value = 0.0 if haze else 0.35 * gain
    link(nt, pw.outputs[0], k.inputs[0]); link(nt, k.outputs[0], em.inputs["Strength"])
    if haze:
        tr = nt.nodes.new("ShaderNodeBsdfTransparent"); mx = nt.nodes.new("ShaderNodeMixShader")
        f = nt.nodes.new("ShaderNodeMath"); f.operation = "MULTIPLY"; f.inputs[1].default_value = 0.45; link(nt, pw.outputs[0], f.inputs[0])
        em.inputs["Strength"].default_value = 1.0; nt.links.remove(em.inputs["Strength"].links[0])
        link(nt, f.outputs[0], mx.inputs["Fac"]); link(nt, tr.outputs[0], mx.inputs[1]); link(nt, em.outputs[0], mx.inputs[2])
        link(nt, mx.outputs[0], out.inputs["Surface"])
    else:
        link(nt, em.outputs[0], out.inputs["Surface"])
    return m

def mat_lit_zone(name, emit=0.9, coat=0.8, rough=0.3, lit_base=True):
    """a lit, glossy body in the zone colour that also glows (tiles, beads). lit_base=False: a dark glossy body, colour from the glow only
    (stays saturated under the white top light)."""
    m, nt, p = principled(name, "#808080" if lit_base else "#060708", 0.0, rough, coat=coat, coat_rough=0.05)
    col, _ = zone_ramp(nt, ZONES_VIVID)
    if lit_base: link(nt, col, p.inputs["Base Color"])
    link(nt, col, p.inputs["Emission Color"])
    p.inputs["Emission Strength"].default_value = emit
    return m

def boat(z0, k=1.0, hull="#F4F5F7", tramp="#16181C", stripe=None):
    m_hull = principled("Hull", hull, 0.0, 0.15, coat=1.0, coat_rough=0.03)[0]
    m_tr = principled("Tramp", tramp, 0.0, 0.7)[0]; m_sp = principled("Spar", "#B9BEC6", 1.0, 0.25)[0]
    L, HX = 0.52 * k, 0.112 * k
    for sx in (-1, 1):
        add("base", hull_mesh("Hull%+d" % sx, sx * HX, L, 0.03 * k, 0.05 * k, m_hull, z0))
        if stripe: add("base", box("Stripe%+d" % sx, sx * HX, 0.02 * k, 0.012 * k, L * 0.62, z0 + 0.05 * k, 0.004, principled("Stripe", stripe, 0, 0.3)[0]))
    add("base", box("Tramp", 0, -0.055 * k, 2 * HX - 0.03 * k, 0.22 * k, z0 + 0.03 * k, 0.006, m_tr, bevel=0.002))
    for yb in (-0.165, 0.055):
        add("base", box("Beam%.2f" % yb, 0, yb * k, 2 * HX + 0.02 * k, 0.022 * k, z0 + 0.034 * k, 0.014 * k, m_sp, bevel=0.004))
    mast = lathe("Mast", rounded([(0.0, z0 + 0.034 * k), (0.016 * k, z0 + 0.034 * k), (0.016 * k, z0 + 0.08 * k), (0.0, z0 + 0.08 * k)], [0, 0, 0.006, 0], 4), m_sp, 48)
    mast.location.y = 0.055 * k; add("base", mast)

def quad(name, cx, cy, w, h, z, mat=None, nx=1):
    bm = bmesh.new(); rows = []
    for j in (0, 1):
        rows.append([bm.verts.new((cx - w / 2 + w * i / nx, cy - h / 2 + h * j, z)) for i in range(nx + 1)])
    for i in range(nx): bm.faces.new((rows[0][i], rows[0][i + 1], rows[1][i + 1], rows[1][i]))
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    return new_obj(name, me, mat)

def catcher(name, r_in, r_out, z):
    ob = disc(name, r_in, r_out, z, principled(name + "M", "#808080", 0, 0.5)[0]); ob.is_shadow_catcher = True; return ob

def chevron(name, r_tip, r_back, w, z0, h, mat, notch=0.35, bevel=0.008):
    return prism(name, [(0.0, r_tip), (w, r_back), (0.0, r_back - (r_back - r_tip) * notch), (-w, r_back)], z0, h, mat, bevel, 3)

def two_tone_arrow(tip, back, w, z0, col, metal=0.2, edge="#0A0B0D"):
    def shade(h, k):
        r, g, b, _ = hexcol(h); return (r * k, g * k, b * k, 1)
    ml = principled("NeedleL", col, metal, 0.34, coat=0.25, coat_rough=0.12)[0]
    mr = principled("NeedleR", shade(col, 0.55), metal, 0.38, coat=0.25, coat_rough=0.12)[0]
    md = principled("NeedleEdge", edge, 0.0, 0.5)[0]
    sh = back - 0.145
    L = [(0.0, tip), (0.0, back), (-0.034, back), (-0.034, sh), (-w, sh + 0.015)]
    R = [(-x, y) for x, y in reversed(L)]
    O = [(0.0, tip - 0.025), (w + 0.022, sh + 0.018), (0.05, sh + 0.004), (0.05, back + 0.015), (-0.05, back + 0.015), (-0.05, sh + 0.004), (-w - 0.022, sh + 0.018)]
    add("needle", prism("NeedleEdge", O, z0 - 0.012, 0.026, md, 0.008, 3))
    add("needle", prism("NeedleL", L, z0, 0.03, ml, 0.006, 3)); add("needle", prism("NeedleR", R, z0, 0.03, mr, 0.006, 3))

DIAL = FORM != "tape"
glass_m = mat_glass()

# ---------------------------------------------------------------------------------------------------------------- dials
if FORM == "halo":
    R, ZC = 0.74, 0.13
    add("zones", lathe("NeonCore", ring_pts(R, 0.052, ZC, 32), mat_neon("Neon", 1.15), 256))
    add("zones", lathe("NeonHaze", ring_pts(R, 0.10, ZC, 32), mat_neon("Haze", 1.0, haze=True), 256))
    shell = lathe("GlassTube", ring_pts(R, 0.108, ZC, 40), glass_m, 256)
    add("glass", shell)
    tube_shadow = lathe("TubeShadow", ring_pts(R, 0.1, ZC, 24), principled("TS", "#000000", 0, 1)[0], 128)
    add("shadowonly", tube_shadow)
    boat(0.03, 1.08)
    two_tone_arrow(0.53, 0.93, 0.105, ZC + 0.125, "#FFD21A")
    add("marker", chevron("Marker", R + 0.13, R + 0.21, 0.045, ZC + 0.11, 0.012, principled("Mk", "#FFFFFF", 0, 0.3, coat=0.5)[0]))
elif FORM == "blades":
    import bmesh as _bm
    bm = _bm.new(); N = 60; r0, r1, gap = 0.60, 0.86, math.radians(1.3)
    for i in range(N):
        a0 = 2 * math.pi * i / N + gap / 2; a1 = 2 * math.pi * (i + 1) / N - gap / 2
        pts = []
        for k in range(5): a = a0 + (a1 - a0) * k / 4; pts.append((r1 * math.sin(a), r1 * math.cos(a)))
        for k in range(4, -1, -1): a = a0 + (a1 - a0) * k / 4; pts.append((r0 * math.sin(a), r0 * math.cos(a)))
        vs = [bm.verts.new((x, y, 0.03)) for x, y in pts]; f = bm.faces.new(vs)
        if f.normal.z < 0: f.normal_flip()
        ex = _bm.ops.extrude_face_region(bm, geom=[f]); top = [v for v in ex["geom"] if isinstance(v, _bm.types.BMVert)]
        _bm.ops.translate(bm, verts=top, vec=(0, 0, 0.045))
    _bm.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("Blades"); bm.to_mesh(me); bm.free()
    bl = new_obj("Blades", me, mat_lit_zone("Blade", 0.82, 0.12, 0.45, lit_base=False))
    md = bl.modifiers.new("Bevel", "BEVEL"); md.width = 0.007; md.segments = 3; md.limit_method = "ANGLE"
    add("zones", bl)
    # a hairline inner guide and a soft dark underlay ring so the tiles read on white water
    add("base", lathe("Guide", ring_pts(0.555, 0.004, 0.035, 8), principled("Guide", "#FFFFFF", 0, 0.3, emit="#FFFFFF", emit_k=0.6)[0], 256))
    add("base", disc("Underlay", 0.58, 0.88, 0.005, principled("Under", "#05070A", 0, 0.6)[0]))
    boat(0.03, 1.0)
    two_tone_arrow(0.46, 0.95, 0.11, 0.115, "#FFD21A")
    add("marker", chevron("Marker", 0.87, 0.95, 0.045, 0.09, 0.012, principled("Mk", "#FFFFFF", 0, 0.3, coat=0.5)[0]))
elif FORM == "pearls":
    import bmesh as _bm
    bm = _bm.new()
    for (R, rad, n, off) in ((0.80, 0.036, 60, 0.0), (0.69, 0.027, 60, 0.5)):
        for i in range(n):
            a = 2 * math.pi * (i + off) / n
            ret = _bm.ops.create_uvsphere(bm, u_segments=20, v_segments=12, radius=rad)
            _bm.ops.translate(bm, verts=ret["verts"], vec=(R * math.sin(a), R * math.cos(a), 0.06))
    me = bpy.data.meshes.new("Pearls"); bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = True
    add("zones", new_obj("Pearls", me, mat_lit_zone("Pearl", 1.1, 1.0, 0.18)))
    boat(0.03, 1.04)
    # the comet: a bright pearl on the rim with a tapering tail toward the boat
    m_c = principled("Comet", "#FFFFFF", 0.0, 0.2, coat=1.0, emit="#FFF6D0", emit_k=2.5)[0]
    head = lathe("CometHead", ring_pts(0.0001, 0.06, 0.13, 24, -math.pi / 2, math.pi / 2) + [(0.0, 0.19)], m_c, 48, closed=False)
    head.location = (0, 0.90, 0); add("needle", head)
    add("needle", prism("CometTail", [(0.0, 0.50), (0.028, 0.86), (-0.028, 0.86)], 0.12, 0.02, m_c, 0.008, 3))
    add("marker", chevron("Marker", 0.88, 0.97, 0.04, 0.09, 0.012, principled("Mk", "#FFFFFF", 0, 0.3, coat=0.5)[0]))
elif FORM == "lens":
    puck = rounded([(0.0, 0.0), (0.97, 0.0), (0.97, 0.13), (0.0, 0.145)], [0, 0.03, 0.05, 0], 10)
    m_smoke = principled("Smoke", "#05070A", 0.0, 0.35, coat=0.12, coat_rough=0.03)[0]
    m_smoke.node_tree.nodes["Principled BSDF"].inputs["Specular IOR Level"].default_value = 0.08   # dark smoked acrylic: only the rim catches light
    add("base", lathe("Puck", puck, m_smoke, 256))
    m_eng = principled("Etch", "#C9D3DE", 0.0, 0.6, emit="#C9D3DE", emit_k=0.5)[0]
    for deg in range(0, 360, 10):
        if deg == 0: continue
        a = math.radians(deg); major = deg % 30 == 0; r0, r1 = 0.905, (0.945 if major else 0.93)
        add("base", box("E%03d" % deg, (r0 + r1) / 2 * math.sin(a), (r0 + r1) / 2 * math.cos(a), 0.008 if major else 0.005, r1 - r0, 0.141, 0.003, m_eng, rot=-a))
    add("base", prism("Bow", [(0, 0.895), (0.035, 0.955), (-0.035, 0.955)], 0.141, 0.004, principled("BowM", "#FFD21A", 0, 0.3, emit="#FFD21A", emit_k=1.5)[0]))
    boat(0.146, 0.92, hull="#E8EDF3", tramp="#1A222C")
    # the glow: an annulus of zone light with a soft radial falloff, under the frosted top
    m, nt, out = bare("Glow")
    col, sep = zone_ramp(nt, ZONES_VIVID)
    cx = nt.nodes.new("ShaderNodeCombineXYZ"); link(nt, sep.outputs["X"], cx.inputs["X"]); link(nt, sep.outputs["Y"], cx.inputs["Y"])
    ln = nt.nodes.new("ShaderNodeVectorMath"); ln.operation = "LENGTH"; link(nt, cx.outputs[0], ln.inputs[0])
    d = nt.nodes.new("ShaderNodeMath"); d.operation = "SUBTRACT"; d.inputs[1].default_value = 0.72; link(nt, ln.outputs["Value"], d.inputs[0])
    d2 = nt.nodes.new("ShaderNodeMath"); d2.operation = "DIVIDE"; d2.inputs[1].default_value = 0.11; link(nt, d.outputs[0], d2.inputs[0])
    sq = nt.nodes.new("ShaderNodeMath"); sq.operation = "POWER"; sq.inputs[1].default_value = 2; link(nt, d2.outputs[0], sq.inputs[0])
    ng = nt.nodes.new("ShaderNodeMath"); ng.operation = "MULTIPLY"; ng.inputs[1].default_value = -1; link(nt, sq.outputs[0], ng.inputs[0])
    ex = nt.nodes.new("ShaderNodeMath"); ex.operation = "EXPONENT"; link(nt, ng.outputs[0], ex.inputs[0])
    em = nt.nodes.new("ShaderNodeEmission"); em.inputs["Strength"].default_value = 1.6; link(nt, col, em.inputs["Color"])
    tr = nt.nodes.new("ShaderNodeBsdfTransparent"); mx = nt.nodes.new("ShaderNodeMixShader")
    link(nt, ex.outputs[0], mx.inputs["Fac"]); link(nt, tr.outputs[0], mx.inputs[1]); link(nt, em.outputs[0], mx.inputs[2]); link(nt, mx.outputs[0], out.inputs["Surface"])
    add("zones", disc("GlowRing", 0.36, 0.96, 0.15, m))
    # frosted top: a faint milky film plus the glass glint, static
    fm, fnt, fout = bare("Frost")
    ftr = fnt.nodes.new("ShaderNodeBsdfTransparent"); fdf = fnt.nodes.new("ShaderNodeBsdfDiffuse"); fdf.inputs["Color"].default_value = (0.45, 0.5, 0.56, 1)
    fgl = fnt.nodes.new("ShaderNodeBsdfGlossy"); fgl.inputs["Roughness"].default_value = 0.03
    m1 = fnt.nodes.new("ShaderNodeMixShader"); m1.inputs["Fac"].default_value = 0.03; link(fnt, ftr.outputs[0], m1.inputs[1]); link(fnt, fdf.outputs[0], m1.inputs[2])
    lw = fnt.nodes.new("ShaderNodeLayerWeight"); lw.inputs["Blend"].default_value = 0.2
    fk = fnt.nodes.new("ShaderNodeMath"); fk.operation = "MULTIPLY"; fk.inputs[1].default_value = 0.3; link(fnt, lw.outputs["Fresnel"], fk.inputs[0])
    m2 = fnt.nodes.new("ShaderNodeMixShader"); link(fnt, fk.outputs[0], m2.inputs["Fac"]); link(fnt, m1.outputs[0], m2.inputs[1]); link(fnt, fgl.outputs[0], m2.inputs[2])
    link(fnt, m2.outputs[0], fout.inputs["Surface"])
    RS = (0.95 ** 2 + 0.04 ** 2) / (2 * 0.04)
    cap = [(0.95 * i / 40, 0.15 + 0.04 - (RS - math.sqrt(RS * RS - (0.95 * i / 40) ** 2))) for i in range(41)]
    add("glass", lathe("Frost", cap + [(r, z - 0.004) for r, z in reversed(cap)], fm, 256))
    m_n = principled("Slit", "#FFFFFF", 0, 0.3, emit="#FFFFFF", emit_k=3.0)[0]
    add("needle", prism("Slit", [(0.0, 0.50), (0.05, 0.93), (0.0, 0.86), (-0.05, 0.93)], 0.205, 0.006, m_n, 0.003, 2))
    add("marker", disc("Dot", 0.0, 0.03, 0.205, principled("DotM", "#FFD21A", 0, 0.3, emit="#FFD21A", emit_k=2.0)[0], 48))
    G["marker"][-1].location.y = 0.90

if DIAL:
    add("drop", catcher("DropCatcher", 0.0, 1.08, -0.002))
    add("needlecatch", catcher("NeedleCatcher", 0.0, 1.06, 0.03))
    exec(compile(_lights, "build_compass.py(lights)", "exec"))

    def show(cam_roles, shadow_roles=(), lights=None, box_=None):
        lights = lights if lights is not None else (key, fill, rim, top); box_ = box_ or sbox
        for role, obs in G.items():
            for ob in obs:
                vis = role in cam_roles; sh = role in shadow_roles or (role == "shadowonly" and "drop" in cam_roles)
                ob.hide_render = not (vis or sh); ob.visible_camera = vis
                ob.visible_diffuse = ob.visible_glossy = ob.visible_transmission = vis or sh
                ob.visible_shadow = (vis or sh) and role not in ("glass", "zones")
        for L_ in (key, fill, rim, top): L_.hide_render = L_ not in lights
        sbox.hide_render = box_ is not sbox; sbox_flat.hide_render = box_ is not sbox_flat; glint.hide_render = box_ is not sbox

    def render(name, samples):
        sc.cycles.samples = samples; sc.render.filepath = os.path.join(OUT, name + ".png")
        bpy.ops.render.render(write_still=True); print("[compass] wrote", sc.render.filepath)

    os.makedirs(OUT, exist_ok=True)
    if SAVE_BLEND: bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "compass_%s.blend" % FORM))
    ONLY = arg("--only", "base,zones,needle,marker,overlay").split(",")
    lit_zones = FORM in ("blades", "pearls")
    if "base" in ONLY: show(("base", "drop")); render("base", SAMPLES)
    if "zones" in ONLY:
        if lit_zones: show(("zones", "needlecatch"), lights=(top,), box_=sbox_flat); render("zones", SAMPLES)
        else: show(("zones",)); render("zones", 24)
    if "needle" in ONLY: show(("needle", "needlecatch"), lights=(top,), box_=sbox_flat); render("needle", SAMPLES)
    if "marker" in ONLY: show(("marker", "needlecatch"), lights=(top,), box_=sbox_flat); render("marker", SAMPLES // 2)
    if "overlay" in ONLY and "glass" in G: show(("glass",)); render("overlay", SAMPLES)   # forms without glass have no overlay layer
    print("[compass] done", FORM)

# ---------------------------------------------------------------------------------------------------------------- tape
else:
    # units: 1 unit = 10 deg of tape. The skin spans -180..180 deg = 36 units wide, 3.375 tall (4096 x 384).
    W, H = 36.0, 3.375
    TW = int(arg("--res", "4096")); OUT = arg("--out", os.path.join(ROOT, "Assets", "FoilLab", "Resources", "HUD", "Compass", "tape"))
    os.makedirs(OUT, exist_ok=True)
    m_bg = principled("Skin", "#030304", 0.0, 0.62)[0]; m_bg.node_tree.nodes["Principled BSDF"].inputs["Specular IOR Level"].default_value = 0.15
    quad("Skin", 0, 0, W + 2, H + 2, 0.0, m_bg)
    # zone band: lower part, emissive, x = angle off the wind
    zm, znt, zout = bare("Band")
    tc = obj_coords(znt)
    mp = znt.nodes.new("ShaderNodeSeparateXYZ"); link(znt, tc, mp.inputs["Vector"])
    ab = znt.nodes.new("ShaderNodeMath"); ab.operation = "ABSOLUTE"; link(znt, mp.outputs["X"], ab.inputs[0])
    dv = znt.nodes.new("ShaderNodeMath"); dv.operation = "DIVIDE"; dv.inputs[1].default_value = W / 2; link(znt, ab.outputs[0], dv.inputs[0])
    cr = znt.nodes.new("ShaderNodeValToRGB"); cr.color_ramp.interpolation = "EASE"; els = cr.color_ramp.elements
    st = ZONES_VIVID; els[0].position, els[0].color = st[0][0], hexcol(st[0][1]); els[1].position, els[1].color = st[-1][0], hexcol(st[-1][1])
    for pos, h in st[1:-1]: e = els.new(pos); e.color = hexcol(h)
    link(znt, dv.outputs[0], cr.inputs["Fac"])
    # vertical profile: a lit gel bar, bright centre line
    vy = znt.nodes.new("ShaderNodeMapRange"); vy.inputs["From Min"].default_value = -0.4; vy.inputs["From Max"].default_value = 0.4
    vy.inputs["To Min"].default_value = -1; vy.inputs["To Max"].default_value = 1; link(znt, mp.outputs["Y"], vy.inputs["Value"])
    sq = znt.nodes.new("ShaderNodeMath"); sq.operation = "POWER"; sq.inputs[1].default_value = 2; link(znt, vy.outputs["Result"], sq.inputs[0])
    kk = znt.nodes.new("ShaderNodeMath"); kk.operation = "MULTIPLY_ADD"; kk.inputs[1].default_value = -0.4; kk.inputs[2].default_value = 1.05; link(znt, sq.outputs[0], kk.inputs[0])
    em = znt.nodes.new("ShaderNodeEmission"); link(znt, cr.outputs["Color"], em.inputs["Color"]); link(znt, kk.outputs[0], em.inputs["Strength"])
    link(znt, em.outputs[0], zout.inputs["Surface"])
    band = quad("Band", 0, 0, W + 0.2, 0.8, 0.0, zm, 360); band.location = (0, -1.2, 0.01)
    # ticks and numbers, white, extruded, lit
    m_t = principled("TickW", "#8E959E", 0.0, 0.4)[0]; m_tw = principled("TickWW", "#F2F4F7", 0.0, 0.4)[0]; m_tm = principled("TickY", "#FFD21A", 0.0, 0.35)[0]
    m_lab = principled("Lab", "#F2F4F7", 0.0, 0.4)[0]
    for d in range(-180, 181, 5):
        x = d / 10.0; major = d % 30 == 0; mid = d % 10 == 0
        h = 0.62 if major else 0.42 if mid else 0.24
        box("T%d" % d, x, -0.72 + h / 2, 0.07 if major else 0.045, h, 0.01, 0.03, m_tm if major and d != 0 else m_tw if mid else m_t)
        if major and abs(d) not in (0,):
            ob = text("L%d" % d, str(abs(d)), x, 0.62, 0.01, 0.78, m_lab, 0.03)
    for (name, d) in (("NO-GO", 0), ("CLOSE", -32), ("CLOSE", 32), ("REACH", -92), ("REACH", 92), ("RUN", -180), ("RUN", 180)):
        text("Z%s%d" % (name, d), name, d / 10.0, -1.22, 0.02, 0.42,
             principled("ZT", "#FFFFFF", 0, 0.5, emit="#FFFFFF", emit_k=0.8)[0] if name == "NO-GO" else principled("ZT", "#06210F" if name == "REACH" else "#2A1A00", 0, 0.5)[0], 0.01)
    # the band's lit top edge, a thin white hairline catching the light
    quad("BandEdge", 0, -0.785, W + 0.2, 0.03, 0.02, principled("Edge", "#FFFFFF", 0, 0.3, emit="#FFFFFF", emit_k=0.35)[0])
    # the wind glyph at 0: a bold downward arrow (wind blowing onto the bow) with a cyan-white glow
    m_w = principled("Wind", "#FFFFFF", 0.0, 0.25, coat=0.8, emit="#FFFFFF", emit_k=1.2)[0]
    prism("WindArrow", [(0, -0.62), (0.5, 0.05), (0.17, -0.03), (0.17, 1.6), (-0.17, 1.6), (-0.17, -0.03), (-0.5, 0.05)], 0.01, 0.06, m_w, 0.02, 3)
    # light: soft overhead key and a gradient softbox, like the dials
    exec(compile(_lights, "build_compass.py(lights)", "exec"))
    sc.camera.data.ortho_scale = W
    sc.render.resolution_x, sc.render.resolution_y = TW, int(TW * H / W)
    for o_ in (key, fill, rim, top, sbox, glint): o_.hide_render = True
    sun_d = bpy.data.lights.new("Sun", "SUN"); sun_d.energy = 2.2; sun_d.angle = math.radians(12)
    sun = bpy.data.objects.new("Sun", sun_d); sc.collection.objects.link(sun); sun.rotation_euler = (math.radians(-28), 0, 0)
    sbox_flat.scale = (14, 2.5, 1)
    sc.render.film_transparent = False
    sc.cycles.samples = SAMPLES; sc.render.filepath = os.path.join(OUT, "band.png"); bpy.ops.render.render(write_still=True)
    print("[compass] wrote band")
    if SAVE_BLEND: bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "compass_tape_band.blend"))

    # ---- housing: a fresh scene. A carbon window bezel (5.6 : 1) with a curved glass, inner shadows, a yellow lubber.
    sc = reset(); G = {}
    HWd, HHt = 5.6, 1.86         # housing outer size (units); the window (drum aperture) is inset
    WX, WY = 2.62, 0.69          # window half extents (window 3.8 : 1, see DrumTapeGraphic)
    def rrect(cx, cy, hw, hh, r, n=8):
        pts = []
        for (sx, sy, a0) in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)):
            ccx, ccy = cx + sx * (hw - r), cy + sy * (hh - r)
            for k in range(n + 1):
                a = math.radians(a0 + 90 * k / n); pts.append((ccx + r * math.cos(a), ccy + r * math.sin(a)))
        return pts
    import bmesh as _bm
    bm = _bm.new()
    outer = [bm.verts.new((x, y, 0)) for x, y in rrect(0, 0, HWd / 2, HHt / 2, 0.24)]
    inner = [bm.verts.new((x, y, 0)) for x, y in rrect(0, 0, WX, WY, 0.1)]
    n = len(outer)
    for i in range(n):
        try: bm.faces.new((outer[i], outer[(i + 1) % n], inner[(i + 1) % n], inner[i]))
        except ValueError: pass
    _bm.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f.normal.z < 0: f.normal_flip()
    ex = _bm.ops.extrude_face_region(bm, geom=list(bm.faces)); top = [v for v in ex["geom"] if isinstance(v, _bm.types.BMVert)]
    _bm.ops.translate(bm, verts=top, vec=(0, 0, 0.12))
    _bm.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("Frame"); bm.to_mesh(me); bm.free()
    STY = STYLES["broadcast"]; S.update(STY)
    frame = new_obj("Frame", me, mat_bezel("carbon", "#0C0E11"))
    mdf = frame.modifiers.new("Bevel", "BEVEL"); mdf.width = 0.03; mdf.segments = 4; mdf.limit_method = "ANGLE"
    smooth(frame, 40)
    # lubber: a yellow notch at the top of the window and a hairline down the glass
    m_l = principled("Lub", "#FFD21A", 0.2, 0.3, coat=0.6, emit="#FFD21A", emit_k=0.6)[0]
    prism("Lubber", [(0, WY - 0.03), (0.09, WY + 0.13), (-0.09, WY + 0.13)], 0.12, 0.02, m_l, 0.006, 3)
    prism("LubberB", [(0, -WY + 0.03), (0.07, -WY - 0.1), (-0.07, -WY - 0.1)], 0.12, 0.02, m_l, 0.006, 3)
    quad("Hair", 0, 0, 0.012, 2 * WY, 0.1, principled("HairM", "#FFD21A", 0, 0.4, emit="#FFD21A", emit_k=1.2)[0])
    # curved glass over the window (a shallow cylinder section along x), catches the glint as a horizontal streak
    gbm = _bm.new(); NX, NY = 2, 24; vs = []
    for j in range(NY + 1):
        t = -1 + 2 * j / NY; y = t * (WY + 0.02); z = 0.05 + 0.06 * math.cos(t * math.pi / 2)
        vs.append((gbm.verts.new((-WX - 0.02, y, z)), gbm.verts.new((WX + 0.02, y, z))))
    for j in range(NY): gbm.faces.new((vs[j][0], vs[j][1], vs[j + 1][1], vs[j + 1][0]))
    gme = bpy.data.meshes.new("WinGlass"); gbm.to_mesh(gme); gbm.free()
    for p in gme.polygons: p.use_smooth = True
    wgm = mat_glass(); mx_ = [n for n in wgm.node_tree.nodes if n.type == "MATH"][0]
    mx_.inputs[1].default_value = 0.30; mx_.inputs[2].default_value = 0.0
    wg = new_obj("WinGlass", gme, wgm)
    # inner shadow catcher in the window (the frame's lip shading the drum top and bottom)
    drop = quad("Drop", 0, 0, HWd + 0.6, HHt + 0.6, -0.06); drop.is_shadow_catcher = True
    exec(compile(_lights, "build_compass.py(lights)", "exec"))
    sc.camera.data.ortho_scale = HWd + 0.4
    sc.render.resolution_x, sc.render.resolution_y = 2048, int(2048 * (HHt + 0.4) / (HWd + 0.4))
    for o_ in (key, fill, rim, top): o_.hide_render = False
    sbox_flat.hide_render = True
    # the glint as a horizontal bar above the window: the curved glass shows it as one crisp line along its upper half
    glint.rotation_euler = (0, 0, math.radians(90)); glint.location = (0.0, 1.6, 3.3); glint.scale = (0.08, 3.2, 1)
    sc.render.film_transparent = True
    sc.cycles.samples = SAMPLES; sc.render.filepath = os.path.join(OUT, "housing.png"); bpy.ops.render.render(write_still=True)
    print("[compass] wrote housing", sc.render.resolution_x, sc.render.resolution_y, "window", WX / ((HWd + 0.4) / 2), WY / ((HHt + 0.4) / 2))
    if SAVE_BLEND: bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "compass_tape_housing.blend"))
    print("[compass] done tape")
